using GTR.Vehicles;
using UnityEngine;

namespace GTR.Weather
{
    /// <summary>
    /// The spray cars throw up on a wet track: one particle system for every car, fed from each
    /// car's rear tyres in proportion to its speed and how wet the road is. Created by
    /// <see cref="WeatherSystem"/>.
    /// </summary>
    public class WetSpray : MonoBehaviour
    {
        private const float MaxDistance = 140f;
        private const float FullSpraySpeed = 55f; // m/s, about 200 km/h

        private ParticleSystem _particles;
        private System.Random _random = new System.Random(77);
        private float[] _carry = new float[16];

        public static WetSpray Create(Transform parent, Shader shader)
        {
            if (shader == null) return null;
            var go = new GameObject("Spray");
            go.transform.SetParent(parent, false);
            var spray = go.AddComponent<WetSpray>();
            spray.Build(shader);
            return spray;
        }

        private void Build(Shader shader)
        {
            _particles = gameObject.AddComponent<ParticleSystem>();
            _particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = _particles.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 2500;
            main.startLifetime = 0.8f;
            main.startSize = 0.8f;
            main.gravityModifier = 0.35f;
            main.scalingMode = ParticleSystemScalingMode.Shape;

            ParticleSystem.EmissionModule emission = _particles.emission;
            emission.enabled = false; // emitted by hand

            ParticleSystem.SizeOverLifetimeModule size = _particles.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.5f, 1f, 1.8f));

            ParticleSystem.ColorOverLifetimeModule color = _particles.colorOverLifetime;
            color.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0.6f, 0.4f), new GradientAlphaKey(0f, 1f) });
            color.color = fade;

            ParticleSystem.LimitVelocityOverLifetimeModule drag = _particles.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.limit = 1000f; // no speed limit, just air drag
            drag.drag = 2.2f;
            drag.multiplyDragByParticleSize = false;

            var renderer = GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sortMode = ParticleSystemSortMode.Distance;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sharedMaterial = new Material(shader) { name = "GTR Spray (runtime)" };

            _particles.Play();
        }

        /// <summary>Throws up spray behind every car for this frame.</summary>
        public void Emit(float dt, float wetness, Color color, Vector3 camera)
        {
            if (_particles == null || dt <= 0f || wetness < 0.08f) return;
            var cars = CarLamps.All;
            if (_carry.Length < cars.Count) _carry = new float[cars.Count * 2];

            for (int c = 0; c < cars.Count; c++)
            {
                VehicleController car = cars[c].Car;
                if (car == null || car.Body == null) continue;
                Vector3 velocity = car.Body.linearVelocity;
                float speed = velocity.magnitude;
                if (speed < 6f || (car.transform.position - camera).sqrMagnitude > MaxDistance * MaxDistance) { _carry[c] = 0f; continue; }

                float strength = wetness * Mathf.Clamp01(speed / FullSpraySpeed);
                _carry[c] += dt * 90f * strength;
                int count = Mathf.FloorToInt(_carry[c]);
                if (count <= 0) continue;
                _carry[c] -= count;

                VehicleController.Wheel[] wheels = car.Wheels;
                Vector3 right = car.transform.right;
                Vector3 back = -car.transform.forward;
                for (int k = 0; k < count; k++)
                {
                    VehicleController.Wheel wheel = wheels[2 + (k & 1)];
                    if (!wheel.Grounded) continue;
                    float side = wheel.Left ? -1f : 1f;
                    Vector3 position = wheel.ContactPoint + Vector3.up * 0.25f + back * 0.35f + right * (side * 0.15f);
                    Vector3 kick = Vector3.up * Range(1.2f, 3.2f) + right * (side * Range(0.2f, 2.0f)) + back * Range(0f, 2f);
                    var emit = new ParticleSystem.EmitParams
                    {
                        position = position,
                        velocity = velocity * Range(0.5f, 0.75f) + kick,
                        startSize = Range(0.35f, 0.7f) * Mathf.Lerp(0.7f, 1.15f, strength),
                        startLifetime = Range(0.5f, 1.0f),
                        startColor = new Color(color.r, color.g, color.b, Mathf.Clamp01(color.a * Mathf.Lerp(0.5f, 1f, strength))),
                    };
                    _particles.Emit(emit, 1);
                }
            }
        }

        private float Range(float min, float max) => min + (float)_random.NextDouble() * (max - min);

        private void OnDestroy()
        {
            var renderer = GetComponent<ParticleSystemRenderer>();
            if (renderer != null && renderer.sharedMaterial != null) Destroy(renderer.sharedMaterial);
        }
    }
}
