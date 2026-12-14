using System.Collections.Generic;
using GTR.Tracks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace GTR.EditorTools.Tracks
{
    /// <summary>
    /// Turns a <see cref="CircuitSpec"/> into one scene per layout: road, kerbs, verges,
    /// barriers, tunnels, terrain shaped around the road, closed-off service roads for the
    /// parts of the venue the layout doesn't use, autumn trees, buildings, the start gantry,
    /// floodlights and tunnel lamps for night races, the player's car, the retro camera and
    /// the weather.
    /// </summary>
    internal static class CircuitBuilder
    {
        public const string ScenesDir = TestSceneBuilder.Root + "/Scenes/Tracks";
        private const string GeneratedRoot = TestSceneBuilder.GeneratedDir;

        // Cross-section, in metres from the centreline.
        private const float Spacing = 4f;
        private const float RoadHalfWidth = 6f;
        private const float KerbInner = 5.8f;    // kerbs start on the white edge line, at the road's edge
        private const float KerbOuter = 7.4f;
        private const float BarrierOffset = 12f;
        private const float ServiceHalfWidth = 5f;

        private const float TunnelHalfWidth = 7.5f;
        private const float TunnelHeight = 6f;
        private const float TunnelCover = 8.5f;       // ground height above the road over a tunnel
        private const float PortalWidth = 34f;        // half width of the portal wall
        private const int PortalSamples = 6;          // length of the portal aprons, in samples
        private const int PortalExtension = 3;        // concrete tunnel continues this many samples past the hillside

        private const float FloodlightSpacing = 60f;
        private const float FloodlightHeight = 18f;

        private const float GroundCell = 8f;
        private const float GroundMargin = 260f;
        private const float GroundBelowRoad = 0.35f;

        // ------------------------------------------------------------------ entry points

        /// <summary>Builds one named layout, or every layout when <paramref name="only"/> is null.</summary>
        public static void BuildLayouts(CircuitSpec spec, string only)
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            string first = null;
            foreach (var layout in spec.Layouts)
            {
                if (only != null && layout.Name != only) continue;
                string path = Build(spec, layout);
                if (path == null) return;
                first ??= path;
            }
            if (first != null && only == null && !Application.isBatchMode) EditorSceneManager.OpenScene(first);
        }

        public static string ScenePathFor(CircuitSpec spec, LayoutSpec layout) =>
            $"{ScenesDir}/{spec.AssetKey}_{layout.Name}.unity";

        // ------------------------------------------------------------------ build

        private sealed class Road
        {
            public TrackPath Path;
            public bool Main;
            public bool[] Built;                 // service roads: which samples exist
            public List<Vector2Int> Tunnels = new List<Vector2Int>(); // main road: [entry, exit] sample ranges
            public float[] PortalDistance;       // main road: distance along the road to the nearest portal
            public bool[] InTunnel;              // per segment, under the hill
            public bool[] Covered;               // per segment, inside tunnel walls (InTunnel plus the portal extensions)
        }

        private struct RoadHit
        {
            public float Distance;
            public float Height;
            public bool Main;
            public bool Tunnel;
            public float PortalDistance;
        }

        private sealed class Context
        {
            public CircuitSpec Spec;
            public LayoutSpec Layout;
            public string AssetDir;
            public Road Main;
            public readonly List<Road> Roads = new List<Road>();
            public Vector3[] VenuePoints;        // every control point of every layout, scaled
            public Rect VenueBounds;
            public Rect GroundBounds;
            public Vector2 NoiseOffset;
            public Materials Mat;
            public readonly List<Vector3> ViewPoints = new List<Vector3>();
            public readonly List<TrackLighting.Lamp> TunnelLamps = new List<TrackLighting.Lamp>();
        }

        private sealed class Materials
        {
            public Material Asphalt, ServiceAsphalt, Kerb, Verge, Ground, Barrier, Concrete, TunnelWall, Lamp, StartLine, Props, FloodLamp;
            public Material CarPaint, CarGlass, Tyre;
            public Shader Screen;
        }

        private static string Build(CircuitSpec spec, LayoutSpec layout)
        {
            Shader lit = Shader.Find(TestSceneBuilder.RetroLitShader);
            Shader screen = Shader.Find(TestSceneBuilder.RetroScreenShader);
            if (lit == null || screen == null)
            {
                Debug.LogError("GTR: retro shaders not found. Make sure the project uses URP and the shaders compiled.");
                return null;
            }

            var ctx = new Context
            {
                Spec = spec,
                Layout = layout,
                AssetDir = $"{GeneratedRoot}/{spec.AssetKey}",
            };
            ctx.NoiseOffset = new Vector2(spec.Seed % 97 * 3.17f, spec.Seed % 89 * 5.31f);
            TestSceneBuilder.EnsureFolder(ctx.AssetDir + "/" + layout.Name);
            TestSceneBuilder.EnsureFolder(ScenesDir);

            EditorUtility.DisplayProgressBar("GTR", $"{spec.TrackName} {layout.Name}: laying out the road", 0.1f);
            try
            {
                PrepareRoads(ctx);
                ctx.Mat = MakeMaterials(ctx, lit, screen);

                Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                SetupAtmosphere(spec.Colors);

                var root = new GameObject($"{spec.TrackName} {layout.Name}");
                var info = root.AddComponent<TrackInfo>();
                info.Configure(spec.TrackName, layout.Name, ctx.Main.Path.Length, RoadHalfWidth, ctx.Main.Path.Points);

                BuildRoad(ctx, root.transform);
                BuildTunnels(ctx, root.transform);
                BuildServiceRoads(ctx, root.transform);
                EditorUtility.DisplayProgressBar("GTR", $"{spec.TrackName} {layout.Name}: shaping the hills", 0.4f);
                BuildGround(ctx, root.transform);
                EditorUtility.DisplayProgressBar("GTR", $"{spec.TrackName} {layout.Name}: planting trees", 0.7f);
                BuildPreviewViews(ctx, root.transform);
                BuildTrees(ctx, root.transform);
                BuildBuildings(ctx, root.transform);
                BuildStartArea(ctx, root.transform);
                BuildMarshalPosts(ctx, root.transform);
                BuildFloodlights(ctx, root.transform, root.AddComponent<TrackLighting>());

                // Car on the grid, 20 m behind the line.
                TrackPath path = ctx.Main.Path;
                int grid = path.Wrap(-5);
                TestSceneBuilder.CreatePlayerRig(path.Points[grid] + Vector3.up * 0.6f, Quaternion.LookRotation(path.Forward[grid]),
                    screen, spec.Colors.Sky, 800f, ctx.Mat.CarPaint, ctx.Mat.CarGlass, ctx.Mat.Tyre);

                string scenePath = ScenePathFor(spec, layout);
                EditorSceneManager.SaveScene(scene, scenePath);
                AssetDatabase.SaveAssets();
                Debug.Log($"GTR: built {scenePath} ({path.Length / 1000f:0.00} km). Press Play to drive.");
                return scenePath;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        // ------------------------------------------------------------------ roads

        private static Vector3 Scale(CircuitSpec spec, Vector3 p) => new Vector3(p.x * spec.PlanScale, p.y, p.z * spec.PlanScale);
        private static Vector2 Scale(CircuitSpec spec, Vector2 p) => p * spec.PlanScale;

        private static TrackPath MakePath(CircuitSpec spec, LayoutSpec layout)
        {
            var points = new Vector3[layout.Points.Length];
            for (int i = 0; i < points.Length; i++) points[i] = Scale(spec, layout.Points[i]);
            var path = TrackPath.FromControlPoints(points, Spacing);
            path.StartAt(Scale(spec, layout.StartLine));
            return path;
        }

        private static List<Vector2Int> FindTunnels(CircuitSpec spec, TrackPath path)
        {
            var result = new List<Vector2Int>();
            foreach (var tunnel in spec.Tunnels)
            {
                int a = path.Nearest(Scale(spec, tunnel.Entry), out float da);
                int b = path.Nearest(Scale(spec, tunnel.Exit), out float db);
                if (da > 10f || db > 10f) continue;
                // Driving direction decides which end is the entry.
                int forward = path.Wrap(b - a);
                if (forward > path.Count / 2) (a, b) = (b, a);
                if (b < a) b += path.Count; // keep the range increasing; use Wrap() when indexing
                result.Add(new Vector2Int(a, b));
            }
            return result;
        }

        private static void PrepareRoads(Context ctx)
        {
            CircuitSpec spec = ctx.Spec;
            var main = new Road { Main = true, Path = MakePath(spec, ctx.Layout) };
            main.Tunnels = FindTunnels(spec, main.Path);
            int n = main.Path.Count;
            main.InTunnel = new bool[n];
            main.Covered = new bool[n];
            main.PortalDistance = new float[n];
            var portals = new List<float>();
            foreach (var t in main.Tunnels)
            {
                for (int i = t.x; i < t.y; i++) main.InTunnel[main.Path.Wrap(i)] = true;
                for (int i = t.x - PortalExtension; i < t.y + PortalExtension; i++) main.Covered[main.Path.Wrap(i)] = true;
                portals.Add(main.Path.Distance[main.Path.Wrap(t.x)]);
                portals.Add(main.Path.Distance[main.Path.Wrap(t.y)]);
            }
            for (int i = 0; i < n; i++)
            {
                float best = float.MaxValue;
                foreach (float s in portals)
                {
                    float d = Mathf.Abs(main.Path.Distance[i] - s);
                    best = Mathf.Min(best, Mathf.Min(d, main.Path.Length - d));
                }
                main.PortalDistance[i] = best;
            }
            ctx.Main = main;
            ctx.Roads.Add(main);

            // Other layouts become closed-off service roads where they leave this layout.
            var builtPoints = new List<Vector3>();
            foreach (var other in spec.Layouts)
            {
                if (other == ctx.Layout) continue;
                TrackPath path = MakePath(spec, other);
                var tunnels = FindTunnels(spec, path);
                var road = new Road { Path = path, Built = new bool[path.Count] };
                for (int i = 0; i < path.Count; i++)
                {
                    bool inTunnel = false;
                    foreach (var t in tunnels)
                        if (path.Wrap(i - t.x) <= t.y - t.x + 2 || path.Wrap(t.x - i) <= 2) inTunnel = true;
                    if (inTunnel) continue;
                    Vector2 plan = new Vector2(path.Points[i].x, path.Points[i].z);
                    main.Path.Nearest(plan, out float toMain);
                    if (toMain < BarrierOffset + 2.5f) continue;
                    bool duplicate = false;
                    foreach (var p in builtPoints)
                        if ((new Vector2(p.x, p.z) - plan).sqrMagnitude < 36f) { duplicate = true; break; }
                    if (duplicate) continue;
                    road.Built[i] = true;
                }
                for (int i = 0; i < path.Count; i++)
                    if (road.Built[i]) builtPoints.Add(path.Points[i]);
                ctx.Roads.Add(road);
            }

            // Venue extents and the reference heights for the natural terrain.
            var venue = new List<Vector3>();
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            foreach (var layout in spec.Layouts)
            {
                foreach (var p in layout.Points)
                {
                    Vector3 s = Scale(spec, p);
                    venue.Add(s);
                    minX = Mathf.Min(minX, s.x); maxX = Mathf.Max(maxX, s.x);
                    minZ = Mathf.Min(minZ, s.z); maxZ = Mathf.Max(maxZ, s.z);
                }
            }
            ctx.VenuePoints = venue.ToArray();
            ctx.VenueBounds = Rect.MinMaxRect(minX, minZ, maxX, maxZ);
            ctx.GroundBounds = Rect.MinMaxRect(minX - GroundMargin, minZ - GroundMargin, maxX + GroundMargin, maxZ + GroundMargin);
        }

        /// <summary>Closest point on any road (main or service) to a plan position.</summary>
        private static RoadHit NearestRoad(Context ctx, float x, float z)
        {
            var hit = new RoadHit { Distance = float.MaxValue, PortalDistance = float.MaxValue };
            foreach (var road in ctx.Roads)
            {
                TrackPath path = road.Path;
                int n = path.Count;
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    if (!road.Main && (!road.Built[i] || !road.Built[j])) continue;
                    Vector3 a = path.Points[i], b = path.Points[j];
                    float abx = b.x - a.x, abz = b.z - a.z;
                    float len2 = abx * abx + abz * abz;
                    float t = len2 > 0f ? Mathf.Clamp01(((x - a.x) * abx + (z - a.z) * abz) / len2) : 0f;
                    float px = a.x + abx * t - x, pz = a.z + abz * t - z;
                    float d2 = px * px + pz * pz;
                    if (d2 >= hit.Distance * hit.Distance) continue;
                    hit.Distance = Mathf.Sqrt(d2);
                    hit.Height = Mathf.Lerp(a.y, b.y, t);
                    hit.Main = road.Main;
                    hit.Tunnel = road.Main && road.InTunnel[i];
                    hit.PortalDistance = road.Main ? Mathf.Min(road.PortalDistance[i], road.PortalDistance[j]) : float.MaxValue;
                }
            }
            return hit;
        }

        // ------------------------------------------------------------------ terrain

        private static float NaturalHeight(Context ctx, float x, float z, float roadDistance)
        {
            // Smooth surface through the venue's road heights.
            float sum = 0f, weights = 0f;
            foreach (var p in ctx.VenuePoints)
            {
                float dx = p.x - x, dz = p.z - z;
                float w = 1f / (dx * dx + dz * dz + 900f);
                sum += p.y * w;
                weights += w;
            }
            float h = sum / weights;

            // Hills rising around the valley.
            Rect v = ctx.VenueBounds;
            float ox = Mathf.Max(0f, Mathf.Max(v.xMin - x, x - v.xMax));
            float oz = Mathf.Max(0f, Mathf.Max(v.yMin - z, z - v.yMax));
            float outside = Mathf.Sqrt(ox * ox + oz * oz);
            h += Mathf.Min(outside * 0.28f, 70f);

            // Rolling noise, fading out near the road.
            float amplitude = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(20f, 150f, roadDistance)) * 10f;
            Vector2 o = ctx.NoiseOffset;
            h += (Mathf.PerlinNoise(x * 0.006f + o.x, z * 0.006f + o.y) - 0.4f) * 2f * amplitude;
            h += (Mathf.PerlinNoise(x * 0.025f + o.y, z * 0.025f + o.x) - 0.5f) * 0.5f * amplitude;

            foreach (var hill in ctx.Spec.Hills)
            {
                Vector2 c = Scale(ctx.Spec, hill.Centre);
                float r = hill.Radius * ctx.Spec.PlanScale;
                float d2 = (x - c.x) * (x - c.x) + (z - c.y) * (z - c.y);
                h += hill.Height * Mathf.Exp(-d2 / (2f * r * r));
            }
            return h;
        }

        /// <summary>Terrain height: the natural hills, flattened to the road near it.</summary>
        private static float GroundHeight(Context ctx, float x, float z, out RoadHit hit)
        {
            hit = NearestRoad(ctx, x, z);
            float natural = NaturalHeight(ctx, x, z, hit.Distance);

            float target, flat, blend;
            if (hit.Tunnel) { target = hit.Height + TunnelCover; flat = 32f; blend = 50f; }
            else if (hit.Main) { target = hit.Height - GroundBelowRoad; flat = 20f; blend = 45f; }
            else { target = hit.Height - GroundBelowRoad; flat = 18f; blend = 35f; }

            float w = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(flat, flat + blend, hit.Distance));
            return Mathf.Lerp(natural, target, w);
        }

        private static void BuildGround(Context ctx, Transform parent)
        {
            Rect b = ctx.GroundBounds;
            int nx = Mathf.CeilToInt(b.width / GroundCell) + 1;
            int nz = Mathf.CeilToInt(b.height / GroundCell) + 1;
            var vertices = new Vector3[nx * nz];
            var uvs = new Vector2[vertices.Length];
            var colors = new Color[vertices.Length];
            var hole = new bool[vertices.Length];
            Palette pal = ctx.Spec.Colors;
            Vector2 o = ctx.NoiseOffset;

            for (int j = 0; j < nz; j++)
            {
                for (int i = 0; i < nx; i++)
                {
                    float x = b.xMin + i * GroundCell, z = b.yMin + j * GroundCell;
                    float y = GroundHeight(ctx, x, z, out RoadHit hit);
                    int k = j * nx + i;
                    vertices[k] = new Vector3(x, y, z);
                    uvs[k] = new Vector2(x, z) / 12f;
                    hole[k] = hit.Main && hit.Distance < 18f && hit.PortalDistance < 10f;

                    float meadow = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.7f, Mathf.PerlinNoise(x * 0.012f + o.x, z * 0.012f)));
                    Color c = Color.Lerp(pal.GrassMown, pal.GrassMeadow, meadow);
                    float leaves = Mathf.PerlinNoise(x * 0.03f, z * 0.03f + o.y);
                    if (leaves > 0.58f) c = Color.Lerp(c, pal.LeafLitter, Mathf.Clamp01((leaves - 0.58f) * 3f));
                    c = Color.Lerp(c, pal.GrassMown, 1f - Mathf.InverseLerp(14f, 30f, hit.Distance));
                    colors[k] = c;
                }
            }

            var triangles = new List<int>(nx * nz * 6);
            for (int j = 0; j < nz - 1; j++)
            {
                for (int i = 0; i < nx - 1; i++)
                {
                    int v00 = j * nx + i, v10 = v00 + 1, v01 = v00 + nx, v11 = v01 + 1;
                    if (hole[v00] || hole[v10] || hole[v01] || hole[v11]) continue; // tunnel portals
                    triangles.Add(v00); triangles.Add(v01); triangles.Add(v10);
                    triangles.Add(v10); triangles.Add(v01); triangles.Add(v11);
                }
            }

            var mesh = new Mesh { name = "Ground", indexFormat = vertices.Length > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.colors = colors;
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            AddMeshObject(ctx, parent, "Ground", mesh, ctx.Mat.Ground, true);
        }

        // ------------------------------------------------------------------ road

        private static void BuildRoad(Context ctx, Transform parent)
        {
            Road main = ctx.Main;
            TrackPath path = main.Path;
            int n = path.Count;

            var road = new MeshBuilder();
            road.AddStrip(path, 0, n, new Vector2(-RoadHalfWidth, 0f), new Vector2(RoadHalfWidth, 0f), 12f, Color.white);
            AddMeshObject(ctx, parent, "Road", road.ToMesh("Road"), ctx.Mat.Asphalt, true);

            var verges = new MeshBuilder();
            var barriers = new MeshBuilder();
            foreach (var run in Runs(n, i => !main.Covered[i]))
            {
                int first = run.x, count = run.y;
                verges.AddStrip(path, first, count, new Vector2(-BarrierOffset, -0.03f), new Vector2(-RoadHalfWidth + 0.2f, -0.03f), 6f, Color.white);
                verges.AddStrip(path, first, count, new Vector2(RoadHalfWidth - 0.2f, -0.03f), new Vector2(BarrierOffset, -0.03f), 6f, Color.white);

                // Armco: a face towards the road and one away from it on each side.
                barriers.AddStrip(path, first, count, new Vector2(BarrierOffset, -0.5f), new Vector2(BarrierOffset, 0.9f), 4f, Color.white);
                barriers.AddStrip(path, first, count, new Vector2(BarrierOffset, 0.9f), new Vector2(BarrierOffset, -0.5f), 4f, Color.white);
                barriers.AddStrip(path, first, count, new Vector2(-BarrierOffset, 0.9f), new Vector2(-BarrierOffset, -0.5f), 4f, Color.white);
                barriers.AddStrip(path, first, count, new Vector2(-BarrierOffset, -0.5f), new Vector2(-BarrierOffset, 0.9f), 4f, Color.white);
            }
            AddMeshObject(ctx, parent, "Verges", verges.ToMesh("Verges"), ctx.Mat.Verge, true);
            AddMeshObject(ctx, parent, "Barriers", barriers.ToMesh("Barriers"), ctx.Mat.Barrier, true);

            // Kerbs on the inside of corners, and on the outside of tight ones.
            var kerbs = new MeshBuilder();
            var kerbRight = new bool[n];
            var kerbLeft = new bool[n];
            for (int i = 0; i < n; i++)
            {
                if (main.Covered[i]) continue;
                float k = path.Curvature[i];
                bool right = k > 1f / 110f || k < -1f / 55f;
                bool left = k < -1f / 110f || k > 1f / 55f;
                for (int d = -3; d <= 3; d++)
                {
                    int j = path.Wrap(i + d);
                    if (main.Covered[j]) continue;
                    kerbRight[j] |= right;
                    kerbLeft[j] |= left;
                }
            }
            foreach (var run in Runs(n, i => kerbRight[i]))
                kerbs.AddStrip(path, run.x, run.y, new Vector2(KerbInner, 0.02f), new Vector2(KerbOuter, 0.02f), 4f, Color.white);
            foreach (var run in Runs(n, i => kerbLeft[i]))
                kerbs.AddStrip(path, run.x, run.y, new Vector2(-KerbOuter, 0.02f), new Vector2(-KerbInner, 0.02f), 4f, Color.white);
            if (!kerbs.IsEmpty) AddMeshObject(ctx, parent, "Kerbs", kerbs.ToMesh("Kerbs"), ctx.Mat.Kerb, false);
        }

        /// <summary>
        /// Contiguous runs of segments where the predicate holds, as (first segment, segment count).
        /// Runs may wrap past the end of the loop; strips index with Wrap().
        /// </summary>
        private static List<Vector2Int> Runs(int n, System.Func<int, bool> include)
        {
            var runs = new List<Vector2Int>();
            int gap = -1;
            for (int i = 0; i < n; i++)
                if (!include(i)) { gap = i; break; }
            if (gap < 0)
            {
                runs.Add(new Vector2Int(0, n));
                return runs;
            }
            int runStart = -1;
            for (int k = 1; k <= n; k++)
            {
                int abs = gap + k;
                bool on = include(abs % n); // k == n is the gap itself, which closes any open run
                if (on && runStart < 0) runStart = abs;
                else if (!on && runStart >= 0)
                {
                    runs.Add(new Vector2Int(runStart % n, abs - runStart));
                    runStart = -1;
                }
            }
            return runs;
        }

        private static void BuildServiceRoads(Context ctx, Transform parent)
        {
            var mesh = new MeshBuilder();
            var blocks = new MeshBuilder();
            foreach (var road in ctx.Roads)
            {
                if (road.Main) continue;
                int n = road.Path.Count;
                // A segment is drawn when both ends exist.
                foreach (var run in Runs(n, i => road.Built[i] && road.Built[(i + 1) % n]))
                {
                    if (run.y < 2) continue;
                    mesh.AddStrip(road.Path, run.x, run.y, new Vector2(-ServiceHalfWidth, -0.05f), new Vector2(ServiceHalfWidth, -0.05f), 12f, Color.white);
                    AddRoadBlock(blocks, road.Path, run.x, -1f);
                    AddRoadBlock(blocks, road.Path, run.x + run.y, 1f);
                }
            }
            if (!mesh.IsEmpty) AddMeshObject(ctx, parent, "Service Roads", mesh.ToMesh("ServiceRoads"), ctx.Mat.ServiceAsphalt, false);
            if (!blocks.IsEmpty) AddMeshObject(ctx, parent, "Service Road Barriers", blocks.ToMesh("ServiceRoadBarriers"), ctx.Mat.Props, true);
        }

        /// <summary>A red and white board across a closed service road, a little in from its end.</summary>
        private static void AddRoadBlock(MeshBuilder mesh, TrackPath path, int index, float outward)
        {
            int i = path.Wrap(index);
            Vector3 p = path.Points[i] - path.Forward[i] * outward * 2f;
            Quaternion rot = Quaternion.LookRotation(path.Forward[i]);
            Color red = new Color(0.85f, 0.12f, 0.10f), white = new Color(0.92f, 0.92f, 0.90f);
            const int panels = 6;
            float width = ServiceHalfWidth * 2f / panels;
            for (int k = 0; k < panels; k++)
            {
                float lateral = -ServiceHalfWidth + width * (k + 0.5f);
                mesh.AddBox(p + path.Right[i] * lateral + Vector3.up * 0.75f, rot, new Vector3(width, 0.5f, 0.25f), k % 2 == 0 ? red : white);
            }
            mesh.AddBox(p - path.Right[i] * (ServiceHalfWidth - 0.2f) + Vector3.up * 0.45f, rot, new Vector3(0.2f, 1.0f, 0.2f), white);
            mesh.AddBox(p + path.Right[i] * (ServiceHalfWidth - 0.2f) + Vector3.up * 0.45f, rot, new Vector3(0.2f, 1.0f, 0.2f), white);
        }

        // ------------------------------------------------------------------ tunnels

        private static void BuildTunnels(Context ctx, Transform parent)
        {
            Road main = ctx.Main;
            if (main.Tunnels.Count == 0) return;
            TrackPath path = main.Path;

            var shell = new MeshBuilder();
            var lamps = new MeshBuilder();
            var portals = new MeshBuilder();
            var earth = new MeshBuilder();
            float w = TunnelHalfWidth, h = TunnelHeight;
            Color lowerWall = new Color(0.55f, 0.55f, 0.56f);
            Color upperWall = new Color(0.86f, 0.85f, 0.82f);
            Color ceiling = new Color(0.50f, 0.50f, 0.52f);
            Color walkway = new Color(0.72f, 0.72f, 0.70f);
            Color lampColor = new Color(1f, 0.85f, 0.55f);
            Color earthColor = ctx.Spec.Colors.GrassMeadow;

            foreach (var t in main.Tunnels)
            {
                // The concrete tube runs a little past the hillside at each end, so the
                // terrain's slope into the hill stays behind the portal walls.
                int first = t.x - PortalExtension;
                int count = t.y - t.x + PortalExtension * 2;
                // Faces point into the tunnel: right wall bottom-to-top, over the roof, left wall top-to-bottom.
                shell.AddStrip(path, first, count, new Vector2(w, -0.2f), new Vector2(w, 1.4f), 6f, lowerWall);
                shell.AddStrip(path, first, count, new Vector2(w, 1.4f), new Vector2(w, h - 0.6f), 6f, upperWall);
                shell.AddStrip(path, first, count, new Vector2(w, h - 0.6f), new Vector2(w - 1.2f, h), 6f, upperWall * 0.9f);
                shell.AddStrip(path, first, count, new Vector2(w - 1.2f, h), new Vector2(-w + 1.2f, h), 6f, ceiling);
                shell.AddStrip(path, first, count, new Vector2(-w + 1.2f, h), new Vector2(-w, h - 0.6f), 6f, upperWall * 0.9f);
                shell.AddStrip(path, first, count, new Vector2(-w, h - 0.6f), new Vector2(-w, 1.4f), 6f, upperWall);
                shell.AddStrip(path, first, count, new Vector2(-w, 1.4f), new Vector2(-w, -0.2f), 6f, lowerWall);
                // Raised walkways along both walls.
                shell.AddStrip(path, first, count, new Vector2(RoadHalfWidth, 0.18f), new Vector2(w, 0.18f), 6f, walkway);
                shell.AddStrip(path, first, count, new Vector2(-w, 0.18f), new Vector2(-RoadHalfWidth, 0.18f), 6f, walkway);

                for (int i = first + 1; i < first + count; i += 3)
                {
                    int k = path.Wrap(i);
                    lamps.AddBox(path.Points[k] + Vector3.up * (h - 0.08f), Quaternion.LookRotation(path.Forward[k]),
                        new Vector3(0.8f, 0.12f, 2.2f), lampColor);
                    // Each lamp also lights the tunnel at night (TrackLighting).
                    ctx.TunnelLamps.Add(new TrackLighting.Lamp
                    {
                        position = path.Points[k] + Vector3.up * (h - 0.6f),
                        direction = Vector3.down,
                        range = 13f,
                        spotAngle = 0f,
                        color = new Color(1f, 0.82f, 0.5f) * 1.3f,
                    });
                }

                // Ground is cut away around the point where it switches to hill height; an apron
                // fills the gap in front of each portal wall and a cap fills it on top of the hill.
                int entry = path.Wrap(first), exit = path.Wrap(t.y + PortalExtension);
                earth.AddStrip(path, first - PortalSamples, PortalSamples, new Vector2(-PortalWidth, -0.45f), new Vector2(PortalWidth, -0.45f), 12f, earthColor);
                earth.AddStrip(path, first, PortalSamples + PortalExtension, new Vector2(-PortalWidth, TunnelCover - 0.12f), new Vector2(PortalWidth, TunnelCover - 0.12f), 12f, earthColor);
                earth.AddStrip(path, t.y - PortalSamples, PortalSamples + PortalExtension, new Vector2(-PortalWidth, TunnelCover - 0.12f), new Vector2(PortalWidth, TunnelCover - 0.12f), 12f, earthColor);
                earth.AddStrip(path, t.y + PortalExtension, PortalSamples, new Vector2(-PortalWidth, -0.45f), new Vector2(PortalWidth, -0.45f), 12f, earthColor);
                AddPortal(portals, path.Points[entry], path.Right[entry], -path.Forward[entry]);
                AddPortal(portals, path.Points[exit], path.Right[exit], path.Forward[exit]);
            }

            var group = new GameObject("Tunnel").transform;
            group.SetParent(parent, false);
            AddMeshObject(ctx, group, "Tunnel Shell", shell.ToMesh("TunnelShell"), ctx.Mat.TunnelWall, true);
            AddMeshObject(ctx, group, "Tunnel Lamps", lamps.ToMesh("TunnelLamps"), ctx.Mat.Lamp, false);
            AddMeshObject(ctx, group, "Tunnel Portals", portals.ToMesh("TunnelPortals"), ctx.Mat.Concrete, true);
            AddMeshObject(ctx, group, "Portal Earth", earth.ToMesh("PortalEarth"), ctx.Mat.Ground, false);
        }

        private static void AddPortal(MeshBuilder mesh, Vector3 centre, Vector3 right, Vector3 facing)
        {
            Vector3 up = Vector3.up;
            Vector3 front = facing * 0.02f;
            Color wall = Color.white;
            Color band = new Color(0.55f, 0.55f, 0.58f);
            Vector3 Q(float lateral, float height) => centre + right * lateral + up * height + front;

            float top = TunnelCover + 0.6f;
            mesh.AddQuad(Q(-PortalWidth, -1f), Q(-PortalWidth, top), Q(-TunnelHalfWidth, top), Q(-TunnelHalfWidth, -1f), wall, facing, new Vector2(4f, 1f));
            mesh.AddQuad(Q(TunnelHalfWidth, -1f), Q(TunnelHalfWidth, top), Q(PortalWidth, top), Q(PortalWidth, -1f), wall, facing, new Vector2(4f, 1f));
            mesh.AddQuad(Q(-TunnelHalfWidth, TunnelHeight), Q(-TunnelHalfWidth, top), Q(TunnelHalfWidth, top), Q(TunnelHalfWidth, TunnelHeight), wall, facing, new Vector2(2f, 0.5f));
            // A darker band framing the opening, and a parapet on top.
            Vector3 f2 = facing * 0.06f;
            mesh.AddQuad(Q(-TunnelHalfWidth - 0.8f, -0.2f) + f2, Q(-TunnelHalfWidth - 0.8f, TunnelHeight + 0.8f) + f2, Q(-TunnelHalfWidth, TunnelHeight + 0.8f) + f2, Q(-TunnelHalfWidth, -0.2f) + f2, band, facing);
            mesh.AddQuad(Q(TunnelHalfWidth, -0.2f) + f2, Q(TunnelHalfWidth, TunnelHeight + 0.8f) + f2, Q(TunnelHalfWidth + 0.8f, TunnelHeight + 0.8f) + f2, Q(TunnelHalfWidth + 0.8f, -0.2f) + f2, band, facing);
            mesh.AddQuad(Q(-TunnelHalfWidth, TunnelHeight) + f2, Q(-TunnelHalfWidth, TunnelHeight + 0.8f) + f2, Q(TunnelHalfWidth, TunnelHeight + 0.8f) + f2, Q(TunnelHalfWidth, TunnelHeight) + f2, band, facing);
            mesh.AddBox(centre + up * (top + 0.4f) + facing * 0.3f, Quaternion.LookRotation(facing), new Vector3(PortalWidth * 2f, 0.8f, 0.8f), band);
        }

        // ------------------------------------------------------------------ scenery

        private static void BuildTrees(Context ctx, Transform parent)
        {
            Palette pal = ctx.Spec.Colors;
            Rect b = ctx.GroundBounds;
            var random = new System.Random(ctx.Spec.Seed * 7 + 3);
            Vector2 o = ctx.NoiseOffset;
            const float step = 13f;

            var chunk = new MeshBuilder();
            int chunkIndex = 0;
            var group = new GameObject("Trees").transform;
            group.SetParent(parent, false);

            for (float z = b.yMin + step * 0.5f; z < b.yMax; z += step)
            {
                for (float x = b.xMin + step * 0.5f; x < b.xMax; x += step)
                {
                    float px = x + ((float)random.NextDouble() - 0.5f) * step * 0.9f;
                    float pz = z + ((float)random.NextDouble() - 0.5f) * step * 0.9f;
                    double roll = random.NextDouble();
                    int variant = random.Next(1000);

                    // Woods come in clumps; fewer trees right by the road keeps sightlines open.
                    float forest = Mathf.PerlinNoise(px * 0.009f + o.x * 2f, pz * 0.009f + o.y * 2f);
                    float chance = Mathf.InverseLerp(0.30f, 0.62f, forest);
                    if (roll > chance) continue;

                    float y = GroundHeight(ctx, px, pz, out RoadHit hit);
                    if (hit.Distance < (hit.Main ? 17f : 13f) || hit.Distance > 280f) continue;
                    if (hit.Main && hit.PortalDistance < 40f && hit.Distance < 45f) continue;
                    if (hit.Distance < 40f && roll > chance * 0.45f) continue;
                    if (NearBuilding(ctx, px, pz) || NearViewPoint(ctx, px, pz)) continue;

                    var tr = new System.Random(variant * 31 + 7);
                    float size = 0.75f + (float)tr.NextDouble() * 0.6f;
                    Vector3 basePos = new Vector3(px, y - 0.4f, pz);
                    float angle = (float)tr.NextDouble() * Mathf.PI;
                    if (tr.NextDouble() < 0.18)
                    {
                        // Evergreen: trunk and two stacked cones.
                        chunk.AddPrism(basePos, 0.35f * size, 0.3f * size, 2.4f * size, 4, pal.Trunk, angle, false, false);
                        chunk.AddPrism(basePos + Vector3.up * 1.8f * size, 3.2f * size, 0f, 6.5f * size, 6, pal.Evergreen, angle, false, true, tr);
                        chunk.AddPrism(basePos + Vector3.up * 5.2f * size, 2.3f * size, 0f, 5.5f * size, 6, pal.Evergreen * 1.08f, angle + 0.4f, false, true, tr);
                    }
                    else
                    {
                        Color leaf = pal.Foliage[tr.Next(pal.Foliage.Length)];
                        float trunk = 2.6f * size;
                        chunk.AddPrism(basePos, 0.4f * size, 0.3f * size, trunk + 1f, 4, pal.Trunk, angle, false, false);
                        chunk.AddCrown(basePos + Vector3.up * (trunk - 0.4f), 3.6f * size, 7f * size, 6, leaf, angle, tr);
                    }

                    if (chunk.VertexCount > 60000)
                    {
                        AddMeshObject(ctx, group, $"Trees {chunkIndex:00}", chunk.ToMesh($"Trees{chunkIndex:00}"), ctx.Mat.Props, false);
                        chunk = new MeshBuilder();
                        chunkIndex++;
                    }
                }
            }
            if (!chunk.IsEmpty)
                AddMeshObject(ctx, group, $"Trees {chunkIndex:00}", chunk.ToMesh($"Trees{chunkIndex:00}"), ctx.Mat.Props, false);
        }

        private static bool NearViewPoint(Context ctx, float x, float z)
        {
            foreach (var v in ctx.ViewPoints)
                if ((new Vector2(x - v.x, z - v.z)).sqrMagnitude < 14f * 14f) return true;
            Vector3 start = ctx.Main.Path.Points[0];
            return (new Vector2(x - start.x, z - start.z)).sqrMagnitude < 26f * 26f;
        }

        private static bool NearBuilding(Context ctx, float x, float z)
        {
            foreach (var building in ctx.Spec.Buildings)
            {
                Vector2 c = Scale(ctx.Spec, building.Centre);
                float r = building.Size.magnitude * 0.5f + 6f;
                if ((new Vector2(x, z) - c).sqrMagnitude < r * r) return true;
            }
            return false;
        }

        private static void BuildBuildings(Context ctx, Transform parent)
        {
            var mesh = new MeshBuilder();
            foreach (var building in ctx.Spec.Buildings)
            {
                Vector2 c = Scale(ctx.Spec, building.Centre);
                Quaternion rot = Quaternion.Euler(0f, building.Yaw, 0f);
                Vector3 halfX = rot * Vector3.right * building.Size.x * 0.5f;
                Vector3 halfZ = rot * Vector3.forward * building.Size.y * 0.5f;

                // Skip anything that would sit on or next to this layout's roads.
                bool blocked = false;
                float lowest = float.MaxValue;
                for (int sx = -1; sx <= 1 && !blocked; sx++)
                {
                    for (int sz = -1; sz <= 1; sz++)
                    {
                        Vector3 p = new Vector3(c.x, 0f, c.y) + halfX * sx + halfZ * sz;
                        float h = GroundHeight(ctx, p.x, p.z, out RoadHit hit);
                        if (hit.Distance < (hit.Main ? 15f : 8f)) { blocked = true; break; }
                        lowest = Mathf.Min(lowest, h);
                    }
                }
                if (blocked) continue;

                Vector3 basePos = new Vector3(c.x, lowest - 1f, c.y);
                switch (building.Kind)
                {
                    case BuildingKind.Box:
                        AddBlock(mesh, basePos, rot, building.Size, building.Height + 1f, building.Wall, building.Roof);
                        break;
                    case BuildingKind.Tower:
                        AddBlock(mesh, basePos, rot, building.Size, building.Height + 1f, building.Wall, building.Roof);
                        AddBlock(mesh, basePos + Vector3.up * (building.Height + 1f), rot, building.Size * 1.35f, 3.2f, new Color(0.25f, 0.30f, 0.36f), building.Roof);
                        break;
                    case BuildingKind.House:
                        AddBlock(mesh, basePos, rot, building.Size, building.Height + 1f, building.Wall, building.Wall);
                        AddGableRoof(mesh, basePos + Vector3.up * (building.Height + 1f), rot, building.Size, building.Height * 0.6f, building.Roof);
                        break;
                    case BuildingKind.Grandstand:
                        AddGrandstand(mesh, basePos, rot, building);
                        break;
                }
            }
            if (!mesh.IsEmpty) AddMeshObject(ctx, parent, "Buildings", mesh.ToMesh("Buildings"), ctx.Mat.Props, true);
        }

        private static void AddBlock(MeshBuilder mesh, Vector3 basePos, Quaternion rot, Vector2 size, float height, Color wall, Color roof)
        {
            mesh.AddBox(basePos + Vector3.up * (height * 0.5f), rot, new Vector3(size.x, height, size.y), wall);
            mesh.AddBox(basePos + Vector3.up * (height + 0.2f), rot, new Vector3(size.x + 0.6f, 0.4f, size.y + 0.6f), roof);
        }

        private static void AddGableRoof(MeshBuilder mesh, Vector3 basePos, Quaternion rot, Vector2 size, float height, Color color)
        {
            float hx = size.x * 0.5f + 0.5f, hz = size.y * 0.5f + 0.6f;
            Vector3 P(float x, float y, float z) => basePos + rot * new Vector3(x, y, z);
            Vector3 fwd = rot * Vector3.forward;
            Vector3 slopeF = (fwd * height + Vector3.up * hz).normalized;
            Vector3 slopeB = (-fwd * height + Vector3.up * hz).normalized;
            mesh.AddQuad(P(-hx, 0, hz), P(-hx, height, 0), P(hx, height, 0), P(hx, 0, hz), color, slopeF);
            mesh.AddQuad(P(-hx, 0, -hz), P(-hx, height, 0), P(hx, height, 0), P(hx, 0, -hz), color * 0.9f, slopeB);
            mesh.AddTriangle(P(hx, 0, -hz), P(hx, height, 0), P(hx, 0, hz), color * 0.85f);
            mesh.AddTriangle(P(-hx, 0, hz), P(-hx, height, 0), P(-hx, 0, -hz), color * 0.85f);
        }

        private static void AddGrandstand(MeshBuilder mesh, Vector3 basePos, Quaternion rot, BuildingSpec spec)
        {
            // Tiers rise away from the track (local +z), with a roof on posts above the top tier.
            const int tiers = 6;
            float depth = spec.Size.y;
            float tierDepth = depth / tiers;
            float rise = (spec.Height - 2f) / tiers;
            var seats = new[] { new Color(0.75f, 0.20f, 0.15f), new Color(0.85f, 0.82f, 0.75f) };
            for (int i = 0; i < tiers; i++)
            {
                float h = 1f + 1.2f + rise * (i + 1);
                float z = -depth * 0.5f + tierDepth * (i + 0.5f);
                mesh.AddBox(basePos + rot * new Vector3(0f, h * 0.5f, z), rot, new Vector3(spec.Size.x, h, tierDepth), i % 2 == 0 ? seats[0] : seats[1]);
            }
            float roofHeight = 1f + spec.Height + 3.5f;
            mesh.AddBox(basePos + rot * new Vector3(0f, roofHeight, 0.5f), rot * Quaternion.Euler(-6f, 0f, 0f), new Vector3(spec.Size.x + 2f, 0.4f, depth + 2f), spec.Roof);
            for (float x = -spec.Size.x * 0.5f; x <= spec.Size.x * 0.5f + 0.1f; x += spec.Size.x / 4f)
                mesh.AddBox(basePos + rot * new Vector3(x, roofHeight * 0.5f, depth * 0.5f + 0.3f), rot, new Vector3(0.5f, roofHeight, 0.5f), spec.Wall);
            mesh.AddBox(basePos + rot * new Vector3(0f, roofHeight * 0.5f, depth * 0.5f + 0.3f), rot, new Vector3(spec.Size.x, roofHeight, 0.3f), spec.Wall * 0.9f);
        }

        private static void BuildStartArea(Context ctx, Transform parent)
        {
            TrackPath path = ctx.Main.Path;
            Vector3 p = path.Points[0], r = path.Right[0], f = path.Forward[0];

            // Chequered line across the road.
            var line = new MeshBuilder();
            Vector3 lift = Vector3.up * 0.03f;
            line.AddQuad(p - r * RoadHalfWidth - f + lift, p - r * RoadHalfWidth + f + lift, p + r * RoadHalfWidth + f + lift, p + r * RoadHalfWidth - f + lift,
                Color.white, Vector3.up, new Vector2(6f, 1f));
            AddMeshObject(ctx, parent, "Start Line", line.ToMesh("StartLine"), ctx.Mat.StartLine, false);

            // Gantry over the line, standing outside the barriers.
            var gantry = new MeshBuilder();
            Color frame = new Color(0.20f, 0.24f, 0.30f);
            Color panel = new Color(0.85f, 0.45f, 0.12f);
            float span = BarrierOffset + 1.5f;
            Quaternion rot = Quaternion.LookRotation(f);
            gantry.AddBox(p - r * span + Vector3.up * 3.5f, rot, new Vector3(0.8f, 8f, 0.8f), frame);
            gantry.AddBox(p + r * span + Vector3.up * 3.5f, rot, new Vector3(0.8f, 8f, 0.8f), frame);
            gantry.AddBox(p + Vector3.up * 7.2f, rot, new Vector3(span * 2f + 0.8f, 1.6f, 0.9f), panel);
            gantry.AddBox(p + Vector3.up * 6.1f, rot, new Vector3(span * 2f, 0.3f, 0.6f), frame);
            for (int i = -2; i <= 2; i++)
                gantry.AddBox(p + r * (i * 1.2f) + Vector3.up * 5.6f - f * 0.3f, rot, new Vector3(0.7f, 0.7f, 0.3f), new Color(0.9f, 0.1f, 0.08f));
            AddMeshObject(ctx, parent, "Start Gantry", gantry.ToMesh("StartGantry"), ctx.Mat.Props, true);
        }

        /// <summary>
        /// Floodlight towers outside the barriers every <see cref="FloodlightSpacing"/> metres, on the
        /// outside of corners and alternating sides on straights. Their beams, and the tunnel lamps,
        /// go to the scene's <see cref="TrackLighting"/>; the weather turns them on at night.
        /// </summary>
        private static void BuildFloodlights(Context ctx, Transform parent, TrackLighting lighting)
        {
            TrackPath path = ctx.Main.Path;
            var towers = new MeshBuilder();
            var faces = new MeshBuilder();
            var beams = new List<TrackLighting.Lamp>();
            Color steel = new Color(0.45f, 0.47f, 0.50f), frame = new Color(0.16f, 0.17f, 0.19f);
            float next = 25f, side = 1f;

            for (int i = 0; i < path.Count; i++)
            {
                if (path.Distance[i] < next || ctx.Main.Covered[i] || ctx.Main.PortalDistance[i] < 25f) continue;
                float k = path.Curvature[i];
                float s = Mathf.Abs(k) > 1f / 150f ? (k >= 0f ? -1f : 1f) : side;
                Vector3 foot = path.Points[i] + path.Right[i] * s * (BarrierOffset + 3.5f);
                float y = GroundHeight(ctx, foot.x, foot.z, out RoadHit hit);
                if (hit.Distance < BarrierOffset + 2f || NearBuilding(ctx, foot.x, foot.z)) continue;
                foot.y = y;

                Vector3 toRoad = -path.Right[i] * s;
                Quaternion facing = Quaternion.LookRotation(toRoad);
                Quaternion tilt = facing * Quaternion.Euler(28f, 0f, 0f);
                float top = Mathf.Max(FloodlightHeight, path.Points[i].y - y + FloodlightHeight);
                Vector3 head = foot + Vector3.up * top + toRoad * 0.5f;

                towers.AddBox(foot + Vector3.up * (top * 0.5f), facing, new Vector3(0.45f, top, 0.45f), steel);
                towers.AddBox(head - tilt * Vector3.forward * 0.15f, tilt, new Vector3(3.4f, 1.7f, 0.4f), frame);
                faces.AddBox(head + tilt * Vector3.forward * 0.08f, tilt, new Vector3(3.0f, 1.3f, 0.12f), Color.white);

                Vector3 aim = path.Points[i] + path.Forward[i] * 4f;
                beams.Add(new TrackLighting.Lamp
                {
                    position = head + tilt * Vector3.forward * 0.6f,
                    direction = (aim - head).normalized,
                    range = 46f,
                    spotAngle = 48f,
                    color = new Color(1f, 0.95f, 0.86f) * 1.15f,
                });

                next = path.Distance[i] + FloodlightSpacing;
                side = -s;
            }

            Renderer heads = null;
            if (!towers.IsEmpty)
            {
                AddMeshObject(ctx, parent, "Floodlight Towers", towers.ToMesh("FloodlightTowers"), ctx.Mat.Props, false);
                heads = AddMeshObject(ctx, parent, "Floodlight Lamps", faces.ToMesh("FloodlightLamps"), ctx.Mat.FloodLamp, false)
                    .GetComponent<Renderer>();
            }
            lighting.Configure(beams.ToArray(), ctx.TunnelLamps.ToArray(), heads != null ? new[] { heads } : new Renderer[0]);
        }

        private static void BuildMarshalPosts(Context ctx, Transform parent)
        {
            TrackPath path = ctx.Main.Path;
            var mesh = new MeshBuilder();
            Color white = new Color(0.9f, 0.9f, 0.88f), orange = new Color(0.95f, 0.45f, 0.10f);
            float next = 120f;
            for (int i = 0; i < path.Count; i++)
            {
                if (path.Distance[i] < next || ctx.Main.Covered[i] || ctx.Main.PortalDistance[i] < 40f) continue;
                // Outside of the bend, where marshals can see the corner.
                float side = path.Curvature[i] >= 0f ? -1f : 1f;
                Vector3 pos = path.Points[i] + path.Right[i] * side * (BarrierOffset + 4f);
                float y = GroundHeight(ctx, pos.x, pos.z, out RoadHit hit);
                if (hit.Distance < BarrierOffset + 2f) continue;
                pos.y = y;
                Quaternion rot = Quaternion.LookRotation(path.Forward[i]);
                mesh.AddBox(pos + Vector3.up * 1.0f, rot, new Vector3(2.2f, 2.6f, 2.2f), white);
                mesh.AddBox(pos + Vector3.up * 2.45f, rot, new Vector3(2.6f, 0.3f, 2.6f), orange);
                next = path.Distance[i] + 240f;
            }
            if (!mesh.IsEmpty) AddMeshObject(ctx, parent, "Marshal Posts", mesh.ToMesh("MarshalPosts"), ctx.Mat.Props, false);
        }

        /// <summary>Empty markers used by the preview screenshot tool.</summary>
        private static void BuildPreviewViews(Context ctx, Transform parent)
        {
            TrackPath path = ctx.Main.Path;
            var group = new GameObject("Preview Views").transform;
            group.SetParent(parent, false);

            void View(string name, Vector3 position, Vector3 target)
            {
                ctx.ViewPoints.Add(position);
                var t = new GameObject(name).transform;
                t.SetParent(group, false);
                t.position = position;
                t.rotation = Quaternion.LookRotation(target - position);
            }

            int grid = path.Wrap(-5);
            View("Grid", path.Points[grid] - path.Forward[grid] * 6.5f + Vector3.up * 2.2f, path.Points[grid] + path.Forward[grid] * 8f + Vector3.up * 0.6f);

            if (ctx.Main.Tunnels.Count > 0)
            {
                var t = ctx.Main.Tunnels[0];
                int before = path.Wrap(t.x - 14);
                View("Tunnel Approach", path.Points[before] + Vector3.up * 1.6f + path.Right[before] * 2f, path.Points[path.Wrap(t.x)] + Vector3.up * 3f);
                int middle = path.Wrap((t.x + t.y) / 2);
                View("Tunnel Inside", path.Points[middle] + Vector3.up * 1.4f, path.Points[path.Wrap((t.x + t.y) / 2 + 6)] + Vector3.up * 1.4f);
            }

            int tight = 0;
            for (int i = 0; i < path.Count; i++)
                if (Mathf.Abs(path.Curvature[i]) > Mathf.Abs(path.Curvature[tight]) && !ctx.Main.Covered[i]) tight = i;
            // Look across the corner from the inside, raised, unless a building is in the way there.
            float inside = path.Curvature[tight] >= 0f ? 1f : -1f;
            Vector3 apex = path.Points[tight];
            Vector3 cornerCam = apex + path.Right[tight] * inside * 26f - path.Forward[tight] * 30f;
            if (NearBuilding(ctx, cornerCam.x, cornerCam.z))
                cornerCam = apex - path.Right[tight] * inside * 30f - path.Forward[tight] * 30f;
            cornerCam.y = GroundHeight(ctx, cornerCam.x, cornerCam.z, out _) + 14f;
            View("Tightest Corner", cornerCam, apex + Vector3.up);

            // Mid lap: the straightest stretch near half distance, looking down the road.
            int mid = path.Count / 2;
            for (int i = path.Count * 2 / 5; i < path.Count * 3 / 5; i++)
                if (!ctx.Main.Covered[i] && Mathf.Abs(path.Curvature[i]) + Mathf.Abs(path.Curvature[path.Wrap(i + 6)]) <
                    Mathf.Abs(path.Curvature[mid]) + Mathf.Abs(path.Curvature[path.Wrap(mid + 6)])) mid = i;
            View("Mid Lap", path.Points[mid] + Vector3.up * 1.5f, path.Points[path.Wrap(mid + 8)] + Vector3.up * 1.2f);

            Vector3 centre = Vector3.zero;
            foreach (var p in path.Points) centre += p;
            centre /= path.Count;
            View("Aerial", centre + new Vector3(-260f, 230f, -300f), centre);
        }

        // ------------------------------------------------------------------ atmosphere & assets

        private static void SetupAtmosphere(Palette pal)
        {
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = pal.AmbientSky;
            RenderSettings.ambientEquatorColor = pal.AmbientEquator;
            RenderSettings.ambientGroundColor = pal.AmbientGround;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = pal.Fog;
            RenderSettings.fogStartDistance = 90f;
            RenderSettings.fogEndDistance = 560f;

            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.15f;
            sun.color = pal.SunColor;
            sun.shadows = LightShadows.None;
            sun.transform.rotation = Quaternion.Euler(pal.SunEuler);
            RenderSettings.sun = sun;
        }

        private static Materials MakeMaterials(Context ctx, Shader lit, Shader screen)
        {
            string k = ctx.Spec.AssetKey;
            var m = new Materials { Screen = screen };
            m.Asphalt = TestSceneBuilder.MakeMaterial($"{k}/Asphalt", lit, TestSceneBuilder.MakeTexture($"{k}/Asphalt", 32, CircuitAsphaltPixel), Vector2.one);
            m.ServiceAsphalt = TestSceneBuilder.MakeMaterial($"{k}/ServiceAsphalt", lit, TestSceneBuilder.MakeTexture($"{k}/ServiceAsphalt", 32, ServiceAsphaltPixel), Vector2.one, new Color(0.85f, 0.83f, 0.80f));
            m.Kerb = TestSceneBuilder.MakeMaterial($"{k}/Kerb", lit, TestSceneBuilder.MakeTexture($"{k}/Kerb", 16, TestSceneBuilder.KerbPixel), Vector2.one);
            m.Verge = TestSceneBuilder.MakeMaterial($"{k}/Verge", lit, TestSceneBuilder.MakeTexture($"{k}/Verge", 32, VergePixel), Vector2.one, new Color(0.95f, 0.92f, 0.80f));
            m.Ground = TestSceneBuilder.MakeMaterial($"{k}/Ground", lit, TestSceneBuilder.MakeTexture($"{k}/Ground", 32, GroundPixel), Vector2.one);
            m.Barrier = TestSceneBuilder.MakeMaterial($"{k}/Barrier", lit, TestSceneBuilder.MakeTexture($"{k}/Barrier", 16, BarrierPixel), Vector2.one);
            m.Concrete = TestSceneBuilder.MakeMaterial($"{k}/Concrete", lit, TestSceneBuilder.MakeTexture($"{k}/Concrete", 32, ConcretePixel), Vector2.one);
            m.TunnelWall = TestSceneBuilder.MakeMaterial($"{k}/TunnelWall", lit, TestSceneBuilder.MakeTexture($"{k}/TunnelWall", 32, TunnelWallPixel), Vector2.one, new Color(0.62f, 0.60f, 0.58f));
            m.Lamp = TestSceneBuilder.MakeMaterial($"{k}/Lamp", lit, null, Vector2.one, new Color(1f, 0.85f, 0.55f));
            m.StartLine = TestSceneBuilder.MakeMaterial($"{k}/StartLine", lit, TestSceneBuilder.MakeTexture($"{k}/StartLine", 8, CheckerPixel), Vector2.one);
            m.Props = TestSceneBuilder.MakeMaterial($"{k}/Props", lit, null, Vector2.one);
            m.FloodLamp = TestSceneBuilder.MakeMaterial($"{k}/FloodLamp", lit, null, Vector2.one, new Color(0.95f, 0.95f, 0.88f));

            SetFloat(m.Ground, "_UseVertexColor", 1f);
            SetFloat(m.Props, "_UseVertexColor", 1f);
            SetFloat(m.TunnelWall, "_UseVertexColor", 1f);
            SetFloat(m.Concrete, "_UseVertexColor", 1f);
            SetFloat(m.Lamp, "_Emission", 1f);
            SetFloat(m.FloodLamp, "_Emission", 0f); // lit at night by TrackLighting

            // How much each surface shows the rain.
            SetFloat(m.Asphalt, "_WetResponse", 1f);
            SetFloat(m.ServiceAsphalt, "_WetResponse", 1f);
            SetFloat(m.StartLine, "_WetResponse", 1f);
            SetFloat(m.Kerb, "_WetResponse", 0.85f);
            SetFloat(m.Verge, "_WetResponse", 0.35f);
            SetFloat(m.Barrier, "_WetResponse", 0.3f);
            SetFloat(m.Concrete, "_WetResponse", 0.3f);
            SetFloat(m.Ground, "_WetResponse", 0.2f);

            // Shared with the test scene so the car looks the same everywhere.
            m.CarPaint = TestSceneBuilder.MakeMaterial("CarPaint", lit, null, Vector2.one, new Color(0.85f, 0.12f, 0.10f));
            m.CarGlass = TestSceneBuilder.MakeMaterial("CarGlass", lit, null, Vector2.one, new Color(0.10f, 0.12f, 0.16f));
            m.Tyre = TestSceneBuilder.MakeMaterial("Tyre", lit, null, Vector2.one, new Color(0.08f, 0.08f, 0.08f));
            return m;
        }

        private static void SetFloat(Material material, string property, float value)
        {
            material.SetFloat(property, value);
            EditorUtility.SetDirty(material);
        }

        private static GameObject AddMeshObject(Context ctx, Transform parent, string name, Mesh mesh, Material material, bool collider)
        {
            string path = $"{ctx.AssetDir}/{ctx.Layout.Name}/{mesh.name}.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);

            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.isStatic = true;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            if (collider) go.AddComponent<MeshCollider>().sharedMesh = mesh;
            return go;
        }

        // ------------------------------------------------------------------ textures

        private static Color CircuitAsphaltPixel(int x, int y, System.Random r)
        {
            if (x == 0 || x == 31) return new Color(0.86f, 0.86f, 0.84f); // edge lines
            float n = (float)r.NextDouble() * 0.06f;
            return new Color(0.29f + n, 0.29f + n, 0.31f + n);
        }

        private static Color ServiceAsphaltPixel(int x, int y, System.Random r)
        {
            float n = (float)r.NextDouble() * 0.08f;
            return new Color(0.30f + n, 0.30f + n, 0.30f + n);
        }

        private static Color VergePixel(int x, int y, System.Random r)
        {
            float n = (float)r.NextDouble();
            return Color.Lerp(new Color(0.38f, 0.50f, 0.22f), new Color(0.50f, 0.58f, 0.27f), n);
        }

        private static Color GroundPixel(int x, int y, System.Random r)
        {
            float n = 0.80f + (float)r.NextDouble() * 0.2f;
            if (r.NextDouble() < 0.05) n *= 0.8f;
            return new Color(n, n, n);
        }

        private static Color BarrierPixel(int x, int y, System.Random r)
        {
            // x runs up the barrier, y along it: grey rail with posts every 2 m.
            if (y % 8 == 0) return new Color(0.35f, 0.35f, 0.38f);
            if (x >= 6 && x <= 12) return (x == 6 || x == 12) ? new Color(0.55f, 0.57f, 0.60f) : new Color(0.80f, 0.82f, 0.84f);
            return new Color(0.42f, 0.42f, 0.44f);
        }

        private static Color ConcretePixel(int x, int y, System.Random r)
        {
            float n = 0.72f + (float)r.NextDouble() * 0.08f;
            if (y % 16 == 0) n -= 0.12f;
            return new Color(n, n * 0.98f, n * 0.94f);
        }

        private static Color TunnelWallPixel(int x, int y, System.Random r)
        {
            float n = 0.75f + (float)r.NextDouble() * 0.08f;
            if (y % 16 == 0) n -= 0.15f;                 // panel joints
            return new Color(n, n, n * 0.97f);
        }

        private static Color CheckerPixel(int x, int y, System.Random r)
        {
            return ((x / 4) + (y / 4)) % 2 == 0 ? new Color(0.92f, 0.92f, 0.92f) : new Color(0.08f, 0.08f, 0.08f);
        }
    }
}
