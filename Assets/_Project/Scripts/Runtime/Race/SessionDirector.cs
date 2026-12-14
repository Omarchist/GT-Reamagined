using System;
using System.Collections.Generic;
using GTR.AI;
using GTR.Tracks;
using GTR.Weather;
using UnityEngine;

namespace GTR.Race
{
    /// <summary>
    /// Runs a timed practice or qualifying session: everyone is let go after a short hold, the
    /// session clock runs down, and each car's best clean lap counts (a lap with a reset doesn't).
    /// When the clock reaches zero the chequered flag is out: a lap already under way may still be
    /// finished, and the session is over for each car when it next crosses the line. It ends for
    /// the player there (or straight away if they weren't on a clean lap).
    /// The player can also end it early from the pause menu: the AI then gets the laps it would
    /// still have done, worked out from its pace (see <see cref="RaceWeekend.SimulateBest"/>).
    /// </summary>
    public class SessionDirector : MonoBehaviour
    {
        public enum Phase { Starting, Running, Flag, Over }

        private const float HoldSeconds = 2f;
        /// <summary>
        /// AI lap times against the speed profile they plan with, until one of them sets a real time
        /// this session (then that ratio is used). Traffic, line wander and the throttle make up the gap.
        /// </summary>
        public const float DefaultPaceFactor = 1.04f;

        private readonly List<RaceEntrant> _entrants = new List<RaceEntrant>();
        private readonly List<RaceEntrant> _standings = new List<RaceEntrant>();
        private float _length;
        private float _hold;
        private float _startTime;
        private bool _oneMinuteCalled;
        private TrackInfo _track;

        public SessionKind Kind { get; private set; }
        public Phase State { get; private set; } = Phase.Starting;
        public IReadOnlyList<RaceEntrant> Entrants => _entrants;
        /// <summary>Entrants by best lap, fastest first; those without a time after them.</summary>
        public IReadOnlyList<RaceEntrant> Standings => _standings;
        public RaceEntrant Player { get; private set; }
        public float Length => _length;
        /// <summary>Seconds left on the session clock.</summary>
        public float TimeLeft => State == Phase.Starting ? _length : Mathf.Max(0f, _length - (GameClock.Now - _startTime));
        public bool FlagOut => State == Phase.Flag || State == Phase.Over;

        /// <summary>"PRACTICE", "GO!", "1 MINUTE", "CHEQUERED FLAG" and lap news for the HUD.</summary>
        public event Action<string> Announce;
        /// <summary>The session is over for the player: show the results.</summary>
        public event Action Over;

        public void Begin(SessionKind kind, float seconds, IEnumerable<RaceEntrant> entrants, TrackInfo track)
        {
            Kind = kind;
            _length = Mathf.Max(30f, seconds);
            _track = track;
            _entrants.Clear();
            _entrants.AddRange(entrants);
            foreach (RaceEntrant e in _entrants)
            {
                RaceEntrant entrant = e;
                if (e.IsPlayer) Player = e;
                e.Car.Held = true;
                e.Laps.LapCompleted += (time, valid, best) => OnLap(entrant, time, valid);
            }
            _hold = HoldSeconds;
            State = Phase.Starting;
            UpdateStandings();
            Announce?.Invoke(RaceWeekend.SessionName(kind));
        }

        private void Update()
        {
            switch (State)
            {
                case Phase.Starting:
                    _hold -= Time.deltaTime;
                    if (_hold <= 0f) Go();
                    break;
                case Phase.Running:
                    if (!_oneMinuteCalled && _length > 90f && TimeLeft <= 60f)
                    {
                        _oneMinuteCalled = true;
                        Announce?.Invoke("1 MINUTE LEFT");
                    }
                    if (TimeLeft <= 0f) Flag();
                    break;
            }
        }

        private void FixedUpdate()
        {
            if (_entrants.Count > 0 && State != Phase.Over) UpdateStandings();
        }

        private void Go()
        {
            State = Phase.Running;
            _startTime = GameClock.Now;
            foreach (RaceEntrant e in _entrants) e.Car.Held = false;
            Announce?.Invoke("GO!");
        }

        private void Flag()
        {
            State = Phase.Flag;
            foreach (RaceEntrant e in _entrants) e.LapsAtLeaderFinish = e.Laps.LapsCompleted;
            Announce?.Invoke("CHEQUERED FLAG");
            // Not on a clean lap: nothing left to gain, the session is over for the player now.
            if (Player != null && !(Player.Laps.LapRunning && Player.Laps.LapValid)) EndNow();
        }

