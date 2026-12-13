using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace GTR.EditorTools.Cars
{
    /// <summary>
    /// Renders preview images of every car model in Assets/_Project/Art/Cars with the game's
    /// retro look (320x240, vertex snapping, 15-bit colour with ordered dithering, scaled up 4x),
    /// plus one clean high-resolution shot per car and a line-up of the whole roster.
    /// Also writes report.txt with each model's size, triangle count and wheel positions,
    /// so the import (scale, axes, wheel positions) can be checked without opening the scene.
    ///
    /// Menu: GTR > Cars > Capture Showroom Previews. Images go to Screenshots/Cars (not committed).
    /// Command line:
    ///   Unity -batchmode -projectPath . -executeMethod GTR.EditorTools.Cars.CarShowroom.CaptureBatch [-gtrShotDir path]
    /// </summary>
    public static class CarShowroom
    {
        private const int Width = 320;
        private const int Height = 240;
        private const int Upscale = 4;
        private const int ColorLevels = 32;
        private const float FieldOfView = 34f;
        private const float LineupAzimuth = 28f;
        private const float LineupElevation = 22f;
        private const float FrameMargin = 0.04f;   // of the image, on every side of the line-up
        private static readonly int SnapResolutionId = Shader.PropertyToID("_GTR_SnapResolution");
        private static readonly Color Background = new Color(0.55f, 0.62f, 0.72f);

        private static readonly float[] Bayer =
        {
            0f, 8f, 2f, 10f,
            12f, 4f, 14f, 6f,
            3f, 11f, 1f, 9f,
            15f, 7f, 13f, 5f,
        };

        public static string DefaultDirectory =>
            Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "Cars");

        [MenuItem("GTR/Cars/Capture Showroom Previews", priority = 90)]
        public static void CaptureMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            string dir = CaptureAll(DefaultDirectory);
            EditorUtility.RevealInFinder(dir);
        }

        /// <summary>Command-line entry point: captures every car and quits.</summary>
        public static void CaptureBatch()
        {
            int exitCode = 0;
            try
            {
                string dir = DefaultDirectory;
                string[] args = Environment.GetCommandLineArgs();
                for (int i = 0; i < args.Length - 1; i++)
                    if (args[i] == "-gtrShotDir") dir = args[i + 1];
                CaptureAll(dir);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                exitCode = 1;
            }
            if (Application.isBatchMode) EditorApplication.Exit(exitCode);
        }

        public static List<GameObject> FindCarModels()
        {
            var models = new List<GameObject>();
            string folder = CarModelPostprocessor.CarsFolder.TrimEnd('/');
            if (!AssetDatabase.IsValidFolder(folder)) return models;
            foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { folder }))
            {
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                if (model != null) models.Add(model);
            }
            models.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            return models;
        }

        private static string CaptureAll(string dir)
        {
            Directory.CreateDirectory(dir);
            List<GameObject> models = FindCarModels();
            if (models.Count == 0)
                throw new InvalidOperationException($"No car models found in {CarModelPostprocessor.CarsFolder}.");

            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Material groundMaterial = SetupStage();
            var report = new StringBuilder();

            foreach (GameObject model in models)
            {
                var car = (GameObject)PrefabUtility.InstantiatePrefab(model);
                car.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                Bounds b = WorldBounds(car);
                Describe(model, car, b, report);
                var target = new Vector3(0f, b.size.y * 0.42f, b.center.z);
                float dist = Mathf.Max(b.size.x, b.size.z) * 1.15f + 1.2f;
                Save(dir, model.name + "_front34", target, 35f, 12f, dist, true);
                Save(dir, model.name + "_rear34", target, 150f, 14f, dist, true);
                Save(dir, model.name + "_side", target, 90f, 4f, dist * 1.08f, true);
                Save(dir, model.name + "_front34_clean", target, 35f, 12f, dist, false);
                Object.DestroyImmediate(car);
            }

            // The whole roster side by side.
            var lineup = new List<GameObject>();
            const float spacing = 2.7f;
            for (int i = 0; i < models.Count; i++)
            {
                var car = (GameObject)PrefabUtility.InstantiatePrefab(models[i]);
                car.transform.SetPositionAndRotation(new Vector3((i - (models.Count - 1) * 0.5f) * spacing, 0f, 0f),
                    Quaternion.identity);
                lineup.Add(car);
            }
            var carBounds = new List<Bounds>();
            foreach (GameObject car in lineup) carBounds.Add(WorldBounds(car));
            FrameAll(carBounds, LineupAzimuth, LineupElevation, out Vector3 centre, out float lineupDistance);
            Save(dir, "_lineup", centre, LineupAzimuth, LineupElevation, lineupDistance, true);
            Save(dir, "_lineup_clean", centre, LineupAzimuth, LineupElevation, lineupDistance, false);
            foreach (GameObject car in lineup) Object.DestroyImmediate(car);
            Object.DestroyImmediate(groundMaterial);

            File.WriteAllText(Path.Combine(dir, "report.txt"), report.ToString());
            Debug.Log($"GTR: car previews for {models.Count} models written to {dir}\n{report}");
            return dir;
        }

        // ------------------------------------------------------------------ scene

        private static Material SetupStage()
        {
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.68f, 0.78f);
            RenderSettings.ambientEquatorColor = new Color(0.46f, 0.48f, 0.52f);
            RenderSettings.ambientGroundColor = new Color(0.26f, 0.25f, 0.24f);
            RenderSettings.fog = false;
            DynamicGI.UpdateEnvironment();

            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.96f, 0.88f);
            sun.intensity = 1.15f;
            sun.shadows = LightShadows.None;
            sun.transform.rotation = Quaternion.Euler(42f, -135f, 0f);
            RenderSettings.sun = sun;

            var checker = new Texture2D(2, 2, TextureFormat.RGB24, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Repeat,
                hideFlags = HideFlags.HideAndDontSave,
            };
            var a = new Color(0.40f, 0.40f, 0.42f);
            var c = new Color(0.36f, 0.36f, 0.38f);
            checker.SetPixels(new[] { a, c, c, a });
            checker.Apply();

            Shader shader = Shader.Find("GTR/Retro Lit");
            var material = new Material(shader != null ? shader : Shader.Find("Universal Render Pipeline/Lit"))
            {
                hideFlags = HideFlags.HideAndDontSave,
            };
            material.SetTexture("_BaseMap", checker);
            material.SetTextureScale("_BaseMap", new Vector2(40f, 40f));

            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Showroom Floor";
            ground.transform.localScale = new Vector3(8f, 1f, 8f);
            ground.GetComponent<MeshRenderer>().sharedMaterial = material;
            return material;
        }

        private static Bounds WorldBounds(GameObject root)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return new Bounds(root.transform.position, Vector3.one);
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            return b;
        }

        private static void Describe(GameObject model, GameObject car, Bounds b, StringBuilder report)
        {
            int triangles = 0;
            foreach (MeshFilter mf in car.GetComponentsInChildren<MeshFilter>())
                if (mf.sharedMesh != null) triangles += (int)(mf.sharedMesh.GetIndexCount(0) / 3);
            report.AppendLine($"{model.name}: size {b.size.x:F2} x {b.size.y:F2} x {b.size.z:F2} m " +
                              $"(centre z {b.center.z:F2}, min y {b.min.y:F2}), {triangles} triangles");
            foreach (Transform t in car.GetComponentsInChildren<Transform>())
            {
                if (t == car.transform || t.name.StartsWith("Car_") || t.name == "Body")
                    report.AppendLine($"  {t.name}: local position {t.localPosition}, rotation {t.localEulerAngles}, " +
                                      $"scale {t.localScale}");
            }
            foreach (string wheel in new[] { "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR" })
            {
                Transform t = FindDeep(car.transform, wheel);
                if (t == null)
                {
                    report.AppendLine($"  {wheel}: MISSING");
                    continue;
                }
                Vector3 p = t.position;
                bool left = wheel[wheel.Length - 1] == 'L';
                bool front = wheel[wheel.Length - 2] == 'F';
                bool ok = (left ? p.x < 0f : p.x > 0f) && (front ? p.z > 0f : p.z < 0f);
                report.AppendLine($"  {wheel}: position {p.x:F3}, {p.y:F3}, {p.z:F3}, rotation " +
                                  $"{t.rotation.eulerAngles}{(ok ? "" : "  <-- unexpected side")}");
            }
        }

        private static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;
            foreach (Transform child in root)
            {
                Transform found = FindDeep(child, name);
                if (found != null) return found;
            }
            return null;
        }

        // ------------------------------------------------------------------ rendering

        private static void Save(string dir, string name, Vector3 target, float azimuth, float elevation,
            float distance, bool retro)
        {
            Orbit(target, azimuth, elevation, distance, out Vector3 position, out Quaternion rotation);
            byte[] png = retro ? RenderRetro(position, rotation) : RenderClean(position, rotation);
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), png);
        }

        /// <summary>Camera pose looking at target from an azimuth (0 = in front of the car) and elevation.</summary>
        private static void Orbit(Vector3 target, float azimuth, float elevation, float distance,
            out Vector3 position, out Quaternion rotation)
        {
            float az = azimuth * Mathf.Deg2Rad;
            float el = elevation * Mathf.Deg2Rad;
            Vector3 offset = new Vector3(Mathf.Sin(az) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Cos(az) * Mathf.Cos(el));
            position = target + offset * distance;
            rotation = Quaternion.LookRotation(target - position, Vector3.up);
        }

        /// <summary>
        /// Finds a target and distance that fit every box in the frame with a margin, centred in the
        /// image (seen at an angle, the near end of a line-up looks bigger than the far end).
        /// </summary>
        private static void FrameAll(List<Bounds> boxes, float azimuth, float elevation,
            out Vector3 target, out float distance)
        {
            Bounds all = boxes[0];
            foreach (Bounds b in boxes) all.Encapsulate(b);
            target = all.center;
            Camera cam = MakeCamera(Vector3.zero, Quaternion.identity);
            try
            {
                distance = FitDistance(cam, boxes, target, azimuth, elevation);
                float tanHalf = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
                for (int pass = 0; pass < 3; pass++)
                {
                    Rect r = ViewportRect(cam, boxes);
                    target += cam.transform.right * ((r.center.x - 0.5f) * 2f * tanHalf * cam.aspect * distance)
                            + cam.transform.up * ((r.center.y - 0.5f) * 2f * tanHalf * distance);
                    distance = FitDistance(cam, boxes, target, azimuth, elevation);
                }
            }
            finally
            {
                Object.DestroyImmediate(cam.gameObject);
            }
        }

        // Smallest distance at which every box is inside the frame; leaves cam posed there.
        private static float FitDistance(Camera cam, List<Bounds> boxes, Vector3 target, float azimuth,
            float elevation)
        {
            float near = 0.5f, far = 1000f;
            for (int i = 0; i < 32; i++)
            {
                float mid = (near + far) * 0.5f;
                PlaceCamera(cam, target, azimuth, elevation, mid);
                Rect r = ViewportRect(cam, boxes);
                bool fits = r.xMin >= FrameMargin && r.xMax <= 1f - FrameMargin &&
                            r.yMin >= FrameMargin && r.yMax <= 1f - FrameMargin;
                if (fits) far = mid; else near = mid;
            }
            PlaceCamera(cam, target, azimuth, elevation, far);
            return far;
        }

        private static void PlaceCamera(Camera cam, Vector3 target, float azimuth, float elevation, float distance)
        {
            Orbit(target, azimuth, elevation, distance, out Vector3 position, out Quaternion rotation);
            cam.transform.SetPositionAndRotation(position, rotation);
        }

        // Screen extent of the boxes' corners in viewport units (0..1); a corner behind the camera
        // counts as far outside the frame.
        private static Rect ViewportRect(Camera cam, List<Bounds> boxes)
        {
            float xMin = float.MaxValue, yMin = float.MaxValue, xMax = float.MinValue, yMax = float.MinValue;
            foreach (Bounds b in boxes)
            {
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3(
                        (i & 1) == 0 ? b.min.x : b.max.x,
                        (i & 2) == 0 ? b.min.y : b.max.y,
                        (i & 4) == 0 ? b.min.z : b.max.z);
                    Vector3 v = cam.WorldToViewportPoint(corner);
                    if (v.z <= cam.nearClipPlane) return new Rect(-10f, -10f, 20f, 20f);
                    xMin = Mathf.Min(xMin, v.x);
                    xMax = Mathf.Max(xMax, v.x);
                    yMin = Mathf.Min(yMin, v.y);
                    yMax = Mathf.Max(yMax, v.y);
                }
            }
            return Rect.MinMaxRect(xMin, yMin, xMax, yMax);
        }

        private static Camera MakeCamera(Vector3 position, Quaternion rotation)
        {
            var go = new GameObject("GTR Showroom Camera") { hideFlags = HideFlags.HideAndDontSave };
            var cam = go.AddComponent<Camera>();
            cam.enabled = false;
            cam.transform.SetPositionAndRotation(position, rotation);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Background;
            cam.fieldOfView = FieldOfView;
            cam.aspect = (float)Width / Height;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 500f;
            cam.allowMSAA = false;
            cam.allowHDR = false;
            return cam;
        }

        private static void RenderInto(Camera cam, RenderTexture target)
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
        }

        private static Texture2D ReadBack(RenderTexture target)
        {
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            var tex = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            tex.Apply();
            RenderTexture.active = previous;
            return tex;
        }

        private static byte[] RenderRetro(Vector3 position, Quaternion rotation)
        {
            Camera cam = MakeCamera(position, rotation);
            var target = new RenderTexture(Width, Height, 24) { filterMode = FilterMode.Point, antiAliasing = 1 };
            target.Create();
            Shader.SetGlobalVector(SnapResolutionId, new Vector4(Width, Height, 0f, 0f));
            try
            {
                RenderInto(cam, target);
                Texture2D small = ReadBack(target);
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
                Object.DestroyImmediate(cam.gameObject);
            }
        }

        private static byte[] RenderClean(Vector3 position, Quaternion rotation)
        {
            Camera cam = MakeCamera(position, rotation);
            var target = new RenderTexture(Width * Upscale, Height * Upscale, 24) { antiAliasing = 1 };
            target.Create();
            Shader.SetGlobalVector(SnapResolutionId, Vector4.zero);
            try
            {
                RenderInto(cam, target);
                Texture2D image = ReadBack(target);
                byte[] png = image.EncodeToPNG();
                Object.DestroyImmediate(image);
                return png;
            }
            finally
            {
                target.Release();
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(cam.gameObject);
            }
        }
    }
}
