using System.IO;
using GTR.Tracks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace GTR.EditorTools.Tracks
{
    /// <summary>
    /// Renders preview screenshots of track scenes from the markers under "Preview Views",
    /// at 320x240 with the same colour reduction and dithering as the game, scaled up 4x.
    /// Images go to the Screenshots folder next to Assets (not committed).
    ///
    /// From the command line (builds every Copperleaf Hills layout, captures, quits):
    ///   Unity -batchmode -projectPath . -executeMethod GTR.EditorTools.Tracks.TrackPreviewCapture.BuildAndCaptureCopperleaf
    /// </summary>
    public static class TrackPreviewCapture
    {
        private const int Width = 320;
        private const int Height = 240;
        private const int Upscale = 4;
        private const int ColorLevels = 32;
        private static readonly int SnapResolutionId = Shader.PropertyToID("_GTR_SnapResolution");

        private static readonly float[] Bayer =
        {
            0f, 8f, 2f, 10f,
            12f, 4f, 14f, 6f,
            3f, 11f, 1f, 9f,
            15f, 7f, 13f, 5f,
        };

        public static string OutputDir => Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots");

        [MenuItem("GTR/Tracks/Capture Previews Of Open Track", priority = 80)]
        public static void CaptureOpenScene()
        {
            int count = CaptureCurrentScene();
            if (count == 0)
                EditorUtility.DisplayDialog("GTR", "No track with preview views is open. Build a track from GTR > Tracks first.", "OK");
            else
                EditorUtility.RevealInFinder(OutputDir);
        }

        [MenuItem("GTR/Tracks/Copperleaf Hills/Capture Previews Of All Layouts", priority = 60)]
        public static void CaptureCopperleaf()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            CaptureLayouts(CopperleafHills.Create());
            EditorUtility.RevealInFinder(OutputDir);
        }

        [MenuItem("GTR/Tracks/Saltwind Bay/Capture Previews Of All Layouts", priority = 60)]
        public static void CaptureSaltwind()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            CaptureLayouts(SaltwindBay.Create());
            EditorUtility.RevealInFinder(OutputDir);
        }

        [MenuItem("GTR/Tracks/Red Mesa Speedway/Capture Previews Of All Layouts", priority = 60)]
        public static void CaptureRedMesa()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            CaptureLayouts(RedMesaSpeedway.Create());
            EditorUtility.RevealInFinder(OutputDir);
        }

        /// <summary>
        /// Command-line entry point: build every layout of the venues named by -gtrTracks (comma-separated
        /// asset keys, e.g. SaltwindBay,RedMesaSpeedway; default all), capture them and quit.
        /// </summary>
        public static void BuildAndCaptureAll()
        {
            int exitCode = 0;
            try
            {
                string only = null;
                string[] args = System.Environment.GetCommandLineArgs();
                for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-gtrTracks") only = args[i + 1];
                foreach (CircuitSpec spec in Circuits.All())
                {
                    if (only != null && System.Array.IndexOf(only.Split(','), spec.AssetKey) < 0) continue;
                    CircuitBuilder.BuildLayouts(spec, null);
                    CaptureLayouts(spec);
                }
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                exitCode = 1;
            }
            if (Application.isBatchMode) EditorApplication.Exit(exitCode);
        }

        /// <summary>Command-line entry point: build all Copperleaf Hills layouts, capture them and quit.</summary>
        public static void BuildAndCaptureCopperleaf()
        {
            int exitCode = 0;
            try
            {
                CircuitSpec spec = CopperleafHills.Create();
                CircuitBuilder.BuildLayouts(spec, null);
                CaptureLayouts(spec);
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                exitCode = 1;
            }
            if (Application.isBatchMode) EditorApplication.Exit(exitCode);
        }

        private static void CaptureLayouts(CircuitSpec spec)
        {
            foreach (var layout in spec.Layouts)
            {
                string path = CircuitBuilder.ScenePathFor(spec, layout);
                if (!File.Exists(path))
                {
                    Debug.LogWarning($"GTR: {path} not built yet, skipping its previews.");
                    continue;
                }
                EditorSceneManager.OpenScene(path);
                CaptureCurrentScene();
            }
        }

        /// <summary>Captures every preview view in the open scene. Returns the number of images.</summary>
        public static int CaptureCurrentScene()
        {
            Directory.CreateDirectory(OutputDir);
            int count = 0;
            foreach (var info in Object.FindObjectsByType<TrackInfo>())
            {
                Transform views = info.transform.Find("Preview Views");
                if (views == null) continue;
                Color background = Camera.main != null ? Camera.main.backgroundColor : RenderSettings.fogColor;
                string prefix = $"{info.TrackName}_{info.LayoutName}".Replace(" ", "");
                foreach (Transform view in views)
                {
                    // The overview is far above the track, where the race-distance fog would hide everything.
                    bool fog = RenderSettings.fog;
                    if (view.name == "Aerial") RenderSettings.fog = false;
                    byte[] png;
                    try { png = Render(view.position, view.rotation, background); }
                    finally { RenderSettings.fog = fog; }
                    string file = Path.Combine(OutputDir, $"{prefix}_{view.name.Replace(" ", "")}.png");
                    File.WriteAllBytes(file, png);
                    count++;
                }
            }
            if (count > 0) Debug.Log($"GTR: saved {count} preview images to {OutputDir}");
            return count;
        }

        private static byte[] Render(Vector3 position, Quaternion rotation, Color background)
        {
            var go = new GameObject("GTR Preview Camera") { hideFlags = HideFlags.HideAndDontSave };
            var cam = go.AddComponent<Camera>();
            cam.enabled = false;
            cam.transform.SetPositionAndRotation(position, rotation);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = background;
            cam.fieldOfView = 60f;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 800f;
            cam.allowMSAA = false;
            cam.allowHDR = false;

            var target = new RenderTexture(Width, Height, 24) { filterMode = FilterMode.Point, antiAliasing = 1 };
            target.Create();
            Shader.SetGlobalVector(SnapResolutionId, new Vector4(Width, Height, 0f, 0f));
            try
            {
                var request = new RenderPipeline.StandardRequest { destination = target };
                if (RenderPipeline.SupportsRenderRequest(cam, request))
                {
                    RenderPipeline.SubmitRenderRequest(cam, request);
                }
                else
                {
                    cam.targetTexture = target;
                    cam.Render();
                    cam.targetTexture = null;
                }

                var previous = RenderTexture.active;
                RenderTexture.active = target;
                var small = new Texture2D(Width, Height, TextureFormat.RGB24, false);
                small.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                small.Apply();
                RenderTexture.active = previous;

                var big = new Texture2D(Width * Upscale, Height * Upscale, TextureFormat.RGB24, false);
                Color[] source = small.GetPixels();
                var output = new Color[big.width * big.height];
                float steps = ColorLevels - 1f;
                for (int y = 0; y < Height; y++)
                {
                    for (int x = 0; x < Width; x++)
                    {
                        // Same reduction as the GTR/Retro Screen shader: ordered dither, 15-bit colour.
                        Color c = source[y * Width + x];
                        float threshold = Bayer[(y & 3) * 4 + (x & 3)] / 16f - 0.5f;
                        c.r = Mathf.Clamp01(Mathf.Floor(Mathf.Clamp01(c.r) * steps + 0.5f + threshold) / steps);
                        c.g = Mathf.Clamp01(Mathf.Floor(Mathf.Clamp01(c.g) * steps + 0.5f + threshold) / steps);
                        c.b = Mathf.Clamp01(Mathf.Floor(Mathf.Clamp01(c.b) * steps + 0.5f + threshold) / steps);
                        for (int dy = 0; dy < Upscale; dy++)
                            for (int dx = 0; dx < Upscale; dx++)
                                output[(y * Upscale + dy) * big.width + x * Upscale + dx] = c;
                    }
                }
                big.SetPixels(output);
                big.Apply();
                byte[] png = big.EncodeToPNG();
                Object.DestroyImmediate(small);
                Object.DestroyImmediate(big);
                return png;
            }
            finally
            {
                Shader.SetGlobalVector(SnapResolutionId, Vector4.zero);
                target.Release();
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(go);
            }
        }
    }
}
