using System;
using GTR.Tracks;
using UnityEngine;

namespace GTR.Race
{
    /// <summary>
    /// Times laps by following a car along the track centreline. A lap counts when the car
    /// crosses the start line having passed every quarter of the lap in order. A lap during which
    /// the car was reset still counts towards a race, but not as a best time.
    /// </summary>
    public class LapTimer : MonoBehaviour
    {
        private const int Sectors = 4;

        private TrackInfo _track;
        private Transform _car;
        private Rigidbody _body;
        private string _bestKey;

        private int _index = -1;
        private readonly bool[] _visited = new bool[Sectors];
        private bool _lapRunning;
        private float _lapStart;
        private bool _lapValid = true;
        private bool _raceStartArmed;
        private float _raceStartTime;

        /// <summary>A lap was completed: its time, whether it was clean, and whether it was a new best.</summary>
        public event Action<float, bool, bool> LapCompleted;
        /// <summary>The car crossed the start line and a new lap began.</summary>
        public event Action LapStarted;

        /// <summary>Time source; editor tests that step physics by hand set their own.</summary>
        public Func<float> Clock { get; set; }
        private float Now => Clock != null ? Clock() : GameClock.Now;

        public int LapsCompleted { get; private set; }
        public float CurrentLapTime => _lapRunning ? Now - _lapStart : 0f;
        public float LastLapTime { get; private set; }
        public float BestLapTime { get; private set; }
        public bool LapRunning => _lapRunning;
        public bool LapValid => _lapValid;
        public bool NewBestThisLap { get; private set; }
        /// <summary>Metres from the start line along the centreline.</summary>
        public float DistanceIntoLap { get; private set; }
        /// <summary>Sideways distance from the centreline, positive = right.</summary>
        public float Lateral { get; private set; }
        /// <summary>0..1 around the lap.</summary>
        public float Progress => _track != null ? DistanceIntoLap / _track.LoopLength : 0f;
        public TrackInfo Track => _track;

        /// <summary>
        /// Total distance covered in the race: completed laps plus the distance into this one. Negative
        /// while still behind the start line on the grid.
        /// </summary>
        public float RaceDistance
        {
            get
            {
                if (_track == null) return 0f;
                float loop = _track.LoopLength;
                if (!_lapRunning) return DistanceIntoLap > loop * 0.5f ? DistanceIntoLap - loop : DistanceIntoLap;
                return LapsCompleted * loop + DistanceIntoLap;
            }
        }

        /// <param name="carId">Best laps are saved per track and car; pass null to not save them (AI cars).</param>
        public void Begin(TrackInfo track, Transform car, string carId)
        {
            _track = track;
            _car = car;
            _body = car.GetComponent<Rigidbody>();
            _bestKey = string.IsNullOrEmpty(carId) ? null : $"GTR.Best.{track.DisplayName}.{carId}";
            BestLapTime = _bestKey != null ? PlayerPrefs.GetFloat(_bestKey, 0f) : 0f;
            ResetLap();
            Sample();
        }

        public void ResetLap()
        {
            _index = -1;
            _lapRunning = false;
            Array.Clear(_visited, 0, Sectors);
            NewBestThisLap = false;
        }

        /// <summary>
        /// Race start: the first crossing of the start line begins lap 1, timed from
        /// <paramref name="startTime"/> (the green light) rather than from the line.
        /// </summary>
        public void ArmRaceStart(float startTime)
        {
            _raceStartArmed = true;
            _raceStartTime = startTime;
        }

        /// <summary>Car was reset to the track: the current lap can't be a best lap.</summary>
        public void Invalidate()
        {
            _lapValid = false;
            _index = -1;
        }

        private void FixedUpdate() => Sample();

        /// <summary>Samples the car's position now (editor tests call this after each physics step).</summary>
        public void Tick() => Sample();

        private void Sample()
        {
            if (_track == null || _car == null) return;
            int n = _track.Centreline.Length;
            if (n < 4) return;

            int previous = _index;
            Vector3 position = _body != null ? _body.position : _car.position;
            _index = _track.Project(position, previous, 25, out float along, out float lateral);
            DistanceIntoLap = along;
            Lateral = lateral;
            if (previous < 0) return;

            int step = _index - previous;
            if (step < -n / 2) step += n;    // wrapped forwards past the start
            else if (step > n / 2) step -= n; // wrapped backwards

            bool crossedStart = step > 0 && _index < previous;
            if (crossedStart) OnCrossStart();

            if (_lapRunning) _visited[_index * Sectors / n] = true;
        }

        private void OnCrossStart()
        {
            if (_lapRunning && AllVisited())
            {
                LastLapTime = Now - _lapStart;
                LapsCompleted++;
                NewBestThisLap = _lapValid && (BestLapTime <= 0f || LastLapTime < BestLapTime);
                if (NewBestThisLap)
                {
                    BestLapTime = LastLapTime;
                    if (_bestKey != null)
                    {
                        PlayerPrefs.SetFloat(_bestKey, BestLapTime);
                        PlayerPrefs.Save();
                    }
                }
                LapCompleted?.Invoke(LastLapTime, _lapValid, NewBestThisLap);
            }
            else if (_lapRunning)
            {
                // Crossed the line without going round (backed over it, or cut the lap): this lap carries on.
                return;
            }

            _lapRunning = true;
            _lapValid = true;
            _lapStart = Now;
            if (_raceStartArmed)
            {
                _lapStart = _raceStartTime;
                _raceStartArmed = false;
            }
            Array.Clear(_visited, 0, Sectors);
            LapStarted?.Invoke();
        }

        private bool AllVisited()
        {
            foreach (bool v in _visited) if (!v) return false;
            return true;
        }

        public static string Format(float seconds)
        {
            if (seconds <= 0f) return "--:--.---";
            int minutes = (int)(seconds / 60f);
            float rest = seconds - minutes * 60f;
            return $"{minutes}:{rest:00.000}";
        }
    }
}
