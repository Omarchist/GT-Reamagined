using GTR.Vehicles;
using UnityEngine;

namespace GTR.Race
{
    /// <summary>What the player picked in the menus, carried into the track scene.</summary>
    public static class GameSession
    {
        private const string CarKey = "GTR.SelectedCar";
        private const string TrackKey = "GTR.SelectedTrack";
        private const string ResolutionKey = "GTR.VerticalResolution";

        public const string MainMenuScene = "MainMenu";

        private static DrivingAssists _assists;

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

        /// <summary>240 = classic, 480 = sharp.</summary>
        public static int VerticalResolution
        {
            get => PlayerPrefs.GetInt(ResolutionKey, 240);
            set { PlayerPrefs.SetInt(ResolutionKey, value); PlayerPrefs.Save(); }
        }
    }
}
