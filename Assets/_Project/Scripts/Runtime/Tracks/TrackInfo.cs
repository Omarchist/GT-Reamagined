using UnityEngine;

namespace GTR.Tracks
{
    /// <summary>
    /// Describes the circuit in a track scene: its name, layout and racing centreline.
    /// Written by the track builders; used by lap timing, the race director and AI drivers.
    /// The centreline is a closed loop that starts on the start/finish line.
    /// </summary>
    public class TrackInfo : MonoBehaviour
    {
        [SerializeField] private string trackName;
        [SerializeField] private string layoutName;
        [SerializeField] private float lengthMeters;
        [SerializeField] private float roadHalfWidth = 6f;
        [SerializeField] private Vector3[] centreline = new Vector3[0];
        [Tooltip("Banking at each centreline point: rise per metre to the right (empty = flat).")]
        [SerializeField] private float[] banking = new float[0];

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
            banking = new float[0];
            _distance = null;
        }

        /// <summary>Banking per centreline point, as the rise per metre to the right (null = flat).</summary>
        public void SetBanking(float[] rise)
        {
            banking = rise != null && rise.Length == centreline.Length ? (float[])rise.Clone() : new float[0];
        }

        /// <summary>Rise per metre to the right of the centreline at a point (0 on a flat road).</summary>
        public float BankAt(int index)
        {
            int n = banking.Length;
            return n == 0 || n != centreline.Length ? 0f : banking[((index % n) + n) % n];
        }

        private float[] _distance;
        private float _loopLength;

        /// <summary>Distance along the centreline to each point, from the start line (plan view).</summary>
        public float[] Distances
        {
            get
            {
                if (_distance == null || _distance.Length != centreline.Length) MeasureDistances();
                return _distance;
            }
        }

        /// <summary>Length of the centreline loop, measured in plan view.</summary>
        public float LoopLength
        {
            get
            {
                if (_distance == null || _distance.Length != centreline.Length) MeasureDistances();
                return _loopLength;
            }
        }

        private void MeasureDistances()
        {
            int n = centreline.Length;
            _distance = new float[n];
            float total = 0f;
            for (int i = 0; i < n; i++)
            {
                _distance[i] = total;
                Vector3 d = centreline[(i + 1) % n] - centreline[i];
                d.y = 0f;
                total += d.magnitude;
            }
            _loopLength = Mathf.Max(total, 1f);
        }

        /// <summary>Plan-view unit vector pointing to the right of the driving direction at a point.</summary>
        public Vector3 RightAt(int index)
        {
            int n = centreline.Length;
            Vector3 ahead = centreline[(index + 1) % n] - centreline[(index - 1 + n) % n];
            ahead.y = 0f;
            if (ahead.sqrMagnitude < 1e-6f) return Vector3.right;
            ahead.Normalize();
            return new Vector3(ahead.z, 0f, -ahead.x);
        }

        /// <summary>
        /// Where a position is along the lap. Searches a window of points around <paramref name="hint"/>
        /// (or the whole loop when the hint is negative). Returns the nearest point's index and gives the
        /// distance from the start line (0..LoopLength) and the sideways offset from the centreline
        /// (positive = right).
        /// </summary>
        public int Project(Vector3 position, int hint, int window, out float along, out float lateral)
        {
            int n = centreline.Length;
            along = 0f;
            lateral = 0f;
            if (n < 2) return 0;

            int index = hint < 0 ? ClosestIndex(position) : ClosestNear(position, hint, window);
            float[] dist = Distances;

            // Project onto the segment ahead or behind, whichever the position is over.
            int next = (index + 1) % n;
            Vector3 a = centreline[index], b = centreline[next];
            Vector3 seg = b - a; seg.y = 0f;
            Vector3 rel = position - a; rel.y = 0f;
            float t = seg.sqrMagnitude > 1e-6f ? Vector3.Dot(rel, seg) / seg.sqrMagnitude : 0f;
            if (t < 0f)
            {
                int prev = (index - 1 + n) % n;
                Vector3 p = centreline[prev];
                Vector3 seg2 = a - p; seg2.y = 0f;
                Vector3 rel2 = position - p; rel2.y = 0f;
                float t2 = seg2.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector3.Dot(rel2, seg2) / seg2.sqrMagnitude) : 0f;
                along = dist[prev] + t2 * seg2.magnitude;
                Vector3 right = new Vector3(seg2.z, 0f, -seg2.x).normalized;
                lateral = Vector3.Dot(rel2 - seg2 * t2, right);
            }
            else
            {
                t = Mathf.Min(t, 1f);
                along = dist[index] + t * seg.magnitude;
                Vector3 right = new Vector3(seg.z, 0f, -seg.x).normalized;
                lateral = Vector3.Dot(rel - seg * t, right);
            }
            along = Mathf.Repeat(along, LoopLength);
            return index;
        }

        /// <summary>Index of the centreline point closest to a position, searching only near <paramref name="around"/>.</summary>
        public int ClosestNear(Vector3 position, int around, int window)
        {
            int n = centreline.Length, best = around;
            float bestDistance = float.MaxValue;
            for (int o = -window; o <= window; o++)
            {
                int i = ((around + o) % n + n) % n;
                float dx = centreline[i].x - position.x, dz = centreline[i].z - position.z;
                float d = dx * dx + dz * dz;
                if (d < bestDistance) { bestDistance = d; best = i; }
            }
            return best;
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
