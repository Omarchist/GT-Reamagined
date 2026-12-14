using System.Collections.Generic;
using GTR.Tracks;
using GTR.Vehicles;
using UnityEngine;

namespace GTR.AI
{
    /// <summary>
    /// A racing line worked out from a track's centreline: a smooth path that uses the width of
    /// the road to straighten the corners (a minimum-curvature line), plus a speed profile per car
    /// that says how fast that car can take each point and where it has to brake.
    ///
    /// The line has one point per centreline point, at a sideways offset from it, so a car's
    /// position on the centreline also tells it where it is on the line.
    /// </summary>
    public sealed class RacingLine
    {
        private const float Gravity = 9.81f;
        private const float AirDensity = 1.2f;

        public TrackInfo Track { get; }
        public int Count { get; }
        /// <summary>Sideways offset of the line from the centreline at each point (positive = right).</summary>
        public float[] Offset { get; }
        /// <summary>The line's points in the world.</summary>
        public Vector3[] Points { get; }
        /// <summary>Signed plan curvature of the line (1 / radius, positive = turning right).</summary>
        public float[] Curvature { get; }
        /// <summary>Distance between consecutive line points.</summary>
        public float[] SegmentLength { get; }
        /// <summary>How far the line may move from the centreline before a car's wheels leave the road.</summary>
        public float MaxOffset { get; }

        private static RacingLine _cached;

        /// <summary>The racing line for a track, worked out once per track scene.</summary>
        public static RacingLine For(TrackInfo track)
        {
            if (track == null) return null;
            if (_cached == null || _cached.Track != track) _cached = new RacingLine(track);
            return _cached;
        }

        /// <param name="edgeMargin">Distance kept between the car's centre and the edge of the road.</param>
        public RacingLine(TrackInfo track, float edgeMargin = 1.5f)
        {
            Track = track;
            Vector3[] centre = track.Centreline;
            int n = centre.Length;
            Count = n;
            Offset = new float[n];
            Points = new Vector3[n];
            Curvature = new float[n];
            SegmentLength = new float[n];
            MaxOffset = Mathf.Max(0.5f, track.RoadHalfWidth - edgeMargin);
            if (n < 8) { System.Array.Copy(centre, Points, n); return; }

            var right = new Vector3[n];
            for (int i = 0; i < n; i++) right[i] = track.RightAt(i);

            // Relaxation: pull each point towards the midpoint of its neighbours (which straightens
            // the path) while keeping it on the road. Coarse strides first so the whole corner moves
            // together, then fine strides to smooth it.
            int[] strides = { 16, 8, 4, 2, 1 };
            foreach (int k in strides)
            {
                int iterations = k >= 8 ? 120 : 200;
                for (int it = 0; it < iterations; it++)
                {
                    for (int i = 0; i < n; i++)
                    {
                        int a = (i - k + n) % n, b = (i + k) % n;
                        Vector3 pa = centre[a] + right[a] * Offset[a];
                        Vector3 pb = centre[b] + right[b] * Offset[b];
                        Vector3 mid = (pa + pb) * 0.5f;
                        float target = Vector3.Dot(mid - centre[i], right[i]);
                        Offset[i] = Mathf.Clamp(Mathf.Lerp(Offset[i], target, 0.6f), -MaxOffset, MaxOffset);
                    }
                }
            }

            for (int i = 0; i < n; i++) Points[i] = centre[i] + right[i] * Offset[i];
            for (int i = 0; i < n; i++)
            {
                Vector3 d = Points[(i + 1) % n] - Points[i];
                d.y = 0f;
                SegmentLength[i] = Mathf.Max(d.magnitude, 0.01f);
            }

            // Curvature from points about 8 m either side, then lightly smoothed.
            int span = Mathf.Max(1, Mathf.RoundToInt(8f / Mathf.Max(0.5f, track.LoopLength / n)));
            var raw = new float[n];
            for (int i = 0; i < n; i++)
                raw[i] = SignedCurvature(Points[(i - span + n) % n], Points[i], Points[(i + span) % n]);
            for (int i = 0; i < n; i++)
                Curvature[i] = (raw[(i - 1 + n) % n] + 2f * raw[i] + raw[(i + 1) % n]) * 0.25f;
        }

        /// <summary>1 / radius of the circle through three points in plan view; positive when turning right.</summary>
        private static float SignedCurvature(Vector3 a, Vector3 b, Vector3 c)
        {
            Vector2 p = new Vector2(a.x, a.z), q = new Vector2(b.x, b.z), r = new Vector2(c.x, c.z);
            float ab = (q - p).magnitude, bc = (r - q).magnitude, ca = (p - r).magnitude;
            float cross = (q.x - p.x) * (r.y - p.y) - (q.y - p.y) * (r.x - p.x);
            float denominator = ab * bc * ca;
            if (denominator < 1e-4f) return 0f;
            // Counter-clockwise (cross > 0) in x/z plan view is a left turn.
            return -2f * cross / denominator;
        }

