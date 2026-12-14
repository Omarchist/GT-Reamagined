using System.Collections.Generic;
using GTR.AI;
using GTR.Race;
using GTR.Vehicles;
using GTR.Weather;
using UnityEngine;

namespace GTR.Career
{
    /// <summary>
    /// Everything Career mode offers, as data: regions and the levels that open their tracks,
    /// single events, championships, level-up rewards, starter cars and dealership prices.
    /// All names are made up. To add a track later, add it to a region (or a new region) and give
    /// it some events; nothing else needs to change. Checked by GTR > Career > Run Career Tests.
    /// </summary>
    public static class CareerCalendar
    {
        public const string CopperleafEast = "CopperleafHills_East";
        public const string CopperleafWest = "CopperleafHills_West";
        public const string CopperleafOriginal = "CopperleafHills_Original";
        public const string CopperleafGP = "CopperleafHills_GP";
        public const string SaltwindHarbour = "SaltwindBay_Harbour";
        public const string SaltwindGP = "SaltwindBay_GP";
        public const string RedMesaOval = "RedMesaSpeedway_Oval";
        public const string RedMesaRoad = "RedMesaSpeedway_Road Course";
        public const string TestOval = "TestTrack";

        public const int StartingCredits = 15000;

        /// <summary>The free first car is one of these.</summary>
        public static readonly string[] StarterCars = { "hoshiro_pico_13", "peyrac_vif_19", "ashcombe_kestrel" };

        public static readonly List<CareerRegion> Regions = new List<CareerRegion>
        {
            new CareerRegion
            {
                Id = "copperleaf", Name = "Copperleaf Valley", Level = 1,
                Blurb = "Wooded hills, a ridge tunnel and four ways round them.",
            }
            .Track(CopperleafEast, 1)
            .Track(CopperleafWest, 1)
            .Track(CopperleafOriginal, 2)
            .Track(CopperleafGP, 4),

            new CareerRegion
            {
                Id = "proving", Name = "Proving Grounds", Level = 3,
                Blurb = "The factory test oval, opened up for flat-out club racing.",
            }
            .Track(TestOval, 3),

            new CareerRegion
            {
                Id = "saltwind", Name = "Saltwind Coast", Level = 4,
                Blurb = "Summer by the sea: the promenade, a lighthouse headland and the old town.",
            }
            .Track(SaltwindHarbour, 4)
            .Track(SaltwindGP, 6),

            new CareerRegion
            {
                Id = "redmesa", Name = "Red Mesa", Level = 7,
                Blurb = "A desert speedway under the mesas: banked and flat out, or twisting through the infield.",
            }
            .Track(RedMesaOval, 7)
            .Track(RedMesaRoad, 8),
        };

        private static readonly CarRules Max150 = new CarRules { MaxPowerPS = 150f };
        private static readonly CarRules Max160 = new CarRules { MaxPowerPS = 160f };
        private static readonly CarRules Max250 = new CarRules { MaxPowerPS = 250f };
        private static readonly CarRules Max300 = new CarRules { MaxPowerPS = 300f };
        private static readonly CarRules Max350 = new CarRules { MaxPowerPS = 350f };
        private static readonly CarRules Max400 = new CarRules { MaxPowerPS = 400f };

