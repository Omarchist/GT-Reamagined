using System.Collections.Generic;
using System.IO;
using GTR.EditorTools.Cars;
using GTR.EditorTools.Tracks;
using GTR.Race;
using GTR.Rendering;
using GTR.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace GTR.EditorTools
{
    /// <summary>
    /// Builds everything the game needs to start from the main menu: the car catalog, every
    /// track scene, the track catalog, the MainMenu scene with its turntable, and the
    /// build scene list (MainMenu first). Menu: GTR > Build Main Menu.
    /// </summary>
    public static class MainMenuBuilder
    {
        public const string ScenePath = TestSceneBuilder.Root + "/Scenes/" + GameSession.MainMenuScene + ".unity";
        private const string TestScenePath = TestSceneBuilder.Root + "/Scenes/TestTrack.unity";
        private const string TrackCatalogPath = CarCatalogBuilder.ResourcesDir + "/" + TrackCatalog.ResourcePath + ".asset";

        private static readonly Color Backdrop = new Color(0.07f, 0.09f, 0.16f);

        [MenuItem("GTR/Build Main Menu", priority = -10)]
        public static void BuildMenu()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build();
        }

        /// <summary>Batch mode entry point.</summary>
        public static void Build()
        {
            CarCatalogBuilder.Build();

            // Rebuild every track scene so each has the current car rig and race session.
            TestSceneBuilder.Build();
            List<CircuitSpec> circuits = Circuits.All();
            foreach (CircuitSpec circuit in circuits) CircuitBuilder.BuildLayouts(circuit, null);

            List<TrackCatalog.Entry> tracks = BuildTrackCatalog(circuits);
            BuildScene();
            SetBuildScenes(tracks);
            AssetDatabase.SaveAssets();
            Debug.Log($"GTR: built {ScenePath} with {tracks.Count} tracks. Press Play to start from the menu.");
        }

        private static List<TrackCatalog.Entry> BuildTrackCatalog(List<CircuitSpec> circuits)
        {
            var entries = new List<TrackCatalog.Entry>();
            foreach (CircuitSpec circuit in circuits)
            {
                foreach (LayoutSpec layout in circuit.Layouts)
                {
                    string path = CircuitBuilder.ScenePathFor(circuit, layout);
                    if (!File.Exists(path)) continue;
                    entries.Add(new TrackCatalog.Entry
                    {
                        displayName = $"{circuit.TrackName} {layout.Name}",
                        sceneName = Path.GetFileNameWithoutExtension(path),
                        lengthKm = ReadLength(path),
                        outline = ReadOutline(path),
                    });
                }
            }
            if (File.Exists(TestScenePath))
                entries.Add(new TrackCatalog.Entry { displayName = "Test Oval", sceneName = "TestTrack", lengthKm = ReadLength(TestScenePath) });

            var catalog = AssetDatabase.LoadAssetAtPath<TrackCatalog>(TrackCatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<TrackCatalog>();
                AssetDatabase.CreateAsset(catalog, TrackCatalogPath);
            }
            catalog.SetTracks(entries);
            EditorUtility.SetDirty(catalog);
            return entries;
        }

        /// <summary>Reads the lap length from the TrackInfo serialized in a scene file.</summary>
        private static float ReadLength(string scenePath)
        {
            foreach (string line in File.ReadLines(scenePath))
            {
                string trimmed = line.Trim();
                if (!trimmed.StartsWith("lengthMeters:")) continue;
                if (float.TryParse(trimmed.Substring("lengthMeters:".Length).Trim(),
                        System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float meters))
                    return meters / 1000f;
            }
            return 0f;
        }

        /// <summary>
        /// The track map: TrackInfo's centreline read from the saved scene (x, z of each point),
        /// thinned to about 120 points and scaled into a unit square (north up).
        /// </summary>
        private static Vector2[] ReadOutline(string scenePath)
        {
            var points = new List<Vector2>();
            bool inList = false;
            var culture = System.Globalization.CultureInfo.InvariantCulture;
            foreach (string line in File.ReadLines(scenePath))
            {
                string t = line.Trim();
                if (t.StartsWith("centreline:")) { inList = true; points.Clear(); continue; }
                if (!inList) continue;
                if (!t.StartsWith("- {x:")) { if (points.Count > 0) break; continue; }
                string[] parts = t.Trim('-', ' ', '{', '}').Split(',');
                if (parts.Length < 3) continue;
                if (float.TryParse(parts[0].Split(':')[1], System.Globalization.NumberStyles.Float, culture, out float x) &&
                    float.TryParse(parts[2].Split(':')[1], System.Globalization.NumberStyles.Float, culture, out float z))
                    points.Add(new Vector2(x, z));
            }
            if (points.Count < 4) return new Vector2[0];

            int step = Mathf.Max(1, points.Count / 120);
            var thin = new List<Vector2>();
            for (int i = 0; i < points.Count; i += step) thin.Add(points[i]);
            Vector2 min = thin[0], max = thin[0];
            foreach (Vector2 p in thin) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
            float size = Mathf.Max(max.x - min.x, max.y - min.y, 1f);
            Vector2 pad = new Vector2(size - (max.x - min.x), size - (max.y - min.y)) * 0.5f;
            for (int i = 0; i < thin.Count; i++) thin[i] = (thin[i] - min + pad) / size;
            return thin.ToArray();
        }

        private static void BuildScene()
        {
            Shader lit = Shader.Find(TestSceneBuilder.RetroLitShader);
            Shader screen = Shader.Find(TestSceneBuilder.RetroScreenShader);

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.6f, 0.75f);
            RenderSettings.ambientEquatorColor = new Color(0.35f, 0.37f, 0.45f);
            RenderSettings.ambientGroundColor = new Color(0.15f, 0.15f, 0.2f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = Backdrop;
            RenderSettings.fogStartDistance = 10f;
            RenderSettings.fogEndDistance = 40f;

            var key = new GameObject("Key Light").AddComponent<Light>();
            key.type = LightType.Directional;
            key.intensity = 1.25f;
            key.color = new Color(1f, 0.97f, 0.9f);
            key.shadows = LightShadows.None;
            key.transform.rotation = Quaternion.Euler(38f, 150f, 0f);
            RenderSettings.sun = key;

            // Showroom floor: a big checkered disc with a raised turntable.
            TestSceneBuilder.EnsureFolder(TestSceneBuilder.GeneratedDir + "/Menu");
            Material floorMat = TestSceneBuilder.MakeMaterial("Menu/Floor", lit,
                TestSceneBuilder.MakeTexture("Menu/Floor", 16, FloorPixel), new Vector2(24f, 24f));
            Material plateMat = TestSceneBuilder.MakeMaterial("Menu/Turntable", lit,
                TestSceneBuilder.MakeTexture("Menu/Turntable", 16, PlatePixel), new Vector2(3f, 3f));

            var floor = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            floor.name = "Floor";
            Object.DestroyImmediate(floor.GetComponent<Collider>());
            floor.transform.position = new Vector3(0f, -0.06f, 0f);
            floor.transform.localScale = new Vector3(60f, 0.05f, 60f);
            floor.GetComponent<MeshRenderer>().sharedMaterial = floorMat;

            var turntable = new GameObject("Turntable").transform;
            var plate = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            plate.name = "Plate";
            Object.DestroyImmediate(plate.GetComponent<Collider>());
            plate.transform.SetParent(turntable, false);
            plate.transform.localPosition = new Vector3(0f, -0.04f, 0f);
            plate.transform.localScale = new Vector3(6.2f, 0.04f, 6.2f);
            plate.GetComponent<MeshRenderer>().sharedMaterial = plateMat;

            // Camera: the car sits left of centre, leaving room for the info panel on the right.
            var camObject = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camObject.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Backdrop;
            cam.fieldOfView = 38f;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 80f;
            cam.allowMSAA = false;
            cam.allowHDR = false;
            // Looking past the car's right-hand side puts it in the left third of the screen,
            // with room for the longest cars to turn without leaving the frame.
            camObject.transform.position = new Vector3(-2.5f, 2.3f, 10.2f);
            camObject.transform.LookAt(new Vector3(-2.5f, 0.35f, 0f));

            var retro = camObject.AddComponent<RetroCamera>();
            TestSceneBuilder.SetField(retro, "screenShader", screen);

            var menu = new GameObject("Main Menu").AddComponent<MainMenu>();
            TestSceneBuilder.SetField(menu, "menuCamera", cam);
            TestSceneBuilder.SetField(menu, "retroCamera", retro);
            TestSceneBuilder.SetField(menu, "turntable", turntable);

            EditorSceneManager.SaveScene(scene, ScenePath);
        }

        private static void SetBuildScenes(List<TrackCatalog.Entry> tracks)
        {
            var scenes = new List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(ScenePath, true) };
            var seen = new HashSet<string> { ScenePath };

            void Add(string path)
            {
                if (seen.Add(path) && File.Exists(path)) scenes.Add(new EditorBuildSettingsScene(path, true));
            }

            foreach (TrackCatalog.Entry track in tracks)
                Add(track.sceneName == "TestTrack" ? TestScenePath : $"{CircuitBuilder.ScenesDir}/{track.sceneName}.unity");
            foreach (EditorBuildSettingsScene existing in EditorBuildSettings.scenes) Add(existing.path);
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private static Color FloorPixel(int x, int y, System.Random r)
        {
            bool dark = ((x / 8) + (y / 8)) % 2 == 0;
            float n = (float)r.NextDouble() * 0.03f;
            return dark ? new Color(0.16f + n, 0.17f + n, 0.21f + n) : new Color(0.22f + n, 0.23f + n, 0.28f + n);
        }

        private static Color PlatePixel(int x, int y, System.Random r)
        {
            float n = (float)r.NextDouble() * 0.04f;
            bool line = x % 8 == 0;
            return line ? new Color(0.30f, 0.31f, 0.34f) : new Color(0.42f + n, 0.43f + n, 0.46f + n);
        }
    }
}
