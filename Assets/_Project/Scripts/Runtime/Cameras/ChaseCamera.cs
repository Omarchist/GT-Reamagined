using GTR.Vehicles;
using UnityEngine;

namespace GTR.Cameras
{
    /// <summary>
    /// Classic racing cameras: a lagging chase view, a bumper view, a hood view and the in-car view
    /// from the driver's seat (<see cref="CockpitView"/>; skipped for cars without a cockpit).
    /// </summary>
    public class ChaseCamera : MonoBehaviour
    {
        public enum Mode { Chase, Bumper, Hood, Cockpit }

        [SerializeField] private Transform target;
        [SerializeField] private Mode mode = Mode.Chase;

        [Header("Chase")]
        [SerializeField] private float distance = 6f;
        [SerializeField] private float height = 1.8f;
        [SerializeField] private float lookHeight = 0.9f;
        [Tooltip("Higher = stiffer follow.")]
        [SerializeField] private float positionDamping = 8f;
        [SerializeField] private float rotationDamping = 4f;
        [Tooltip("How far the camera may trail behind its usual spot at speed, in metres, so a fast car " +
                 "doesn't pull away from it.")]
        [SerializeField] private float maxLag = 3f;

        [Header("In-car views (local to the car)")]
        [SerializeField] private Vector3 bumperOffset = new Vector3(0f, 0.55f, 2.2f);
        [SerializeField] private Vector3 hoodOffset = new Vector3(0f, 1.25f, 0.6f);

        private float _yaw;
        private CockpitView _cockpit;
        private Camera _camera;
        private float _baseFov = -1f, _baseNear = -1f;

        public Transform Target { get => target; set { target = value; SnapToTarget(); } }
        public Mode CurrentMode => mode;
        /// <summary>The in-car view's state while <see cref="Mode.Cockpit"/> is on.</summary>
        public CockpitView Cockpit => _cockpit;
        /// <summary>Where the bumper and hood views sit on the car (car space); replays use the same.</summary>
        public Vector3 BumperOffset => bumperOffset;
        public Vector3 HoodOffset => hoodOffset;

        private void Awake() => EnsureSetup();

        /// <summary>The camera and its own lens (also outside Play mode, where Awake doesn't run).</summary>
        private void EnsureSetup()
        {
            if (_cockpit == null) _cockpit = new CockpitView(this);
            if (_camera != null) return;
            _camera = GetComponent<Camera>();
            if (_camera != null)
            {
                _baseFov = _camera.fieldOfView;
                _baseNear = _camera.nearClipPlane;
            }
        }

        private void Start() => SnapToTarget();

        private void OnEnable()
        {
            if (target != null && mode == Mode.Cockpit) SnapToTarget();
        }

        /// <summary>Out of the car while something else has the camera (a replay, photo mode).</summary>
        private void OnDisable() => LeaveCockpit();

        private void OnDestroy() => LeaveCockpit();

        public void Cycle()
        {
            int count = System.Enum.GetValues(typeof(Mode)).Length;
            mode = (Mode)(((int)mode + 1) % count);
            if (mode == Mode.Cockpit && CarCockpitOf(target) == null) mode = Mode.Chase;
            SnapToTarget();
        }

        /// <summary>Switches to a view (the in-car view falls back to the chase view for cars without a cockpit).</summary>
        public void SetMode(Mode value)
        {
            mode = value;
            if (mode == Mode.Cockpit && CarCockpitOf(target) == null) mode = Mode.Chase;
            SnapToTarget();
        }

        private static CarCockpit CarCockpitOf(Transform t) => t != null ? CarCockpit.Of(t) : null;

        public void SnapToTarget()
        {
            if (target == null) return;
            EnsureSetup();
            if (mode != Mode.Cockpit) LeaveCockpit();
            _yaw = target.eulerAngles.y;
            ApplyChase(1f, 1f);
            if (mode == Mode.Cockpit)
            {
                if (!_cockpit.Enter(target)) { mode = Mode.Chase; return; }
                _cockpit.Reset();
                _cockpit.Apply(_camera, 0f);
            }
            else if (mode != Mode.Chase) ApplyInCar();
        }

        private void LeaveCockpit()
        {
            if (_cockpit == null || !_cockpit.Active) return;
            _cockpit.Leave();
            if (_camera != null && _baseFov > 0f)
            {
                _camera.fieldOfView = _baseFov;
                _camera.nearClipPlane = _baseNear;
            }
        }

        private void LateUpdate()
        {
            if (target == null) return;

            if (mode == Mode.Chase)
            {
                float dt = Time.deltaTime;
                ApplyChase(1f - Mathf.Exp(-positionDamping * dt), 1f - Mathf.Exp(-rotationDamping * dt));
            }
            else if (mode == Mode.Cockpit)
            {
                if (_cockpit == null || !_cockpit.Active || _cockpit.Car != target) SnapToTarget();
                else _cockpit.Apply(_camera, Time.deltaTime);
            }
            else
            {
                ApplyInCar();
            }
        }

        private void ApplyChase(float positionBlend, float rotationBlend)
        {
            _yaw = Mathf.LerpAngle(_yaw, target.eulerAngles.y, rotationBlend);
            Quaternion yawRotation = Quaternion.Euler(0f, _yaw, 0f);
            Vector3 desired = target.position + yawRotation * new Vector3(0f, height, -distance);
            Vector3 position = Vector3.Lerp(transform.position, desired, positionBlend);
            Vector3 lag = position - desired;
            if (lag.sqrMagnitude > maxLag * maxLag) position = desired + lag.normalized * maxLag;
            transform.position = position;
            transform.LookAt(target.position + Vector3.up * lookHeight);
        }

        private void ApplyInCar()
        {
            Vector3 offset = mode == Mode.Bumper ? bumperOffset : hoodOffset;
            transform.SetPositionAndRotation(target.TransformPoint(offset), target.rotation);
        }
    }
}
