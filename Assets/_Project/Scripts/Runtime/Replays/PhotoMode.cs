using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using GTR.Cameras;
using GTR.Rendering;
using GTR.UI;
using GTR.Vehicles;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GTR.Replays
{
    /// <summary>
    /// Photo mode: the game stops, and a free camera frames a shot. Orbit a car, fly anywhere
    /// near it or sit in the driver's seat and look around the cockpit, zoom and tilt, pick the picture (resolution, colour depth, dithering, a film look,
    /// scanlines, vignette, a cinema frame) and save it as a PNG under persistentDataPath/Photos,
    /// in the retro style as it's seen on screen, scaled up by whole pixels.
    /// Opened from the pause menu while driving and from a replay.
    /// </summary>
    public class PhotoMode : MonoBehaviour
    {
        public enum CameraStyle { Orbit, Free, Cockpit }

        /// <summary>A film look: saturation, tint and lifted blacks.</summary>
        public static readonly (string name, float saturation, Color tint, float lift)[] Filters =
        {
            ("Normal", 1f, Color.white, 0f),
            ("Vivid", 1.45f, Color.white, 0f),
            ("Faded", 0.6f, new Color(1.02f, 1f, 0.94f), 0.08f),
            ("Mono", 0f, Color.white, 0f),
            ("Sepia", 0f, new Color(1.22f, 1.02f, 0.78f), 0.07f),
            ("Cool", 0.8f, new Color(0.86f, 0.96f, 1.08f), 0.02f),
        };

        public static readonly (string name, int levels)[] Colours =
        {
            ("15-bit", 32), ("24-bit", 256), ("9-bit", 8), ("6-bit", 4),
        };

        public static readonly int[] Resolutions = { 240, 480, 720 };
        public static readonly (string name, float amount)[] Strengths = { ("Off", 0f), ("Soft", 0.25f), ("Strong", 0.5f) };
        private const float CinemaAspect = 2.39f;

        /// <summary>Settings carried from one photo session to the next.</summary>
        [Serializable]
        public class Settings
        {
            public CameraStyle style = CameraStyle.Orbit;
            public int resolution = 0, colour = 0, filter = 0, scanlines = 0, vignette = 0;
            public bool dither = true, cinema = false, help = true;
        }

        public static Settings Current { get; } = new Settings();

        private Camera _camera;
        private RetroCamera _retro;
        private readonly List<VehicleController> _cars = new List<VehicleController>();
        private int _focus;
        private Action _onClose;

        // What to put back.
        private Vector3 _savedPosition;
        private Quaternion _savedRotation;
        private float _savedFov, _savedTimeScale;
        private int _savedResolution, _savedLevels;
        private float _savedDither;
        private ScreenLook _savedLook;
        private ChaseCamera _chase;
        private bool _chaseWasEnabled;
        private float _savedNear;
        private CockpitView _cockpit;

        // Camera.
        private float _yaw, _pitch, _distance = 7f, _roll, _fov;
        private Vector3 _freePosition;

        // UI.
        private Canvas _canvas, _frameCanvas;
        private RectTransform _barTop, _barBottom;
        private RectTransform _panel, _help, _toastBox;
        private Text _toast, _status;
        private MenuList _menu;
        private bool _settingsOpen;
        private float _toastTimer;
        private bool _capturing;
        private bool _closed;
        private int _openedFrame;

        public bool SettingsOpen => _settingsOpen;
        public CameraStyle Style => Current.style;
        public string LastPhoto { get; private set; }
        public float FieldOfView => _fov;
        public static string Folder => Path.Combine(Application.persistentDataPath, "Photos");

        /// <summary>Opens photo mode on a car (the game stops until it's closed).</summary>
        public static PhotoMode Open(Camera camera, IList<VehicleController> cars, int focus, Action onClose) =>
            Open(camera, cars, focus, false, onClose);

        /// <summary>Opens photo mode on a car; <paramref name="inCar"/> starts in the driver's seat (opened from an in-car view).</summary>
        public static PhotoMode Open(Camera camera, IList<VehicleController> cars, int focus, bool inCar, Action onClose)
        {
            var photo = new GameObject("Photo Mode").AddComponent<PhotoMode>();
            photo.Begin(camera, cars, focus, inCar, onClose);
            return photo;
        }

        private void Begin(Camera camera, IList<VehicleController> cars, int focus, bool inCar, Action onClose)
        {
            _cockpit = new CockpitView(this);
            _camera = camera;
            _retro = camera != null ? camera.GetComponent<RetroCamera>() : null;
            foreach (VehicleController car in cars) if (car != null) _cars.Add(car);
            _focus = Mathf.Clamp(focus, 0, Mathf.Max(0, _cars.Count - 1));
            _onClose = onClose;
            _openedFrame = Time.frameCount;

            _savedTimeScale = Time.timeScale;
            Time.timeScale = 0f;
            Transform cam = _camera.transform;
            _savedPosition = cam.position;
            _savedRotation = cam.rotation;
            _savedFov = _camera.fieldOfView;
            _savedNear = _camera.nearClipPlane;
            _fov = _savedFov;
            _chase = _camera.GetComponent<ChaseCamera>();
            _chaseWasEnabled = _chase != null && _chase.enabled;
            if (_chase != null) _chase.enabled = false;
            if (_retro != null)
            {
                _savedResolution = _retro.VerticalResolution;
                _savedLevels = _retro.ColorLevels;
                _savedDither = _retro.DitherStrength;
                _savedLook = _retro.Look;
            }

            if (inCar && CarCockpit.Of(FocusCar) != null) Current.style = CameraStyle.Cockpit;
            else if (Current.style == CameraStyle.Cockpit && CarCockpit.Of(FocusCar) == null) Current.style = CameraStyle.Orbit;
            StartFromCamera();
            BuildUI();
            ApplyPicture();
        }

        /// <summary>Picks up from wherever the camera is, so nothing jumps.</summary>
        private void StartFromCamera()
        {
            Transform cam = _camera.transform;
            _freePosition = cam.position;
            Vector3 euler = cam.eulerAngles;
            Vector3 offset = cam.position - Target;
            _distance = Mathf.Clamp(offset.magnitude, 2.5f, 40f);
            if (offset.sqrMagnitude > 0.01f)
            {
                _yaw = Mathf.Atan2(-offset.x, -offset.z) * Mathf.Rad2Deg;
                _pitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(offset.y / offset.magnitude, -1f, 1f)) * Mathf.Rad2Deg, -8f, 85f);
            }
            if (Current.style == CameraStyle.Free)
            {
                _yaw = euler.y;
                _pitch = Mathf.DeltaAngle(0f, euler.x);
            }
            if (Current.style == CameraStyle.Cockpit)
            {
                // Looking out of the windscreen, as the in-car view does.
                _yaw = 0f;
                _pitch = 0f;
            }
            _roll = 0f;
        }

        private VehicleController FocusCar => _cars.Count > 0 ? _cars[Mathf.Clamp(_focus, 0, _cars.Count - 1)] : null;
        private Vector3 Target => FocusCar != null ? FocusCar.transform.position + Vector3.up * 0.8f : _savedPosition;

        // ------------------------------------------------------------ UI

        private void BuildUI()
        {
            _frameCanvas = RetroUI.CreateCanvas(_camera, "Photo Frame", 60);
            _frameCanvas.transform.SetParent(transform, false);
            _barTop = RetroUI.Rect(_frameCanvas.transform, "Top", new Vector2(0f, 0.87f), Vector2.one);
            _barBottom = RetroUI.Rect(_frameCanvas.transform, "Bottom", Vector2.zero, new Vector2(1f, 0.13f));
            RetroUI.Panel(_barTop, Color.black);
            RetroUI.Panel(_barBottom, Color.black);
            FitBars();

            _canvas = RetroUI.CreateCanvas(_camera, "Photo Mode", 70);
            _canvas.transform.SetParent(transform, false);
            Transform root = _canvas.transform;

            RectTransform tag = RetroUI.Box(root, "Tag", new Vector2(0f, 1f), new Vector2(8f, -8f), new Vector2(150f, 14f));
            RetroUI.Frame(tag, RetroUI.PanelColor);
            _status = RetroUI.Label(RetroUI.Rect(tag, "Text", Vector2.zero, Vector2.one, new Vector2(5f, 0f), new Vector2(-5f, 0f)),
                "PHOTO MODE", 8, RetroUI.Accent, TextAnchor.MiddleLeft);

            _help = RetroUI.Box(root, "Help", new Vector2(0.5f, 0f), new Vector2(0f, 4f), new Vector2(420f, 22f));
            _help.pivot = new Vector2(0.5f, 0f);
            RetroUI.Panel(_help, new Color(0f, 0f, 0f, 0.5f));
            RetroUI.Label(RetroUI.Rect(_help, "Line1", new Vector2(0f, 0.5f), Vector2.one), string.Empty, 7, RetroUI.Ink, TextAnchor.MiddleCenter);
            RetroUI.Label(RetroUI.Rect(_help, "Line2", Vector2.zero, new Vector2(1f, 0.5f)), string.Empty, 7, RetroUI.Dim, TextAnchor.MiddleCenter);

            _toastBox = RetroUI.Box(root, "Toast", new Vector2(0.5f, 0.82f), Vector2.zero, new Vector2(300f, 24f));
            _toastBox.pivot = new Vector2(0.5f, 0.5f);
            RetroUI.Frame(_toastBox, RetroUI.PanelColor);
            _toast = RetroUI.Label(RetroUI.Rect(_toastBox, "Text", Vector2.zero, Vector2.one, new Vector2(6f, 0f), new Vector2(-6f, 0f)),
                string.Empty, 8, RetroUI.Accent, TextAnchor.MiddleCenter);
            _toastBox.gameObject.SetActive(false);

            _panel = RetroUI.Box(root, "Settings", new Vector2(0f, 0.5f), new Vector2(8f, 0f), new Vector2(178f, 206f));
            _panel.pivot = new Vector2(0f, 0.5f);
            RetroUI.Frame(_panel, new Color(0.04f, 0.06f, 0.12f, 0.9f));
            RetroUI.Label(RetroUI.Rect(_panel, "Title", new Vector2(0f, 1f), Vector2.one, new Vector2(8f, -16f), new Vector2(-8f, -3f)),
                "PHOTO SETTINGS", 10, RetroUI.Accent, TextAnchor.MiddleLeft);
            RectTransform list = RetroUI.Rect(_panel, "List", Vector2.zero, Vector2.one, new Vector2(8f, 4f), new Vector2(-6f, -18f));
            Settings s = Current;
            _menu = new MenuList(list, _camera, 8, 11f)
                .AddAction("Take photo", () => { SetSettingsOpen(false); TakePhoto(); })
                .AddOption("Camera", () => StyleName(s.style), d => ToggleStyle(d))
                .AddOption("Car", () => FocusCar != null && FocusCar.Spec != null ? FocusCar.Spec.DisplayName : "-", d => SetFocus(_focus + d))
                .ShownWhen(() => _cars.Count > 1)
                .AddOption("Zoom", () => $"{Mathf.RoundToInt(_fov)}°", d => _fov = Mathf.Clamp(_fov - d * 5f, 10f, 90f))
                .AddOption("Tilt", () => $"{Mathf.RoundToInt(_roll)}°", d => _roll = Mathf.Clamp(_roll + d * 5f, -45f, 45f))
                .AddOption("Picture", () => $"{Resolutions[s.resolution]} lines", d => { s.resolution = Step(s.resolution, d, Resolutions.Length); ApplyPicture(); })
                .AddOption("Colour", () => Colours[s.colour].name, d => { s.colour = Step(s.colour, d, Colours.Length); ApplyPicture(); })
                .AddOption("Dither", () => s.dither ? "On" : "Off", _ => { s.dither = !s.dither; ApplyPicture(); })
                .AddOption("Film", () => Filters[s.filter].name, d => { s.filter = Step(s.filter, d, Filters.Length); ApplyPicture(); })
                .AddOption("Scanlines", () => Strengths[s.scanlines].name, d => { s.scanlines = Step(s.scanlines, d, Strengths.Length); ApplyPicture(); })
                .AddOption("Vignette", () => Strengths[s.vignette].name, d => { s.vignette = Step(s.vignette, d, Strengths.Length); ApplyPicture(); })
                .AddOption("Frame", () => s.cinema ? "Cinema" : "None", _ => { s.cinema = !s.cinema; ApplyPicture(); })
                .AddOption("Help", () => s.help ? "On" : "Off", _ => { s.help = !s.help; ApplyPicture(); })
                .AddAction("Back to camera", () => SetSettingsOpen(false))
                .AddAction("Leave photo mode", Close);
            SetSettingsOpen(false);
        }

        private static int Step(int value, int step, int count) => ((value + step) % count + count) % count;

        private static string StyleName(CameraStyle style) =>
            style == CameraStyle.Orbit ? "Orbit car" : style == CameraStyle.Free ? "Free" : "In car";

        /// <summary>Cinema bars for the picture's own shape (the camera's aspect, not the window's).</summary>
        private void FitBars()
        {
            if (_barTop == null || _camera == null) return;
            float aspect = _camera.aspect > 0.1f ? _camera.aspect : 16f / 9f;
            float bar = Mathf.Clamp((1f - aspect / CinemaAspect) * 0.5f, 0f, 0.4f);
            _barTop.anchorMin = new Vector2(0f, 1f - bar);
            _barBottom.anchorMax = new Vector2(1f, bar);
        }

        private void SetSettingsOpen(bool open)
        {
            _settingsOpen = open;
            _panel.gameObject.SetActive(open);
            if (open) { _menu.Selected = 0; _menu.Refresh(); }
            RefreshHelp();
        }

        /// <summary>Shows or hides the settings panel (automated screenshots).</summary>
        public void ShowSettings(bool open) => SetSettingsOpen(open);

        private void RefreshHelp()
        {
            if (_help == null) return;
            _help.gameObject.SetActive(Current.help);
            var lines = _help.GetComponentsInChildren<Text>();
            if (_settingsOpen)
            {
                lines[0].text = "^ v  choose     < >  change     ENTER  select";
                lines[1].text = "ESC  back to the camera";
            }
            else if (Current.style == CameraStyle.Orbit)
            {
                lines[0].text = "WASD / left stick  orbit     Q E / triggers  closer, further     Z X / bumpers  zoom     [ ]  tilt";
                lines[1].text = "ENTER / A  take photo     TAB / Y  settings     C  free camera     H  hide help     ESC / B  leave";
            }
            else if (Current.style == CameraStyle.Cockpit)
            {
                lines[0].text = "WASD, arrows, mouse drag / sticks  look around     Z X / bumpers  zoom     [ ]  tilt";
                lines[1].text = "ENTER / A  take photo     TAB / Y  settings     C  orbit car     H  hide help     ESC / B  leave";
            }
            else
            {
                lines[0].text = "WASD / left stick  move     arrows, mouse drag / right stick  look     Q E / triggers  down, up     Z X  zoom";
                lines[1].text = "ENTER / A  take photo     TAB / Y  settings     C  in car     SHIFT  faster     ESC / B  leave";
            }
        }

        /// <summary>Applies the picture settings to the retro camera and the frame.</summary>
        private void ApplyPicture()
        {
            Settings s = Current;
            if (_retro != null)
            {
                if (_retro.VerticalResolution != Resolutions[s.resolution]) _retro.VerticalResolution = Resolutions[s.resolution];
                _retro.ColorLevels = Colours[s.colour].levels;
                _retro.DitherStrength = s.dither ? 1f : 0f;
                var filter = Filters[s.filter];
                _retro.Look = new ScreenLook
                {
                    Saturation = filter.saturation,
                    Tint = filter.tint,
                    Lift = filter.lift,
                    Scanlines = Strengths[s.scanlines].amount,
                    Vignette = Strengths[s.vignette].amount * 1.6f,
                };
            }
            if (_frameCanvas != null) _frameCanvas.gameObject.SetActive(s.cinema);
            FitBars();
            RefreshHelp();
        }

        /// <summary>Applies a whole set of settings at once (automated screenshots).</summary>
        public void Apply(Settings settings)
        {
            Settings s = Current;
            s.style = settings.style;
            s.resolution = Mathf.Clamp(settings.resolution, 0, Resolutions.Length - 1);
            s.colour = Mathf.Clamp(settings.colour, 0, Colours.Length - 1);
            s.filter = Mathf.Clamp(settings.filter, 0, Filters.Length - 1);
            s.scanlines = Mathf.Clamp(settings.scanlines, 0, Strengths.Length - 1);
            s.vignette = Mathf.Clamp(settings.vignette, 0, Strengths.Length - 1);
            s.dither = settings.dither;
            s.cinema = settings.cinema;
            s.help = settings.help;
            StartFromCamera();
            ApplyPicture();
        }

        /// <summary>Orbit view of the car in focus (automated screenshots).</summary>
        public void SetOrbit(float yaw, float pitch, float distance, float fov, float roll = 0f)
        {
            Current.style = CameraStyle.Orbit;
            _yaw = yaw;
            _pitch = pitch;
            _distance = distance;
            _fov = fov;
            _roll = roll;
            RefreshHelp();
            MoveCamera();
        }

        /// <summary>Orbit, free, in car (skipped for a car without a cockpit), and round again.</summary>
        private void ToggleStyle(int step = 1)
        {
            int count = Enum.GetValues(typeof(CameraStyle)).Length;
            CameraStyle next = (CameraStyle)Step((int)Current.style, step >= 0 ? 1 : -1, count);
            if (next == CameraStyle.Cockpit && CarCockpit.Of(FocusCar) == null)
                next = (CameraStyle)Step((int)next, step >= 0 ? 1 : -1, count);
            Current.style = next;
            StartFromCamera();
            RefreshHelp();
        }

        /// <summary>Driver's-eye view of the car in focus, looking round by yaw and pitch (automated screenshots).</summary>
        public void SetCockpit(float yaw, float pitch, float fov, float roll = 0f)
        {
            if (CarCockpit.Of(FocusCar) == null) return;
            Current.style = CameraStyle.Cockpit;
            _yaw = yaw;
            _pitch = pitch;
            _fov = fov;
            _roll = roll;
            RefreshHelp();
            MoveCamera();
        }

        private void SetFocus(int index)
        {
            if (_cars.Count == 0) return;
            _focus = ((index % _cars.Count) + _cars.Count) % _cars.Count;
            if (Current.style == CameraStyle.Free) _freePosition = Target - Quaternion.Euler(_pitch, _yaw, 0f) * Vector3.forward * _distance;
        }

        // ------------------------------------------------------------ loop

        private void Update()
        {
            if (_capturing || _closed) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);

            if (_toastTimer > 0f)
            {
                _toastTimer -= dt;
                if (_toastTimer <= 0f) _toastBox.gameObject.SetActive(false);
            }

            // The key that opened photo mode shouldn't also act in it.
            if (Time.frameCount == _openedFrame) { MoveCamera(); return; }

            Keyboard k = Keyboard.current;
            Gamepad g = Gamepad.current;

            if (_settingsOpen)
            {
                _menu.Tick();
                if (_closed) return;
                if (_settingsOpen && (MenuInput.Back || (k != null && k.tabKey.wasPressedThisFrame) || (g != null && g.buttonNorth.wasPressedThisFrame)))
                    SetSettingsOpen(false);
                MoveCamera();
                return;
            }

            if ((k != null && (k.escapeKey.wasPressedThisFrame || k.backspaceKey.wasPressedThisFrame)) || (g != null && g.buttonEast.wasPressedThisFrame))
            {
                Close();
                return;
            }
            if ((k != null && k.tabKey.wasPressedThisFrame) || (g != null && (g.buttonNorth.wasPressedThisFrame || g.startButton.wasPressedThisFrame)))
            {
                SetSettingsOpen(true);
                return;
            }
            if ((k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame)) || (g != null && g.buttonSouth.wasPressedThisFrame))
            {
                TakePhoto();
                return;
            }
            if (k != null && k.cKey.wasPressedThisFrame || g != null && g.leftStickButton.wasPressedThisFrame) ToggleStyle();
            if (k != null && k.hKey.wasPressedThisFrame || g != null && g.buttonWest.wasPressedThisFrame)
            {
                Current.help = !Current.help;
                RefreshHelp();
            }

            Steer(k, g, dt);
            MoveCamera();
            FitBars();
        }

        private void Steer(Keyboard k, Gamepad g, float dt)
        {
            Vector2 move = Vector2.zero, look = Vector2.zero;
            float lift = 0f, zoom = 0f, roll = 0f;
            bool fast = false;
            if (k != null)
            {
                move += new Vector2((k.dKey.isPressed ? 1f : 0f) - (k.aKey.isPressed ? 1f : 0f), (k.wKey.isPressed ? 1f : 0f) - (k.sKey.isPressed ? 1f : 0f));
                look += new Vector2((k.rightArrowKey.isPressed ? 1f : 0f) - (k.leftArrowKey.isPressed ? 1f : 0f), (k.upArrowKey.isPressed ? 1f : 0f) - (k.downArrowKey.isPressed ? 1f : 0f));
                lift += (k.eKey.isPressed ? 1f : 0f) - (k.qKey.isPressed ? 1f : 0f);
                zoom += (k.xKey.isPressed ? 1f : 0f) - (k.zKey.isPressed ? 1f : 0f);
                roll += (k.rightBracketKey.isPressed ? 1f : 0f) - (k.leftBracketKey.isPressed ? 1f : 0f);
                fast = k.leftShiftKey.isPressed || k.rightShiftKey.isPressed;
            }
            if (g != null)
            {
                move += g.leftStick.ReadValue();
                look += g.rightStick.ReadValue();
                lift += g.rightTrigger.ReadValue() - g.leftTrigger.ReadValue();
                zoom += (g.rightShoulder.isPressed ? 1f : 0f) - (g.leftShoulder.isPressed ? 1f : 0f);
                roll += (g.dpad.right.isPressed ? 1f : 0f) - (g.dpad.left.isPressed ? 1f : 0f);
            }
            Mouse mouse = Mouse.current;
            float scroll = 0f;
            Vector2 drag = Vector2.zero; // degrees
            if (mouse != null)
            {
                if (mouse.leftButton.isPressed || mouse.rightButton.isPressed) drag = mouse.delta.ReadValue() * 0.15f;
                scroll = mouse.scroll.ReadValue().y;
            }

            _fov = Mathf.Clamp(_fov * Mathf.Exp(zoom * dt * 0.9f), 10f, 90f);
            _roll = Mathf.Clamp(_roll + roll * dt * 30f, -45f, 45f);

            if (Current.style == CameraStyle.Cockpit)
            {
                Vector2 turn = move + look;
                _yaw = Mathf.Clamp(_yaw + turn.x * dt * 70f + drag.x, -160f, 160f);
                _pitch = Mathf.Clamp(_pitch - turn.y * dt * 50f - drag.y, -50f, 60f);
                _fov = Mathf.Clamp(_fov - scroll * 0.02f, 10f, 90f);
            }
            else if (Current.style == CameraStyle.Orbit)
            {
                Vector2 orbit = move + look;
                _yaw += orbit.x * dt * 90f + drag.x;
                _pitch = Mathf.Clamp(_pitch - orbit.y * dt * 60f - drag.y, -8f, 85f);
                _distance = Mathf.Clamp(_distance * Mathf.Exp(-lift * dt * 1.2f) - scroll * 0.01f, 2.5f, 40f);
            }
            else
            {
                _yaw += look.x * dt * 80f + drag.x;
                _pitch = Mathf.Clamp(_pitch - look.y * dt * 60f - drag.y, -85f, 85f);
                Quaternion facing = Quaternion.Euler(_pitch, _yaw, 0f);
                float speed = fast ? 24f : 7f;
                _freePosition += (facing * new Vector3(move.x, 0f, move.y) + Vector3.up * lift) * (speed * dt);
                _fov = Mathf.Clamp(_fov - scroll * 0.02f, 10f, 90f);
                // Stay near the action.
                Vector3 offset = _freePosition - Target;
                if (offset.magnitude > 150f) _freePosition = Target + offset.normalized * 150f;
            }
        }

        private void MoveCamera()
        {
            if (_camera == null) return;
            Vector3 position;
            Quaternion rotation;
            if (Current.style == CameraStyle.Cockpit)
            {
                if (FocusCar != null && _cockpit.Enter(FocusCar))
                {
                    _cockpit.Reset();
                    _cockpit.Apply(_camera, 0f, _yaw, _pitch, _fov);
                    if (Mathf.Abs(_roll) > 0.01f) _camera.transform.rotation *= Quaternion.Euler(0f, 0f, _roll);
                    return;
                }
                Current.style = CameraStyle.Orbit; // no cockpit in this car
                StartFromCamera();
                RefreshHelp();
            }
            LeaveCar();
            if (Current.style == CameraStyle.Orbit)
            {
                Vector3 target = Target;
                position = target + Quaternion.Euler(_pitch, _yaw, 0f) * new Vector3(0f, 0f, -_distance);
                position = AboveGround(position);
                rotation = Quaternion.LookRotation(target - position);
            }
            else
            {
                _freePosition = AboveGround(_freePosition);
                position = _freePosition;
                rotation = Quaternion.Euler(_pitch, _yaw, 0f);
            }
            _camera.transform.SetPositionAndRotation(position, rotation * Quaternion.Euler(0f, 0f, _roll));
            _camera.fieldOfView = _fov;
        }

        /// <summary>Out of the driver's seat: the near plane back to where it was outside the car.</summary>
        private void LeaveCar()
        {
            if (_cockpit == null || !_cockpit.Active) return;
            _cockpit.Leave();
            if (_camera != null) _camera.nearClipPlane = _savedNear < 0.1f ? 0.3f : _savedNear;
        }

        private static readonly RaycastHit[] Hits = new RaycastHit[8];

        /// <summary>Keeps the camera from sinking into the ground (cars don't count).</summary>
        private static Vector3 AboveGround(Vector3 position)
        {
            int count = Physics.RaycastNonAlloc(position + Vector3.up * 1.5f, Vector3.down, Hits, 2f, ~0, QueryTriggerInteraction.Ignore);
            float ground = float.MinValue;
            for (int i = 0; i < count; i++)
                if (Hits[i].rigidbody == null) ground = Mathf.Max(ground, Hits[i].point.y);
            if (ground > float.MinValue && position.y < ground + 0.3f) position.y = ground + 0.3f;
            return position;
        }

        // ------------------------------------------------------------ photos

        /// <summary>Saves the picture as it is now (without photo mode's own text) and says where.</summary>
        public void TakePhoto()
        {
            if (!_capturing) StartCoroutine(Capture(null));
        }

        /// <summary>Saves the picture to a given file (automated screenshots).</summary>
        public void TakePhoto(string path)
        {
            if (!_capturing) StartCoroutine(Capture(path));
        }

        private IEnumerator Capture(string path)
        {
            _capturing = true;
            _canvas.gameObject.SetActive(false);
            yield return new WaitForEndOfFrame();

            string saved = null;
            Texture2D image = null;
            try
            {
                int height = _retro != null ? _retro.VerticalResolution : Screen.height;
                // Whole-pixel scaling to about 1440 lines: 240 x6, 480 x3, 720 x2.
                int upscale = Mathf.Max(1, Mathf.RoundToInt(1440f / Mathf.Max(1, height)));
                image = _retro != null ? _retro.CaptureFrame(upscale) : ScreenCapture.CaptureScreenshotAsTexture();
                if (image != null)
                {
                    path ??= NewPath();
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.WriteAllBytes(path, image.EncodeToPNG());
                    saved = path;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"GTR: couldn't save the photo: {e.Message}");
            }
            finally
            {
                if (image != null) Destroy(image);
            }

            _canvas.gameObject.SetActive(true);
            _capturing = false;
            LastPhoto = saved;
            Toast(saved != null ? $"PHOTO SAVED  ·  {Path.GetFileName(saved)}" : "COULDN'T SAVE THE PHOTO");
            if (saved != null) Debug.Log($"GTR: photo saved to {saved}");
        }

        private static string NewPath()
        {
            string stamp = DateTime.Now.ToString("yyyy-MM-dd_HHmmss");
            string path = Path.Combine(Folder, $"Reamagined_{stamp}.png");
            for (int i = 2; File.Exists(path); i++) path = Path.Combine(Folder, $"Reamagined_{stamp}_{i}.png");
            return path;
        }

        private void Toast(string text)
        {
            _toast.text = text;
            _toastBox.gameObject.SetActive(true);
            _toastTimer = 3f;
        }

        // ------------------------------------------------------------ close

        /// <summary>Leaves photo mode: camera, picture and game speed back as they were.</summary>
        public void Close()
        {
            if (_capturing || _closed) return;
            _closed = true;
            if (_retro != null)
            {
                if (_retro.VerticalResolution != _savedResolution) _retro.VerticalResolution = _savedResolution;
                _retro.ColorLevels = _savedLevels;
                _retro.DitherStrength = _savedDither;
                _retro.Look = _savedLook;
            }
            LeaveCar();
            if (_camera != null)
            {
                _camera.transform.SetPositionAndRotation(_savedPosition, _savedRotation);
                _camera.fieldOfView = _savedFov;
                _camera.nearClipPlane = _savedNear;
            }
            if (_chase != null) _chase.enabled = _chaseWasEnabled;
            Time.timeScale = _savedTimeScale;
            Action done = _onClose;
            _onClose = null;
            Destroy(gameObject);
            done?.Invoke();
        }

        private void OnDestroy()
        {
            // Left without Close (scene change): at least don't leave the game stopped.
            if (!_closed) Time.timeScale = _savedTimeScale;
            if (_cockpit != null) _cockpit.Leave();
        }
    }
}
