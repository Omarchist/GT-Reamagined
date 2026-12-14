using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using GTR.Career;
using GTR.Race;
using UnityEditor;
using UnityEngine;

namespace GTR.EditorTools.Weekend
{
    /// <summary>
    /// Checks the race weekend rules without playing them, and writes Logs/weekend_tests.txt:
    ///  1. the session order for every mix of practice and qualifying,
    ///  2. the grid from qualifying times (ties, drivers without a time, no qualifying at all),
    ///  3. the laps worked out for the AI when a session is ended early,
    ///  4. the menu's session-length choices,
    ///  5. career formats: every event and championship round, the plan each format makes,
    ///     and the pole bonus in a payout.
    ///   Unity -batchmode -nographics -quit -projectPath . -executeMethod GTR.EditorTools.Weekend.WeekendTests.RunBatch
    /// AI pace against the racing line's estimate (which the simulated laps start from) is in the AI tests.
    /// </summary>
    public static class WeekendTests
    {
        private static StringBuilder _report;
        private static int _passed, _failed;

        [MenuItem("GTR/Race Weekend/Run Weekend Tests", priority = 0)]
        public static void RunMenu() => Debug.Log(Run());

        public static void RunBatch() => Debug.Log(Run());

        public static string Run()
        {
            _report = new StringBuilder();
            _passed = _failed = 0;
            _report.AppendLine("GTR race weekend tests");
            _report.AppendLine();
            try
            {
                CheckSessions();
                CheckGrid();
                CheckSimulation();
                CheckChoices();
                CheckCareer();
            }
            catch (Exception e)
            {
                Check(false, $"exception: {e}");
            }
            finally
            {
                RaceWeekend.Clear();
            }

            _report.AppendLine();
            _report.AppendLine($"WEEKEND TESTS: {_passed} passed, {_failed} failed");
            string text = _report.ToString();
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "weekend_tests.txt"));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text);
            if (_failed > 0) Debug.LogError($"GTR: {_failed} weekend test(s) failed, see {path}");
            return text;
        }

        private static void Check(bool ok, string what)
        {
            if (ok) _passed++; else _failed++;
            _report.AppendLine($"  {(ok ? "ok  " : "FAIL")}  {what}");
        }

        private static void Section(string title)
        {
            _report.AppendLine();
            _report.AppendLine(title);
        }

        // ------------------------------------------------------------ 1. sessions

        private static void CheckSessions()
        {
            Section("1. Session order");
            foreach ((int practice, int qualifying, string expected) in new[]
            {
                (10, 10, "PRACTICE > QUALIFYING > RACE"),
                (0, 10, "QUALIFYING > RACE"),
                (10, 0, "PRACTICE > RACE"),
                (0, 0, "RACE"),
            })
            {
                var plan = new RacePlan { PracticeMinutes = practice, QualifyingMinutes = qualifying };
                var names = new List<string>();
                SessionKind kind = RaceWeekend.FirstSession(plan);
                names.Add(RaceWeekend.SessionName(kind));
                for (int guard = 0; kind != SessionKind.Race && guard < 5; guard++)
                {
                    kind = RaceWeekend.NextSession(plan, kind);
                    names.Add(RaceWeekend.SessionName(kind));
                }
                string got = string.Join(" > ", names);
                Check(got == expected, $"practice {practice}, qualifying {qualifying}: {got}");
            }

            var weekend = new RacePlan { PracticeMinutes = 3, QualifyingMinutes = 3, Laps = 2 };
            RaceWeekend.Begin(weekend);
            Check(RaceWeekend.Active && RaceWeekend.Session == SessionKind.Practice && RaceWeekend.Field == null, "Begin starts at practice with no field yet");
            RaceWeekend.Advance();
            Check(RaceWeekend.Session == SessionKind.Qualifying, "Advance goes to qualifying");
            RaceWeekend.Advance();
            Check(RaceWeekend.Session == SessionKind.Race, "then to the race");
            RaceWeekend.Advance();
            Check(RaceWeekend.Session == SessionKind.Race, "and stays on the race");
            RaceWeekend.Restart();
            Check(RaceWeekend.Session == SessionKind.Practice && RaceWeekend.QualifyingResults == null, "Restart goes back to practice and forgets the times");
            Check(weekend.Describe() == "Practice 3 min  ·  Qualifying 3 min  ·  Race 2 laps", $"plan reads \"{weekend.Describe()}\"");
            RaceWeekend.Clear();
            Check(!RaceWeekend.Active && RaceWeekend.PlayerGridPosition() == 0 && !RaceWeekend.PlayerOnPole, "Clear ends the weekend");
        }

        // ------------------------------------------------------------ 2. grid

        private static List<WeekendDriver> TestField(int ai)
        {
            var field = new List<WeekendDriver>();
            for (int i = 0; i < ai; i++) field.Add(new WeekendDriver { name = $"AI{i}", carId = "car", seed = i });
            field.Add(new WeekendDriver { name = "YOU", carId = "car", player = true });
            return field;
        }

        private static SessionEntry TimeOf(List<WeekendDriver> field, int index, float best) =>
            new SessionEntry { Driver = field[index], Best = best, Laps = best > 0f ? 3 : 0 };

        private static string Names(List<WeekendDriver> order)
        {
            var names = new List<string>();
            foreach (WeekendDriver d in order) names.Add(d.name);
            return string.Join(" ", names);
        }

        private static void CheckGrid()
        {
            Section("2. Grid from times");
            List<WeekendDriver> field = TestField(4); // AI0..AI3, YOU
            var random = new System.Random(1);

            var times = new List<SessionEntry>
            {
                TimeOf(field, 0, 84.2f), TimeOf(field, 1, 83.9f), TimeOf(field, 2, 0f), TimeOf(field, 3, 84.2f), TimeOf(field, 4, 83.5f),
            };
            string grid = Names(RaceWeekend.GridOrder(field, times, GridStart.Back, random));
            Check(grid == "YOU AI1 AI0 AI3 AI2", $"fastest first, a tie in field order, no time at the back: {grid}");

            times[4].Best = 0f;
            grid = Names(RaceWeekend.GridOrder(field, times, GridStart.Pole, random));
            Check(grid == "AI1 AI0 AI3 AI2 YOU", $"player without a time starts last: {grid}");

            // Times kept from an earlier scene load match by name when the driver objects differ.
            List<WeekendDriver> copy = TestField(4);
            var byName = new List<SessionEntry> { TimeOf(copy, 3, 80f), TimeOf(copy, 4, 81f) };
            grid = Names(RaceWeekend.GridOrder(field, byName, GridStart.Back, random));
            Check(grid == "AI3 YOU AI0 AI1 AI2", $"times match drivers by name: {grid}");

            grid = Names(RaceWeekend.GridOrder(field, null, GridStart.Back, random));
            Check(grid == "AI0 AI1 AI2 AI3 YOU", $"no times, back of grid: {grid}");
            grid = Names(RaceWeekend.GridOrder(field, null, GridStart.Pole, random));
            Check(grid == "YOU AI0 AI1 AI2 AI3", $"no times, pole: {grid}");
            var slots = new HashSet<int>();
            for (int i = 0; i < 200; i++)
                slots.Add(RaceWeekend.GridOrder(field, null, GridStart.Random, random).FindIndex(d => d.player));
            Check(slots.Count == field.Count, $"no times, random: the player turned up in {slots.Count} of {field.Count} slots");

            // The weekend's own state: qualifying wins over practice, pole is the fastest time.
            RaceWeekend.Begin(new RacePlan { PracticeMinutes = 5, QualifyingMinutes = 5 });
            RaceWeekend.Field = field;
            RaceWeekend.Record(SessionKind.Practice, new List<SessionEntry> { TimeOf(field, 4, 70f), TimeOf(field, 0, 75f) });
            Check(RaceWeekend.PlayerGridPosition() == 1 && !RaceWeekend.PlayerOnPole, "practice times set the grid until qualifying, but don't give pole");
            RaceWeekend.Record(SessionKind.Qualifying, new List<SessionEntry> { TimeOf(field, 2, 79f), TimeOf(field, 4, 80f), TimeOf(field, 0, 81f) });
            Check(RaceWeekend.PlayerGridPosition() == 2 && !RaceWeekend.PlayerOnPole, $"qualifying sets the grid: player P{RaceWeekend.PlayerGridPosition()}");
            RaceWeekend.Record(SessionKind.Qualifying, new List<SessionEntry> { TimeOf(field, 2, 79f), TimeOf(field, 4, 78.5f) });
            Check(RaceWeekend.PlayerGridPosition() == 1 && RaceWeekend.PlayerOnPole, "fastest in qualifying = pole");
            RaceWeekend.Clear();
        }

        // ------------------------------------------------------------ 3. simulated laps

        private static void CheckSimulation()
        {
            Section("3. Laps worked out when a session is ended early");
            Check(RaceWeekend.LapsLeft(0f, 80f, false) == 0, "no time left, no lap under way: 0 laps");
            Check(RaceWeekend.LapsLeft(0f, 80f, true) == 1, "no time left, a clean lap under way: it's finished (1)");
            Check(RaceWeekend.LapsLeft(300f, 80f, false) == 3, "5 minutes left at 1:20 a lap: 3 laps");
            Check(RaceWeekend.LapsLeft(300f, 80f, true) == 4, "...plus the one under way: 4");

            var random = new System.Random(7);
            Check(Mathf.Approximately(RaceWeekend.SimulateBest(81f, 80f, 0, random), 81f), "no laps: the best stays");
            Check(RaceWeekend.SimulateBest(0f, 80f, 0, random) == 0f, "no laps and no time: still no time");
            float one = RaceWeekend.SimulateBest(0f, 80f, 1, random);
            Check(one > 78f && one < 82f, $"one lap at 1:20 pace gives a time near it: {LapTimer.Format(one)}");
            Check(RaceWeekend.SimulateBest(70f, 80f, 5, random) == 70f, "a much faster real lap is kept");

            // Over many sessions: the best of 3 laps should be a little under the pace, never wildly.
            float sum = 0f, worst = 0f, bestOf = float.MaxValue;
            const int runs = 2000;
            for (int i = 0; i < runs; i++)
            {
                float t = RaceWeekend.SimulateBest(0f, 80f, 3, random);
                sum += t;
                worst = Mathf.Max(worst, t);
                bestOf = Mathf.Min(bestOf, t);
            }
            float mean = sum / runs;
            _report.AppendLine($"        best of 3 laps at 1:20.000 pace: mean {LapTimer.Format(mean)}, range {LapTimer.Format(bestOf)} .. {LapTimer.Format(worst)}");
            Check(mean < 80f && mean > 79.3f, "best of 3 is a few tenths under the pace on average");
            Check(bestOf > 78f && worst < 82f, "and always within 2.5% of it");
        }

        // ------------------------------------------------------------ 4. menu choices

        private static void CheckChoices()
        {
            Section("4. Session lengths in the menu");
            int[] practice = RaceWeekend.PracticeChoices;
            Check(practice[0] == 0 && RaceWeekend.QualifyingChoices[0] == 0, "both start with Off");
            Check(GameSession.Choice(practice, 7) == 5 || GameSession.Choice(practice, 7) == 10, $"a stored 7 snaps to a listed length ({GameSession.Choice(practice, 7)})");
            Check(GameSession.StepChoice(practice, practice[practice.Length - 1], 1) == 0, "stepping past the longest wraps to Off");
            Check(GameSession.StepChoice(practice, 0, -1) == practice[practice.Length - 1], "stepping back from Off wraps to the longest");
            Check(GameSession.StepChoice(practice, 5, 1) == 10, "5 > 10");
        }

        // ------------------------------------------------------------ 5. career

        private static void CheckCareer()
        {
            Section("5. Career formats");
            var events = new List<CareerEvent>(CareerCalendar.Events);
            foreach (CareerChampionship c in CareerCalendar.Championships)
            {
                events.AddRange(c.Rounds);
                foreach (CareerEvent round in c.Rounds)
                    if (round.Format != c.Format) Check(false, $"{round.Name} has the championship's format");
            }

            int weekends = 0;
            foreach (CareerEvent e in events)
            {
                bool ok = e.PracticeMinutes >= 1 && e.QualifyingMinutes >= 1 && e.PracticeMinutes <= 30 && e.QualifyingMinutes <= 20;
                if (!ok) Check(false, $"{e.Name}: practice {e.PracticeMinutes} min, qualifying {e.QualifyingMinutes} min");
                if (e.Format != WeekendFormat.RaceOnly)
                {
                    weekends++;
                    _report.AppendLine($"        {e.Name,-34} {RaceWeekend.FormatName(e.Format),-15} {CareerRun.PlanFor(e, e.Format).Describe()}");
                }
            }
            Check(weekends > 0, $"{weekends} of {events.Count} career races are weekends by default");

            CareerEvent gp = CareerCalendar.FindEvent("copperleaf_gp");
            if (gp != null)
            {
                RacePlan only = CareerRun.PlanFor(gp, WeekendFormat.RaceOnly);
                RacePlan quali = CareerRun.PlanFor(gp, WeekendFormat.QualifyingAndRace);
                RacePlan full = CareerRun.PlanFor(gp, WeekendFormat.FullWeekend);
                Check(only.PracticeMinutes == 0 && only.QualifyingMinutes == 0 && only.Grid == gp.Grid, "race only: no sessions, the event's grid");
                Check(quali.PracticeMinutes == 0 && quali.QualifyingMinutes == gp.QualifyingMinutes, $"qualify + race: {quali.Describe()}");
                Check(full.PracticeMinutes == gp.PracticeMinutes && full.QualifyingMinutes == gp.QualifyingMinutes, $"full weekend: {full.Describe()}");
                Check(full.Laps == gp.Laps && full.Opponents == gp.Opponents && full.Difficulty == gp.Difficulty
                      && full.Time == gp.Time && full.Weather == gp.Weather, "the plan keeps the event's race and conditions");
            }

            CareerEvent sunday = CareerCalendar.FindEvent("sunday_cup");
            if (sunday != null)
            {
                var profile = new CareerProfile();
                string car = CareerCalendar.StarterCars[0];
                profile.AddCar(car, "Test");
                // Well inside level 5, so neither payout crosses a level (level-up gifts pay credits too).
                profile.AddXp(CareerProgress.XpForLevel(5) + 100);
                var order = new List<(string name, string carId, bool player)>
                {
                    ("YOU", car, true), ("A", car, false), ("B", car, false), ("C", car, false),
                };
                int before = profile.credits;
                CareerResult noPole = CareerRun.Apply(profile, sunday, car, 1, order, false);
                int afterFirst = profile.credits;
                CareerResult pole = CareerRun.Apply(profile, sunday, car, 1, order, false, true);
                int expected = CareerProgress.PoleBonusFor(sunday);
                Check(noPole.PoleBonus == 0 && afterFirst - before == noPole.Prize, "no pole, no pole bonus");
                Check(pole.PoleBonus == expected && expected > 0 && profile.credits - afterFirst == pole.Prize + expected,
                    $"pole pays {CareerProgress.Credits(expected)} on top ({CareerProgress.PoleShare:P0} of the win)");
            }
        }
    }
}
