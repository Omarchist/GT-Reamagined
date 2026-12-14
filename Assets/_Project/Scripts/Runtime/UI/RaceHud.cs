using System.Collections.Generic;
using GTR.Cameras;
using GTR.Race;
using GTR.Tracks;
using GTR.Vehicles;
using GTR.Weather;
using UnityEngine;
using UnityEngine.UI;

namespace GTR.UI
{
    /// <summary>
    /// In-race display, drawn with <see cref="RetroArt"/> graphics: a rev counter dial with the
    /// speed and gear beside it, a lap panel with a chequered-flag header, a position badge, a
    /// mini-map with every car on it, dashboard-style assist lamps, start lights for the countdown,
    /// the clock and weather as icons, and a timing tower in practice and qualifying.
    /// Built in code and drawn through the retro camera so it shares the game's pixels.
    /// </summary>
    public class RaceHud : MonoBehaviour
    {
        private const int DialSize = 64;
        private const int MapSize = 56;
        private static readonly Color LampOff = new Color(0.10f, 0.12f, 0.16f, 0.9f);
        private static readonly Color HeaderInk = new Color(0.07f, 0.06f, 0.03f);

        private VehicleController _car;
        private LapTimer _laps;
        private Canvas _canvas;

        private Text _speed, _gear, _lap, _time, _last, _best, _message;
        private RectTransform _cluster, _compact, _needle, _banner, _lights;
        private Image _shiftLamp;
        private Image[] _lightLamps;
        private Text _compactSpeed, _compactGear;
        private ChaseCamera _chase;
        private bool _inCar, _layoutSet;
        private Lamp _abs, _tcs, _esc;
        private Text _box;
        private float _needleFraction;
        private float _messageTimer;
        private string _messageText;
        private int _lastLapCount;

        private RaceDirector _race;
        private Text _position, _suffix, _positionOf, _raceTime;
        private SessionDirector _session;
        private Text[,] _tower;
        private Image[] _towerMarks;
        private float _towerTimer;
        private WeatherSystem _weather;
        private Text _conditions;
        private Image _skyIcon, _weatherIcon;
        private float _conditionsTimer;

        private RectTransform _map;
        private float _mapScale;
        private Vector2 _mapOffset;
        private readonly List<(Transform car, RectTransform dot)> _dots = new List<(Transform, RectTransform)>();

        private Text _mode;

        private class Lamp
        {
            public Image Body;
            public Text Label;
        }

        public Canvas Canvas => _canvas;

        public void Build(Camera camera, VehicleController car, LapTimer laps, string trackName)
        {
            _car = car;
            _laps = laps;
            _canvas = RetroUI.CreateCanvas(camera, "Race HUD", 10);
            _canvas.transform.SetParent(transform, false);
            Transform root = _canvas.transform;

            BuildCluster(root, car.Spec);
            BuildCompact(root);
            BuildLamps(root, car);
            BuildTimes(root);
            BuildInfo(root, car, trackName);
            BuildMap(root);
            BuildMessage(root);
        }

        // ------------------------------------------------------------ building

