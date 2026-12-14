using System;
using System.Collections.Generic;
using GTR.AI;
using GTR.Tracks;
using GTR.Vehicles;
using UnityEngine;

namespace GTR.Race
{
    /// <summary>One car in a race: who drives it and how their race is going.</summary>
    public class RaceEntrant
    {
        public string Name;
        public VehicleController Car;
        public LapTimer Laps;
        /// <summary>The AI driving the car, or null for the player (until they finish).</summary>
        public AIDriver Driver;
        public bool IsPlayer;
        public int GridSlot;
        /// <summary>Who this is in a race weekend's field (null outside a weekend).</summary>
        public WeekendDriver Entry;

        public bool Finished;
        public int FinishOrder;
        public float FinishTime;
        public float BestLap;
        public int Position;

        /// <summary>Laps completed when the leader finished (in practice and qualifying: when the flag fell); this car finishes on its next lap.</summary>
        public int LapsAtLeaderFinish = -1;
        /// <summary>Practice and qualifying: the best lap includes laps worked out when the session was ended early.</summary>
        public bool Simulated;
    }

    /// <summary>
    /// Race rules for a quick race: a standing start from a staggered grid after a countdown,
    /// positions from distance covered, and the finish. The race is over for the winner after the
    /// set number of laps; everyone else finishes the next time they cross the line, whatever
    /// lap they're on.
    /// </summary>
    public class RaceDirector : MonoBehaviour
    {
        public enum Phase { Countdown, Racing, Finished }

        private const float CountdownSeconds = 3f;
        private const float FirstSlotBehindLine = 12f;
        private const float SlotSpacing = 8f;
        private const float SlotSideOffset = 2.7f;

        private static readonly string[] DriverNames =
        {
            "A. Varga", "K. Tanabe", "M. Okonkwo", "L. Ferreira", "S. Halvorsen", "T. Brennan",
            "E. Moreau", "J. Kowalczyk", "R. Ishida", "D. Castell", "N. Petrova", "G. Albers"
        };

        private readonly List<RaceEntrant> _entrants = new List<RaceEntrant>();
        private readonly List<RaceEntrant> _standings = new List<RaceEntrant>();
        private TrackInfo _track;
        private float _countdown;
        private int _lastCount = -1;
        private float _startTime;
        private int _finishers;

        public Phase State { get; private set; } = Phase.Countdown;
        public TrackInfo Track => _track;
        public int TotalLaps { get; private set; }
        public IReadOnlyList<RaceEntrant> Entrants => _entrants;
        /// <summary>Entrants in race order.</summary>
        public IReadOnlyList<RaceEntrant> Standings => _standings;
        public RaceEntrant Player { get; private set; }
        public float RaceTime => State == Phase.Countdown ? 0f : GameClock.Now - _startTime;
        public bool LeaderFinished => _finishers > 0;

        /// <summary>Countdown and start calls for the HUD: "3", "2", "1", "GO!".</summary>
        public event Action<string> Announce;
        public event Action<RaceEntrant> PlayerFinished;

        public void Begin(TrackInfo track, IEnumerable<RaceEntrant> entrants, int laps)
        {
            _track = track;
            TotalLaps = Mathf.Max(1, laps);
            _entrants.Clear();
            _entrants.AddRange(entrants);
            foreach (RaceEntrant e in _entrants)
            {
                RaceEntrant entrant = e;
                if (e.IsPlayer) Player = e;
                e.Car.Held = true;
                e.Laps.LapCompleted += (time, valid, best) => OnLap(entrant, time);
            }
            _countdown = CountdownSeconds;
            State = Phase.Countdown;
            UpdateStandings();
        }

        private void Update()
        {
            if (State == Phase.Countdown)
            {
                _countdown -= Time.deltaTime;
                int count = Mathf.CeilToInt(_countdown);
                if (count != _lastCount && count > 0)
                {
                    _lastCount = count;
                    Announce?.Invoke(count.ToString());
                }
                if (_countdown <= 0f) Go();
            }
        }

