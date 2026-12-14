using System;
using System.Collections.Generic;
using GTR.Input;
using GTR.Tracks;
using GTR.Vehicles;
using GTR.Weather;
using UnityEngine;

namespace GTR.AI
{
    /// <summary>
    /// A computer driver. It follows the track's <see cref="RacingLine"/> by steering at a point
    /// ahead (pure pursuit), matches the line's speed profile for its car and skill, makes room
    /// for and overtakes other cars, and gets itself going again after a spin or a crash.
    ///
    /// It drives the car through <see cref="IDriverInput"/>, exactly like the player.
    /// </summary>
    [DefaultExecutionOrder(-60)]
    public class AIDriver : MonoBehaviour, IDriverInput
    {
        private const float CarWidth = 2.0f;

        [SerializeField] private AISkill skill = AISkill.For(AIDifficulty.Medium);

        private VehicleController _car;
        private TrackInfo _track;
        private RacingLine _line;
        private float[] _profile;
        private float _profileGrip = 1f;
        private IReadOnlyList<VehicleController> _traffic;

        private int _index = -1;
        private float _along, _lateral;
        private float _spacing = 4f;

        private float _avoid, _avoidTarget, _passHold;
        private float _wanderPhase, _clock;
        private float _throttle, _brake, _steer;

        private float _stuckTimer, _flipTimer, _offTimer, _recoverTimer, _recoverSteer;
        private int _recoveries;

        /// <summary>Called after the driver put its car back on the track.</summary>
        public event Action<AIDriver> ResetToTrack;

        public float Steer => _steer;
        public float Throttle => _throttle;
        public float Brake => _brake;
        public bool Handbrake => false;
        public bool ShiftUpPressed => false;
        public bool ShiftDownPressed => false;

        public AISkill Skill { get => skill; set { skill = value; _profile = null; } }
        public VehicleController Car => _car;
        public float TargetSpeed { get; private set; }
        public int LineIndex => _index;

        /// <summary>When true, nothing happens in FixedUpdate; call <see cref="Think"/> yourself (editor tests).</summary>
        public bool ManualStep { get; set; }

        public void Setup(VehicleController car, TrackInfo track, AISkill driverSkill, IReadOnlyList<VehicleController> traffic, int seed)
        {
            _car = car;
            _track = track;
            _line = RacingLine.For(track);
            skill = driverSkill;
            _profile = null;
            _traffic = traffic;
            _wanderPhase = (seed % 1000) * 0.731f;
            _spacing = track != null && track.Centreline.Length > 0 ? track.LoopLength / track.Centreline.Length : 4f;
            _index = -1;
            car.SetInput(this);
        }

        private void FixedUpdate()
        {
            if (!ManualStep) Think(Time.fixedDeltaTime);
        }

        /// <summary>Works out this physics step's steering and pedals.</summary>
        public void Think(float dt)
        {
            if (_car == null || _line == null || _line.Count < 8) { _throttle = _brake = _steer = 0f; return; }
            _clock += dt;
            // Plan speeds for the grip the track has now: slower and earlier on the brakes in the wet.
            float trackGrip = Mathf.Round(TrackConditions.RacingGripFactor() * 50f) / 50f;
            if (_profile == null || !Mathf.Approximately(trackGrip, _profileGrip))
            {
                _profileGrip = trackGrip;
                _profile = _line.SpeedProfile(_car.Spec, skill.grip * trackGrip, skill.braking * trackGrip);
            }

            Rigidbody body = _car.Body;
            Vector3 position = body.position;
            Vector3 velocity = body.linearVelocity;
            float forwardSpeed = Vector3.Dot(velocity, _car.transform.forward);
            float speed = velocity.magnitude;

            _index = _track.Project(position, _index, 20, out _along, out _lateral);
            float[] distances = _track.Distances;
            float fraction = Mathf.Clamp((_along - distances[_index]) / Mathf.Max(_spacing, 0.1f), -1f, 1f);
            if (Mathf.Abs(_along - distances[_index]) > _track.LoopLength * 0.5f) fraction = 0f; // across the start line
            float here = _index + fraction;

            if (_car.Held)
            {
                _throttle = 0f;
                _brake = 1f;
                _steer = 0f;
                _stuckTimer = 0f;
                return;
            }

            if (Recover(dt, speed, forwardSpeed)) return;

            // ---------------------------------------------------------- traffic
            float speedCap = float.MaxValue;
            UpdateAvoidance(dt, forwardSpeed, ref speedCap);

            // ---------------------------------------------------------- steering
            float wander = skill.lineWander * (Mathf.Sin(_clock * 0.21f + _wanderPhase) * 0.7f + Mathf.Sin(_clock * 0.53f + _wanderPhase * 2.3f) * 0.3f);
            float lookahead = Mathf.Clamp(5f + Mathf.Abs(forwardSpeed) * 0.38f, 7f, 40f);
            Vector3 target = _line.PointAt(here + lookahead / _spacing, _avoid + wander);
            Vector3 local = _car.transform.InverseTransformPoint(target);
            local.y = 0f;
            float distanceSq = Mathf.Max(local.sqrMagnitude, 1f);
            float pursuit = 2f * local.x / distanceSq;                       // 1 / turning radius
            float wheelAngle = Mathf.Atan(pursuit * _car.Wheelbase) * Mathf.Rad2Deg;

            // Damp yaw: steer against turning faster than the path asks for, which catches slides early.
            float yawRate = Vector3.Dot(body.angularVelocity, _car.transform.up);
            float pathYaw = pursuit * Mathf.Max(forwardSpeed, 0f);
            wheelAngle -= (yawRate - pathYaw) * 8f; // degrees per rad/s

            float lockAngle = Mathf.Max(_car.SteerLockAt(Mathf.Abs(forwardSpeed)), 1f);
            float steer = Mathf.Clamp(wheelAngle / lockAngle, -1f, 1f);
            _steer = Mathf.MoveTowards(_steer, steer, 5f * dt);

            // ---------------------------------------------------------- speed
            int n = _line.Count;
            int reaction = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(forwardSpeed, 0f) * 0.3f / _spacing));
            float wanted = float.MaxValue;
            for (int k = 0; k <= reaction; k++) wanted = Mathf.Min(wanted, _profile[(_index + k) % n]);

