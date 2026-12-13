using GTR.Tracks;
using UnityEngine;

namespace GTR.Race
{
    /// <summary>
    /// Times laps by following the car along the track centreline. A lap counts when the car
    /// crosses the start line having passed every quarter of the lap in order.
    /// </summary>
    public class LapTimer : MonoBehaviour
    {
        private const int Sectors = 4;

        private TrackInfo _track;
        private Transform _car;
        private string _bestKey;

        private int _index = -1;
        private readonly bool[] _visited = new bool[Sectors];
        private bool _lapRunning;
        private float _lapStart;
        private bool _lapValid = true;

        public int LapsCompleted { get; private set; }
        public float CurrentLapTime => _lapRunning ? Time.time - _lapStart : 0f;
        public float LastLapTime { get; private set; }
        public float BestLapTime { get; private set; }
        public bool LapRunning => _lapRunning;
        public bool NewBestThisLap { get; private set; }
        /// <summary>0..1 around the lap.</summary>
        public float Progress => _track != null && _track.Centreline.Length > 0 ? (float)Mathf.Max(_index, 0) / _track.Centreline.Length : 0f;

        public void Begin(TrackInfo track, Transform car, string carId)
        {
            _track = track;
            _car = car;
            _bestKey = $"GTR.Best.{track.DisplayName}.{carId}";
            BestLapTime = PlayerPrefs.GetFloat(_bestKey, 0f);
            ResetLap();
        }

        public void ResetLap()
        {
            _index = -1;
            _lapRunning = false;
            System.Array.Clear(_visited, 0, Sectors);
            NewBestThisLap = false;
        }

        /// <summary>Car was reset to the track: the current lap no longer counts.</summary>
        public void Invalidate()
        {
            _lapValid = false;
            _index = -1;
        }

        private void FixedUpdate()
        {
            if (_track == null || _car == null) return;
            Vector3[] line = _track.Centreline;
            int n = line.Length;
            if (n < 4) return;

            int previous = _index;
            _index = previous < 0 ? _track.ClosestIndex(_car.position) : ClosestNear(line, previous, 25);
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
            if (_lapRunning && _lapValid && AllVisited())
            {
                LastLapTime = Time.time - _lapStart;
                LapsCompleted++;
                NewBestThisLap = BestLapTime <= 0f || LastLapTime < BestLapTime;
                if (NewBestThisLap)
                {
                    BestLapTime = LastLapTime;
                    PlayerPrefs.SetFloat(_bestKey, BestLapTime);
                    PlayerPrefs.Save();
                }
            }
            _lapRunning = true;
            _lapValid = true;
            _lapStart = Time.time;
            System.Array.Clear(_visited, 0, Sectors);
        }

        private bool AllVisited()
        {
            foreach (bool v in _visited) if (!v) return false;
            return true;
        }

        private int ClosestNear(Vector3[] line, int around, int window)
        {
            int n = line.Length, best = around;
            float bestDistance = float.MaxValue;
            Vector3 car = _car.position;
            for (int o = -window; o <= window; o++)
            {
                int i = ((around + o) % n + n) % n;
                float dx = line[i].x - car.x, dz = line[i].z - car.z;
                float d = dx * dx + dz * dz;
                if (d < bestDistance) { bestDistance = d; best = i; }
            }
            return best;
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
