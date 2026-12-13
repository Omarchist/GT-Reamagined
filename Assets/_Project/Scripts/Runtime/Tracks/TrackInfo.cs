using UnityEngine;

namespace GTR.Tracks
{
    /// <summary>
    /// Describes the circuit in a track scene: its name, layout and racing centreline.
    /// Written by the track builders; later used by lap timing, AI and the minimap.
    /// The centreline is a closed loop that starts on the start/finish line.
    /// </summary>
    public class TrackInfo : MonoBehaviour
    {
        [SerializeField] private string trackName;
        [SerializeField] private string layoutName;
        [SerializeField] private float lengthMeters;
        [SerializeField] private float roadHalfWidth = 6f;
        [SerializeField] private Vector3[] centreline = new Vector3[0];

        public string TrackName => trackName;
        public string LayoutName => layoutName;
        public string DisplayName => string.IsNullOrEmpty(layoutName) ? trackName : $"{trackName} {layoutName}";
        public float LengthMeters => lengthMeters;
        public float RoadHalfWidth => roadHalfWidth;
        public Vector3[] Centreline => centreline;

        public void Configure(string track, string layout, float length, float halfWidth, Vector3[] points)
        {
            trackName = track;
            layoutName = layout;
            lengthMeters = length;
            roadHalfWidth = halfWidth;
            centreline = points;
        }

        /// <summary>Index of the centreline point closest to a world position (plan view).</summary>
        public int ClosestIndex(Vector3 position)
        {
            int best = 0;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < centreline.Length; i++)
            {
                float dx = centreline[i].x - position.x;
                float dz = centreline[i].z - position.z;
                float d = dx * dx + dz * dz;
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = i;
                }
            }
            return best;
        }

        private void OnDrawGizmosSelected()
        {
            if (centreline == null || centreline.Length < 2) return;
            Gizmos.color = Color.yellow;
            for (int i = 0; i < centreline.Length; i++)
                Gizmos.DrawLine(centreline[i] + Vector3.up, centreline[(i + 1) % centreline.Length] + Vector3.up);
            Gizmos.color = Color.white;
            Gizmos.DrawSphere(centreline[0] + Vector3.up * 2f, 1.5f);
        }
    }
}
