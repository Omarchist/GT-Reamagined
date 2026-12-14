using System;
using System.Collections.Generic;
using System.IO;
using GTR.AI;
using GTR.Career;
using GTR.Race;
using GTR.Rendering;
using GTR.Replays;
using GTR.UI;
using GTR.Vehicles;
using GTR.Weather;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GTR.EditorTools
{
    /// <summary>
    /// Takes screenshots of the running game: the main menu pages, every car in car select,
    /// a car on the grid with the race HUD, a one-lap quick race against seven AI cars
    /// (the player's car on autopilot) through to the results, and short races at dawn, dusk
    /// and night, in rain and overcast, the career pages with a career race through to its
    /// rewards (on a throwaway career save), and a race weekend: practice and qualifying with
    /// their timing and results, and the race from the grid qualifying set, and replays and photo mode:
    /// photo mode from the pause menu, a race's replay under each camera, the replay menu, photo
    /// mode's settings and filters, a saved photo, the replays list and a saved replay played from it
    /// (replays saved to a scratch folder), and the in-car view of every car in a quick race, at night,
    /// in the rain, in a replay and in photo mode. Enters Play mode, renders the game camera
    /// into its own low-res target (so the editor window size doesn't matter), then quits.
    ///   Unity -projectPath . -executeMethod GTR.EditorTools.PlayCapture.Run [-gtrShotDir path] [-gtrOnly career|weekend|replay|cockpit|phase9|ui]
    /// (Not batch mode: Play mode needs the editor UI and a GPU.)
    /// </summary>
    public static class PlayCapture
    {
        private const string DirKey = "GTR.PlayCapture.Dir";
        private const string QuitKey = "GTR.PlayCapture.Quit";
        private const string OnlyKey = "GTR.PlayCapture.Only";
        private const int Height = 270;
        private const int Upscale = 4;

        private static readonly Queue<(float wait, Action action)> Steps = new Queue<(float, Action)>();
        private static double _nextAt;
        private static Func<bool> _waitUntil;
        private static double _waitTimeout;
        private static string _dir;
        private static RenderTexture _target;

        [MenuItem("GTR/Capture Game Screenshots", priority = 21)]
        public static void RunMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            SessionState.SetString(OnlyKey, string.Empty);
            Start(DefaultDirectory(), false);
        }

        [MenuItem("GTR/Capture Race Weekend Screenshots", priority = 23)]
        public static void RunWeekendMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            SessionState.SetString(OnlyKey, "weekend");
            Start(DefaultDirectory(), false);
        }

        [MenuItem("GTR/Capture Replay Screenshots", priority = 24)]
        public static void RunReplayMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            SessionState.SetString(OnlyKey, "replay");
            Start(DefaultDirectory(), false);
        }

        [MenuItem("GTR/Capture Cockpit Screenshots", priority = 25)]
        public static void RunCockpitMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            SessionState.SetString(OnlyKey, "cockpit");
            Start(DefaultDirectory(), false);
        }

        [MenuItem("GTR/Capture Career Screenshots", priority = 22)]
        public static void RunCareerMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            SessionState.SetString(OnlyKey, "career");
            Start(DefaultDirectory(), false);
        }

        public static void Run()
        {
            string dir = DefaultDirectory();
            string only = string.Empty;
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-gtrShotDir") dir = args[i + 1];
                if (args[i] == "-gtrOnly") only = args[i + 1];
            }
            SessionState.SetString(OnlyKey, only);
            Start(dir, true);
        }

        private static string DefaultDirectory() =>
            Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Screenshots", "Game"));

        private static void Start(string dir, bool quit)
        {
            if (!File.Exists(MainMenuBuilder.ScenePath)) MainMenuBuilder.Build();
            Directory.CreateDirectory(dir);
            SessionState.SetString(DirKey, dir);
            SessionState.SetBool(QuitKey, quit);
            EditorSceneManager.OpenScene(MainMenuBuilder.ScenePath);
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        private static void Hook()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.EnteredPlayMode) return;
                _dir = SessionState.GetString(DirKey, string.Empty);
                if (string.IsNullOrEmpty(_dir)) return;
                SessionState.EraseString(DirKey);
                Plan();
                _nextAt = EditorApplication.timeSinceStartup + 2.0;
                EditorApplication.update += Tick;
            };
        }

        private static void Plan()
        {
            Steps.Clear();
            string only = SessionState.GetString(OnlyKey, string.Empty);
            SessionState.EraseString(OnlyKey);
            if (only == "career")
            {
                Steps.Enqueue((0.1f, SaveRaceSettings));
                Career();
                Steps.Enqueue((0.1f, RestoreRaceSettings));
                Steps.Enqueue((0.2f, Finish));
                return;
            }
            if (only == "weekend")
            {
                Steps.Enqueue((0.1f, SaveRaceSettings));
                Weekend();
                Steps.Enqueue((0.1f, RestoreRaceSettings));
                Steps.Enqueue((0.2f, Finish));
                return;
            }
            if (only == "replay")
            {
                Steps.Enqueue((0.1f, SaveRaceSettings));
                Replays();
                Steps.Enqueue((0.1f, RestoreRaceSettings));
                Steps.Enqueue((0.2f, Finish));
                return;
            }
            if (only == "phase9")
            {
                Steps.Enqueue((0.1f, SaveRaceSettings));
                Phase9();
                Steps.Enqueue((0.1f, RestoreRaceSettings));
                Steps.Enqueue((0.2f, Finish));
                return;
            }
            if (only == "ui")
            {
                Steps.Enqueue((0.1f, SaveRaceSettings));
                UiShots();
                Steps.Enqueue((0.1f, RestoreRaceSettings));
                Steps.Enqueue((0.2f, Finish));
                return;
            }
            if (only == "cockpit")
            {
                Steps.Enqueue((0.1f, SaveRaceSettings));
                Cockpits();
                Steps.Enqueue((0.1f, RestoreRaceSettings));
                Steps.Enqueue((0.2f, Finish));
                return;
            }

            // Day and dry until the conditions shots at the end; the player's settings come back after.
            Steps.Enqueue((0.1f, () =>
            {
                SaveRaceSettings();
                GameSession.TimeOfDay = TimeOfDay.Day;
                GameSession.Weather = WeatherKind.Dry;
                GameSession.ClockSpeedIndex = 0;
                GameSession.ChangingWeather = false;
            }));
            Steps.Enqueue((0.2f, () => Page("title")));
            Steps.Enqueue((0.4f, () => Capture("01_menu_title")));
            Steps.Enqueue((0.1f, () => Page("options")));
            Steps.Enqueue((0.4f, () => Capture("02_menu_options")));

            MainMenu menu = UnityEngine.Object.FindAnyObjectByType<MainMenu>();
            int cars = menu != null ? menu.CarCount : 0;
            for (int i = 0; i < cars; i++)
            {
                int index = i;
                Steps.Enqueue((0.1f, () => Page("cars", index)));
                Steps.Enqueue((0.5f, () =>
                {
                    MainMenu m = UnityEngine.Object.FindAnyObjectByType<MainMenu>();
                    if (m != null && m.Turntable != null) m.Turntable.rotation = Quaternion.Euler(0f, 215f, 0f);
                    Capture($"03_car_{index + 1:00}");
                }));
            }

            Steps.Enqueue((0.1f, () => Page("tracks")));
            Steps.Enqueue((0.4f, () => Capture("04_menu_tracks")));

            Steps.Enqueue((0.1f, () =>
            {
                TrackCatalog tracks = TrackCatalog.Load();
                string scene = tracks != null && tracks.Tracks.Count > 0 ? tracks.Tracks[0].sceneName : "TestTrack";
                GameSession.SelectedCarId = "hoshiro_raiden_rs";
                SceneManager.LoadScene(scene);
            }));
            Steps.Enqueue((3.0f, () => Capture("05_race_grid")));
            Steps.Enqueue((0.1f, () =>
            {
                var chase = UnityEngine.Object.FindAnyObjectByType<GTR.Cameras.ChaseCamera>();
                if (chase != null) chase.Cycle();
            }));
            Steps.Enqueue((0.6f, () => Capture("06_race_bumper_cam")));

            // --- Quick race: back to the menu for the Sandbox pages, then a one-lap race.
            Steps.Enqueue((0.1f, () => UnityEngine.SceneManagement.SceneManager.LoadScene(GameSession.MainMenuScene)));
            Steps.Enqueue((2.0f, () => Page("modes")));
            Steps.Enqueue((0.4f, () => Capture("07_menu_sandbox")));
            Steps.Enqueue((0.1f, () =>
            {
                GameSession.Opponents = 7;
                GameSession.Laps = 1;
                GameSession.Difficulty = AIDifficulty.Medium;
                GameSession.Field = FieldChoice.Similar;
                GameSession.Grid = GridStart.Back;
                Page("race");
            }));
            Steps.Enqueue((0.4f, () => Capture("08_menu_race_setup")));
            Steps.Enqueue((0.1f, () =>
            {
                TrackCatalog tracks = TrackCatalog.Load();
                string scene = "TestTrack";
                if (tracks != null && tracks.Tracks.Count > 0)
                {
                    scene = tracks.Tracks[0].sceneName;
                    foreach (TrackCatalog.Entry t in tracks.Tracks)
                        if (t.sceneName.EndsWith("_East")) scene = t.sceneName; // shortest lap
                }
                GameSession.FromMenu = true;
                GameSession.Mode = RaceMode.QuickRace;
                SceneManager.LoadScene(scene);
            }));
            Steps.Enqueue((1.2f, () =>
            {
                RaceSession session = UnityEngine.Object.FindAnyObjectByType<RaceSession>();
                if (session != null) session.Autopilot(AISkill.For(AIDifficulty.Hard));
                Capture("09_quickrace_grid");
            }));
            Steps.Enqueue((6.5f, () => Capture("10_quickrace_start")));
            Steps.Enqueue((20f, () => Capture("11_quickrace_midrace")));
            Steps.Enqueue((0.1f, () => WaitUntil(() =>
            {
                RaceSession session = UnityEngine.Object.FindAnyObjectByType<RaceSession>();
                return session == null || session.Results != null;
            }, 180f)));
            Steps.Enqueue((1.0f, () => Capture("12_quickrace_results")));

            // --- Time of day and weather: the setup page, then a few laps' worth of each.
            Steps.Enqueue((0.1f, () => SceneManager.LoadScene(GameSession.MainMenuScene)));
            Steps.Enqueue((2.0f, () =>
            {
                GameSession.Mode = RaceMode.TimeTrial;
                GameSession.TimeOfDay = TimeOfDay.Night;
                GameSession.Weather = WeatherKind.LightRain;
                Page("drive");
            }));
            Steps.Enqueue((0.4f, () => Capture("13_menu_conditions")));
            ConditionsRace("14_dusk_dry", TimeOfDay.Dusk, WeatherKind.Dry);
            ConditionsRace("15_night_dry", TimeOfDay.Night, WeatherKind.Dry);
            ConditionsRace("16_day_heavy_rain", TimeOfDay.Day, WeatherKind.HeavyRain);
            ConditionsRace("17_night_light_rain", TimeOfDay.Night, WeatherKind.LightRain);
            ConditionsRace("18_dawn_overcast", TimeOfDay.Dawn, WeatherKind.Overcast);
            Steps.Enqueue((0.1f, () => SceneManager.LoadScene(GameSession.MainMenuScene)));
            Steps.Enqueue((2.0f, () => { }));
            Career();
            Steps.Enqueue((0.1f, () => SceneManager.LoadScene(GameSession.MainMenuScene)));
            Steps.Enqueue((2.0f, () => { }));
            Weekend();
            Replays();
            Cockpits();
            Steps.Enqueue((0.1f, RestoreRaceSettings));
            Steps.Enqueue((0.2f, Finish));
        }

        /// <summary>
        /// Phase 9 content: the options page, the four new cars on the turntable, each new track
        /// layout from the chase camera (grid and racing), the new cars' cockpits, and the in-car
        /// view in heavy rain (no rain inside the cabin) and at night on the banked oval.
        /// </summary>
        private static void Phase9()
        {
            string[] newCars = { "moriya_tsubame_mrt", "calvesi_fulmine_evo", "halden_regent_v8", "velloro_aurea_gtr" };
            string[] newTracks = { "SaltwindBay_GP", "SaltwindBay_Harbour", "RedMesaSpeedway_Oval", "RedMesaSpeedway_Road Course" };

            void Race(string scene, string car, TimeOfDay time, WeatherKind weather, bool cockpit)
            {
                Steps.Enqueue((0.1f, () =>
                {
                    CareerRun.Clear();
                    GameSession.TimeOfDay = time;
                    GameSession.Weather = weather;
                    GameSession.ClockSpeedIndex = 0;
                    GameSession.ChangingWeather = false;
                    GameSession.Opponents = 7;
                    GameSession.Laps = 2;
                    GameSession.Difficulty = AIDifficulty.Hard;
                    GameSession.Field = FieldChoice.Similar;
                    GameSession.Grid = GridStart.Back;
                    GameSession.SelectedCarId = car;
                    GameSession.FromMenu = true;
                    GameSession.Mode = RaceMode.QuickRace;
                    SceneManager.LoadScene(scene);
                }));
                Steps.Enqueue((1.2f, () =>
                {
                    Session()?.Autopilot(AISkill.For(AIDifficulty.Hard));
                    if (cockpit) UnityEngine.Object.FindAnyObjectByType<GTR.Cameras.ChaseCamera>()?.SetMode(GTR.Cameras.ChaseCamera.Mode.Cockpit);
                }));
            }

            Steps.Enqueue((0.2f, () => Page("options")));
            Steps.Enqueue((0.4f, () => Capture("90_menu_options")));

            CarCatalog catalog = CarCatalog.Load();
            for (int i = 0; catalog != null && i < catalog.Cars.Count; i++)
            {
                if (catalog.Cars[i] == null || Array.IndexOf(newCars, catalog.Cars[i].id) < 0) continue;
                int index = i;
                Steps.Enqueue((0.1f, () => Page("cars", index)));
                Steps.Enqueue((0.5f, () =>
                {
                    MainMenu m = UnityEngine.Object.FindAnyObjectByType<MainMenu>();
                    if (m != null && m.Turntable != null) m.Turntable.rotation = Quaternion.Euler(0f, 215f, 0f);
                    Capture($"91_car_{catalog.Cars[index].id}");
                }));
            }
            Steps.Enqueue((0.1f, () => Page("tracks")));
            Steps.Enqueue((0.4f, () => Capture("92_menu_tracks")));

            for (int i = 0; i < newTracks.Length; i++)
            {
                int index = i;
                string car = i == 2 ? "velloro_aurea_gtr" : newCars[i];
                Race(newTracks[i], car, i == 1 ? TimeOfDay.Dusk : TimeOfDay.Day, WeatherKind.Dry, false);
                Steps.Enqueue((0.4f, () => Capture($"93_track_{index + 1}_grid")));
                Steps.Enqueue((14f, () => Capture($"93_track_{index + 1}_racing")));
                Steps.Enqueue((10f, () => Capture($"93_track_{index + 1}_racing_b")));
            }

            for (int i = 0; i < newCars.Length; i++)
            {
                int index = i;
                Race("SaltwindBay_Harbour", newCars[i], TimeOfDay.Day, WeatherKind.Dry, true);
                Steps.Enqueue((9.5f, () => Capture($"94_cockpit_{newCars[index]}")));
            }

            Race("SaltwindBay_GP", CarCatalog.DefaultCarId, TimeOfDay.Day, WeatherKind.HeavyRain, true);
            Steps.Enqueue((9f, () => Capture("95_cockpit_heavy_rain")));
            Steps.Enqueue((0.1f, () => UnityEngine.Object.FindAnyObjectByType<GTR.Cameras.ChaseCamera>()?.SetMode(GTR.Cameras.ChaseCamera.Mode.Chase)));
            Steps.Enqueue((0.6f, () => Capture("95_chase_heavy_rain")));
            Race("RedMesaSpeedway_Oval", "granville_rampart_v8", TimeOfDay.Night, WeatherKind.Dry, true);
            Steps.Enqueue((12f, () => Capture("96_cockpit_oval_night")));
            Steps.Enqueue((0.1f, () => SceneManager.LoadScene(GameSession.MainMenuScene)));
            Steps.Enqueue((2.0f, () => { }));
        }

        private static RaceSession Session() => UnityEngine.Object.FindAnyObjectByType<RaceSession>();

        /// <summary>
        /// The in-car view: every car in a short quick race on the shortest layout (the player's car on
        /// autopilot), then the Raiden at night (dash lights on) and in heavy rain, a replay's in-car
        /// camera, and photo mode looking round the cockpit.
        /// </summary>
        private static void Cockpits()
        {
            ReplayPlayer Replay() => Session() != null ? Session().Replay : null;
            CarCatalog catalog = CarCatalog.Load();
            var ids = new List<string>();
            if (catalog != null) foreach (CarSpec spec in catalog.Cars) if (spec != null) ids.Add(spec.id);

            void Drive(string id, TimeOfDay time, WeatherKind weather)
            {
                Steps.Enqueue((0.1f, () =>
                {
                    CareerRun.Clear();
                    GameSession.TimeOfDay = time;
                    GameSession.Weather = weather;
                    GameSession.ClockSpeedIndex = 0;
                    GameSession.ChangingWeather = false;
                    GameSession.Opponents = 5;
                    GameSession.Laps = 2;
                    GameSession.Difficulty = AIDifficulty.Medium;
                    GameSession.Field = FieldChoice.Similar;
                    GameSession.Grid = GridStart.Back;
                    GameSession.SelectedCarId = id;
                    GameSession.FromMenu = true;
                    GameSession.Mode = RaceMode.QuickRace;
                    SceneManager.LoadScene(CaptureTrack());
                }));
                Steps.Enqueue((1.2f, () =>
                {
                    Session()?.Autopilot(AISkill.For(AIDifficulty.Hard));
                    UnityEngine.Object.FindAnyObjectByType<GTR.Cameras.ChaseCamera>()?.SetMode(GTR.Cameras.ChaseCamera.Mode.Cockpit);
                }));
            }

            for (int i = 0; i < ids.Count; i++)
            {
                int index = i;
                Drive(ids[i], TimeOfDay.Day, WeatherKind.Dry);
                Steps.Enqueue((9.5f, () => Capture($"70_cockpit_{index + 1:00}")));
            }

            string raiden = ids.Contains(CarCatalog.DefaultCarId) ? CarCatalog.DefaultCarId : ids.Count > 0 ? ids[0] : "";
            Drive(raiden, TimeOfDay.Night, WeatherKind.Dry);
            Steps.Enqueue((10f, () => Capture("80_cockpit_night")));
            Drive(raiden, TimeOfDay.Day, WeatherKind.HeavyRain);
            Steps.Enqueue((10f, () => Capture("81_cockpit_rain")));

            // The race so far as a replay, from inside the car; then photo mode in the driver's seat.
            Steps.Enqueue((4f, () => { Session()?.Pause(true); Session()?.WatchReplay(); }));
            Steps.Enqueue((0.3f, () =>
            {
                ReplayPlayer r = Replay();
                if (r == null) return;
                r.SetCamera(ReplayCamera.Mode.Cockpit);
                r.Seek(0.6f);
            }));
            Steps.Enqueue((2.0f, () => Capture("82_replay_in_car")));
            Steps.Enqueue((0.1f, () =>
            {
                ReplayPlayer r = Replay();
                if (r == null) return;
                r.SetPaused(true);
                r.OpenPhotoMode();
            }));
            Steps.Enqueue((0.3f, () => Capture("83_photo_in_car")));
            Steps.Enqueue((0.1f, () =>
            {
                PhotoMode photo = Replay()?.Photo;
                if (photo == null) return;
                photo.Apply(new PhotoMode.Settings { style = PhotoMode.CameraStyle.Cockpit, help = false });
                photo.SetCockpit(-48f, 14f, 66f);   // pitch: positive looks down
            }));
            Steps.Enqueue((0.3f, () => Capture("84_photo_in_car_dash")));
            Steps.Enqueue((0.1f, () => Replay()?.Photo?.SetCockpit(0f, 16f, 30f)));
            Steps.Enqueue((0.3f, () => Capture("85_photo_in_car_dials")));
            Steps.Enqueue((0.1f, () =>
            {
                Replay()?.Photo?.Close();
                Replay()?.Close();
                Session()?.Pause(false);
            }));
            Steps.Enqueue((0.5f, () => { }));
        }

        /// <summary>
        /// A Sandbox race weekend on the shortest layout, the player's car on autopilot: the setup
        /// page, practice once most of the field has a lap in, its results (ended early, so the AI's
        /// remaining laps are worked out), qualifying and the grid it sets, and the race start.
        /// </summary>
        private static void Weekend()
        {
            Steps.Enqueue((0.1f, () => Page("modes")));
            Steps.Enqueue((0.4f, () => Capture("40_menu_sandbox_weekend")));
            Steps.Enqueue((0.1f, () =>
            {
                GameSession.PracticeMinutes = 5;
                GameSession.QualifyingMinutes = 8;
                GameSession.Laps = 2;
                GameSession.Opponents = 7;
                GameSession.Difficulty = AIDifficulty.Medium;
                GameSession.Field = FieldChoice.Similar;
                GameSession.TimeOfDay = TimeOfDay.Day;
                GameSession.Weather = WeatherKind.Dry;
                GameSession.ClockSpeedIndex = 0;
                GameSession.ChangingWeather = false;
                GameSession.SelectedTrackScene = CaptureTrack();
                Page("weekend");
            }));
            Steps.Enqueue((0.4f, () => Capture("41_weekend_setup")));
            Steps.Enqueue((0.1f, () =>
            {
                CareerRun.Clear();
                GameSession.SelectedCarId = "ostwerk_falke_30sr";
                GameSession.FromMenu = true;
                GameSession.Mode = RaceMode.Weekend;
                RaceWeekend.Begin(RacePlan.FromSandbox(true));
                SceneManager.LoadScene(CaptureTrack());
            }));

            // Practice.
            Steps.Enqueue((1.0f, () => Session()?.Autopilot(AISkill.For(AIDifficulty.Hard))));
            Steps.Enqueue((4.0f, () => Capture("42_practice_start")));
            // AI cars start spread round the lap, so most need an out-lap of most of a lap first.
            Steps.Enqueue((0.1f, () => WaitUntil(() =>
            {
                RaceSession s = Session();
                if (s == null || s.Session == null || s.Session.Player == null) return true;
                int timed = 0;
                foreach (RaceEntrant e in s.Session.Entrants) if (e.BestLap > 0f) timed++;
                return s.Session.Player.BestLap > 0f && timed >= s.Session.Entrants.Count - 2;
            }, 240f)));
            Steps.Enqueue((3.0f, () => Capture("43_practice_timing")));
            Steps.Enqueue((0.1f, () => Session()?.EndSession()));
            Steps.Enqueue((0.1f, () => WaitUntil(() => Session() == null || Session().SessionBoard != null, 10f)));
            Steps.Enqueue((0.6f, () => Capture("44_practice_results")));

            // Qualifying.
            Steps.Enqueue((0.1f, () => Session()?.ContinueWeekend()));
            Steps.Enqueue((1.2f, () => Session()?.Autopilot(AISkill.For(AIDifficulty.Expert))));
            Steps.Enqueue((0.1f, () => WaitUntil(() =>
            {
                RaceSession s = Session();
                return s == null || s.Session == null || s.Session.Player == null || s.Session.Player.BestLap > 0f;
            }, 200f)));
            Steps.Enqueue((8.0f, () => Capture("45_qualifying")));
            Steps.Enqueue((0.1f, () => Session()?.EndSession()));
            Steps.Enqueue((0.1f, () => WaitUntil(() => Session() == null || Session().SessionBoard != null, 10f)));
            Steps.Enqueue((0.6f, () => Capture("46_qualifying_grid")));

            // The race from that grid.
            Steps.Enqueue((0.1f, () => Session()?.ContinueWeekend()));
            Steps.Enqueue((1.2f, () =>
            {
                Session()?.Autopilot(AISkill.For(AIDifficulty.Hard));
                Capture("47_weekend_race_grid");
            }));
            Steps.Enqueue((7.0f, () => Capture("48_weekend_race_start")));
            Steps.Enqueue((0.1f, () =>
            {
                RaceWeekend.Clear();
                SceneManager.LoadScene(GameSession.MainMenuScene);
            }));
            Steps.Enqueue((2.0f, () => { }));
        }

        /// <summary>
        /// Replays and photo mode on the shortest layout at dusk: photo mode from the pause menu
        /// mid-race, then the race's replay from the results under the TV, side, aerial and hood
        /// cameras, the replay menu, photo mode's settings, two filtered shots and a saved photo,
        /// then the saved replay in the menu's list and played back from it. Replays go to a
        /// scratch folder, never the player's own.
        /// </summary>
        private static void Replays()
        {
            string scratch = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Temp", "capture_replays"));
            ReplayPlayer Replay() => Session() != null ? Session().Replay : null;

            Steps.Enqueue((0.1f, () =>
            {
                if (Directory.Exists(scratch)) Directory.Delete(scratch, true);
                ReplayData.FolderOverride = scratch;
                CareerRun.Clear();
                RaceWeekend.Clear();
                GameSession.FromMenu = true;
                GameSession.Mode = RaceMode.QuickRace;
                GameSession.SelectedCarId = "hoshiro_raiden_rs";
                GameSession.Opponents = 5;
                GameSession.Laps = 1;
                GameSession.Difficulty = AIDifficulty.Medium;
                GameSession.Field = FieldChoice.Similar;
                GameSession.Grid = GridStart.Back;
                GameSession.TimeOfDay = TimeOfDay.Dusk;
                GameSession.Weather = WeatherKind.Dry;
                GameSession.ClockSpeedIndex = 0;
                GameSession.ChangingWeather = false;
                SceneManager.LoadScene(CaptureTrack());
            }));
            Steps.Enqueue((1.2f, () => Session()?.Autopilot(AISkill.For(AIDifficulty.Hard))));

            // Photo mode from the pause menu, mid-race.
            Steps.Enqueue((14f, () => Session()?.Pause(true)));
            Steps.Enqueue((0.4f, () => Capture("50_pause_menu")));
            Steps.Enqueue((0.1f, () => Session()?.OpenPhotoMode()));
            Steps.Enqueue((0.4f, () => Capture("51_photo_mode_live")));
            Steps.Enqueue((0.1f, () =>
            {
                PhotoMode photo = Session()?.Photo;
                if (photo == null) return;
                photo.Apply(new PhotoMode.Settings { help = false, vignette = 1 });
                photo.SetOrbit(Session().Car.transform.eulerAngles.y + 140f, 6f, 5.5f, 38f);
            }));
            Steps.Enqueue((0.3f, () => Capture("52_photo_live_framed")));
            Steps.Enqueue((0.1f, () =>
            {
                Session()?.Photo?.Close();
                Session()?.Pause(false);
            }));

            // The race's replay from the results.
            Steps.Enqueue((0.1f, () => WaitUntil(() => Session() == null || Session().Results != null, 200f)));
            Steps.Enqueue((1.0f, () => Capture("53_results_watch_replay")));
            Steps.Enqueue((0.1f, () => Session()?.WatchReplay()));
            Steps.Enqueue((0.3f, () =>
            {
                ReplayPlayer r = Replay();
                if (r == null) return;
                r.SetCamera(ReplayCamera.Mode.TV);
                r.Seek(0.02f);
            }));
            Steps.Enqueue((3.0f, () => Capture("54_replay_tv_start")));
            Steps.Enqueue((0.1f, () => Replay()?.Seek(0.4f)));
            Steps.Enqueue((2.5f, () => Capture("55_replay_tv")));
            Steps.Enqueue((0.1f, () => Replay()?.Seek(0.62f)));
            Steps.Enqueue((2.0f, () => Capture("56_replay_tv_b")));
            Steps.Enqueue((0.1f, () => Replay()?.SetCamera(ReplayCamera.Mode.Side)));
            Steps.Enqueue((1.0f, () => Capture("57_replay_side")));
            Steps.Enqueue((0.1f, () => Replay()?.SetCamera(ReplayCamera.Mode.Aerial)));
            Steps.Enqueue((1.5f, () => Capture("58_replay_aerial")));
            Steps.Enqueue((0.1f, () => Replay()?.SetCamera(ReplayCamera.Mode.Hood)));
            Steps.Enqueue((1.0f, () => Capture("59_replay_hood")));
            Steps.Enqueue((0.1f, () =>
            {
                ReplayPlayer r = Replay();
                if (r == null) return;
                r.SetCamera(ReplayCamera.Mode.TV);
                r.SetPaused(true);
                r.ShowMenu(true);
            }));
            Steps.Enqueue((0.5f, () => Capture("60_replay_menu")));

            // Photo mode from the replay.
            Steps.Enqueue((0.1f, () =>
            {
                ReplayPlayer r = Replay();
                if (r == null) return;
                r.ShowMenu(false);
                r.OpenPhotoMode();
                r.Photo?.ShowSettings(true);
            }));
            Steps.Enqueue((0.5f, () => Capture("61_photo_settings")));
            Steps.Enqueue((0.1f, () =>
            {
                PhotoMode photo = Replay()?.Photo;
                if (photo == null) return;
                photo.ShowSettings(false);
                photo.Apply(new PhotoMode.Settings { filter = 4, cinema = true, vignette = 1, help = false });
                photo.SetOrbit(Session().Car.transform.eulerAngles.y + 215f, 10f, 7f, 46f);
            }));
            Steps.Enqueue((0.4f, () => Capture("62_photo_sepia_cinema")));
            Steps.Enqueue((0.1f, () =>
            {
                PhotoMode photo = Replay()?.Photo;
                if (photo == null) return;
                photo.Apply(new PhotoMode.Settings { filter = 1, scanlines = 2, colour = 2, help = false });
                photo.SetOrbit(Session().Car.transform.eulerAngles.y + 60f, 2f, 4.5f, 50f, -8f);
            }));
            Steps.Enqueue((0.4f, () => Capture("63_photo_scanlines_9bit")));
            Steps.Enqueue((0.1f, () =>
            {
                PhotoMode photo = Replay()?.Photo;
                if (photo == null) return;
                photo.Apply(new PhotoMode.Settings { help = false });
                photo.SetOrbit(Session().Car.transform.eulerAngles.y + 160f, 12f, 7f, 40f);
            }));
            Steps.Enqueue((0.3f, () => Replay()?.Photo?.TakePhoto(Path.Combine(_dir, "64_photo_saved.png"))));
            Steps.Enqueue((1.0f, () => Capture("65_photo_saved_toast")));
            Steps.Enqueue((0.1f, () =>
            {
                ReplayPlayer r = Replay();
                if (r == null) return;
                r.Photo?.Close();
                r.Save();
                r.Close();
            }));
            Steps.Enqueue((0.5f, () => Capture("66_back_to_results")));

            // The replays list and the saved replay.
            Steps.Enqueue((0.1f, () => SceneManager.LoadScene(GameSession.MainMenuScene)));
            Steps.Enqueue((2.0f, () => Page("replays")));
            Steps.Enqueue((0.5f, () => Capture("67_menu_replays")));
            Steps.Enqueue((0.1f, () =>
            {
                List<ReplayData> saved = ReplayData.List();
                ReplayData data = saved.Count > 0 ? ReplayData.Load(saved[0].FilePath) : null;
                if (data == null) { Debug.LogWarning("GTR: no saved replay to play"); return; }
                ReplayRun.Pending = data;
                SceneManager.LoadScene(data.TrackScene);
            }));
            Steps.Enqueue((2.5f, () =>
            {
                ReplayPlayer r = Replay();
                if (r == null) return;
                r.SetCamera(ReplayCamera.Mode.TV);
                r.Seek(0.5f);
            }));
            Steps.Enqueue((2.0f, () => Capture("68_saved_replay")));
            Steps.Enqueue((0.1f, () => Replay()?.Close()));
            Steps.Enqueue((2.0f, () =>
            {
                ReplayRun.ReturnToList = false;
                ReplayData.FolderOverride = null;
                if (Directory.Exists(scratch)) Directory.Delete(scratch, true);
            }));
        }

        /// <summary>A short quick race in some conditions: shots from the chase camera just after the start and from the bumper later.</summary>
        private static void ConditionsRace(string name, TimeOfDay time, WeatherKind weather)
        {
            Steps.Enqueue((0.1f, () =>
            {
                GameSession.FromMenu = true;
                GameSession.Mode = RaceMode.QuickRace;
                GameSession.Opponents = 5;
                GameSession.Laps = 1;
                GameSession.Grid = GridStart.Back;
                GameSession.TimeOfDay = time;
                GameSession.Weather = weather;
                GameSession.ClockSpeedIndex = 0;
                GameSession.ChangingWeather = false;
                SceneManager.LoadScene(CaptureTrack());
            }));
            Steps.Enqueue((1.2f, () =>
            {
                RaceSession session = UnityEngine.Object.FindAnyObjectByType<RaceSession>();
                if (session != null) session.Autopilot(AISkill.For(AIDifficulty.Hard));
            }));
            Steps.Enqueue((7.5f, () => Capture(name + "_a")));
            Steps.Enqueue((5.0f, () =>
            {
                var chase = UnityEngine.Object.FindAnyObjectByType<GTR.Cameras.ChaseCamera>();
                if (chase != null) chase.Cycle();
            }));
            Steps.Enqueue((0.6f, () => Capture(name + "_b")));
        }

        /// <summary>
        /// Career pages on a throwaway save (the player's own career is never touched): the first-car
        /// choice, then a level 6 career with a championship under way, and a Sunday Cup on autopilot
        /// that tips it over to level 7, through the results to the rewards screen.
        /// </summary>
        private static void Career()
        {
            string save = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Temp", "capture_career.json"));
            Steps.Enqueue((0.1f, () =>
            {
                CareerStore.PathOverride = save;
                CareerStore.Delete();
                Page("career-starter");
            }));
            Steps.Enqueue((0.6f, () => Capture("20_career_starter")));
            Steps.Enqueue((0.1f, () =>
            {
                CareerProfile p = CareerStore.StartNew("peyrac_vif_19");
                p.AddXp(CareerProgress.XpForLevel(6) + 400);
                SeedResults(p);
                p.credits = 86500;
                CareerStore.Save();
                Page("career");
            }));
            Steps.Enqueue((0.6f, () => Capture("21_career_home")));
            Steps.Enqueue((0.1f, () => Page("career-events")));
            Steps.Enqueue((0.4f, () => Capture("22_career_events")));
            Steps.Enqueue((0.1f, () => Page("career-entry")));
            Steps.Enqueue((0.6f, () => Capture("23_career_event_entry")));
            Steps.Enqueue((0.1f, () => Page("career-champs")));
            Steps.Enqueue((0.4f, () => Capture("24_career_championships")));
            Steps.Enqueue((0.1f, () => Page("career-champ-entry")));
            Steps.Enqueue((0.6f, () => Capture("25_career_championship_entry")));
            Steps.Enqueue((0.1f, () => Page("career-garage")));
            Steps.Enqueue((0.6f, () => Capture("26_career_garage")));
            Steps.Enqueue((0.1f, () => Page("career-dealer")));
            Steps.Enqueue((0.6f, () => Capture("27_career_dealership")));

            // A career race: just short of level 7, so the win levels up.
            Steps.Enqueue((0.1f, () =>
            {
                CareerProfile p = CareerStore.Current;
                p.xp = CareerProgress.XpForLevel(7) - 300;
                p.currentCarId = "peyrac_vif_19";
                CareerStore.Save();
                CareerRun.StartEvent(CareerCalendar.FindEvent("sunday_cup"), "peyrac_vif_19");
            }));
            Steps.Enqueue((1.2f, () =>
            {
                RaceSession session = UnityEngine.Object.FindAnyObjectByType<RaceSession>();
                if (session != null) session.Autopilot(AISkill.For(AIDifficulty.Expert));
            }));
            Steps.Enqueue((9.0f, () => Capture("28_career_race")));
            Steps.Enqueue((0.1f, () => WaitUntil(() =>
            {
                RaceSession session = UnityEngine.Object.FindAnyObjectByType<RaceSession>();
                return session == null || session.Results != null;
            }, 240f)));
            Steps.Enqueue((1.0f, () => Capture("29_career_results")));
            Steps.Enqueue((0.1f, () =>
            {
                RaceSession session = UnityEngine.Object.FindAnyObjectByType<RaceSession>();
                if (session != null) session.ShowRewards();
            }));
            Steps.Enqueue((2.2f, () => Capture("30_career_rewards")));
            Steps.Enqueue((0.1f, () =>
            {
                CareerRun.Clear();
                CareerStore.Delete();
                CareerStore.PathOverride = null;
            }));
        }

        /// <summary>
        /// The graphical HUD and menus in one short run (-gtrOnly ui, files 100_ onwards): the main
        /// pages, two career pages, then a one-lap quick race from the start lights to the results,
        /// with an in-car look on the way.
        /// </summary>
        private static void UiShots()
        {
            string save = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Temp", "capture_ui.json"));
            Steps.Enqueue((0.1f, () =>
            {
                GameSession.TimeOfDay = TimeOfDay.Day;
                GameSession.Weather = WeatherKind.Dry;
                GameSession.ClockSpeedIndex = 0;
                GameSession.ChangingWeather = false;
                GameSession.Mode = RaceMode.QuickRace;
                GameSession.Opponents = 7;
                GameSession.Laps = 1;
                GameSession.Difficulty = AIDifficulty.Medium;
                GameSession.Field = FieldChoice.Similar;
                GameSession.Grid = GridStart.Back;
                Page("title");
            }));
            Steps.Enqueue((0.5f, () => Capture("100_ui_title")));
            Steps.Enqueue((0.1f, () => Page("modes")));
            Steps.Enqueue((0.4f, () => Capture("101_ui_sandbox")));
            Steps.Enqueue((0.1f, () => Page("cars", 0)));
            Steps.Enqueue((0.5f, () =>
            {
                MainMenu m = UnityEngine.Object.FindAnyObjectByType<MainMenu>();
                if (m != null && m.Turntable != null) m.Turntable.rotation = Quaternion.Euler(0f, 215f, 0f);
                Capture("102_ui_car");
            }));
            Steps.Enqueue((0.1f, () => Page("tracks")));
            Steps.Enqueue((0.4f, () => Capture("103_ui_tracks")));
            Steps.Enqueue((0.1f, () => { GameSession.TimeOfDay = TimeOfDay.Dusk; GameSession.Weather = WeatherKind.LightRain; Page("race"); }));
            Steps.Enqueue((0.4f, () => Capture("104_ui_race_setup")));
            Steps.Enqueue((0.1f, () => { GameSession.TimeOfDay = TimeOfDay.Day; GameSession.Weather = WeatherKind.Dry; Page("options"); }));
            Steps.Enqueue((0.4f, () => Capture("105_ui_options")));
            Steps.Enqueue((0.1f, () =>
            {
                CareerStore.PathOverride = save;
                CareerStore.Delete();
                CareerProfile p = CareerStore.StartNew("peyrac_vif_19");
                p.AddXp(CareerProgress.XpForLevel(6) + 400);
                SeedResults(p);
                p.credits = 86500;
                CareerStore.Save();
                Page("career");
            }));
            Steps.Enqueue((0.6f, () => Capture("106_ui_career_home")));
            Steps.Enqueue((0.1f, () => Page("career-events")));
            Steps.Enqueue((0.4f, () => Capture("107_ui_career_events")));
            Steps.Enqueue((0.1f, () =>
            {
                CareerRun.Clear();
                CareerStore.Delete();
                CareerStore.PathOverride = null;
                GameSession.FromMenu = true;
                GameSession.Mode = RaceMode.QuickRace;
                GameSession.SelectedCarId = "hoshiro_raiden_rs";
                SceneManager.LoadScene(CaptureTrack());
            }));
            Steps.Enqueue((1.2f, () =>
            {
                Session()?.Autopilot(AISkill.For(AIDifficulty.Hard));
                Capture("110_ui_grid");
            }));
            Steps.Enqueue((1.3f, () => Capture("111_ui_start_lights")));
            Steps.Enqueue((14f, () => Capture("112_ui_racing")));
            Steps.Enqueue((0.1f, () => UnityEngine.Object.FindAnyObjectByType<GTR.Cameras.ChaseCamera>()?.SetMode(GTR.Cameras.ChaseCamera.Mode.Cockpit)));
            Steps.Enqueue((1.5f, () => Capture("113_ui_in_car")));
            Steps.Enqueue((0.1f, () => UnityEngine.Object.FindAnyObjectByType<GTR.Cameras.ChaseCamera>()?.SetMode(GTR.Cameras.ChaseCamera.Mode.Chase)));
            Steps.Enqueue((6f, () => Capture("114_ui_racing_b")));
            Steps.Enqueue((0.1f, () => WaitUntil(() =>
            {
                RaceSession session = UnityEngine.Object.FindAnyObjectByType<RaceSession>();
                return session == null || session.Results != null;
            }, 180f)));
            Steps.Enqueue((1.0f, () => Capture("115_ui_results")));
            Steps.Enqueue((0.1f, () => SceneManager.LoadScene(GameSession.MainMenuScene)));
            Steps.Enqueue((2.0f, () => Page("title")));
        }

        /// <summary>Some history for the career screenshots: results, a few cars, a championship two rounds in.</summary>
        private static void SeedResults(CareerProfile p)
        {
            string car = "peyrac_vif_19";
            var order = new List<(string name, string carId, bool player)>();
            for (int i = 0; i < 8; i++) order.Add(i == 1 ? ("YOU", car, true) : (RaceDirector.DriverName(i), "hoshiro_pico_13", false));
            CareerRun.Apply(p, CareerCalendar.FindEvent("sunday_cup"), car, 1, order.GetRange(0, 6), true);
            CareerRun.Apply(p, CareerCalendar.FindEvent("front_drive_trophy"), car, 2, order.GetRange(0, 6), true);
            CareerRun.Apply(p, CareerCalendar.FindEvent("autumn_trophy"), car, 3, order, false);
            CareerChampionship clubman = CareerCalendar.FindChampionship("clubman");
            CareerRun.Apply(p, clubman.Rounds[0], car, 2, order, true);
            var second = new List<(string name, string carId, bool player)>(order);
            (second[0], second[1]) = (second[1], second[0]);
            CareerRun.Apply(p, clubman.Rounds[1], car, 1, second, true);
            p.AddCar("ashcombe_kestrel", "Bought");
        }

        /// <summary>The shortest built layout (Copperleaf Hills East), or the test oval.</summary>
        private static string CaptureTrack()
        {
            TrackCatalog tracks = TrackCatalog.Load();
            string scene = "TestTrack";
            if (tracks != null && tracks.Tracks.Count > 0)
            {
                scene = tracks.Tracks[0].sceneName;
                foreach (TrackCatalog.Entry t in tracks.Tracks)
                    if (t.sceneName.EndsWith("_East")) scene = t.sceneName;
            }
            return scene;
        }

        private static void Page(string page, int car = -1)
        {
            MainMenu menu = UnityEngine.Object.FindAnyObjectByType<MainMenu>();
            if (menu != null) menu.PreviewPage(page, car);
        }

        private static void WaitUntil(Func<bool> condition, float timeout)
        {
            _waitUntil = condition;
            _waitTimeout = EditorApplication.timeSinceStartup + timeout;
        }

        private static (int, int, int, int, int) _savedRace;
        private static (TimeOfDay, WeatherKind, int, bool, RaceMode) _savedConditions;
        private static (int, int, string) _savedWeekend;
        private static int _savedCamera;

        private static void SaveRaceSettings()
        {
            _savedRace = (GameSession.Opponents, GameSession.Laps, (int)GameSession.Difficulty, (int)GameSession.Field, (int)GameSession.Grid);
            _savedConditions = (GameSession.TimeOfDay, GameSession.Weather, GameSession.ClockSpeedIndex, GameSession.ChangingWeather, GameSession.Mode);
            _savedWeekend = (GameSession.PracticeMinutes, GameSession.QualifyingMinutes, GameSession.SelectedCarId);
            _savedCamera = GameSession.CameraView;
            GameSession.CameraView = 0; // shots start in the chase view; the in-car ones pick their own
        }

        private static void RestoreRaceSettings()
        {
            GameSession.Opponents = _savedRace.Item1;
            GameSession.Laps = _savedRace.Item2;
            GameSession.Difficulty = (AIDifficulty)_savedRace.Item3;
            GameSession.Field = (FieldChoice)_savedRace.Item4;
            GameSession.Grid = (GridStart)_savedRace.Item5;
            GameSession.TimeOfDay = _savedConditions.Item1;
            GameSession.Weather = _savedConditions.Item2;
            GameSession.ClockSpeedIndex = _savedConditions.Item3;
            GameSession.ChangingWeather = _savedConditions.Item4;
            GameSession.Mode = _savedConditions.Item5;
            GameSession.PracticeMinutes = _savedWeekend.Item1;
            GameSession.QualifyingMinutes = _savedWeekend.Item2;
            GameSession.SelectedCarId = _savedWeekend.Item3;
            GameSession.CameraView = _savedCamera;
        }

        private static void Tick()
        {
            if (!EditorApplication.isPlaying) { EditorApplication.update -= Tick; return; }
            if (_waitUntil != null)
            {
                bool met;
                try { met = _waitUntil(); }
                catch (Exception e) { Debug.LogException(e); met = true; }
                if (!met && EditorApplication.timeSinceStartup < _waitTimeout) return;
                if (!met) Debug.LogWarning("GTR: PlayCapture gave up waiting");
                _waitUntil = null;
                _nextAt = EditorApplication.timeSinceStartup + (Steps.Count > 0 ? Steps.Peek().wait : 0f);
            }
            if (EditorApplication.timeSinceStartup < _nextAt || Steps.Count == 0) return;

            var step = Steps.Dequeue();
            try { step.action(); }
            catch (Exception e) { Debug.LogException(e); }
            _nextAt = EditorApplication.timeSinceStartup + (Steps.Count > 0 ? Steps.Peek().wait : 0f);
        }

        private static void Capture(string name)
        {
            Camera cam = Camera.main;
            if (cam == null) { Debug.LogWarning($"GTR: no camera for {name}"); return; }

            int width = Mathf.RoundToInt(Height * 16f / 9f);
            if (_target == null)
            {
                _target = new RenderTexture(width, Height, 24) { filterMode = FilterMode.Point, name = "GTR Capture" };
                _target.Create();
            }
            // Keep the game camera on our target, so UI canvases lay out for this size too.
            if (cam.targetTexture != _target)
            {
                cam.targetTexture = _target;
                Canvas.ForceUpdateCanvases();
            }

            Shader.SetGlobalVector("_GTR_SnapResolution", new Vector4(width, Height, 0f, 0f));
            cam.Render();

            var output = new RenderTexture(width * Upscale, Height * Upscale, 0);
            Shader shader = Shader.Find("GTR/Retro Screen");
            Material screen = shader != null ? new Material(shader) : null;
            if (screen != null)
            {
                screen.SetFloat("_ColorLevels", 32f);
                screen.SetFloat("_DitherStrength", 1f);
                // The game's own colour depth and photo mode's look, when it has them.
                RetroCamera retro = cam.GetComponent<RetroCamera>();
                if (retro != null) retro.ApplyTo(screen);
                Graphics.Blit(_target, output, screen);
            }
            else Graphics.Blit(_target, output);

            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = output;
            var image = new Texture2D(output.width, output.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, output.width, output.height), 0, 0);
            image.Apply();
            // Blit leaves the output active; don't release it while it's still bound.
            RenderTexture.active = previous == output ? null : previous;

            string path = Path.Combine(_dir, name + ".png");
            File.WriteAllBytes(path, image.EncodeToPNG());
            Debug.Log($"GTR: captured {path}");

            UnityEngine.Object.Destroy(image);
            if (screen != null) UnityEngine.Object.Destroy(screen);
            output.Release();
            UnityEngine.Object.Destroy(output);
        }

        private static void Finish()
        {
            EditorApplication.update -= Tick;
            if (_target != null) { _target.Release(); _target = null; }
            bool quit = SessionState.GetBool(QuitKey, false);
            SessionState.EraseBool(QuitKey);
            EditorApplication.isPlaying = false;
            if (quit) EditorApplication.delayCall += () => EditorApplication.Exit(0);
            else EditorUtility.RevealInFinder(_dir);
        }
    }
}
