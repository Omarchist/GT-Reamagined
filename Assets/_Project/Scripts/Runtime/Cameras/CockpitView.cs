using GTR.Vehicles;
using UnityEngine;

namespace GTR.Cameras
{
    /// <summary>
    /// Puts a camera at a car's driver's eye (<see cref="CarCockpit"/>), with the head moving a little
    /// under braking, acceleration and cornering, and a glance into the turn. Shared by the in-car
    /// view while driving (<see cref="ChaseCamera"/>), the replays' in-car camera and photo mode.
    /// The caller keeps the camera's own field of view and near plane and puts them back when it
    /// leaves the car; <see cref="Apply"/> sets the cockpit's.
    /// </summary>
    public sealed class CockpitView
    {
        private const float HeadPerG = 0.022f;      // metres the head moves per g
        private const float MaxHead = 0.035f;
        private const float RollPerG = 1.6f;        // degrees
        private const float GlanceFactor = 0.22f;   // head turn per degree of front-wheel steer

        private readonly object _owner;
        private CarCockpit _cockpit;
        private VehicleController _car;
        private Vector3 _lastVelocity;
        private Vector3 _head;
        private float _roll, _glance;
        private bool _fresh = true;

        public CockpitView(object owner) => _owner = owner ?? this;

        public CarCockpit Cockpit => _cockpit;
        public bool Active => _cockpit != null;
        /// <summary>The car this view is in.</summary>
        public Transform Car => _cockpit != null ? (_car != null ? _car.transform : _cockpit.transform) : null;

        /// <summary>Gets in a car. False (and stays out) if it has no cockpit.</summary>
        public bool Enter(Component car)
        {
            CarCockpit cockpit = CarCockpit.Of(car);
            if (cockpit == _cockpit && cockpit != null) return true;
            Leave();
            if (cockpit == null) return false;
            _cockpit = cockpit;
            _car = cockpit.Car;
            _cockpit.SetViewed(_owner, true);
            _fresh = true;
            return true;
        }

        /// <summary>Gets out: the interior goes back to hidden (unless another camera is in it too).</summary>
        public void Leave()
        {
            if (_cockpit != null) _cockpit.SetViewed(_owner, false);
            _cockpit = null;
            _car = null;
        }

        /// <summary>Snaps the head back to rest (a cut or a jump in time).</summary>
        public void Reset() => _fresh = true;

        /// <summary>
        /// Places the camera for this frame. <paramref name="dt"/> is the time the car moved on (0 when
        /// stopped, as in photo mode); <paramref name="lookYaw"/> and <paramref name="lookPitch"/> turn the
        /// head (photo mode), in degrees.
        /// </summary>
        public void Apply(Camera camera, float dt, float lookYaw = 0f, float lookPitch = 0f, float fov = 0f)
        {
            if (camera == null || _cockpit == null) return;
            CockpitData data = _cockpit.Data;
            Transform frame = _cockpit.transform;

            Vector3 velocity = _car != null ? _car.Velocity : Vector3.zero;
            if (_fresh || dt <= 1e-5f)
            {
                if (_fresh)
                {
                    _head = Vector3.zero;
                    _roll = 0f;
                    _glance = 0f;
                }
                _lastVelocity = velocity;
                _fresh = false;
            }
            else
            {
                // Acceleration in the car's frame, in g. The head is thrown the other way.
                Vector3 accel = frame.InverseTransformDirection((velocity - _lastVelocity) / dt) / 9.81f;
                _lastVelocity = velocity;
                accel = Vector3.ClampMagnitude(accel, 3f);
                Vector3 target = new Vector3(-accel.x, -accel.y * 0.4f, -accel.z) * HeadPerG;
                target = Vector3.ClampMagnitude(target, MaxHead);
                float blend = 1f - Mathf.Exp(-7f * dt);
                _head = Vector3.Lerp(_head, target, blend);
                _roll = Mathf.Lerp(_roll, Mathf.Clamp(-accel.x * RollPerG, -3f, 3f), blend);
                float steer = _car != null ? _car.SteerAngle : 0f;
                _glance = Mathf.Lerp(_glance, steer * GlanceFactor, 1f - Mathf.Exp(-4f * dt));
            }

            Vector3 position = frame.TransformPoint(data.eye + _head);
            Quaternion rotation = frame.rotation * Quaternion.Euler(data.pitch + lookPitch, _glance + lookYaw, _roll);
            camera.transform.SetPositionAndRotation(position, rotation);
            camera.fieldOfView = fov > 0f ? fov : data.fov;
            camera.nearClipPlane = CarCockpit.NearClip;
        }
    }
}
