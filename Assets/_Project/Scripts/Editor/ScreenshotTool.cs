using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GTR.EditorTools
{
    /// <summary>
    /// Renders preview screenshots of the test track with the retro look applied,
    /// without entering Play mode. Works from the menu or in batch mode:
    /// Unity -batchmode -quit -projectPath . -executeMethod GTR.EditorTools.ScreenshotTool.CaptureBatch [-gtrShotDir path]
    /// </summary>
    public static class ScreenshotTool
    {
        private const string ScenePath = "Assets/_Project/Scenes/TestTrack.unity";
        private const int Upscale = 4;

        [MenuItem("GTR/Capture Screenshots", priority = 20)]
        public static void CaptureMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            string dir = CaptureAll(DefaultDirectory());
            EditorUtility.RevealInFinder(dir);
        }

        public static void CaptureBatch()
        {
            string dir = DefaultDirectory();
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-gtrShotDir") dir = args[i + 1];
            CaptureAll(dir);
        }

        private static string DefaultDirectory() =>
            Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Screenshots"));

        private static string CaptureAll(string dir)
        {
            Directory.CreateDirectory(dir);
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            Camera cam = Camera.main;
            GameObject car = GameObject.Find(GTR.Vehicles.CarFactory.PlayerCarName);
            if (cam == null || car == null)
                throw new InvalidOperationException("Run GTR > Build Test Scene first.");

            Transform t = car.transform;
            Vector3 carCentre = t.position + Vector3.up * 0.7f;

            Shot(cam, t.position - t.forward * 6f + Vector3.up * 1.8f, t.position + Vector3.up * 0.9f,
                240, true, Path.Combine(dir, "01_chase_cam.png"));
            Shot(cam, t.TransformPoint(new Vector3(0f, 0.55f, 2.2f)), t.TransformPoint(new Vector3(0f, 0.5f, 30f)),
                240, true, Path.Combine(dir, "02_bumper_cam.png"));
            Shot(cam, t.TransformPoint(new Vector3(3.8f, 1.3f, 3.2f)), carCentre,
                240, true, Path.Combine(dir, "03_car_model_retro.png"));
            Shot(cam, t.TransformPoint(new Vector3(3.8f, 1.3f, 3.2f)), carCentre,
                720, false, Path.Combine(dir, "04_car_model_clean.png"));
            // Fog is tuned for driving distances, so lift it for the aerial view.
            bool fog = RenderSettings.fog;
            RenderSettings.fog = false;
            Shot(cam, new Vector3(-110f, 75f, -150f), new Vector3(0f, 0f, -10f),
                240, true, Path.Combine(dir, "05_track_overview.png"));
            RenderSettings.fog = fog;

            Debug.Log($"GTR: screenshots written to {dir}");
            return dir;
        }

        private static void Shot(Camera cam, Vector3 position, Vector3 lookAt, int height, bool retro, string path)
        {
            cam.transform.position = position;
            cam.transform.LookAt(lookAt);

            int width = Mathf.RoundToInt(height * 16f / 9f);
            var low = new RenderTexture(width, height, 24) { filterMode = FilterMode.Point };
            var outRt = new RenderTexture(width * (retro ? Upscale : 1), height * (retro ? Upscale : 1), 0);

            Shader.SetGlobalVector("_GTR_SnapResolution", retro ? new Vector4(width, height, 0, 0) : Vector4.zero);
            RenderTexture previousTarget = cam.targetTexture;
            cam.targetTexture = low;
            cam.Render();
            cam.targetTexture = previousTarget;

            Material screen = null;
            if (retro)
            {
                Shader shader = Shader.Find("GTR/Retro Screen");
                if (shader != null)
                {
                    screen = new Material(shader);
                    screen.SetFloat("_ColorLevels", 32f);
                    screen.SetFloat("_DitherStrength", 1f);
                }
            }

            if (screen != null) Graphics.Blit(low, outRt, screen);
            else Graphics.Blit(low, outRt);

            RenderTexture previousActive = RenderTexture.active;
            RenderTexture.active = outRt;
            var image = new Texture2D(outRt.width, outRt.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, outRt.width, outRt.height), 0, 0);
            image.Apply();
            RenderTexture.active = previousActive;
            File.WriteAllBytes(path, image.EncodeToPNG());

            UnityEngine.Object.DestroyImmediate(image);
            if (screen != null) UnityEngine.Object.DestroyImmediate(screen);
            low.Release();
            outRt.Release();
            UnityEngine.Object.DestroyImmediate(low);
            UnityEngine.Object.DestroyImmediate(outRt);
            Shader.SetGlobalVector("_GTR_SnapResolution", Vector4.zero);
        }
    }
}
