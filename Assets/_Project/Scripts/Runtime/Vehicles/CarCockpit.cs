using System;
using System.Collections.Generic;
using UnityEngine;

namespace GTR.Vehicles
{
    /// <summary>One dial of a cockpit: where it is on the dash (model space) and how its needle sweeps.</summary>
    [Serializable]
    public class CockpitGauge
    {
        [Tooltip("rpm, speed, boost, temp, fuel, oil or volt.")]
        public string kind = "rpm";
        public Vector3 centre;
        [Tooltip("Out of the dial face, towards the driver.")]
        public Vector3 normal = Vector3.back;
        [Tooltip("Up on the dial face (the needle points here at 0°).")]
        public Vector3 up = Vector3.up;
        public float radius = 0.05f;
        [Tooltip("Value at angleMin and at angleMax (rpm, km/h; other dials are 0..1 or their own unit).")]
        public float min, max = 1f;
        [Tooltip("Needle angles at min and max, degrees clockwise from up, as the driver sees them.")]
        public float angleMin = -135f, angleMax = 135f;
        public Color needle = new Color(0.98f, 0.42f, 0.1f);
    }

    /// <summary>A mirror's glass in model space: centre, facing (towards the driver) and size in metres.</summary>
    [Serializable]
    public class CockpitMirror
    {
        public Vector3 centre;
        public Vector3 normal = Vector3.back;
        public Vector2 size = new Vector2(0.12f, 0.07f);
    }

    /// <summary>
    /// The cockpit of a car model, written by the Blender generator next to the model as
    /// &lt;id&gt;_Cockpit.json (see docs/INTERIORS.md). Model space: metres, +Z forward, +Y up.
    /// </summary>
    [Serializable]
    public class CockpitData
    {
        public string id;
        [Tooltip("Driver on the right.")]
        public bool rhd;
        [Tooltip("The driver's eye: where the in-car camera sits.")]
        public Vector3 eye = new Vector3(-0.36f, 1.1f, -0.2f);
        [Tooltip("The in-car camera looks down this much, degrees.")]
        public float pitch = 3f;
        [Tooltip("The in-car camera's vertical field of view, degrees.")]
        public float fov = 56f;
        public Vector3 steeringHub;
        [Tooltip("The steering column, pointing away from the driver.")]
        public Vector3 steeringAxis = Vector3.forward;
        [Tooltip("Steering wheel degrees per degree of front wheel.")]
        public float steeringRatio = 15f;
        public CockpitGauge[] gauges = Array.Empty<CockpitGauge>();
        public Vector3 mirrorCentre;
        public Vector3 mirrorNormal = Vector3.back;
        public Vector2 mirrorSize = new Vector2(0.22f, 0.05f);
        [Tooltip("Door mirror glass, left then right (empty on cars without door mirrors).")]
        public CockpitMirror[] doorMirrors = Array.Empty<CockpitMirror>();
        public bool shiftLight;
        public Vector3 shiftLightCentre;
        public float shiftLightRpm = 7000f;

        public static CockpitData FromJson(string json) => JsonUtility.FromJson<CockpitData>(json);
    }

    /// <summary>
    /// A car's cockpit: the modelled interior, a steering wheel that turns with the front wheels,
    /// needles on the dials that read the car (rev counter, speedometer, boost and the rest) and,
    /// on race cars, a shift light. The interior is only drawn while a camera is in the car
    /// (<see cref="SetViewed"/>); from outside, the windows are opaque, so nothing is lost.
    /// Added to every car model on import by CarModelPostprocessor, from the model's &lt;id&gt;_Cockpit.json.
    /// </summary>
    [DisallowMultipleComponent]
    public class CarCockpit : MonoBehaviour
    {
        /// <summary>Near clip plane for cameras in the car (the A-pillars and wheel are close).</summary>
        public const float NearClip = 0.03f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int EmissionId = Shader.PropertyToID("_Emission");
        private static readonly int GlowMapId = Shader.PropertyToID("_GlowMap");
        private static readonly int AffineId = Shader.PropertyToID("_AffineStrength");

        private static Mesh _needleMesh, _capMesh;

        [SerializeField] private CockpitData data = new CockpitData();
        [SerializeField] private Transform steeringWheel;
        [SerializeField] private Renderer[] interior = Array.Empty<Renderer>();

