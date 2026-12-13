using System.Collections.Generic;
using System.IO;
using GTR.Cameras;
using GTR.Input;
using GTR.Rendering;
using GTR.UI;
using GTR.Vehicles;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace GTR.EditorTools
{
    /// <summary>
    /// Builds the Phase 1 test scene from code: a flat field, an oval test track,
    /// some trackside blocks, the player's car and the retro camera.
    /// Menu: GTR > Build Test Scene.
    /// </summary>
    public static class TestSceneBuilder
    {
        internal const string Root = "Assets/_Project";
        private const string ScenePath = Root + "/Scenes/TestTrack.unity";
        internal const string GeneratedDir = Root + "/Generated";
        internal const string RetroLitShader = "GTR/Retro Lit";
        internal const string RetroScreenShader = "GTR/Retro Screen";

        /// <summary>
        /// The car the player drives in the test scene and on generated tracks: one of the models in
        /// Assets/_Project/Art/Cars (see docs/CARS.md). Falls back to the box placeholder if it's missing.
        /// </summary>
        internal const string PlayerCarId = "hoshiro_raiden_rs";

        internal static string PlayerCarModelPath =>
            $"{Cars.CarModelPostprocessor.CarsFolder}{PlayerCarId}/{PlayerCarId}.fbx";

        private static readonly Color SkyColor = new Color(0.55f, 0.70f, 0.90f);

        [MenuItem("GTR/Build Test Scene", priority = 0)]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            Shader lit = Shader.Find(RetroLitShader);
            Shader screen = Shader.Find(RetroScreenShader);
            if (lit == null || screen == null)
            {
                EditorUtility.DisplayDialog("GTR", "Retro shaders not found. Make sure the project uses URP and the shaders compiled without errors.", "OK");
                return;
            }

            EnsureFolder(GeneratedDir);
            EnsureFolder(Root + "/Scenes");

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // ---------- Atmosphere ----------
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.68f, 0.78f);
            RenderSettings.ambientEquatorColor = new Color(0.45f, 0.47f, 0.50f);
            RenderSettings.ambientGroundColor = new Color(0.25f, 0.24f, 0.22f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = SkyColor;
            RenderSettings.fogStartDistance = 60f;
            RenderSettings.fogEndDistance = 320f;

            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.1f;
            sun.color = new Color(1f, 0.96f, 0.88f);
            sun.shadows = LightShadows.None;
            sun.transform.rotation = Quaternion.Euler(50f, -35f, 0f);
            RenderSettings.sun = sun;

            // ---------- Materials ----------
            Material grass = MakeMaterial("Grass", lit, MakeTexture("Grass", 32, GrassPixel), new Vector2(120, 120));
            Material asphalt = MakeMaterial("Asphalt", lit, MakeTexture("Asphalt", 32, AsphaltPixel), Vector2.one);
            Material kerb = MakeMaterial("Kerb", lit, MakeTexture("Kerb", 16, KerbPixel), Vector2.one);
            Material carPaint = MakeMaterial("CarPaint", lit, null, Vector2.one, new Color(0.85f, 0.12f, 0.10f));
            Material carGlass = MakeMaterial("CarGlass", lit, null, Vector2.one, new Color(0.10f, 0.12f, 0.16f));
            Material tyre = MakeMaterial("Tyre", lit, null, Vector2.one, new Color(0.08f, 0.08f, 0.08f));
            var blockMats = new[]
            {
                MakeMaterial("BlockA", lit, null, Vector2.one, new Color(0.80f, 0.78f, 0.70f)),
                MakeMaterial("BlockB", lit, null, Vector2.one, new Color(0.55f, 0.60f, 0.68f)),
                MakeMaterial("BlockC", lit, null, Vector2.one, new Color(0.70f, 0.55f, 0.42f)),
            };

            // ---------- Ground ----------
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.localScale = new Vector3(80f, 1f, 80f); // 800 m square
            ground.GetComponent<MeshRenderer>().sharedMaterial = grass;

            // ---------- Track ----------
            var trackPoints = OvalCenterline(160f, 90f, 40f, 128);
            var road = new GameObject("Track Surface");
            road.transform.position = new Vector3(0f, 0.02f, 0f);
            Mesh roadMesh = SaveMesh(BuildRibbon(trackPoints, -7f, 7f, 14f), "TrackSurface");
            road.AddComponent<MeshFilter>().sharedMesh = roadMesh;
            road.AddComponent<MeshRenderer>().sharedMaterial = asphalt;
            road.AddComponent<MeshCollider>().sharedMesh = roadMesh;

            var kerbs = new GameObject("Kerbs");
            kerbs.transform.position = new Vector3(0f, 0.03f, 0f);
            var kerbMesh = new CombineInstance[2];
            kerbMesh[0].mesh = BuildRibbon(trackPoints, -8.2f, -7f, 2f);
            kerbMesh[1].mesh = BuildRibbon(trackPoints, 7f, 8.2f, 2f);
            kerbMesh[0].transform = kerbMesh[1].transform = Matrix4x4.identity;
            var combinedKerbs = new Mesh { name = "Kerbs" };
            combinedKerbs.CombineMeshes(kerbMesh, true, true);
            combinedKerbs.RecalculateBounds();
            kerbs.AddComponent<MeshFilter>().sharedMesh = SaveMesh(combinedKerbs, "Kerbs");
            kerbs.AddComponent<MeshRenderer>().sharedMaterial = kerb;

            // ---------- Scenery ----------
            var scenery = new GameObject("Scenery");
            var random = new System.Random(1998);
            for (int i = 0; i < 70; i++)
            {
                int index = random.Next(trackPoints.Count);
                Vector3 p = trackPoints[index];
                Vector3 next = trackPoints[(index + 1) % trackPoints.Count];
                Vector3 side = Vector3.Cross(Vector3.up, (next - p).normalized);
                // The loop runs clockwise, so negative offsets are on the outside of the track.
                float offset = -(22f + (float)random.NextDouble() * 60f);
                var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
                block.name = $"Building {i:00}";
                block.transform.SetParent(scenery.transform);
                float h = 4f + (float)random.NextDouble() * 22f;
                block.transform.localScale = new Vector3(6f + (float)random.NextDouble() * 14f, h, 6f + (float)random.NextDouble() * 14f);
                block.transform.position = p + side * offset + Vector3.up * (h * 0.5f);
                block.transform.rotation = Quaternion.LookRotation(next - p);
                block.GetComponent<MeshRenderer>().sharedMaterial = blockMats[random.Next(blockMats.Length)];
            }

            // ---------- Car, camera and HUD ----------
            Vector3 start = trackPoints[0];
            Vector3 startDir = (trackPoints[1] - trackPoints[0]).normalized;
            CreatePlayerRig(start + Vector3.up * 0.6f, Quaternion.LookRotation(startDir), screen, SkyColor, 600f,
                carPaint, carGlass, tyre);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AddSceneToBuild(ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log($"GTR: built {ScenePath}. Press Play to drive.");
        }

        // ------------------------------------------------------------------ car

        /// <summary>
        /// Places the player's car (see <see cref="PlayerCarId"/>) with the retro chase camera and debug HUD.
        /// Shared by the test scene and the track builders. The materials are only used by the box
        /// placeholder, when the car model can't be found.
        /// </summary>
        internal static GameObject CreatePlayerRig(Vector3 position, Quaternion rotation, Shader screenShader,
            Color skyColor, float farClip, Material paint, Material glass, Material tyre)
        {
            GameObject car = BuildPlayerCar(paint, glass, tyre);
            car.transform.SetPositionAndRotation(position, rotation);
            Vector3 forward = rotation * Vector3.forward;

            var camObject = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camObject.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = skyColor;
            cam.fieldOfView = 60f;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = farClip;
            cam.allowMSAA = false;
            cam.allowHDR = false;

            var retro = camObject.AddComponent<RetroCamera>();
            SetField(retro, "screenShader", screenShader);

            var chase = camObject.AddComponent<ChaseCamera>();
            SetField(chase, "target", car.transform);
            camObject.transform.position = car.transform.position - forward * 6f + Vector3.up * 2f;
            camObject.transform.LookAt(car.transform);

            var input = car.GetComponent<PlayerDriverInput>();
            var controller = car.GetComponent<TestCarController>();
            SetField(controller, "driverInput", input);
            SetField(controller, "chaseCamera", chase);

            var hud = new GameObject("Debug HUD").AddComponent<DebugHud>();
            SetField(hud, "car", controller);
            SetField(hud, "driverInput", input);
            SetField(hud, "chaseCamera", chase);
            return car;
        }


        private static GameObject BuildPlayerCar(Material paint, Material glass, Material tyre)
        {
            var car = new GameObject("Test Car");

            var body = car.AddComponent<Rigidbody>();
            body.mass = 1200f;
            body.linearDamping = 0.05f;
            body.angularDamping = 2f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            var collider = car.AddComponent<BoxCollider>();
            collider.sharedMaterial = CarBodyPhysicsMaterial();

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerCarModelPath);
            if (model != null)
            {
                // The model's origin is on the ground under the car's centre, facing +Z.
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(model, car.transform);
                instance.transform.localPosition = Vector3.zero;
                instance.transform.localRotation = Quaternion.identity;

                var visual = car.AddComponent<CarVisual>();
                visual.FindWheels();

                // A slippery box from the tyres' contact patch to the roof, as wide as the body
                // (measured from the wheels, so the mirrors don't count). The car is still at the
                // origin here, so world bounds are local bounds.
                Bounds bounds = RendererBounds(instance);
                float width = bounds.size.x * 0.9f;
                if (visual.WheelFL != null && visual.WheelRL != null)
                    width = 2f * Mathf.Max(Mathf.Abs(visual.WheelFL.position.x), Mathf.Abs(visual.WheelRL.position.x)) + 0.25f;
                collider.center = new Vector3(0f, bounds.max.y * 0.5f, bounds.center.z);
                collider.size = new Vector3(width, bounds.max.y, bounds.size.z);
            }
            else
            {
                Debug.LogWarning($"GTR: car model {PlayerCarModelPath} not found, so the test car is the box placeholder.");
                collider.center = new Vector3(0f, 0.55f, 0f);
                collider.size = new Vector3(1.8f, 0.8f, 4.3f);

                AddBox(car.transform, "Body", new Vector3(0f, 0.55f, 0f), new Vector3(1.8f, 0.5f, 4.3f), paint);
                AddBox(car.transform, "Cabin", new Vector3(0f, 1.0f, -0.3f), new Vector3(1.5f, 0.45f, 2.0f), glass);
                AddBox(car.transform, "Spoiler", new Vector3(0f, 1.0f, -2.0f), new Vector3(1.7f, 0.08f, 0.35f), paint);

                float x = 0.82f, zFront = 1.35f, zRear = -1.35f;
                AddWheel(car.transform, "Wheel FL", new Vector3(-x, 0.33f, zFront), tyre);
                AddWheel(car.transform, "Wheel FR", new Vector3(x, 0.33f, zFront), tyre);
                AddWheel(car.transform, "Wheel RL", new Vector3(-x, 0.33f, zRear), tyre);
                AddWheel(car.transform, "Wheel RR", new Vector3(x, 0.33f, zRear), tyre);
            }

            car.AddComponent<PlayerDriverInput>();
            car.AddComponent<TestCarController>();
            return car;
        }

        // Zero-friction body so the arcade controller alone decides how the car slides. Reused if it
        // exists, so rebuilding a scene doesn't give it a new GUID.
        private static PhysicsMaterial CarBodyPhysicsMaterial()
        {
            string path = GeneratedDir + "/CarBody.physicMaterial";
            var material = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
            if (material == null)
            {
                material = new PhysicsMaterial("Car Body");
                AssetDatabase.CreateAsset(material, path);
            }
            material.dynamicFriction = 0f;
            material.staticFriction = 0f;
            material.frictionCombine = PhysicsMaterialCombine.Minimum;
            material.bounciness = 0.1f;
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Bounds RendererBounds(GameObject root)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return new Bounds(root.transform.position + Vector3.up * 0.7f, new Vector3(1.8f, 1.4f, 4.3f));
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            return bounds;
        }

        private static void AddBox(Transform parent, string name, Vector3 position, Vector3 size, Material material)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            Object.DestroyImmediate(box.GetComponent<Collider>());
            box.transform.SetParent(parent, false);
            box.transform.localPosition = position;
            box.transform.localScale = size;
            box.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        private static void AddWheel(Transform parent, string name, Vector3 position, Material material)
        {
            var wheel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            wheel.name = name;
            Object.DestroyImmediate(wheel.GetComponent<Collider>());
            wheel.transform.SetParent(parent, false);
            wheel.transform.localPosition = position;
            wheel.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            wheel.transform.localScale = new Vector3(0.66f, 0.12f, 0.66f);
            wheel.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        // ---------------------------------------------------------------- track

        /// <summary>A stadium-shaped loop: two straights joined by semicircles.</summary>
        private static List<Vector3> OvalCenterline(float straightLength, float width, float cornerRadius, int samples)
        {
            float r = Mathf.Min(cornerRadius, width * 0.5f);
            float halfStraight = straightLength * 0.5f;
            float perimeter = 2f * straightLength + 2f * Mathf.PI * r;
            var points = new List<Vector3>(samples);
            for (int i = 0; i < samples; i++)
            {
                float d = perimeter * i / samples;
                Vector3 p;
                if (d < straightLength)
                {
                    p = new Vector3(-r, 0f, -halfStraight + d);
                }
                else if (d < straightLength + Mathf.PI * r)
                {
                    float a = (d - straightLength) / r;
                    p = new Vector3(-r * Mathf.Cos(a), 0f, halfStraight + r * Mathf.Sin(a));
                }
                else if (d < 2f * straightLength + Mathf.PI * r)
                {
                    p = new Vector3(r, 0f, halfStraight - (d - straightLength - Mathf.PI * r));
                }
                else
                {
                    float a = (d - 2f * straightLength - Mathf.PI * r) / r;
                    p = new Vector3(r * Mathf.Cos(a), 0f, -halfStraight - r * Mathf.Sin(a));
                }
                points.Add(p);
            }
            return points;
        }

        /// <summary>A closed strip between two lateral offsets of a centreline.</summary>
        private static Mesh BuildRibbon(List<Vector3> centre, float leftOffset, float rightOffset, float uvLength)
        {
            int n = centre.Count;
            var vertices = new Vector3[(n + 1) * 2];
            var uvs = new Vector2[vertices.Length];
            var triangles = new int[n * 6];
            float distance = 0f;

            for (int i = 0; i <= n; i++)
            {
                Vector3 p = centre[i % n];
                Vector3 tangent = (centre[(i + 1) % n] - centre[(i - 1 + n) % n]).normalized;
                Vector3 side = Vector3.Cross(Vector3.up, tangent); // points to the right of travel
                if (i > 0) distance += Vector3.Distance(centre[(i - 1) % n], p);

                vertices[i * 2] = p + side * leftOffset;
                vertices[i * 2 + 1] = p + side * rightOffset;
                float v = distance / uvLength;
                uvs[i * 2] = new Vector2(0f, v);
                uvs[i * 2 + 1] = new Vector2(1f, v);
            }

            for (int i = 0; i < n; i++)
            {
                int a = i * 2, b = a + 1, c = a + 2, d = a + 3;
                int t = i * 6;
                triangles[t] = a; triangles[t + 1] = c; triangles[t + 2] = b;
                triangles[t + 3] = b; triangles[t + 4] = c; triangles[t + 5] = d;
            }

            var mesh = new Mesh { vertices = vertices, uv = uvs, triangles = triangles };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        // ------------------------------------------------------------ assets

        internal delegate Color PixelFunc(int x, int y, System.Random random);

        internal static Color GrassPixel(int x, int y, System.Random r)
        {
            float n = (float)r.NextDouble();
            return Color.Lerp(new Color(0.24f, 0.42f, 0.16f), new Color(0.33f, 0.52f, 0.20f), n);
        }

        internal static Color AsphaltPixel(int x, int y, System.Random r)
        {
            if (x == 0 || x == 31) return new Color(0.85f, 0.85f, 0.85f); // edge lines
            if ((x == 15 || x == 16) && (y % 16) < 8) return new Color(0.85f, 0.85f, 0.85f); // centre dashes
            float n = (float)r.NextDouble() * 0.06f;
            return new Color(0.27f + n, 0.27f + n, 0.29f + n);
        }

        internal static Color KerbPixel(int x, int y, System.Random r)
        {
            return (y / 8) % 2 == 0 ? new Color(0.85f, 0.12f, 0.10f) : new Color(0.92f, 0.92f, 0.92f);
        }

        internal static Texture2D MakeTexture(string name, int size, PixelFunc pixel)
        {
            string path = $"{GeneratedDir}/{name}.png";
            var random = new System.Random(name.GetHashCode());
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    texture.SetPixel(x, y, pixel(x, y, random));
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.filterMode = FilterMode.Point;
            importer.mipmapEnabled = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        internal static Material MakeMaterial(string name, Shader shader, Texture texture, Vector2 tiling, Color? color = null)
        {
            string path = $"{GeneratedDir}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            material.shader = shader;
            material.SetTexture("_BaseMap", texture);
            material.SetTextureScale("_BaseMap", tiling);
            material.SetColor("_BaseColor", color ?? Color.white);
            EditorUtility.SetDirty(material);
            return material;
        }

        internal static Mesh SaveMesh(Mesh mesh, string name)
        {
            string path = $"{GeneratedDir}/{name}.asset";
            AssetDatabase.DeleteAsset(path);
            mesh.name = name;
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        // ------------------------------------------------------------- helpers

        internal static void SetField(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        internal static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        internal static void AddSceneToBuild(string path)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (scenes.Exists(s => s.path == path)) return;
            scenes.Insert(0, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
