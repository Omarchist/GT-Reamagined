using System.Collections.Generic;
using GTR.AI;
using GTR.Cameras;
using GTR.Input;
using GTR.Rendering;
using GTR.Tracks;
using GTR.UI;
using GTR.Vehicles;
using GTR.Weather;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GTR.Race
{
    /// <summary>
    /// Runs a drive on a track scene in the mode picked in Sandbox: Free Run, Time Trial (with the
    /// best-lap ghost) or Quick Race (AI opponents on a grid, run by a <see cref="RaceDirector"/>).
    /// Puts the player's chosen car on the track, wires up the camera, HUD and lap timer, and
    /// handles reset, camera changes, the pause menu and the results screen.
    /// The scene builders place one of these with a default car, so any track scene can be
    /// played straight from the editor (in Free Run).
    /// </summary>
    public class RaceSession : MonoBehaviour
    {
        [SerializeField] private ChaseCamera chaseCamera;
        [SerializeField] private RetroCamera retroCamera;
        [Tooltip("Car placed in the scene by the builder. Replaced if the player picked another one.")]
        [SerializeField] private VehicleController placedCar;

        private VehicleController _car;
        private PlayerDriverInput _input;
        private TrackInfo _track;
        private LapTimer _laps;
        private RaceHud _hud;
        private Camera _camera;

        private Canvas _pauseCanvas;
        private MenuList _pauseMenu;
        private bool _paused;

        private RaceMode _mode;
        private RaceDirector _director;
        private GhostRunner _ghost;
        private RaceResults _results;
        private WeatherSystem _weather;
        private readonly List<VehicleController> _field = new List<VehicleController>();

        public VehicleController Car => _car;
        public RaceMode Mode => _mode;
        public RaceDirector Director => _director;
        public GhostRunner Ghost => _ghost;
        public RaceResults Results => _results;
        public WeatherSystem Weather => _weather;

        private void Start()
        {
            _camera = chaseCamera != null ? chaseCamera.GetComponent<Camera>() : Camera.main;
            if (retroCamera != null) retroCamera.VerticalResolution = GameSession.VerticalResolution;

            _track = FindAnyObjectByType<TrackInfo>();
            _mode = GameSession.FromMenu ? GameSession.Mode : RaceMode.FreeRun;
            if (_track == null || _track.Centreline.Length < 8) _mode = RaceMode.FreeRun;

            List<Pose> grid = null;
            int playerSlot = 0;
            if (_mode == RaceMode.QuickRace)
            {
                int cars = GameSession.Opponents + 1;
                grid = RaceDirector.GridSlots(_track, cars);
                var random = new System.Random(System.Environment.TickCount);
                playerSlot = GameSession.Grid == GridStart.Pole ? 0
                    : GameSession.Grid == GridStart.Back ? cars - 1
                    : random.Next(cars);
            }

            if (grid != null) SpawnPlayer(grid[playerSlot].position, grid[playerSlot].rotation);
            else SpawnPlayer(null, null);

            _laps = gameObject.AddComponent<LapTimer>();
            if (_track != null) _laps.Begin(_track, _car.transform, _car.Spec.id);

            string trackName = _track != null ? _track.DisplayName : SceneManager.GetActiveScene().name;
            _hud = new GameObject("HUD").AddComponent<RaceHud>();
            _hud.Build(_camera, _car, _track != null ? _laps : null, trackName);

            // Time of day and weather: what was picked in the menu, or the scene's own settings
            // when the track is played straight from the editor.
            _weather = FindAnyObjectByType<WeatherSystem>();
            if (_weather == null) _weather = gameObject.AddComponent<WeatherSystem>();
            if (GameSession.FromMenu)
                _weather.Configure(GameSession.TimeOfDay, GameSession.Weather, GameSession.ClockSpeed, GameSession.ChangingWeather, System.Environment.TickCount);
            _weather.Announce += text => _hud.ShowMessage(text, 3f);
            _hud.SetConditions(_weather);

            switch (_mode)
            {
                case RaceMode.QuickRace:
                    StartRace(grid, playerSlot);
                    break;
                case RaceMode.TimeTrial:
                    _ghost = gameObject.AddComponent<GhostRunner>();
                    _ghost.Begin(_laps, _car, _track.DisplayName);
                    _ghost.Visible = GameSession.ShowGhost;
                    _hud.SetMode("TIME TRIAL");
                    _hud.ShowMessage(_ghost.Best != null ? $"GHOST  {LapTimer.Format(_ghost.Best.LapTime)}" : "GO!", 2f);
                    break;
                default:
                    _hud.ShowMessage("GO!", 1.5f);
                    break;
            }
        }

        // ------------------------------------------------------------ quick race

        private void StartRace(List<Pose> grid, int playerSlot)
        {
            CarCatalog catalog = CarCatalog.Load();
            var random = new System.Random(System.Environment.TickCount ^ 0x5f3759df);
            int opponents = grid.Count - 1;
            List<CarSpec> field = catalog != null
                ? RaceDirector.PickField(catalog, _car.Spec, GameSession.Field, opponents, _track, random)
                : new List<CarSpec>();

            var entrants = new List<RaceEntrant>();
            _field.Clear();
            _field.Add(_car);
            entrants.Add(new RaceEntrant { Name = "YOU", Car = _car, Laps = _laps, IsPlayer = true, GridSlot = playerSlot });

            AISkill skill = AISkill.For(GameSession.Difficulty);
            int nameOffset = random.Next(64);
            int aiIndex = 0;
            for (int slot = 0; slot < grid.Count && aiIndex < field.Count; slot++)
            {
                if (slot == playerSlot) continue;
                CarSpec spec = field[aiIndex];
                var assists = new DrivingAssists { abs = true, tractionControl = true, stabilityControl = true, automaticGearbox = true };
                VehicleController car = CarFactory.Build(spec, grid[slot].position, grid[slot].rotation, false, assists);
                car.name = $"AI {aiIndex + 1} {spec.DisplayName}";

                var driver = car.gameObject.AddComponent<AIDriver>();
                driver.Setup(car, _track, skill.Varied(random), _field, random.Next());
                var laps = car.gameObject.AddComponent<LapTimer>();
                laps.Begin(_track, car.transform, null);
                driver.ResetToTrack += _ => laps.Invalidate();

                _field.Add(car);
                entrants.Add(new RaceEntrant
                {
                    Name = RaceDirector.DriverName(nameOffset + aiIndex),
                    Car = car,
                    Laps = laps,
                    Driver = driver,
                    GridSlot = slot,
                });
                aiIndex++;
            }

            _director = gameObject.AddComponent<RaceDirector>();
            _director.Announce += text => _hud.ShowMessage(text, text == "GO!" ? 1.5f : 0.9f);
            _director.PlayerFinished += OnPlayerFinished;
            _director.Begin(_track, entrants, GameSession.Laps);
            _hud.SetRace(_director);
        }

        private void OnPlayerFinished(RaceEntrant player)
        {
            _hud.ShowMessage(player.Position == 1 ? "YOU WIN!" : $"FINISHED  P{player.Position}", 3f);

            // The car drives itself back round while the results are up.
            AISkill easy = AISkill.For(AIDifficulty.Easy);
            easy.grip *= 0.8f;
            player.Driver = Autopilot(easy);

            Invoke(nameof(ShowResults), 2.5f);
        }

        /// <summary>Hands the player's car to an AI driver (cool-down lap, demos, automated screenshots).</summary>
        public AIDriver Autopilot(AISkill skill)
        {
            if (_track == null) return null;
            // The same aids the AI cars use (not saved as the player's settings).
            _car.Assists = new DrivingAssists { abs = true, tractionControl = true, stabilityControl = true, automaticGearbox = true };
            AIDriver driver = _car.GetComponent<AIDriver>();
            if (driver == null) driver = _car.gameObject.AddComponent<AIDriver>();
            driver.Setup(_car, _track, skill, _field.Count > 0 ? _field : null, 7);
            return driver;
        }

        private void ShowResults()
        {
            if (_results != null || _director == null) return;
            _hud.SetVisible(false);
            _results = new GameObject("Results").AddComponent<RaceResults>();
            _results.Build(_camera, _director, _track.DisplayName, Restart, ExitToMenu);
        }

        // ------------------------------------------------------------ player

        private void SpawnPlayer(Vector3? at, Quaternion? facing)
        {
            CarCatalog catalog = CarCatalog.Load();
            CarSpec wanted = catalog != null ? catalog.Find(GameSession.SelectedCarId) : null;
            if (wanted == null && placedCar != null) wanted = placedCar.Spec;
            if (wanted == null && catalog != null) wanted = catalog.Find(CarCatalog.DefaultCarId);

            Vector3 position = at ?? (placedCar != null ? placedCar.transform.position : transform.position);
            Quaternion rotation = facing ?? (placedCar != null ? placedCar.transform.rotation : transform.rotation);

            if (placedCar != null && placedCar.Spec == wanted)
            {
                _car = placedCar;
                _car.Assists = GameSession.Assists.Clone();
                if (at.HasValue) _car.Teleport(position, rotation);
            }
            else
            {
                if (placedCar != null)
                {
                    placedCar.gameObject.SetActive(false); // out of the physics scene right away
                    Destroy(placedCar.gameObject);
                }
                _car = CarFactory.Build(wanted, position, rotation, true, GameSession.Assists.Clone());
            }

            _input = _car.GetComponent<PlayerDriverInput>();
            if (_input == null)
            {
                _input = _car.gameObject.AddComponent<PlayerDriverInput>();
                _car.SetInput(_input);
            }
            if (chaseCamera != null) chaseCamera.Target = _car.transform;
        }

        private void Update()
        {
            if (_car == null) return;

            if (_results != null)
            {
                _results.Tick();
                if (_input != null && _input.CameraCyclePressed && chaseCamera != null) chaseCamera.Cycle();
                return;
            }

            if (_paused)
            {
                _pauseMenu.Tick();
                if (MenuInput.Back || (_input != null && _input.PausePressed)) SetPaused(false);
                return;
            }

            if (_input == null) return;
            if (_input.PausePressed) { SetPaused(true); return; }
            bool racing = _director == null || _director.State == RaceDirector.Phase.Racing;
            if (_input.ResetPressed && racing) ResetToTrack();
            if (_input.CameraCyclePressed && chaseCamera != null) chaseCamera.Cycle();
        }

        /// <summary>Puts the car back on the racing line nearest to where it is.</summary>
        public void ResetToTrack()
        {
            Vector3 position = transform.position;
            Quaternion rotation = transform.rotation;
            if (_track != null && _track.Centreline.Length > 1)
            {
                Vector3[] line = _track.Centreline;
                int i = _track.ClosestIndex(_car.transform.position);
                Vector3 ahead = line[(i + 2) % line.Length] - line[i];
                ahead.y = 0f;
                position = line[i] + Vector3.up * 0.5f;
                rotation = Quaternion.LookRotation(ahead.sqrMagnitude > 0.01f ? ahead : Vector3.forward);
            }
            _car.Teleport(position, rotation);
            if (_laps != null) _laps.Invalidate();
            if (chaseCamera != null) chaseCamera.SnapToTarget();
        }

        // ------------------------------------------------------------ pause

        private void SetPaused(bool paused)
        {
            _paused = paused;
            Time.timeScale = paused ? 0f : 1f;
            AudioListener.pause = paused;
            if (paused && _pauseCanvas == null) BuildPauseMenu();
            if (_pauseCanvas != null) _pauseCanvas.gameObject.SetActive(paused);
            if (paused) { _pauseMenu.Selected = 0; _pauseMenu.Refresh(); }
        }

        private void BuildPauseMenu()
        {
            _pauseCanvas = RetroUI.CreateCanvas(_camera, "Pause Menu", 50);
            Transform root = _pauseCanvas.transform;
            RetroUI.Panel(RetroUI.Rect(root, "Dim", Vector2.zero, Vector2.one), new Color(0f, 0f, 0f, 0.55f));

            RectTransform panel = RetroUI.Box(root, "Panel", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(200f, _mode == RaceMode.TimeTrial ? 164f : 150f));
            panel.pivot = new Vector2(0.5f, 0.5f);
            RetroUI.Panel(panel, RetroUI.PanelColor);
            RetroUI.Label(RetroUI.Rect(panel, "Title", new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -20f), new Vector2(0f, -4f)),
                "PAUSED", 14, RetroUI.Accent, TextAnchor.MiddleCenter);

            RectTransform list = RetroUI.Rect(panel, "List", Vector2.zero, Vector2.one, new Vector2(14f, 6f), new Vector2(-8f, -26f));
            DrivingAssists aids = _car.Assists;
            _pauseMenu = new MenuList(list, _camera, 10, 14f)
                .AddAction("Resume", () => SetPaused(false))
                .AddAction("Restart", Restart)
                .AddOption("Gearbox", () => aids.automaticGearbox ? "Auto" : "Manual", _ => { aids.automaticGearbox = !aids.automaticGearbox; SaveAssists(aids); })
                .AddOption("ABS", () => OnOff(aids.abs), _ => { aids.abs = !aids.abs; SaveAssists(aids); })
                .AddOption("Traction control", () => OnOff(aids.tractionControl), _ => { aids.tractionControl = !aids.tractionControl; SaveAssists(aids); })
                .AddOption("Stability control", () => OnOff(aids.stabilityControl), _ => { aids.stabilityControl = !aids.stabilityControl; SaveAssists(aids); });
            if (_ghost != null)
                _pauseMenu.AddOption("Ghost", () => OnOff(_ghost.Visible), _ => { _ghost.Visible = !_ghost.Visible; GameSession.ShowGhost = _ghost.Visible; });
            _pauseMenu.AddAction("Exit to menu", ExitToMenu, () => Application.CanStreamedLevelBeLoaded(GameSession.MainMenuScene));
            _pauseMenu.Refresh();
        }

        private static string OnOff(bool value) => value ? "On" : "Off";

        private static void SaveAssists(DrivingAssists aids) => GameSession.Assists = aids.Clone();

        private void Restart()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex >= 0
                ? SceneManager.GetActiveScene().name
                : SceneManager.GetActiveScene().path);
        }

        private void ExitToMenu()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            SceneManager.LoadScene(GameSession.MainMenuScene);
        }

        private void OnDestroy()
        {
            if (_paused) { Time.timeScale = 1f; AudioListener.pause = false; }
        }
    }
}
