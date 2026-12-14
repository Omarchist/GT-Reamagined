using GTR.Race;
using GTR.Vehicles;
using GTR.Weather;
using UnityEngine;
using UnityEngine.UI;

namespace GTR.UI
{
    /// <summary>
    /// In-race display: speed, gear, rev bar, lap times and assist lights, the clock and weather,
    /// plus position, laps and race time in a quick race. Built in code and drawn through the retro camera so it
    /// shares the game's pixels.
    /// </summary>
    public class RaceHud : MonoBehaviour
    {
        private const int RevSegments = 23; // 138 units / 23 = 6 each, so every segment is the same width

        private VehicleController _car;
        private LapTimer _laps;
        private Canvas _canvas;

        private Text _speed, _gear, _lap, _time, _last, _best, _message;
        private Text _abs, _tcs, _esc, _box;
        private Image[] _rev;
        private float _messageTimer;
        private int _lastLapCount;

        private RaceDirector _race;
        private Text _position, _positionOf, _raceTime, _mode;
        private WeatherSystem _weather;
        private Text _conditions;
        private float _conditionsTimer;

        public Canvas Canvas => _canvas;

        public void Build(Camera camera, VehicleController car, LapTimer laps, string trackName)
        {
            _car = car;
            _laps = laps;
            _canvas = RetroUI.CreateCanvas(camera, "Race HUD", 10);
            _canvas.transform.SetParent(transform, false);
            Transform root = _canvas.transform;

            // --- Bottom right: rev bar, speed, gear
            RectTransform cluster = RetroUI.Box(root, "Cluster", new Vector2(1f, 0f), new Vector2(-8f, 8f), new Vector2(150f, 58f));
            RetroUI.Panel(cluster, RetroUI.PanelColor);

            // The bar spans the cluster's inner width. Each segment is a fraction of it and fills its
            // full height, so all segments share the same top and bottom edges at any screen size.
            RectTransform revBar = RetroUI.Rect(cluster, "Revs", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(6f, -14f), new Vector2(-6f, -6f));
            RetroUI.Panel(revBar, new Color(0f, 0f, 0f, 0.45f));
            _rev = new Image[RevSegments];
            for (int i = 0; i < RevSegments; i++)
            {
                RectTransform cell = RetroUI.Rect(revBar, $"Seg{i}",
                    new Vector2((float)i / RevSegments, 0f), new Vector2((float)(i + 1) / RevSegments, 1f),
                    new Vector2(0f, 1f), new Vector2(-1f, -1f));
                _rev[i] = RetroUI.Panel(cell, RetroUI.Dim);
            }

            _speed = RetroUI.Label(RetroUI.Box(cluster, "Speed", new Vector2(0f, 0f), new Vector2(6f, 4f), new Vector2(84f, 36f)),
                "0", 30, RetroUI.Ink, TextAnchor.LowerRight);
            RetroUI.Label(RetroUI.Box(cluster, "Unit", new Vector2(0f, 0f), new Vector2(92f, 6f), new Vector2(30f, 12f)),
                "km/h", 8, RetroUI.Dim, TextAnchor.LowerLeft);

            RectTransform gearBox = RetroUI.Box(cluster, "GearBox", new Vector2(1f, 0f), new Vector2(-6f, 6f), new Vector2(26f, 30f));
            RetroUI.Panel(gearBox, new Color(0f, 0f, 0f, 0.6f));
            _gear = RetroUI.Label(RetroUI.Rect(gearBox, "Gear", Vector2.zero, Vector2.one), "1", 24, RetroUI.Accent, TextAnchor.MiddleCenter);

            // --- Bottom left: assists
            RectTransform aids = RetroUI.Box(root, "Assists", new Vector2(0f, 0f), new Vector2(8f, 8f), new Vector2(120f, 14f));
            _box = AidLabel(aids, 0, car.Assists.automaticGearbox ? "AT" : "MT");
            _abs = AidLabel(aids, 1, "ABS");
            _tcs = AidLabel(aids, 2, "TCS");
            _esc = AidLabel(aids, 3, "ESC");

            // --- Top left: laps
            RectTransform times = RetroUI.Box(root, "Times", new Vector2(0f, 1f), new Vector2(8f, -8f), new Vector2(120f, 52f));
            RetroUI.Panel(times, RetroUI.PanelColor);
            _lap = TimeRow(times, 0, 11, RetroUI.Accent);
            _time = TimeRow(times, 1, 11, RetroUI.Ink);
            _last = TimeRow(times, 2, 9, RetroUI.Dim);
            _best = TimeRow(times, 3, 9, RetroUI.Dim);

            // --- Top right: car and track
            RectTransform info = RetroUI.Box(root, "Info", new Vector2(1f, 1f), new Vector2(-8f, -8f), new Vector2(170f, 28f));
            RetroUI.Panel(info, RetroUI.PanelColor);
            info = RetroUI.Rect(info, "Text", Vector2.zero, Vector2.one, new Vector2(6f, 2f), new Vector2(-6f, -3f));
            RetroUI.Label(RetroUI.Rect(info, "Car", new Vector2(0f, 0.5f), Vector2.one), car.Spec.DisplayName, 9, RetroUI.Ink, TextAnchor.UpperRight);
            RetroUI.Label(RetroUI.Rect(info, "Track", Vector2.zero, new Vector2(1f, 0.5f)), trackName, 9, RetroUI.Accent, TextAnchor.UpperRight);

            // --- Centre message
            _message = RetroUI.Label(RetroUI.Box(root, "Message", new Vector2(0.5f, 0.72f), Vector2.zero, new Vector2(240f, 20f)),
                string.Empty, 14, RetroUI.Accent, TextAnchor.MiddleCenter);
            _message.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        }

