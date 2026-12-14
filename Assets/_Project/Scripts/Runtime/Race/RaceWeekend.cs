using System;
using System.Collections.Generic;
using GTR.AI;
using GTR.Weather;
using UnityEngine;

namespace GTR.Race
{
    /// <summary>The sessions of a race weekend, in order.</summary>
    public enum SessionKind
    {
        Practice,
        Qualifying,
        Race
    }

    /// <summary>How a career event is run.</summary>
    public enum WeekendFormat
    {
        /// <summary>Just the race, from the event's grid (usually the back).</summary>
        RaceOnly,
        /// <summary>Qualifying, then the race from the grid it sets.</summary>
        QualifyingAndRace,
        /// <summary>Practice, qualifying, then the race.</summary>
        FullWeekend
    }

    /// <summary>One driver of a weekend's field, kept the same through every session.</summary>
    [Serializable]
    public sealed class WeekendDriver
    {
        public string name;
        public string carId;
        /// <summary>Seeds the driver's personal pace spread, so they're as quick in the race as in qualifying.</summary>
        public int seed;
        public bool player;

        public override string ToString() => $"{name} ({carId})";
    }

    /// <summary>A driver's result in practice or qualifying.</summary>
    public sealed class SessionEntry
    {
        public WeekendDriver Driver;
        /// <summary>Best clean lap, seconds; 0 = no time.</summary>
        public float Best;
        public int Laps;
        /// <summary>Some of the driver's laps were worked out rather than driven (the session was ended early).</summary>
        public bool Simulated;
    }

    /// <summary>
    /// Everything a race (or a whole weekend) is set up with: the race itself, the field, the
    /// conditions and the session lengths. Made from the Sandbox settings or from a career event.
    /// </summary>
    public sealed class RacePlan
    {
        public int Laps = 3;
        public int Opponents = 5;
        public AIDifficulty Difficulty = AIDifficulty.Medium;
        public FieldChoice Field = FieldChoice.Similar;
        /// <summary>Where the player starts when no timed session sets the grid.</summary>
        public GridStart Grid = GridStart.Back;
        public TimeOfDay Time = TimeOfDay.Day;
        public WeatherKind Weather = WeatherKind.Dry;
        /// <summary>Index into <see cref="GameSession.ClockSpeeds"/>.</summary>
        public int ClockIndex;
        public bool ChangingWeather;
        /// <summary>Practice length in minutes (0 = no practice).</summary>
        public int PracticeMinutes;
        /// <summary>Qualifying length in minutes (0 = no qualifying).</summary>
        public int QualifyingMinutes;

        public float ClockSpeed => GameSession.ClockSpeeds[Mathf.Clamp(ClockIndex, 0, GameSession.ClockSpeeds.Length - 1)];

        public int MinutesFor(SessionKind kind) =>
            kind == SessionKind.Practice ? PracticeMinutes : kind == SessionKind.Qualifying ? QualifyingMinutes : 0;

        /// <summary>The Sandbox settings (quick race or race weekend).</summary>
        public static RacePlan FromSandbox(bool weekend)
        {
            return new RacePlan
            {
                Laps = GameSession.Laps,
                Opponents = GameSession.Opponents,
                Difficulty = GameSession.Difficulty,
                Field = GameSession.Field,
                Grid = weekend ? GridStart.Random : GameSession.Grid,
                Time = GameSession.TimeOfDay,
                Weather = GameSession.Weather,
                ClockIndex = GameSession.ClockSpeedIndex,
                ChangingWeather = GameSession.ChangingWeather,
                PracticeMinutes = weekend ? GameSession.PracticeMinutes : 0,
                QualifyingMinutes = weekend ? GameSession.QualifyingMinutes : 0,
            };
        }

        /// <summary>"Practice 5 min  ·  Qualifying 10 min  ·  Race 3 laps".</summary>
        public string Describe()
        {
            var parts = new List<string>();
            if (PracticeMinutes > 0) parts.Add($"Practice {PracticeMinutes} min");
            if (QualifyingMinutes > 0) parts.Add($"Qualifying {QualifyingMinutes} min");
            parts.Add($"Race {Laps} {(Laps == 1 ? "lap" : "laps")}");
            return string.Join("  ·  ", parts);
        }
    }

