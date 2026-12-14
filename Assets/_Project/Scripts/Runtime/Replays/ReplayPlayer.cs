using System;
using System.Collections.Generic;
using GTR.AI;
using GTR.Cameras;
using GTR.Race;
using GTR.Tracks;
using GTR.UI;
using GTR.Vehicles;
using GTR.Weather;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GTR.Replays
{
    /// <summary>
    /// Shows a replay: puts every car where the recording had it, with the time of day and
    /// weather of that moment, under TV-style trackside cameras or onboard views, with a TV
    /// overlay (running order, the car in focus, the race clock). Play, pause, slow motion,
    /// rewind and fast forward, pick the car and the camera, and stop to take photos
    /// (<see cref="PhotoMode"/>).
    ///
    /// Watching the race in progress (from the pause menu or the results) stops the race while
    /// the replay is on: the cars leave physics, the AI, lap timers and race clock stop, and
    /// everything is put back as it was when the replay closes.
    /// </summary>
    public class ReplayPlayer : MonoBehaviour
    {
        public static readonly float[] Speeds = { 0.125f, 0.25f, 0.5f, 1f, 2f, 4f };
        private const int NormalSpeed = 3;
        private const float ScanSpeed = 4f;

        private ReplayData _data;
        private readonly List<VehicleController> _cars = new List<VehicleController>();
        private Camera _camera;
        private TrackInfo _track;
        private WeatherSystem _weather;
        private bool _live;
        private Action _onClose;
        private bool _open;

        // Playback.
        private float _time;
        private int _cursor;
        private int _speed = NormalSpeed;
        private bool _paused;
        private int _scan; // -1 rewinding, 1 fast forward while held
        private int _focus;
        private bool _cut = true;
        private float _lastDelta;
        private ReplayCamera _view;
        private PhotoMode _photo;

        // What the live race had before the replay took over.
        private readonly List<Behaviour> _stopped = new List<Behaviour>();
        private readonly List<GameObject> _hidden = new List<GameObject>();
        private WeatherState _weatherState;
        private float _weatherHour;
        private bool _weatherHeld;
        private Vector3 _cameraPosition;
        private Quaternion _cameraRotation;
        private float _cameraFov, _timeScale;

        // Overlay.
        private Canvas _canvas;
        private RectTransform _overlay, _tower, _bar, _barFill, _menuPanel;
        private Text _tag, _mode, _clock, _place, _name, _car, _speedText, _timeText, _help;
        private Text[,] _rows;
        private MenuList _menu;
        private bool _menuOpen;
        private bool _overlayShown = true;
        private float _blink;
        private string _toast;
        private float _toastTimer;
        private int _openedFrame;
        private bool _saved;

        public bool IsOpen => _open;
        public ReplayData Data => _data;
        public float Time01 => _data != null && _data.Duration > 0f ? (_time - _data.StartTime) / _data.Duration : 0f;
        public float CurrentTime => _time;
        public bool Paused => _paused;
        public int Focus => _focus;
        public ReplayCamera View => _view;
        public PhotoMode Photo => _photo;
        public bool MenuOpen => _menuOpen;

        /// <summary>Opens a replay.</summary>
        /// <param name="cars">The cars to move, in the replay's order (built for a saved replay, the race's own for a live one).</param>
        /// <param name="live">Watching the race in progress: stop it now and put it back on close.</param>
        public static ReplayPlayer Open(ReplayData data, IList<VehicleController> cars, Camera camera, TrackInfo track,
            WeatherSystem weather, bool live, Action onClose)
        {
            var player = new GameObject("Replay").AddComponent<ReplayPlayer>();
            player.Begin(data, cars, camera, track, weather, live, onClose);
            return player;
        }

        private void Begin(ReplayData data, IList<VehicleController> cars, Camera camera, TrackInfo track, WeatherSystem weather, bool live, Action onClose)
        {
            _data = data;
            _camera = camera;
            _track = track;
            _weather = weather;
            _live = live;
            _onClose = onClose;
            _open = true;
            _saved = !string.IsNullOrEmpty(data.FilePath);
            _openedFrame = UnityEngine.Time.frameCount;
            foreach (VehicleController car in cars) _cars.Add(car);

            _timeScale = UnityEngine.Time.timeScale;
            if (_live) GameClock.Stop();
            StopTheRace();
            foreach (VehicleController car in _cars) if (car != null) car.BeginReplay();
            if (_weather != null)
            {
                _weatherState = _weather.Capture();
                _weatherHour = _weather.Hour;
                _weatherHeld = _weather.Held;
                _weather.Held = true;
            }
            if (_camera != null)
            {
                _cameraPosition = _camera.transform.position;
                _cameraRotation = _camera.transform.rotation;
                _cameraFov = _camera.fieldOfView;
            }

            ChaseCamera chase = _camera != null ? _camera.GetComponent<ChaseCamera>() : null;
            _view = new ReplayCamera(_camera, _track,
                chase != null ? chase.BumperOffset : new Vector3(0f, 0.55f, 2.2f),
                chase != null ? chase.HoodOffset : new Vector3(0f, 1.25f, 0.6f));

            _focus = Mathf.Clamp(_data.PlayerIndex, 0, Mathf.Max(0, _cars.Count - 1));
            _time = _data.StartTime;
            BuildOverlay();
            Show(0f);
        }

        /// <summary>Everything that moves the race on by itself: AI, lap timers, the race and session rules, the ghost, the recorder, the chase camera.</summary>
        private void StopTheRace()
        {
            foreach (VehicleController car in _cars)
            {
                if (car == null) continue;
                foreach (AIDriver driver in car.GetComponents<AIDriver>()) Stop(driver);
                foreach (LapTimer laps in car.GetComponents<LapTimer>()) Stop(laps);
            }
            foreach (RaceDirector d in FindObjectsByType<RaceDirector>()) Stop(d);
            foreach (SessionDirector d in FindObjectsByType<SessionDirector>()) Stop(d);
            foreach (ReplayRecorder r in FindObjectsByType<ReplayRecorder>()) Stop(r);
            foreach (ChaseCamera c in FindObjectsByType<ChaseCamera>()) Stop(c);
            foreach (GhostRunner g in FindObjectsByType<GhostRunner>())
            {
                Stop(g);
                if (g.GhostCar != null && g.GhostCar.gameObject.activeSelf)
                {
                    g.GhostCar.gameObject.SetActive(false);
                    _hidden.Add(g.GhostCar.gameObject);
                }
            }
            // Player and AI lap timers outside the cars (the player's lives on the race session).
            foreach (LapTimer laps in FindObjectsByType<LapTimer>()) Stop(laps);
        }

        private void Stop(Behaviour b)
        {
            if (b == null || !b.enabled) return;
            b.enabled = false;
            _stopped.Add(b);
        }

        // ------------------------------------------------------------ playback

        private void Update()
        {
            if (!_open) return;
            if (_photo != null) return;
            float dt = Mathf.Min(UnityEngine.Time.unscaledDeltaTime, 0.1f);

            if (_toastTimer > 0f) _toastTimer -= dt;

            if (_menuOpen)
            {
                _menu.Tick();
                if (!_open || _photo != null) return; // closed, or photo mode opened, from the menu
                if (_menuOpen && UnityEngine.Time.frameCount != _openedFrame && MenuInput.Back) SetMenuOpen(false);
                UnityEngine.Time.timeScale = 0f;
                RefreshOverlay(dt);
                return;
            }

            if (UnityEngine.Time.frameCount != _openedFrame) HandleInput();
            if (!_open || _photo != null || _menuOpen) return;

            float rate = _scan != 0 ? _scan * ScanSpeed : _paused ? 0f : Speeds[_speed];
            float step = dt * rate;
            float before = _time;
            _time = Mathf.Clamp(_time + step, _data.StartTime, _data.EndTime);
            if (_time >= _data.EndTime && rate > 0f && !_paused) _paused = true; // stop at the end
            UnityEngine.Time.timeScale = rate > 0f ? Mathf.Clamp(rate, 0.05f, 4f) : rate < 0f ? 1f : 0f;
            Show(_time - before);
            RefreshOverlay(dt);
        }

        private void LateUpdate()
        {
            if (!_open || _photo != null || _cars.Count == 0) return;
            VehicleController car = _cars[Mathf.Clamp(_focus, 0, _cars.Count - 1)];
            if (car == null) return;
            float dt = Mathf.Abs(_lastDelta);
            if (dt <= 0f && !_cut) return; // paused: the camera holds still
            _view.Follow(car.transform, car.Velocity, Mathf.Max(dt, 1e-4f), _cut);
            _cut = false;
        }

        /// <summary>Puts the cars and the weather where the replay was at <see cref="_time"/>.</summary>
        private void Show(float delta)
        {
            _lastDelta = delta;
            int index = _data.Locate(_time, ref _cursor, out float t);
            if (index < 0) return;
            for (int i = 0; i < _cars.Count && i < _data.Cars.Count; i++)
            {
                VehicleController car = _cars[i];
                if (car == null) continue;
                CarFrame f = _data.CarAt(i, index, t);
                car.ShowReplayPose(f.Position, f.Rotation, f.Velocity, f.SteerLeft, f.SteerRight, f.Drop,
                    f.OmegaFront, f.OmegaRear, f.Rpm, f.Gear, f.Brake / 255f, delta);
            }
            if (_weather != null)
            {
                WorldFrame w = _data.WorldAt(index, t);
                _weather.ShowMoment(w.Hour, w.Cloud, w.Rain, w.Wetness);
            }
            Physics.SyncTransforms();
        }

        private void HandleInput()
        {
            Keyboard k = Keyboard.current;
            Gamepad g = Gamepad.current;

            if ((k != null && (k.escapeKey.wasPressedThisFrame || k.backspaceKey.wasPressedThisFrame))
                || (g != null && (g.buttonEast.wasPressedThisFrame || g.startButton.wasPressedThisFrame)))
            {
                SetMenuOpen(true);
                return;
            }
            if ((k != null && (k.spaceKey.wasPressedThisFrame || k.enterKey.wasPressedThisFrame)) || (g != null && g.buttonSouth.wasPressedThisFrame))
                TogglePause();
            if ((k != null && k.pKey.wasPressedThisFrame) || (g != null && g.buttonNorth.wasPressedThisFrame))
            {
                OpenPhotoMode();
                return;
            }
            if ((k != null && k.hKey.wasPressedThisFrame) || (g != null && g.buttonWest.wasPressedThisFrame))
                SetOverlay(!_overlayShown);
            if (k != null && (k.homeKey.wasPressedThisFrame || k.rKey.wasPressedThisFrame)) Seek(0f);
            if (k != null && k.zKey.wasPressedThisFrame) ChangeSpeed(-1);
            if (k != null && k.xKey.wasPressedThisFrame) ChangeSpeed(1);

            if (MenuInput.Left) SetFocus(-1);
            if (MenuInput.Right) SetFocus(1);
            if (MenuInput.Up) SetCamera(-1);
            if (MenuInput.Down) SetCamera(1);

            bool back = (k != null && k.qKey.isPressed) || (g != null && g.leftTrigger.ReadValue() > 0.5f);
            bool forward = (k != null && k.eKey.isPressed) || (g != null && g.rightTrigger.ReadValue() > 0.5f);
            _scan = back == forward ? 0 : back ? -1 : 1;

            // Click on the time bar to jump.
            if (MenuInput.MouseClicked && _overlayShown && RetroUI.TryGetPointer(_camera, out Vector2 pointer)
                && RectTransformUtility.RectangleContainsScreenPoint(_bar, pointer, _camera)
                && RectTransformUtility.ScreenPointToLocalPointInRectangle(_bar, pointer, _camera, out Vector2 local))
            {
                Rect r = _bar.rect;
                Seek(Mathf.InverseLerp(r.xMin, r.xMax, local.x));
            }
        }

        public void TogglePause()
        {
            if (_paused && _time >= _data.EndTime - 0.01f) Seek(0f);
            _paused = !_paused;
        }

        public void SetPaused(bool paused) => _paused = paused;

        /// <summary>Jumps to a point of the replay, 0 = start, 1 = end.</summary>
        public void Seek(float fraction)
        {
            _time = Mathf.Lerp(_data.StartTime, _data.EndTime, Mathf.Clamp01(fraction));
            _cut = true;
            Show(0f);
        }

        public void ChangeSpeed(int step)
        {
            _speed = Mathf.Clamp(_speed + step, 0, Speeds.Length - 1);
            _paused = false;
        }

        public void SetFocus(int step)
        {
            if (_cars.Count == 0) return;
            // Step through the cars in running order.
            List<int> order = RunningOrder();
            int at = Mathf.Max(0, order.IndexOf(_focus));
            _focus = order[((at + step) % order.Count + order.Count) % order.Count];
            _cut = true;
        }

        /// <summary>Focus on a car by its index in the replay (automated screenshots).</summary>
        public void FocusOn(int index)
        {
            _focus = Mathf.Clamp(index, 0, Mathf.Max(0, _cars.Count - 1));
            _cut = true;
        }

        public void SetCamera(int step)
        {
            _view.Next(step);
            _view.ResetFov();
            _cut = true;
        }

        public void SetCamera(ReplayCamera.Mode mode)
        {
            _view.CurrentMode = mode;
            _view.ResetFov();
            _cut = true;
        }

        private List<int> RunningOrder()
        {
            var order = new List<int>();
            for (int i = 0; i < _cars.Count && i < _data.Cars.Count; i++) order.Add(i);
            int index = _data.Locate(_time, ref _cursor, out _);
            order.Sort((a, b) =>
            {
                int pa = PlaceOf(a, index), pb = PlaceOf(b, index);
                return pa != pb ? pa.CompareTo(pb) : a.CompareTo(b);
            });
            return order;
        }

        private int PlaceOf(int car, int index)
        {
            List<CarFrame> frames = _data.Cars[car].Frames;
            if (frames.Count == 0) return 99;
            int place = frames[Mathf.Clamp(index, 0, frames.Count - 1)].Place;
            return place > 0 ? place : 99;
        }

        // ------------------------------------------------------------ photo mode

        public void OpenPhotoMode()
        {
            if (_photo != null) return;
            _paused = true;
            _scan = 0;
            if (_menuOpen) SetMenuOpen(false);
            _canvas.gameObject.SetActive(false);
            _photo = PhotoMode.Open(_camera, _cars, _focus, _view.CurrentMode == ReplayCamera.Mode.Cockpit && _view.Cockpit.Active, () =>
            {
                _photo = null;
                _canvas.gameObject.SetActive(true);
                _openedFrame = UnityEngine.Time.frameCount;
                _cut = true;
            });
        }

        // ------------------------------------------------------------ menu

        private void SetMenuOpen(bool open)
        {
            _menuOpen = open;
            _menuPanel.gameObject.SetActive(open);
            if (open)
            {
                _scan = 0;
                _menu.Selected = 0;
                _menu.Refresh();
            }
            else
            {
                _openedFrame = UnityEngine.Time.frameCount;
            }
        }

        /// <summary>The replay's menu (automated screenshots).</summary>
        public void ShowMenu(bool open) => SetMenuOpen(open);

        public void SetOverlay(bool shown)
        {
            _overlayShown = shown;
            _overlay.gameObject.SetActive(shown);
        }

        /// <summary>Saves this replay to the replays folder (once; it's the same file after that).</summary>
        public string Save()
        {
            string path = _data.Save();
            _saved = path != null;
            _toast = path != null ? "REPLAY SAVED" : "COULDN'T SAVE THE REPLAY";
            _toastTimer = 2.5f;
            return path;
        }

        // ------------------------------------------------------------ close

        /// <summary>Ends the replay; a live race carries on exactly where it stopped.</summary>
        public void Close()
        {
            if (!_open) return;
            _open = false;
            if (_photo != null) _photo.Close();

            foreach (VehicleController car in _cars) if (car != null) car.EndReplay();
            Physics.SyncTransforms();
            if (_weather != null)
            {
                _weather.SetHour(_weatherHour);
                _weather.Restore(_weatherState);
                _weather.Held = _weatherHeld;
            }
            _view.ResetFov();
            if (_camera != null)
            {
                _camera.transform.SetPositionAndRotation(_cameraPosition, _cameraRotation);
                _camera.fieldOfView = _cameraFov;
            }
            foreach (Behaviour b in _stopped) if (b != null) b.enabled = true;
            foreach (GameObject go in _hidden) if (go != null) go.SetActive(true);
            _stopped.Clear();
            _hidden.Clear();
            if (_live) GameClock.Resume();
            UnityEngine.Time.timeScale = _timeScale;

            Action done = _onClose;
            _onClose = null;
            Destroy(gameObject);
            done?.Invoke();
        }

        private void OnDestroy()
        {
            // The scene is going (exit to menu): don't leave the clock or the game stopped.
            if (_open)
            {
                if (_live) GameClock.Resume();
                UnityEngine.Time.timeScale = 1f;
            }
        }

        // ------------------------------------------------------------ overlay

        private void BuildOverlay()
        {
            _canvas = RetroUI.CreateCanvas(_camera, "Replay", 45);
            _canvas.transform.SetParent(transform, false);
            Transform root = _canvas.transform;
            _overlay = RetroUI.Rect(root, "Overlay", Vector2.zero, Vector2.one);

            // Top right: REPLAY, camera and speed.
            RectTransform tag = RetroUI.Box(_overlay, "Tag", new Vector2(1f, 1f), new Vector2(-8f, -8f), new Vector2(120f, 28f));
            RetroUI.Frame(tag, RetroUI.PanelColor);
            _tag = RetroUI.Label(RetroUI.Rect(tag, "Replay", new Vector2(0f, 0.5f), Vector2.one, new Vector2(6f, 0f), new Vector2(-6f, -1f)),
                "REPLAY", 10, RetroUI.Red, TextAnchor.MiddleLeft);
            _mode = RetroUI.Label(RetroUI.Rect(tag, "Mode", new Vector2(0f, 0.5f), Vector2.one, new Vector2(6f, 0f), new Vector2(-6f, -1f)),
                string.Empty, 8, RetroUI.Ink, TextAnchor.MiddleRight);
            _clock = RetroUI.Label(RetroUI.Rect(tag, "Clock", Vector2.zero, new Vector2(1f, 0.5f), new Vector2(6f, 1f), new Vector2(-6f, 0f)),
                string.Empty, 8, RetroUI.Dim, TextAnchor.MiddleRight);

            // Top left: running order.
            int rows = Mathf.Min(_data.Cars.Count, 8);
            if (rows > 1)
            {
                _tower = RetroUI.Box(_overlay, "Order", new Vector2(0f, 1f), new Vector2(8f, -8f), new Vector2(112f, 14f + rows * 10f));
                RetroUI.Frame(_tower, RetroUI.PanelColor);
                RetroUI.Label(RetroUI.Rect(_tower, "Heading", new Vector2(0f, 1f), Vector2.one, new Vector2(6f, -12f), new Vector2(-6f, -2f)),
                    _data.Title ?? "RACE", 8, RetroUI.Accent, TextAnchor.MiddleLeft);
                _rows = new Text[rows, 2];
                for (int i = 0; i < rows; i++)
                {
                    RectTransform row = RetroUI.Rect(_tower, $"Row{i}", new Vector2(0f, 1f), Vector2.one,
                        new Vector2(6f, -22f - i * 10f), new Vector2(-6f, -12f - i * 10f));
                    _rows[i, 0] = RetroUI.Label(RetroUI.Rect(row, "Pos", Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(12f, 0f)),
                        string.Empty, 8, RetroUI.Ink, TextAnchor.MiddleRight);
                    _rows[i, 1] = RetroUI.Label(RetroUI.Rect(row, "Name", Vector2.zero, Vector2.one, new Vector2(16f, 0f), Vector2.zero),
                        string.Empty, 8, RetroUI.Ink, TextAnchor.MiddleLeft);
                }
            }

            // Bottom left: the car in focus.
            RectTransform caption = RetroUI.Box(_overlay, "Caption", new Vector2(0f, 0f), new Vector2(8f, 30f), new Vector2(190f, 30f));
            RetroUI.Frame(caption, RetroUI.PanelColor);
            RectTransform placeBox = RetroUI.Rect(caption, "PlaceBox", Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(30f, 0f));
            RetroUI.Panel(placeBox, new Color(RetroUI.Accent.r, RetroUI.Accent.g, RetroUI.Accent.b, 0.9f));
            _place = RetroUI.Label(RetroUI.Rect(placeBox, "Place", Vector2.zero, Vector2.one), string.Empty, 14, new Color(0.05f, 0.05f, 0.08f), TextAnchor.MiddleCenter, false);
            _name = RetroUI.Label(RetroUI.Rect(caption, "Name", new Vector2(0f, 0.5f), Vector2.one, new Vector2(36f, 0f), new Vector2(-6f, -1f)),
                string.Empty, 10, RetroUI.Ink, TextAnchor.MiddleLeft);
            _car = RetroUI.Label(RetroUI.Rect(caption, "Car", Vector2.zero, new Vector2(1f, 0.5f), new Vector2(36f, 1f), new Vector2(-6f, 0f)),
                string.Empty, 8, RetroUI.Dim, TextAnchor.MiddleLeft);
            _speedText = RetroUI.Label(RetroUI.Rect(caption, "Speed", new Vector2(0f, 0.5f), Vector2.one, new Vector2(36f, 0f), new Vector2(-6f, -1f)),
                string.Empty, 9, RetroUI.Accent, TextAnchor.MiddleRight);

            // Bottom: time bar.
            _bar = RetroUI.Box(_overlay, "Bar", new Vector2(0.5f, 0f), new Vector2(0f, 18f), new Vector2(380f, 6f));
            _bar.pivot = new Vector2(0.5f, 0f);
            RetroUI.Panel(_bar, new Color(0f, 0f, 0f, 0.6f));
            _barFill = RetroUI.Rect(_bar, "Fill", Vector2.zero, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -1f));
            RetroUI.Panel(_barFill, RetroUI.Accent);
            _timeText = RetroUI.Label(RetroUI.Box(_overlay, "Time", new Vector2(1f, 0f), new Vector2(-8f, 30f), new Vector2(120f, 10f)),
                string.Empty, 8, RetroUI.Ink, TextAnchor.LowerRight);
            _help = RetroUI.Label(RetroUI.Box(_overlay, "Help", new Vector2(0.5f, 0f), new Vector2(0f, 4f), new Vector2(420f, 10f)),
                "SPACE pause   < > car   ^ v camera   Q E rewind, fast   Z X speed   P photo   H hide   ESC menu",
                7, RetroUI.Dim, TextAnchor.LowerCenter);
            _help.rectTransform.pivot = new Vector2(0.5f, 0f);

            // The replay's menu.
            _menuPanel = RetroUI.Box(root, "Menu", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(200f, 150f));
            _menuPanel.pivot = new Vector2(0.5f, 0.5f);
            RetroUI.Frame(_menuPanel, new Color(0.04f, 0.06f, 0.12f, 0.92f));
            RetroUI.Label(RetroUI.Rect(_menuPanel, "Title", new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -20f), new Vector2(0f, -4f)),
                "REPLAY", 14, RetroUI.Accent, TextAnchor.MiddleCenter);
            RectTransform list = RetroUI.Rect(_menuPanel, "List", Vector2.zero, Vector2.one, new Vector2(14f, 6f), new Vector2(-8f, -26f));
            _menu = new MenuList(list, _camera, 10, 12f)
                .AddAction("Resume", () => { SetMenuOpen(false); _paused = false; })
                .AddAction("Restart replay", () => { SetMenuOpen(false); Seek(0f); _paused = false; })
                .AddOption("Camera", () => _view.Name, d => SetCamera(d))
                .AddOption("Car", () => FocusName(), d => SetFocus(d))
                .AddOption("Speed", () => SpeedName(Speeds[_speed]), d => ChangeSpeed(d))
                .AddOption("Overlay", () => _overlayShown ? "On" : "Off", _ => SetOverlay(!_overlayShown))
                .AddAction("Photo mode", OpenPhotoMode)
                .AddDynamicAction(() => _saved ? "Replay saved" : "Save replay", () => Save(), null, () => !_saved)
                .AddAction(_live ? "Back" : "Exit replay", Close);
            _menuPanel.gameObject.SetActive(false);
        }

        private string FocusName()
        {
            if (_data.Cars.Count == 0) return "-";
            ReplayCar car = _data.Cars[Mathf.Clamp(_focus, 0, _data.Cars.Count - 1)];
            return car.IsPlayer ? "YOU" : car.Name;
        }

        private static string SpeedName(float speed) => speed >= 1f ? $"x{speed:0}" : speed >= 0.25f ? $"x{speed:0.##}" : "x1/8";

        private void RefreshOverlay(float dt)
        {
            if (_data.Count == 0) return;
            _blink += dt;
            int index = _data.Locate(_time, ref _cursor, out float t);
            WorldFrame world = _data.WorldAt(index, t);

            bool atEnd = _time >= _data.EndTime - 0.01f;
            _tag.text = _toastTimer > 0f && _toast != null ? _toast : "REPLAY";
            _tag.color = _toastTimer > 0f ? RetroUI.Accent : RetroUI.Red;
            _tag.enabled = _toastTimer > 0f || _paused || Mathf.Repeat(_blink, 1f) < 0.7f;
            string state = _menuOpen || _paused ? (atEnd ? "END" : "PAUSED")
                : _scan < 0 ? $"<< x{ScanSpeed:0}" : _scan > 0 ? $">> x{ScanSpeed:0}"
                : SpeedName(Speeds[_speed]);
            _mode.text = $"{_view.Name}  {state}";
            switch (_data.Clock)
            {
                case ReplayClock.Race: _clock.text = $"RACE {LapTimer.Format(Mathf.Max(0f, world.Clock))}"; break;
                case ReplayClock.TimeLeft: _clock.text = $"LEFT {SessionDirector.ClockText(Mathf.Max(0f, world.Clock))}"; break;
                default: _clock.text = world.Clock > 0f ? $"LAP {LapTimer.Format(world.Clock)}" : string.Empty; break;
            }

            // Running order.
            if (_rows != null)
            {
                List<int> order = RunningOrder();
                int rows = _rows.GetLength(0);
                int mine = order.IndexOf(_focus);
                for (int r = 0; r < rows; r++)
                {
                    int slot = r == rows - 1 && mine >= rows ? mine : r;
                    if (slot >= order.Count) { _rows[r, 0].text = _rows[r, 1].text = string.Empty; continue; }
                    int car = order[slot];
                    ReplayCar rc = _data.Cars[car];
                    int place = PlaceOf(car, index);
                    _rows[r, 0].text = place < 99 ? place.ToString() : "-";
                    _rows[r, 1].text = rc.IsPlayer ? "YOU" : rc.Name;
                    Color color = car == _focus ? RetroUI.Accent : rc.IsPlayer ? Color.Lerp(RetroUI.Ink, RetroUI.Accent, 0.4f) : RetroUI.Ink;
                    _rows[r, 0].color = _rows[r, 1].color = color;
                }
            }

            // The car in focus.
            if (_focus < _data.Cars.Count)
            {
                ReplayCar rc = _data.Cars[_focus];
                CarFrame f = _data.CarAt(_focus, index, t);
                VehicleController vc = _focus < _cars.Count ? _cars[_focus] : null;
                _place.text = f.Place > 0 && _data.Cars.Count > 1 ? f.Place.ToString() : "-";
                _name.text = rc.IsPlayer ? "YOU" : rc.Name;
                string lap = _data.TotalLaps > 0 ? $"LAP {Mathf.Clamp(f.Lap + 1, 1, _data.TotalLaps)}/{_data.TotalLaps}" : f.Lap > 0 ? $"LAP {f.Lap + 1}" : string.Empty;
                string carName = vc != null && vc.Spec != null ? vc.Spec.DisplayName : rc.CarId;
                _car.text = string.IsNullOrEmpty(lap) ? carName : $"{carName}  ·  {lap}";
                float speed = vc != null ? Mathf.Abs(Vector3.Dot(f.Velocity, f.Rotation * Vector3.forward)) * 3.6f : f.Velocity.magnitude * 3.6f;
                _speedText.text = $"{Mathf.RoundToInt(speed)} km/h";
            }

            float played = _time - _data.StartTime;
            _barFill.anchorMax = new Vector2(Mathf.Clamp01(Time01), 1f);
            _timeText.text = $"{Clock(played)} / {Clock(_data.Duration)}";
        }

        private static string Clock(float seconds)
        {
            int s = Mathf.Max(0, Mathf.FloorToInt(seconds));
            return $"{s / 60}:{s % 60:00}";
        }
    }
}
