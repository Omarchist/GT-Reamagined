using GTR.Cameras;
using GTR.Input;
using GTR.Vehicles;
using UnityEngine;

namespace GTR.UI
{
    /// <summary>Temporary on-screen readout for Phase 1 testing. Replaced by the real HUD later.</summary>
    public class DebugHud : MonoBehaviour
    {
        [SerializeField] private TestCarController car;
        [SerializeField] private PlayerDriverInput driverInput;
        [SerializeField] private ChaseCamera chaseCamera;
        [SerializeField] private bool showHelp = true;

        private float _fps;
        private GUIStyle _style;

        private void Update()
        {
            _fps = Mathf.Lerp(_fps, 1f / Mathf.Max(Time.unscaledDeltaTime, 0.0001f), 0.05f);
            if (UnityEngine.InputSystem.Keyboard.current != null &&
                UnityEngine.InputSystem.Keyboard.current.f1Key.wasPressedThisFrame)
                showHelp = !showHelp;
        }

        private void OnGUI()
        {
            _style ??= new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(14, Screen.height / 40) };

            var lines = $"{(car != null ? car.SpeedKmh : 0f):0} km/h\n";
            if (driverInput != null)
                lines += $"steer {driverInput.Steer:+0.00;-0.00}  thr {driverInput.Throttle:0.00}  brk {driverInput.Brake:0.00}\n";
            if (chaseCamera != null) lines += $"camera: {chaseCamera.CurrentMode}\n";
            lines += $"{_fps:0} fps";
            if (showHelp)
                lines += "\n\nW/S or triggers: throttle/brake   A/D or stick: steer\n" +
                         "Space/B: handbrake   C/Y: camera   R/Select: reset   F1: hide help";

            GUI.Label(new Rect(12, 8, Screen.width, Screen.height), lines, _style);
        }
    }
}