            // Off the line or off the road: slow down a little to gather it up.
            float lineOffset = _line.Offset[_index] + _avoid;
            float miss = Mathf.Abs(_lateral - lineOffset);
            if (miss > 2.5f) wanted *= Mathf.Lerp(1f, 0.85f, Mathf.InverseLerp(2.5f, 6f, miss));
            if (Mathf.Abs(_lateral) > _track.RoadHalfWidth + 1f) wanted *= 0.8f;
            wanted = Mathf.Min(wanted, speedCap);
            TargetSpeed = wanted;

            float error = wanted - forwardSpeed;
            float throttle, brake;
            if (error > 1f) { throttle = 1f; brake = 0f; }
            else if (error > -0.8f) { throttle = Mathf.Clamp01(0.3f + error * 0.5f); brake = 0f; }
            else { throttle = 0f; brake = Mathf.Clamp01(0.15f - error * 0.22f); }

            // Ease on the power while the car is sliding.
            float slide = Mathf.Abs(Vector3.Dot(velocity, _car.transform.right));
            if (slide > 2.5f) throttle *= 0.5f;

            _throttle = throttle > _throttle ? Mathf.MoveTowards(_throttle, throttle, skill.throttleRate * dt) : throttle;
            _brake = brake;
        }

        // ------------------------------------------------------------ traffic

        private void UpdateAvoidance(float dt, float forwardSpeed, ref float speedCap)
        {
            float half = _track.RoadHalfWidth - 1.3f;
            float lineHere = _line.Offset[_index];
            float myLane = _lateral;
            float? passLane = null;
            float push = 0f;
            float bestGap = float.MaxValue;
            float loop = _track.LoopLength;

            if (_traffic != null)
            {
                foreach (VehicleController other in _traffic)
                {
                    if (other == null || other == _car) continue;
                    _track.Project(other.Body.position, _index, 30, out float along, out float lateral);
                    float gap = Mathf.Repeat(along - _along + loop * 0.5f, loop) - loop * 0.5f;
                    float overlap = Mathf.Abs(lateral - myLane);
                    float otherSpeed = Vector3.Dot(other.Body.linearVelocity, _car.transform.forward);
                    float closing = forwardSpeed - otherSpeed;

                    // Alongside: give each other room.
                    if (Mathf.Abs(gap) < 5f)
                    {
                        if (overlap < CarWidth + 0.6f) push += (myLane >= lateral ? 1f : -1f) * (CarWidth + 0.8f - overlap);
                        continue;
                    }

                    if (gap <= 0f || gap > 45f || overlap > CarWidth + 0.4f) continue;
                    float needed = 6f + Mathf.Max(closing, 0f) * (1.6f - skill.aggression * 0.6f);
                    if (gap > needed || gap >= bestGap) continue;
                    bestGap = gap;

                    // Pass on the side with more room, leaning towards where the line goes next.
                    float lineAhead = _line.Offset[(_index + Mathf.CeilToInt(20f / _spacing)) % _line.Count];
                    float lean = (lineAhead - lateral) * 0.3f;
                    float roomRight = half - lateral, roomLeft = lateral + half;
                    bool goRight = roomRight + lean > roomLeft - lean;
                    float room = goRight ? roomRight : roomLeft;
                    if (room >= CarWidth + 0.6f)
                        passLane = Mathf.Clamp(lateral + (goRight ? 1f : -1f) * (CarWidth + 0.7f), -half, half);

                    // No room yet, or still pulling out: don't run into the back of them.
                    if ((room < CarWidth + 0.6f || gap < 10f) && overlap < CarWidth)
                        speedCap = Mathf.Min(speedCap, otherSpeed + Mathf.Max(0f, gap - 7f) * 0.6f);
                }
            }

            if (passLane.HasValue)
            {
                _avoidTarget = passLane.Value + push - lineHere;
                _passHold = 1.2f;
            }
            else if (Mathf.Abs(push) > 0.01f)
            {
                _avoidTarget = myLane + push - lineHere;
                _passHold = 0.6f;
            }
            else if (_passHold > 0f)
            {
                _passHold -= dt; // keep to the chosen side for a moment
            }
            else
            {
                _avoidTarget = 0f;
            }

            _avoidTarget = Mathf.Clamp(_avoidTarget, -half - lineHere, half - lineHere);
            float rate = Mathf.Abs(_avoidTarget) > Mathf.Abs(_avoid) ? 2.2f : 0.9f;
            _avoid = Mathf.MoveTowards(_avoid, _avoidTarget, rate * dt);
        }

        // ------------------------------------------------------------ recovery

        /// <summary>Backs out of walls and puts the car back on the road when it's really stuck. True while recovering.</summary>
        private bool Recover(float dt, float speed, float forwardSpeed)
        {
            bool flipped = _car.transform.up.y < 0.35f;
            _flipTimer = flipped ? _flipTimer + dt : 0f;
            bool lost = Mathf.Abs(_lateral) > _track.RoadHalfWidth + 14f;
            _offTimer = lost ? _offTimer + dt : 0f;

            if (_recoverTimer > 0f)
            {
                _recoverTimer -= dt;
                // Brake pedal at a standstill selects reverse; in reverse it drives backwards.
                _throttle = 0f;
                _brake = 1f;
                _steer = _recoverSteer;
                if (_recoverTimer <= 0f) _stuckTimer = 0f;
                return true;
            }

            _stuckTimer = speed < 1.5f ? _stuckTimer + dt : Mathf.Max(0f, _stuckTimer - dt * 2f);

            if (_flipTimer > 2f || _offTimer > 5f || (_stuckTimer > 2.5f && _recoveries >= 2))
            {
                PutBackOnTrack();
                return true;
            }

            if (_stuckTimer > 2.5f)
            {
                _recoveries++;
                _recoverTimer = 2.2f;
                // Back away with the wheels turned so the nose swings towards the road.
                _recoverSteer = _lateral > 0f ? 1f : -1f;
                return true;
            }

            if (speed > 8f) _recoveries = 0;
            return false;
        }

        /// <summary>Puts the car on the racing line at the nearest clear spot behind where it is.</summary>
        public void PutBackOnTrack()
        {
            int n = _line.Count;
            int index = _index < 0 ? _track.ClosestIndex(_car.Body.position) : _index;
            for (int tries = 0; tries < 12; tries++)
            {
                Vector3 spot = _line.Points[index];
                if (IsClear(spot, 9f)) break;
                index = (index - 3 + n) % n;
            }

            Vector3 ahead = _line.Points[(index + 2) % n] - _line.Points[index];
            ahead.y = 0f;
            Vector3 position = GroundAt(_line.Points[index]) + Vector3.up * 0.5f;
            _car.Teleport(position, Quaternion.LookRotation(ahead.sqrMagnitude > 0.01f ? ahead : Vector3.forward));
            _index = index;
            _avoid = _avoidTarget = _passHold = 0f;
            _stuckTimer = _flipTimer = _offTimer = _recoverTimer = 0f;
            _recoveries = 0;
            _throttle = _brake = _steer = 0f;
            ResetToTrack?.Invoke(this);
        }

        private bool IsClear(Vector3 spot, float radius)
        {
            if (_traffic == null) return true;
            foreach (VehicleController other in _traffic)
            {
                if (other == null || other == _car) continue;
                Vector3 d = other.Body.position - spot;
                d.y = 0f;
                if (d.sqrMagnitude < radius * radius) return false;
            }
            return true;
        }

        /// <summary>The road surface under a point (ignoring cars), or the point itself.</summary>
        public static Vector3 GroundAt(Vector3 point)
        {
            RaycastHit[] hits = Physics.RaycastAll(point + Vector3.up * 3f, Vector3.down, 12f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            Vector3 result = point;
            foreach (RaycastHit hit in hits)
            {
                if (hit.rigidbody != null) continue;
                if (hit.distance < best) { best = hit.distance; result = hit.point; }
            }
            return result;
        }
    }
}
