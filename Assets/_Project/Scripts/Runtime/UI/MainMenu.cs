using System.Collections.Generic;
using GTR.AI;
using GTR.Race;
using GTR.Rendering;
using GTR.Vehicles;
using GTR.Weather;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace GTR.UI
{
    /// <summary>
    /// Title screen, Sandbox mode select (Quick Race, Time Trial, Free Run), car select (all roster
    /// cars on a turntable), track select, race setup (time of day and weather for every mode, plus
    /// the field for a quick race) and options.
    /// The scene is built by GTR > Build Main Menu; the UI itself is built here in code.
    /// </summary>
    public class MainMenu : MonoBehaviour
    {
        private enum MenuPage { Title, Modes, Cars, Tracks, RaceSetup, Options }

        [SerializeField] private Camera menuCamera;
        [SerializeField] private RetroCamera retroCamera;
        [SerializeField] private Transform turntable;
        [SerializeField] private float turnSpeed = 24f;
        [SerializeField] private int menuResolution = 360;

        private static readonly Color SolidPanel = new Color(0.04f, 0.06f, 0.12f, 0.94f);

        private CarCatalog _cars;
        private TrackCatalog _tracks;
        private MenuPage _screen;
        private Canvas _canvas;

        private RectTransform _titlePage, _modePage, _carPage, _trackPage, _setupPage, _optionsPage;
        private MenuList _titleMenu, _modeMenu, _trackMenu, _setupMenu, _driveMenu, _optionsMenu;
        private RectTransform _setupPanel, _drivePanel;
        private Text _trackHeading, _setupHeading, _setupTrack;
        private TrackCatalog.Entry _pendingTrack;

        private int _carIndex;
        private GameObject _carModel;
        private Text _carName, _carSub, _carStats, _carCounter, _carHint;
        private Image[] _statBars;
        private RectTransform _prevArrow, _nextArrow;

        private void Start()
        {
            GameSession.FromMenu = true;
            Time.timeScale = 1f;
            if (retroCamera != null) retroCamera.VerticalResolution = menuResolution;

            _cars = CarCatalog.Load();
            _tracks = TrackCatalog.Load();
            _carIndex = _cars != null ? Mathf.Max(0, _cars.IndexOf(GameSession.SelectedCarId)) : 0;

            _canvas = RetroUI.CreateCanvas(menuCamera, "Menu", 10);
            BuildTitle();
            BuildModes();
            BuildCars();
            BuildTracks();
            BuildRaceSetup();
            BuildOptions();
            Show(MenuPage.Title);
        }

        // ------------------------------------------------------------ pages

        private RectTransform Page(string name)
        {
            return RetroUI.Rect(_canvas.transform, name, Vector2.zero, Vector2.one);
        }

        private void BuildTitle()
        {
            _titlePage = Page("Title");
            RectTransform heading = RetroUI.Box(_titlePage, "Logo", new Vector2(0f, 1f), new Vector2(18f, -18f), new Vector2(300f, 40f));
            RetroUI.Label(heading, "REAMAGINED", 30, RetroUI.Accent, TextAnchor.UpperLeft);
            RetroUI.Label(RetroUI.Box(_titlePage, "Sub", new Vector2(0f, 1f), new Vector2(20f, -52f), new Vector2(300f, 12f)),
                "working title  ·  retro racing", 10, RetroUI.Ink, TextAnchor.UpperLeft);

            // Bottom right, so the car on the turntable stays in view.
            RectTransform panel = RetroUI.Box(_titlePage, "Menu", new Vector2(1f, 0f), new Vector2(-18f, 24f), new Vector2(150f, 96f));
            RetroUI.Panel(panel, RetroUI.PanelColor);
            RectTransform list = RetroUI.Rect(panel, "List", Vector2.zero, Vector2.one, new Vector2(10f, 4f), new Vector2(-6f, -6f));
            _titleMenu = new MenuList(list, menuCamera, 12, 17f)
                .AddAction("Sandbox", () => Show(MenuPage.Modes))
                .AddAction("Career", null, () => false)
                .AddAction("Options", () => Show(MenuPage.Options))
                .AddAction("Quit", Quit);

            Footer(_titlePage, "Career arrives in a later update");
        }

        private void BuildModes()
        {
            _modePage = Page("Modes");
            RetroUI.Label(RetroUI.Box(_modePage, "Heading", new Vector2(0f, 1f), new Vector2(14f, -10f), new Vector2(200f, 16f)),
                "SANDBOX", 14, RetroUI.Accent, TextAnchor.UpperLeft);
            RetroUI.Label(RetroUI.Box(_modePage, "Sub", new Vector2(0f, 1f), new Vector2(14f, -28f), new Vector2(300f, 12f)),
                "every car and track, no strings attached", 9, RetroUI.Dim, TextAnchor.UpperLeft);

            RectTransform panel = RetroUI.Box(_modePage, "Menu", new Vector2(1f, 0f), new Vector2(-18f, 24f), new Vector2(150f, 96f));
            RetroUI.Panel(panel, RetroUI.PanelColor);
            RectTransform list = RetroUI.Rect(panel, "List", Vector2.zero, Vector2.one, new Vector2(10f, 4f), new Vector2(-6f, -6f));
            _modeMenu = new MenuList(list, menuCamera, 12, 17f)
                .AddAction("Quick Race", () => PickMode(RaceMode.QuickRace))
                .AddAction("Time Trial", () => PickMode(RaceMode.TimeTrial))
                .AddAction("Free Run", () => PickMode(RaceMode.FreeRun))
                .AddAction("Back", () => Show(MenuPage.Title));
            _modeMenu.Selected = (int)GameSession.Mode == 0 ? 2 : (int)GameSession.Mode == 1 ? 0 : 1;

            Footer(_modePage, "Quick Race: AI opponents     Time Trial: chase your ghost     Free Run: just drive");
        }

        private void PickMode(RaceMode mode)
        {
            GameSession.Mode = mode;
            Show(MenuPage.Cars);
        }

        private static string ModeName(RaceMode mode)
        {
            switch (mode)
            {
                case RaceMode.QuickRace: return "QUICK RACE";
                case RaceMode.TimeTrial: return "TIME TRIAL";
                default: return "FREE RUN";
            }
        }

        private void BuildCars()
        {
            _carPage = Page("Cars");
            RetroUI.Label(RetroUI.Box(_carPage, "Heading", new Vector2(0f, 1f), new Vector2(14f, -10f), new Vector2(200f, 16f)),
                "SELECT CAR", 14, RetroUI.Accent, TextAnchor.UpperLeft);
            _carCounter = RetroUI.Label(RetroUI.Box(_carPage, "Counter", new Vector2(0f, 1f), new Vector2(14f, -28f), new Vector2(200f, 12f)),
                string.Empty, 9, RetroUI.Dim, TextAnchor.UpperLeft);

            RectTransform panel = RetroUI.Box(_carPage, "Info", new Vector2(1f, 0.5f), new Vector2(-10f, 0f), new Vector2(160f, 176f));
            panel.pivot = new Vector2(1f, 0.5f);
            RetroUI.Panel(panel, RetroUI.PanelColor);
            _carName = RetroUI.Label(RetroUI.Rect(panel, "Name", new Vector2(0f, 1f), Vector2.one, new Vector2(8f, -24f), new Vector2(-6f, -4f)),
                string.Empty, 11, RetroUI.Ink, TextAnchor.UpperLeft);
            _carName.horizontalOverflow = HorizontalWrapMode.Wrap;
            _carSub = RetroUI.Label(RetroUI.Rect(panel, "Sub", new Vector2(0f, 1f), Vector2.one, new Vector2(8f, -38f), new Vector2(-6f, -26f)),
                string.Empty, 8, RetroUI.Accent, TextAnchor.UpperLeft);
            _carStats = RetroUI.Label(RetroUI.Rect(panel, "Stats", new Vector2(0f, 1f), Vector2.one, new Vector2(8f, -112f), new Vector2(-6f, -42f)),
                string.Empty, 8, RetroUI.Ink, TextAnchor.UpperLeft);
            _carStats.lineSpacing = 1.15f;

            string[] bars = { "POWER", "WEIGHT", "GRIP", "TOP SPEED" };
            _statBars = new Image[bars.Length];
            for (int i = 0; i < bars.Length; i++)
            {
                float y = -118f - i * 13f;
                RetroUI.Label(RetroUI.Rect(panel, bars[i], new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(8f, y - 10f), new Vector2(60f, y)),
                    bars[i], 8, RetroUI.Ink, TextAnchor.MiddleLeft);
                RectTransform track = RetroUI.Rect(panel, bars[i] + " Bar", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(62f, y - 8f), new Vector2(-8f, y - 2f));
                RetroUI.Panel(track, new Color(0.15f, 0.17f, 0.2f, 0.9f));
                RectTransform fill = RetroUI.Rect(track, "Fill", Vector2.zero, new Vector2(0.5f, 1f));
                _statBars[i] = RetroUI.Panel(fill, RetroUI.Accent);
            }

            _prevArrow = RetroUI.Box(_carPage, "Prev", new Vector2(0f, 0.5f), new Vector2(10f, 0f), new Vector2(18f, 28f));
            _prevArrow.pivot = new Vector2(0f, 0.5f);
            RetroUI.Label(_prevArrow, "<", 22, RetroUI.Ink, TextAnchor.MiddleCenter);
            // Just left of the info panel (160 wide, 10 from the right edge).
            _nextArrow = RetroUI.Box(_carPage, "Next", new Vector2(1f, 0.5f), new Vector2(-174f, 0f), new Vector2(18f, 28f));
            _nextArrow.pivot = new Vector2(1f, 0.5f);
            RetroUI.Label(_nextArrow, ">", 22, RetroUI.Ink, TextAnchor.MiddleCenter);

            _carHint = Footer(_carPage, "< >  change car     ENTER  choose     ESC  back");
        }

        private void BuildTracks()
        {
            _trackPage = Page("Tracks");
            _trackHeading = RetroUI.Label(RetroUI.Box(_trackPage, "Heading", new Vector2(0f, 1f), new Vector2(14f, -10f), new Vector2(300f, 16f)),
                "SELECT TRACK", 14, RetroUI.Accent, TextAnchor.UpperLeft);

            List<TrackCatalog.Entry> available = new List<TrackCatalog.Entry>();
            if (_tracks != null)
                foreach (TrackCatalog.Entry entry in _tracks.Tracks)
                    if (Application.CanStreamedLevelBeLoaded(entry.sceneName)) available.Add(entry);

            float height = 18f + 15f * (available.Count + 1);
            RectTransform panel = RetroUI.Box(_trackPage, "List", new Vector2(0f, 1f), new Vector2(14f, -34f), new Vector2(220f, height));
            RetroUI.Panel(panel, SolidPanel);
            RectTransform list = RetroUI.Rect(panel, "Rows", Vector2.zero, Vector2.one, new Vector2(10f, 6f), new Vector2(-6f, -8f));
            _trackMenu = new MenuList(list, menuCamera, 11, 15f);
            foreach (TrackCatalog.Entry entry in available)
            {
                TrackCatalog.Entry e = entry;
                string label = e.lengthKm > 0f ? $"{e.displayName}  ({e.lengthKm:0.00} km)" : e.displayName;
                _trackMenu.AddAction(label, () => PickTrack(e));
            }
            if (available.Count == 0) _trackMenu.AddAction("No tracks built yet", null, () => false);
            _trackMenu.AddAction("Back", () => Show(MenuPage.Cars));

            string selected = GameSession.SelectedTrackScene;
            int index = available.FindIndex(t => t.sceneName == selected);
            _trackMenu.Selected = Mathf.Max(0, index);

            Footer(_trackPage, "ENTER  choose     ESC  back");
        }

        private void PickTrack(TrackCatalog.Entry track)
        {
            // Every mode gets a setup page now: time of day and weather (and the field in a quick race).
            _pendingTrack = track;
            Show(MenuPage.RaceSetup);
        }

        private void BuildRaceSetup()
        {
            _setupPage = Page("Race Setup");
            _setupHeading = RetroUI.Label(RetroUI.Box(_setupPage, "Heading", new Vector2(0f, 1f), new Vector2(14f, -10f), new Vector2(200f, 16f)),
                "QUICK RACE", 14, RetroUI.Accent, TextAnchor.UpperLeft);
            _setupTrack = RetroUI.Label(RetroUI.Box(_setupPage, "Track", new Vector2(0f, 1f), new Vector2(14f, -28f), new Vector2(300f, 12f)),
                string.Empty, 9, RetroUI.Dim, TextAnchor.UpperLeft);

            // Quick race: the field, then the conditions.
            _setupPanel = RetroUI.Box(_setupPage, "List", new Vector2(0f, 1f), new Vector2(14f, -44f), new Vector2(240f, 157f));
            RetroUI.Panel(_setupPanel, SolidPanel);
            RectTransform list = RetroUI.Rect(_setupPanel, "Rows", Vector2.zero, Vector2.one, new Vector2(10f, 6f), new Vector2(-6f, -8f));
            _setupMenu = new MenuList(list, menuCamera, 10, 13f)
                .AddOption("Opponents", () => GameSession.Opponents.ToString(),
                    d => GameSession.Opponents = Wrap(GameSession.Opponents + d, 1, GameSession.MaxOpponents))
                .AddOption("Laps", () => GameSession.Laps.ToString(),
                    d => GameSession.Laps = Wrap(GameSession.Laps + d, 1, GameSession.MaxLaps))
                .AddOption("AI difficulty", () => AISkill.Label(GameSession.Difficulty),
                    d => GameSession.Difficulty = (AIDifficulty)Wrap((int)GameSession.Difficulty + d, 0, 3))
                .AddOption("Opponent cars", () => FieldName(GameSession.Field),
                    d => GameSession.Field = (FieldChoice)Wrap((int)GameSession.Field + d, 0, 2))
                .AddOption("Start from", () => GridName(GameSession.Grid),
                    d => GameSession.Grid = (GridStart)Wrap((int)GameSession.Grid + d, 0, 2));
            AddConditions(_setupMenu)
                .AddAction("Start race", () => { if (_pendingTrack != null) StartDrive(_pendingTrack); })
                .AddAction("Back", () => Show(MenuPage.Tracks));

            // Time Trial and Free Run: just the conditions.
            _drivePanel = RetroUI.Box(_setupPage, "Conditions", new Vector2(0f, 1f), new Vector2(14f, -44f), new Vector2(240f, 104f));
            RetroUI.Panel(_drivePanel, SolidPanel);
            RectTransform rows = RetroUI.Rect(_drivePanel, "Rows", Vector2.zero, Vector2.one, new Vector2(10f, 6f), new Vector2(-6f, -8f));
            _driveMenu = AddConditions(new MenuList(rows, menuCamera, 11, 15f))
                .AddAction("Start", () => { if (_pendingTrack != null) StartDrive(_pendingTrack); })
                .AddAction("Back", () => Show(MenuPage.Tracks));

            Footer(_setupPage, "< >  change     ENTER  start     ESC  back");
        }

        private static MenuList AddConditions(MenuList menu)
        {
            return menu
                .AddOption("Time of day", () => WeatherSystem.Name(GameSession.TimeOfDay),
                    d => GameSession.TimeOfDay = (TimeOfDay)Wrap((int)GameSession.TimeOfDay + d, 0, (int)TimeOfDay.Random))
                .AddOption("Weather", () => WeatherSystem.Name(GameSession.Weather),
                    d => GameSession.Weather = (WeatherKind)Wrap((int)GameSession.Weather + d, 0, (int)WeatherKind.Random))
                .AddOption("Time passing", () => GameSession.ClockSpeedIndex == 0 ? "Off" : $"{GameSession.ClockSpeed:0}x",
                    d => GameSession.ClockSpeedIndex = Wrap(GameSession.ClockSpeedIndex + d, 0, GameSession.ClockSpeeds.Length - 1))
                .AddOption("Changing weather", () => GameSession.ChangingWeather ? "On" : "Off",
                    _ => GameSession.ChangingWeather = !GameSession.ChangingWeather);
        }

        private MenuList SetupMenu => GameSession.Mode == RaceMode.QuickRace ? _setupMenu : _driveMenu;

        private static int Wrap(int value, int min, int max)
        {
            if (value > max) return min;
            if (value < min) return max;
            return value;
        }

        private static string FieldName(FieldChoice field)
        {
            switch (field)
            {
                case FieldChoice.Mixed: return "Any";
                case FieldChoice.OneMake: return "Same as mine";
                default: return "Similar pace";
            }
        }

        private static string GridName(GridStart grid)
        {
            switch (grid)
            {
                case GridStart.Pole: return "Pole";
                case GridStart.Random: return "Random";
                default: return "Back of grid";
            }
        }

        private void BuildOptions()
        {
            _optionsPage = Page("Options");
            RetroUI.Label(RetroUI.Box(_optionsPage, "Heading", new Vector2(0f, 1f), new Vector2(14f, -10f), new Vector2(200f, 16f)),
                "OPTIONS", 14, RetroUI.Accent, TextAnchor.UpperLeft);

            RectTransform panel = RetroUI.Box(_optionsPage, "List", new Vector2(0f, 1f), new Vector2(14f, -34f), new Vector2(240f, 120f));
            RetroUI.Panel(panel, SolidPanel);
            RectTransform list = RetroUI.Rect(panel, "Rows", Vector2.zero, Vector2.one, new Vector2(10f, 6f), new Vector2(-6f, -8f));

            DrivingAssists aids = GameSession.Assists.Clone();
            void Save() => GameSession.Assists = aids.Clone();
            _optionsMenu = new MenuList(list, menuCamera, 11, 15f)
                .AddOption("Gearbox", () => aids.automaticGearbox ? "Auto" : "Manual", _ => { aids.automaticGearbox = !aids.automaticGearbox; Save(); })
                .AddOption("ABS", () => OnOff(aids.abs), _ => { aids.abs = !aids.abs; Save(); })
                .AddOption("Traction control", () => OnOff(aids.tractionControl), _ => { aids.tractionControl = !aids.tractionControl; Save(); })
                .AddOption("Stability control", () => OnOff(aids.stabilityControl), _ => { aids.stabilityControl = !aids.stabilityControl; Save(); })
                .AddOption("Picture", () => GameSession.VerticalResolution >= 480 ? "Sharp (480)" : "Classic (240)",
                    _ => GameSession.VerticalResolution = GameSession.VerticalResolution >= 480 ? 240 : 480)
                .AddAction("Back", () => Show(MenuPage.Title));

            Footer(_optionsPage, "< >  change     ESC  back");
        }

        private static Text Footer(RectTransform page, string text)
        {
            return RetroUI.Label(RetroUI.Box(page, "Footer", new Vector2(0.5f, 0f), new Vector2(0f, 6f), new Vector2(400f, 12f)),
                text, 8, RetroUI.Dim, TextAnchor.LowerCenter);
        }

        private static string OnOff(bool value) => value ? "On" : "Off";

        // ------------------------------------------------------------ preview hooks

        /// <summary>For automated screenshots: jump to a page, optionally showing one car.</summary>
        public void PreviewPage(string page, int carIndex = -1)
        {
            if (carIndex >= 0) ShowCar(carIndex);
            switch (page)
            {
                case "modes": Show(MenuPage.Modes); break;
                case "cars": Show(MenuPage.Cars); break;
                case "tracks": Show(MenuPage.Tracks); break;
                case "race":
                case "drive":
                    if (page == "race") GameSession.Mode = RaceMode.QuickRace;
                    else if (GameSession.Mode == RaceMode.QuickRace) GameSession.Mode = RaceMode.TimeTrial;
                    if (_pendingTrack == null && _tracks != null && _tracks.Tracks.Count > 0) _pendingTrack = _tracks.Tracks[0];
                    Show(MenuPage.RaceSetup);
                    break;
                case "options": Show(MenuPage.Options); break;
                default: Show(MenuPage.Title); break;
            }
        }

        public int CarCount => _cars != null ? _cars.Cars.Count : 0;
        public Transform Turntable => turntable;

        // ------------------------------------------------------------ navigation

        private void Show(MenuPage screen)
        {
            _screen = screen;
            _titlePage.gameObject.SetActive(screen == MenuPage.Title);
            _modePage.gameObject.SetActive(screen == MenuPage.Modes);
            _carPage.gameObject.SetActive(screen == MenuPage.Cars);
            _trackPage.gameObject.SetActive(screen == MenuPage.Tracks);
            _setupPage.gameObject.SetActive(screen == MenuPage.RaceSetup);
            _optionsPage.gameObject.SetActive(screen == MenuPage.Options);

            _trackHeading.text = $"SELECT TRACK  ·  {ModeName(GameSession.Mode)}";
            if (_pendingTrack != null) _setupTrack.text = _pendingTrack.displayName;
            _setupHeading.text = ModeName(GameSession.Mode);
            bool quickRace = GameSession.Mode == RaceMode.QuickRace;
            _setupPanel.gameObject.SetActive(quickRace);
            _drivePanel.gameObject.SetActive(!quickRace);

            // The car stays on the turntable behind every page except options.
            if (screen != MenuPage.Options) ShowCar(_carIndex);
            if (_carModel != null) _carModel.SetActive(screen != MenuPage.Options);

            _titleMenu.Refresh();
            _modeMenu.Refresh();
            _trackMenu.Refresh();
            _setupMenu.Refresh();
            _driveMenu.Refresh();
            _optionsMenu.Refresh();
        }

        private void Update()
        {
            if (turntable != null) turntable.Rotate(0f, turnSpeed * Time.deltaTime, 0f, Space.World);

            switch (_screen)
            {
                case MenuPage.Title:
                    _titleMenu.Tick();
                    break;
                case MenuPage.Modes:
                    _modeMenu.Tick();
                    if (MenuInput.Back) Show(MenuPage.Title);
                    break;
                case MenuPage.RaceSetup:
                    SetupMenu.Tick();
                    if (MenuInput.Back) Show(MenuPage.Tracks);
                    break;
                case MenuPage.Cars:
                    TickCars();
                    break;
                case MenuPage.Tracks:
                    _trackMenu.Tick();
                    if (MenuInput.Back) Show(MenuPage.Cars);
                    break;
                case MenuPage.Options:
                    _optionsMenu.Tick();
                    if (MenuInput.Back) Show(MenuPage.Title);
                    break;
            }
        }

        private void TickCars()
        {
            int count = _cars != null ? _cars.Cars.Count : 0;
            if (count == 0)
            {
                if (MenuInput.Back) Show(MenuPage.Modes);
                return;
            }

            int step = 0;
            if (MenuInput.Left || MenuInput.Up) step = -1;
            if (MenuInput.Right || MenuInput.Down) step = 1;

            if (MenuInput.MouseClicked && RetroUI.TryGetPointer(menuCamera, out Vector2 pointer))
            {
                if (RectTransformUtility.RectangleContainsScreenPoint(_prevArrow, pointer, menuCamera)) step = -1;
                else if (RectTransformUtility.RectangleContainsScreenPoint(_nextArrow, pointer, menuCamera)) step = 1;
                else if (pointer.x < menuCamera.pixelWidth * 0.6f) { ChooseCar(); return; }
            }

            if (step != 0) ShowCar((_carIndex + step + count) % count);
            if (MenuInput.Confirm) ChooseCar();
            else if (MenuInput.Back) Show(MenuPage.Modes);
        }

        private void ChooseCar()
        {
            GameSession.SelectedCarId = _cars.Cars[_carIndex].id;
            Show(MenuPage.Tracks);
        }

        private void ShowCar(int index)
        {
            if (_cars == null || _cars.Cars.Count == 0) return;
            bool changed = index != _carIndex || _carModel == null;
            _carIndex = index;
            CarSpec spec = _cars.Cars[index];

            if (changed)
            {
                if (_carModel != null) Destroy(_carModel);
                if (spec.model != null && turntable != null)
                {
                    _carModel = Instantiate(spec.model, turntable);
                    _carModel.transform.localPosition = Vector3.zero;
                    _carModel.transform.localRotation = Quaternion.identity;
                }
            }

            _carCounter.text = $"{index + 1} / {_cars.Cars.Count}";
            _carName.text = spec.DisplayName;
            _carSub.text = $"{spec.year}  ·  {spec.carClass}  ·  {LayoutName(spec.layout)}";
            _carStats.text =
                $"Power      {spec.peakPowerPS:0} PS @ {spec.peakPowerRpm:0} rpm\n" +
                $"Torque     {spec.PeakTorque:0} N·m @ {spec.peakTorqueRpm:0} rpm\n" +
                $"Weight     {spec.massKg:0} kg  ({spec.frontWeight * 100f:0}/{(1f - spec.frontWeight) * 100f:0})\n" +
                $"Gearbox    {spec.GearCount}-speed\n" +
                $"Top speed  {spec.topSpeedKmh:0} km/h";

            SetBar(0, Mathf.InverseLerp(50f, 550f, spec.peakPowerPS));
            SetBar(1, Mathf.InverseLerp(700f, 1700f, spec.massKg));
            SetBar(2, Mathf.InverseLerp(0.8f, 1.4f, spec.tyreGrip));
            SetBar(3, Mathf.InverseLerp(140f, 330f, spec.topSpeedKmh));
        }

        private void SetBar(int index, float fraction)
        {
            RectTransform fill = _statBars[index].rectTransform;
            fill.anchorMax = new Vector2(Mathf.Clamp(fraction, 0.04f, 1f), 1f);
        }

        private static string LayoutName(DriveLayout layout)
        {
            switch (layout)
            {
                case DriveLayout.FF: return "Front-wheel drive";
                case DriveLayout.FR: return "Rear-wheel drive";
                case DriveLayout.MR: return "Mid-engine RWD";
                default: return "Four-wheel drive";
            }
        }

        private void StartDrive(TrackCatalog.Entry track)
        {
            GameSession.SelectedCarId = _cars.Cars[_carIndex].id;
            GameSession.SelectedTrackScene = track.sceneName;
            SceneManager.LoadScene(track.sceneName);
        }

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