        public static readonly List<CareerEvent> Events = new List<CareerEvent>
        {
            // ---- Copperleaf Valley
            new CareerEvent
            {
                Id = "sunday_cup", Name = "Sunday Cup", RegionId = "copperleaf", Scene = CopperleafEast, Level = 1,
                Laps = 2, Opponents = 5, Difficulty = AIDifficulty.Easy, Rules = Max150, Prize = 5000, Xp = 600,
            },
            new CareerEvent
            {
                Id = "front_drive_trophy", Name = "Front-Drive Trophy", RegionId = "copperleaf", Scene = CopperleafWest, Level = 1,
                Laps = 2, Opponents = 5, Difficulty = AIDifficulty.Easy,
                Rules = new CarRules { MaxPowerPS = 150f, Layouts = new[] { DriveLayout.FF } }, Prize = 5500, Xp = 650,
            },
            new CareerEvent
            {
                Id = "autumn_trophy", Name = "Autumn Trophy", RegionId = "copperleaf", Scene = CopperleafOriginal, Level = 2,
                Laps = 3, Opponents = 7, Difficulty = AIDifficulty.Medium, Rules = Max160, Weather = WeatherKind.Overcast,
                Prize = 8000, Xp = 900,
            },
            new CareerEvent
            {
                Id = "lightweight_challenge", Name = "Lightweight Challenge", RegionId = "copperleaf", Scene = CopperleafOriginal, Level = 3,
                Laps = 3, Opponents = 7, Difficulty = AIDifficulty.Medium, Rules = new CarRules { MaxWeightKg = 1100f },
                Prize = 10000, Xp = 1100,
            },
            new CareerEvent
            {
                Id = "touring_trophy", Name = "Touring Car Trophy", RegionId = "copperleaf", Scene = CopperleafGP, Level = 4,
                Laps = 3, Opponents = 7, Difficulty = AIDifficulty.Medium, Rules = Max250, Prize = 14000, Xp = 1500,
            },
            new CareerEvent
            {
                Id = "twilight_300", Name = "Twilight 300", RegionId = "copperleaf", Scene = CopperleafEast, Level = 5,
                Laps = 5, Opponents = 7, Difficulty = AIDifficulty.Medium, Rules = Max300, Time = TimeOfDay.Dusk, ClockIndex = 3,
                Prize = 16000, Xp = 1700,
                Format = WeekendFormat.QualifyingAndRace,
            },
            new CareerEvent
            {
                Id = "rain_masters", Name = "Rain Masters", RegionId = "copperleaf", Scene = CopperleafWest, Level = 6,
                Laps = 4, Opponents = 7, Difficulty = AIDifficulty.Hard, Rules = Max350, Weather = WeatherKind.HeavyRain,
                Prize = 22000, Xp = 2200,
                Format = WeekendFormat.QualifyingAndRace,
            },
            new CareerEvent
            {
                Id = "rear_drive_masters", Name = "Rear-Drive Masters", RegionId = "copperleaf", Scene = CopperleafGP, Level = 7,
                Laps = 4, Opponents = 7, Difficulty = AIDifficulty.Hard,
                Rules = new CarRules { Layouts = new[] { DriveLayout.FR, DriveLayout.MR }, RoadCarsOnly = true },
                Prize = 26000, Xp = 2600,
                Format = WeekendFormat.QualifyingAndRace,
            },
            new CareerEvent
            {
                Id = "night_enduro", Name = "Copperleaf Night Enduro", RegionId = "copperleaf", Scene = CopperleafGP, Level = 9,
                Laps = 8, Opponents = 7, Difficulty = AIDifficulty.Hard, Rules = Max350, Time = TimeOfDay.Night, ClockIndex = 2,
                ChangingWeather = true, Prize = 42000, Xp = 4200,
                Format = WeekendFormat.FullWeekend, PracticeMinutes = 10, QualifyingMinutes = 8,
            },
            new CareerEvent
            {
                Id = "supercar_showdown", Name = "Supercar Showdown", RegionId = "copperleaf", Scene = CopperleafGP, Level = 11,
                Laps = 5, Opponents = 7, Difficulty = AIDifficulty.Hard, Rules = new CarRules { RoadCarsOnly = true },
                Time = TimeOfDay.Dusk, Prize = 60000, Xp = 5000,
                Format = WeekendFormat.FullWeekend, PracticeMinutes = 5, QualifyingMinutes = 8,
            },
            new CareerEvent
            {
                Id = "copperleaf_gp", Name = "Copperleaf Grand Prix", RegionId = "copperleaf", Scene = CopperleafGP, Level = 14,
                Laps = 6, Opponents = 7, Difficulty = AIDifficulty.Expert, Prize = 90000, Xp = 7000,
                Format = WeekendFormat.FullWeekend, PracticeMinutes = 10, QualifyingMinutes = 10,
            },

            // ---- Saltwind Coast
            new CareerEvent
            {
                Id = "harbour_sprint", Name = "Harbour Sprint", RegionId = "saltwind", Scene = SaltwindHarbour, Level = 4,
                Laps = 3, Opponents = 7, Difficulty = AIDifficulty.Medium, Rules = Max250, Prize = 13000, Xp = 1400,
            },
            new CareerEvent
            {
                Id = "promenade_classic", Name = "Promenade Classic", RegionId = "saltwind", Scene = SaltwindHarbour, Level = 5,
                Laps = 4, Opponents = 7, Difficulty = AIDifficulty.Medium, Rules = new CarRules { MaxPowerPS = 200f, RoadCarsOnly = true },
                Time = TimeOfDay.Dusk, Prize = 15000, Xp = 1600,
            },
            new CareerEvent
            {
                Id = "lighthouse_trophy", Name = "Lighthouse Trophy", RegionId = "saltwind", Scene = SaltwindGP, Level = 6,
                Laps = 3, Opponents = 7, Difficulty = AIDifficulty.Hard, Rules = Max350, Prize = 24000, Xp = 2400,
                Format = WeekendFormat.QualifyingAndRace, QualifyingMinutes = 5,
            },
            new CareerEvent
            {
                Id = "saltwind_night", Name = "Saltwind Night Race", RegionId = "saltwind", Scene = SaltwindGP, Level = 10,
                Laps = 5, Opponents = 7, Difficulty = AIDifficulty.Hard, Time = TimeOfDay.Night, ChangingWeather = true,
                Prize = 46000, Xp = 4400,
                Format = WeekendFormat.FullWeekend, PracticeMinutes = 5, QualifyingMinutes = 8,
            },

            // ---- Red Mesa
            new CareerEvent
            {
                Id = "mesa_500", Name = "Mesa 500", RegionId = "redmesa", Scene = RedMesaOval, Level = 7,
                Laps = 8, Opponents = 7, Difficulty = AIDifficulty.Hard, Rules = Max350, Prize = 26000, Xp = 2600,
                Format = WeekendFormat.QualifyingAndRace, QualifyingMinutes = 3,
            },
            new CareerEvent
            {
                Id = "infield_challenge", Name = "Infield Challenge", RegionId = "redmesa", Scene = RedMesaRoad, Level = 8,
                Laps = 4, Opponents = 7, Difficulty = AIDifficulty.Hard, Rules = Max300, Prize = 28000, Xp = 2800,
            },
            new CareerEvent
            {
                Id = "desert_dusk", Name = "Desert Dusk Duel", RegionId = "redmesa", Scene = RedMesaRoad, Level = 11,
                Laps = 6, Opponents = 7, Difficulty = AIDifficulty.Expert, Rules = new CarRules { RoadCarsOnly = true },
                Time = TimeOfDay.Dusk, ClockIndex = 2, Prize = 64000, Xp = 5200,
                Format = WeekendFormat.FullWeekend, PracticeMinutes = 5, QualifyingMinutes = 8,
            },
            new CareerEvent
            {
                Id = "mesa_night_oval", Name = "Red Mesa Night Oval", RegionId = "redmesa", Scene = RedMesaOval, Level = 13,
                Laps = 15, Opponents = 7, Difficulty = AIDifficulty.Expert, Time = TimeOfDay.Night,
                Prize = 80000, Xp = 6500,
                Format = WeekendFormat.QualifyingAndRace, QualifyingMinutes = 5,
            },

            // ---- Proving Grounds
            new CareerEvent
            {
                Id = "oval_sprint", Name = "Oval Sprint", RegionId = "proving", Scene = TestOval, Level = 3,
                Laps = 6, Opponents = 5, Difficulty = AIDifficulty.Medium, Rules = Max160, Prize = 7000, Xp = 800,
            },
            new CareerEvent
            {
                Id = "oval_thunder", Name = "Oval Thunder", RegionId = "proving", Scene = TestOval, Level = 8,
                Laps = 12, Opponents = 7, Difficulty = AIDifficulty.Hard, Rules = Max400, Time = TimeOfDay.Dusk,
                Prize = 20000, Xp = 2200,
                Format = WeekendFormat.QualifyingAndRace, QualifyingMinutes = 3,
            },
        };

