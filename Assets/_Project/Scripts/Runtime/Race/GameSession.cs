using GTR.AI;
using GTR.Vehicles;
using GTR.Weather;
using UnityEngine;

namespace GTR.Race
{
    public enum RaceMode
    {
        /// <summary>Drive alone with lap timing.</summary>
        FreeRun,
        /// <summary>A race against AI cars from a standing start.</summary>
        QuickRace,
        /// <summary>Drive alone against the ghost of your best lap.</summary>
        TimeTrial,
        /// <summary>A career event or championship round (see GTR.Career.CareerRun).</summary>
        Career,
        /// <summary>Practice, qualifying and a race against AI cars (see <see cref="RaceWeekend"/>).</summary>
        Weekend
    }

    /// <summary>Which cars the AI drives in a quick race.</summary>
    public enum FieldChoice
    {
        /// <summary>The cars closest in performance to the player's.</summary>
        Similar,
        /// <summary>Any cars from the roster.</summary>
        Mixed,
        /// <summary>Everyone in the player's car.</summary>
        OneMake
    }

    public enum GridStart
    {
        Back,
        Random,
        Pole
    }

    /// <summary>What the player picked in the menus, carried into the track scene.</summary>
    public static class GameSession
    {
        private const string CarKey = "GTR.SelectedCar";
        private const string TrackKey = "GTR.SelectedTrack";
        private const string ResolutionKey = "GTR.VerticalResolution";

        public const string MainMenuScene = "MainMenu";

        private const string OpponentsKey = "GTR.Race.Opponents";
        private const string LapsKey = "GTR.Race.Laps";
        private const string DifficultyKey = "GTR.Race.Difficulty";
        private const string FieldKey = "GTR.Race.Field";
        private const string GridKey = "GTR.Race.Grid";
        private const string GhostKey = "GTR.TimeTrial.Ghost";
        private const string TimeOfDayKey = "GTR.Conditions.TimeOfDay";
        private const string WeatherKey = "GTR.Conditions.Weather";
        private const string ClockKey = "GTR.Conditions.Clock";
        private const string ChangingWeatherKey = "GTR.Conditions.ChangingWeather";
        private const string PracticeKey = "GTR.Weekend.Practice";
        private const string QualifyingKey = "GTR.Weekend.Qualifying";
        private const string CameraKey = "GTR.Camera.View";
        private const string MirrorsKey = "GTR.Camera.Mirrors";
        private const string MusicVolumeKey = "GTR.Audio.Music";
        private const string EffectsVolumeKey = "GTR.Audio.Effects";
        private const string RaceMusicKey = "GTR.Audio.RaceMusic";

        /// <summary>How much faster than real time the clock can run during a drive (0 = it doesn't).</summary>
        public static readonly int[] ClockSpeeds = { 0, 10, 30, 60, 120 };

        public const int MaxOpponents = 7;
        public const int MaxLaps = 20;

        private static DrivingAssists _assists;

