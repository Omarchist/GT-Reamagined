using System.Collections.Generic;
using GTR.Rendering;
using UnityEngine;

namespace GTR.Vehicles
{
    /// <summary>
    /// A car's lamps: headlamps and tail lamps that glow (from the lamp mask the Blender generator
    /// paints, see docs/CARS.md), brake lamps, and the headlight beam and red tail glow as
    /// <see cref="RetroLights"/>. Whether lamps are on is set for every car at once by the weather
    /// (<see cref="HeadlightLevel"/>); braking comes from the car itself.
    /// </summary>
    [DisallowMultipleComponent]
    public class CarLamps : MonoBehaviour
    {
        private static readonly int LampHeadId = Shader.PropertyToID("_LampHead");
        private static readonly int LampTailId = Shader.PropertyToID("_LampTail");
        private static readonly List<CarLamps> Active = new List<CarLamps>();

        private static readonly Color BeamColor = new Color(1f, 0.94f, 0.8f);
        private static readonly Color TailColor = new Color(1f, 0.08f, 0.05f);

        [Tooltip("Centre of the front of the car at headlamp height, car space.")]
        [SerializeField] private Vector3 headPoint = new Vector3(0f, 0.62f, 2.1f);
        [Tooltip("Centre of the back of the car at tail lamp height, car space.")]
        [SerializeField] private Vector3 tailPoint = new Vector3(0f, 0.75f, -2.1f);

        private VehicleController _car;
        private Renderer[] _renderers;
        private MaterialPropertyBlock _block;
        private float _head = -1f, _tail = -1f;

        /// <summary>Every car's headlamps, 0 (off) to 1 (on). Set by the weather.</summary>
        public static float HeadlightLevel { get; set; }

        public static IReadOnlyList<CarLamps> All => Active;

        public VehicleController Car => _car;
        public Vector3 HeadPosition => transform.TransformPoint(headPoint);
        public Vector3 TailPosition => transform.TransformPoint(tailPoint);
        /// <summary>Brake lamps lit (driver on the brakes or held on the grid).</summary>
        public bool Braking => _car != null && (_car.BrakeInput > 0.08f || _car.Held);

        /// <summary>Places the lamps at the front and back of the car's bounds (car space).</summary>
        public void Configure(Bounds bounds)
        {
            float lampHeight = Mathf.Clamp(bounds.min.y + 0.62f, 0.45f, 0.8f);
            headPoint = new Vector3(0f, lampHeight, bounds.max.z + 0.05f);
            tailPoint = new Vector3(0f, Mathf.Clamp(bounds.min.y + 0.75f, 0.5f, 0.95f), bounds.min.z - 0.05f);
        }

        private void Awake()
        {
            _car = GetComponent<VehicleController>();
            _block = new MaterialPropertyBlock();
            var found = new List<Renderer>();
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
                if (r.sharedMaterial != null && r.sharedMaterial.HasProperty(LampHeadId)) found.Add(r);
            _renderers = found.ToArray();
        }

        private void OnEnable() => Active.Add(this);

        private void OnDisable()
        {
            Active.Remove(this);
            Apply(0f, 0f);
        }

        private void LateUpdate()
        {
            float head = HeadlightLevel;
            float tail = Mathf.Max(head * 0.45f, Braking ? 1f : 0f);
            if (!Mathf.Approximately(head, _head) || !Mathf.Approximately(tail, _tail)) Apply(head, tail);
        }

        private void Apply(float head, float tail)
        {
            _head = head;
            _tail = tail;
            if (_renderers == null) return;
            foreach (Renderer r in _renderers)
            {
                if (r == null) continue;
                r.GetPropertyBlock(_block);
                _block.SetFloat(LampHeadId, head);
                _block.SetFloat(LampTailId, tail);
                r.SetPropertyBlock(_block);
            }
        }

        /// <summary>Adds this car's headlight beam and tail glow to this frame's lights.</summary>
        public void AddLights(float intensity)
        {
            if (_head > 0.01f)
            {
                Vector3 forward = transform.forward;
                Vector3 beam = (forward - transform.up * 0.07f).normalized;
                RetroLights.Add(new RetroLights.Source
                {
                    Position = HeadPosition + forward * 0.2f,
                    Direction = beam,
                    Range = 60f,
                    SpotAngle = 22f,
                    Color = BeamColor * (3.2f * _head * intensity),
                });
            }
            if (_tail > 0.01f)
            {
                RetroLights.Add(new RetroLights.Source
                {
                    Position = TailPosition - transform.forward * 0.3f,
                    Range = 6f,
                    Color = TailColor * (0.9f * _tail * intensity),
                });
            }
        }
    }
}