        /// <summary>Point on the line at a fractional index, with an extra sideways offset.</summary>
        public Vector3 PointAt(float index, float extraOffset)
        {
            int n = Count;
            float wrapped = Mathf.Repeat(index, n);
            int i = (int)wrapped;
            int j = (i + 1) % n;
            float t = wrapped - i;
            Vector3 centre = Vector3.Lerp(Track.Centreline[i], Track.Centreline[j], t);
            Vector3 right = Vector3.Lerp(Track.RightAt(i), Track.RightAt(j), t).normalized;
            float offset = Mathf.Lerp(Offset[i], Offset[j], t) + extraOffset;
            offset = Mathf.Clamp(offset, -Track.RoadHalfWidth + 1.2f, Track.RoadHalfWidth - 1.2f);
            float bank = Mathf.Lerp(Track.BankAt(i), Track.BankAt(j), t);
            return centre + right * offset + Vector3.up * (offset * bank);
        }

        // ------------------------------------------------------------ speed profile

        private readonly Dictionary<string, float[]> _profiles = new Dictionary<string, float[]>();

        /// <summary>
        /// The fastest a car can be at each point of the line, in m/s, allowing for corner grip,
        /// downforce, braking in time for the next corner and how quickly it accelerates out.
        /// </summary>
        /// <param name="grip">Share of the tyres' peak grip the driver dares to use (about 0.8–1).</param>
        /// <param name="braking">Share of the full braking grip the driver uses.</param>
        public float[] SpeedProfile(CarSpec spec, float grip, float braking)
        {
            string key = $"{spec.id}:{grip:0.000}:{braking:0.000}";
            if (_profiles.TryGetValue(key, out float[] cached)) return cached;

            int n = Count;
            var v = new float[n];
            float mass = Mathf.Max(spec.massKg, 300f);
            float mu = Mathf.Max(0.5f, spec.tyreGrip) * grip;
            float downforce = 0.5f * AirDensity * Mathf.Max(0f, spec.downforceArea) / mass; // extra grip acceleration per (m/s)²
            float drag = 0.5f * AirDensity * Mathf.Max(0f, spec.dragArea) / mass;
            float power = spec.peakPowerPS * 735.5f * spec.drivetrainEfficiency * 0.85f;
            float vMax = spec.topSpeedKmh / 3.6f;
            float driveGrip = spec.layout == DriveLayout.AWD ? 0.9f : spec.layout == DriveLayout.FF ? spec.frontWeight * 0.95f : (1f - spec.frontWeight) * 1.05f;

            // Corner limit: v² k = mu (g + downforce v²) on the flat. On banking that raises the
            // outside of the bend (slope t across the road) gravity helps: v² k (1 - mu t) = g (mu + t) + mu downforce v².
            for (int i = 0; i < n; i++)
            {
                float k = Mathf.Abs(Curvature[i]);
                float t = Mathf.Clamp(-Mathf.Sign(Curvature[i]) * Track.BankAt(i), -0.4f, 0.4f);
                float denominator = k * (1f - mu * t) - mu * downforce;
                float numerator = Gravity * (mu + t);
                v[i] = denominator > 1e-5f && numerator > 0f ? Mathf.Min(vMax, Mathf.Sqrt(numerator / denominator)) : vMax;
            }

            // Acceleration pass (forwards, twice round so the start line joins up).
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    float speed = Mathf.Max(v[i], 3f);
                    float lateral = speed * speed * Mathf.Abs(Curvature[i]);
                    float tyreLimit = mu * (Gravity + downforce * speed * speed) * driveGrip;
                    float available = Mathf.Sqrt(Mathf.Max(0f, tyreLimit * tyreLimit - lateral * lateral * driveGrip * driveGrip));
                    float accel = Mathf.Min(available, power / (mass * speed)) - drag * speed * speed;
                    accel = Mathf.Max(accel, 0f);
                    float reachable = Mathf.Sqrt(v[i] * v[i] + 2f * accel * SegmentLength[i]);
                    if (v[j] > reachable) v[j] = reachable;
                }
            }

            // Braking pass (backwards): arrive at each corner no faster than it allows.
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = n - 1; i >= 0; i--)
                {
                    int j = (i + 1) % n;
                    float speed = Mathf.Max(v[j], 3f);
                    float total = mu * (Gravity + downforce * speed * speed) * braking;
                    float lateral = speed * speed * Mathf.Abs(Curvature[j]);
                    float available = Mathf.Sqrt(Mathf.Max(total * total * 0.09f, total * total - lateral * lateral));
                    float decel = available + drag * speed * speed;
                    float allowed = Mathf.Sqrt(v[j] * v[j] + 2f * decel * SegmentLength[i]);
                    if (v[i] > allowed) v[i] = allowed;
                }
            }

            _profiles[key] = v;
            return v;
        }
    }
}