        /// <summary>Bottom right: the rev counter, speed, gear and a shift light.</summary>
        private void BuildCluster(Transform root, CarSpec spec)
        {
            _cluster = RetroUI.Box(root, "Cluster", new Vector2(1f, 0f), new Vector2(-8f, 8f), new Vector2(152f, 72f));
            RetroUI.Frame(_cluster, RetroUI.PanelColor);

            RectTransform dial = RetroUI.Box(_cluster, "Dial", new Vector2(0f, 0f), new Vector2(4f, 4f), new Vector2(DialSize, DialSize));
            RetroUI.SpriteImage(dial, RetroArt.Dial(spec.redlineRpm, DialSize), Color.white);
            _needle = RetroUI.Box(dial, "Needle", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(2f, DialSize * 0.5f - 7f));
            _needle.pivot = new Vector2(0.5f, 0f);
            _needle.anchoredPosition = Vector2.zero;
            RetroUI.Panel(_needle, new Color(1f, 0.42f, 0.12f));
            RectTransform hub = RetroUI.Box(dial, "Hub", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(9f, 9f));
            RetroUI.SpriteImage(hub, RetroArt.Circle, new Color(0.30f, 0.32f, 0.38f));
            RetroUI.Label(RetroUI.Box(dial, "Rpm", new Vector2(0.5f, 0f), new Vector2(0f, 6f), new Vector2(30f, 8f)),
                "x1000", 6, RetroUI.Dim, TextAnchor.MiddleCenter, false);
            SetNeedle(0f);

            RectTransform lamp = RetroUI.Box(_cluster, "Shift", new Vector2(1f, 1f), new Vector2(-8f, -6f), new Vector2(9f, 9f));
            _shiftLamp = RetroUI.SpriteImage(lamp, RetroArt.Circle, LampOff);
            RetroUI.Label(RetroUI.Box(_cluster, "Shift Label", new Vector2(1f, 1f), new Vector2(-19f, -6f), new Vector2(30f, 9f)),
                "SHIFT", 6, RetroUI.Dim, TextAnchor.MiddleRight, false);

            _speed = RetroUI.Label(RetroUI.Box(_cluster, "Speed", new Vector2(1f, 0f), new Vector2(-32f, 15f), new Vector2(54f, 32f)),
                "0", 26, RetroUI.Ink, TextAnchor.LowerRight);
            RetroUI.Label(RetroUI.Box(_cluster, "Unit", new Vector2(1f, 0f), new Vector2(-32f, 5f), new Vector2(40f, 10f)),
                "km/h", 7, RetroUI.Dim, TextAnchor.LowerRight);

            RectTransform gearBox = RetroUI.Box(_cluster, "GearBox", new Vector2(1f, 0f), new Vector2(-6f, 6f), new Vector2(22f, 30f));
            RetroUI.Frame(gearBox, new Color(0f, 0f, 0f, 0.75f));
            _gear = RetroUI.Label(RetroUI.Rect(gearBox, "Gear", Vector2.zero, Vector2.one), "1", 22, RetroUI.Accent, TextAnchor.MiddleCenter);
            RetroUI.Label(RetroUI.Box(_cluster, "Gear Label", new Vector2(1f, 0f), new Vector2(-6f, 37f), new Vector2(22f, 8f)),
                "GEAR", 6, RetroUI.Dim, TextAnchor.MiddleCenter, false);
        }

        /// <summary>In-car view: the dials on the dash show the revs, so just speed and gear, top right.</summary>
        private void BuildCompact(Transform root)
        {
            _compact = RetroUI.Box(root, "Compact Cluster", new Vector2(1f, 1f), new Vector2(-8f, -68f), new Vector2(84f, 24f));
            RetroUI.Frame(_compact, RetroUI.PanelColor);
            _compactSpeed = RetroUI.Label(RetroUI.Rect(_compact, "Speed", Vector2.zero, new Vector2(0f, 1f), new Vector2(2f, 1f), new Vector2(42f, 0f)),
                "0", 16, RetroUI.Ink, TextAnchor.MiddleRight);
            RetroUI.Label(RetroUI.Rect(_compact, "Unit", Vector2.zero, new Vector2(0f, 1f), new Vector2(45f, 3f), new Vector2(64f, 0f)),
                "km/h", 7, RetroUI.Dim, TextAnchor.LowerLeft);
            RectTransform compactGear = RetroUI.Rect(_compact, "GearBox", new Vector2(1f, 0f), Vector2.one, new Vector2(-19f, 3f), new Vector2(-3f, -3f));
            RetroUI.Panel(compactGear, new Color(0f, 0f, 0f, 0.6f));
            _compactGear = RetroUI.Label(RetroUI.Rect(compactGear, "Gear", Vector2.zero, Vector2.one), "1", 14, RetroUI.Accent, TextAnchor.MiddleCenter);
            _compact.gameObject.SetActive(false);
        }

        /// <summary>Bottom left: gearbox, then ABS / TCS / ESC lamps that light amber when they act.</summary>
        private void BuildLamps(Transform root, VehicleController car)
        {
            RectTransform aids = RetroUI.Box(root, "Assists", new Vector2(0f, 0f), new Vector2(8f, 8f), new Vector2(130f, 12f));
            RectTransform box = RetroUI.Box(aids, "Gearbox", new Vector2(0f, 0f), Vector2.zero, new Vector2(30f, 12f));
            RetroUI.Pill(box, LampOff);
            RetroUI.Icon(box, RetroIcon.Gearbox, new Vector2(0f, 0.5f), new Vector2(3f, 0f), RetroUI.Dim).rectTransform.pivot = new Vector2(0f, 0.5f);
            _box = RetroUI.Label(RetroUI.Rect(box, "Label", Vector2.zero, Vector2.one, new Vector2(12f, 0f), new Vector2(-2f, 0f)),
                car.Assists.automaticGearbox ? "AT" : "MT", 7, RetroUI.Ink, TextAnchor.MiddleCenter, false);
            _abs = MakeLamp(aids, 0, "ABS");
            _tcs = MakeLamp(aids, 1, "TCS");
            _esc = MakeLamp(aids, 2, "ESC");
        }