        private void FixedUpdate()
        {
            if (_entrants.Count > 0) UpdateStandings();
        }

        private void Go()
        {
            State = Phase.Racing;
            _startTime = GameClock.Now;
            foreach (RaceEntrant e in _entrants)
            {
                e.Car.Held = false;
                e.Laps.ArmRaceStart(_startTime);
            }
            Announce?.Invoke("GO!");
        }

        private void OnLap(RaceEntrant e, float lapTime)
        {
            if (e.Finished || State == Phase.Countdown) return;
            if (e.BestLap <= 0f || lapTime < e.BestLap) e.BestLap = lapTime;

            bool done = e.Laps.LapsCompleted >= TotalLaps
                        || (e.LapsAtLeaderFinish >= 0 && e.Laps.LapsCompleted > e.LapsAtLeaderFinish);
            if (!done) return;

            e.Finished = true;
            e.FinishOrder = ++_finishers;
            e.FinishTime = GameClock.Now - _startTime;

            if (e.FinishOrder == 1)
            {
                foreach (RaceEntrant other in _entrants)
                    if (!other.Finished) other.LapsAtLeaderFinish = other.Laps.LapsCompleted;
            }

            UpdateStandings();
            if (e.IsPlayer)
            {
                State = Phase.Finished;
                PlayerFinished?.Invoke(e);
            }
        }

        private void UpdateStandings()
        {
            _standings.Clear();
            _standings.AddRange(_entrants);
            _standings.Sort(Compare);
            for (int i = 0; i < _standings.Count; i++) _standings[i].Position = i + 1;
        }

        private static int Compare(RaceEntrant a, RaceEntrant b)
        {
            if (a.Finished != b.Finished) return a.Finished ? -1 : 1;
            if (a.Finished) return a.FinishOrder.CompareTo(b.FinishOrder);
            int byDistance = b.Laps.RaceDistance.CompareTo(a.Laps.RaceDistance);
            return byDistance != 0 ? byDistance : a.GridSlot.CompareTo(b.GridSlot);
        }

        /// <summary>Time or gap shown for an entrant in the results.</summary>
        public string ResultText(RaceEntrant e)
        {
            if (!e.Finished) return $"lap {Mathf.Min(e.Laps.LapsCompleted + 1, TotalLaps)}";
            RaceEntrant winner = _standings.Count > 0 ? _standings[0] : null;
            if (winner == null || winner == e) return LapTimer.Format(e.FinishTime);
            int lapsDown = winner.Laps.LapsCompleted - e.Laps.LapsCompleted;
            if (lapsDown > 0) return lapsDown == 1 ? "+1 lap" : $"+{lapsDown} laps";
            return $"+{e.FinishTime - winner.FinishTime:0.000}";
        }

        public static string DriverName(int index) => DriverNames[index % DriverNames.Length];

        // ------------------------------------------------------------ grid

        /// <summary>
        /// Staggered two-wide grid behind the start line, pole first. Pole is on the side the
        /// racing line takes into the first corner.
        /// </summary>
        public static List<Pose> GridSlots(TrackInfo track, int count)
        {
            var slots = new List<Pose>(count);
            RacingLine line = RacingLine.For(track);
            int firstCornerProbe = Mathf.Min(line.Count - 1, Mathf.RoundToInt(120f / Mathf.Max(1f, track.LoopLength / line.Count)));
            float poleSide = line.Offset[firstCornerProbe] >= 0f ? 1f : -1f;

            for (int k = 0; k < count; k++)
            {
                float behind = FirstSlotBehindLine + k * SlotSpacing;
                float side = (k % 2 == 0 ? poleSide : -poleSide) * SlotSideOffset;
                PointAtDistance(track, track.LoopLength - behind, out Vector3 point, out Vector3 forward, out Vector3 right);
                Vector3 position = AIDriver.GroundAt(point + right * side) + Vector3.up * 0.6f;
                slots.Add(new Pose(position, Quaternion.LookRotation(forward)));
            }
            return slots;
        }

