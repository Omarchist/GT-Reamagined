using System.Collections.Generic;
using UnityEngine;

namespace GTR.EditorTools.Tracks
{
    /// <summary>
    /// A closed track centreline sampled at even spacing, with per-point forward/right
    /// vectors, distance and signed curvature. Built from a few control points with a
    /// centripetal Catmull-Rom spline (which never loops or overshoots between points).
    /// </summary>
    internal sealed class TrackPath
    {
        public Vector3[] Points;
        public Vector3[] Forward;
        public Vector3[] Right;
        public float[] Distance;
        public float[] Curvature; // 1 / radius in metres, positive = turning right
        /// <summary>Banking as the rise per metre to the right of the centreline (null = flat everywhere).</summary>
        public float[] Bank;
        /// <summary>
        /// Banked bends pivot about the inside edge, this far from the centreline: the centreline is
        /// lifted by |bank| × pivot, the inside edge stays at the ground's level (so infield roads
        /// join it flush) and nothing inside it drops below that level.
        /// </summary>
        public float BankPivot = 6f;
        public float Length;

        public int Count => Points.Length;
        public int Wrap(int i) => ((i % Count) + Count) % Count;
        public float SegmentLength(int i) => Flat(Points[Wrap(i + 1)] - Points[i]).magnitude;

        public static TrackPath FromControlPoints(IList<Vector3> controlPoints, float spacing)
        {
            List<Vector3> dense = CatmullRomClosed(controlPoints, 1f);
            var path = new TrackPath();
            path.Points = Resample(dense, spacing, out path.Length);
            path.Recalculate();
            return path;
        }

        /// <summary>Rotates the loop so index 0 is the point nearest <paramref name="planPosition"/>.</summary>
        public void StartAt(Vector2 planPosition)
        {
            int start = Nearest(planPosition, out _);
            var rotated = new Vector3[Count];
            for (int i = 0; i < Count; i++) rotated[i] = Points[Wrap(start + i)];
            Points = rotated;
            Bank = null;
            Recalculate();
        }

        public int Nearest(Vector2 plan, out float distance)
        {
            int best = 0;
            float bestSq = float.MaxValue;
            for (int i = 0; i < Count; i++)
            {
                float dx = Points[i].x - plan.x, dz = Points[i].z - plan.y;
                float d = dx * dx + dz * dz;
                if (d < bestSq) { bestSq = d; best = i; }
            }
            distance = Mathf.Sqrt(bestSq);
            return best;
        }

        private void Recalculate()
        {
            int n = Count;
            Forward = new Vector3[n];
            Right = new Vector3[n];
            Distance = new float[n];
            Curvature = new float[n];
            float total = 0f;
            for (int i = 0; i < n; i++)
            {
                Vector3 tangent = Flat(Points[Wrap(i + 1)] - Points[Wrap(i - 1)]).normalized;
                Forward[i] = tangent;
                Right[i] = Vector3.Cross(Vector3.up, tangent).normalized;
                Distance[i] = total;
                total += SegmentLength(i);
            }
            Length = total;

            // Curvature from the turn angle over a few samples, for smoother kerb placement.
            const int span = 2;
            for (int i = 0; i < n; i++)
            {
                Vector3 a = Forward[Wrap(i - span)], b = Forward[Wrap(i + span)];
                float angle = Vector3.SignedAngle(a, b, Vector3.up) * Mathf.Deg2Rad;
                float arc = 0f;
                for (int k = -span; k < span; k++) arc += SegmentLength(Wrap(i + k));
                Curvature[i] = arc > 0f ? angle / arc : 0f;
            }
        }

        public static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>Height above the centreline of a point <paramref name="lateral"/> metres to the right at sample i.</summary>
        public float BankRise(int i, float lateral) => Bank != null ? Rise(Bank[Wrap(i)], lateral, BankPivot) : 0f;

        /// <summary>Height above the (lifted) centreline at a sideways offset on a banked road.</summary>
        public static float Rise(float bank, float lateral, float pivot) => Mathf.Max(lateral * bank, -Mathf.Abs(bank) * pivot);

        // ------------------------------------------------------------ spline

        private static List<Vector3> CatmullRomClosed(IList<Vector3> p, float step)
        {
            var result = new List<Vector3>();
            int n = p.Count;
            for (int i = 0; i < n; i++)
            {
                Vector3 p0 = p[(i - 1 + n) % n], p1 = p[i], p2 = p[(i + 1) % n], p3 = p[(i + 2) % n];
                float t0 = 0f;
                float t1 = t0 + Knot(p0, p1);
                float t2 = t1 + Knot(p1, p2);
                float t3 = t2 + Knot(p2, p3);
                float span = Flat(p2 - p1).magnitude;
                int steps = Mathf.Max(2, Mathf.CeilToInt(span / step));
                for (int k = 0; k < steps; k++)
                {
                    float t = Mathf.Lerp(t1, t2, (float)k / steps);
                    Vector3 a1 = (t1 - t) / (t1 - t0) * p0 + (t - t0) / (t1 - t0) * p1;
                    Vector3 a2 = (t2 - t) / (t2 - t1) * p1 + (t - t1) / (t2 - t1) * p2;
                    Vector3 a3 = (t3 - t) / (t3 - t2) * p2 + (t - t2) / (t3 - t2) * p3;
                    Vector3 b1 = (t2 - t) / (t2 - t0) * a1 + (t - t0) / (t2 - t0) * a2;
                    Vector3 b2 = (t3 - t) / (t3 - t1) * a2 + (t - t1) / (t3 - t1) * a3;
                    result.Add((t2 - t) / (t2 - t1) * b1 + (t - t1) / (t2 - t1) * b2);
                }
            }
            return result;
        }

        // Centripetal parameterisation (alpha = 0.5), measured in plan view.
        private static float Knot(Vector3 a, Vector3 b) => Mathf.Max(Mathf.Sqrt(Flat(b - a).magnitude), 0.01f);

        private static Vector3[] Resample(List<Vector3> dense, float spacing, out float length)
        {
            int n = dense.Count;
            var cumulative = new float[n + 1];
            for (int i = 0; i < n; i++)
                cumulative[i + 1] = cumulative[i] + Flat(dense[(i + 1) % n] - dense[i]).magnitude;
            length = cumulative[n];

            int count = Mathf.Max(8, Mathf.RoundToInt(length / spacing));
            var points = new Vector3[count];
            int j = 0;
            for (int k = 0; k < count; k++)
            {
                float s = length * k / count;
                while (j < n - 1 && cumulative[j + 1] < s) j++;
                float segment = cumulative[j + 1] - cumulative[j];
                float f = segment > 0f ? (s - cumulative[j]) / segment : 0f;
                points[k] = Vector3.Lerp(dense[j], dense[(j + 1) % n], f);
            }
            return points;
        }
    }
}