        private static Lamp MakeLamp(RectTransform parent, int index, string text)
        {
            RectTransform rect = RetroUI.Box(parent, text, new Vector2(0f, 0f), new Vector2(33f + index * 30f, 0f), new Vector2(28f, 12f));
            var lamp = new Lamp { Body = RetroUI.Pill(rect, LampOff) };
            lamp.Label = RetroUI.Label(RetroUI.Rect(rect, "Label", Vector2.zero, Vector2.one), text, 7, RetroUI.Dim, TextAnchor.MiddleCenter, false);
            return lamp;
        }

        /// <summary>Top left: a gold lap header with a chequered flag, then the lap times.</summary>
        private void BuildTimes(Transform root)
        {
            RectTransform times = RetroUI.Box(root, "Times", new Vector2(0f, 1f), new Vector2(8f, -8f), new Vector2(120f, 56f));
            RetroUI.Frame(times, RetroUI.PanelColor);
            RectTransform header = RetroUI.Rect(times, "Header", new Vector2(0f, 1f), Vector2.one, new Vector2(2f, -15f), new Vector2(-2f, -2f));
            RetroUI.SpriteImage(header, RetroArt.Gradient, RetroUI.Accent);
            RetroUI.Icon(header, RetroIcon.Flag, new Vector2(0f, 0.5f), new Vector2(3f, 0f), Color.white).rectTransform.pivot = new Vector2(0f, 0.5f);
            _lap = RetroUI.Label(RetroUI.Rect(header, "Lap", Vector2.zero, Vector2.one, new Vector2(19f, 0f), new Vector2(-4f, 0f)),
                string.Empty, 10, HeaderInk, TextAnchor.MiddleLeft, false);

            RetroUI.Icon(times, RetroIcon.Stopwatch, new Vector2(0f, 1f), new Vector2(4f, -16f), RetroUI.Ink);
            _time = TimeRow(times, -16f, 12f, 11, RetroUI.Ink, 20f);
            _last = TimeRow(times, -29f, 11f, 9, RetroUI.Dim, 6f);
            _best = TimeRow(times, -41f, 11f, 9, RetroUI.Dim, 6f);
        }

        private static Text TimeRow(RectTransform parent, float top, float height, int size, Color color, float left)
        {
            RectTransform rect = RetroUI.Rect(parent, $"Row{top}", new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(left, top - height), new Vector2(-6f, top));
            return RetroUI.Label(rect, string.Empty, size, color, TextAnchor.MiddleLeft);
        }

        /// <summary>Top right: car and track names with their icons.</summary>
        private void BuildInfo(Transform root, VehicleController car, string trackName)
        {
            RectTransform info = RetroUI.Box(root, "Info", new Vector2(1f, 1f), new Vector2(-8f, -8f), new Vector2(170f, 28f));
            RetroUI.Frame(info, RetroUI.PanelColor);
            RetroUI.Icon(info, RetroIcon.Car, new Vector2(0f, 1f), new Vector2(5f, -4f), RetroUI.Ink);
            RetroUI.Icon(info, RetroIcon.Road, new Vector2(0f, 0f), new Vector2(6f, 2f), RetroUI.Accent);
            RectTransform text = RetroUI.Rect(info, "Text", Vector2.zero, Vector2.one, new Vector2(22f, 2f), new Vector2(-6f, -3f));
            RetroUI.Label(RetroUI.Rect(text, "Car", new Vector2(0f, 0.5f), Vector2.one), car.Spec.DisplayName, 9, RetroUI.Ink, TextAnchor.UpperRight);
            RetroUI.Label(RetroUI.Rect(text, "Track", Vector2.zero, new Vector2(1f, 0.5f)), trackName, 9, RetroUI.Accent, TextAnchor.UpperRight);
        }