        public static readonly List<CareerChampionship> Championships = new List<CareerChampionship>
        {
            new CareerChampionship
            {
                Id = "clubman", Name = "Clubman Series", RegionId = "copperleaf", Level = 2,
                Difficulty = AIDifficulty.Medium, Rules = Max160, RoundPrize = 6000, RoundXp = 700,
                Bonus = new[] { 20000, 10000, 6000 }, GiftCarId = "ashcombe_kestrel",
            }
            .Round(CopperleafEast, 3)
            .Round(CopperleafWest, 3, TimeOfDay.Dawn)
            .Round(CopperleafOriginal, 3),

            new CareerChampionship
            {
                Id = "sport_350", Name = "Sport 350 Series", RegionId = "copperleaf", Level = 6,
                Difficulty = AIDifficulty.Hard, Rules = Max350, RoundPrize = 15000, RoundXp = 1600,
                Bonus = new[] { 60000, 30000, 18000 }, GiftCarId = "granville_rampart_v8",
                Format = WeekendFormat.QualifyingAndRace, QualifyingMinutes = 5,
            }
            .Round(CopperleafWest, 3)
            .Round(CopperleafEast, 4, TimeOfDay.Dusk)
            .Round(CopperleafOriginal, 3, TimeOfDay.Day, WeatherKind.LightRain)
            .Round(CopperleafGP, 3),

            new CareerChampionship
            {
                Id = "grand_touring", Name = "Grand Touring Championship", RegionId = "copperleaf", Level = 12,
                Difficulty = AIDifficulty.Expert, RoundPrize = 40000, RoundXp = 4000,
                Bonus = new[] { 200000, 100000, 60000 }, GiftCarId = "velloro_aurea_v12",
                Format = WeekendFormat.FullWeekend, PracticeMinutes = 5, QualifyingMinutes = 8,
            }
            .Round(CopperleafOriginal, 4)
            .Round(SaltwindGP, 4, TimeOfDay.Dusk)
            .Round(RedMesaOval, 10, TimeOfDay.Night)
            .Round(CopperleafEast, 5, TimeOfDay.Day, WeatherKind.HeavyRain)
            .Round(RedMesaRoad, 4)
            .Round(CopperleafGP, 5),

            new CareerChampionship
            {
                Id = "coast_to_desert", Name = "Coast to Desert Cup", RegionId = "saltwind", Level = 8,
                Difficulty = AIDifficulty.Hard, Rules = Max300, RoundPrize = 20000, RoundXp = 2000,
                Bonus = new[] { 80000, 40000, 24000 }, GiftCarId = "calvesi_fulmine_evo",
                Format = WeekendFormat.QualifyingAndRace, QualifyingMinutes = 4,
            }
            .Round(SaltwindHarbour, 4)
            .Round(RedMesaRoad, 3)
            .Round(SaltwindGP, 3, TimeOfDay.Day, WeatherKind.LightRain)
            .Round(RedMesaOval, 8, TimeOfDay.Dusk),
        };

