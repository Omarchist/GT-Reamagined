using UnityEngine;

namespace GTR.Weather
{
    /// <summary>
    /// Falling rain around the camera: one mesh of thin streaks animated by the GTR/Retro Rain
    /// shader, so it costs nothing on the CPU. Light rain draws some of the streaks, heavy rain
    /// all of them. Created by <see cref="WeatherSystem"/>.
    /// </summary>
    public class RainEffect : MonoBehaviour
    {
        private const int Streaks = 3200;
        private static readonly Vector3 BoxSize = new Vector3(34f, 20f, 34f);

        private static readonly int ParamsId = Shader.PropertyToID("_GTR_RainParams");
        private static readonly int BoxId = Shader.PropertyToID("_GTR_RainBox");
        private static readonly int WindId = Shader.PropertyToID("_GTR_RainWind");
        private static readonly int ColorId = Shader.PropertyToID("_GTR_RainColor");
        private static readonly int NearId = Shader.PropertyToID("_GTR_RainNear");

        private MeshRenderer _renderer;
        private Mesh _mesh;

        public static RainEffect Create(Transform parent, Shader shader)
        {
            if (shader == null) return null;
            var go = new GameObject("Rain");
            go.transform.SetParent(parent, false);
            var rain = go.AddComponent<RainEffect>();
            rain.Build(shader);
            return rain;
        }

        private void Build(Shader shader)
        {
            _mesh = BuildMesh(new System.Random(4321));
            gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = gameObject.AddComponent<MeshRenderer>();
            _renderer.sharedMaterial = new Material(shader) { name = "GTR Rain (runtime)" };
            _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.enabled = false;
            Shader.SetGlobalVector(BoxId, BoxSize);
        }

        /// <param name="amount">Rain, 0..1.</param>
        /// <param name="shelter">1 under a roof (tunnel, gantry): no drops.</param>
        /// <param name="inCar">The camera is in a car's cockpit: no drops close to it.</param>
        public void Apply(float amount, float shelter, Vector3 wind, Color color, bool inCar = false)
        {
            Shader.SetGlobalVector(NearId, inCar ? new Vector4(3.2f, 2.5f, 0f, 0f) : new Vector4(0.7f, 1.5f, 0f, 0f));
            bool on = amount > 0.005f && shelter < 0.99f;
            if (_renderer != null) _renderer.enabled = on;
            // Light rain: fewer, slower, shorter drops. Heavy: all of them.
            float drawn = Mathf.Lerp(0.12f, 1f, amount);
            float speed = Mathf.Lerp(8f, 12f, amount);
            float length = Mathf.Lerp(0.8f, 1.2f, amount);
            Shader.SetGlobalVector(ParamsId, new Vector4(on ? drawn : 0f, speed, length, shelter));
            Shader.SetGlobalVector(WindId, wind);
            Shader.SetGlobalColor(ColorId, color);
        }

        private static Mesh BuildMesh(System.Random random)
        {
            var vertices = new Vector3[Streaks * 4];
            var corners = new Vector2[Streaks * 4];
            var seeds = new Vector4[Streaks * 4];
            var triangles = new int[Streaks * 6];
            Vector2[] corner = { new Vector2(-1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-1f, 1f) };

            for (int i = 0; i < Streaks; i++)
            {
                var seed = new Vector4((float)random.NextDouble(), (float)random.NextDouble(), (float)random.NextDouble(),
                    (i + 0.5f) / Streaks);
                for (int c = 0; c < 4; c++)
                {
                    int v = i * 4 + c;
                    vertices[v] = Vector3.zero; // placed by the shader
                    corners[v] = corner[c];
                    seeds[v] = seed;
                }
                int t = i * 6, b = i * 4;
                triangles[t] = b; triangles[t + 1] = b + 1; triangles[t + 2] = b + 2;
                triangles[t + 3] = b; triangles[t + 4] = b + 2; triangles[t + 5] = b + 3;
            }

            var mesh = new Mesh { name = "Rain Streaks" };
            mesh.vertices = vertices;
            mesh.SetUVs(0, corners);
            mesh.SetUVs(1, seeds);
            mesh.triangles = triangles;
            // Always drawn: the shader puts the drops around whichever camera renders them.
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100000f);
            return mesh;
        }

        private void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
            if (_renderer != null && _renderer.sharedMaterial != null) Destroy(_renderer.sharedMaterial);
        }
    }
}
