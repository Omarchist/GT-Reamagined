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

        // Speed fields were renamed when drag became tied to top speed, so scenes built
        // before that pick up the new values instead of the old, slower ones.
        [Header("Feel")]
        [Tooltip("Flat-out speed. Air drag is sized so full throttle levels off here.")]
        [SerializeField] private float maxSpeedKmh = 250f;
        [Tooltip("Pull from a standstill, in m/s². It tapers to half by top speed.")]
        [SerializeField] private float launchAcceleration = 8.5f;
        [SerializeField] private float braking = 14f;          // m/s^2
        [Tooltip("Slowdown when off the throttle, in m/s², on top of drag.")]
        [SerializeField] private float engineBraking = 1.5f;
        [SerializeField] private float rollingResistance = 0.25f; // m/s^2
        [SerializeField] private float turnRate = 70f;         // degrees per second at speed
        [Tooltip("Caps how hard the car can turn at high speed (sideways acceleration, m/s²), " +
                 "so steering stays steady when fast. Below about 100 km/h Turn Rate decides.")]
        [SerializeField] private float maxCorneringAccel = 35f;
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
            float topSpeed = Mathf.Max(maxSpeedKmh / 3.6f, 1f);

            // Throttle / brake / reverse. The engine pulls hardest from a standstill and tapers
            // to half that at top speed.
            float accel = 0f;
            if (driverInput.Throttle > 0.01f && forwardSpeed < topSpeed)
                accel += driverInput.Throttle * launchAcceleration * (1f - EngineTaper * Mathf.Clamp01(forwardSpeed / topSpeed));
            if (driverInput.Brake > 0.01f)
                accel -= driverInput.Brake * (forwardSpeed > 0.5f ? braking : launchAcceleration * 0.5f);
            if (forwardSpeed < -topSpeed * 0.2f) accel = Mathf.Max(accel, 0f);
            velocity += forward * (accel * dt);

            // Rolling resistance, air drag and engine braking slow the car along its heading,
            // never past a standstill.
            float resistance = rollingResistance + AirDrag(topSpeed) * forwardSpeed * forwardSpeed;
            if (driverInput.Throttle <= 0.01f)
                resistance += engineBraking * Mathf.Clamp01(Mathf.Abs(forwardSpeed) / 10f);
            float slowdown = Mathf.Min(resistance * dt, Mathf.Abs(forwardSpeed));
            velocity -= forward * (Mathf.Sign(forwardSpeed) * slowdown);

            // Kill sideways slide (tyre grip).
            Vector3 right = transform.right;
            float sideways = Vector3.Dot(velocity, right);
            float g = driverInput.Handbrake ? handbrakeGrip : grip;
            velocity -= right * (sideways * g * 10f * dt);
            _body.linearVelocity = velocity;

            // Steering scales with speed so the car can't spin on the spot, and is capped by
            // cornering force so it doesn't get twitchy when fast.
            float speed = Mathf.Abs(forwardSpeed);
            float speedFactor = Mathf.Clamp01(speed / 8f);
            float direction = forwardSpeed >= 0f ? 1f : -1f;
            float yaw = driverInput.Steer * turnRate * speedFactor * direction * Mathf.Deg2Rad;
            float maxYaw = maxCorneringAccel / Mathf.Max(speed, 1f);
            Vector3 angular = _body.angularVelocity;
            angular.y = Mathf.Clamp(yaw, -maxYaw, maxYaw);
            _body.angularVelocity = angular;
        }

        private const float EngineTaper = 0.5f;

        /// <summary>
        /// Air drag coefficient (per metre) that, with rolling resistance and the rigidbody's own
        /// damping, cancels the engine's pull at top speed, so full throttle levels off there.
        /// </summary>
        private float AirDrag(float topSpeed)
        {
            float pullAtTop = launchAcceleration * (1f - EngineTaper);
            float otherDrag = rollingResistance + _body.linearDamping * topSpeed;
            return Mathf.Max(0f, pullAtTop - otherDrag) / (topSpeed * topSpeed);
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