        private readonly HashSet<object> _viewers = new HashSet<object>();
        private VehicleController _car;
        private Transform[] _needles;
        private float[] _fractions;
        private GameObject _gaugeRoot;
        private Renderer _shift;
        private Material _shiftOn, _shiftOff;
        private readonly List<Material> _materials = new List<Material>();
        private CarMirrors _mirrors;
        private float _boost;
        private float _wheelAngle;
        private bool _snap = true;

        private static int _viewedCount;

        /// <summary>True while any camera is in any car (rain leaves the cabin alone, for one).</summary>
        public static bool AnyViewed => _viewedCount > 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _viewedCount = 0;

        public CockpitData Data => data;
        public Transform SteeringWheel => steeringWheel;
        public bool Viewed => _viewers.Count > 0;
        /// <summary>Steering wheel angle in degrees, positive clockwise as the driver sees it.</summary>
        public float WheelAngle => _wheelAngle;
        public VehicleController Car => _car != null ? _car : (_car = GetComponentInParent<VehicleController>());

        /// <summary>The driver's eye in world space.</summary>
        public Vector3 EyePosition => transform.TransformPoint(data.eye);
        /// <summary>Where the in-car camera looks with no head movement.</summary>
        public Quaternion EyeRotation => transform.rotation * Quaternion.Euler(data.pitch, 0f, 0f);

        /// <summary>The cockpit under a car (null for cars without one).</summary>
        public static CarCockpit Of(Component car) => car != null ? car.GetComponentInChildren<CarCockpit>(true) : null;

        /// <summary>Set up on import (CarModelPostprocessor).</summary>
        public void Configure(CockpitData cockpit, Transform wheel, Renderer[] renderers)
        {
            data = cockpit ?? new CockpitData();
            steeringWheel = wheel;
            interior = renderers ?? Array.Empty<Renderer>();
            foreach (Renderer r in interior) if (r != null) r.enabled = false;
        }

        private void Awake()
        {
            _car = GetComponentInParent<VehicleController>();
            ApplyVisibility();
        }

        private void OnDestroy()
        {
            if (Viewed) _viewedCount = Mathf.Max(0, _viewedCount - 1);
            _viewers.Clear();
            foreach (Material m in _materials)
            {
                if (m == null) continue;
                if (Application.isPlaying) Destroy(m);
                else DestroyImmediate(m);
            }
            _materials.Clear();
        }

        /// <summary>
        /// Shows the interior while any camera that asked for it is in the car. Each caller passes
        /// itself and takes itself away again, so the in-car view, a replay and photo mode don't
        /// switch it off under each other.
        /// </summary>
        public void SetViewed(object viewer, bool viewed)
        {
            if (viewer == null) return;
            bool wasViewed = Viewed;
            bool changed = viewed ? _viewers.Add(viewer) : _viewers.Remove(viewer);
            if (!changed) return;
            if (Viewed != wasViewed) _viewedCount = Mathf.Max(0, _viewedCount + (Viewed ? 1 : -1));
            if (viewed && _viewers.Count == 1) _snap = true;
            ApplyVisibility();
        }

        private void ApplyVisibility()
        {
            bool on = Viewed;
            foreach (Renderer r in interior) if (r != null) r.enabled = on;
            if (on && _gaugeRoot == null) BuildNeedles();
            if (_gaugeRoot != null) _gaugeRoot.SetActive(on);
            // Live mirrors only while someone sits in the car, and only if the player wants them.
            bool mirrors = on && CarMirrors.Enabled && Application.isPlaying;
            if (mirrors && _mirrors == null) _mirrors = CarMirrors.Create(this);
            if (_mirrors != null) _mirrors.SetActive(mirrors);
            if (on) UpdateCockpit(0f);
        }

        private void LateUpdate()
        {
            if (!Viewed) return;
            UpdateCockpit(Mathf.Min(Time.unscaledDeltaTime, 0.1f));
        }

        // ------------------------------------------------------------ needles and wheel

