using System;
using GTR.Rendering;
using GTR.Tracks;
using GTR.Vehicles;
using UnityEngine;
using UnityEngine.Rendering;

namespace GTR.Weather
{
    /// <summary>
    /// Time of day and weather on a track. Moves the sun (and the moon at night), colours the sky,
    /// fog and ambient light, switches car lamps and track floodlights on when it gets dark, and
    /// makes it rain: falling rain, a wet road that loses grip (<see cref="TrackConditions"/>), spray
    /// behind the cars. Optionally the clock runs during the drive and the weather changes.
    ///
    /// The track builders place one in every track scene (TestSceneBuilder.CreatePlayerRig); the
    /// race session calls <see cref="Configure"/> with what was picked in the menu. A dry day
    /// looks exactly like the track as it was built.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(200)] // after the race session has configured it, and after the cameras move
    public class WeatherSystem : MonoBehaviour
    {
        [SerializeField] private Shader skyShader;
        [SerializeField] private Shader rainShader;
        [SerializeField] private Shader sprayShader;
        [SerializeField] private Camera gameCamera;

        [Header("When played straight from the editor")]
        [SerializeField] private TimeOfDay timeOfDay = TimeOfDay.Day;
        [SerializeField] private WeatherKind weather = WeatherKind.Dry;
        [Tooltip("How much faster than real time the clock runs. 0 = it stays the same time.")]
        [SerializeField] private float timeScale;
        [SerializeField] private bool changingWeather;

        private static readonly int AmbientSkyId = Shader.PropertyToID("_GTR_AmbientSky");
        private static readonly int AmbientEquatorId = Shader.PropertyToID("_GTR_AmbientEquator");
        private static readonly int AmbientGroundId = Shader.PropertyToID("_GTR_AmbientGround");
        private static readonly int SkyTopId = Shader.PropertyToID("_GTR_SkyTop");
        private static readonly int SkyHorizonId = Shader.PropertyToID("_GTR_SkyHorizon");
        private static readonly int WetnessId = Shader.PropertyToID("_GTR_Wetness");
        private static readonly int SunDirId = Shader.PropertyToID("_GTR_SunDir");
        private static readonly int SunColorId = Shader.PropertyToID("_GTR_SunColor");
        private static readonly int MoonDirId = Shader.PropertyToID("_GTR_MoonDir");
        private static readonly int SkyParamsId = Shader.PropertyToID("_GTR_SkyParams");
        private static readonly int CloudColorId = Shader.PropertyToID("_GTR_CloudColor");
        private static readonly int CameraVelocityId = Shader.PropertyToID("_GTR_CameraVelocity");

        private Light _sun;
        private Atmosphere _atmosphere;
        private TrackLighting _trackLights;
        private GameObject _skyDome;
        private Material _skyMaterial;
        private RainEffect _rainEffect;
        private WetSpray _spray;

        private bool _configured;
        private float _hour;
        private float _cloud, _rain, _cloudTarget, _rainTarget;
        private float _nextChange;
        private System.Random _random = new System.Random(1);
        private Vector3 _wind;
        private float _drift;
        private float _shelter;
        private Vector3 _lastCamera;
        private bool _haveLastCamera;
        private Vector3 _cameraVelocity;
        private SkyLook _look;
        private string _lastLabel;

        /// <summary>Clock, 0..24 hours.</summary>
        public float Hour => _hour;
        public float CloudCover => _cloud;
        public float RainAmount => _rain;
        public float Wetness => TrackConditions.Wetness;
        /// <summary>How much faster than real time the clock runs (0 = stopped).</summary>
        public float TimeScale => timeScale;
        public bool ChangingWeather => changingWeather;
        /// <summary>What the time of day and weather were set to, after picking any random ones.</summary>
        public TimeOfDay StartTime { get; private set; }
        public WeatherKind StartWeather { get; private set; }
        public SkyLook Look => _look;
        /// <summary>The weather right now (it can drift away from <see cref="StartWeather"/>).</summary>
        public WeatherKind Current => Classify(_cloud, _rain);

        /// <summary>
        /// While a replay is shown the clock and the weather don't move on their own: the replay
        /// shows the moment it recorded with <see cref="ShowMoment"/>. The clouds still drift.
        /// </summary>
        public bool Held { get; set; }

        /// <summary>Things worth telling the driver: "RAIN", "HEAVY RAIN", "RAIN EASING", "TRACK DRYING".</summary>
        public event Action<string> Announce;

        // ------------------------------------------------------------ setup