        private static Text AidLabel(RectTransform parent, int index, string text)
        {
            RectTransform rect = RetroUI.Box(parent, text, new Vector2(0f, 0f), new Vector2(index * 30f, 0f), new Vector2(28f, 14f));
            RetroUI.Panel(rect, RetroUI.PanelColor);
            return RetroUI.Label(RetroUI.Rect(rect, "Label", Vector2.zero, Vector2.one), text, 8, RetroUI.Dim, TextAnchor.MiddleCenter);
        }

        private static Text TimeRow(RectTransform parent, int row, int size, Color color)
        {
            RectTransform rect = RetroUI.Rect(parent, $"Row{row}", new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(6f, -(row + 1) * 12f - 2f), new Vector2(-6f, -row * 12f - 2f));
            return RetroUI.Label(rect, string.Empty, size, color, TextAnchor.MiddleLeft);
        }

        /// <summary>Adds the position board for a quick race.</summary>
        public void SetRace(RaceDirector race)
        {
            _race = race;
            // Just right of the lap times, clear of the car/track box in the top right corner.
            RectTransform board = RetroUI.Box(_canvas.transform, "Position", new Vector2(0f, 1f), new Vector2(134f, -8f), new Vector2(84f, 40f));
            RetroUI.Panel(board, RetroUI.PanelColor);
            _position = RetroUI.Label(RetroUI.Rect(board, "Pos", new Vector2(0f, 0.35f), new Vector2(0.62f, 1f), new Vector2(4f, 0f), Vector2.zero),
                "1", 24, RetroUI.Accent, TextAnchor.MiddleRight);
            _positionOf = RetroUI.Label(RetroUI.Rect(board, "Of", new Vector2(0.62f, 0.35f), new Vector2(1f, 1f), new Vector2(2f, 0f), new Vector2(-4f, -6f)),
                "/ 1", 10, RetroUI.Ink, TextAnchor.LowerLeft);
            _raceTime = RetroUI.Label(RetroUI.Rect(board, "Time", Vector2.zero, new Vector2(1f, 0.35f), new Vector2(4f, 1f), new Vector2(-4f, 0f)),
                string.Empty, 8, RetroUI.Dim, TextAnchor.MiddleCenter);
        }

        /// <summary>Small label under the car and track names, e.g. "TIME TRIAL".</summary>
        public void SetMode(string mode)
        {
            if (_mode == null) _mode = SmallLabel("Mode", -48f, RetroUI.Accent);
            _mode.text = mode;
        }

        /// <summary>Clock and weather under the car and track names, e.g. "18:42  LIGHT RAIN".</summary>
        public void SetConditions(WeatherSystem weather)
        {
            _weather = weather;
            if (_conditions == null) _conditions = SmallLabel("Conditions", -38f, RetroUI.Ink);
            _conditions.text = weather != null ? weather.Status : string.Empty;
        }

        private Text SmallLabel(string name, float y, Color color)
        {
            Text label = RetroUI.Label(RetroUI.Box(_canvas.transform, name, new Vector2(1f, 1f), new Vector2(-8f, y), new Vector2(170f, 10f)),
                string.Empty, 8, color, TextAnchor.UpperRight);
            label.rectTransform.pivot = new Vector2(1f, 1f);
            label.rectTransform.anchoredPosition = new Vector2(-8f, y);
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
            _message.text = text;
            _messageTimer = seconds;
        }

