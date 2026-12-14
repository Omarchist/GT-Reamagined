using System;
using GTR.Rendering;
using UnityEngine;

namespace GTR.Tracks
{
    /// <summary>
    /// A track's own lights: floodlight towers along the circuit and the lamps in its tunnels.
    /// Written by the track builder; switched on by the weather when it gets dark
    /// (<see cref="Weather.WeatherSystem"/>), which also hands them to <see cref="RetroLights"/>.
    /// </summary>
    public class TrackLighting : MonoBehaviour
    {
        [Serializable]
        public struct Lamp
        {
            public Vector3 position;
            public Vector3 direction;
            public float range;
            [Tooltip("Half angle of the beam in degrees; 0 = shines all round.")]
            public float spotAngle;
            public Color color;
        }

        private static readonly int EmissionId = Shader.PropertyToID("_Emission");

        [SerializeField] private Lamp[] floodlights = new Lamp[0];
        [SerializeField] private Lamp[] tunnelLamps = new Lamp[0];
        [Tooltip("The floodlights' lamp heads, which glow when they're on.")]
        [SerializeField] private Renderer[] floodlightHeads = new Renderer[0];

        private float _flood = -1f;
        private MaterialPropertyBlock _block;

        public int FloodlightCount => floodlights.Length;

        public void Configure(Lamp[] flood, Lamp[] tunnel, Renderer[] heads)
        {
            floodlights = flood ?? new Lamp[0];
            tunnelLamps = tunnel ?? new Lamp[0];
            floodlightHeads = heads ?? new Renderer[0];
        }

        /// <summary>Adds the lights that are on to this frame's lights.</summary>
        /// <param name="flood">Floodlights, 0 (off) to 1.</param>
        /// <param name="tunnel">Tunnel lamps, 0 (off) to 1.</param>
        public void AddLights(float flood, float tunnel)
        {
            SetHeads(flood);
            if (flood > 0.01f) Add(floodlights, flood);
            if (tunnel > 0.01f) Add(tunnelLamps, tunnel);
        }

        private static void Add(Lamp[] lamps, float level)
        {
            foreach (Lamp lamp in lamps)
            {
                RetroLights.Add(new RetroLights.Source
                {
                    Position = lamp.position,
                    Direction = lamp.direction,
                    Range = lamp.range,
                    SpotAngle = lamp.spotAngle,
                    Color = lamp.color * level,
                });
            }
        }

        private void SetHeads(float level)
        {
            level = level > 0.05f ? Mathf.Clamp01(0.4f + level) : 0f;
            if (Mathf.Approximately(level, _flood)) return;
            _flood = level;
            _block ??= new MaterialPropertyBlock();
            foreach (Renderer head in floodlightHeads)
            {
                if (head == null) continue;
                head.GetPropertyBlock(_block);
                _block.SetFloat(EmissionId, level);
                head.SetPropertyBlock(_block);
            }
        }
    }
}