        /// <summary>Level-up gifts. Levels not listed give credits (see <see cref="RewardFor"/>).</summary>
        private static readonly List<LevelReward> LevelRewards = new List<LevelReward>
        {
            new LevelReward { Level = 2, Credits = 5000 },
            new LevelReward { Level = 3, CarId = "peyrac_vif_19" },
            new LevelReward { Level = 4, Credits = 10000 },
            new LevelReward { Level = 5, CarId = "arklund_fjell_turbo" },
            new LevelReward { Level = 8, CarId = "ostwerk_falke_30sr" },
            new LevelReward { Level = 10, CarId = "hoshiro_raiden_rs" },
            new LevelReward { Level = 13, CarId = "tetsuda_kaze_gtt" },
            new LevelReward { Level = 16, CarId = "tetsuda_kaze_rc" },
            new LevelReward { Level = 20, CarId = "velloro_aurea_gtr" },
        };

        /// <summary>Dealership: price and the level a car goes on sale. Unlisted cars get a price from their power.</summary>
        private static readonly List<CarDeal> Deals = new List<CarDeal>
        {
            new CarDeal { CarId = "hoshiro_pico_13", Price = 9800, Level = 1 },
            new CarDeal { CarId = "peyrac_vif_19", Price = 16500, Level = 1 },
            new CarDeal { CarId = "ashcombe_kestrel", Price = 19500, Level = 1 },
            new CarDeal { CarId = "arklund_fjell_turbo", Price = 34000, Level = 3 },
            new CarDeal { CarId = "granville_rampart_v8", Price = 52000, Level = 4 },
            new CarDeal { CarId = "ostwerk_falke_30sr", Price = 58000, Level = 5 },
            new CarDeal { CarId = "hoshiro_raiden_rs", Price = 74000, Level = 6 },
            new CarDeal { CarId = "tetsuda_kaze_gtt", Price = 79000, Level = 6 },
            new CarDeal { CarId = "velloro_aurea_v12", Price = 260000, Level = 10 },
            new CarDeal { CarId = "tetsuda_kaze_rc", Price = 420000, Level = 12 },
            new CarDeal { CarId = "moriya_tsubame_mrt", Price = 44000, Level = 4 },
            new CarDeal { CarId = "calvesi_fulmine_evo", Price = 48000, Level = 4 },
            new CarDeal { CarId = "halden_regent_v8", Price = 98000, Level = 7 },
            new CarDeal { CarId = "velloro_aurea_gtr", Price = 560000, Level = 14 },
        };

