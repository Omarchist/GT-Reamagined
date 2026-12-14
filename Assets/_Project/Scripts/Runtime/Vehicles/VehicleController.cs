using GTR.Input;
using GTR.Weather;
using UnityEngine;

namespace GTR.Vehicles
{
    /// <summary>
    /// Car physics: raycast suspension with anti-roll bars, a combined-slip tyre model,
    /// engine, clutch, gearbox and differentials, brakes, aero drag and downforce, plus the
    /// driving assists (ABS, traction control, stability control, automatic gearbox).
    /// Tyre grip drops on a wet track (<see cref="TrackConditions"/>).
    ///
    /// Everything is driven by a <see cref="CarSpec"/>. Call <see cref="Initialize"/> once
    /// (CarFactory does). Physics runs in <see cref="Step"/>, which FixedUpdate calls; the
    /// editor driving tests call it directly.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    [DefaultExecutionOrder(-50)]
    public class VehicleController : MonoBehaviour
    {
        public const float PhysicsRate = 120f;
        private const int WheelSubsteps = 4;
        private const float WheelInertia = 1.1f;          // kg·m² per wheel
        private const float SlipFloorSpeed = 3f;          // m/s, keeps slip maths stable when slow
        private const float PeakSlipRatio = 0.12f;
        private const float PeakSlipAngle = 0.14f;        // radians, about 8°
        private const float ShapeB = 2.07f, ShapeC = 1.4f; // peak at normalised slip 1, ~80% when sliding
        private const float RollCentreHeight = 0.2f;

        [SerializeField] private CarSpec spec;
        [SerializeField] private CarVisual visual;
        [SerializeField] private DrivingAssists assists = new DrivingAssists();

        public class Wheel
        {
            public string Name;
            public Vector3 LocalPosition;   // wheel centre at rest, car space
            public bool Front, Left, Driven;
            public float DriveShare;        // fraction of axle torque
            public Transform Visual;

            public float Omega;             // rad/s
            public float Compression;       // metres, 0 = fully extended
            public float LastCompression;
            public bool Grounded;
            public float Load;              // N
            public float SlipRatio, SlipAngle;
            public float SurfaceGrip = 1f;
            public float SteerAngle;        // degrees
            public Vector3 ContactPoint, ContactNormal;
            public Collider GroundCollider;
            public float BrakeRequest;      // N·m before ABS
            public float PeakForce;         // N, what the tyre can give right now
            public float CombinedSlip;      // 1 = at peak grip
            public float EscBrake;          // N·m from stability control
            public Vector3 Force;           // last tyre force, world
        }

        private Rigidbody _body;
        private IDriverInput _input;
        private readonly Wheel[] _wheels = new Wheel[4];
        private readonly RaycastHit[] _hits = new RaycastHit[8];
        private bool _initialized;

        private float _staticLoadFront, _staticLoadRear;
        private float _springFront, _springRear, _damperFront, _damperRear;
        private float _wheelbase;

        private int _gear = 1;              // -1 reverse, 0 neutral, 1..n
        private float _engineRpm;
        private float _shiftTimer;
        private int _pendingShift;
        private float _reverseHoldTimer;
        private float _throttle, _brake, _steer;

        // ------------------------------------------------------------ public state

        public CarSpec Spec => spec;
        public DrivingAssists Assists { get => assists; set => assists = value ?? new DrivingAssists(); }
        public Rigidbody Body => _body;
        public Wheel[] Wheels => _wheels;
        public int Gear => _gear;
        public float EngineRpm => _engineRpm;
        public float SpeedKmh => Vector3.Dot(Velocity, transform.forward) * 3.6f;
        /// <summary>The car's velocity: the rigidbody's, or the recorded one while a replay is shown.</summary>
        public Vector3 Velocity => _replaying ? _replayVelocity : _body != null ? _body.linearVelocity : Vector3.zero;
        /// <summary>A replay is moving the car instead of its physics (see <see cref="BeginReplay"/>).</summary>
        public bool Replaying => _replaying;
        public float SteerAngle => _steer;
        public bool IsShifting => _shiftTimer > 0f;
        public bool AbsActive { get; private set; }
        public bool TcsActive { get; private set; }
        public bool EscActive { get; private set; }
        public float Throttle => _throttle;
        public float BrakeInput => _brake;
        public IDriverInput Input => _input;
        /// <summary>Distance between the axles, in metres.</summary>
        public float Wheelbase => _wheelbase;
        /// <summary>Keeps the car on its brakes with no power, e.g. on the grid before the start.</summary>
        public bool Held { get; set; }

        /// <summary>Gear as shown on the HUD: R, N, 1, 2…</summary>
        public string GearLabel => _gear < 0 ? "R" : _gear == 0 ? "N" : _gear.ToString();

        // ------------------------------------------------------------ setup