    /// <summary>
    /// Carries a race weekend from session to session. Each session is its own load of the track
    /// scene: <see cref="RaceSession"/> reads <see cref="Session"/> to know whether to run practice,
    /// qualifying or the race, and stores each session's times here. The field (drivers, cars and
    /// their pace spread) is picked in the first session and kept to the end. Qualifying sets the
    /// grid; without qualifying, practice times do; with neither the grid is random.
    /// The rules (grid order, simulated laps) are static functions so the tests can check them.
    /// </summary>
    public static class RaceWeekend
    {
        /// <summary>Session lengths offered in the menus, minutes (0 = off).</summary>
        public static readonly int[] PracticeChoices = { 0, 3, 5, 10, 15, 20, 30 };
        public static readonly int[] QualifyingChoices = { 0, 3, 5, 8, 10, 15, 20 };

        public static bool Active { get; private set; }
        public static RacePlan Plan { get; private set; }
        public static SessionKind Session { get; private set; } = SessionKind.Race;

        /// <summary>Everyone in the weekend, the player included. Null until the first session picks it.</summary>
        public static List<WeekendDriver> Field { get; set; }
        public static List<SessionEntry> PracticeResults { get; private set; }
        public static List<SessionEntry> QualifyingResults { get; private set; }

        /// <summary>The weather at the end of the last session, carried into the next when it can change.</summary>
        public static WeatherState? Weather { get; set; }

        /// <summary>Time of day and weather once a random pick has been made, so every session gets the same.</summary>
        public static TimeOfDay? ResolvedTime { get; set; }
        public static WeatherKind? ResolvedWeather { get; set; }

        /// <summary>Seeds the random grid (no timed session) once, so restarting the race keeps it.</summary>
        public static int GridSeed { get; private set; }

        public static void Begin(RacePlan plan)
        {
            Active = true;
            Plan = plan;
            Field = null;
            PracticeResults = null;
            QualifyingResults = null;
            Weather = null;
            ResolvedTime = null;
            ResolvedWeather = null;
            GridSeed = Environment.TickCount;
            Session = FirstSession(plan);
        }

        /// <summary>Back to the first session with the same settings and a new field.</summary>
        public static void Restart()
        {
            if (Plan != null) Begin(Plan);
        }

        public static void Clear()
        {
            Active = false;
            Plan = null;
            Field = null;
            PracticeResults = null;
            QualifyingResults = null;
            Weather = null;
            ResolvedTime = null;
            ResolvedWeather = null;
            Session = SessionKind.Race;
        }

        public static SessionKind FirstSession(RacePlan plan) =>
            plan.PracticeMinutes > 0 ? SessionKind.Practice
            : plan.QualifyingMinutes > 0 ? SessionKind.Qualifying
            : SessionKind.Race;

        /// <summary>The session after <paramref name="kind"/>, skipping any set to 0 minutes.</summary>
        public static SessionKind NextSession(RacePlan plan, SessionKind kind)
        {
            if (kind == SessionKind.Practice && plan.QualifyingMinutes > 0) return SessionKind.Qualifying;
            return SessionKind.Race;
        }

        /// <summary>Keeps a finished session's times.</summary>
        public static void Record(SessionKind kind, List<SessionEntry> results)
        {
            if (kind == SessionKind.Practice) PracticeResults = results;
            else if (kind == SessionKind.Qualifying) QualifyingResults = results;
        }

        /// <summary>Moves on to the next session (the caller reloads the track).</summary>
        public static void Advance()
        {
            if (Plan != null) Session = NextSession(Plan, Session);
        }

        /// <summary>The times that set the grid: qualifying, or practice when there was no qualifying.</summary>
        public static List<SessionEntry> GridTimes => QualifyingResults ?? PracticeResults;

        /// <summary>The race grid, pole first.</summary>
        public static List<WeekendDriver> GridOrder() =>
            GridOrder(Field, GridTimes, Plan != null ? Plan.Grid : GridStart.Random, new System.Random(GridSeed));

