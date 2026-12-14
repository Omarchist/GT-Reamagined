using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GTR.EditorTools.Tracks
{
    /// <summary>
    /// Small helper for building low-poly meshes from code: flat-shaded triangles,
    /// quads, boxes and prisms with vertex colours, plus strips extruded along a track path.
    /// </summary>
    internal sealed class MeshBuilder
    {
        private readonly List<Vector3> _vertices = new List<Vector3>();
        private readonly List<Vector3> _normals = new List<Vector3>();
        private readonly List<Vector2> _uvs = new List<Vector2>();
        private readonly List<Color> _colors = new List<Color>();
        private readonly List<int> _triangles = new List<int>();

        public int VertexCount => _vertices.Count;
        public bool IsEmpty => _triangles.Count == 0;

        // ------------------------------------------------------------ flat-shaded parts

        /// <summary>Adds a triangle; Unity treats clockwise (seen from the front) as the front face.</summary>
        public void AddTriangle(Vector3 a, Vector3 b, Vector3 c, Color color, Vector2 uvA = default, Vector2 uvB = default, Vector2 uvC = default)
        {
            Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
            int i = _vertices.Count;
            _vertices.Add(a); _vertices.Add(b); _vertices.Add(c);
            _normals.Add(normal); _normals.Add(normal); _normals.Add(normal);
            _uvs.Add(uvA); _uvs.Add(uvB); _uvs.Add(uvC);
            _colors.Add(color); _colors.Add(color); _colors.Add(color);
            _triangles.Add(i); _triangles.Add(i + 1); _triangles.Add(i + 2);
        }

        /// <summary>
        /// Adds a quad from four corners given in order around its edge.
        /// The winding is chosen so the front face points along <paramref name="facing"/>.
        /// </summary>
        public void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color, Vector3 facing, Vector2 uvScale = default)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(n, facing) < 0f)
            {
                (b, d) = (d, b);
            }
            Vector2 s = uvScale == default ? Vector2.one : uvScale;
            AddTriangle(a, b, c, color, Vector2.zero, new Vector2(0f, s.y), new Vector2(s.x, s.y));
            AddTriangle(a, c, d, color, Vector2.zero, new Vector2(s.x, s.y), new Vector2(s.x, 0f));
        }

        /// <summary>Adds a box (all six faces) centred on <paramref name="centre"/>.</summary>
        public void AddBox(Vector3 centre, Quaternion rotation, Vector3 size, Color color)
        {
            Vector3 h = size * 0.5f;
            Vector3 P(float x, float y, float z) => centre + rotation * new Vector3(x * h.x, y * h.y, z * h.z);
            Vector3 right = rotation * Vector3.right, up = rotation * Vector3.up, fwd = rotation * Vector3.forward;

            AddQuad(P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), P(1, -1, 1), color, right);
            AddQuad(P(-1, -1, -1), P(-1, 1, -1), P(-1, 1, 1), P(-1, -1, 1), color, -right);
            AddQuad(P(-1, 1, -1), P(1, 1, -1), P(1, 1, 1), P(-1, 1, 1), color, up);
            AddQuad(P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1), color, -up);
            AddQuad(P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), color, fwd);
            AddQuad(P(-1, -1, -1), P(1, -1, -1), P(1, 1, -1), P(-1, 1, -1), color, -fwd);
        }

        /// <summary>
        /// Adds the sides of a vertical prism (or cone when <paramref name="topRadius"/> is 0),
        /// optionally capped. Faces are flat shaded for the low-poly look.
        /// </summary>
        public void AddPrism(Vector3 baseCentre, float baseRadius, float topRadius, float height, int sides,
            Color color, float angleOffset, bool capTop, bool capBottom, System.Random shade = null)
        {
            Vector3 top = baseCentre + Vector3.up * height;
            for (int i = 0; i < sides; i++)
            {
                float a0 = angleOffset + i * Mathf.PI * 2f / sides;
                float a1 = angleOffset + (i + 1) * Mathf.PI * 2f / sides;
                Vector3 d0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0));
                Vector3 d1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
                Color c = Shade(color, shade);
                Vector3 b0 = baseCentre + d0 * baseRadius, b1 = baseCentre + d1 * baseRadius;
                if (topRadius <= 0.001f)
                {
                    // Seen from outside, b0 -> top -> b1 runs clockwise.
                    AddTriangle(b0, top, b1, c);
                }
                else
                {
                    Vector3 t0 = top + d0 * topRadius, t1 = top + d1 * topRadius;
                    AddTriangle(b0, t0, t1, c);
                    AddTriangle(b0, t1, b1, c);
                    if (capTop) AddTriangle(top, t1, t0, c);
                }
                if (capBottom) AddTriangle(baseCentre, b0, b1, c);
            }
        }

        /// <summary>A faceted, roughly round crown: bottom point, two rings, top point.</summary>
        public void AddCrown(Vector3 bottom, float radius, float height, int sides, Color color, float angleOffset, System.Random shade)
        {
            var ringA = new Vector3[sides];
            var ringB = new Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                float a = angleOffset + i * Mathf.PI * 2f / sides;
                float b = a + Mathf.PI / sides;
                ringA[i] = bottom + new Vector3(Mathf.Cos(a) * radius * 0.85f, height * 0.3f, Mathf.Sin(a) * radius * 0.85f);
                ringB[i] = bottom + new Vector3(Mathf.Cos(b) * radius, height * 0.65f, Mathf.Sin(b) * radius);
            }
            Vector3 top = bottom + Vector3.up * height;
            for (int i = 0; i < sides; i++)
            {
                int j = (i + 1) % sides;
                AddTriangle(bottom, ringA[i], ringA[j], Shade(color, shade) * 0.8f);
                AddTriangle(ringA[i], ringB[i], ringA[j], Shade(color, shade));
                AddTriangle(ringB[i], ringB[j], ringA[j], Shade(color, shade));
                AddTriangle(ringB[i], top, ringB[j], Shade(color, shade) * 1.05f);
            }
        }

        private static Color Shade(Color c, System.Random r)
        {
            if (r == null) return c;
            float f = 0.88f + (float)r.NextDouble() * 0.2f;
            return new Color(c.r * f, c.g * f, c.b * f, 1f);
        }

        // ------------------------------------------------------------ strips along a path

        /// <summary>
        /// Extrudes a straight cross-section line (from lateral/height <paramref name="a"/> to
        /// <paramref name="b"/>) along <paramref name="path"/> for <paramref name="segments"/> segments
        /// starting at <paramref name="first"/>. The front face points along Cross(forward, b - a):
        /// left-to-right faces up, bottom-to-top on the right side faces the road.
        /// U runs 0..1 across the strip, V is distance / <paramref name="vLength"/>.
        /// </summary>
        public void AddStrip(TrackPath path, int first, int segments, Vector2 a, Vector2 b, float vLength, Color color)
        {
            int start = _vertices.Count;
            float distance = 0f;
            for (int k = 0; k <= segments; k++)
            {
                int i = path.Wrap(first + k);
                if (k > 0) distance += path.SegmentLength(path.Wrap(first + k - 1));
                Vector3 p = path.Points[i];
                Vector3 r = path.Right[i];
                float bend = path.Curvature[i];
                float la = InsideLimit(a.x, bend), lb = InsideLimit(b.x, bend);
                Vector3 pa = p + r * la + Vector3.up * (a.y + path.BankRise(i, la));
                Vector3 pb = p + r * lb + Vector3.up * (b.y + path.BankRise(i, lb));
                Vector3 n = Vector3.Cross(path.Forward[i], pb - pa).normalized;
                float v = distance / vLength;
                _vertices.Add(pa); _normals.Add(n); _uvs.Add(new Vector2(0f, v)); _colors.Add(color);
                _vertices.Add(pb); _normals.Add(n); _uvs.Add(new Vector2(1f, v)); _colors.Add(color);
            }
            for (int k = 0; k < segments; k++)
            {
                int ia = start + k * 2, ib = ia + 1, na = ia + 2, nb = ia + 3;
                _triangles.Add(ia); _triangles.Add(na); _triangles.Add(ib);
                _triangles.Add(ib); _triangles.Add(na); _triangles.Add(nb);
            }
        }

        /// <summary>
        /// On the inside of a tight bend, offsets wider than the bend radius would fold the strip
        /// over itself; keep them just inside the radius instead.
        /// </summary>
        private static float InsideLimit(float lateral, float curvature)
        {
            // Positive curvature turns right, so the inside is positive lateral.
            if (Mathf.Abs(curvature) < 1e-4f || Mathf.Sign(lateral) != Mathf.Sign(curvature)) return lateral;
            float limit = 0.85f / Mathf.Abs(curvature);
            return Mathf.Abs(lateral) > limit ? Mathf.Sign(lateral) * limit : lateral;
        }

        /// <summary>Extrudes a polyline cross-section; each piece gets its own hard-edged strip.</summary>
        public void AddProfile(TrackPath path, int first, int segments, Vector2[] profile, float vLength, Color color)
        {
            for (int i = 0; i + 1 < profile.Length; i++)
                AddStrip(path, first, segments, profile[i], profile[i + 1], vLength, color);
        }

        // ------------------------------------------------------------ output

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh { name = name };
            if (_vertices.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(_vertices);
            mesh.SetNormals(_normals);
            mesh.SetUVs(0, _uvs);
            mesh.SetColors(_colors);
            mesh.SetTriangles(_triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