        /// <summary>Bottom left, above the lamps: the track from above with a dot for every car.</summary>
        private void BuildMap(Transform root)
        {
            TrackInfo track = FindAnyObjectByType<TrackInfo>();
            if (track == null || track.Centreline == null || track.Centreline.Length < 8) return;
            Vector2[] outline = RetroArt.Normalise(track.Centreline, out _mapScale, out _mapOffset);
            if (outline == null) return;

            RectTransform box = RetroUI.Box(root, "Map", new Vector2(0f, 0f), new Vector2(8f, 23f), new Vector2(MapSize + 6f, MapSize + 6f));
            RetroUI.Frame(box, new Color(0.04f, 0.06f, 0.12f, 0.6f));
            _map = RetroUI.Rect(box, "Track", Vector2.zero, Vector2.one, new Vector2(3f, 3f), new Vector2(-3f, -3f));
            var image = _map.gameObject.AddComponent<RawImage>();
            image.texture = RetroArt.TrackMap(outline, MapSize, null, false);
            image.material = RetroUI.OnTopMaterial;
            image.raycastTarget = false;
            AddDot(_car != null ? _car.transform : null, true);
        }

        private void AddDot(Transform car, bool player)
        {
            if (_map == null || car == null) return;
            foreach (var d in _dots) if (d.car == car) return;
            float size = player ? 6f : 5f;
            RectTransform dot = RetroUI.Box(_map, player ? "You" : "Car", Vector2.zero, Vector2.zero, new Vector2(size, size));
            dot.pivot = new Vector2(0.5f, 0.5f);
            RetroUI.SpriteImage(dot, RetroArt.Circle, player ? RetroUI.Accent : new Color(0.55f, 0.75f, 1f));
            _dots.Add((car, dot));
            // The player's dot is drawn last, on top of the others.
            foreach (var d in _dots) if (d.car == (_car != null ? _car.transform : null)) d.dot.SetAsLastSibling();
        }

        /// <summary>Centre: a banner for messages and, during the countdown, a gantry of start lights.</summary>
        private void BuildMessage(Transform root)
        {
            _banner = RetroUI.Box(root, "Banner", new Vector2(0.5f, 0.72f), Vector2.zero, new Vector2(300f, 22f));
            _banner.pivot = new Vector2(0.5f, 0.5f);
            RetroUI.SpriteImage(_banner, RetroArt.Band, new Color(0.01f, 0.02f, 0.06f, 0.8f));
            RetroUI.SpriteImage(RetroUI.Rect(_banner, "Top", new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -1f), Vector2.zero), RetroArt.Band, RetroUI.Accent);
            RetroUI.SpriteImage(RetroUI.Rect(_banner, "Bottom", Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 1f)), RetroArt.Band, RetroUI.Accent);
            _message = RetroUI.Label(RetroUI.Rect(_banner, "Message", Vector2.zero, Vector2.one), string.Empty, 14, RetroUI.Accent, TextAnchor.MiddleCenter);
            _banner.gameObject.SetActive(false);

            _lights = RetroUI.Box(root, "Start Lights", new Vector2(0.5f, 0.72f), new Vector2(0f, 26f), new Vector2(64f, 22f));
            _lights.pivot = new Vector2(0.5f, 0.5f);
            RetroUI.Frame(_lights, new Color(0.02f, 0.02f, 0.03f, 0.92f));
            _lightLamps = new Image[3];
            for (int i = 0; i < 3; i++)
            {
                RectTransform lamp = RetroUI.Box(_lights, $"Lamp{i}", new Vector2(0.5f, 0.5f), new Vector2((i - 1) * 18f, 0f), new Vector2(14f, 14f));
                lamp.pivot = new Vector2(0.5f, 0.5f);
                _lightLamps[i] = RetroUI.SpriteImage(lamp, RetroArt.Circle, LampOff);
            }
            _lights.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------ modes

        /// <summary>Follows the driving camera, so the in-car view gets the compact speed readout.</summary>
        public void Follow(ChaseCamera chase)
        {
            _chase = chase;
            ApplyLayout();
        }

        /// <summary>True while the in-car view's compact readout is shown.</summary>
        public bool CompactCluster => _inCar;

        private void ApplyLayout()
        {
            bool inCar = _chase != null && _chase.isActiveAndEnabled && _chase.CurrentMode == ChaseCamera.Mode.Cockpit;
            if (inCar == _inCar && _layoutSet) return;
            _inCar = inCar;
            _layoutSet = true;
            if (_cluster != null) _cluster.gameObject.SetActive(!inCar);
            if (_compact != null) _compact.gameObject.SetActive(inCar);
        }

