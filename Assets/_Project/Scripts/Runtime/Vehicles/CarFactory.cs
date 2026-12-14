using System;
using GTR.Input;
using UnityEngine;

namespace GTR.Vehicles
{
    /// <summary>
    /// Builds a drivable car from a <see cref="CarSpec"/>: rigidbody, body collider, model,
    /// wheels, physics, lamps and a blob shadow. Used at runtime by the race session and by the
    /// editor scene builders.
    /// </summary>
    public static class CarFactory
    {
        public const string PlayerCarName = "Player Car";
        public const string BodyMaterialResource = "CarBody";
        public const string ShadowMaterialResource = "BlobShadow";
        public const string GhostMaterialResource = "CarGhost";
        private const float GroundClearance = 0.2f;

        /// <param name="instantiate">How to create the model (the editor keeps prefab links). Defaults to Object.Instantiate.</param>
        public static VehicleController Build(CarSpec spec, Vector3 position, Quaternion rotation, bool player,
            DrivingAssists assists = null, Func<GameObject, Transform, GameObject> instantiate = null)
        {
            if (spec == null) throw new ArgumentNullException(nameof(spec));

            var root = new GameObject(player ? PlayerCarName : spec.DisplayName);
            var body = root.AddComponent<Rigidbody>();
            body.mass = spec.massKg;
            var collider = root.AddComponent<BoxCollider>();
            collider.sharedMaterial = Resources.Load<PhysicsMaterial>(BodyMaterialResource);

            Bounds bounds = new Bounds(new Vector3(0f, 0.7f, 0f), new Vector3(1.75f, 1.3f, 4.3f));
            if (spec.model != null)
            {
                GameObject instance = instantiate != null
                    ? instantiate(spec.model, root.transform)
                    : UnityEngine.Object.Instantiate(spec.model, root.transform);
                instance.name = spec.model.name;
                instance.transform.localPosition = Vector3.zero;
                instance.transform.localRotation = Quaternion.identity;
                bounds = LocalBounds(instance, root.transform);

                var visual = root.AddComponent<CarVisual>();
                visual.FindWheels();
                if (visual.WheelFL != null && visual.WheelRL != null)
                {
                    float halfTrack = Mathf.Max(Mathf.Abs(visual.WheelFL.localPosition.x), Mathf.Abs(visual.WheelRL.localPosition.x));
                    bounds.size = new Vector3(Mathf.Min(bounds.size.x, 2f * halfTrack + 0.3f), bounds.size.y, bounds.size.z);
                }
            }
            else
            {
                Debug.LogWarning($"GTR: {spec.DisplayName} has no model; using a box.");
                var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
                UnityEngine.Object.DestroyImmediate(box.GetComponent<Collider>());
                box.transform.SetParent(root.transform, false);
                box.transform.localPosition = new Vector3(0f, 0.7f, 0f);
                box.transform.localScale = new Vector3(1.75f, 0.9f, 4.3f);
            }

            float top = Mathf.Max(bounds.max.y, GroundClearance + 0.5f);
            collider.center = new Vector3(bounds.center.x, (top + GroundClearance) * 0.5f, bounds.center.z);
            collider.size = new Vector3(bounds.size.x, top - GroundClearance, bounds.size.z);

            AddShadow(root.transform, bounds);

            IDriverInput input = null;
            if (player) input = root.AddComponent<PlayerDriverInput>();

            var vehicle = root.AddComponent<VehicleController>();
            vehicle.Initialize(spec, input, assists ?? DrivingAssists.Load());
            root.AddComponent<CarLamps>().Configure(bounds);
            root.AddComponent<GTR.Audio.CarAudio>();

            root.transform.SetPositionAndRotation(position, rotation);
            body.position = position;
            body.rotation = rotation;
            return vehicle;
        }

        private static void AddShadow(Transform car, Bounds bounds)
        {
            var material = Resources.Load<Material>(ShadowMaterialResource);
            if (material == null) return;

            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "Shadow";
            UnityEngine.Object.DestroyImmediate(quad.GetComponent<Collider>());
            quad.transform.SetParent(car, false);
            quad.transform.localScale = new Vector3(bounds.size.x * 1.15f, bounds.size.z * 1.05f, 1f);
            var renderer = quad.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            quad.AddComponent<BlobShadow>();
        }

        private static Bounds LocalBounds(GameObject instance, Transform root)
        {
            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return new Bounds(new Vector3(0f, 0.7f, 0f), new Vector3(1.75f, 1.3f, 4.3f));

            // The root is still at the origin with no rotation, so world bounds are local bounds.
            Vector3 offset = root.position;
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            bounds.center -= offset;
            return bounds;
        }
    }
}
