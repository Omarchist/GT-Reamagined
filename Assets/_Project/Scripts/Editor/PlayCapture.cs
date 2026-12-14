using System;
using System.Collections.Generic;
using System.IO;
using GTR.AI;
using GTR.Race;
using GTR.UI;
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
    /// and night, in rain and overcast. Enters Play mode, renders the game camera
    /// into its own low-res target (so the editor window size doesn't matter), then quits.
    ///   Unity -projectPath . -executeMethod GTR.EditorTools.PlayCapture.Run [-gtrShotDir path]
    /// (Not batch mode: Play mode needs the editor UI and a GPU.)
    /// </summary>
    public static class PlayCapture
    {
        private const string DirKey = "GTR.PlayCapture.Dir";
        private const string QuitKey = "GTR.PlayCapture.Quit";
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
            Start(DefaultDirectory(), false);
        }

        public static void Run()
        {
            string dir = DefaultDirectory();
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-gtrShotDir") dir = args[i + 1];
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
            Steps.Enqueue((0.1f, RestoreRaceSettings));
            Steps.Enqueue((0.2f, Finish));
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

        private static void SaveRaceSettings()
        {
            _savedRace = (GameSession.Opponents, GameSession.Laps, (int)GameSession.Difficulty, (int)GameSession.Field, (int)GameSession.Grid);
            _savedConditions = (GameSession.TimeOfDay, GameSession.Weather, GameSession.ClockSpeedIndex, GameSession.ChangingWeather, GameSession.Mode);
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