        /// <summary>Adds the position badge for a quick race, and the other cars to the map.</summary>
        public void SetRace(RaceDirector race)
        {
            _race = race;
            PositionBoard();
            foreach (RaceEntrant e in race.Entrants)
                if (e.Car != null) AddDot(e.Car.transform, e.IsPlayer);
        }

        /// <summary>
        /// Practice or qualifying: the position badge shows the place by best lap and the session
        /// clock, and a timing tower down the left lists everyone's best lap.
        /// </summary>
        public void SetSession(SessionDirector session)
        {
            _session = session;
            PositionBoard();
            foreach (RaceEntrant e in session.Entrants)
                if (e.Car != null) AddDot(e.Car.transform, e.IsPlayer);

            int rows = Mathf.Min(session.Entrants.Count, 8);
            // The map takes the bottom left, so the tower keeps to the space above it.
            if (_map != null) rows = Mathf.Min(rows, 7);
            RectTransform tower = RetroUI.Box(_canvas.transform, "Timing", new Vector2(0f, 1f), new Vector2(8f, -68f), new Vector2(120f, 16f + rows * 10f));
            RetroUI.Frame(tower, RetroUI.PanelColor);
            RectTransform header = RetroUI.Rect(tower, "Header", new Vector2(0f, 1f), Vector2.one, new Vector2(2f, -13f), new Vector2(-2f, -2f));
            RetroUI.SpriteImage(header, RetroArt.Fade, new Color(1f, 1f, 1f, 0.12f));
            RetroUI.Icon(header, RetroIcon.Stopwatch, new Vector2(0f, 0.5f), new Vector2(2f, 0f), RetroUI.Accent).rectTransform.pivot = new Vector2(0f, 0.5f);
            RetroUI.Label(RetroUI.Rect(header, "Heading", Vector2.zero, Vector2.one, new Vector2(18f, 0f), Vector2.zero),
                "BEST LAPS", 8, RetroUI.Accent, TextAnchor.MiddleLeft);
            _tower = new Text[rows, 3];
            _towerMarks = new Image[rows];
            for (int i = 0; i < rows; i++)
            {
                RectTransform row = RetroUI.Rect(tower, $"Row{i}", new Vector2(0f, 1f), Vector2.one,
                    new Vector2(3f, -24f - i * 10f), new Vector2(-3f, -14f - i * 10f));
                _towerMarks[i] = RetroUI.SpriteImage(RetroUI.Rect(row, "Mark", Vector2.zero, Vector2.one), RetroArt.Fade, new Color(1f, 1f, 1f, i % 2 == 1 ? 0.05f : 0f));
                _tower[i, 0] = RetroUI.Label(RetroUI.Rect(row, "Pos", Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(14f, 0f)),
                    string.Empty, 8, RetroUI.Ink, TextAnchor.MiddleRight);
                _tower[i, 1] = RetroUI.Label(RetroUI.Rect(row, "Name", Vector2.zero, Vector2.one, new Vector2(19f, 0f), new Vector2(-44f, 0f)),
                    string.Empty, 8, RetroUI.Ink, TextAnchor.MiddleLeft);
                _tower[i, 2] = RetroUI.Label(RetroUI.Rect(row, "Time", new Vector2(1f, 0f), Vector2.one, new Vector2(-44f, 0f), new Vector2(-3f, 0f)),
                    string.Empty, 8, RetroUI.Ink, TextAnchor.MiddleRight);
            }
        }

        /// <summary>The place in big gold figures with its ending (1ST, 2ND...), out of how many, and the race clock.</summary>
        private void PositionBoard()
        {
            if (_position != null) return;
            // Just right of the lap times, clear of the car/track box in the top right corner.
            RectTransform board = RetroUI.Box(_canvas.transform, "Position", new Vector2(0f, 1f), new Vector2(134f, -8f), new Vector2(84f, 44f));
            RetroUI.Frame(board, RetroUI.PanelColor);
            RetroUI.Icon(board, RetroIcon.Helmet, new Vector2(0f, 1f), new Vector2(4f, -4f), RetroUI.Red);
            _position = RetroUI.Label(RetroUI.Rect(board, "Pos", new Vector2(0f, 0.3f), new Vector2(0.6f, 1f), new Vector2(16f, 0f), new Vector2(0f, 2f)),
                "1", 26, RetroUI.Accent, TextAnchor.MiddleRight);
            _suffix = RetroUI.Label(RetroUI.Rect(board, "Suffix", new Vector2(0.6f, 0.64f), new Vector2(1f, 1f), new Vector2(1f, 0f), new Vector2(-2f, -4f)),
                "ST", 9, RetroUI.Accent, TextAnchor.LowerLeft);
            _positionOf = RetroUI.Label(RetroUI.Rect(board, "Of", new Vector2(0.6f, 0.3f), new Vector2(1f, 0.64f), new Vector2(1f, 0f), new Vector2(-2f, 0f)),
                "/ 1", 9, RetroUI.Ink, TextAnchor.UpperLeft);
            RectTransform clock = RetroUI.Rect(board, "Clock", Vector2.zero, new Vector2(1f, 0.3f), new Vector2(3f, 2f), new Vector2(-3f, 0f));
            RetroUI.Panel(clock, new Color(0f, 0f, 0f, 0.35f));
            _raceTime = RetroUI.Label(RetroUI.Rect(clock, "Time", Vector2.zero, Vector2.one), string.Empty, 8, RetroUI.Dim, TextAnchor.MiddleCenter);
        }