        /// <summary>Sets the time, weather and whether either changes during the drive.</summary>
        /// <param name="clockSpeed">How much faster than real time the clock runs; 0 keeps the time fixed.</param>
        public void Configure(TimeOfDay time, WeatherKind kind, float clockSpeed, bool changing, int seed)
        {
            _random = new System.Random(seed);
            if (time == TimeOfDay.Random) time = (TimeOfDay)_random.Next(4);
            if (kind == WeatherKind.Random) kind = (WeatherKind)_random.Next(4);
            StartTime = time;
            StartWeather = kind;
            timeOfDay = time;
            weather = kind;
            timeScale = Mathf.Max(0f, clockSpeed);
            changingWeather = changing;

            _hour = HourOf(time);
            Targets(kind, out _cloudTarget, out _rainTarget);
            _cloud = _cloudTarget;
            _rain = _rainTarget;
            TrackConditions.Wetness = WetnessFor(_rain);
            TrackConditions.Rain = _rain;
            float angle = (float)_random.NextDouble() * Mathf.PI * 2f;
            _wind = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 1.5f;
            _drift = (float)_random.NextDouble() * 50f;
            _nextChange = NextChangeDelay();
            CarLamps.HeadlightLevel = HeadlightTarget(_atmosphere != null ? _atmosphere.Evaluate(_hour, _cloud, _rain).Darkness : 0f);
            _lastLabel = Label();
            _configured = true;
            ApplyLook();
        }

        /// <summary>The weather right now (not the clock), to carry into the next session of a race weekend.</summary>
        public WeatherState Capture() => new WeatherState
        {
            Cloud = _cloud,
            Rain = _rain,
            CloudTarget = _cloudTarget,
            RainTarget = _rainTarget,
            Wetness = TrackConditions.Wetness,
            NextChange = _nextChange,
        };

        /// <summary>Picks up the weather where a previous session left it. Call after <see cref="Configure"/>.</summary>
        public void Restore(WeatherState state)
        {
            _cloud = state.Cloud;
            _rain = state.Rain;
            _cloudTarget = state.CloudTarget;
            _rainTarget = state.RainTarget;
            _nextChange = state.NextChange > 0f ? state.NextChange : NextChangeDelay();
            TrackConditions.Wetness = state.Wetness;
            TrackConditions.Rain = _rain;
            CarLamps.HeadlightLevel = HeadlightTarget(_atmosphere != null ? _atmosphere.Evaluate(_hour, _cloud, _rain).Darkness : 0f);
            _lastLabel = Label();
            if (_configured) ApplyLook();
        }

        /// <summary>
        /// Shows a recorded moment (replays): the clock, clouds, rain and water on the road. Use
        /// with <see cref="Held"/>; <see cref="Capture"/>, <see cref="Hour"/> and
        /// <see cref="Restore"/> bring back the live weather afterwards.
        /// </summary>
        public void ShowMoment(float hour, float cloud, float rain, float wetness)
        {
            _hour = Mathf.Repeat(hour, 24f);
            _cloud = Mathf.Clamp01(cloud);
            _rain = Mathf.Clamp01(rain);
            TrackConditions.Wetness = Mathf.Clamp01(wetness);
            TrackConditions.Rain = _rain;
            _lastLabel = Label();
            if (_configured) ApplyLook();
        }

        /// <summary>Puts the clock back (after a replay).</summary>
        public void SetHour(float hour)
        {
            _hour = Mathf.Repeat(hour, 24f);
            if (_configured) ApplyLook();
        }

        public static float HourOf(TimeOfDay time)
        {
            switch (time)
            {
                case TimeOfDay.Dawn: return Atmosphere.DawnHour;
                case TimeOfDay.Dusk: return Atmosphere.DuskHour;
                case TimeOfDay.Night: return Atmosphere.NightHour;
                default: return Atmosphere.DayHour;
            }
        }

        private static void Targets(WeatherKind kind, out float cloud, out float rain)
        {
            switch (kind)
            {
                case WeatherKind.Overcast: cloud = 0.9f; rain = 0f; break;
                case WeatherKind.LightRain: cloud = 0.93f; rain = 0.35f; break;
                case WeatherKind.HeavyRain: cloud = 1f; rain = 1f; break;
                default: cloud = 0.18f; rain = 0f; break;
            }
        }

        /// <summary>How wet the road ends up in steady rain.</summary>
        private static float WetnessFor(float rain) => rain > 0.02f ? Mathf.Lerp(0.45f, 1f, rain) : 0f;