        /// <summary>A point on the centreline at a distance from the start line, with its plan-view directions.</summary>
        public static void PointAtDistance(TrackInfo track, float along, out Vector3 point, out Vector3 forward, out Vector3 right)
        {
            Vector3[] line = track.Centreline;
            float[] dist = track.Distances;
            int n = line.Length;
            along = Mathf.Repeat(along, track.LoopLength);

            int lo = 0, hi = n - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (dist[mid] <= along) lo = mid; else hi = mid - 1;
            }
            int i = lo, j = (lo + 1) % n;
            float segment = (j == 0 ? track.LoopLength : dist[j]) - dist[i];
            float t = segment > 1e-4f ? (along - dist[i]) / segment : 0f;
            point = Vector3.Lerp(line[i], line[j], t);
            forward = line[j] - line[i];
            forward.y = 0f;
            forward = forward.sqrMagnitude > 1e-6f ? forward.normalized : Vector3.forward;
            right = new Vector3(forward.z, 0f, -forward.x);
        }

        // ------------------------------------------------------------ field

        /// <summary>Picks the AI cars for a race.</summary>
        public static List<CarSpec> PickField(CarCatalog catalog, CarSpec player, FieldChoice choice, int count, TrackInfo track, System.Random random) =>
            PickField(catalog.Cars, player, choice, count, track, random);

        /// <summary>Picks the AI cars for a race from a pool of cars (a career event's eligible cars).</summary>
        public static List<CarSpec> PickField(IEnumerable<CarSpec> pool, CarSpec player, FieldChoice choice, int count, TrackInfo track, System.Random random)
        {
            var field = new List<CarSpec>(count);
            var others = new List<CarSpec>();
            foreach (CarSpec spec in pool)
                if (spec != null && spec != player) others.Add(spec);
            if (choice == FieldChoice.OneMake || others.Count == 0)
            {
                for (int i = 0; i < count; i++) field.Add(player);
                return field;
            }

            if (choice == FieldChoice.Similar)
            {
                // Closest estimated lap times on this track.
                RacingLine line = RacingLine.For(track);
                float target = EstimateLap(line, player);
                others.Sort((a, b) => Mathf.Abs(EstimateLap(line, a) - target).CompareTo(Mathf.Abs(EstimateLap(line, b) - target)));
                int nearest = Mathf.Min(others.Count, Mathf.Max(3, count));
                for (int i = 0; i < count; i++) field.Add(others[i % nearest]);
            }
            else
            {
                for (int i = others.Count - 1; i > 0; i--)
                {
                    int j = random.Next(i + 1);
                    (others[i], others[j]) = (others[j], others[i]);
                }
                for (int i = 0; i < count; i++) field.Add(others[i % others.Count]);
            }

            // Shuffle so the grid isn't sorted by pace.
            for (int i = field.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (field[i], field[j]) = (field[j], field[i]);
            }
            return field;
        }

        /// <summary>Rough lap time from the racing line's speed profile, in seconds.</summary>
        public static float EstimateLap(RacingLine line, CarSpec spec) => EstimateLap(line, spec, 0.9f, 0.85f);

        /// <summary>Lap time from the speed profile a driver plans with (grip and braking already scaled for a wet track).</summary>
        public static float EstimateLap(RacingLine line, CarSpec spec, float grip, float braking)
        {
            float[] v = line.SpeedProfile(spec, grip, braking);
            float time = 0f;
            for (int i = 0; i < line.Count; i++)
                time += line.SegmentLength[i] / Mathf.Max(1f, 0.5f * (v[i] + v[(i + 1) % line.Count]));
            return time;
        }
    }
}