        private void Update()
        {
            if (_car == null) return;

            _speed.text = Mathf.RoundToInt(Mathf.Abs(_car.SpeedKmh)).ToString();
            _gear.text = _car.GearLabel;

            CarSpec spec = _car.Spec;
            float fraction = Mathf.InverseLerp(spec.idleRpm * 0.5f, spec.redlineRpm, _car.EngineRpm);
            int lit = Mathf.RoundToInt(fraction * RevSegments);
            float shiftPoint = Mathf.InverseLerp(spec.idleRpm * 0.5f, spec.redlineRpm, spec.redlineRpm * 0.9f);
            for (int i = 0; i < RevSegments; i++)
            {
                float at = (i + 0.5f) / RevSegments;
                Color on = at > shiftPoint ? RetroUI.Red : at > shiftPoint - 0.2f ? RetroUI.Accent : RetroUI.Green;
                _rev[i].color = i < lit ? on : new Color(0.15f, 0.17f, 0.2f, 0.9f);
            }

            DrivingAssists aids = _car.Assists;
            SetAid(_abs, aids.abs, _car.AbsActive);
            SetAid(_tcs, aids.tractionControl, _car.TcsActive);
            SetAid(_esc, aids.stabilityControl, _car.EscActive);
            _box.text = aids.automaticGearbox ? "AT" : "MT";
            _box.color = RetroUI.Ink;

            if (_race != null && _race.Player != null)
            {
                int cars = _race.Entrants.Count;
                RaceEntrant me = _race.Player;
                _position.text = me.Position.ToString();
                _positionOf.text = $"/ {cars}";
                float time = me.Finished ? me.FinishTime : _race.RaceTime;
                _raceTime.text = LapTimer.Format(time);
                int lap = Mathf.Clamp(_laps.LapsCompleted + 1, 1, _race.TotalLaps);
                _lap.text = me.Finished ? "FINISHED" : _race.LeaderFinished ? $"LAP {lap}/{_race.TotalLaps}  FINAL" : $"LAP {lap}/{_race.TotalLaps}";
                _time.text = $"TIME {LapTimer.Format(me.Finished ? _laps.LastLapTime : _laps.CurrentLapTime)}";
                _last.text = $"LAST {LapTimer.Format(_laps.LastLapTime)}";
                _best.text = $"BEST {LapTimer.Format(me.BestLap)}";
                if (_laps.LapsCompleted != _lastLapCount)
                {
                    _lastLapCount = _laps.LapsCompleted;
                    if (!me.Finished)
                        ShowMessage(_laps.LapsCompleted == _race.TotalLaps - 1 ? "FINAL LAP" : $"LAP  {LapTimer.Format(_laps.LastLapTime)}", 2.5f);
                }
            }
            else if (_laps != null)
            {
                _lap.text = $"LAP {_laps.LapsCompleted + (_laps.LapRunning ? 1 : 0)}";
                _time.text = $"TIME {LapTimer.Format(_laps.CurrentLapTime)}";
                _last.text = $"LAST {LapTimer.Format(_laps.LastLapTime)}";
                _best.text = $"BEST {LapTimer.Format(_laps.BestLapTime)}";
                if (_laps.LapsCompleted != _lastLapCount)
                {
                    _lastLapCount = _laps.LapsCompleted;
                    ShowMessage(_laps.NewBestThisLap ? $"BEST LAP  {LapTimer.Format(_laps.LastLapTime)}" : $"LAP  {LapTimer.Format(_laps.LastLapTime)}", 3f);
                }
            }

            if (_conditions != null && _weather != null)
            {
                _conditionsTimer -= Time.unscaledDeltaTime;
                if (_conditionsTimer <= 0f)
                {
                    _conditionsTimer = 0.25f;
                    _conditions.text = _weather.Status;
                }
            }

            if (_messageTimer > 0f)
            {
                _messageTimer -= Time.unscaledDeltaTime;
                bool blink = Mathf.Repeat(Time.unscaledTime, 0.5f) < 0.35f;
                _message.enabled = _messageTimer > 0f && blink;
            }
        }

        private static void SetAid(Text label, bool enabled, bool active)
        {
            label.transform.parent.gameObject.SetActive(enabled);
            label.color = active && Mathf.Repeat(Time.time, 0.2f) < 0.12f ? RetroUI.Accent : RetroUI.Ink;
        }
    }
}
