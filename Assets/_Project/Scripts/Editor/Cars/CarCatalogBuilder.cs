using System.Collections.Generic;
using System.Text;
using GTR.Vehicles;
using UnityEditor;
using UnityEngine;

namespace GTR.EditorTools.Cars
{
    /// <summary>
    /// Writes a CarSpec asset per roster car (from CarRoster) and the CarCatalog the game loads,
    /// plus the shared resources cars need at runtime (body physics material, shadow material).
    /// </summary>
    public static class CarCatalogBuilder
    {
        public const string ResourcesDir = TestSceneBuilder.Root + "/Resources";
        public const string SpecDir = TestSceneBuilder.Root + "/Data/Cars";
        private const string CatalogPath = ResourcesDir + "/" + CarCatalog.ResourcePath + ".asset";
        private const string BodyMaterialPath = ResourcesDir + "/" + CarFactory.BodyMaterialResource + ".physicMaterial";
        private const string ShadowMaterialPath = ResourcesDir + "/" + CarFactory.ShadowMaterialResource + ".mat";
        private const string GhostMaterialPath = ResourcesDir + "/" + CarFactory.GhostMaterialResource + ".mat";

        [MenuItem("GTR/Cars/Build Car Catalog", priority = 0)]
        public static void BuildMenu()
        {
            CarCatalog catalog = Build();
            Selection.activeObject = catalog;
            Debug.Log(Describe(catalog));
        }

        /// <summary>Builds the catalog if it's missing or out of step with the roster.</summary>
        public static CarCatalog EnsureCatalog()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<CarCatalog>(CatalogPath);
            if (catalog == null || catalog.Cars.Count != CarRoster.Cars.Length) return Build();
            EnsureResources();
            return catalog;
        }

        public static CarCatalog Build()
        {
            TestSceneBuilder.EnsureFolder(ResourcesDir);
            TestSceneBuilder.EnsureFolder(SpecDir);
            EnsureResources();

            var specs = new List<CarSpec>();
            foreach (CarRoster.Entry entry in CarRoster.Cars)
            {
                string path = $"{SpecDir}/{entry.Id}.asset";
                var spec = AssetDatabase.LoadAssetAtPath<CarSpec>(path);
                if (spec == null)
                {
                    spec = ScriptableObject.CreateInstance<CarSpec>();
                    AssetDatabase.CreateAsset(spec, path);
                }

                CarRoster.Apply(entry, spec);
                spec.model = AssetDatabase.LoadAssetAtPath<GameObject>($"{CarModelPostprocessor.CarsFolder}{entry.Id}/{entry.Id}.fbx");
                spec.wheelRadius = MeasureWheelRadius(spec.model);
                if (spec.model == null) Debug.LogWarning($"GTR: no model for {entry.Id}; it will drive as a box.");
                spec.ApplyDerivedValues();
                EditorUtility.SetDirty(spec);
                specs.Add(spec);
            }

            var catalog = AssetDatabase.LoadAssetAtPath<CarCatalog>(CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<CarCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }
            catalog.SetCars(specs);
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            return catalog;
        }

        private static float MeasureWheelRadius(GameObject model)
        {
            if (model == null) return 0.32f;
            foreach (Transform t in model.GetComponentsInChildren<Transform>(true))
                if (t.name == "Wheel_FL") return Mathf.Max(0.2f, t.localPosition.y);
            return 0.32f;
        }

        private static void EnsureResources()
        {
            TestSceneBuilder.EnsureFolder(ResourcesDir);

            var body = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(BodyMaterialPath);
            if (body == null)
            {
                body = new PhysicsMaterial("CarBody");
                AssetDatabase.CreateAsset(body, BodyMaterialPath);
            }
            // Slippery, so the tyres alone decide grip and cars glance off walls.
            body.dynamicFriction = 0.05f;
            body.staticFriction = 0.05f;
            body.frictionCombine = PhysicsMaterialCombine.Minimum;
            body.bounciness = 0.1f;
            body.bounceCombine = PhysicsMaterialCombine.Minimum;
            EditorUtility.SetDirty(body);

            var shadow = AssetDatabase.LoadAssetAtPath<Material>(ShadowMaterialPath);
            Shader shader = Shader.Find("GTR/Blob Shadow");
            if (shadow == null && shader != null)
            {
                shadow = new Material(shader) { name = "BlobShadow" };
                AssetDatabase.CreateAsset(shadow, ShadowMaterialPath);
            }
            else if (shadow != null && shader != null && shadow.shader != shader)
            {
                shadow.shader = shader;
                EditorUtility.SetDirty(shadow);
            }

            // Time Trial ghost car (see GhostRunner).
            var ghost = AssetDatabase.LoadAssetAtPath<Material>(GhostMaterialPath);
            Shader ghostShader = Shader.Find("GTR/Ghost");
            if (ghost == null && ghostShader != null)
            {
                ghost = new Material(ghostShader) { name = CarFactory.GhostMaterialResource };
                AssetDatabase.CreateAsset(ghost, GhostMaterialPath);
            }
            else if (ghost != null && ghostShader != null && ghost.shader != ghostShader)
            {
                ghost.shader = ghostShader;
                EditorUtility.SetDirty(ghost);
            }
        }

        public static string Describe(CarCatalog catalog)
        {
            var text = new StringBuilder("GTR: car catalog\n");
            foreach (CarSpec s in catalog.Cars)
                text.AppendLine($"  {s.DisplayName,-28} {s.layout,-3} {s.peakPowerPS,4:0} PS {s.massKg,5:0} kg  " +
                                $"top {s.topSpeedKmh:0} km/h  final {s.finalDrive:0.00}  CdA {s.dragArea:0.00}  r {s.wheelRadius:0.000}");
            return text.ToString();
        }
    }
}