        private static string Suffix(int n)
        {
            if (n % 100 >= 11 && n % 100 <= 13) return "TH";
            switch (n % 10)
            {
                case 1: return "ST";
                case 2: return "ND";
                case 3: return "RD";
                default: return "TH";
            }
        }

        /// <summary>Small label under the car and track names, e.g. "TIME TRIAL".</summary>
        public void SetMode(string mode)
        {
            if (_mode == null) _mode = SmallLabel("Mode", -55f, RetroUI.Accent, -8f);
            _mode.text = mode;
        }

        /// <summary>Clock and weather under the car and track names, as icons and e.g. "18:42  LIGHT RAIN".</summary>
        public void SetConditions(WeatherSystem weather)
        {
            _weather = weather;
            if (_conditions == null)
            {
                _conditions = SmallLabel("Conditions", -40f, RetroUI.Ink, -42f);
                _skyIcon = RetroUI.Icon(_canvas.transform, RetroIcon.Sun, new Vector2(1f, 1f), new Vector2(-8f, -38f), Color.white);
                _weatherIcon = RetroUI.Icon(_canvas.transform, RetroIcon.Cloud, new Vector2(1f, 1f), new Vector2(-24f, -38f), Color.white);
            }
            UpdateConditions();
        }

        private void UpdateConditions()
        {
            if (_conditions == null) return;
            _conditions.text = _weather != null ? _weather.Status : string.Empty;
            if (_weather == null)
            {
                _skyIcon.enabled = _weatherIcon.enabled = false;
                return;
            }
            RetroIcon sky = RetroArt.TimeIcon(_weather.Hour);
            RetroUI.SetIcon(_skyIcon, sky);
            _skyIcon.color = RetroArt.TimeColor(sky);
            WeatherKind kind = _weather.Current;
            RetroUI.SetIcon(_weatherIcon, RetroArt.WeatherIcon(kind));
            _weatherIcon.color = RetroArt.WeatherColor(kind);
            float right = _weatherIcon.enabled ? -40f : -24f;
            _conditions.rectTransform.anchoredPosition = new Vector2(right, _conditions.rectTransform.anchoredPosition.y);
        }

        private Text SmallLabel(string name, float y, Color color, float x)
        {
            Text label = RetroUI.Label(RetroUI.Box(_canvas.transform, name, new Vector2(1f, 1f), new Vector2(x, y), new Vector2(170f, 10f)),
                string.Empty, 8, color, TextAnchor.UpperRight);
            label.rectTransform.pivot = new Vector2(1f, 1f);
            label.rectTransform.anchoredPosition = new Vector2(x, y);
            return label;
        }

        /// <summary>Shows or hides the whole HUD (hidden behind the results board).</summary>
        public void SetVisible(bool visible)
        {
            if (_canvas != null) _canvas.enabled = visible;
        }

        public void ShowMessage(string text, float seconds = 2.5f)
        {
            if (_message == null) return;
            _messageText = text;
            _message.text = text;
            _messageTimer = seconds;
            _banner.gameObject.SetActive(true);
            UpdateLights();
        }

        /// <summary>"3", "2", "1" light one, two, three red lamps; "GO!" turns them all green.</summary>
        private void UpdateLights()
        {
            int red = _messageText == "3" ? 1 : _messageText == "2" ? 2 : _messageText == "1" ? 3 : 0;
            bool go = _messageText == "GO!";
            bool shown = _messageTimer > 0f && (red > 0 || go);
            _lights.gameObject.SetActive(shown);
            if (!shown) return;
            for (int i = 0; i < _lightLamps.Length; i++)
                _lightLamps[i].color = go ? RetroUI.Green : i < red ? RetroUI.Red : LampOff;
        }

