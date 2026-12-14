using System.Collections.Generic;
using UnityEngine;

namespace GTR.Rendering
{
    /// <summary>
    /// The game's own little lights (car headlights and tail lamps, track floodlights, tunnel
    /// lamps), drawn per pixel by the Retro Lit shader. URP's lights aren't used for these: a
    /// night race has far more of them than URP lights an object with, and this way every
    /// shader in the game (rain, spray) can see them too.
    ///
    /// Each frame whoever owns lights calls <see cref="Add"/>, then <see cref="Upload"/> picks the
    /// <see cref="Max"/> that matter most to the camera and hands them to the shaders.
    /// </summary>
    public static class RetroLights
    {
        /// <summary>Must match GTR_MAX_LIGHTS in Shaders/GTR.hlsl.</summary>
        public const int Max = 32;
        private const float PointLight = -2f;

        public struct Source
        {
            public Vector3 Position;
            /// <summary>Which way a spot light shines (unused for point lights).</summary>
            public Vector3 Direction;
            public float Range;
            /// <summary>Half angle of a spot light's cone in degrees; 0 or less = point light.</summary>
            public float SpotAngle;
            /// <summary>Colour times intensity.</summary>
            public Color Color;
        }

        private static readonly int PositionId = Shader.PropertyToID("_GTR_LightPos");
        private static readonly int DirectionId = Shader.PropertyToID("_GTR_LightDir");
        private static readonly int ColorId = Shader.PropertyToID("_GTR_LightColor");
        private static readonly int CountId = Shader.PropertyToID("_GTR_LightCount");

        private static readonly List<Source> Pending = new List<Source>(256);
        private static readonly List<float> Scores = new List<float>(256);
        private static readonly List<int> Order = new List<int>(256);
        private static readonly Vector4[] Positions = new Vector4[Max];
        private static readonly Vector4[] Directions = new Vector4[Max];
        private static readonly Vector4[] Colors = new Vector4[Max];

        /// <summary>Lights sent to the shaders last frame.</summary>
        public static int Count { get; private set; }

        public static void Begin() => Pending.Clear();

        public static void Add(Source light)
        {
            if (light.Range <= 0f || light.Color.maxColorComponent <= 0.001f) return;
            Pending.Add(light);
        }

        /// <summary>Sends the lights nearest the camera (bigger ones count as nearer) to the shaders.</summary>
        public static void Upload(Vector3 camera)
        {
            Scores.Clear();
            Order.Clear();
            for (int i = 0; i < Pending.Count; i++)
            {
                Source s = Pending[i];
                Scores.Add(Vector3.Distance(camera, s.Position) - s.Range * 0.6f);
                Order.Add(i);
            }
            if (Pending.Count > Max) Order.Sort((a, b) => Scores[a].CompareTo(Scores[b]));

            int count = Mathf.Min(Max, Pending.Count);
            for (int k = 0; k < Max; k++)
            {
                if (k >= count)
                {
                    Positions[k] = Vector4.zero;
                    Directions[k] = Vector4.zero;
                    Colors[k] = Vector4.zero;
                    continue;
                }
                Source s = Pending[Order[k]];
                bool spot = s.SpotAngle > 0f;
                float outer = spot ? Mathf.Cos(s.SpotAngle * Mathf.Deg2Rad) : PointLight;
                // Soft edge: the outer half of the cone fades out (the shader eases it), so beams
                // land as soft pools rather than torch-on-a-wall discs.
                float inner = spot ? Mathf.Cos(s.SpotAngle * 0.5f * Mathf.Deg2Rad) : 1f;
                Vector3 dir = s.Direction.sqrMagnitude > 1e-6f ? s.Direction.normalized : Vector3.down;
                Positions[k] = new Vector4(s.Position.x, s.Position.y, s.Position.z, 1f / (s.Range * s.Range));
                Directions[k] = new Vector4(dir.x, dir.y, dir.z, outer);
                Colors[k] = new Vector4(s.Color.r, s.Color.g, s.Color.b, Mathf.Max(inner - outer, 0.001f));
            }

            Shader.SetGlobalVectorArray(PositionId, Positions);
            Shader.SetGlobalVectorArray(DirectionId, Directions);
            Shader.SetGlobalVectorArray(ColorId, Colors);
            Shader.SetGlobalFloat(CountId, count);
            Count = count;
        }

        /// <summary>No lights (leaving a track scene).</summary>
        public static void Clear()
        {
            Pending.Clear();
            Upload(Vector3.zero);
        }
    }
}