        /// <summary>The driving camera the player last picked (a <see cref="GTR.Cameras.ChaseCamera.Mode"/>), kept between drives.</summary>
        public static int CameraView
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt(CameraKey, 0), 0, 3);
            set { PlayerPrefs.SetInt(CameraKey, Mathf.Clamp(value, 0, 3)); PlayerPrefs.Save(); }
        }

        /// <summary>The mode picked in Sandbox. Track scenes played straight from the editor run Free Run.</summary>
        public static RaceMode Mode { get; set; } = RaceMode.FreeRun;

        public static int Opponents
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt(OpponentsKey, 5), 1, MaxOpponents);
            set { PlayerPrefs.SetInt(OpponentsKey, Mathf.Clamp(value, 1, MaxOpponents)); PlayerPrefs.Save(); }
        }

        public static int Laps
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt(LapsKey, 3), 1, MaxLaps);
            set { PlayerPrefs.SetInt(LapsKey, Mathf.Clamp(value, 1, MaxLaps)); PlayerPrefs.Save(); }
        }

        public static AIDifficulty Difficulty
        {
            get => (AIDifficulty)Mathf.Clamp(PlayerPrefs.GetInt(DifficultyKey, (int)AIDifficulty.Medium), 0, 3);
            set { PlayerPrefs.SetInt(DifficultyKey, (int)value); PlayerPrefs.Save(); }
        }

        public static FieldChoice Field
        {
            get => (FieldChoice)Mathf.Clamp(PlayerPrefs.GetInt(FieldKey, 0), 0, 2);
            set { PlayerPrefs.SetInt(FieldKey, (int)value); PlayerPrefs.Save(); }
        }

        public static GridStart Grid
        {
            get => (GridStart)Mathf.Clamp(PlayerPrefs.GetInt(GridKey, 0), 0, 2);
            set { PlayerPrefs.SetInt(GridKey, (int)value); PlayerPrefs.Save(); }
        }

        /// <summary>Race weekend practice length, minutes (one of <see cref="RaceWeekend.PracticeChoices"/>; 0 = none).</summary>
        public static int PracticeMinutes
        {
            get => Choice(RaceWeekend.PracticeChoices, PlayerPrefs.GetInt(PracticeKey, 5));
            set { PlayerPrefs.SetInt(PracticeKey, Choice(RaceWeekend.PracticeChoices, value)); PlayerPrefs.Save(); }
        }

        /// <summary>Race weekend qualifying length, minutes (one of <see cref="RaceWeekend.QualifyingChoices"/>; 0 = none).</summary>
        public static int QualifyingMinutes
        {
            get => Choice(RaceWeekend.QualifyingChoices, PlayerPrefs.GetInt(QualifyingKey, 5));
            set { PlayerPrefs.SetInt(QualifyingKey, Choice(RaceWeekend.QualifyingChoices, value)); PlayerPrefs.Save(); }
        }

        /// <summary>The closest of a list of choices to a value.</summary>
        public static int Choice(int[] choices, int value)
        {
            int best = choices[0];
            foreach (int c in choices)
                if (Mathf.Abs(c - value) < Mathf.Abs(best - value)) best = c;
            return best;
        }

        /// <summary>Steps through a list of choices, wrapping round.</summary>
        public static int StepChoice(int[] choices, int value, int direction)
        {
            int index = System.Array.IndexOf(choices, Choice(choices, value));
            index = (index + direction + choices.Length) % choices.Length;
            return choices[index];
        }

        /// <summary>Show the best-lap ghost in Time Trial.</summary>
        public static bool ShowGhost
        {
            get => PlayerPrefs.GetInt(GhostKey, 1) != 0;
            set { PlayerPrefs.SetInt(GhostKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        /// <summary>Time of day for the next drive (any mode).</summary>
        public static TimeOfDay TimeOfDay
        {
            get => (TimeOfDay)Mathf.Clamp(PlayerPrefs.GetInt(TimeOfDayKey, (int)TimeOfDay.Day), 0, (int)TimeOfDay.Random);
            set { PlayerPrefs.SetInt(TimeOfDayKey, (int)value); PlayerPrefs.Save(); }
        }

        /// <summary>Weather for the next drive (any mode).</summary>
        public static WeatherKind Weather
        {
            get => (WeatherKind)Mathf.Clamp(PlayerPrefs.GetInt(WeatherKey, (int)WeatherKind.Dry), 0, (int)WeatherKind.Random);
            set { PlayerPrefs.SetInt(WeatherKey, (int)value); PlayerPrefs.Save(); }
        }

        /// <summary>Index into <see cref="ClockSpeeds"/>: how fast time passes during the drive.</summary>
        public static int ClockSpeedIndex
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt(ClockKey, 0), 0, ClockSpeeds.Length - 1);
            set { PlayerPrefs.SetInt(ClockKey, Mathf.Clamp(value, 0, ClockSpeeds.Length - 1)); PlayerPrefs.Save(); }
        }

        public static float ClockSpeed => ClockSpeeds[ClockSpeedIndex];

        /// <summary>Let the weather change during the drive.</summary>
        public static bool ChangingWeather
        {
            get => PlayerPrefs.GetInt(ChangingWeatherKey, 0) != 0;
            set { PlayerPrefs.SetInt(ChangingWeatherKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        /// <summary>True once the main menu has run, so track scenes know a choice was made.</summary>
        public static bool FromMenu { get; set; }

        public static string SelectedCarId
        {
            get => PlayerPrefs.GetString(CarKey, CarCatalog.DefaultCarId);
            set { PlayerPrefs.SetString(CarKey, value); PlayerPrefs.Save(); }
        }

        public static string SelectedTrackScene
        {
            get => PlayerPrefs.GetString(TrackKey, string.Empty);
            set { PlayerPrefs.SetString(TrackKey, value); PlayerPrefs.Save(); }
        }

        public static DrivingAssists Assists
        {
            get => _assists ??= DrivingAssists.Load();
            set { _assists = value; _assists?.Save(); }
        }

        /// <summary>Working mirrors in the in-car view (one extra small render per frame).</summary>
        public static bool Mirrors
        {
            get => PlayerPrefs.GetInt(MirrorsKey, 1) != 0;
            set { PlayerPrefs.SetInt(MirrorsKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        /// <summary>Music volume, 0..10.</summary>
        public static int MusicVolume
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt(MusicVolumeKey, 7), 0, 10);
            set { PlayerPrefs.SetInt(MusicVolumeKey, Mathf.Clamp(value, 0, 10)); PlayerPrefs.Save(); }
        }

        /// <summary>Engine, tyre, ambience and menu sound volume, 0..10.</summary>
        public static int EffectsVolume
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt(EffectsVolumeKey, 8), 0, 10);
            set { PlayerPrefs.SetInt(EffectsVolumeKey, Mathf.Clamp(value, 0, 10)); PlayerPrefs.Save(); }
        }

        /// <summary>Music while driving (the menus always have it, unless the volume is 0).</summary>
        public static bool RaceMusic
        {
            get => PlayerPrefs.GetInt(RaceMusicKey, 1) != 0;
            set { PlayerPrefs.SetInt(RaceMusicKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        /// <summary>240 = classic, 480 = sharp.</summary>
        public static int VerticalResolution
        {
            get => PlayerPrefs.GetInt(ResolutionKey, 240);
            set { PlayerPrefs.SetInt(ResolutionKey, value); PlayerPrefs.Save(); }
        }
    }
}