        // ------------------------------------------------------------ every frame

        private void SetNeedle(float fraction)
        {
            if (_needle == null) return;
            _needle.localRotation = Quaternion.Euler(0f, 0f, RetroArt.DialAngle(fraction) - 90f);
        }

        private void Update()
        {
            if (_car == null) return;

            ApplyLayout();
            string speed = Mathf.RoundToInt(Mathf.Abs(_car.SpeedKmh)).ToString();
            _speed.text = speed;
            _gear.text = _car.GearLabel;
            if (_inCar)
            {
                _compactSpeed.text = speed;
                _compactGear.text = _car.GearLabel;
            }

            CarSpec spec = _car.Spec;
            float max = RetroArt.DialMax(spec.redlineRpm);
            float target = Mathf.Clamp01(_car.EngineRpm / max);
            _needleFraction = Mathf.Lerp(_needleFraction, target, 1f - Mathf.Exp(-25f * Time.unscaledDeltaTime));
            if (!_inCar) SetNeedle(_needleFraction);
            bool shift = _car.EngineRpm >= spec.redlineRpm * 0.92f;
            _shiftLamp.color = shift && Mathf.Repeat(Time.unscaledTime, 0.16f) < 0.1f ? RetroUI.Red : LampOff;

            DrivingAssists aids = _car.Assists;
            SetLamp(_abs, aids.abs, _car.AbsActive);
            SetLamp(_tcs, aids.tractionControl, _car.TcsActive);
            SetLamp(_esc, aids.stabilityControl, _car.EscActive);
            _box.text = aids.automaticGearbox ? "AT" : "MT";

            if (_race != null && _race.Player != null)
            {
                int cars = _race.Entrants.Count;
                RaceEntrant me = _race.Player;
                SetPlace(me.Position, cars);
                float time = me.Finished ? me.FinishTime : _race.RaceTime;
                _raceTime.text = LapTimer.Format(time);
                int lap = Mathf.Clamp(_laps.LapsCompleted + 1, 1, _race.TotalLaps);
                _lap.text = me.Finished ? "FINISHED" : _race.LeaderFinished ? $"LAP {lap}/{_race.TotalLaps}  FINAL" : $"LAP {lap}/{_race.TotalLaps}";
                _time.text = LapTimer.Format(me.Finished ? _laps.LastLapTime : _laps.CurrentLapTime);
                _last.text = $"LAST {LapTimer.Format(_laps.LastLapTime)}";
                _best.text = $"BEST {LapTimer.Format(me.BestLap)}";
                if (_laps.LapsCompleted != _lastLapCount)
                {
                    _lastLapCount = _laps.LapsCompleted;
                    if (!me.Finished)
                        ShowMessage(_laps.LapsCompleted == _race.TotalLaps - 1 ? "FINAL LAP" : $"LAP  {LapTimer.Format(_laps.LastLapTime)}", 2.5f);
                }
            }
            else if (_session != null && _session.Player != null)
            {
                RaceEntrant me = _session.Player;
                if (me.BestLap > 0f) SetPlace(me.Position, _session.Entrants.Count);
                else
                {
                    _position.text = "-";
                    _position.color = RetroUI.Accent;
                    _suffix.text = string.Empty;
                    _positionOf.text = $"/ {_session.Entrants.Count}";
                }
                _raceTime.text = _session.FlagOut ? "FLAG" : SessionDirector.ClockText(_session.TimeLeft);
                _raceTime.color = _session.FlagOut || _session.TimeLeft < 60f ? RetroUI.Accent : RetroUI.Dim;
                _lap.text = _session.FlagOut ? (me.Finished ? "SESSION OVER" : "LAST LAP") : $"LAP {_laps.LapsCompleted + (_laps.LapRunning ? 1 : 0)}";
                _time.text = LapTimer.Format(_laps.CurrentLapTime);
                _last.text = $"LAST {LapTimer.Format(_laps.LastLapTime)}";
                _best.text = $"BEST {LapTimer.Format(me.BestLap)}";

                _towerTimer -= Time.unscaledDeltaTime;
                if (_towerTimer <= 0f)
                {
                    _towerTimer = 0.25f;
                    FillTower();
                }
            }
            else if (_laps != null)
            {
                _lap.text = $"LAP {_laps.LapsCompleted + (_laps.LapRunning ? 1 : 0)}";
                _time.text = LapTimer.Format(_laps.CurrentLapTime);
                _last.text = $"LAST {LapTimer.Format(_laps.LastLapTime)}";
                _best.text = $"BEST {LapTimer.Format(_laps.BestLapTime)}";
                if (_laps.LapsCompleted != _lastLapCount)
                {
                    _lastLapCount = _laps.LapsCompleted;
                    ShowMessage(_laps.NewBestThisLap ? $"BEST LAP  {LapTimer.Format(_laps.LastLapTime)}" : $"LAP  {LapTimer.Format(_laps.LastLapTime)}", 3f);
                }
            }

            if (_conditions != null)
            {
                _conditionsTimer -= Time.unscaledDeltaTime;
                if (_conditionsTimer <= 0f)
                {
                    _conditionsTimer = 0.25f;
                    UpdateConditions();
                }
            }

            UpdateMap();

            if (_messageTimer > 0f)
            {
                _messageTimer -= Time.unscaledDeltaTime;
                bool blink = Mathf.Repeat(Time.unscaledTime, 0.5f) < 0.35f;
                _message.enabled = blink;
                if (_messageTimer <= 0f) _banner.gameObject.SetActive(false);
                UpdateLights();
            }
        }

