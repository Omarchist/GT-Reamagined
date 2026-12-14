using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using GTR.Career;
using GTR.Race;
using GTR.Vehicles;
using UnityEditor;
using UnityEngine;

namespace GTR.EditorTools.Career
{
    /// <summary>
    /// Checks Career mode without playing it, and writes Logs/career_tests.txt:
    ///  1. the calendar data (every track, car and event is real and reachable),
    ///  2. the level curve,
    ///  3. payouts, level-up gifts, the dealership and a full championship on a test profile,
    ///  4. saving and loading (including a broken save falling back to the backup),
    ///  5. a progression run: how many races a steady driver needs for each level, and their credits.
    /// Never touches the player's own career (uses a temp save file).
    ///   Unity -batchmode -nographics -quit -projectPath . -executeMethod GTR.EditorTools.Career.CareerTests.RunBatch
    /// </summary>
    public static class CareerTests
    {
        private static StringBuilder _report;
        private static int _passed, _failed;

        [MenuItem("GTR/Career/Run Career Tests", priority = 0)]
        public static void RunMenu() => Debug.Log(Run());

        public static void RunBatch() => Debug.Log(Run());

        public static string Run()
        {
            _report = new StringBuilder();
            _passed = _failed = 0;
            _report.AppendLine("GTR career tests");
            _report.AppendLine();

            string previousOverride = CareerStore.PathOverride;
            string temp = Path.Combine(Path.GetTempPath(), $"gtr_career_test_{Guid.NewGuid():N}");
            Directory.CreateDirectory(temp);
            try
            {
                CarCatalog catalog = CarCatalog.Load();
                if (catalog == null || catalog.Cars.Count == 0)
                    return "GTR: no car catalog. Run GTR > Build Main Menu first.";

                CheckCalendar(catalog);
                CheckLevels();
                CheckProfile(catalog);
                CheckChampionship(catalog);
                CheckSaving(temp);
                Progression(catalog);
            }
            catch (Exception e)
            {
                Fail($"exception: {e}");
            }
            finally
            {
                CareerStore.PathOverride = previousOverride;
                try { Directory.Delete(temp, true); } catch { /* temp dir */ }
            }

            _report.AppendLine();
            _report.AppendLine($"CAREER TESTS: {_passed} passed, {_failed} failed");
            string text = _report.ToString();
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "career_tests.txt"));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text);
            if (_failed > 0) Debug.LogError($"GTR: {_failed} career test(s) failed, see {path}");
            return text;
        }

        private static void Check(bool ok, string what)
        {
            if (ok) _passed++; else _failed++;
            _report.AppendLine($"  {(ok ? "ok  " : "FAIL")}  {what}");
        }

        private static void Fail(string what) => Check(false, what);

        // ------------------------------------------------------------ 1. calendar

        private static void CheckCalendar(CarCatalog catalog)
        {
            _report.AppendLine("1. Calendar");
            TrackCatalog tracks = TrackCatalog.Load();
            var built = new HashSet<string>();
            if (tracks != null) foreach (TrackCatalog.Entry t in tracks.Tracks) built.Add(t.sceneName);

            var regionIds = new HashSet<string>();
            foreach (CareerRegion region in CareerCalendar.Regions)
            {
                Check(regionIds.Add(region.Id), $"region id {region.Id} is unique");
                foreach (CareerTrack track in region.Tracks)
                {
                    if (built.Contains(track.Scene)) Check(true, $"{region.Name}: {track.Scene} is in the track catalog (level {track.Level})");
                    else _report.AppendLine($"  warn  {region.Name}: {track.Scene} isn't built (GTR > Build Main Menu)");
                }
            }

            var ids = new HashSet<string>();
            var all = new List<CareerEvent>(CareerCalendar.Events);
            foreach (CareerChampionship c in CareerCalendar.Championships)
            {
                Check(ids.Add(c.Id), $"championship id {c.Id} is unique");
                Check(c.Rounds.Count >= 2, $"{c.Name} has {c.Rounds.Count} rounds");
                Check(string.IsNullOrEmpty(c.GiftCarId) || catalog.Find(c.GiftCarId) != null, $"{c.Name} prize car {c.GiftCarId} exists");
                all.AddRange(c.Rounds);
            }

            foreach (CareerEvent e in all)
            {
                Check(ids.Add(e.Id), $"event id {e.Id} is unique");
                Check(CareerCalendar.Region(e.RegionId) != null, $"{e.Name}: region {e.RegionId} exists");
                int trackLevel = CareerCalendar.TrackLevel(e.Scene);
                Check(trackLevel != int.MaxValue, $"{e.Name}: {e.Scene} belongs to a region");
                Check(e.Level >= trackLevel, $"{e.Name}: event level {e.Level} >= its track's level {trackLevel}");
                Check(e.Laps >= 1 && e.Opponents >= 1 && e.Opponents <= GameSession.MaxOpponents, $"{e.Name}: {e.Laps} laps, {e.Opponents} opponents");
                Check(e.Prize > 0 && e.Xp > 0, $"{e.Name}: pays {e.Prize} Cr / {e.Xp} XP for a win");
                List<CarSpec> pool = CareerRun.Pool(e.Rules);
                Check(pool.Count >= 1, $"{e.Name}: {pool.Count} catalog cars allowed ({e.Rules.Describe()})");
                string reachable = ReachableCar(catalog, e.Rules, e.Level);
                Check(reachable != null, $"{e.Name}: a car you can have by level {e.Level} qualifies ({reachable ?? "none"})");
            }

            foreach (string id in CareerCalendar.StarterCars)
                Check(catalog.Find(id) != null, $"starter car {id} exists");
            for (int level = 2; level <= CareerProgress.MaxLevel; level++)
            {
                LevelReward reward = CareerCalendar.RewardFor(level);
                if (!string.IsNullOrEmpty(reward.CarId))
                    Check(catalog.Find(reward.CarId) != null, $"level {level} gift car {reward.CarId} exists");
            }

            _report.AppendLine();
            _report.AppendLine($"  {"Car",-28} {"price",10} {"on sale",8}");
            foreach (CarSpec spec in catalog.Cars)
            {
                CarDeal deal = CareerCalendar.DealFor(spec);
                _report.AppendLine($"  {spec.DisplayName,-28} {deal.Price,10:#,0} {"Lv " + deal.Level,8}");
                Check(deal.Price > 0 && deal.Level >= 1, $"{spec.DisplayName} has a price");
            }
            _report.AppendLine();
        }

        /// <summary>A car allowed in by the rules that a career can have by a level: a starter, a gift or on sale.</summary>
        private static string ReachableCar(CarCatalog catalog, CarRules rules, int level)
        {
            foreach (CarSpec spec in catalog.Cars)
            {
                if (!rules.Allows(spec)) continue;
                if (Array.IndexOf(CareerCalendar.StarterCars, spec.id) >= 0) return spec.DisplayName + " (starter)";
                if (CareerCalendar.DealFor(spec).Level <= level) return spec.DisplayName + " (dealership)";
                for (int l = 2; l <= level; l++)
                    if (CareerCalendar.RewardFor(l).CarId == spec.id) return spec.DisplayName + $" (level {l} gift)";
            }
            return null;
        }

        // ------------------------------------------------------------ 2. levels

        private static void CheckLevels()
        {
            _report.AppendLine("2. Levels");
            bool increasing = true, roundTrip = true;
            var line = new StringBuilder("  XP to reach:");
            for (int level = 2; level <= CareerProgress.MaxLevel; level++)
            {
                int xp = CareerProgress.XpForLevel(level);
                if (xp <= CareerProgress.XpForLevel(level - 1)) increasing = false;
                if (CareerProgress.LevelForXp(xp) != level || CareerProgress.LevelForXp(xp - 1) != level - 1) roundTrip = false;
                if (level <= 16 || level % 5 == 0) line.Append($" L{level} {xp:#,0}");
            }
            _report.AppendLine(line.ToString());
            Check(increasing, "XP per level always goes up");
            Check(roundTrip, "LevelForXp matches XpForLevel at every boundary");
            Check(CareerProgress.LevelForXp(int.MaxValue / 2) == CareerProgress.MaxLevel, $"level stops at {CareerProgress.MaxLevel}");
            _report.AppendLine();
        }

        // ------------------------------------------------------------ 3. profile rules

        private static List<(string name, string carId, bool player)> Order(string playerCar, int playerPosition, int cars, string aiCar)
        {
            var order = new List<(string, string, bool)>();
            for (int i = 1; i <= cars; i++)
                order.Add(i == playerPosition ? ("YOU", playerCar, true) : (RaceDirector.DriverName(i), aiCar, false));
            return order;
        }

        private static void CheckProfile(CarCatalog catalog)
        {
            _report.AppendLine("3. Payouts, gifts and the dealership");
            string starter = CareerCalendar.StarterCars[0];
            CareerProfile p = CareerProfile.New(starter);
            Check(p.level == 1 && p.credits == CareerCalendar.StartingCredits && p.garage.Count == 1 && p.currentCarId == starter,
                $"a new career: level 1, {p.credits} Cr, the {starter}");

            CareerEvent sunday = CareerCalendar.FindEvent("sunday_cup");
            Check(sunday != null && p.EventUnlocked(sunday), "Sunday Cup is open at level 1");
            CareerEvent gp = CareerCalendar.FindEvent("copperleaf_gp");
            Check(gp != null && !p.EventUnlocked(gp), "Copperleaf Grand Prix is locked at level 1");

            int credits = p.credits;
            CareerResult win = CareerRun.Apply(p, sunday, starter, 1, Order(starter, 1, 6, starter), true);
            int expected = sunday.Prize + Mathf.RoundToInt(sunday.Prize * CareerProgress.CleanBonus / 50f) * 50;
            Check(p.credits == credits + expected, $"clean win pays {expected} Cr (prize + {CareerProgress.CleanBonus:P0})");
            Check(win.FirstWin && p.FindRecord(sunday.Id).best == 1, "first win is recorded");
            CareerResult fourth = CareerRun.Apply(p, sunday, starter, 4, Order(starter, 4, 6, starter), false);
            Check(fourth.Prize == sunday.PrizeFor(4) && fourth.CleanBonus == 0 && !fourth.FirstWin, $"P4 with a reset pays {fourth.Prize} Cr, no bonus");
            Check(p.FindRecord(sunday.Id).best == 1 && p.FindRecord(sunday.Id).starts == 2, "best result stays P1 over 2 starts");

            // Level-ups: climb to level 5 and check the gifts arrive once.
            CareerProfile q = CareerProfile.New(starter);
            List<string> lines = q.AddXp(CareerProgress.XpForLevel(5));
            Check(q.level == 5, $"XP for level 5 reaches level 5 (got {q.level})");
            string gift3 = CareerCalendar.RewardFor(3).CarId, gift5 = CareerCalendar.RewardFor(5).CarId;
            Check(string.IsNullOrEmpty(gift3) || q.Owns(gift3), $"level 3 gift ({gift3}) is in the garage");
            Check(string.IsNullOrEmpty(gift5) || q.Owns(gift5), $"level 5 gift ({gift5}) is in the garage");
            int garage = q.garage.Count;
            q.AddXp(1);
            Check(q.garage.Count == garage, "no gift twice");
            Check(lines.Exists(l => l.StartsWith("New region")), "a region opens on the way to level 5 (" + string.Join(" | ", lines) + ")");

            // Gift of a car already owned pays its price.
            CarSpec owned = catalog.Find(starter);
            int before = q.credits;
            q.GiftCar(starter, "Test gift");
            Check(q.credits == before + CareerCalendar.DealFor(owned).Price, "a gift car you already own pays its price instead");

            // Dealership.
            CarSpec expensive = null;
            foreach (CarSpec spec in catalog.Cars)
                if (expensive == null || CareerCalendar.DealFor(spec).Price > CareerCalendar.DealFor(expensive).Price) expensive = spec;
            Check(q.CanBuy(expensive) == CareerProfile.BuyResult.NeedsLevel || q.CanBuy(expensive) == CareerProfile.BuyResult.NotEnoughCredits,
                $"the {expensive.DisplayName} can't be bought at level 5 with {q.credits} Cr");
            CarSpec cheap = null;
            foreach (CarSpec spec in catalog.Cars)
                if (!q.Owns(spec.id) && CareerCalendar.DealFor(spec).Level <= q.level && (cheap == null || CareerCalendar.DealFor(spec).Price < CareerCalendar.DealFor(cheap).Price)) cheap = spec;
            if (cheap != null)
            {
                q.credits = CareerCalendar.DealFor(cheap).Price;
                Check(q.Buy(cheap) == CareerProfile.BuyResult.Bought && q.credits == 0 && q.Owns(cheap.id), $"buying the {cheap.DisplayName} takes exactly its price");
                Check(q.Buy(cheap) == CareerProfile.BuyResult.AlreadyOwned, "can't buy the same car twice");
            }
            _report.AppendLine();
        }

        private static void CheckChampionship(CarCatalog catalog)
        {
            _report.AppendLine("4. A championship from start to finish");
            CareerChampionship champ = CareerCalendar.Championships[0];
            string car = CareerCalendar.StarterCars[0];
            CareerProfile p = CareerProfile.New(car);
            p.AddXp(CareerProgress.XpForLevel(champ.Level));
            Check(p.ChampionshipUnlocked(champ), $"{champ.Name} opens at level {champ.Level}");

            int creditsBefore = 0;
            CareerResult last = null;
            for (int round = 0; round < champ.Rounds.Count; round++)
            {
                creditsBefore = p.credits;
                // Win every round; the AI order stays the same.
                last = CareerRun.Apply(p, champ.Rounds[round], car, 1, Order(car, 1, champ.Opponents + 1, car), true);
                ChampionshipRecord record = p.FindChampionship(champ.Id);
                if (round < champ.Rounds.Count - 1)
                {
                    Check(record.nextRound == round + 1 && last.NextRound == champ.Rounds[round + 1], $"after round {round + 1} the next round is {round + 2}");
                    Check(record.entrants.Count == champ.Opponents + 1, $"the field of {record.entrants.Count} is kept");
                    Check(record.PlayerPosition() == 1, $"leading on {record.Standings()[0].points} points");
                }
            }
            ChampionshipRecord done = p.FindChampionship(champ.Id);
            Check(last != null && last.ChampionshipOver && last.ChampionshipPosition == 1, "champion after the last round");
            Check(last.Standings[0].player && last.Standings[0].points == 10 * champ.Rounds.Count, $"{last.Standings[0].points} points from {champ.Rounds.Count} wins");
            Check(done.titles == 1 && done.best == 1 && !done.InProgress && done.entrants.Count == 0, "title recorded and the series reset for another go");
            Check(string.IsNullOrEmpty(champ.GiftCarId) || p.Owns(champ.GiftCarId), $"prize car {champ.GiftCarId} is in the garage");
            Check(p.credits >= creditsBefore + champ.Bonus[0], $"champion's bonus {champ.Bonus[0]} Cr paid");
            _report.AppendLine();
        }

        // ------------------------------------------------------------ 4. saving

        private static void CheckSaving(string dir)
        {
            _report.AppendLine("5. Saving and loading");
            string path = Path.Combine(dir, "career.json");
            CareerStore.PathOverride = path;
            Check(!CareerStore.HasCareer, "no career in an empty folder");

            CareerProfile p = CareerStore.StartNew(CareerCalendar.StarterCars[1]);
            p.AddXp(CareerProgress.XpForLevel(4));
            p.credits = 123456;
            p.Championship("clubman").nextRound = 2;
            p.Championship("clubman").entrants.Add(new ChampionshipEntrant { name = "YOU", player = true, points = 18 });
            CareerStore.Save();
            CareerStore.Save(); // a second save leaves a backup behind

            CareerStore.Reload();
            CareerProfile loaded = CareerStore.Current;
            Check(loaded != null && loaded.level == 4 && loaded.credits == 123456 && loaded.garage.Count == p.garage.Count,
                $"level, credits and {p.garage.Count} cars come back");
            Check(loaded != null && loaded.FindChampionship("clubman")?.nextRound == 2 && loaded.FindChampionship("clubman").entrants[0].points == 18,
                "a championship in progress comes back");

            File.WriteAllText(path, "{ this is not json");
            CareerStore.Reload();
            Check(CareerStore.Current != null && CareerStore.Current.credits == 123456, "a broken save falls back to the backup");

            CareerStore.Delete();
            CareerStore.Reload();
            Check(!CareerStore.HasCareer && !File.Exists(path), "starting over deletes the save");
            _report.AppendLine();
        }

        // ------------------------------------------------------------ 5. progression

        /// <summary>
        /// A steady driver: always enters the open event or championship round paying the most XP,
        /// finishes 1st, 2nd, 3rd in turn, clean every other race, and buys the next car up when it
        /// can afford it. Prints when each level arrives.
        /// </summary>
        private static void Progression(CarCatalog catalog)
        {
            _report.AppendLine("6. Progression (steady driver: P1, P2, P3 in turn, clean every other race)");
            _report.AppendLine($"  {"Level",5} {"races",6} {"hours",6} {"credits",10}  cars");
            CareerProfile p = CareerProfile.New(CareerCalendar.StarterCars[1]);
            int races = 0;
            float minutes = 0f;
            int reportedLevel = 1;
            var champRound = new Dictionary<string, int>();

            while (p.level < 20 && races < 600)
            {
                CareerEvent best = null;
                foreach (CareerEvent e in CareerCalendar.Events)
                    if (p.EventUnlocked(e) && p.EligibleCars(e.Rules).Count > 0 && (best == null || e.Xp > best.Xp)) best = e;
                foreach (CareerChampionship c in CareerCalendar.Championships)
                {
                    if (!p.ChampionshipUnlocked(c) || p.EligibleCars(c.Rules).Count == 0) continue;
                    ChampionshipRecord record = p.FindChampionship(c.Id);
                    CareerEvent round = c.Rounds[record != null ? record.nextRound : 0];
                    if (best == null || round.Xp > best.Xp) best = round;
                }
                if (best == null) { Fail("progression got stuck: nothing to enter"); break; }

                string car = p.EligibleCars(best.Rules)[0].id;
                int place = races % 3 + 1;
                CareerRun.Apply(p, best, car, place, Order(car, place, best.Opponents + 1, car), races % 2 == 0);
                races++;
                float km = Mathf.Max(0.6f, CareerCalendar.TrackLengthKm(best.Scene));
                minutes += best.Laps * km / 2.0f + 1.5f; // about 2 km a minute, plus menus

                // Buy the most powerful car on sale that leaves 10,000 Cr.
                CarSpec buy = null;
                foreach (CarSpec spec in catalog.Cars)
                {
                    if (p.CanBuy(spec) != CareerProfile.BuyResult.Bought) continue;
                    if (p.credits - CareerCalendar.DealFor(spec).Price < 10000) continue;
                    if (buy == null || spec.peakPowerPS > buy.peakPowerPS) buy = spec;
                }
                if (buy != null) p.Buy(buy);

                while (reportedLevel < p.level)
                {
                    reportedLevel++;
                    _report.AppendLine($"  {reportedLevel,5} {races,6} {minutes / 60f,6:0.0} {p.credits,10:#,0}  {p.garage.Count}");
                }
            }
            Check(p.level >= 10, $"a steady driver reaches level 10 within {races} races");
            _report.AppendLine();
        }
    }
}