        private void OnLap(RaceEntrant e, float lapTime, bool valid)
        {
            if (State == Phase.Starting || State == Phase.Over || e.Finished) return;
            bool improved = valid && (e.BestLap <= 0f || lapTime < e.BestLap);
            if (improved) e.BestLap = lapTime;
            UpdateStandings();

            if (e.IsPlayer)
            {
                string time = LapTimer.Format(lapTime);
                if (!valid) Announce?.Invoke($"LAP {time}  NOT COUNTED");
                else if (improved) Announce?.Invoke($"BEST {time}  P{e.Position}");
                else Announce?.Invoke($"LAP {time}");
            }

            if (State == Phase.Flag)
            {
                e.Finished = true;
                if (e.IsPlayer) EndNow();
            }
        }

        /// <summary>
        /// Ends the session now. The AI gets the laps it would still have done (whole laps in the
        /// time left, plus a clean lap already under way), each worked out from its pace.
        /// </summary>
        public void EndNow()
        {
            if (State == Phase.Over) return;
            if (State == Phase.Starting) _startTime = GameClock.Now;
            float timeLeft = TimeLeft;
            float paceFactor = PaceFactor();
            var random = new System.Random(Environment.TickCount);
            foreach (RaceEntrant e in _entrants)
            {
                if (e.IsPlayer || e.Finished) continue;
                bool underWay = e.Laps.LapRunning && e.Laps.LapValid
                                && (State != Phase.Flag || e.Laps.LapsCompleted == e.LapsAtLeaderFinish);
                float pace = e.BestLap > 0f ? e.BestLap * 1.004f : Estimate(e) * paceFactor;
                int laps = RaceWeekend.LapsLeft(timeLeft, pace, underWay);
                float best = RaceWeekend.SimulateBest(e.BestLap, pace, laps, random);
                if (best != e.BestLap) e.Simulated = true;
                e.BestLap = best;
            }
            State = Phase.Over;
            UpdateStandings();
            Over?.Invoke();
        }

        /// <summary>The AI's lap times this session against their planned pace, or the default before anyone has set a time.</summary>
        private float PaceFactor()
        {
            float sum = 0f;
            int count = 0;
            foreach (RaceEntrant e in _entrants)
            {
                if (e.IsPlayer || e.BestLap <= 0f || e.Simulated) continue;
                float estimate = Estimate(e);
                if (estimate <= 0f) continue;
                sum += e.BestLap / estimate;
                count++;
            }
            return count > 0 ? Mathf.Clamp(sum / count, 0.95f, 1.25f) : DefaultPaceFactor;
        }

        /// <summary>The lap an AI driver plans for: its car on the racing line at its skill, for the grip the track has now.</summary>
        private float Estimate(RaceEntrant e)
        {
            if (e.Car == null || e.Car.Spec == null || _track == null) return 0f;
            RacingLine line = RacingLine.For(_track);
            if (line == null || line.Count < 8) return 0f;
            AISkill skill = e.Driver != null ? e.Driver.Skill : AISkill.For(AIDifficulty.Medium);
            float grip = Mathf.Round(TrackConditions.RacingGripFactor() * 50f) / 50f;
            return RaceDirector.EstimateLap(line, e.Car.Spec, skill.grip * grip, skill.braking * grip);
        }

        private void UpdateStandings()
        {
            _standings.Clear();
            _standings.AddRange(_entrants);
            _standings.Sort(Compare);
            for (int i = 0; i < _standings.Count; i++) _standings[i].Position = i + 1;
        }

        private int Compare(RaceEntrant a, RaceEntrant b)
        {
            bool aTimed = a.BestLap > 0f, bTimed = b.BestLap > 0f;
            if (aTimed != bTimed) return aTimed ? -1 : 1;
            if (aTimed)
            {
                int byTime = a.BestLap.CompareTo(b.BestLap);
                if (byTime != 0) return byTime;
            }
            return _entrants.IndexOf(a).CompareTo(_entrants.IndexOf(b));
        }

        /// <summary>Gap to the fastest lap for the results, e.g. "+0.412", or "no time".</summary>
        public string GapText(RaceEntrant e)
        {
            if (e.BestLap <= 0f) return "no time";
            RaceEntrant fastest = _standings.Count > 0 ? _standings[0] : null;
            if (fastest == null || fastest == e || fastest.BestLap <= 0f) return string.Empty;
            return $"+{e.BestLap - fastest.BestLap:0.000}";
        }

        /// <summary>Session clock for the HUD, "4:59".</summary>
        public static string ClockText(float seconds)
        {
            int s = Mathf.CeilToInt(Mathf.Max(0f, seconds));
            return $"{s / 60}:{s % 60:00}";
        }

        /// <summary>The session's times, to keep for the next session's grid.</summary>
        public List<SessionEntry> Results()
        {
            var results = new List<SessionEntry>();
            foreach (RaceEntrant e in _standings)
                results.Add(new SessionEntry { Driver = e.Entry, Best = e.BestLap, Laps = e.Laps.LapsCompleted, Simulated = e.Simulated });
            return results;
        }
    }
}