        private void SetPlace(int position, int cars)
        {
            _position.text = position.ToString();
            _position.color = position <= 3 ? RetroArt.PlaceColor(position) : RetroUI.Accent;
            _suffix.text = Suffix(position);
            _suffix.color = _position.color;
            _positionOf.text = $"/ {cars}";
        }

        private void UpdateMap()
        {
            if (_map == null) return;
            Vector2 size = _map.rect.size;
            for (int i = 0; i < _dots.Count; i++)
            {
                var (car, dot) = _dots[i];
                bool shown = car != null && car.gameObject.activeInHierarchy;
                if (dot.gameObject.activeSelf != shown) dot.gameObject.SetActive(shown);
                if (!shown) continue;
                Vector3 p = car.position;
                Vector2 n = new Vector2(p.x, p.z) * _mapScale + _mapOffset;
                Vector2 f = RetroArt.MapPoint(n, MapSize);
                dot.anchoredPosition = new Vector2(Mathf.Round(f.x * size.x), Mathf.Round(f.y * size.y));
            }
        }

        /// <summary>The fastest drivers by best lap; the player always gets the last row if they're further down.</summary>
        private void FillTower()
        {
            if (_tower == null) return;
            IReadOnlyList<RaceEntrant> standings = _session.Standings;
            int rows = _tower.GetLength(0);
            int mine = -1;
            for (int i = 0; i < standings.Count; i++) if (standings[i].IsPlayer) mine = i;
            for (int r = 0; r < rows; r++)
            {
                int i = r == rows - 1 && mine >= rows ? mine : r;
                if (i >= standings.Count)
                {
                    for (int c = 0; c < 3; c++) _tower[r, c].text = string.Empty;
                    continue;
                }
                RaceEntrant e = standings[i];
                Color color = e.IsPlayer ? RetroUI.Accent : RetroUI.Ink;
                _tower[r, 0].text = (i + 1).ToString();
                _tower[r, 1].text = e.IsPlayer ? "YOU" : e.Name;
                _tower[r, 2].text = e.BestLap > 0f ? LapTimer.Format(e.BestLap) : "--";
                for (int c = 0; c < 3; c++) _tower[r, c].color = color;
                if (i < 3 && e.BestLap > 0f) _tower[r, 0].color = RetroArt.PlaceColor(i + 1);
                _towerMarks[r].color = e.IsPlayer ? new Color(RetroUI.Accent.r, RetroUI.Accent.g, RetroUI.Accent.b, 0.28f)
                    : new Color(1f, 1f, 1f, r % 2 == 1 ? 0.05f : 0f);
            }
        }

        private static void SetLamp(Lamp lamp, bool enabled, bool active)
        {
            lamp.Body.gameObject.SetActive(enabled);
            if (!enabled) return;
            bool lit = active && Mathf.Repeat(Time.time, 0.2f) < 0.12f;
            lamp.Body.color = lit ? RetroArt.Orange : LampOff;
            lamp.Label.color = lit ? HeaderInk : RetroUI.Dim;
        }
    }
}
