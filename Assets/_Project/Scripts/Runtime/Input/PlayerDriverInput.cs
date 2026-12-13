using UnityEngine;
using UnityEngine.InputSystem;

namespace GTR.Input
{
    /// <summary>
    /// Player controls built in code with the Input System, so there is no generated
    /// asset to keep in sync. Supports keyboard, gamepad and a generic joystick/wheel
    /// axis. Full Logitech G923 support (force feedback, pedal calibration) comes in a
    /// later phase as another <see cref="IDriverInput"/> source.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class PlayerDriverInput : MonoBehaviour, IDriverInput
    {
        [Header("Keyboard steering")]
        [Tooltip("How fast digital steering moves towards full lock (units per second).")]
        [SerializeField] private float keyboardSteerSpeed = 3.5f;
        [Tooltip("How fast digital steering returns to centre (units per second).")]
        [SerializeField] private float keyboardReturnSpeed = 6f;

        [Header("Analog")]
        [Range(0f, 0.5f)] [SerializeField] private float steerDeadzone = 0.08f;
        [Tooltip("1 = linear, higher = finer control near centre.")]
        [Range(1f, 3f)] [SerializeField] private float steerExponent = 1.4f;

        private InputActionMap _map;
        private InputAction _steer, _throttle, _brake, _handbrake, _shiftUp, _shiftDown;
        private InputAction _cameraCycle, _resetCar, _pause;

        private float _keyboardSteer;

        public float Steer { get; private set; }
        public float Throttle { get; private set; }
        public float Brake { get; private set; }
        public bool Handbrake { get; private set; }
        public bool ShiftUpPressed { get; private set; }
        public bool ShiftDownPressed { get; private set; }
        public bool CameraCyclePressed { get; private set; }
        public bool ResetPressed { get; private set; }
        public bool PausePressed { get; private set; }

        private void Awake()
        {
            _map = new InputActionMap("Driving");

            _steer = _map.AddAction("Steer", InputActionType.Value, expectedControlLayout: "Axis");
            _steer.AddCompositeBinding("1DAxis")
                .With("Negative", "<Keyboard>/a")
                .With("Positive", "<Keyboard>/d");
            _steer.AddCompositeBinding("1DAxis")
                .With("Negative", "<Keyboard>/leftArrow")
                .With("Positive", "<Keyboard>/rightArrow");
            _steer.AddBinding("<Gamepad>/leftStick/x");
            _steer.AddBinding("<Joystick>/stick/x"); // generic wheels show up as joysticks

            _throttle = _map.AddAction("Throttle", InputActionType.Value, expectedControlLayout: "Axis");
            _throttle.AddBinding("<Keyboard>/w");
            _throttle.AddBinding("<Keyboard>/upArrow");
            _throttle.AddBinding("<Gamepad>/rightTrigger");

            _brake = _map.AddAction("Brake", InputActionType.Value, expectedControlLayout: "Axis");
            _brake.AddBinding("<Keyboard>/s");
            _brake.AddBinding("<Keyboard>/downArrow");
            _brake.AddBinding("<Gamepad>/leftTrigger");

            _handbrake = _map.AddAction("Handbrake", InputActionType.Button);
            _handbrake.AddBinding("<Keyboard>/space");
            _handbrake.AddBinding("<Gamepad>/buttonEast");

            _shiftUp = _map.AddAction("ShiftUp", InputActionType.Button);
            _shiftUp.AddBinding("<Keyboard>/e");
            _shiftUp.AddBinding("<Gamepad>/rightShoulder");

            _shiftDown = _map.AddAction("ShiftDown", InputActionType.Button);
            _shiftDown.AddBinding("<Keyboard>/q");
            _shiftDown.AddBinding("<Gamepad>/leftShoulder");

            _cameraCycle = _map.AddAction("CameraCycle", InputActionType.Button);
            _cameraCycle.AddBinding("<Keyboard>/c");
            _cameraCycle.AddBinding("<Gamepad>/buttonNorth");

            _resetCar = _map.AddAction("ResetCar", InputActionType.Button);
            _resetCar.AddBinding("<Keyboard>/r");
            _resetCar.AddBinding("<Gamepad>/select");

            _pause = _map.AddAction("Pause", InputActionType.Button);
            _pause.AddBinding("<Keyboard>/escape");
            _pause.AddBinding("<Gamepad>/start");
        }

        private void OnEnable() => _map.Enable();
        private void OnDisable() => _map.Disable();
        private void OnDestroy() => _map.Dispose();

        private void Update()
        {
            float rawSteer = Mathf.Clamp(_steer.ReadValue<float>(), -1f, 1f);
            bool digitalSteer = _steer.activeControl != null && _steer.activeControl.device is Keyboard;

            if (digitalSteer || Mathf.Approximately(rawSteer, 0f))
            {
                // Ramp keyboard steering so tapping a key doesn't snap to full lock.
                bool returning = Mathf.Approximately(rawSteer, 0f) || Mathf.Sign(rawSteer) != Mathf.Sign(_keyboardSteer);
                float speed = returning ? keyboardReturnSpeed : keyboardSteerSpeed;
                _keyboardSteer = Mathf.MoveTowards(_keyboardSteer, rawSteer, speed * Time.deltaTime);
                Steer = _keyboardSteer;
            }
            else
            {
                _keyboardSteer = 0f;
                Steer = ShapeAnalog(rawSteer);
            }

            Throttle = Mathf.Clamp01(_throttle.ReadValue<float>());
            Brake = Mathf.Clamp01(_brake.ReadValue<float>());
            Handbrake = _handbrake.IsPressed();
            ShiftUpPressed = _shiftUp.WasPressedThisFrame();
            ShiftDownPressed = _shiftDown.WasPressedThisFrame();
            CameraCyclePressed = _cameraCycle.WasPressedThisFrame();
            ResetPressed = _resetCar.WasPressedThisFrame();
            PausePressed = _pause.WasPressedThisFrame();
        }

        private float ShapeAnalog(float value)
        {
            float magnitude = Mathf.Abs(value);
            if (magnitude < steerDeadzone) return 0f;
            float normalized = (magnitude - steerDeadzone) / (1f - steerDeadzone);
            return Mathf.Sign(value) * Mathf.Pow(normalized, steerExponent);
        }
    }
}
