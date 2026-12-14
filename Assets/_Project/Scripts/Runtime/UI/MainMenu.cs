using System.Collections.Generic;
using System.IO;
using GTR.AI;
using GTR.Career;
using GTR.Race;
using GTR.Rendering;
using GTR.Replays;
using GTR.Vehicles;
using GTR.Weather;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace GTR.UI
{
    /// <summary>
    /// Title screen, Career (pages built by <see cref="CareerMenu"/>), Sandbox mode select (Quick Race, Race Weekend, Time Trial,
    /// Free Run), car select (all roster cars on a turntable), track select, race setup (time of day
    /// and weather for every mode, plus the field for a quick race, and the session lengths for a
    /// race weekend), saved replays and options.
    /// The scene is built by GTR > Build Main Menu; the UI itself is built here in code.
    /// </summary>
    public class MainMenu : MonoBehaviour
    {
        private enum MenuPage { Title, Modes, Cars, Tracks, RaceSetup, Options, Career, Replays }

        [SerializeField] private Camera menuCamera;
        [SerializeField] private RetroCamera retroCamera;
        [SerializeField] private Transform turntable;
        [SerializeField] private float turnSpeed = 24f;
        [SerializeField] private int menuResolution = 360;

        private static readonly Color SolidPanel = new Color(0.04f, 0.06f, 0.12f, 0.94f);

        private CarCatalog _cars;
        private TrackCatalog _tracks;
        private List<TrackCatalog.Entry> _trackList = new List<TrackCatalog.Entry>();
        private RawImage _trackMap;
        private Text _trackMapLabel;
        private Texture2D _trackMapTexture;
        private int _trackMapShown = -2;
        private MenuPage _screen;
        private Canvas _canvas;

        private RectTransform _titlePage, _modePage, _carPage, _trackPage, _setupPage, _optionsPage;
        private MenuList _titleMenu, _modeMenu, _trackMenu, _setupMenu, _driveMenu, _weekendMenu, _optionsMenu;
        private RectTransform _setupPanel, _drivePanel, _weekendPanel;
        private Text _trackHeading, _setupHeading, _setupTrack;
        private TrackCatalog.Entry _pendingTrack;
        private Image _previewTime, _previewWeather;
        private Text _previewTimeLabel, _previewWeatherLabel, _trackMapLength;

        private int _carIndex;
        private GameObject _carModel;
        private CarSpec _carModelSpec;
        private Text _carCounter, _carHint;
        private CarInfoPanel _carInfo;
        private RectTransform _prevArrow, _nextArrow;
        private CareerMenu _career;

        private RectTransform _replaysPage, _replaysRows;
        private MenuList _replaysMenu;
        private Text _replaysInfo;
        private List<ReplayData> _replayFiles = new List<ReplayData>();
        private string _deleteArmed;

        private void Start()
        {
            GameSession.FromMenu = true;
            Time.timeScale = 1f;
            // A weekend left part-way (or finished) ends when the menu comes back.
            RaceWeekend.Clear();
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
            BuildReplays();
            _career = new CareerMenu(this, _canvas, menuCamera);

            // Back from a saved replay: the replays list. Back from a career race (or practice): the career pages.
            if (ReplayRun.ReturnToList)
            {
                ReplayRun.ReturnToList = false;
                OpenReplays();
            }
            else if (CareerRun.Active) OpenCareer();
            else Show(MenuPage.Title);
        }

        // ------------------------------------------------------------ pages

        private RectTransform Page(string name)
        {
            return RetroUI.Rect(_canvas.transform, name, Vector2.zero, Vector2.one);
        }

        private void BuildTitle()
        {
            _titlePage = Page("Title");
            // Logo: the racing stripes at double size, the name, and a gold rule under it.
            RectTransform plate = RetroUI.Box(_titlePage, "Logo Plate", new Vector2(0f, 1f), new Vector2(0f, -10f), new Vector2(330f, 54f));
            RetroUI.SpriteImage(plate, RetroArt.Fade, new Color(0.02f, 0.04f, 0.12f, 0.88f));
            RetroUI.SpriteImage(RetroUI.Box(_titlePage, "Logo Stripes", new Vector2(0f, 1f), new Vector2(12f, -16f), new Vector2(52f, 32f)),
                RetroArt.Stripes, Color.white);
            RectTransform heading = RetroUI.Box(_titlePage, "Logo", new Vector2(0f, 1f), new Vector2(70f, -15f), new Vector2(300f, 40f));
            RetroUI.Label(heading, "REAMAGINED", 30, RetroUI.Accent, TextAnchor.UpperLeft);
            RetroUI.SpriteImage(RetroUI.Box(_titlePage, "Logo Rule", new Vector2(0f, 1f), new Vector2(12f, -50f), new Vector2(300f, 2f)),
                RetroArt.Fade, RetroUI.Accent);
            RetroUI.Label(RetroUI.Box(_titlePage, "Sub", new Vector2(0f, 1f), new Vector2(72f, -53f), new Vector2(300f, 12f)),
                "working title  ·  retro racing", 9, RetroUI.Ink, TextAnchor.UpperLeft);

            // Bottom right, so the car on the turntable stays in view.
            RectTransform panel = RetroUI.Box(_titlePage, "Menu", new Vector2(1f, 0f), new Vector2(-18f, 24f), new Vector2(166f, 113f));
            RetroUI.Frame(panel, RetroUI.PanelColor);
            RectTransform list = RetroUI.Rect(panel, "List", Vector2.zero, Vector2.one, new Vector2(10f, 4f), new Vector2(-6f, -6f));
            _titleMenu = new MenuList(list, menuCamera, 12, 17f)
                .AddAction("Career", OpenCareer).WithIcon(RetroIcon.Trophy, RetroArt.Gold)
                .AddAction("Sandbox", () => Show(MenuPage.Modes)).WithIcon(RetroIcon.Cone, RetroArt.Orange)
                .AddAction("Replays", OpenReplays).WithIcon(RetroIcon.Film)
                .AddAction("Options", () => Show(MenuPage.Options)).WithIcon(RetroIcon.Cog, RetroUI.Dim)
                .AddAction("Quit", Quit).WithIcon(RetroIcon.Power, RetroUI.Red);

            Footer(_titlePage, "Career: level up, win prizes and gift cars     Sandbox: every car and track     Replays: races you saved");
        }

        private void BuildModes()
        {
            _modePage = Page("Modes");
            RetroUI.Heading(_modePage, "SANDBOX");
            RetroUI.Label(RetroUI.Box(_modePage, "Sub", new Vector2(0f, 1f), new Vector2(14f, -28f), new Vector2(300f, 12f)),
                "every car and track, no strings attached", 9, RetroUI.Dim, TextAnchor.UpperLeft);

            RectTransform panel = RetroUI.Box(_modePage, "Menu", new Vector2(1f, 0f), new Vector2(-18f, 24f), new Vector2(166f, 114f));
            RetroUI.Frame(panel, RetroUI.PanelColor);
            RectTransform list = RetroUI.Rect(panel, "List", Vector2.zero, Vector2.one, new Vector2(10f, 4f), new Vector2(-6f, -6f));
            _modeMenu = new MenuList(list, menuCamera, 12, 17f)
                .AddAction("Quick Race", () => PickMode(RaceMode.QuickRace)).WithIcon(RetroIcon.Flag)
                .AddAction("Race Weekend", () => PickMode(RaceMode.Weekend)).WithIcon(RetroIcon.Calendar, RetroArt.Silver)
                .AddAction("Time Trial", () => PickMode(RaceMode.TimeTrial)).WithIcon(RetroIcon.Stopwatch, RetroUI.Green)
                .AddAction("Free Run", () => PickMode(RaceMode.FreeRun)).WithIcon(RetroIcon.Road, RetroUI.Dim)
                .AddAction("Back", () => Show(MenuPage.Title)).WithIcon(RetroIcon.Back, RetroUI.Dim);
            _modeMenu.Selected = GameSession.Mode == RaceMode.FreeRun ? 3
                : GameSession.Mode == RaceMode.TimeTrial ? 2
                : GameSession.Mode == RaceMode.Weekend ? 1
                : 0;

            Footer(_modePage, "Quick Race: AI opponents    Race Weekend: practice, qualify, race    Time Trial: ghost");
        }

        private void PickMode(RaceMode mode)
        {
            CareerRun.Clear();
            RaceWeekend.Clear();
            GameSession.Mode = mode;
            Show(MenuPage.Cars);
        }

        private static string ModeName(RaceMode mode)
        {
            switch (mode)
            {
                case RaceMode.QuickRace: return "QUICK RACE";
                case RaceMode.Weekend: return "RACE WEEKEND";
                case RaceMode.TimeTrial: return "TIME TRIAL";
                default: return "FREE RUN";
            }
        }

        private void BuildCars()
        {
            _carPage = Page("Cars");
            RetroUI.Heading(_carPage, "SELECT CAR");
            _carCounter = RetroUI.Label(RetroUI.Box(_carPage, "Counter", new Vector2(0f, 1f), new Vector2(14f, -28f), new Vector2(200f, 12f)),
                string.Empty, 9, RetroUI.Dim, TextAnchor.UpperLeft);

            _carInfo = new CarInfoPanel(_carPage);

            _prevArrow = RetroUI.Box(_carPage, "Prev", new Vector2(0f, 0.5f), new Vector2(10f, 0f), new Vector2(18f, 28f));
            _prevArrow.pivot = new Vector2(0f, 0.5f);
            RetroUI.Icon(_prevArrow, RetroIcon.ArrowLeft, new Vector2(0.5f, 0.5f), Vector2.zero, RetroUI.Accent, 2f);
            // Just left of the info panel (160 wide, 10 from the right edge).
            _nextArrow = RetroUI.Box(_carPage, "Next", new Vector2(1f, 0.5f), new Vector2(-174f, 0f), new Vector2(18f, 28f));
            _nextArrow.pivot = new Vector2(1f, 0.5f);
            RetroUI.Icon(_nextArrow, RetroIcon.ArrowRight, new Vector2(0.5f, 0.5f), Vector2.zero, RetroUI.Accent, 2f);

            _carHint = Footer(_carPage, "< >  change car     ENTER  choose     ESC  back");
        }

        private void BuildTracks()
        {
            _trackPage = Page("Tracks");
            _trackHeading = RetroUI.Heading(_trackPage, "SELECT TRACK");

            List<TrackCatalog.Entry> available = new List<TrackCatalog.Entry>();
            if (_tracks != null)
                foreach (TrackCatalog.Entry entry in _tracks.Tracks)
                    if (Application.CanStreamedLevelBeLoaded(entry.sceneName)) available.Add(entry);

            float height = 18f + 15f * (available.Count + 1);
            RectTransform panel = RetroUI.Box(_trackPage, "List", new Vector2(0f, 1f), new Vector2(14f, -34f), new Vector2(250f, height));
            RetroUI.Frame(panel, SolidPanel);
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
            _trackList = available;

            // Track map of the highlighted layout, on the right.
            RectTransform mapBox = RetroUI.Box(_trackPage, "Map", new Vector2(1f, 1f), new Vector2(-14f, -34f), new Vector2(118f, 146f));
            mapBox.pivot = new Vector2(1f, 1f);
            RetroUI.Frame(mapBox, SolidPanel);
            RectTransform mapRect = RetroUI.Rect(mapBox, "Outline", Vector2.zero, Vector2.one, new Vector2(7f, 34f), new Vector2(-7f, -7f));
            _trackMap = mapRect.gameObject.AddComponent<RawImage>();
            _trackMap.raycastTarget = false;
            _trackMapLabel = RetroUI.Label(RetroUI.Rect(mapBox, "Caption", Vector2.zero, new Vector2(1f, 0f), new Vector2(6f, 18f), new Vector2(-6f, 32f)),
                string.Empty, 8, RetroUI.Ink, TextAnchor.MiddleCenter);
            RetroUI.Icon(mapBox, RetroIcon.Flag, new Vector2(0f, 0f), new Vector2(30f, 4f), RetroUI.Ink);
            _trackMapLength = RetroUI.Label(RetroUI.Rect(mapBox, "Length", Vector2.zero, new Vector2(1f, 0f), new Vector2(48f, 3f), new Vector2(-6f, 17f)),
                string.Empty, 8, RetroUI.Accent, TextAnchor.MiddleLeft);
            _trackMapShown = -2;

            Footer(_trackPage, "ENTER  choose     ESC  back");
        }

        private void UpdateTrackMap()
        {
            if (_trackMap == null) return;
            int index = _trackMenu.Selected < _trackList.Count ? _trackMenu.Selected : -1;
            if (index == _trackMapShown) return;
            _trackMapShown = index;
            TrackCatalog.Entry entry = index >= 0 ? _trackList[index] : null;
            Vector2[] outline = entry != null ? entry.outline : null;
            _trackMap.enabled = outline != null && outline.Length > 3;
            _trackMapLabel.text = entry != null ? entry.displayName.ToUpperInvariant() : string.Empty;
            _trackMapLength.text = entry != null && entry.lengthKm > 0f ? $"{entry.lengthKm:0.00} km" : string.Empty;
            if (!_trackMap.enabled) return;

            const int size = 104;
            _trackMapTexture = RetroArt.TrackMap(outline, size, _trackMapTexture);
            _trackMap.texture = _trackMapTexture;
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
            _setupHeading = RetroUI.Heading(_setupPage, "QUICK RACE");
            _setupTrack = RetroUI.Label(RetroUI.Box(_setupPage, "Track", new Vector2(0f, 1f), new Vector2(14f, -28f), new Vector2(300f, 12f)),
                string.Empty, 9, RetroUI.Dim, TextAnchor.UpperLeft);

            // Quick race: the field, then the conditions.
            _setupPanel = RetroUI.Box(_setupPage, "List", new Vector2(0f, 1f), new Vector2(14f, -44f), new Vector2(240f, 157f));
            RetroUI.Frame(_setupPanel, SolidPanel);
            RectTransform list = RetroUI.Rect(_setupPanel, "Rows", Vector2.zero, Vector2.one, new Vector2(10f, 6f), new Vector2(-6f, -8f));
            _setupMenu = new MenuList(list, menuCamera, 10, 13f)
                .AddOption("Opponents", () => GameSession.Opponents.ToString(),
                    d => GameSession.Opponents = Wrap(GameSession.Opponents + d, 1, GameSession.MaxOpponents)).WithIcon(RetroIcon.Helmet, RetroUI.Red)
                .AddOption("Laps", () => GameSession.Laps.ToString(),
                    d => GameSession.Laps = Wrap(GameSession.Laps + d, 1, GameSession.MaxLaps)).WithIcon(RetroIcon.Flag)
                .AddOption("AI difficulty", () => AISkill.Label(GameSession.Difficulty),
                    d => GameSession.Difficulty = (AIDifficulty)Wrap((int)GameSession.Difficulty + d, 0, 3)).WithIcon(RetroIcon.Star, RetroArt.Gold)
                .AddOption("Opponent cars", () => FieldName(GameSession.Field),
                    d => GameSession.Field = (FieldChoice)Wrap((int)GameSession.Field + d, 0, 2)).WithIcon(RetroIcon.Car, RetroArt.Silver)
                .AddOption("Start from", () => GridName(GameSession.Grid),
                    d => GameSession.Grid = (GridStart)Wrap((int)GameSession.Grid + d, 0, 2)).WithIcon(RetroIcon.Road, RetroUI.Dim);
            AddConditions(_setupMenu)
                .AddAction("Start race", () => { if (_pendingTrack != null) StartDrive(_pendingTrack); }).WithIcon(RetroIcon.Flag, RetroUI.Green)
                .AddAction("Back", () => Show(MenuPage.Tracks)).WithIcon(RetroIcon.Back, RetroUI.Dim);

            // Race weekend: the sessions, the race and its field, then the conditions.
            _weekendPanel = RetroUI.Box(_setupPage, "Weekend", new Vector2(0f, 1f), new Vector2(14f, -44f), new Vector2(240f, 164f));
            RetroUI.Frame(_weekendPanel, SolidPanel);
            RectTransform weekendRows = RetroUI.Rect(_weekendPanel, "Rows", Vector2.zero, Vector2.one, new Vector2(10f, 6f), new Vector2(-6f, -8f));
            _weekendMenu = new MenuList(weekendRows, menuCamera, 10, 12.5f)
                .AddOption("Practice", () => Minutes(GameSession.PracticeMinutes),
                    d => GameSession.PracticeMinutes = GameSession.StepChoice(RaceWeekend.PracticeChoices, GameSession.PracticeMinutes, d)).WithIcon(RetroIcon.Wheel)
                .AddOption("Qualifying", () => Minutes(GameSession.QualifyingMinutes),
                    d => GameSession.QualifyingMinutes = GameSession.StepChoice(RaceWeekend.QualifyingChoices, GameSession.QualifyingMinutes, d)).WithIcon(RetroIcon.Stopwatch, RetroUI.Green)
                .AddOption("Race laps", () => GameSession.Laps.ToString(),
                    d => GameSession.Laps = Wrap(GameSession.Laps + d, 1, GameSession.MaxLaps)).WithIcon(RetroIcon.Flag)
                .AddOption("Opponents", () => GameSession.Opponents.ToString(),
                    d => GameSession.Opponents = Wrap(GameSession.Opponents + d, 1, GameSession.MaxOpponents)).WithIcon(RetroIcon.Helmet, RetroUI.Red)
                .AddOption("AI difficulty", () => AISkill.Label(GameSession.Difficulty),
                    d => GameSession.Difficulty = (AIDifficulty)Wrap((int)GameSession.Difficulty + d, 0, 3)).WithIcon(RetroIcon.Star, RetroArt.Gold)
                .AddOption("Opponent cars", () => FieldName(GameSession.Field),
                    d => GameSession.Field = (FieldChoice)Wrap((int)GameSession.Field + d, 0, 2)).WithIcon(RetroIcon.Car, RetroArt.Silver);
            AddConditions(_weekendMenu)
                .AddAction("Start weekend", () => { if (_pendingTrack != null) StartDrive(_pendingTrack); }).WithIcon(RetroIcon.Flag, RetroUI.Green)
                .AddAction("Back", () => Show(MenuPage.Tracks)).WithIcon(RetroIcon.Back, RetroUI.Dim);

            // Time Trial and Free Run: just the conditions.
            _drivePanel = RetroUI.Box(_setupPage, "Conditions", new Vector2(0f, 1f), new Vector2(14f, -44f), new Vector2(240f, 104f));
            RetroUI.Frame(_drivePanel, SolidPanel);
            RectTransform rows = RetroUI.Rect(_drivePanel, "Rows", Vector2.zero, Vector2.one, new Vector2(10f, 6f), new Vector2(-6f, -8f));
            _driveMenu = AddConditions(new MenuList(rows, menuCamera, 11, 15f))
                .AddAction("Start", () => { if (_pendingTrack != null) StartDrive(_pendingTrack); }).WithIcon(RetroIcon.Flag, RetroUI.Green)
                .AddAction("Back", () => Show(MenuPage.Tracks)).WithIcon(RetroIcon.Back, RetroUI.Dim);

            // Conditions preview on the right: big sky and weather pictures for the choices on the left.
            RectTransform preview = RetroUI.Box(_setupPage, "Preview", new Vector2(1f, 1f), new Vector2(-14f, -44f), new Vector2(132f, 88f));
            RetroUI.Frame(preview, SolidPanel);
            RetroUI.Label(RetroUI.Rect(preview, "Title", new Vector2(0f, 1f), Vector2.one, new Vector2(8f, -15f), new Vector2(-6f, -3f)),
                "CONDITIONS", 8, RetroUI.Accent, TextAnchor.MiddleLeft);
            _previewTime = RetroUI.Icon(preview, RetroIcon.Sun, new Vector2(0.27f, 0.58f), Vector2.zero, Color.white, 3f);
            _previewTime.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            _previewWeather = RetroUI.Icon(preview, RetroIcon.Cloud, new Vector2(0.73f, 0.58f), Vector2.zero, Color.white, 3f);
            _previewWeather.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            _previewTimeLabel = RetroUI.Label(RetroUI.Rect(preview, "Time", Vector2.zero, new Vector2(0.5f, 0f), new Vector2(2f, 4f), new Vector2(0f, 16f)),
                string.Empty, 8, RetroUI.Ink, TextAnchor.MiddleCenter);
            _previewWeatherLabel = RetroUI.Label(RetroUI.Rect(preview, "Weather", new Vector2(0.5f, 0f), new Vector2(1f, 0f), new Vector2(0f, 4f), new Vector2(-2f, 16f)),
                string.Empty, 8, RetroUI.Ink, TextAnchor.MiddleCenter);

            Footer(_setupPage, "< >  change     ENTER  start     ESC  back");
        }

        private static MenuList AddConditions(MenuList menu)
        {
            return menu
                .AddOption("Time of day", () => WeatherSystem.Name(GameSession.TimeOfDay),
                    d => GameSession.TimeOfDay = (TimeOfDay)Wrap((int)GameSession.TimeOfDay + d, 0, (int)TimeOfDay.Random))
                .WithIcon(() => RetroArt.TimeIcon(GameSession.TimeOfDay), () => RetroArt.TimeColor(RetroArt.TimeIcon(GameSession.TimeOfDay)))
                .AddOption("Weather", () => WeatherSystem.Name(GameSession.Weather),
                    d => GameSession.Weather = (WeatherKind)Wrap((int)GameSession.Weather + d, 0, (int)WeatherKind.Random))
                .WithIcon(() => GameSession.Weather == WeatherKind.Dry ? RetroIcon.Sun : RetroArt.WeatherIcon(GameSession.Weather),
                    () => GameSession.Weather == WeatherKind.Dry ? RetroArt.Gold : RetroArt.WeatherColor(GameSession.Weather))
                .AddOption("Time passing", () => GameSession.ClockSpeedIndex == 0 ? "Off" : $"{GameSession.ClockSpeed:0}x",
                    d => GameSession.ClockSpeedIndex = Wrap(GameSession.ClockSpeedIndex + d, 0, GameSession.ClockSpeeds.Length - 1))
                .WithIcon(RetroIcon.Stopwatch, RetroUI.Dim)
                .AddOption("Changing weather", () => GameSession.ChangingWeather ? "On" : "Off",
                    _ => GameSession.ChangingWeather = !GameSession.ChangingWeather)
                .WithIcon(RetroIcon.Cloud, RetroUI.Dim);
        }

        private void UpdatePreview()
        {
            if (_previewTime == null) return;
            RetroIcon sky = RetroArt.TimeIcon(GameSession.TimeOfDay);
            RetroUI.SetIcon(_previewTime, sky, 3f);
            _previewTime.color = RetroArt.TimeColor(sky);
            WeatherKind kind = GameSession.Weather;
            RetroUI.SetIcon(_previewWeather, kind == WeatherKind.Dry ? RetroIcon.Sun : RetroArt.WeatherIcon(kind), 3f);
            _previewWeather.color = kind == WeatherKind.Dry ? RetroArt.Gold : RetroArt.WeatherColor(kind);
            // A dry day shows the sun once, not twice: the weather side says "Clear" with a dim sun.
            if (kind == WeatherKind.Dry && sky == RetroIcon.Sun) _previewWeather.color = RetroArt.Gold * new Color(1f, 1f, 1f, 0.35f);
            _previewTimeLabel.text = WeatherSystem.Name(GameSession.TimeOfDay);
            _previewWeatherLabel.text = WeatherSystem.Name(kind);
        }

        private MenuList SetupMenu =>
            GameSession.Mode == RaceMode.QuickRace ? _setupMenu
            : GameSession.Mode == RaceMode.Weekend ? _weekendMenu
            : _driveMenu;

        private static string Minutes(int minutes) => minutes <= 0 ? "Off" : $"{minutes} min";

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
            RetroUI.Heading(_optionsPage, "OPTIONS");

            RectTransform panel = RetroUI.Box(_optionsPage, "List", new Vector2(0f, 1f), new Vector2(14f, -34f), new Vector2(240f, 184f));
            RetroUI.Frame(panel, SolidPanel);
            RectTransform list = RetroUI.Rect(panel, "Rows", Vector2.zero, Vector2.one, new Vector2(10f, 6f), new Vector2(-6f, -8f));

            DrivingAssists aids = GameSession.Assists.Clone();
            void Save() => GameSession.Assists = aids.Clone();
            _optionsMenu = new MenuList(list, menuCamera, 11, 15f)
                .AddOption("Gearbox", () => aids.automaticGearbox ? "Auto" : "Manual", _ => { aids.automaticGearbox = !aids.automaticGearbox; Save(); }).WithIcon(RetroIcon.Gearbox)
                .AddOption("ABS", () => OnOff(aids.abs), _ => { aids.abs = !aids.abs; Save(); }).WithIcon(RetroIcon.Wheel, RetroArt.Orange)
                .AddOption("Traction control", () => OnOff(aids.tractionControl), _ => { aids.tractionControl = !aids.tractionControl; Save(); }).WithIcon(RetroIcon.Car, RetroArt.Orange)
                .AddOption("Stability control", () => OnOff(aids.stabilityControl), _ => { aids.stabilityControl = !aids.stabilityControl; Save(); }).WithIcon(RetroIcon.Road, RetroArt.Orange)
                .AddOption("Picture", () => GameSession.VerticalResolution >= 480 ? "Sharp (480)" : "Classic (240)",
                    _ => GameSession.VerticalResolution = GameSession.VerticalResolution >= 480 ? 240 : 480).WithIcon(RetroIcon.Monitor, RetroArt.Silver)
                .AddOption("In-car mirrors", () => OnOff(GameSession.Mirrors), _ => GameSession.Mirrors = !GameSession.Mirrors).WithIcon(RetroIcon.Car, RetroArt.Silver)
                .AddOption("Music volume", () => Volume(GameSession.MusicVolume), d => GameSession.MusicVolume = Mathf.Clamp(GameSession.MusicVolume + d, 0, 10)).WithIcon(RetroIcon.Note, RetroUI.Green)
                .AddOption("Sound volume", () => Volume(GameSession.EffectsVolume), d => GameSession.EffectsVolume = Mathf.Clamp(GameSession.EffectsVolume + d, 0, 10)).WithIcon(RetroIcon.Speaker, RetroUI.Green)
                .AddOption("Music in races", () => OnOff(GameSession.RaceMusic), _ => GameSession.RaceMusic = !GameSession.RaceMusic).WithIcon(RetroIcon.Note, RetroUI.Dim)
                .AddAction("Open photos folder", () => OpenFolder(PhotoMode.Folder)).WithIcon(RetroIcon.Camera)
                .AddAction("Back", () => Show(MenuPage.Title)).WithIcon(RetroIcon.Back, RetroUI.Dim);

            Footer(_optionsPage, "< >  change     ESC  back");
        }

        private static string Volume(int v) => v == 0 ? "Off" : new string('|', v) + new string('.', 10 - v);

        private static void OpenFolder(string path)
        {
            try
            {
                Directory.CreateDirectory(path);
                Application.OpenURL("file://" + path.Replace('\\', '/'));
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"GTR: couldn't open {path}: {e.Message}");
            }
        }

        // ------------------------------------------------------------ replays

        private void BuildReplays()
        {
            _replaysPage = Page("Replays");
            RetroUI.Heading(_replaysPage, "REPLAYS");
            RetroUI.Label(RetroUI.Box(_replaysPage, "Sub", new Vector2(0f, 1f), new Vector2(14f, -28f), new Vector2(340f, 12f)),
                "save one from a replay's menu (ESC while watching)", 9, RetroUI.Dim, TextAnchor.UpperLeft);

            RectTransform panel = RetroUI.Box(_replaysPage, "List", new Vector2(0f, 1f), new Vector2(14f, -44f), new Vector2(330f, 176f));
            RetroUI.Frame(panel, SolidPanel);
            _replaysRows = RetroUI.Rect(panel, "Rows", Vector2.zero, Vector2.one, new Vector2(10f, 18f), new Vector2(-6f, -6f));
            _replaysInfo = RetroUI.Label(RetroUI.Rect(panel, "Info", Vector2.zero, new Vector2(1f, 0f), new Vector2(10f, 4f), new Vector2(-6f, 16f)),
                string.Empty, 8, RetroUI.Dim, TextAnchor.MiddleLeft);
            _replaysMenu = new MenuList(_replaysRows, menuCamera, 9, 13f);

            Footer(_replaysPage, "ENTER  watch     DEL / X  delete     ESC  back");
        }

        /// <summary>Lists the saved replays, newest first.</summary>
        private void OpenReplays()
        {
            _replayFiles = ReplayData.List();
            _deleteArmed = null;
            for (int i = _replaysRows.childCount - 1; i >= 0; i--)
            {
                GameObject row = _replaysRows.GetChild(i).gameObject;
                row.SetActive(false);
                Destroy(row);
            }
            _replaysMenu = new MenuList(_replaysRows, menuCamera, 9, 13f) { MaxVisible = 11 };
            foreach (ReplayData replay in _replayFiles)
            {
                ReplayData r = replay;
                string when = r.Recorded.ToString("dd MMM HH:mm");
                string label = $"{when}   {r.TrackName}  ·  {r.Title}  ·  {ReplayLength(r.Duration)}";
                _replaysMenu.AddDynamicAction(() => _deleteArmed == r.FilePath ? "Press DEL / X again to delete" : label, () => WatchReplay(r))
                    .WithIcon(() => _deleteArmed == r.FilePath ? RetroIcon.Power : RetroIcon.Film, () => _deleteArmed == r.FilePath ? RetroUI.Red : RetroUI.Ink);
            }
            if (_replayFiles.Count == 0) _replaysMenu.AddAction("No saved replays yet", null, () => false);
            _replaysMenu.AddAction("Back", () => Show(MenuPage.Title));
            _replaysMenu.SelectFirst();
            _replaysInfo.text = _replayFiles.Count > 0 ? $"{_replayFiles.Count} saved  ·  {ReplayData.Folder}" : string.Empty;
            Show(MenuPage.Replays);
        }

        private static string ReplayLength(float seconds)
        {
            int s = Mathf.Max(0, Mathf.RoundToInt(seconds));
            return $"{s / 60}:{s % 60:00}";
        }

        private void WatchReplay(ReplayData header)
        {
            ReplayData data = ReplayData.Load(header.FilePath);
            if (data == null || data.Count < 2)
            {
                _replaysInfo.text = "That replay couldn't be read.";
                return;
            }
            if (!Application.CanStreamedLevelBeLoaded(data.TrackScene))
            {
                _replaysInfo.text = $"{data.TrackName} isn't in this build of the game.";
                return;
            }
            ReplayRun.Pending = data;
            SceneManager.LoadScene(data.TrackScene);
        }

        private void TickReplays()
        {
            _replaysMenu.Tick();
            int selected = _replaysMenu.Selected;
            bool delete = (UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.deleteKey.wasPressedThisFrame)
                          || (UnityEngine.InputSystem.Gamepad.current != null && UnityEngine.InputSystem.Gamepad.current.buttonWest.wasPressedThisFrame);
            if (delete && selected >= 0 && selected < _replayFiles.Count)
            {
                string path = _replayFiles[selected].FilePath;
                if (_deleteArmed == path)
                {
                    ReplayData.Delete(path);
                    OpenReplays();
                    _replaysMenu.Selected = Mathf.Clamp(selected, 0, Mathf.Max(0, _replaysMenu.Count - 1));
                    _replaysMenu.Refresh();
                }
                else _deleteArmed = path;
            }
            else if (_deleteArmed != null && (MenuInput.Up || MenuInput.Down)) _deleteArmed = null;
            if (MenuInput.Back) Show(MenuPage.Title);
        }

        public static Text Footer(RectTransform page, string text) => RetroUI.Footer(page, text);

        private static string OnOff(bool value) => value ? "On" : "Off";

        // ------------------------------------------------------------ preview hooks

        /// <summary>For automated screenshots: jump to a page, optionally showing one car.</summary>
        public void PreviewPage(string page, int carIndex = -1)
        {
            if (page.StartsWith("career"))
            {
                OpenCareer();
                _career.Preview(page);
                return;
            }
            if (carIndex >= 0) ShowCar(carIndex);
            switch (page)
            {
                case "modes": Show(MenuPage.Modes); break;
                case "cars": Show(MenuPage.Cars); break;
                case "tracks": Show(MenuPage.Tracks); break;
                case "race":
                case "weekend":
                case "drive":
                    if (page == "race") GameSession.Mode = RaceMode.QuickRace;
                    else if (page == "weekend") GameSession.Mode = RaceMode.Weekend;
                    else if (GameSession.Mode == RaceMode.QuickRace || GameSession.Mode == RaceMode.Weekend) GameSession.Mode = RaceMode.TimeTrial;
                    if (_pendingTrack == null && _tracks != null && _tracks.Tracks.Count > 0)
                    {
                        _pendingTrack = _tracks.Tracks[0];
                        foreach (TrackCatalog.Entry t in _tracks.Tracks)
                            if (t.sceneName == GameSession.SelectedTrackScene) _pendingTrack = t;
                    }
                    Show(MenuPage.RaceSetup);
                    break;
                case "options": Show(MenuPage.Options); break;
                case "replays": OpenReplays(); break;
                default: Show(MenuPage.Title); break;
            }
        }

        public int CarCount => _cars != null ? _cars.Cars.Count : 0;
        public Transform Turntable => turntable;
        public CareerMenu CareerPages => _career;

        // ------------------------------------------------------------ career hooks

        private void OpenCareer()
        {
            Show(MenuPage.Career);
            _career.Open();
        }

        /// <summary>Leaves the career pages for the title screen.</summary>
        public void BackToTitle()
        {
            CareerRun.Clear();
            Show(MenuPage.Title);
            _titleMenu.Selected = 0;
            _titleMenu.Refresh();
        }

        /// <summary>Puts a car on the turntable (null hides it).</summary>
        public void DisplayCar(CarSpec spec)
        {
            if (spec == null)
            {
                if (_carModel != null) _carModel.SetActive(false);
                return;
            }
            if (spec != _carModelSpec || _carModel == null)
            {
                if (_carModel != null) Destroy(_carModel);
                _carModel = null;
                _carModelSpec = spec;
                if (spec.model != null && turntable != null)
                {
                    _carModel = Instantiate(spec.model, turntable);
                    _carModel.transform.localPosition = Vector3.zero;
                    _carModel.transform.localRotation = Quaternion.identity;
                }
            }
            if (_carModel != null) _carModel.SetActive(true);
        }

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
            _replaysPage.gameObject.SetActive(screen == MenuPage.Replays);
            _career?.SetVisible(screen == MenuPage.Career);

            _trackHeading.text = $"SELECT TRACK  ·  {ModeName(GameSession.Mode)}";
            if (_pendingTrack != null) _setupTrack.text = _pendingTrack.displayName;
            _setupHeading.text = ModeName(GameSession.Mode);
            bool quickRace = GameSession.Mode == RaceMode.QuickRace;
            bool weekend = GameSession.Mode == RaceMode.Weekend;
            _setupPanel.gameObject.SetActive(quickRace);
            _weekendPanel.gameObject.SetActive(weekend);
            _drivePanel.gameObject.SetActive(!quickRace && !weekend);

            // The car stays on the turntable behind every page except options. The career pages pick their own.
            if (screen != MenuPage.Options && screen != MenuPage.Career) ShowCar(_carIndex);
            if (_carModel != null && screen != MenuPage.Career) _carModel.SetActive(screen != MenuPage.Options);

            _titleMenu.Refresh();
            _modeMenu.Refresh();
            _trackMenu.Refresh();
            _setupMenu.Refresh();
            _driveMenu.Refresh();
            _weekendMenu.Refresh();
            _optionsMenu.Refresh();
            _replaysMenu.Refresh();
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
                    UpdatePreview();
                    if (MenuInput.Back) Show(MenuPage.Tracks);
                    break;
                case MenuPage.Cars:
                    TickCars();
                    break;
                case MenuPage.Tracks:
                    _trackMenu.Tick();
                    UpdateTrackMap();
                    if (MenuInput.Back) Show(MenuPage.Cars);
                    break;
                case MenuPage.Options:
                    _optionsMenu.Tick();
                    if (MenuInput.Back) Show(MenuPage.Title);
                    break;
                case MenuPage.Career:
                    _career.Tick();
                    break;
                case MenuPage.Replays:
                    TickReplays();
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
            _carIndex = index;
            CarSpec spec = _cars.Cars[index];
            DisplayCar(spec);
            _carCounter.text = $"{index + 1} / {_cars.Cars.Count}";
            _carInfo.Show(spec);
        }

        private void StartDrive(TrackCatalog.Entry track)
        {
            GameSession.SelectedCarId = _cars.Cars[_carIndex].id;
            GameSession.SelectedTrackScene = track.sceneName;
            if (GameSession.Mode == RaceMode.Weekend) RaceWeekend.Begin(RacePlan.FromSandbox(true));
            else RaceWeekend.Clear();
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