        public void Initialize(CarSpec carSpec, IDriverInput input, DrivingAssists driving = null)
        {
            spec = carSpec;
            _input = input;
            if (driving != null) assists = driving;
            _body = GetComponent<Rigidbody>();
            if (visual == null) visual = GetComponentInChildren<CarVisual>();
            if (visual != null && visual.WheelFL == null) visual.FindWheels();

            _body.mass = spec.massKg;
            _body.linearDamping = 0f;
            _body.angularDamping = 0.05f;
            _body.interpolation = RigidbodyInterpolation.Interpolate;
            _body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            _body.maxAngularVelocity = 20f;

            SetupWheels();

            // Centre of mass from the weight split, at the spec's height.
            float frontZ = _wheels[0].LocalPosition.z, rearZ = _wheels[2].LocalPosition.z;
            float comZ = Mathf.Lerp(rearZ, frontZ, spec.frontWeight);
            _body.centerOfMass = new Vector3(0f, spec.centreOfMassHeight, comZ);
            _body.ResetInertiaTensor();

            float g = Physics.gravity.magnitude;
            _staticLoadFront = spec.massKg * g * spec.frontWeight * 0.5f;
            _staticLoadRear = spec.massKg * g * (1f - spec.frontWeight) * 0.5f;
            float cornerMassF = _staticLoadFront / g, cornerMassR = _staticLoadRear / g;
            float w = 2f * Mathf.PI * spec.suspensionFrequency;
            _springFront = cornerMassF * w * w;
            _springRear = cornerMassR * w * w;
            _damperFront = 2f * spec.dampingRatio * Mathf.Sqrt(_springFront * cornerMassF);
            _damperRear = 2f * spec.dampingRatio * Mathf.Sqrt(_springRear * cornerMassR);

            _gear = 1;
            _engineRpm = spec.idleRpm;
            _initialized = true;

            if (Application.isPlaying) Time.fixedDeltaTime = 1f / PhysicsRate;
        }

        public void SetInput(IDriverInput input) => _input = input;

        /// <summary>
        /// Front wheel angle, in degrees, that full steering input gives at a speed (m/s).
        /// Speed-sensitive lock: at speed, full input asks for about the angle that makes the
        /// front tyres' peak grip (the turn the grip allows plus the tyres' peak slip angle),
        /// so full lock on a keyboard grips instead of scrubbing or snapping into a spin.
        /// </summary>
        public float SteerLockAt(float speed)
        {
            float grip = spec.tyreGrip * TrackConditions.GripFactor(1f, speed);
            float gripTurn = Mathf.Atan(_wheelbase * grip * 9.81f / Mathf.Max(speed * speed, 0.01f)) * Mathf.Rad2Deg;
            return Mathf.Min(spec.maxSteerAngle, gripTurn + PeakSlipAngle * Mathf.Rad2Deg * 0.85f);
        }

        private void SetupWheels()
        {
            string[] names = { "FL", "FR", "RL", "RR" };
            Transform[] visuals = visual != null
                ? new[] { visual.WheelFL, visual.WheelFR, visual.WheelRL, visual.WheelRR }
                : new Transform[4];

            float r = spec.wheelRadius > 0f ? spec.wheelRadius : 0.32f;
            Vector3[] fallback =
            {
                new Vector3(-0.76f, r, 1.3f), new Vector3(0.76f, r, 1.3f),
                new Vector3(-0.76f, r, -1.3f), new Vector3(0.76f, r, -1.3f)
            };

            for (int i = 0; i < 4; i++)
            {
                var wheel = new Wheel
                {
                    Name = names[i],
                    Front = i < 2,
                    Left = i % 2 == 0,
                    Visual = visuals[i],
                };
                wheel.LocalPosition = wheel.Visual != null
                    ? transform.InverseTransformPoint(wheel.Visual.position)
                    : fallback[i];
                _wheels[i] = wheel;
            }

            bool frontDriven = spec.layout == DriveLayout.FF || spec.layout == DriveLayout.AWD;
            bool rearDriven = spec.layout != DriveLayout.FF;
            float frontShare = spec.layout == DriveLayout.AWD ? spec.awdFrontSplit : frontDriven ? 1f : 0f;
            for (int i = 0; i < 4; i++)
            {
                Wheel wheel = _wheels[i];
                wheel.Driven = wheel.Front ? frontDriven : rearDriven;
                wheel.DriveShare = wheel.Driven ? 0.5f * (wheel.Front ? frontShare : 1f - frontShare) : 0f;
            }

            _wheelbase = Mathf.Max(1.5f, _wheels[0].LocalPosition.z - _wheels[2].LocalPosition.z);
        }

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            if (!_initialized && spec != null) Initialize(spec, GetComponent<IDriverInput>(), DrivingAssists.Load());
        }

        // ------------------------------------------------------------ loop

        private void Update()
        {
            if (_input == null || _replaying) return;
            if (_input.ShiftUpPressed) _pendingShift++;
            if (_input.ShiftDownPressed) _pendingShift--;
        }

        private void FixedUpdate()
        {
            if (_initialized && !_replaying) Step(Time.fixedDeltaTime);
        }

