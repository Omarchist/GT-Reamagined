using System.Collections.Generic;
using GTR.AI;
using GTR.Cameras;
using GTR.Career;
using GTR.Input;
using GTR.Rendering;
using GTR.Replays;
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
    /// best-lap ghost), Quick Race (AI opponents on a grid, run by a <see cref="RaceDirector"/>) or
    /// a session of a Race Weekend (practice or qualifying, run by a <see cref="SessionDirector"/>,
    /// or the race from the grid qualifying set; see <see cref="RaceWeekend"/>), or a career event
    /// (a race or weekend set up by <see cref="CareerRun"/>, paid out when the player finishes).
    /// Puts the player's chosen car on the track, wires up the camera, HUD and lap timer, and
    /// handles reset, camera changes, the pause menu and the results screen.
    /// Every drive is recorded (<see cref="ReplayRecorder"/>) and can be watched from the pause
    /// menu or the results (<see cref="ReplayPlayer"/>); photo mode opens from the pause menu.
    /// A saved replay picked in the menu (<see cref="ReplayRun"/>) loads the track and plays it.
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

        private RacePlan _plan;
        private bool _weekend;
        private SessionKind _sessionKind = SessionKind.Race;
        private SessionDirector _session;
        private SessionResults _sessionResults;
        private List<WeekendDriver> _drivers;

        private CareerEvent _event;
        private List<ChampionshipEntrant> _fixedField;
        private CareerResult _reward;
        private CareerRewards _rewards;
        private int _resets;

        private ReplayRecorder _recorder;
        private ReplayPlayer _replay;
        private PhotoMode _photo;
        private int _inputBlockedFrame = -1;

        public VehicleController Car => _car;
        public RaceMode Mode => _mode;
        public RaceDirector Director => _director;
        public GhostRunner Ghost => _ghost;
        public RaceResults Results => _results;
        public WeatherSystem Weather => _weather;
        public CareerResult Reward => _reward;
        public CareerRewards Rewards => _rewards;
        /// <summary>Practice or qualifying of a race weekend (null otherwise).</summary>
        public SessionDirector Session => _session;
        public SessionResults SessionBoard => _sessionResults;
        public ReplayRecorder Recorder => _recorder;
        /// <summary>The replay being watched (null when none is open).</summary>
        public ReplayPlayer Replay => _replay;
        /// <summary>Photo mode from the pause menu (null when it isn't open).</summary>
        public PhotoMode Photo => _photo;
        /// <summary>Against AI cars: a quick race, a career event or a race weekend (any session).</summary>
        public bool IsRace => _mode == RaceMode.QuickRace || _mode == RaceMode.Career || _mode == RaceMode.Weekend;

        private bool TimedSession => _weekend && _sessionKind != SessionKind.Race;

        private void Start()
        {
            _camera = chaseCamera != null ? chaseCamera.GetComponent<Camera>() : Camera.main;
            if (retroCamera != null) retroCamera.VerticalResolution = GameSession.VerticalResolution;
            _track = FindAnyObjectByType<TrackInfo>();

            if (ReplayRun.Pending != null)
            {
                StartSavedReplay();
                return;
            }
            SetUp();
            StartRecorder();
        }

        private void SetUp()
        {
            _mode = GameSession.FromMenu ? GameSession.Mode : RaceMode.FreeRun;
            if (_mode == RaceMode.Career && CareerRun.Event == null) _mode = RaceMode.FreeRun;
            if (_mode == RaceMode.Weekend && !RaceWeekend.Active) _mode = RaceMode.FreeRun;
            if (_track == null || _track.Centreline.Length < 8) _mode = RaceMode.FreeRun;
            if (_mode == RaceMode.Career)
            {
                _event = CareerRun.Event;
                _fixedField = CareerRun.FixedField();
            }

            // What the race (or weekend) is: the weekend's plan, the career event's, or the Sandbox settings.
            _weekend = RaceWeekend.Active && RaceWeekend.Plan != null && (_mode == RaceMode.Weekend || _mode == RaceMode.Career);
            _plan = _weekend ? RaceWeekend.Plan
                : _event != null ? CareerRun.PlanFor(_event, WeekendFormat.RaceOnly)
                : RacePlan.FromSandbox(false);
            _sessionKind = _weekend ? RaceWeekend.Session : SessionKind.Race;

            CarSpec playerSpec = PlayerSpec();
            List<WeekendDriver> order = null;
            List<Pose> poses = null;
            int playerSlot = 0;
            if (IsRace)
            {
                // The field: kept for the whole weekend once its first session has picked it.
                _drivers = _weekend ? RaceWeekend.Field : null;
                if (_drivers == null)
                {
                    _drivers = PickDrivers(playerSpec);
                    if (_weekend) RaceWeekend.Field = _drivers;
                }

                if (TimedSession)
                {
                    order = _drivers;
                    poses = SessionPoses(order);
                }
                else
                {
                    order = _weekend ? RaceWeekend.GridOrder()
                        : RaceWeekend.GridOrder(_drivers, null, _plan.Grid, new System.Random(System.Environment.TickCount));
                    poses = RaceDirector.GridSlots(_track, order.Count);
                }
                playerSlot = Mathf.Max(0, order.FindIndex(d => d.player));
            }

            if (poses != null) SpawnPlayer(playerSpec, poses[playerSlot].position, poses[playerSlot].rotation);
            else SpawnPlayer(playerSpec, null, null);

            _laps = gameObject.AddComponent<LapTimer>();
            if (_track != null) _laps.Begin(_track, _car.transform, _car.Spec.id);

            string trackName = _track != null ? _track.DisplayName : SceneManager.GetActiveScene().name;
            _hud = new GameObject("HUD").AddComponent<RaceHud>();
            _hud.Build(_camera, _car, _track != null ? _laps : null, trackName);
            _hud.Follow(chaseCamera);

            ConfigureWeather();

            if (TimedSession)
            {
                StartSession(order, poses);
                _hud.SetMode($"{ModeLabel()}  ·  {RaceWeekend.SessionName(_sessionKind)}");
                return;
            }

            switch (_mode)
            {
                case RaceMode.QuickRace:
                case RaceMode.Weekend:
                case RaceMode.Career:
                    StartRace(order, poses, playerSlot);
                    if (_weekend) _hud.SetMode($"{ModeLabel()}  ·  FROM P{playerSlot + 1}");
                    else if (_mode == RaceMode.Career) _hud.SetMode(ModeLabel());
                    break;
                case RaceMode.TimeTrial:
                    _ghost = gameObject.AddComponent<GhostRunner>();
                    _ghost.Begin(_laps, _car, _track.DisplayName);
                    _ghost.Visible = GameSession.ShowGhost;
                    _hud.SetMode(CareerRun.Active ? "CAREER PRACTICE" : "TIME TRIAL");
                    _hud.ShowMessage(_ghost.Best != null ? $"GHOST  {LapTimer.Format(_ghost.Best.LapTime)}" : "GO!", 2f);
                    break;
                default:
                    _hud.ShowMessage("GO!", 1.5f);
                    break;
            }
        }

        /// <summary>The label under the car and track: the career event or round, or "RACE WEEKEND".</summary>
        private string ModeLabel()
        {
            if (_event != null)
                return _event.IsRound
                    ? $"{_event.Championship.Name.ToUpperInvariant()}  ·  ROUND {_event.Round + 1}/{_event.Championship.Rounds.Count}"
                    : _event.Name.ToUpperInvariant();
            return "RACE WEEKEND";
        }

        /// <summary>
        /// Time of day and weather: from the race plan (a race, weekend or career event), what was
        /// picked in the menu (Time Trial, Free Run), or the scene's own settings when the track is
        /// played straight from the editor. In a weekend, a random pick is made once for every
        /// session, and changeable weather carries on where the last session left it.
        /// </summary>
        private void ConfigureWeather()
        {
            _weather = FindAnyObjectByType<WeatherSystem>();
            if (_weather == null) _weather = gameObject.AddComponent<WeatherSystem>();
            if (IsRace)
            {
                TimeOfDay time = _weekend && RaceWeekend.ResolvedTime.HasValue ? RaceWeekend.ResolvedTime.Value : _plan.Time;
                WeatherKind kind = _weekend && RaceWeekend.ResolvedWeather.HasValue ? RaceWeekend.ResolvedWeather.Value : _plan.Weather;
                _weather.Configure(time, kind, _plan.ClockSpeed, _plan.ChangingWeather, System.Environment.TickCount);
                if (_weekend)
                {
                    RaceWeekend.ResolvedTime = _weather.StartTime;
                    RaceWeekend.ResolvedWeather = _weather.StartWeather;
                    if (_plan.ChangingWeather && RaceWeekend.Weather.HasValue) _weather.Restore(RaceWeekend.Weather.Value);
                }
            }
            else if (GameSession.FromMenu)
                _weather.Configure(GameSession.TimeOfDay, GameSession.Weather, GameSession.ClockSpeed, GameSession.ChangingWeather, System.Environment.TickCount);
            _weather.Announce += text => _hud.ShowMessage(text, 3f);
            _hud.SetConditions(_weather);
        }

        // ------------------------------------------------------------ the field

        /// <summary>
        /// The AI drivers and their cars, plus the player (last): a championship's drivers from
        /// round 1, cars a career event's rules allow, or the Sandbox's choice of opponent cars.
        /// </summary>
        private List<WeekendDriver> PickDrivers(CarSpec playerSpec)
        {
            var random = new System.Random(System.Environment.TickCount ^ 0x5f3759df);
            var drivers = new List<WeekendDriver>();
            if (_fixedField != null)
            {
                // A championship keeps its drivers and cars from round 1.
                foreach (ChampionshipEntrant entrant in _fixedField)
                    drivers.Add(new WeekendDriver { name = entrant.name, carId = entrant.carId, seed = RaceWeekend.StableSeed(entrant.name) });
            }
            else
            {
                CarCatalog catalog = CarCatalog.Load();
                int opponents = _plan.Opponents;
                List<CarSpec> cars = new List<CarSpec>();
                if (catalog != null && _event != null)
                {
                    List<CarSpec> pool = CareerRun.Pool(_event.Rules);
                    if (pool.Count == 0) pool.Add(playerSpec);
                    cars = RaceDirector.PickField(pool, playerSpec, FieldChoice.Similar, opponents, _track, random);
                }
                else if (catalog != null)
                    cars = RaceDirector.PickField(catalog, playerSpec, _plan.Field, opponents, _track, random);

                int nameOffset = random.Next(64);
                for (int i = 0; i < cars.Count; i++)
                    drivers.Add(new WeekendDriver { name = RaceDirector.DriverName(nameOffset + i), carId = cars[i].id, seed = random.Next() });
            }
            drivers.Add(new WeekendDriver { name = "YOU", carId = playerSpec != null ? playerSpec.id : null, player = true });
            return drivers;
        }

        /// <summary>
        /// Practice and qualifying: the player starts in the pole slot behind the line, the AI
        /// spread evenly round the lap ahead (each starts with an out-lap to the line).
        /// </summary>
        private List<Pose> SessionPoses(List<WeekendDriver> order)
        {
            var poses = new List<Pose>(order.Count);
            Pose pole = RaceDirector.GridSlots(_track, 1)[0];
            RacingLine line = RacingLine.For(_track);
            float loop = _track.LoopLength;
            int ai = order.Count - 1, k = 0;
            foreach (WeekendDriver d in order)
            {
                if (d.player) { poses.Add(pole); continue; }
                float along = Mathf.Repeat(-12f + loop * (k + 1) / (ai + 1), loop);
                int i = IndexAtDistance(_track, along);
                int n = line.Count;
                Vector3 position = AIDriver.GroundAt(line.PointAt(i, 0f)) + Vector3.up * 0.6f;
                Vector3 forward = line.Points[(i + 2) % n] - line.Points[i];
                forward.y = 0f;
                poses.Add(new Pose(position, Quaternion.LookRotation(forward.sqrMagnitude > 0.01f ? forward : Vector3.forward)));
                k++;
            }
            return poses;
        }

        private static int IndexAtDistance(TrackInfo track, float along)
        {
            float[] dist = track.Distances;
            int lo = 0, hi = dist.Length - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (dist[mid] <= along) lo = mid; else hi = mid - 1;
            }
            return lo;
        }

        /// <summary>An AI car for a driver of the field, with its driver and lap timer.</summary>
        private RaceEntrant BuildAI(WeekendDriver d, Pose pose, int number, AISkill skill)
        {
            CarCatalog catalog = CarCatalog.Load();
            CarSpec spec = (catalog != null ? catalog.Find(d.carId) : null) ?? _car.Spec;
            var assists = new DrivingAssists { abs = true, tractionControl = true, stabilityControl = true, automaticGearbox = true };
            VehicleController car = CarFactory.Build(spec, pose.position, pose.rotation, false, assists);
            car.name = $"AI {number} {spec.DisplayName}";

            var driver = car.gameObject.AddComponent<AIDriver>();
            driver.Setup(car, _track, skill.Varied(new System.Random(d.seed)), _field, d.seed);
            var laps = car.gameObject.AddComponent<LapTimer>();
            laps.Begin(_track, car.transform, null);
            driver.ResetToTrack += _ => laps.Invalidate();
            _field.Add(car);
            return new RaceEntrant { Name = d.name, Car = car, Laps = laps, Driver = driver, Entry = d };
        }

        // ------------------------------------------------------------ race

        private void StartRace(List<WeekendDriver> order, List<Pose> grid, int playerSlot)
        {
            var entrants = new List<RaceEntrant>();
            _field.Clear();
            _field.Add(_car);
            entrants.Add(new RaceEntrant { Name = "YOU", Car = _car, Laps = _laps, IsPlayer = true, GridSlot = playerSlot, Entry = order[playerSlot] });

            AISkill skill = AISkill.For(_plan.Difficulty);
            int number = 0;
            for (int slot = 0; slot < order.Count; slot++)
            {
                if (slot == playerSlot) continue;
                RaceEntrant entrant = BuildAI(order[slot], grid[slot], ++number, skill);
                entrant.GridSlot = slot;
                entrants.Add(entrant);
            }

            _director = gameObject.AddComponent<RaceDirector>();
            _director.Announce += text => _hud.ShowMessage(text, text == "GO!" ? 1.5f : 0.9f);
            _director.PlayerFinished += OnPlayerFinished;
            _director.Begin(_track, entrants, _plan.Laps);
            _hud.SetRace(_director);
        }

        // ------------------------------------------------------------ practice and qualifying

        private void StartSession(List<WeekendDriver> order, List<Pose> poses)
        {
            var entrants = new List<RaceEntrant>();
            _field.Clear();
            _field.Add(_car);
            AISkill skill = AISkill.For(_plan.Difficulty);
            int number = 0;
            for (int i = 0; i < order.Count; i++)
            {
                if (order[i].player)
                    entrants.Add(new RaceEntrant { Name = "YOU", Car = _car, Laps = _laps, IsPlayer = true, Entry = order[i] });
                else
                    entrants.Add(BuildAI(order[i], poses[i], ++number, skill));
            }

            _session = gameObject.AddComponent<SessionDirector>();
            _session.Announce += text => _hud.ShowMessage(text, text == "GO!" ? 1.5f : 2.5f);
            _session.Over += OnSessionOver;
            _session.Begin(_sessionKind, _plan.MinutesFor(_sessionKind) * 60f, entrants, _track);
            _hud.SetSession(_session);
        }

        private void OnSessionOver()
        {
            RaceWeekend.Record(_sessionKind, _session.Results());
            RaceEntrant me = _session.Player;
            _hud.ShowMessage(_sessionKind == SessionKind.Qualifying && me != null && me.BestLap > 0f
                ? (me.Position == 1 ? "POLE POSITION!" : $"QUALIFIED  P{me.Position}")
                : "SESSION OVER", 2.5f);

            // The car drives itself round while the times are up.
            if (_car.GetComponent<AIDriver>() == null)
            {
                AISkill easy = AISkill.For(AIDifficulty.Easy);
                easy.grip *= 0.8f;
                if (me != null) me.Driver = Autopilot(easy);
            }
            Invoke(nameof(ShowSessionResults), 2f);
        }

        private void ShowSessionResults()
        {
            if (_sessionResults != null || _session == null) return;
            if (_replay != null || _photo != null) { Invoke(nameof(ShowSessionResults), 0.5f); return; }
            _hud.SetVisible(false);
            SessionKind next = RaceWeekend.NextSession(_plan, _sessionKind);
            string name = RaceWeekend.SessionName(next);
            var actions = new List<(string, System.Action, System.Func<bool>)>
            {
                ($"Continue to {name.Substring(0, 1)}{name.Substring(1).ToLowerInvariant()}", ContinueWeekend, null),
                ($"Repeat {RaceWeekend.SessionName(_sessionKind).ToLowerInvariant()}", Restart, null),
                ("Watch replay", WatchReplay, () => _recorder != null && _recorder.HasReplay),
                (CareerRun.Active ? "Leave (back to career)" : "Exit to menu", ExitToMenu, () => Application.CanStreamedLevelBeLoaded(GameSession.MainMenuScene)),
            };
            _sessionResults = new GameObject("Session Results").AddComponent<SessionResults>();
            _sessionResults.Build(_camera, _session, _track.DisplayName, actions);
        }

        /// <summary>On to the next session of the weekend (reloads the track).</summary>
        public void ContinueWeekend()
        {
            if (!_weekend) return;
            if (_weather != null && _plan.ChangingWeather) RaceWeekend.Weather = _weather.Capture();
            RaceWeekend.Advance();
            Restart();
        }

        /// <summary>Ends practice or qualifying now (pause menu; automated screenshots).</summary>
        public void EndSession()
        {
            if (_paused) SetPaused(false);
            if (_session != null) _session.EndNow();
        }

        private void OnPlayerFinished(RaceEntrant player)
        {
            _hud.ShowMessage(player.Position == 1 ? "YOU WIN!" : $"FINISHED  P{player.Position}", 3f);
            // Paid out and saved now, so leaving during the results doesn't lose it.
            if (_event != null) _reward = CareerRun.Finish(_director.Standings, _resets);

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
            if (_replay != null || _photo != null) { Invoke(nameof(ShowResults), 0.5f); return; }
            System.Func<bool> canWatch = () => _recorder != null && _recorder.HasReplay;
            _hud.SetVisible(false);
            _results = new GameObject("Results").AddComponent<RaceResults>();
            if (_reward != null)
                _results.Build(_camera, _director, _track.DisplayName, new List<(string, System.Action, System.Func<bool>)>
                {
                    ("Continue", ShowRewards, null),
                    ("Watch replay", WatchReplay, canWatch),
                });
            else if (_weekend)
                _results.Build(_camera, _director, _track.DisplayName, new List<(string, System.Action, System.Func<bool>)>
                {
                    ("Race again", Restart, null),
                    ("Watch replay", WatchReplay, canWatch),
                    ("New weekend", NewWeekend, null),
                    ("Exit to menu", ExitToMenu, () => Application.CanStreamedLevelBeLoaded(GameSession.MainMenuScene)),
                });
            else
                _results.Build(_camera, _director, _track.DisplayName, new List<(string, System.Action, System.Func<bool>)>
                {
                    ("Race again", Restart, null),
                    ("Watch replay", WatchReplay, canWatch),
                    ("Exit to menu", ExitToMenu, () => Application.CanStreamedLevelBeLoaded(GameSession.MainMenuScene)),
                });
        }

        /// <summary>A Sandbox weekend again from its first session, with a new field.</summary>
        private void NewWeekend()
        {
            RaceWeekend.Restart();
            Restart();
        }

        /// <summary>After a career race's results: prize money, XP, level-ups and (for a round) the championship table.</summary>
        public void ShowRewards()
        {
            if (_rewards != null || _reward == null) return;
            if (_results != null) _results.gameObject.SetActive(false);

            var actions = new List<(string, System.Action, System.Func<bool>)>();
            if (_reward.NextRound != null)
            {
                CareerEvent next = _reward.NextRound;
                actions.Add(($"Next round: {CareerCalendar.TrackName(next.Scene)}", () => StartCareerEvent(next), null));
            }
            else if (!_reward.Event.IsRound)
                actions.Add((_weekend ? "Run the weekend again" : "Race again", () => StartCareerEvent(_reward.Event), null));
            actions.Add(("Back to career", ExitToMenu, () => Application.CanStreamedLevelBeLoaded(GameSession.MainMenuScene)));

            _rewards = new GameObject("Rewards").AddComponent<CareerRewards>();
            _rewards.Build(_camera, _reward, actions);
        }

        private void StartCareerEvent(CareerEvent e)
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            CareerRun.StartEvent(e, CareerRun.CarId, CareerRun.Format);
        }

        // ------------------------------------------------------------ player

        /// <summary>The car the player drives: the career car, the one picked in the menu, or the scene's own.</summary>
        private CarSpec PlayerSpec()
        {
            CarCatalog catalog = CarCatalog.Load();
            string wantedId = CareerRun.Active && !string.IsNullOrEmpty(CareerRun.CarId) ? CareerRun.CarId : GameSession.SelectedCarId;
            CarSpec wanted = catalog != null ? catalog.Find(wantedId) : null;
            if (wanted == null && placedCar != null) wanted = placedCar.Spec;
            if (wanted == null && catalog != null) wanted = catalog.Find(CarCatalog.DefaultCarId);
            return wanted;
        }

        private void SpawnPlayer(CarSpec wanted, Vector3? at, Quaternion? facing)
        {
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
            if (chaseCamera != null)
            {
                chaseCamera.Target = _car.transform;
                chaseCamera.SetMode((ChaseCamera.Mode)GameSession.CameraView);
            }
        }

        /// <summary>Next driving camera (chase, bumper, hood, in car), remembered for the next drive.</summary>
        private void CycleCamera()
        {
            if (chaseCamera == null) return;
            chaseCamera.Cycle();
            GameSession.CameraView = (int)chaseCamera.CurrentMode;
        }

        private void Update()
        {
            if (_car == null) return;
            // A replay or photo mode has the controls; and the key that closed one shouldn't act here too.
            if (_replay != null || _photo != null || Time.frameCount == _inputBlockedFrame) return;

            if (_rewards != null)
            {
                _rewards.Tick();
                if (_input != null && _input.CameraCyclePressed) CycleCamera();
                return;
            }

            if (_sessionResults != null)
            {
                _sessionResults.Tick();
                if (_input != null && _input.CameraCyclePressed) CycleCamera();
                return;
            }

            if (_results != null)
            {
                _results.Tick();
                if (_input != null && _input.CameraCyclePressed) CycleCamera();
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
            bool racing = _session != null
                ? _session.State == SessionDirector.Phase.Running || _session.State == SessionDirector.Phase.Flag
                : _director == null || _director.State == RaceDirector.Phase.Racing;
            if (_input.ResetPressed && racing) ResetToTrack();
            if (_input.CameraCyclePressed) CycleCamera();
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
            _resets++;
            if (_laps != null) _laps.Invalidate();
            if (chaseCamera != null) chaseCamera.SnapToTarget();
        }

        // ------------------------------------------------------------ replays and photos

        /// <summary>Starts recording every car for the replay, with the race clock the overlay shows.</summary>
        private void StartRecorder()
        {
            if (_car == null) return;
            var data = new ReplayData
            {
                TrackScene = SceneManager.GetActiveScene().name,
                TrackName = _track != null ? _track.DisplayName : SceneManager.GetActiveScene().name,
                Title = ReplayTitle(),
                TotalLaps = _director != null ? _director.TotalLaps : 0,
                Clock = _director != null ? ReplayClock.Race : _session != null ? ReplayClock.TimeLeft : ReplayClock.Lap,
            };
            var entries = new List<ReplayRecorder.Entry>();
            IReadOnlyList<RaceEntrant> entrants = _director != null ? _director.Entrants : _session != null ? _session.Entrants : null;
            if (entrants != null)
            {
                foreach (RaceEntrant e in entrants)
                {
                    RaceEntrant entrant = e;
                    entries.Add(new ReplayRecorder.Entry
                    {
                        Name = e.Name,
                        Car = e.Car,
                        IsPlayer = e.IsPlayer,
                        Place = () => entrant.Position,
                        Laps = () => entrant.Laps != null ? entrant.Laps.LapsCompleted : 0,
                    });
                }
            }
            else
            {
                entries.Add(new ReplayRecorder.Entry
                {
                    Name = "YOU",
                    Car = _car,
                    IsPlayer = true,
                    Place = () => 1,
                    Laps = () => _laps != null ? _laps.LapsCompleted : 0,
                });
            }

            System.Func<float> clock;
            if (_director != null) clock = () => _director.RaceTime;
            else if (_session != null) clock = () => _session.TimeLeft;
            else clock = () => _laps != null ? _laps.CurrentLapTime : 0f;

            _recorder = gameObject.AddComponent<ReplayRecorder>();
            _recorder.Begin(data, entries, _weather, clock);
        }

        private string ReplayTitle()
        {
            if (_event != null) return ModeLabel();
            if (_weekend) return $"RACE WEEKEND  ·  {RaceWeekend.SessionName(_sessionKind)}";
            switch (_mode)
            {
                case RaceMode.QuickRace: return "QUICK RACE";
                case RaceMode.TimeTrial: return "TIME TRIAL";
                default: return "FREE RUN";
            }
        }

        /// <summary>
        /// Watches the race so far (pause menu, results). The race stops while the replay is on and
        /// carries on from the same moment afterwards; the screen it was opened from comes back.
        /// </summary>
        public void WatchReplay()
        {
            if (_replay != null || _photo != null || _recorder == null || !_recorder.HasReplay) return;
            var hidden = new List<GameObject>();
            void Hide(Component c)
            {
                if (c == null || !c.gameObject.activeSelf) return;
                c.gameObject.SetActive(false);
                hidden.Add(c.gameObject);
            }
            Hide(_pauseCanvas);
            Hide(_results);
            Hide(_sessionResults);
            Hide(_rewards);
            bool hudShown = _hud != null && _hud.Canvas != null && _hud.Canvas.enabled;
            if (_hud != null) _hud.SetVisible(false);

            var cars = new List<VehicleController>(_recorder.Cars);
            _replay = ReplayPlayer.Open(_recorder.Data, cars, _camera, _track, _weather, true, () =>
            {
                _replay = null;
                _inputBlockedFrame = Time.frameCount;
                foreach (GameObject go in hidden) if (go != null) go.SetActive(true);
                if (_hud != null) _hud.SetVisible(hudShown);
                if (chaseCamera != null) chaseCamera.SnapToTarget();
            });
        }

        /// <summary>Photo mode from the pause menu, on the player's car (the others can be picked too).</summary>
        public void OpenPhotoMode()
        {
            if (_replay != null || _photo != null || _car == null || _camera == null) return;
            bool pauseShown = _pauseCanvas != null && _pauseCanvas.gameObject.activeSelf;
            bool hudShown = _hud != null && _hud.Canvas != null && _hud.Canvas.enabled;
            if (_pauseCanvas != null) _pauseCanvas.gameObject.SetActive(false);
            if (_hud != null) _hud.SetVisible(false);

            var cars = new List<VehicleController> { _car };
            foreach (VehicleController other in _field) if (other != null && other != _car) cars.Add(other);
            _photo = PhotoMode.Open(_camera, cars, 0, chaseCamera != null && chaseCamera.CurrentMode == ChaseCamera.Mode.Cockpit, () =>
            {
                _photo = null;
                _inputBlockedFrame = Time.frameCount;
                if (_pauseCanvas != null) _pauseCanvas.gameObject.SetActive(pauseShown);
                if (_hud != null) _hud.SetVisible(hudShown);
                if (chaseCamera != null) chaseCamera.SnapToTarget();
            });
        }

        /// <summary>
        /// A saved replay picked in the menu: the track with the replay's cars (no physics, no AI),
        /// its time of day and weather, and the replay viewer. Leaving it goes back to the menu.
        /// </summary>
        private void StartSavedReplay()
        {
            ReplayData data = ReplayRun.Pending;
            ReplayRun.Pending = null;
            ReplayRun.ReturnToList = true;
            _mode = RaceMode.FreeRun;

            CarCatalog catalog = CarCatalog.Load();
            CarSpec fallback = placedCar != null ? placedCar.Spec : catalog != null ? catalog.Find(CarCatalog.DefaultCarId) : null;
            if (placedCar != null)
            {
                placedCar.gameObject.SetActive(false);
                Destroy(placedCar.gameObject);
            }

            var cars = new List<VehicleController>();
            var aids = new DrivingAssists { abs = true, tractionControl = true, stabilityControl = true, automaticGearbox = true };
            for (int i = 0; i < data.Cars.Count; i++)
            {
                ReplayCar rc = data.Cars[i];
                CarSpec spec = (catalog != null ? catalog.Find(rc.CarId) : null) ?? fallback;
                if (spec == null) continue;
                CarFrame first = rc.Frames.Count > 0 ? rc.Frames[0] : new CarFrame { Rotation = Quaternion.identity };
                VehicleController car = CarFactory.Build(spec, first.Position, first.Rotation, false, aids);
                car.name = rc.IsPlayer ? CarFactory.PlayerCarName : $"Replay {i} {spec.DisplayName}";
                cars.Add(car);
                _field.Add(car);
            }
            if (cars.Count == 0)
            {
                Debug.LogWarning("GTR: the replay's cars couldn't be built; back to the menu.");
                ExitToMenu();
                return;
            }
            _car = cars[Mathf.Clamp(data.PlayerIndex, 0, cars.Count - 1)];
            if (chaseCamera != null) chaseCamera.Target = _car.transform;

            _weather = FindAnyObjectByType<WeatherSystem>();
            if (_weather == null) _weather = gameObject.AddComponent<WeatherSystem>();
            WorldFrame start = data.Count > 0 ? data.World[0] : default;
            _weather.Configure(TimeOfDay.Day, WeatherKind.Dry, 0f, false, 1);
            _weather.ShowMoment(start.Hour, start.Cloud, start.Rain, start.Wetness);
            _weather.Held = true;

            _replay = ReplayPlayer.Open(data, cars, _camera, _track, _weather, false, ExitToMenu);
        }

        // ------------------------------------------------------------ pause

        /// <summary>Opens or closes the pause menu (automated screenshots).</summary>
        public void Pause(bool paused)
        {
            if (_replay == null && _photo == null && _paused != paused) SetPaused(paused);
        }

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
            // Nearly solid, so the HUD corner it covers doesn't show through.
            Color solid = RetroUI.PanelColor;
            solid.a = 0.96f;
            RetroUI.Frame(panel, solid);
            RetroUI.Label(RetroUI.Rect(panel, "Title", new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -20f), new Vector2(0f, -4f)),
                "PAUSED", 14, RetroUI.Accent, TextAnchor.MiddleCenter);

            RectTransform list = RetroUI.Rect(panel, "List", Vector2.zero, Vector2.one, new Vector2(14f, 6f), new Vector2(-8f, -26f));
            DrivingAssists aids = _car.Assists;
            const float rowHeight = 12f;
            _pauseMenu = new MenuList(list, _camera, 10, rowHeight)
                .AddAction("Resume", () => SetPaused(false))
                .AddAction(_session != null ? "Restart session" : "Restart", Restart);
            if (_session != null)
                _pauseMenu.AddAction("End session", EndSession, () => _session.State != SessionDirector.Phase.Over);
            _pauseMenu
                .AddAction("Watch replay", WatchReplay, () => _recorder != null && _recorder.HasReplay)
                .AddAction("Photo mode", OpenPhotoMode);
            _pauseMenu
                .AddOption("Gearbox", () => aids.automaticGearbox ? "Auto" : "Manual", _ => { aids.automaticGearbox = !aids.automaticGearbox; SaveAssists(aids); })
                .AddOption("ABS", () => OnOff(aids.abs), _ => { aids.abs = !aids.abs; SaveAssists(aids); })
                .AddOption("Traction control", () => OnOff(aids.tractionControl), _ => { aids.tractionControl = !aids.tractionControl; SaveAssists(aids); })
                .AddOption("Stability control", () => OnOff(aids.stabilityControl), _ => { aids.stabilityControl = !aids.stabilityControl; SaveAssists(aids); });
            if (_ghost != null)
                _pauseMenu.AddOption("Ghost", () => OnOff(_ghost.Visible), _ => { _ghost.Visible = !_ghost.Visible; GameSession.ShowGhost = _ghost.Visible; });
            _pauseMenu.AddAction("Exit to menu", ExitToMenu, () => Application.CanStreamedLevelBeLoaded(GameSession.MainMenuScene));
            panel.sizeDelta = new Vector2(200f, 34f + _pauseMenu.Count * rowHeight);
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
            GameClock.Resume();
        }
    }
}
