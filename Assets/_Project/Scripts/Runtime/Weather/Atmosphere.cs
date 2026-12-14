using UnityEngine;

namespace GTR.Weather
{
    /// <summary>Everything the light and sky look like at one moment.</summary>
    public struct SkyLook
    {
        public Color SkyTop, SkyHorizon, Fog, Clouds;
        public float CloudShade;
        public Color AmbientSky, AmbientEquator, AmbientGround;
        public Color LightColor;
        public float LightIntensity;
        /// <summary>Rotation of the directional light (sun by day, moon by night).</summary>
        public Quaternion LightRotation;
        public Vector3 SunDirection, MoonDirection;   // towards them
        public float SunVisible, MoonVisible, Stars;
        public float FogStart, FogEnd;
        /// <summary>0 in daylight, 1 at night: how much artificial light is needed.</summary>
        public float Darkness;
        public float SunElevation;                    // degrees
        public Color RainColor;
    }

    /// <summary>
    /// The colours of the day. Daytime is the track's own look as its builder lit it (sun,
    /// ambient, fog, sky), so a dry day race looks exactly as before; dawn, dusk and night are
    /// keyframes of their own, blended by the hour, and clouds and rain grey everything down.
    /// </summary>
    public sealed class Atmosphere
    {
        /// <summary>Hours at which the presets start.</summary>
        public const float DawnHour = 6.3f, DayHour = 14f, DuskHour = 18.7f, NightHour = 22.5f;
        private const float NoonHour = 12.5f;
        private const float DayLength = 13f;          // sunrise 6:00, sunset 19:00
        private const float MaxElevation = 38f;       // an autumn sun

        private struct Key
        {
            public float Hour;
            public Color Top, Horizon, Sun, AmbSky, AmbEq, AmbGround;
            public float FogScale;                    // fog distance relative to the day's
        }

        private readonly Key[] _keys;
        private readonly float _dayFogStart, _dayFogEnd, _daySunIntensity;
        private readonly float _sunYaw;

        /// <param name="daySky">Colour of the sky overhead in the track's own lighting.</param>
        /// <param name="dayFog">The track's fog colour, which is also its horizon.</param>
        /// <param name="sunRotation">The track's sun, which is where the sun is at <see cref="DayHour"/>.</param>
        public Atmosphere(Color daySky, Color dayFog, float fogStart, float fogEnd, Color sunColor, float sunIntensity,
            Quaternion sunRotation, Color ambientSky, Color ambientEquator, Color ambientGround)
        {
            _dayFogStart = fogStart;
            _dayFogEnd = fogEnd;
            _daySunIntensity = sunIntensity;
            _sunYaw = sunRotation.eulerAngles.y;

            var day = new Key
            {
                Top = new Color(daySky.r * 0.86f, daySky.g * 0.92f, Mathf.Min(1f, daySky.b * 1.04f)),
                Horizon = dayFog,
                Sun = sunColor,
                AmbSky = ambientSky,
                AmbEq = ambientEquator,
                AmbGround = ambientGround,
                FogScale = 1f,
            };
            Key night = K(0f, C(0.015f, 0.02f, 0.06f), C(0.045f, 0.05f, 0.1f), C(0.55f, 0.62f, 0.85f),
                C(0.085f, 0.10f, 0.17f), C(0.045f, 0.05f, 0.085f), C(0.02f, 0.02f, 0.035f), 0.4f);

            _keys = new[]
            {
                night,
                At(night, 4.6f),
                K(5.4f, C(0.08f, 0.10f, 0.24f), C(0.36f, 0.28f, 0.38f), C(0.9f, 0.5f, 0.4f),
                    C(0.22f, 0.22f, 0.32f), C(0.16f, 0.14f, 0.18f), C(0.06f, 0.05f, 0.07f), 0.5f),
                K(DawnHour, C(0.30f, 0.42f, 0.66f), C(0.98f, 0.62f, 0.42f), C(1.0f, 0.62f, 0.36f),
                    C(0.50f, 0.50f, 0.62f), C(0.60f, 0.45f, 0.38f), C(0.18f, 0.14f, 0.13f), 0.7f),
                K(7.6f, C(0.50f, 0.64f, 0.84f), C(0.92f, 0.82f, 0.70f), C(1.0f, 0.84f, 0.66f),
                    C(0.58f, 0.60f, 0.70f), C(0.56f, 0.50f, 0.46f), C(0.25f, 0.21f, 0.18f), 0.85f),
                At(day, 9.5f),
                At(day, 16.5f),
                K(17.6f, C(0.50f, 0.60f, 0.78f), C(0.96f, 0.76f, 0.52f), C(1.0f, 0.74f, 0.46f),
                    C(0.58f, 0.56f, 0.62f), C(0.62f, 0.48f, 0.38f), C(0.26f, 0.19f, 0.15f), 0.9f),
                K(DuskHour, C(0.28f, 0.30f, 0.52f), C(0.98f, 0.48f, 0.28f), C(1.0f, 0.48f, 0.24f),
                    C(0.46f, 0.40f, 0.52f), C(0.58f, 0.36f, 0.30f), C(0.16f, 0.11f, 0.11f), 0.7f),
                K(19.5f, C(0.08f, 0.09f, 0.24f), C(0.42f, 0.24f, 0.34f), C(0.9f, 0.4f, 0.3f),
                    C(0.20f, 0.20f, 0.30f), C(0.15f, 0.11f, 0.15f), C(0.05f, 0.04f, 0.06f), 0.5f),
                At(night, 20.4f),
                At(night, 24f),
            };
        }