        private float NextChangeDelay() => 70f + (float)_random.NextDouble() * 90f;

        private void Awake()
        {
            if (gameCamera == null) gameCamera = Camera.main;
            _sun = RenderSettings.sun;
            if (_sun == null)
                foreach (Light light in FindObjectsByType<Light>())
                    if (light.type == LightType.Directional) { _sun = light; break; }
            _trackLights = FindAnyObjectByType<TrackLighting>();

            // The track as built is the daytime look.
            Color sky = gameCamera != null ? gameCamera.backgroundColor : RenderSettings.fogColor;
            _atmosphere = new Atmosphere(sky, RenderSettings.fogColor, RenderSettings.fogStartDistance, RenderSettings.fogEndDistance,
                _sun != null ? _sun.color : Color.white, _sun != null ? _sun.intensity : 1f,
                _sun != null ? _sun.transform.rotation : Quaternion.Euler(30f, 45f, 0f),
                RenderSettings.ambientSkyColor, RenderSettings.ambientEquatorColor, RenderSettings.ambientGroundColor);

            if (skyShader == null) skyShader = Shader.Find("GTR/Retro Sky");
            if (rainShader == null) rainShader = Shader.Find("GTR/Retro Rain");
            if (sprayShader == null) sprayShader = Shader.Find("GTR/Retro Spray");
            BuildSkyDome();
            _rainEffect = RainEffect.Create(transform, rainShader);
            _spray = WetSpray.Create(transform, sprayShader);
        }

        private void Start()
        {
            if (!_configured) Configure(timeOfDay, weather, timeScale, changingWeather, Environment.TickCount);
        }

        private void OnDisable()
        {
            // Leave nothing behind for the menu or the next scene.
            Shader.SetGlobalVector(AmbientSkyId, Vector4.zero);
            Shader.SetGlobalFloat(WetnessId, 0f);
            Shader.SetGlobalVector(SkyParamsId, Vector4.zero);
            Shader.SetGlobalVector(CameraVelocityId, Vector4.zero);
            RetroLights.Clear();
            TrackConditions.Reset();
            CarLamps.HeadlightLevel = 0f;
            if (_rainEffect != null) _rainEffect.Apply(0f, 1f, Vector3.zero, Color.clear);
        }

        private void OnDestroy()
        {
            if (_skyMaterial != null) Destroy(_skyMaterial);
        }

        private void BuildSkyDome()
        {
            if (skyShader == null) return;
            _skyMaterial = new Material(skyShader) { name = "GTR Sky (runtime)" };
            _skyDome = new GameObject("Sky Dome");
            _skyDome.transform.SetParent(transform, false);
            _skyDome.AddComponent<MeshFilter>().sharedMesh = SkyMesh();
            var renderer = _skyDome.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _skyMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        /// <summary>A low-poly sphere of directions; the shader puts it around the camera.</summary>
        private static Mesh SkyMesh()
        {
            const int rings = 12, segments = 24;
            var vertices = new Vector3[(rings + 1) * (segments + 1)];
            var triangles = new int[rings * segments * 6];
            for (int r = 0; r <= rings; r++)
            {
                float lat = Mathf.Lerp(-90f, 90f, (float)r / rings) * Mathf.Deg2Rad;
                for (int s = 0; s <= segments; s++)
                {
                    float lon = (float)s / segments * Mathf.PI * 2f;
                    vertices[r * (segments + 1) + s] = new Vector3(Mathf.Cos(lat) * Mathf.Cos(lon), Mathf.Sin(lat), Mathf.Cos(lat) * Mathf.Sin(lon));
                }
            }
            int t = 0;
            for (int r = 0; r < rings; r++)
            {
                for (int s = 0; s < segments; s++)
                {
                    int a = r * (segments + 1) + s, b = a + segments + 1;
                    triangles[t++] = a; triangles[t++] = b; triangles[t++] = a + 1;
                    triangles[t++] = a + 1; triangles[t++] = b; triangles[t++] = b + 1;
                }
            }
            var mesh = new Mesh { name = "Sky Dome", vertices = vertices, triangles = triangles };
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100000f);
            return mesh;
        }

        // ------------------------------------------------------------ loop

        private void Update()
        {
            if (!_configured) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            if (Held)
            {
                _drift += dt * (0.004f + 0.01f * _cloud);
                ApplyLook();
                return;
            }

            _hour = Mathf.Repeat(_hour + dt * timeScale / 3600f, 24f);
            _drift += dt * (0.004f + 0.01f * _cloud);
            UpdateWeather(dt);
            ApplyLook();
        }

