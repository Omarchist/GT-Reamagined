using System;
using UnityEngine;

namespace GTR.Vehicles
{
    /// <summary>Player-selectable driving aids. Saved between sessions.</summary>
    [Serializable]
    public class DrivingAssists
    {
        [Tooltip("Anti-lock brakes: stops wheels locking under hard braking.")]
        public bool abs = true;
        [Tooltip("Traction control: cuts power when the driven wheels spin.")]
        public bool tractionControl = true;
        [Tooltip("Stability control: brakes single wheels to stop spins and slides.")]
        public bool stabilityControl = false;
        [Tooltip("Automatic gearbox. Off = shift yourself.")]
        public bool automaticGearbox = true;

        private const string Key = "GTR.Assists";

        public static DrivingAssists Load()
        {
            var assists = new DrivingAssists();
            string json = PlayerPrefs.GetString(Key, string.Empty);
            if (!string.IsNullOrEmpty(json))
            {
                try { JsonUtility.FromJsonOverwrite(json, assists); }
                catch (ArgumentException) { /* corrupt prefs: keep defaults */ }
            }
            return assists;
        }

        public void Save()
        {
            PlayerPrefs.SetString(Key, JsonUtility.ToJson(this));
            PlayerPrefs.Save();
        }

        public DrivingAssists Clone() => (DrivingAssists)MemberwiseClone();
    }
}