        private void LateUpdate()
        {
            if (!_initialized || _replaying) return;
            UpdateVisuals(Time.deltaTime);
        }

        /// <summary>Advances the car by one physics step. Apply forces; the physics engine integrates them.</summary>
        public void Step(float dt)
        {
            if (!_initialized || dt <= 0f) return;

            ReadInput();
            UpdateSuspension(dt);
            UpdateGearbox(dt);
            UpdateStabilityControl();
            UpdateTyresAndDrivetrain(dt);
            ApplyAero();
        }

        // ------------------------------------------------------------ input

        private void ReadInput()
        {
            float throttle = _input != null ? Mathf.Clamp01(_input.Throttle) : 0f;
            float brake = _input != null ? Mathf.Clamp01(_input.Brake) : 0f;
            float steer = _input != null ? Mathf.Clamp(_input.Steer, -1f, 1f) : 0f;

            // With the automatic gearbox, holding brake at a standstill reverses, and in
            // reverse the pedals swap.
            if (assists.automaticGearbox && _gear < 0)
            {
                (throttle, brake) = (brake, throttle);
            }

            // Held on the grid: brakes on, no power.
            if (Held)
            {
                throttle = 0f;
                brake = 1f;
            }

            float speed = Mathf.Abs(Vector3.Dot(_body.linearVelocity, transform.forward));
            _steer = steer * SteerLockAt(speed);
            _throttle = throttle;
            _brake = brake;
        }

        // ------------------------------------------------------------ suspension

        private void UpdateSuspension(float dt)
        {
            Vector3 up = transform.up;
            float range = spec.bumpTravel + spec.droopTravel;

            for (int i = 0; i < 4; i++)
            {
                Wheel wheel = _wheels[i];
                wheel.LastCompression = wheel.Compression;

                Vector3 origin = transform.TransformPoint(wheel.LocalPosition + Vector3.up * spec.bumpTravel);
                float rayLength = range + spec.wheelRadius;
                wheel.Grounded = CastWheel(origin, -up, rayLength, out RaycastHit hit);

                if (!wheel.Grounded)
                {
                    wheel.Compression = 0f;
                    wheel.Load = 0f;
                    wheel.GroundCollider = null;
                    continue;
                }

                float centreDistance = hit.distance - spec.wheelRadius;
                wheel.Compression = Mathf.Clamp(range - centreDistance, 0f, range);
                wheel.ContactPoint = hit.point;
                wheel.ContactNormal = hit.normal;
                wheel.GroundCollider = hit.collider;
                wheel.SurfaceGrip = Surface.GripOf(hit.collider);

                float k = wheel.Front ? _springFront : _springRear;
                float c = wheel.Front ? _damperFront : _damperRear;
                float staticLoad = wheel.Front ? _staticLoadFront : _staticLoadRear;
                float compressionSpeed = (wheel.Compression - wheel.LastCompression) / dt;
                // Damping is softer on rebound than on bump.
                float damper = c * compressionSpeed * (compressionSpeed > 0f ? 1f : 0.7f);
                float spring = staticLoad + k * (wheel.Compression - spec.droopTravel);
                // Bump stop in the last 2 cm.
                float bump = Mathf.Max(0f, wheel.Compression - (range - 0.02f)) * k * 20f;
                wheel.Load = Mathf.Max(0f, spring + damper + bump);
                _body.AddForceAtPosition(up * wheel.Load, origin);
            }

            ApplyAntiRoll(0, 1, spec.antiRollFront * _springFront, up);
            ApplyAntiRoll(2, 3, spec.antiRollRear * _springRear, up);
        }

        private void ApplyAntiRoll(int left, int right, float stiffness, Vector3 up)
        {
            Wheel l = _wheels[left], r = _wheels[right];
            if (!l.Grounded && !r.Grounded) return;
            float force = (l.Compression - r.Compression) * stiffness;
            if (l.Grounded) _body.AddForceAtPosition(up * force, transform.TransformPoint(l.LocalPosition));
            if (r.Grounded) _body.AddForceAtPosition(-up * force, transform.TransformPoint(r.LocalPosition));
            l.Load = Mathf.Max(0f, l.Load + force);
            r.Load = Mathf.Max(0f, r.Load - force);
        }