        private void UpdateWeather(float dt)
        {
            if (changingWeather)
            {
                _nextChange -= dt;
                if (_nextChange <= 0f)
                {
                    WeatherKind next = NextWeather(Classify(_cloudTarget, _rainTarget));
                    Targets(next, out _cloudTarget, out _rainTarget);
                    _nextChange = NextChangeDelay();
                }
            }

            // Clouds roll in before it rains, and the rain stops before they clear.
            _cloud = Mathf.MoveTowards(_cloud, _rain > 0.02f ? Mathf.Max(_cloudTarget, 0.85f) : _cloudTarget, dt / 40f);
            float rainTarget = _cloud > 0.8f ? _rainTarget : 0f;
            _rain = Mathf.MoveTowards(_rain, rainTarget, dt / 30f);
            TrackConditions.Rain = _rain;

            // The road soaks up quickly in heavy rain and dries slowly afterwards.
            float wet = TrackConditions.Wetness;
            float target = WetnessFor(_rain);
            if (wet < target) wet = Mathf.Min(target, wet + dt * (0.2f + _rain) / 60f);
            else if (wet > target) wet = Mathf.Max(target, wet - dt / (_cloud > 0.7f ? 360f : 180f));
            TrackConditions.Wetness = wet;

            string label = Label();
            if (label != _lastLabel)
            {
                string news = label == "HEAVY RAIN" ? "HEAVY RAIN"
                    : label == "LIGHT RAIN" ? (_lastLabel == "HEAVY RAIN" ? "RAIN EASING" : "RAIN")
                    : _lastLabel == "LIGHT RAIN" ? "RAIN HAS STOPPED"
                    : null;
                _lastLabel = label;
                if (news != null) Announce?.Invoke(news);
            }
        }

        private WeatherKind NextWeather(WeatherKind now)
        {
            bool up = _random.NextDouble() < 0.5;
            switch (now)
            {
                case WeatherKind.Dry: return WeatherKind.Overcast;
                case WeatherKind.Overcast: return up ? WeatherKind.LightRain : WeatherKind.Dry;
                case WeatherKind.LightRain: return up ? WeatherKind.HeavyRain : WeatherKind.Overcast;
                default: return WeatherKind.LightRain;
            }
        }

        private static WeatherKind Classify(float cloud, float rain)
        {
            if (rain > 0.55f) return WeatherKind.HeavyRain;
            if (rain > 0.05f) return WeatherKind.LightRain;
            return cloud > 0.6f ? WeatherKind.Overcast : WeatherKind.Dry;
        }

        /// <summary>The weather right now, for the HUD: DRY, OVERCAST, LIGHT RAIN or HEAVY RAIN.</summary>
        public string Label()
        {
            switch (Classify(_cloud, _rain))
            {
                case WeatherKind.HeavyRain: return "HEAVY RAIN";
                case WeatherKind.LightRain: return "LIGHT RAIN";
                case WeatherKind.Overcast: return "OVERCAST";
                default: return "DRY";
            }
        }

        /// <summary>Clock and weather for the HUD, e.g. "18:42  LIGHT RAIN" or "09:10  DRY  WET TRACK".</summary>
        public string Status
        {
            get
            {
                string text = $"{ClockText(_hour)}  {Label()}";
                float wet = TrackConditions.Wetness;
                if (_rain <= 0.05f && wet > 0.12f) text += wet > 0.45f ? "  WET TRACK" : "  DAMP";
                return text;
            }
        }

        public static string ClockText(float hour)
        {
            hour = Mathf.Repeat(hour, 24f);
            int minutes = Mathf.FloorToInt(hour * 60f);
            return $"{minutes / 60:00}:{minutes % 60:00}";
        }

        public static string Name(TimeOfDay time) => time.ToString();

        public static string Name(WeatherKind kind)
        {
            switch (kind)
            {
                case WeatherKind.LightRain: return "Light rain";
                case WeatherKind.HeavyRain: return "Heavy rain";
                default: return kind.ToString();
            }
        }

        private static float HeadlightTarget(float darkness) => darkness > 0.2f || TrackConditions.Rain > 0.05f ? 1f : 0f;

        // ------------------------------------------------------------ apply

