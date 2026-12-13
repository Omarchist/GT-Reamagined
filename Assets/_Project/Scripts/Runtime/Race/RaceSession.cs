using GTR.Cameras;
using GTR.Input;
using GTR.Rendering;
using GTR.Tracks;
using GTR.UI;
using GTR.Vehicles;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GTR.Race
{
    /// <summary>
    /// Runs a drive on a track scene: puts the player's chosen car on the grid, wires up the
    /// camera, HUD and lap timer, and handles reset, camera changes and the pause menu.
    /// The scene builders place one of these with a default car, so any track scene can be
    /// played straight from the editor.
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

        public VehicleController Car => _car;

        private void Start()
        {
            _camera = chaseCamera != null ? chaseCamera.GetComponent<Camera>() : Camera.main;
            if (retroCamera != null) retroCamera.VerticalResolution = GameSession.VerticalResolution;

            _track = FindFirstObjectByType<TrackInfo>();
            SpawnPlayer();

            _laps = gameObject.AddComponent<LapTimer>();
            if (_track != null) _laps.Begin(_track, _car.transform, _car.Spec.id);

            _hud = new GameObject("HUD").AddComponent<RaceHud>();
            _hud.Build(_camera, _car, _track != null ? _laps : null, _track != null ? _track.DisplayName : SceneManager.GetActiveScene().name);
            _hud.ShowMessage("GO!", 1.5f);
        }

        private void SpawnPlayer()
        {
            CarCatalog catalog = CarCatalog.Load();
            CarSpec wanted = catalog != null ? catalog.Find(GameSession.SelectedCarId) : null;
            if (wanted == null && placedCar != null) wanted = placedCar.Spec;
            if (wanted == null && catalog != null) wanted = catalog.Find(CarCatalog.DefaultCarId);

            Vector3 position = placedCar != null ? placedCar.transform.position : transform.position;
            Quaternion rotation = placedCar != null ? placedCar.transform.rotation : transform.rotation;

            if (placedCar != null && placedCar.Spec == wanted)
            {
                _car = placedCar;
                _car.Assists = GameSession.Assists.Clone();
            }
            else
            {
                if (placedCar != null) Destroy(placedCar.gameObject);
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

            if (_paused)
            {
                _pauseMenu.Tick();
                if (MenuInput.Back || (_input != null && _input.PausePressed)) SetPaused(false);
                return;
            }

            if (_input == null) return;
            if (_input.PausePressed) { SetPaused(true); return; }
            if (_input.ResetPressed) ResetToTrack();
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

            RectTransform panel = RetroUI.Box(root, "Panel", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(200f, 150f));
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
                .AddOption("Stability control", () => OnOff(aids.stabilityControl), _ => { aids.stabilityControl = !aids.stabilityControl; SaveAssists(aids); })
                .AddAction("Exit to menu", ExitToMenu, () => Application.CanStreamedLevelBeLoaded(GameSession.MainMenuScene));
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