        /// <summary>Moves the wheel and needles to the car's state (dt 0 = no smoothing).</summary>
        public void UpdateCockpit(float dt)
        {
            VehicleController car = Car;
            float steer = car != null ? car.SteerAngle : 0f;
            _wheelAngle = Mathf.Clamp(steer * data.steeringRatio, -540f, 540f);
            if (steeringWheel != null)
                steeringWheel.localRotation = Quaternion.AngleAxis(-_wheelAngle, AxisOrForward(data.steeringAxis));

            if (_needles == null) return;
            float blend = _snap || dt <= 0f ? 1f : 1f - Mathf.Exp(-16f * dt);
            for (int i = 0; i < _needles.Length; i++)
            {
                CockpitGauge g = data.gauges[i];
                float target = Fraction(g, car, dt);
                _fractions[i] = Mathf.Lerp(_fractions[i], target, blend);
                _needles[i].localRotation = DialRotation(g) * Quaternion.AngleAxis(-NeedleAngle(g, _fractions[i]), Vector3.forward);
            }
            _snap = false;

            if (_shift != null && car != null)
            {
                bool lit = car.EngineRpm >= data.shiftLightRpm || (car.EngineRpm > data.shiftLightRpm - 250f && Mathf.Repeat(Time.unscaledTime * 8f, 1f) < 0.5f);
                _shift.sharedMaterial = lit ? _shiftOn : _shiftOff;
            }
        }

        /// <summary>Needle angle, degrees clockwise from up as the driver sees it, for a 0..1 reading.</summary>
        public static float NeedleAngle(CockpitGauge g, float fraction) =>
            Mathf.Lerp(g.angleMin, g.angleMax, Mathf.Clamp01(fraction));

        /// <summary>Turns needle space (points up +Y, faces the driver from -Z) onto the dial.</summary>
        public static Quaternion DialRotation(CockpitGauge g) =>
            Quaternion.LookRotation(-AxisOrForward(g.normal, Vector3.back), AxisOrForward(g.up, Vector3.up));

        /// <summary>What a dial reads, as a fraction of its scale.</summary>
        public float Fraction(CockpitGauge g, VehicleController car, float dt)
        {
            float span = Mathf.Max(1e-4f, g.max - g.min);
            if (car == null) return 0f;
            CarSpec spec = car.Spec;
            float redline = spec != null ? spec.redlineRpm : 7000f;
            float rpmFraction = Mathf.Clamp01(car.EngineRpm / Mathf.Max(1000f, redline));
            switch (g.kind)
            {
                case "rpm":
                    return (car.EngineRpm - g.min) / span;
                case "speed":
                    return (Mathf.Abs(car.SpeedKmh) - g.min) / span;
                case "boost":
                {
                    // Vacuum off the throttle, boost building with revs on it.
                    float spool = Mathf.SmoothStep(0.25f, 0.65f, rpmFraction);
                    float target = car.Throttle > 0.1f ? Mathf.Lerp(0.3f, 0.95f, spool * car.Throttle) : 0.18f;
                    _boost = dt > 0f ? Mathf.Lerp(_boost, target, 1f - Mathf.Exp(-4f * dt)) : target;
                    return _boost;
                }
                case "oil":
                    return 0.25f + 0.55f * rpmFraction;
                case "volt":
                    return 0.62f + 0.03f * rpmFraction;
                case "temp":
                    return 0.5f + 0.04f * rpmFraction;
                case "fuel":
                    return 0.78f;
                default:
                    return 0f;
            }
        }

        private static Vector3 AxisOrForward(Vector3 v, Vector3 fallback = default)
        {
            if (v.sqrMagnitude > 1e-6f) return v.normalized;
            return fallback == default ? Vector3.forward : fallback;
        }