        private void ApplyLook()
        {
            if (_atmosphere == null) return;
            SkyLook look = _atmosphere.Evaluate(_hour, _cloud, _rain);
            _look = look;

            RenderSettings.fogColor = look.Fog;
            RenderSettings.fogStartDistance = look.FogStart;
            RenderSettings.fogEndDistance = look.FogEnd;
            RenderSettings.ambientSkyColor = look.AmbientSky;
            RenderSettings.ambientEquatorColor = look.AmbientEquator;
            RenderSettings.ambientGroundColor = look.AmbientGround;
            if (_sun != null)
            {
                _sun.transform.rotation = look.LightRotation;
                _sun.color = look.LightColor;
                _sun.intensity = look.LightIntensity;
            }
            if (gameCamera != null) gameCamera.backgroundColor = look.SkyHorizon;

            Shader.SetGlobalVector(AmbientSkyId, new Vector4(look.AmbientSky.r, look.AmbientSky.g, look.AmbientSky.b, 1f));
            Shader.SetGlobalColor(AmbientEquatorId, look.AmbientEquator);
            Shader.SetGlobalColor(AmbientGroundId, look.AmbientGround);
            Shader.SetGlobalColor(SkyTopId, look.SkyTop);
            Shader.SetGlobalColor(SkyHorizonId, look.SkyHorizon);
            Shader.SetGlobalFloat(WetnessId, TrackConditions.Wetness);
            Vector3 sun = look.SunDirection, moon = look.MoonDirection;
            Shader.SetGlobalVector(SunDirId, new Vector4(sun.x, sun.y, sun.z, look.SunVisible));
            Shader.SetGlobalColor(SunColorId, look.LightColor);
            Shader.SetGlobalVector(MoonDirId, new Vector4(moon.x, moon.y, moon.z, look.MoonVisible));
            Shader.SetGlobalVector(SkyParamsId, new Vector4(look.Stars, _cloud, _drift, 0f));
            Shader.SetGlobalVector(CloudColorId, new Vector4(look.Clouds.r, look.Clouds.g, look.Clouds.b, look.CloudShade));
        }

        private void LateUpdate()
        {
            if (!_configured) return;
            float dt = Time.deltaTime;
            Vector3 camera = gameCamera != null ? gameCamera.transform.position : transform.position;

            if (dt > 0f)
            {
                if (_haveLastCamera)
                {
                    Vector3 velocity = (camera - _lastCamera) / dt;
                    // A camera cut (reset, camera change) isn't speed.
                    if (velocity.sqrMagnitude > 150f * 150f) velocity = _cameraVelocity;
                    _cameraVelocity = Vector3.Lerp(_cameraVelocity, velocity, Mathf.Clamp01(dt * 10f));
                }
                _lastCamera = camera;
                _haveLastCamera = true;

                // Under a roof (tunnel, gantry) no rain falls on the camera.
                bool covered = Physics.Raycast(camera + Vector3.up * 0.5f, Vector3.up, out RaycastHit hit, 40f, ~0, QueryTriggerInteraction.Ignore)
                               && hit.rigidbody == null;
                _shelter = Mathf.MoveTowards(_shelter, covered ? 1f : 0f, dt * 2.5f);

                CarLamps.HeadlightLevel = Mathf.MoveTowards(CarLamps.HeadlightLevel, HeadlightTarget(_look.Darkness), dt * 3f);
            }
            Shader.SetGlobalVector(CameraVelocityId, _cameraVelocity);

            if (_rainEffect != null) _rainEffect.Apply(_rain, _shelter, _wind * (0.5f + _rain), _look.RainColor, CarCockpit.AnyViewed);
            if (_spray != null)
            {
                Color spray = _look.RainColor * 0.8f;
                spray.a = 0.3f;
                _spray.Emit(dt, TrackConditions.Wetness, spray, camera);
            }

            // Lights: the track's when it's dark (floodlights also in heavy rain), every car's lamps.
            RetroLights.Begin();
            float dark = _look.Darkness;
            if (_trackLights != null)
                _trackLights.AddLights(Mathf.Clamp01(dark * 1.3f + _rain * 0.25f), Mathf.Clamp01(dark * 1.5f));
            foreach (CarLamps lamps in CarLamps.All) lamps.AddLights(Mathf.Lerp(0.6f, 1f, dark));
            RetroLights.Upload(camera);
        }
    }

    /// <summary>Clouds, rain and water on the track at a moment (see <see cref="WeatherSystem.Capture"/>).</summary>
    public struct WeatherState
    {
        public float Cloud, Rain, CloudTarget, RainTarget, Wetness, NextChange;
    }
}
