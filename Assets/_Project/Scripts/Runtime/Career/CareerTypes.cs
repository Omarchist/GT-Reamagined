using System.Collections.Generic;
using System.Text;
using GTR.AI;
using GTR.Race;
using GTR.Vehicles;
using GTR.Weather;
using UnityEngine;

namespace GTR.Career
{
    /// <summary>Which cars may enter an event. An empty rule set lets anything in.</summary>
    public sealed class CarRules
    {
        /// <summary>Most power allowed, PS (0 = no limit).</summary>
        public float MaxPowerPS;
        /// <summary>Heaviest car allowed, kg (0 = no limit).</summary>
        public float MaxWeightKg;
        /// <summary>Drive layouts allowed (null = any).</summary>
        public DriveLayout[] Layouts;
        /// <summary>Keeps out race cars (anything whose class says "race").</summary>
        public bool RoadCarsOnly;

        public static readonly CarRules Open = new CarRules();

        public bool Allows(CarSpec spec)
        {
            if (spec == null) return false;
            if (MaxPowerPS > 0f && spec.peakPowerPS > MaxPowerPS + 0.5f) return false;
            if (MaxWeightKg > 0f && spec.massKg > MaxWeightKg + 0.5f) return false;
            if (RoadCarsOnly && IsRaceCar(spec)) return false;
            if (Layouts != null && Layouts.Length > 0 && System.Array.IndexOf(Layouts, spec.layout) < 0) return false;
            return true;
        }

        public static bool IsRaceCar(CarSpec spec) =>
            spec != null && !string.IsNullOrEmpty(spec.carClass) && spec.carClass.ToLowerInvariant().Contains("race");

        /// <summary>Short description for the menus, e.g. "Max 150 PS · FF only".</summary>
        public string Describe()
        {
            var parts = new List<string>();
            if (MaxPowerPS > 0f) parts.Add($"Max {MaxPowerPS:0} PS");
            if (MaxWeightKg > 0f) parts.Add($"Max {MaxWeightKg:#,0} kg");
            if (Layouts != null && Layouts.Length > 0)
            {
                var names = new List<string>();
                foreach (DriveLayout layout in Layouts) names.Add(layout.ToString());
                parts.Add(string.Join("/", names) + " only");
            }
            if (RoadCarsOnly) parts.Add("Road cars");
            return parts.Count == 0 ? "Open to any car" : string.Join("  ·  ", parts);
        }
    }

    /// <summary>A track a career can unlock: one layout's scene and the driver level that opens it.</summary>
    public sealed class CareerTrack
    {
        public string Scene;
        public int Level = 1;
    }

    /// <summary>
    /// A group of tracks that opens at a driver level. New venues (Phase 9) become new regions,
    /// or new tracks in an existing one.
    /// </summary>
    public sealed class CareerRegion
    {
        public string Id;
        public string Name;
        public string Blurb;
        public int Level = 1;
        public readonly List<CareerTrack> Tracks = new List<CareerTrack>();

        public CareerRegion Track(string scene, int level)
        {
            Tracks.Add(new CareerTrack { Scene = scene, Level = Mathf.Max(level, Level) });
            return this;
        }
    }

    /// <summary>
    /// One race: a single event, or a round of a championship. Prize money and XP are for a win;
    /// lower places get a share (see <see cref="CareerProgress.PlaceShare"/>).
    /// </summary>
    public sealed class CareerEvent
    {
        public string Id;
        public string Name;
        public string RegionId;
        public string Scene;
        public int Level = 1;
        public int Laps = 3;
        public int Opponents = 7;
        public AIDifficulty Difficulty = AIDifficulty.Medium;
        public CarRules Rules = CarRules.Open;
        public GridStart Grid = GridStart.Back;
        public TimeOfDay Time = TimeOfDay.Day;
        public WeatherKind Weather = WeatherKind.Dry;
        /// <summary>Index into <see cref="GameSession.ClockSpeeds"/>.</summary>
        public int ClockIndex;
        public bool ChangingWeather;
        public int Prize;
        public int Xp;

        /// <summary>How the event is run unless the player picks another format on its entry page.</summary>
        public WeekendFormat Format = WeekendFormat.RaceOnly;
        /// <summary>Practice length in a full weekend, minutes.</summary>
        public int PracticeMinutes = 5;
        /// <summary>Qualifying length when there is qualifying, minutes.</summary>
        public int QualifyingMinutes = 5;

        /// <summary>Set for championship rounds.</summary>
        public CareerChampionship Championship;
        public int Round = -1;

        public bool IsRound => Championship != null;

        public int PrizeFor(int position) => CareerProgress.Share(Prize, position);
        public int XpFor(int position) => CareerProgress.Share(Xp, position);

        public string ConditionsText()
        {
            var sb = new StringBuilder(WeatherSystem.Name(Time));
            sb.Append(", ").Append(WeatherSystem.Name(Weather));
            if (ClockIndex > 0) sb.Append($", time {GameSession.ClockSpeeds[Mathf.Clamp(ClockIndex, 0, GameSession.ClockSpeeds.Length - 1)]}x");
            if (ChangingWeather) sb.Append(", changeable");
            return sb.ToString();
        }
    }

    /// <summary>A series of rounds with points (10-8-6-5-4-3-2-1); the champion takes the gift car.</summary>
    public sealed class CareerChampionship
    {
        public string Id;
        public string Name;
        public string RegionId;
        public int Level = 1;
        public int Opponents = 7;
        public AIDifficulty Difficulty = AIDifficulty.Medium;
        public CarRules Rules = CarRules.Open;
        public int RoundPrize;
        public int RoundXp;
        /// <summary>Bonus for finishing the championship 1st, 2nd, 3rd.</summary>
        public int[] Bonus = { 0, 0, 0 };
        /// <summary>Car given to the champion (credits instead if it's already in the garage).</summary>
        public string GiftCarId;
        /// <summary>How each round is run unless the player picks another format (set before the rounds).</summary>
        public WeekendFormat Format = WeekendFormat.RaceOnly;
        public int PracticeMinutes = 5;
        public int QualifyingMinutes = 5;
        public readonly List<CareerEvent> Rounds = new List<CareerEvent>();

        public static readonly int[] Points = { 10, 8, 6, 5, 4, 3, 2, 1 };

        public static int PointsFor(int position) =>
            position >= 1 && position <= Points.Length ? Points[position - 1] : 0;

        public CareerChampionship Round(string scene, int laps, TimeOfDay time = TimeOfDay.Day, WeatherKind weather = WeatherKind.Dry)
        {
            int index = Rounds.Count;
            Rounds.Add(new CareerEvent
            {
                Id = $"{Id}.r{index + 1}",
                Name = $"{Name}  R{index + 1}",
                RegionId = RegionId,
                Scene = scene,
                Level = Level,
                Laps = laps,
                Opponents = Opponents,
                Difficulty = Difficulty,
                Rules = Rules,
                Time = time,
                Weather = weather,
                Prize = RoundPrize,
                Xp = RoundXp,
                Format = Format,
                PracticeMinutes = PracticeMinutes,
                QualifyingMinutes = QualifyingMinutes,
                Championship = this,
                Round = index,
            });
            return this;
        }
    }

    /// <summary>What a driver level gives: credits, a car, or both.</summary>
    public sealed class LevelReward
    {
        public int Level;
        public int Credits;
        public string CarId;
    }

    /// <summary>A car's dealership price and the driver level it goes on sale at.</summary>
    public sealed class CarDeal
    {
        public string CarId;
        public int Price;
        public int Level = 1;
    }
}