        private bool CastWheel(Vector3 origin, Vector3 direction, float length, out RaycastHit best)
        {
            best = default;
            int count = Physics.RaycastNonAlloc(origin, direction, _hits, length, ~0, QueryTriggerInteraction.Ignore);
            float closest = float.MaxValue;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _hits[i];
                if (hit.rigidbody == _body || hit.distance >= closest) continue;
                closest = hit.distance;
                best = hit;
                found = true;
            }
            return found;
        }

        // ------------------------------------------------------------ gearbox

        private float TotalRatio(int gear)
        {
            if (gear == 0) return 0f;
            if (gear < 0) return -spec.reverseRatio * spec.finalDrive;
            return spec.gearRatios[Mathf.Clamp(gear - 1, 0, spec.GearCount - 1)] * spec.finalDrive;
        }

        private float DrivenWheelOmega()
        {
            float sum = 0f, share = 0f;
            foreach (Wheel wheel in _wheels)
            {
                if (!wheel.Driven) continue;
                sum += wheel.Omega * wheel.DriveShare;
                share += wheel.DriveShare;
            }
            return share > 0f ? sum / share : 0f;
        }

        private void ShiftTo(int gear)
        {
            gear = Mathf.Clamp(gear, -1, spec.GearCount);
            if (gear == _gear) return;
            _gear = gear;
            _shiftTimer = spec.shiftTime;
        }

        private void UpdateGearbox(float dt)
        {
            if (_shiftTimer > 0f) _shiftTimer -= dt;
            float forwardSpeed = Vector3.Dot(_body.linearVelocity, transform.forward);

            if (!assists.automaticGearbox)
            {
                while (_pendingShift != 0)
                {
                    int target = _gear + (_pendingShift > 0 ? 1 : -1);
                    // Reverse only near a standstill.
                    if (target < 0 && forwardSpeed > 2f) target = 0;
                    ShiftTo(target);
                    _pendingShift += _pendingShift > 0 ? -1 : 1;
                }
                return;
            }
            _pendingShift = 0;

            // On the grid: stay in first rather than treating the held brake as a request to reverse.
            if (Held)
            {
                _reverseHoldTimer = 0f;
                if (_gear != 1 && _shiftTimer <= 0f) ShiftTo(1);
                return;
            }

            // Reverse and back.
            bool stopped = Mathf.Abs(forwardSpeed) < 0.8f;
            float rawThrottle = _input != null ? _input.Throttle : 0f;
            float rawBrake = _input != null ? _input.Brake : 0f;
            if (_gear > 0 && stopped && rawBrake > 0.3f && rawThrottle < 0.05f)
            {
                _reverseHoldTimer += dt;
                if (_reverseHoldTimer > 0.35f) { ShiftTo(-1); _reverseHoldTimer = 0f; }
                return;
            }
            if (_gear < 0 && stopped && rawThrottle > 0.3f && rawBrake < 0.05f)
            {
                _reverseHoldTimer += dt;
                if (_reverseHoldTimer > 0.2f) { ShiftTo(1); _reverseHoldTimer = 0f; }
                return;
            }
            _reverseHoldTimer = 0f;
            if (_gear <= 0) { if (_gear == 0) ShiftTo(1); return; }
            if (_shiftTimer > 0f) return;

            float wheelRpm = Mathf.Abs(DrivenWheelOmega()) * Mathf.Abs(TotalRatio(_gear)) * 30f / Mathf.PI;
            float upshiftRpm = Mathf.Min(spec.redlineRpm * 0.97f, Mathf.Max(spec.peakPowerRpm * 1.08f, spec.peakPowerRpm + 300f));
            if (_gear < spec.GearCount && wheelRpm > upshiftRpm)
            {
                ShiftTo(_gear + 1);
            }
            else if (_gear > 1)
            {
                float ratioDown = spec.gearRatios[_gear - 2] / spec.gearRatios[_gear - 1];
                float rpmAfterDownshift = wheelRpm * ratioDown;
                float downshiftRpm = _throttle > 0.6f ? spec.peakTorqueRpm * 0.85f : spec.idleRpm * 2.2f;
                if (wheelRpm < downshiftRpm && rpmAfterDownshift < upshiftRpm * 0.9f) ShiftTo(_gear - 1);
            }
        }

        // ------------------------------------------------------------ stability control

        private void UpdateStabilityControl()
        {
            foreach (Wheel wheel in _wheels) wheel.EscBrake = 0f;
            EscActive = false;
            if (!assists.stabilityControl) return;

            Vector3 velocity = _body.linearVelocity;
            float v = Vector3.Dot(velocity, transform.forward);
            if (v < 8f) return;

            float yawRate = Vector3.Dot(_body.angularVelocity, transform.up);
            float steerRad = _steer * Mathf.Deg2Rad;
            float desired = v * Mathf.Tan(steerRad) / _wheelbase;
            float maxYaw = spec.tyreGrip * TrackConditions.GripFactor(1f, v) * 9.81f / v;
            desired = Mathf.Clamp(desired, -maxYaw, maxYaw);

            float excess = Mathf.Abs(yawRate) - Mathf.Abs(desired);
            bool sameDirection = Mathf.Sign(yawRate) == Mathf.Sign(desired) || Mathf.Abs(desired) < 0.02f;
            float brakeScale = spec.massKg * 9.81f * spec.wheelRadius;

            if ((excess > 0.08f && sameDirection) || (!sameDirection && Mathf.Abs(yawRate) > 0.15f))
            {
                // Oversteer: brake the outside front wheel and ease the power.
                Wheel outerFront = yawRate > 0f ? _wheels[0] : _wheels[1];
                outerFront.EscBrake = Mathf.Clamp01(Mathf.Abs(yawRate - desired) * 1.5f) * brakeScale * 0.35f;
                EscActive = true;
            }
            else if (-excess > 0.12f && sameDirection)
            {
                // Understeer: brake the inside rear wheel.
                Wheel innerRear = desired > 0f ? _wheels[3] : _wheels[2];
                innerRear.EscBrake = Mathf.Clamp01(-excess) * brakeScale * 0.2f;
                EscActive = true;
            }
        }

        // ------------------------------------------------------------ tyres and drivetrain

        private void UpdateTyresAndDrivetrain(float dt)
        {
            float totalRatio = TotalRatio(_gear);
            bool inGear = _gear != 0 && _shiftTimer <= 0f;

            // --- Engine speed and torque
            float wheelRpm = Mathf.Abs(DrivenWheelOmega() * totalRatio) * 30f / Mathf.PI;
            float clutchRpm = spec.idleRpm * 1.4f;
            float launchRpm = Mathf.Lerp(spec.idleRpm * 1.5f, Mathf.Max(spec.peakTorqueRpm * 0.75f, spec.idleRpm * 2f), _throttle);
            bool clutchSlipping = inGear && wheelRpm < clutchRpm;
            float throttle = _throttle;

            if (inGear && !clutchSlipping)
            {
                _engineRpm = wheelRpm;
            }
            else
            {
                float target = inGear ? Mathf.Max(wheelRpm, launchRpm)
                                      : Mathf.Lerp(spec.idleRpm, spec.redlineRpm, _throttle * 0.9f);
                _engineRpm = Mathf.MoveTowards(_engineRpm, target, 9000f * dt);
            }
            _engineRpm = Mathf.Clamp(_engineRpm, spec.idleRpm * 0.9f, spec.redlineRpm * 1.02f);

            float engineTorque = 0f;
            if (inGear)
            {
                bool limiter = _engineRpm >= spec.redlineRpm;
                float drive = limiter ? 0f : throttle * spec.TorqueAt(_engineRpm);
                float engineBrake = clutchSlipping ? 0f : (1f - throttle) * spec.PeakTorque * 0.12f * (_engineRpm / spec.redlineRpm);
                engineTorque = drive - engineBrake;
            }
            float axleTorque = engineTorque * totalRatio * spec.drivetrainEfficiency;
            float reflectedInertia = inGear && !clutchSlipping ? spec.engineInertia * totalRatio * totalRatio : 0f;

            // --- Brakes (per wheel request, before ABS)
            float maxBrakeTorqueTotal = spec.massKg * 9.81f * spec.brakeStrengthG * spec.wheelRadius;
            float handbrake = _input != null && _input.Handbrake ? 1f : 0f;
            for (int i = 0; i < 4; i++)
            {
                Wheel wheel = _wheels[i];
                float bias = wheel.Front ? spec.brakeBiasFront : 1f - spec.brakeBiasFront;
                wheel.BrakeRequest = _brake * maxBrakeTorqueTotal * bias * 0.5f + wheel.EscBrake;
                if (!wheel.Front) wheel.BrakeRequest += handbrake * maxBrakeTorqueTotal * 0.5f;
            }

            // --- ABS and traction control cap each wheel's torque just under what its tyre can
            //     transmit (less whatever it's already using to corner), so the wheel stays on the
            //     grippy side of the slip curve instead of locking or spinning up.
            bool absActive = false, tcsActive = false;

            // --- Per-wheel ground frames (body velocity is held during the substeps)
            Vector3 up = transform.up;
            var forwards = new Vector3[4];
            var rights = new Vector3[4];
            var vLong = new float[4];
            var vLat = new float[4];
            for (int i = 0; i < 4; i++)
            {
                Wheel wheel = _wheels[i];
                wheel.SteerAngle = wheel.Front ? _steer : 0f;
                if (!wheel.Grounded) continue;
                Vector3 n = wheel.ContactNormal;
                Vector3 heading = Quaternion.AngleAxis(wheel.SteerAngle, up) * transform.forward;
                Vector3 fwd = Vector3.ProjectOnPlane(heading, n).normalized;
                Vector3 right = Vector3.Cross(n, fwd);
                Vector3 pointVelocity = _body.GetPointVelocity(wheel.ContactPoint);
                if (wheel.GroundCollider != null && wheel.GroundCollider.attachedRigidbody != null)
                    pointVelocity -= wheel.GroundCollider.attachedRigidbody.GetPointVelocity(wheel.ContactPoint);
                forwards[i] = fwd;
                rights[i] = right;
                vLong[i] = Vector3.Dot(pointVelocity, fwd);
                vLat[i] = Vector3.Dot(pointVelocity, right);
            }

            // --- Substepped wheel spin with tyre forces
            float h = dt / WheelSubsteps;
            var fxSum = new float[4];
            var fySum = new float[4];
            for (int s = 0; s < WheelSubsteps; s++)
            {
                for (int i = 0; i < 4; i++)
                {
                    Wheel wheel = _wheels[i];
                    float inertia = WheelInertia + (wheel.Driven ? reflectedInertia * wheel.DriveShare : 0f);
                    float drive = wheel.Driven ? axleTorque * wheel.DriveShare : 0f;
                    float brakeTorque = wheel.BrakeRequest;

                    float fx = 0f, fy = 0f, stiffness = 0f;
                    if (wheel.Grounded)
                    {
                        TyreForces(wheel, vLong[i], vLat[i], out fx, out fy, out stiffness);

                        // Ease off smoothly as the tyre passes its peak (combined slip 1).
                        float release = Mathf.Clamp01((1.15f - wheel.CombinedSlip) / 0.25f);
                        bool handbraked = handbrake > 0f && !wheel.Front;
                        if (assists.abs && !handbraked && brakeTorque > 1f && wheel.SlipRatio < 0f && Mathf.Abs(vLong[i]) > 1f && release < 1f)
                        {
                            brakeTorque *= release;
                            absActive = true;
                        }
                        bool driving = drive * Mathf.Sign(totalRatio) > 0f && wheel.SlipRatio * Mathf.Sign(totalRatio) > 0f;
                        if (assists.tractionControl && driving && release < 1f)
                        {
                            drive *= release;
                            tcsActive = true;
                        }
                        brakeTorque += CarSpec.RollingResistance * wheel.Load * spec.wheelRadius;
                    }

                    // Semi-implicit spin update: the tyre's stiffness is folded into the inertia
                    // so a light wheel against a grippy tyre doesn't oscillate.
                    float effectiveInertia = inertia + h * stiffness * spec.wheelRadius;
                    float omega = wheel.Omega + h * (drive - fx * spec.wheelRadius) / effectiveInertia;

                    float brakeDelta = brakeTorque * h / effectiveInertia;
                    if (Mathf.Abs(omega) <= brakeDelta) omega = 0f;
                    else omega -= Mathf.Sign(omega) * brakeDelta;
                    if (!wheel.Grounded) omega *= 1f - 0.5f * h;

                    wheel.Omega = omega;
                    fxSum[i] += fx;
                    fySum[i] += fy;
                }
                ApplyDifferential(0, 1, h);
                ApplyDifferential(2, 3, h);
            }

            // --- Apply the average tyre forces to the body
            for (int i = 0; i < 4; i++)
            {
                Wheel wheel = _wheels[i];
                if (!wheel.Grounded) { wheel.Force = Vector3.zero; continue; }
                Vector3 force = forwards[i] * (fxSum[i] / WheelSubsteps) + rights[i] * (fySum[i] / WheelSubsteps);
                wheel.Force = force;
                _body.AddForceAtPosition(force, wheel.ContactPoint + up * RollCentreHeight);
            }

            AbsActive = absActive && _brake > 0.05f;
            TcsActive = tcsActive && _throttle > 0.05f;
            HoldAtStandstill(dt);
        }

        private void TyreForces(Wheel wheel, float vLong, float vLat, out float fx, out float fy, out float stiffness)
        {
            float denominator = Mathf.Max(Mathf.Abs(vLong), SlipFloorSpeed);
            float slipRatio = (wheel.Omega * spec.wheelRadius - vLong) / denominator;
            float slipAngle = Mathf.Atan2(vLat, denominator);
            wheel.SlipRatio = slipRatio;
            wheel.SlipAngle = slipAngle;

            // Grip falls off slightly as load rises above static (load sensitivity).
            float staticLoad = wheel.Front ? _staticLoadFront : _staticLoadRear;
            float loadFactor = Mathf.Clamp(1.1f - 0.1f * wheel.Load / Mathf.Max(staticLoad, 1f), 0.75f, 1.1f);
            float wet = TrackConditions.GripFactor(wheel.SurfaceGrip, Mathf.Abs(vLong));
            float peak = spec.tyreGrip * wheel.SurfaceGrip * wet * loadFactor * wheel.Load;
            wheel.PeakForce = peak;

            float sx = slipRatio / PeakSlipRatio;
            float sy = slipAngle / PeakSlipAngle;
            float s = Mathf.Sqrt(sx * sx + sy * sy);
            wheel.CombinedSlip = s;
            if (s < 1e-5f)
            {
                fx = fy = 0f;
            }
            else
            {
                float total = peak * Mathf.Sin(ShapeC * Mathf.Atan(ShapeB * s));
                fx = total * sx / s;
                fy = -total * sy / s;
            }

            // d(fx)/d(omega) at small slip, for the implicit spin update.
            stiffness = peak * ShapeB * ShapeC / PeakSlipRatio * spec.wheelRadius / denominator;
        }

        private void ApplyDifferential(int left, int right, float h)
        {
            Wheel l = _wheels[left], r = _wheels[right];
            if (!l.Driven || !r.Driven) return;
            float mean = 0.5f * (l.Omega + r.Omega);
            float pull = Mathf.Clamp01(spec.lsdLock * 40f * h);
            l.Omega = Mathf.Lerp(l.Omega, mean, pull);
            r.Omega = Mathf.Lerp(r.Omega, mean, pull);
        }

        /// <summary>Stops slow creep when the car is meant to be stationary.</summary>
        private void HoldAtStandstill(float dt)
        {
            Vector3 velocity = _body.linearVelocity;
            if (velocity.magnitude > 0.6f || _throttle > 0.05f) return;
            int grounded = 0;
            foreach (Wheel wheel in _wheels) if (wheel.Grounded) grounded++;
            if (grounded < 3) return;
            bool holding = _brake > 0.1f || (_input != null && _input.Handbrake) || velocity.magnitude < 0.15f;
            if (!holding) return;
            Vector3 planar = Vector3.ProjectOnPlane(velocity, transform.up);
            _body.AddForce(-planar * _body.mass / Mathf.Max(dt, 1e-4f) * 0.5f);
        }

        // ------------------------------------------------------------ aero

        private void ApplyAero()
        {
            Vector3 velocity = _body.linearVelocity;
            float speedSq = velocity.sqrMagnitude;
            if (speedSq < 0.01f) return;

            float q = 0.5f * CarSpec.AirDensity * speedSq;
            _body.AddForce(-velocity.normalized * (q * spec.dragArea));

            if (spec.downforceArea > 0f)
            {
                float down = q * spec.downforceArea;
                Vector3 frontAxle = transform.TransformPoint(new Vector3(0f, 0f, _wheels[0].LocalPosition.z));
                Vector3 rearAxle = transform.TransformPoint(new Vector3(0f, 0f, _wheels[2].LocalPosition.z));
                _body.AddForceAtPosition(-transform.up * (down * spec.aeroBalanceFront), frontAxle);
                _body.AddForceAtPosition(-transform.up * (down * (1f - spec.aeroBalanceFront)), rearAxle);
            }
        }

        // ------------------------------------------------------------ visuals

        private float[] _spin = new float[4];

        private void UpdateVisuals(float dt)
        {
            for (int i = 0; i < 4; i++)
            {
                Wheel wheel = _wheels[i];
                if (wheel.Visual == null) continue;
                _spin[i] = Mathf.Repeat(_spin[i] + wheel.Omega * dt * Mathf.Rad2Deg, 360f);
                float drop = spec.droopTravel - (wheel.Grounded ? wheel.Compression : 0f);
                Vector3 local = wheel.LocalPosition - Vector3.up * drop;
                wheel.Visual.position = transform.TransformPoint(local);
                wheel.Visual.rotation = transform.rotation * Quaternion.Euler(0f, wheel.SteerAngle, 0f) * Quaternion.Euler(_spin[i], 0f, 0f);
            }
        }

        /// <summary>How far a wheel hangs below its rest position, in metres (for replays).</summary>
        public float WheelDrop(int index)
        {
            Wheel wheel = _wheels[index];
            return spec.droopTravel - (wheel.Grounded ? wheel.Compression : 0f);
        }

        // ------------------------------------------------------------ replays

        private bool _replaying;
        private Vector3 _replayVelocity;
        private ReplaySave _save;

        /// <summary>The car as it was when a replay took it over, put back when the replay ends.</summary>
        private struct ReplaySave
        {
            public Vector3 Position, Velocity, AngularVelocity;
            public Quaternion Rotation;
            public bool Kinematic, Held;
            public RigidbodyInterpolation Interpolation;
            public CollisionDetectionMode Collisions;
            public int Gear;
            public float Rpm, Throttle, Brake, Steer, ShiftTimer;
            public float[] Omega, Compression, LastCompression, Steering, Spin;
            public bool[] Grounded;
            public Vector3[] Contact;
        }

        /// <summary>
        /// Hands the car to a replay: physics stops (the body goes kinematic) and
        /// <see cref="ShowReplayPose"/> moves it. <see cref="EndReplay"/> puts it back exactly as it was.
        /// </summary>
        public void BeginReplay()
        {
            if (_replaying || !_initialized) return;
            _save = new ReplaySave
            {
                Position = _body.position,
                Rotation = _body.rotation,
                Velocity = _body.isKinematic ? Vector3.zero : _body.linearVelocity,
                AngularVelocity = _body.isKinematic ? Vector3.zero : _body.angularVelocity,
                Kinematic = _body.isKinematic,
                Interpolation = _body.interpolation,
                Collisions = _body.collisionDetectionMode,
                Held = Held,
                Gear = _gear,
                Rpm = _engineRpm,
                Throttle = _throttle,
                Brake = _brake,
                Steer = _steer,
                ShiftTimer = _shiftTimer,
                Omega = new float[4],
                Compression = new float[4],
                LastCompression = new float[4],
                Steering = new float[4],
                Spin = (float[])_spin.Clone(),
                Grounded = new bool[4],
                Contact = new Vector3[4],
            };
            for (int i = 0; i < 4; i++)
            {
                Wheel w = _wheels[i];
                _save.Omega[i] = w.Omega;
                _save.Compression[i] = w.Compression;
                _save.LastCompression[i] = w.LastCompression;
                _save.Steering[i] = w.SteerAngle;
                _save.Grounded[i] = w.Grounded;
                _save.Contact[i] = w.ContactPoint;
            }
            if (!_body.isKinematic)
            {
                _body.linearVelocity = Vector3.zero;
                _body.angularVelocity = Vector3.zero;
            }
            _body.interpolation = RigidbodyInterpolation.None;
            // Kinematic bodies only take speculative continuous collision detection.
            _body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            _body.isKinematic = true;
            Held = false;
            _replaying = true;
        }

        /// <summary>Back to physics, exactly where and how fast the car was when the replay began.</summary>
        public void EndReplay()
        {
            if (!_replaying) return;
            _replaying = false;
            transform.SetPositionAndRotation(_save.Position, _save.Rotation);
            _body.position = _save.Position;
            _body.rotation = _save.Rotation;
            _body.isKinematic = _save.Kinematic;
            _body.collisionDetectionMode = _save.Collisions;
            if (!_body.isKinematic)
            {
                _body.linearVelocity = _save.Velocity;
                _body.angularVelocity = _save.AngularVelocity;
            }
            _body.interpolation = _save.Interpolation;
            Held = _save.Held;
            _gear = _save.Gear;
            _engineRpm = _save.Rpm;
            _throttle = _save.Throttle;
            _brake = _save.Brake;
            _steer = _save.Steer;
            _shiftTimer = _save.ShiftTimer;
            for (int i = 0; i < 4; i++)
            {
                Wheel w = _wheels[i];
                w.Omega = _save.Omega[i];
                w.Compression = _save.Compression[i];
                w.LastCompression = _save.LastCompression[i];
                w.SteerAngle = _save.Steering[i];
                w.Grounded = _save.Grounded[i];
                w.ContactPoint = _save.Contact[i];
                _spin[i] = _save.Spin[i];
            }
            UpdateVisuals(0f);
        }

        /// <summary>
        /// Shows the car as a replay recorded it: where it was, the front wheels' steering, how far
        /// each wheel hung, and the wheels turning at the recorded speed for <paramref name="dt"/>
        /// seconds of replay (negative when rewinding). The lamps, spray and HUD read the rest.
        /// </summary>
        public void ShowReplayPose(Vector3 position, Quaternion rotation, Vector3 velocity, float steerLeft, float steerRight,
            Vector4 drop, float omegaFront, float omegaRear, float rpm, int gear, float brake, float dt)
        {
            if (!_replaying) return;
            transform.SetPositionAndRotation(position, rotation);
            _body.position = position;
            _body.rotation = rotation;
            _replayVelocity = velocity;
            _engineRpm = rpm;
            _gear = gear;
            _brake = brake;
            _throttle = 0f;
            _steer = 0.5f * (steerLeft + steerRight);

            float radius = spec.wheelRadius > 0f ? spec.wheelRadius : 0.32f;
            Vector3 up = transform.up;
            for (int i = 0; i < 4; i++)
            {
                Wheel wheel = _wheels[i];
                float hang = drop[i];
                wheel.SteerAngle = i == 0 ? steerLeft : i == 1 ? steerRight : 0f;
                wheel.Omega = i < 2 ? omegaFront : omegaRear;
                wheel.Grounded = hang < spec.droopTravel - 0.002f;
                wheel.Compression = Mathf.Max(0f, spec.droopTravel - hang);
                _spin[i] = Mathf.Repeat(_spin[i] + wheel.Omega * dt * Mathf.Rad2Deg, 360f);
                Vector3 centre = transform.TransformPoint(wheel.LocalPosition - Vector3.up * hang);
                wheel.ContactPoint = centre - up * radius;
                if (wheel.Visual == null) continue;
                wheel.Visual.position = centre;
                wheel.Visual.rotation = transform.rotation * Quaternion.Euler(0f, wheel.SteerAngle, 0f) * Quaternion.Euler(_spin[i], 0f, 0f);
            }
        }

        // ------------------------------------------------------------ utilities

        /// <summary>Puts the car down at a pose with everything at rest.</summary>
        public void Teleport(Vector3 position, Quaternion rotation)
        {
            _body.linearVelocity = Vector3.zero;
            _body.angularVelocity = Vector3.zero;
            _body.position = position;
            _body.rotation = rotation;
            transform.SetPositionAndRotation(position, rotation);
            foreach (Wheel wheel in _wheels)
            {
                wheel.Omega = 0f;
                wheel.Compression = wheel.LastCompression = spec.droopTravel;
            }
            _gear = 1;
            _shiftTimer = 0f;
            _engineRpm = spec.idleRpm;
        }
    }
}
