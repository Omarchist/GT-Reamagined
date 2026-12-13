using System;
using System.Collections.Generic;
using System.IO;
using GTR.Race;
using GTR.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GTR.EditorTools
{
    /// <summary>
    /// Takes screenshots of the running game: the main menu pages, every car in car select,
    /// and a car on the grid with the race HUD. Enters Play mode, renders the game camera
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
            Steps.Enqueue((0.2f, () => Page("title")));
            Steps.Enqueue((0.4f, () => Capture("01_menu_title")));
            Steps.Enqueue((0.1f, () => Page("options")));
            Steps.Enqueue((0.4f, () => Capture("02_menu_options")));

            MainMenu menu = UnityEngine.Object.FindFirstObjectByType<MainMenu>();
            int cars = menu != null ? menu.CarCount : 0;
            for (int i = 0; i < cars; i++)
            {
                int index = i;
                Steps.Enqueue((0.1f, () => Page("cars", index)));
                Steps.Enqueue((0.5f, () =>
                {
                    MainMenu m = UnityEngine.Object.FindFirstObjectByType<MainMenu>();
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
                var chase = UnityEngine.Object.FindFirstObjectByType<GTR.Cameras.ChaseCamera>();
                if (chase != null) chase.Cycle();
            }));
            Steps.Enqueue((0.6f, () => Capture("06_race_bumper_cam")));
            Steps.Enqueue((0.2f, Finish));
        }

        private static void Page(string page, int car = -1)
        {
            MainMenu menu = UnityEngine.Object.FindFirstObjectByType<MainMenu>();
            if (menu != null) menu.PreviewPage(page, car);
        }

        private static void Tick()
        {
            if (!EditorApplication.isPlaying) { EditorApplication.update -= Tick; return; }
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
            RenderTexture.active = previous;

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
