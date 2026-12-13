using GTR.Cameras;
using GTR.Input;
using UnityEngine;

namespace GTR.Vehicles
{
    /// <summary>
    /// PLACEHOLDER arcade car used to test the look, cameras and controls in Phase 1.
    /// Phase 2 replaces this with the real tyre/suspension/drivetrain simulation.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class TestCarController : MonoBehaviour
    {
        [SerializeField] private PlayerDriverInput driverInput;
        [SerializeField] private ChaseCamera chaseCamera;

        [Header("Feel")]
        [SerializeField] private float topSpeedKmh = 180f;
        [SerializeField] private float acceleration = 7f;      // m/s^2
        [SerializeField] private float braking = 14f;          // m/s^2
        [SerializeField] private float turnRate = 70f;         // degrees per second at speed
        [Range(0f, 1f)] [SerializeField] private float grip = 0.9f;
        [Range(0f, 1f)] [SerializeField] private float handbrakeGrip = 0.25f;
        [SerializeField] private Vector3 centerOfMass = new Vector3(0f, 0.3f, 0f);
        [SerializeField] private float groundCheckDistance = 0.8f;

        [Header("Visuals")]
        [Tooltip("Spins and steers the model's wheels. Found on this object or its children when empty.")]
        [SerializeField] private CarVisual visual;
        [Tooltip("How far the front wheels turn at full steering lock, in degrees (looks only).")]
        [SerializeField] private float maxSteerAngle = 30f;

        private Rigidbody _body;
        private Vector3 _spawnPosition;
        private Quaternion _spawnRotation;

        public float SpeedKmh => _body != null ? _body.linearVelocity.magnitude * 3.6f : 0f;

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _body.centerOfMass = centerOfMass;
            _body.interpolation = RigidbodyInterpolation.Interpolate;
            if (driverInput == null) driverInput = GetComponent<PlayerDriverInput>();
            if (visual == null) visual = GetComponentInChildren<CarVisual>();
            _spawnPosition = transform.position;
            _spawnRotation = transform.rotation;
        }

        private void Update()
        {
            if (driverInput == null) return;
            if (driverInput.ResetPressed) ResetCar();
            if (driverInput.CameraCyclePressed && chaseCamera != null) chaseCamera.Cycle();
        }

        private void FixedUpdate()
        {
            if (driverInput == null || !IsGrounded()) return;

            float dt = Time.fixedDeltaTime;
            Vector3 velocity = _body.linearVelocity;
            Vector3 forward = transform.forward;
            float forwardSpeed = Vector3.Dot(velocity, forward);
            float topSpeed = topSpeedKmh / 3.6f;

            // Throttle / brake / reverse.
            float accel = 0f;
            if (driverInput.Throttle > 0.01f && forwardSpeed < topSpeed)
                accel += driverInput.Throttle * acceleration * (1f - Mathf.Clamp01(forwardSpeed / topSpeed) * 0.6f);
            if (driverInput.Brake > 0.01f)
                accel -= driverInput.Brake * (forwardSpeed > 0.5f ? braking : acceleration * 0.5f);
            if (forwardSpeed < -topSpeed * 0.2f) accel = Mathf.Max(accel, 0f);
            velocity += forward * (accel * dt);

            // Kill sideways slide (tyre grip).
            Vector3 right = transform.right;
            float sideways = Vector3.Dot(velocity, right);
            float g = driverInput.Handbrake ? handbrakeGrip : grip;
            velocity -= right * (sideways * g * 10f * dt);
            velocity *= 1f - 0.15f * dt; // rolling resistance / drag
            _body.linearVelocity = velocity;

            // Steering scales with speed so the car can't spin on the spot.
            float speedFactor = Mathf.Clamp01(Mathf.Abs(forwardSpeed) / 8f);
            float direction = forwardSpeed >= 0f ? 1f : -1f;
            float yaw = driverInput.Steer * turnRate * speedFactor * direction;
            Vector3 angular = _body.angularVelocity;
            angular.y = yaw * Mathf.Deg2Rad;
            _body.angularVelocity = angular;
        }

        private void LateUpdate()
        {
            if (visual == null) return;
            float forwardSpeed = Vector3.Dot(_body.linearVelocity, transform.forward);
            float steer = driverInput != null ? driverInput.Steer : 0f;
            visual.UpdateWheels(forwardSpeed * Time.deltaTime, steer * maxSteerAngle);
        }

        private bool IsGrounded()
        {
            return Physics.Raycast(transform.position + Vector3.up * 0.5f, -transform.up, groundCheckDistance + 0.5f,
                ~0, QueryTriggerInteraction.Ignore);
        }

        public void ResetCar()
        {
            _body.linearVelocity = Vector3.zero;
            _body.angularVelocity = Vector3.zero;
            _body.position = _spawnPosition;
            _body.rotation = _spawnRotation;
            transform.SetPositionAndRotation(_spawnPosition, _spawnRotation);
            if (chaseCamera != null) chaseCamera.SnapToTarget();
        }
    }
}
