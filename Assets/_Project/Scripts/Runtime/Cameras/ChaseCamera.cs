using UnityEngine;

namespace GTR.Cameras
{
    /// <summary>
    /// Classic racing cameras: a lagging chase view, a bumper view and a hood view.
    /// </summary>
    public class ChaseCamera : MonoBehaviour
    {
        public enum Mode { Chase, Bumper, Hood }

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

        public Transform Target { get => target; set { target = value; SnapToTarget(); } }
        public Mode CurrentMode => mode;
        /// <summary>Where the bumper and hood views sit on the car (car space); replays use the same.</summary>
        public Vector3 BumperOffset => bumperOffset;
        public Vector3 HoodOffset => hoodOffset;

        private void Start() => SnapToTarget();

        public void Cycle()
        {
            mode = (Mode)(((int)mode + 1) % 3);
            SnapToTarget();
        }

        public void SnapToTarget()
        {
            if (target == null) return;
            _yaw = target.eulerAngles.y;
            ApplyChase(1f, 1f);
            if (mode != Mode.Chase) ApplyInCar();
        }

        private void LateUpdate()
        {
            if (target == null) return;

            if (mode == Mode.Chase)
            {
                float dt = Time.deltaTime;
                ApplyChase(1f - Mathf.Exp(-positionDamping * dt), 1f - Mathf.Exp(-rotationDamping * dt));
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