        private static Color C(float r, float g, float b) => new Color(r, g, b);

        private static Key K(float hour, Color top, Color horizon, Color sun, Color ambSky, Color ambEq, Color ambGround, float fogScale) =>
            new Key { Hour = hour, Top = top, Horizon = horizon, Sun = sun, AmbSky = ambSky, AmbEq = ambEq, AmbGround = ambGround, FogScale = fogScale };

        private static Key At(Key key, float hour)
        {
            key.Hour = hour;
            return key;
        }

        /// <summary>Sun height above the horizon at an hour, in degrees (negative at night).</summary>
        public static float SunElevation(float hour)
        {
            float c0 = Mathf.Cos(Mathf.PI * DayLength / 24f);
            float c = Mathf.Cos((hour - NoonHour) / 24f * 2f * Mathf.PI);
            return MaxElevation * (c - c0) / (1f - c0);
        }

        /// <param name="hour">0..24.</param>
        /// <param name="cloud">Cloud cover 0..1.</param>
        /// <param name="rain">Rain 0..1.</param>
        public SkyLook Evaluate(float hour, float cloud, float rain, float drift = 0f)
        {
            hour = Mathf.Repeat(hour, 24f);
            int i = 0;
            while (i < _keys.Length - 2 && _keys[i + 1].Hour <= hour) i++;
            Key a = _keys[i], b = _keys[i + 1];
            float t = Mathf.InverseLerp(a.Hour, b.Hour, hour);
            t = t * t * (3f - 2f * t);

            var look = new SkyLook
            {
                SkyTop = Color.Lerp(a.Top, b.Top, t),
                SkyHorizon = Color.Lerp(a.Horizon, b.Horizon, t),
                AmbientSky = Color.Lerp(a.AmbSky, b.AmbSky, t),
                AmbientEquator = Color.Lerp(a.AmbEq, b.AmbEq, t),
                AmbientGround = Color.Lerp(a.AmbGround, b.AmbGround, t),
            };
            Color sunColor = Color.Lerp(a.Sun, b.Sun, t);
            float fogScale = Mathf.Lerp(a.FogScale, b.FogScale, t);

            // --- Sun and moon
            float elevation = SunElevation(hour);
            look.SunElevation = elevation;
            float yaw = _sunYaw + (hour - DayHour) * 15f;
            Quaternion sunRotation = Quaternion.Euler(elevation, yaw, 0f);
            Quaternion moonRotation = Quaternion.Euler(42f, _sunYaw + 160f + (hour - 0f) * 4f, 0f);
            look.SunDirection = sunRotation * Vector3.back;
            look.MoonDirection = moonRotation * Vector3.back;

            float sunUp = Smooth(-2f, 12f, elevation);
            float moonUp = Smooth(-1f, -9f, elevation);
            float clear = 1f - cloud;
            look.Darkness = Smooth(8f, -5f, elevation);
            look.SunVisible = Smooth(-1.5f, 1.5f, elevation);
            look.MoonVisible = moonUp;
            look.Stars = moonUp * clear * clear;

            bool moonlit = elevation < -1.5f;
            look.LightRotation = moonlit ? moonRotation : sunRotation;
            float overcast = Mathf.Lerp(1f, 0.22f, cloud) * (1f - 0.3f * rain);
            look.LightColor = moonlit ? new Color(0.55f, 0.62f, 0.85f) : sunColor;
            look.LightIntensity = (moonlit ? 0.22f * moonUp : _daySunIntensity * sunUp) * overcast;

            // --- Clouds and rain grey the sky and flatten the light
            look.SkyTop = Grey(look.SkyTop, cloud * 0.85f) * (1f - 0.15f * cloud) * (1f - 0.35f * rain);
            look.SkyHorizon = Grey(look.SkyHorizon, cloud * 0.75f) * (1f - 0.3f * rain);
            float flatten = cloud * 0.7f;
            Color mean = (look.AmbientSky + look.AmbientEquator + look.AmbientGround) / 3f;
            float lift = Mathf.Lerp(1f, 1.12f, cloud) * (1f - 0.22f * rain);
            look.AmbientSky = Color.Lerp(look.AmbientSky, mean * 1.15f, flatten) * lift;
            look.AmbientEquator = Color.Lerp(look.AmbientEquator, mean, flatten) * lift;
            look.AmbientGround = Color.Lerp(look.AmbientGround, mean * 0.75f, flatten) * lift;
            look.Fog = look.SkyHorizon;

            // Clouds: lit by the sun by day, dark at night, heavy grey in the rain.
            float sunLevel = sunUp * (1f - 0.6f * cloud);
            Color lit = Color.Lerp(look.SkyHorizon, Color.white, 0.55f) * (0.35f + 0.65f * sunLevel) + sunColor * (0.25f * sunLevel);
            Color grey = Grey(Color.Lerp(look.SkyTop, look.SkyHorizon, 0.5f), 1f) * 1.05f;
            look.Clouds = Color.Lerp(lit, grey, cloud * 0.8f) * (1f - 0.4f * rain);
            look.Clouds.a = 1f;
            look.CloudShade = Mathf.Lerp(0.18f, 0.4f, cloud);
            look.SunVisible *= clear * clear;
            look.MoonVisible *= clear;

            // --- Fog closes in at night (dark) and in rain (spray and mist)
            float weatherFog = Mathf.Lerp(1f, 0.75f, cloud) * Mathf.Lerp(1f, 0.3f, rain);
            look.FogEnd = Mathf.Max(90f, _dayFogEnd * fogScale * weatherFog);
            look.FogStart = Mathf.Min(_dayFogStart * Mathf.Lerp(1f, 0.4f, Mathf.Max(rain, 1f - fogScale)), look.FogEnd * 0.5f);

            // Rain drops catch whatever light there is.
            Color ambient = (look.AmbientSky + look.AmbientEquator) * 0.5f;
            look.RainColor = ambient * 1.2f + Color.white * Mathf.Lerp(0.06f, 0.2f, 1f - look.Darkness) + look.LightColor * (look.LightIntensity * 0.15f);
            look.RainColor.a = Mathf.Lerp(0.32f, 0.5f, rain);
            return look;
        }

        private static float Smooth(float from, float to, float x)
        {
            float t = Mathf.Clamp01((x - from) / (to - from));
            return t * t * (3f - 2f * t);
        }

        private static Color Grey(Color c, float amount)
        {
            float l = c.r * 0.3f + c.g * 0.59f + c.b * 0.11f;
            var grey = new Color(l * 0.95f, l * 0.97f, l * 1.03f, c.a);
            return Color.Lerp(c, grey, Mathf.Clamp01(amount));
        }
    }
}