        /// <summary>
        /// The grid, pole first. With times: fastest first; drivers without a time go behind
        /// everyone who set one (AI in field order, the player last). Without times: the AI in
        /// field order with the player at the back, on pole or in a random slot.
        /// </summary>
        public static List<WeekendDriver> GridOrder(List<WeekendDriver> field, List<SessionEntry> times, GridStart start, System.Random random)
        {
            var order = new List<WeekendDriver>();
            if (field == null) return order;
            WeekendDriver player = field.Find(d => d.player);

            if (times == null)
            {
                foreach (WeekendDriver d in field) if (!d.player) order.Add(d);
                if (player != null)
                {
                    int slot = start == GridStart.Pole ? 0
                        : start == GridStart.Back ? order.Count
                        : random.Next(order.Count + 1);
                    order.Insert(slot, player);
                }
                return order;
            }

            var timed = new List<(WeekendDriver driver, float best, int index)>();
            for (int i = 0; i < field.Count; i++)
            {
                SessionEntry entry = times.Find(t => t.Driver == field[i] || (t.Driver != null && t.Driver.name == field[i].name && t.Driver.player == field[i].player));
                if (entry != null && entry.Best > 0f) timed.Add((field[i], entry.Best, i));
            }
            timed.Sort((a, b) =>
            {
                int byTime = a.best.CompareTo(b.best);
                return byTime != 0 ? byTime : a.index.CompareTo(b.index);
            });
            foreach (var t in timed) order.Add(t.driver);
            foreach (WeekendDriver d in field)
                if (!d.player && !order.Contains(d)) order.Add(d);
            if (player != null && !order.Contains(player)) order.Add(player);
            return order;
        }

        /// <summary>1-based grid slot of the player, or 0 when there's no weekend.</summary>
        public static int PlayerGridPosition()
        {
            if (!Active || Field == null) return 0;
            List<WeekendDriver> grid = GridOrder();
            return grid.FindIndex(d => d.player) + 1;
        }

        /// <summary>The player set the fastest time in qualifying.</summary>
        public static bool PlayerOnPole
        {
            get
            {
                if (!Active || QualifyingResults == null) return false;
                SessionEntry fastest = null;
                foreach (SessionEntry e in QualifyingResults)
                    if (e.Best > 0f && (fastest == null || e.Best < fastest.Best)) fastest = e;
                return fastest != null && fastest.Driver != null && fastest.Driver.player;
            }
        }

        public static string SessionName(SessionKind kind)
        {
            switch (kind)
            {
                case SessionKind.Practice: return "PRACTICE";
                case SessionKind.Qualifying: return "QUALIFYING";
                default: return "RACE";
            }
        }

        public static string FormatName(WeekendFormat format)
        {
            switch (format)
            {
                case WeekendFormat.QualifyingAndRace: return "Qualify + race";
                case WeekendFormat.FullWeekend: return "Full weekend";
                default: return "Race only";
            }
        }

        // ------------------------------------------------------------ simulated laps

        /// <summary>
        /// A driver's best lap after the laps they would still have done in a session ended early.
        /// Each lap is <paramref name="pace"/> with a ±0.6% spread (normal); the best of those and
        /// <paramref name="best"/> (0 = none yet) is returned, or 0 if there's still no time.
        /// </summary>
        public static float SimulateBest(float best, float pace, int laps, System.Random random)
        {
            if (pace <= 0f || laps <= 0) return best;
            float result = best;
            for (int i = 0; i < laps; i++)
            {
                float lap = pace * (1f + 0.006f * Gaussian(random));
                if (result <= 0f || lap < result) result = lap;
            }
            return result;
        }

        /// <summary>How many more timed laps fit: whole laps in the time left, plus a clean lap already under way.</summary>
        public static int LapsLeft(float timeLeft, float pace, bool lapUnderWay)
        {
            if (pace <= 0f) return 0;
            int laps = Mathf.FloorToInt(Mathf.Max(0f, timeLeft) / pace);
            return laps + (lapUnderWay ? 1 : 0);
        }

        private static float Gaussian(System.Random random)
        {
            double u1 = 1.0 - random.NextDouble();
            double u2 = random.NextDouble();
            return (float)(Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2));
        }

        /// <summary>A seed that stays the same for a name (championship drivers keep their pace between rounds).</summary>
        public static int StableSeed(string text)
        {
            unchecked
            {
                int hash = (int)2166136261;
                if (text != null)
                    foreach (char c in text) hash = (hash ^ c) * 16777619;
                return hash & 0x7fffffff;
            }
        }
    }
}