        // ------------------------------------------------------------ lookups

        public static LevelReward RewardFor(int level)
        {
            foreach (LevelReward reward in LevelRewards)
                if (reward.Level == level) return reward;
            return new LevelReward { Level = level, Credits = level * 2500 };
        }

        public static CarDeal DealFor(CarSpec spec)
        {
            if (spec == null) return null;
            foreach (CarDeal deal in Deals)
                if (deal.CarId == spec.id) return deal;
            // A car added later without a listed price: priced and gated by power.
            float ps = Mathf.Max(spec.peakPowerPS, 50f);
            int price = Mathf.RoundToInt(Mathf.Pow(ps, 1.45f) * 12f / 500f) * 500;
            if (CarRules.IsRaceCar(spec)) price *= 2;
            return new CarDeal { CarId = spec.id, Price = Mathf.Max(price, 5000), Level = Mathf.Clamp(Mathf.RoundToInt(ps / 45f), 1, 12) };
        }

        public static CareerRegion Region(string id)
        {
            foreach (CareerRegion region in Regions)
                if (region.Id == id) return region;
            return null;
        }

        /// <summary>The region and track entry for a scene, or nulls if no region has it.</summary>
        public static CareerTrack Track(string scene, out CareerRegion region)
        {
            foreach (CareerRegion r in Regions)
                foreach (CareerTrack t in r.Tracks)
                    if (t.Scene == scene) { region = r; return t; }
            region = null;
            return null;
        }

        /// <summary>The level a track opens at (its own and its region's), or int.MaxValue if no region has it.</summary>
        public static int TrackLevel(string scene)
        {
            CareerTrack track = Track(scene, out CareerRegion region);
            return track == null ? int.MaxValue : Mathf.Max(track.Level, region.Level);
        }

        public static CareerEvent FindEvent(string id)
        {
            foreach (CareerEvent e in Events)
                if (e.Id == id) return e;
            foreach (CareerChampionship c in Championships)
                foreach (CareerEvent r in c.Rounds)
                    if (r.Id == id) return r;
            return null;
        }

