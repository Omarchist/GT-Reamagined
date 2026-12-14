using UnityEngine;

namespace GTR.Weather
{
    /// <summary>Time of day picked before a drive.</summary>
    public enum TimeOfDay
    {
        Dawn,
        Day,
        Dusk,
        Night,
        Random
    }

    /// <summary>Weather picked before a drive.</summary>
    public enum WeatherKind
    {
        Dry,
        Overcast,
        LightRain,
        HeavyRain,
        Random
    }

    /// <summary>
    /// What the weather is doing to the track right now. Set by <see cref="WeatherSystem"/>; read
    /// by the car physics (tyre grip) and the AI (how fast it dares to go). Zero everywhere else,
    /// so editor tests and the menu run on a dry track unless they set it.
    /// </summary>
    public static class TrackConditions
    {
        /// <summary>Tarmac grip at full wetness, as a share of dry grip.</summary>
        public const float WetTarmacGrip = 0.72f;
        /// <summary>Grass and verges lose a little less, from an already low start.</summary>
        public const float WetOffRoadGrip = 0.8f;
        /// <summary>Grip lost to standing water at very high speed (aquaplaning) on a soaked track.</summary>
        public const float Aquaplaning = 0.12f;

        private static float _wetness;

        /// <summary>Water on the road, 0 (dry) to 1 (soaked). Follows the rain with a delay.</summary>
        public static float Wetness
        {
            get => _wetness;
            set => _wetness = Mathf.Clamp01(value);
        }

        /// <summary>How hard it's raining right now, 0..1.</summary>
        public static float Rain { get; set; }

        /// <summary>
        /// Share of dry grip a tyre has on a surface at a speed (m/s). <paramref name="surfaceGrip"/>
        /// is the surface's dry grip (1 = tarmac, see <see cref="Vehicles.Surface"/>).
        /// </summary>
        public static float GripFactor(float surfaceGrip, float speed)
        {
            if (_wetness <= 0f) return 1f;
            bool tarmac = surfaceGrip >= 0.95f;
            float wet = Mathf.Lerp(1f, tarmac ? WetTarmacGrip : WetOffRoadGrip, _wetness);
            // Standing water only builds up on a properly wet track; it bites from about 140 km/h.
            float water = Mathf.InverseLerp(0.6f, 1f, _wetness) * Mathf.InverseLerp(38f, 70f, speed);
            return wet * (1f - Aquaplaning * water);
        }

        /// <summary>
        /// Grip the AI plans its speeds around: the wet tarmac grip plus a small extra margin,
        /// because nobody drives a wet track right on the limit.
        /// </summary>
        public static float RacingGripFactor()
        {
            if (_wetness <= 0f) return 1f;
            return Mathf.Lerp(1f, WetTarmacGrip, _wetness) * (1f - 0.04f * _wetness);
        }

        /// <summary>Back to a dry track (new scene, editor tests).</summary>
        public static void Reset()
        {
            _wetness = 0f;
            Rain = 0f;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay() => Reset();
    }
}