        private void BuildNeedles()
        {
            _gaugeRoot = new GameObject("Gauges");
            _gaugeRoot.layer = gameObject.layer;
            _gaugeRoot.transform.SetParent(transform, false);

            Material source = interior.Length > 0 && interior[0] != null ? interior[0].sharedMaterial : null;
            Material cap = MakeMaterial(source, new Color(0.04f, 0.04f, 0.045f), 0f);

            int count = data.gauges != null ? data.gauges.Length : 0;
            _needles = new Transform[count];
            _fractions = new float[count];
            for (int i = 0; i < count; i++)
            {
                CockpitGauge g = data.gauges[i];
                Vector3 n = AxisOrForward(g.normal, Vector3.back);
                Material needle = MakeMaterial(source, g.needle, 0.35f);

                var go = new GameObject($"Needle {g.kind}");
                go.layer = gameObject.layer;
                go.transform.SetParent(_gaugeRoot.transform, false);
                go.transform.localPosition = g.centre + n * 0.004f;
                go.transform.localScale = Vector3.one * g.radius;
                go.AddComponent<MeshFilter>().sharedMesh = NeedleMesh;
                Setup(go.AddComponent<MeshRenderer>(), needle);
                _needles[i] = go.transform;

                var hub = new GameObject("Cap");
                hub.layer = gameObject.layer;
                hub.transform.SetParent(_gaugeRoot.transform, false);
                hub.transform.localPosition = g.centre + n * 0.007f;
                hub.transform.localRotation = DialRotation(g);
                hub.transform.localScale = Vector3.one * g.radius;
                hub.AddComponent<MeshFilter>().sharedMesh = CapMesh;
                Setup(hub.AddComponent<MeshRenderer>(), cap);
            }

            if (data.shiftLight)
            {
                _shiftOff = MakeMaterial(source, new Color(0.18f, 0.03f, 0.02f), 0f);
                _shiftOn = MakeMaterial(source, new Color(1f, 0.15f, 0.05f), 1f);
                var lamp = new GameObject("Shift Light");
                lamp.layer = gameObject.layer;
                lamp.transform.SetParent(_gaugeRoot.transform, false);
                Vector3 n = data.gauges != null && data.gauges.Length > 0 ? AxisOrForward(data.gauges[0].normal, Vector3.back) : Vector3.back;
                Vector3 up = data.gauges != null && data.gauges.Length > 0 ? AxisOrForward(data.gauges[0].up, Vector3.up) : Vector3.up;
                lamp.transform.localPosition = data.shiftLightCentre + n * 0.002f;
                lamp.transform.localRotation = Quaternion.LookRotation(-n, up);
                lamp.transform.localScale = new Vector3(0.05f, 0.008f, 1f);
                lamp.AddComponent<MeshFilter>().sharedMesh = CapMesh;
                _shift = lamp.AddComponent<MeshRenderer>();
                Setup(_shift, _shiftOff);
            }
        }

        private static void Setup(Renderer renderer, Material material)
        {
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private Material MakeMaterial(Material source, Color color, float emission)
        {
            Material m;
            if (source != null) m = new Material(source);
            else
            {
                Shader shader = Shader.Find("GTR/Retro Lit");
                m = new Material(shader != null ? shader : Shader.Find("Universal Render Pipeline/Unlit"));
            }
            m.name = "Cockpit " + color;
            if (m.HasProperty(BaseMapId)) m.SetTexture(BaseMapId, Texture2D.whiteTexture);
            if (m.HasProperty(GlowMapId)) m.SetTexture(GlowMapId, Texture2D.blackTexture);
            if (m.HasProperty(BaseColorId)) m.SetColor(BaseColorId, color);
            if (m.HasProperty(EmissionId)) m.SetFloat(EmissionId, emission);
            if (m.HasProperty(AffineId)) m.SetFloat(AffineId, 0f);
            _materials.Add(m);
            return m;
        }

        /// <summary>A needle one unit long (scaled by the dial's radius): points up +Y, both sides drawn.</summary>
        private static Mesh NeedleMesh
        {
            get
            {
                if (_needleMesh != null) return _needleMesh;
                var v = new[]
                {
                    new Vector3(-0.045f, -0.18f, 0f), new Vector3(0.045f, -0.18f, 0f),
                    new Vector3(0.022f, 0.86f, 0f), new Vector3(-0.022f, 0.86f, 0f),
                };
                _needleMesh = new Mesh { name = "Cockpit Needle", vertices = v, normals = Normals(v.Length) };
                _needleMesh.triangles = new[] { 0, 3, 2, 0, 2, 1, 0, 2, 3, 0, 1, 2 };
                _needleMesh.uv = new Vector2[v.Length];
                return _needleMesh;
            }
        }

        /// <summary>A disc of radius 0.14 (scaled by the dial's radius), facing -Z, both sides drawn.</summary>
        private static Mesh CapMesh
        {
            get
            {
                if (_capMesh != null) return _capMesh;
                const int sides = 8;
                var v = new Vector3[sides + 1];
                var t = new List<int>();
                for (int i = 0; i < sides; i++)
                {
                    float a = Mathf.PI * 2f * i / sides;
                    v[i + 1] = new Vector3(Mathf.Sin(a), Mathf.Cos(a), 0f) * 0.14f;
                    int j = i + 1, k = (i + 1) % sides + 1;
                    t.AddRange(new[] { 0, j, k, 0, k, j });
                }
                _capMesh = new Mesh { name = "Cockpit Cap", vertices = v, normals = Normals(v.Length) };
                _capMesh.triangles = t.ToArray();
                _capMesh.uv = new Vector2[v.Length];
                return _capMesh;
            }
        }

        private static Vector3[] Normals(int count)
        {
            var n = new Vector3[count];
            for (int i = 0; i < count; i++) n[i] = Vector3.back;
            return n;
        }
    }
}