        public static CareerChampionship FindChampionship(string id)
        {
            foreach (CareerChampionship c in Championships)
                if (c.Id == id) return c;
            return null;
        }

        /// <summary>Display name for a track scene, from the track catalog when it has one.</summary>
        public static string TrackName(string scene)
        {
            TrackCatalog catalog = TrackCatalog.Load();
            if (catalog != null)
                foreach (TrackCatalog.Entry entry in catalog.Tracks)
                    if (entry.sceneName == scene) return entry.displayName;
            return scene == TestOval ? "Test Oval" : scene.Replace('_', ' ');
        }

        public static float TrackLengthKm(string scene)
        {
            TrackCatalog catalog = TrackCatalog.Load();
            if (catalog != null)
                foreach (TrackCatalog.Entry entry in catalog.Tracks)
                    if (entry.sceneName == scene) return entry.lengthKm;
            return 0f;
        }

        /// <summary>Everything that opens at exactly this level, as lines for the level-up screen.</summary>
        public static List<string> UnlocksAt(int level)
        {
            var lines = new List<string>();
            foreach (CareerRegion region in Regions)
            {
                if (region.Level == level) lines.Add($"New region: {region.Name}");
                foreach (CareerTrack track in region.Tracks)
                    if (track.Level == level && region.Level != level) lines.Add($"New track: {TrackName(track.Scene)}");
            }
            foreach (CareerEvent e in Events)
                if (e.Level == level) lines.Add($"New event: {e.Name}");
            foreach (CareerChampionship c in Championships)
                if (c.Level == level) lines.Add($"New championship: {c.Name}");
            CarCatalog cars = CarCatalog.Load();
            if (cars != null)
                foreach (CarSpec spec in cars.Cars)
                {
                    CarDeal deal = DealFor(spec);
                    if (deal != null && deal.Level == level && level > 1) lines.Add($"On sale: {spec.DisplayName}");
                }
            return lines;
        }
    }

    /// <summary>Driver levels, XP and how prizes are shared down the field.</summary>
    public static class CareerProgress
    {
        public const int MaxLevel = 40;
        /// <summary>Extra share of prize money and XP for a race without a reset.</summary>
        public const float CleanBonus = 0.2f;

        /// <summary>Pole position in qualifying pays this share of the winner's prize.</summary>
        public const float PoleShare = 0.1f;

        public static int PoleBonusFor(CareerEvent e) => Mathf.RoundToInt(e.Prize * PoleShare / 50f) * 50;

        /// <summary>Share of the winner's prize and XP for each finishing place.</summary>
        public static readonly float[] PlaceShares = { 1f, 0.7f, 0.55f, 0.45f, 0.38f, 0.32f, 0.27f, 0.23f };

        public static float PlaceShare(int position) =>
            PlaceShares[Mathf.Clamp(position, 1, PlaceShares.Length) - 1];

        public static int Share(int amount, int position) =>
            Mathf.RoundToInt(amount * PlaceShare(position) / 50f) * 50;

        /// <summary>Total XP needed to reach a level (level 1 = 0).</summary>
        public static int XpForLevel(int level)
        {
            if (level <= 1) return 0;
            level = Mathf.Min(level, MaxLevel);
            return Mathf.RoundToInt(1000f * Mathf.Pow(level - 1, 1.6f) / 50f) * 50;
        }

        public static int LevelForXp(int xp)
        {
            int level = 1;
            while (level < MaxLevel && xp >= XpForLevel(level + 1)) level++;
            return level;
        }

        /// <summary>How far through the current level, 0..1 (1 at the top level).</summary>
        public static float LevelProgress(int xp)
        {
            int level = LevelForXp(xp);
            if (level >= MaxLevel) return 1f;
            int from = XpForLevel(level), to = XpForLevel(level + 1);
            return Mathf.Clamp01((xp - from) / (float)Mathf.Max(1, to - from));
        }

        public static string Credits(int amount) => $"{amount:#,0} Cr";
    }
}
