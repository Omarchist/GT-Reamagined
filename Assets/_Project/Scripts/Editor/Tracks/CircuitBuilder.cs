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
            /// <summary>Banking (rise per metre) of the nearest road there, 0 when flat.</summary>
            public float Bank;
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
            public Material Asphalt, ServiceAsphalt, Kerb, Verge, Ground, Barrier, Concrete, TunnelWall, Lamp, StartLine, Props, FloodLamp, Water;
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
                info.SetBanking(ctx.Main.Path.Bank);

                BuildRoad(ctx, root.transform);
                BuildTunnels(ctx, root.transform);
                BuildServiceRoads(ctx, root.transform);
                EditorUtility.DisplayProgressBar("GTR", $"{spec.TrackName} {layout.Name}: shaping the hills", 0.4f);
                BuildGround(ctx, root.transform);
                BuildSea(ctx, root.transform);
                EditorUtility.DisplayProgressBar("GTR", $"{spec.TrackName} {layout.Name}: planting trees", 0.7f);
                BuildPreviewViews(ctx, root.transform);
                BuildTrees(ctx, root.transform);
                BuildRocks(ctx, root.transform);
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

        private static Vector3 Scale(CircuitSpec spec, Vector3 p) => new Vector3(p.x * spec.PlanScale, p.y * spec.HeightScale, p.z * spec.PlanScale);
        private static Vector2 Scale(CircuitSpec spec, Vector2 p) => p * spec.PlanScale;

        private static TrackPath MakePath(CircuitSpec spec, LayoutSpec layout, float bankPivot = RoadHalfWidth)
        {
            var points = new Vector3[layout.Points.Length];
            for (int i = 0; i < points.Length; i++) points[i] = Scale(spec, layout.Points[i]);
            var path = TrackPath.FromControlPoints(points, Spacing);
            ShapeHeights(spec, path);
            path.StartAt(Scale(spec, layout.StartLine));
            path.BankPivot = bankPivot;
            ApplyBanks(spec, path);
            return path;
        }

        /// <summary>
        /// Rolling crests and dips (a function of plan position, so layouts that share a stretch of
        /// road get the same heights there), then a smoothed height profile.
        /// </summary>
        private static void ShapeHeights(CircuitSpec spec, TrackPath path)
        {
            int n = path.Count;
            if (spec.Undulation > 0f)
            {
                float k = 2f * Mathf.PI / Mathf.Max(50f, spec.UndulationWavelength);
                float p1 = spec.Seed * 0.37f, p2 = spec.Seed * 0.71f;
                for (int i = 0; i < n; i++)
                {
                    Vector3 p = path.Points[i];
                    float near = float.MaxValue;
                    foreach (LayoutSpec l in spec.Layouts)
                        near = Mathf.Min(near, (new Vector2(p.x, p.z) - Scale(spec, l.StartLine)).magnitude);
                    float fade = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(80f, 220f, near));
                    float u = 0.6f * Mathf.Sin(k * (0.8f * p.x + 0.6f * p.z) + p1)
                              + 0.4f * Mathf.Sin(k / 0.73f * (-0.5f * p.x + 0.87f * p.z) + p2);
                    path.Points[i].y += spec.Undulation * u * fade;
                }
            }
            int r = Mathf.Max(0, spec.HeightSmoothing);
            if (r == 0) return;
            for (int pass = 0; pass < 2; pass++)
            {
                var y = new float[n];
                for (int i = 0; i < n; i++)
                {
                    float sum = 0f;
                    for (int j = -r; j <= r; j++) sum += path.Points[path.Wrap(i + j)].y;
                    y[i] = sum / (2 * r + 1);
                }
                for (int i = 0; i < n; i++) path.Points[i].y = y[i];
            }
        }

        /// <summary>
        /// Banks the bends that lie in a <see cref="BankSpec"/> ring: the outside of the bend rises, in
        /// proportion to how tight the bend is, smoothed along the road so it twists in gently.
        /// </summary>
        private static void ApplyBanks(CircuitSpec spec, TrackPath path)
        {
            if (spec.Banks.Count == 0) return;
            int n = path.Count;
            var raw = new float[n];
            bool any = false;
            for (int i = 0; i < n; i++)
            {
                Vector2 plan = new Vector2(path.Points[i].x, path.Points[i].z);
                foreach (BankSpec bank in spec.Banks)
                {
                    Vector2 c = Scale(spec, bank.Centre);
                    float inner = bank.InnerRadius * spec.PlanScale, outer = bank.OuterRadius * spec.PlanScale;
                    float d = (plan - c).magnitude;
                    if (d < inner || d > outer) continue;
                    float nominal = (inner + outer) * 0.5f;
                    float k = path.Curvature[i];
                    float weight = Mathf.Clamp01(Mathf.Abs(k) * nominal);
                    // Positive curvature turns right; its outside is on the left (negative lateral), so the
                    // rise per metre to the right is negative.
                    raw[i] = -Mathf.Sign(k) * Mathf.Tan(bank.Degrees * Mathf.Deg2Rad) * weight;
                    any = true;
                }
            }
            if (!any) return;
            const int smooth = 8;
            path.Bank = new float[n];
            for (int i = 0; i < n; i++)
            {
                float sum = 0f;
                for (int k = -smooth; k <= smooth; k++) sum += raw[path.Wrap(i + k)];
                path.Bank[i] = sum / (smooth * 2 + 1);
            }
            // Pivot about the inside edge: lift the centreline so the inside edge keeps its height.
            for (int i = 0; i < n; i++) path.Points[i].y += Mathf.Abs(path.Bank[i]) * path.BankPivot;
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
                TrackPath path = MakePath(spec, other, ServiceHalfWidth);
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
        private static RoadHit NearestRoad(Context ctx, float x, float z, bool mainOnly = false)
        {
            var hit = new RoadHit { Distance = float.MaxValue, PortalDistance = float.MaxValue };
            foreach (var road in ctx.Roads)
            {
                if (mainOnly && !road.Main) continue;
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
                    hit.Bank = 0f;
                    if (path.Bank != null && len2 > 0f)
                    {
                        // On a banked road the surface (and the ground beside it, out to the barriers)
                        // follows the slope across.
                        float lateral = -(px * abz - pz * abx) / Mathf.Sqrt(len2);
                        lateral = Mathf.Clamp(lateral, -(BarrierOffset + 1f), BarrierOffset + 1f);
                        float bank = Mathf.Lerp(path.Bank[i], path.Bank[j], t);
                        hit.Height += TrackPath.Rise(bank, lateral, path.BankPivot);
                        hit.Bank = Mathf.Abs(lateral) < BarrierOffset ? Mathf.Abs(bank) : 0f;
                    }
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
                if (hill.Mesa)
                {
                    // Flat top, steep sides, a ragged rim.
                    float d = Mathf.Sqrt(d2) * (0.94f + 0.12f * Mathf.PerlinNoise(x * 0.02f + o.x, z * 0.02f + o.y));
                    h += hill.Height * ctx.Spec.HeightScale * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(r * 0.78f, r * 1.06f, d)));
                }
                else h += hill.Height * ctx.Spec.HeightScale * Mathf.Exp(-d2 / (2f * r * r));
            }

            SeaSpec sea = ctx.Spec.Sea;
            if (sea != null)
            {
                float s = ShoreDepth(ctx, x, z, out float beach);
                // Behind the beach the land comes down to it; on the beach it slopes to the water;
                // past the waterline the sea floor drops away.
                float back = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-(beach + 35f), -beach, s));
                h = Mathf.Lerp(h, Mathf.Min(h, sea.Level + 1.6f), back);
                if (s > -beach)
                {
                    float onBeach = sea.Level + 1.6f * Mathf.Clamp01(-s / Mathf.Max(beach, 0.5f));
                    h = Mathf.Lerp(h, onBeach, Mathf.Clamp01((s + beach) / 3f));
                }
                if (s > 0f) h = Mathf.Lerp(h, sea.Level - 9f, Mathf.SmoothStep(0f, 1f, s / 30f));
            }
            return h;
        }

        /// <summary>
        /// Metres south of the shoreline at a plan position (positive out at sea), and the beach
        /// width there. Only for venues with a <see cref="SeaSpec"/>.
        /// </summary>
        private static float ShoreDepth(Context ctx, float x, float z, out float beach)
        {
            Vector3[] shore = ctx.Spec.Sea.Shore;
            float scale = ctx.Spec.PlanScale;
            Vector3 a = shore[0], b = shore[shore.Length - 1];
            float t = 0f;
            if (x <= shore[0].x * scale) b = a;
            else if (x >= b.x * scale) a = b;
            else
            {
                for (int i = 0; i + 1 < shore.Length; i++)
                {
                    if (x > shore[i + 1].x * scale) continue;
                    a = shore[i];
                    b = shore[i + 1];
                    t = Mathf.InverseLerp(a.x * scale, b.x * scale, x);
                    break;
                }
            }
            beach = Mathf.Lerp(a.z, b.z, t) * scale;
            return Mathf.Lerp(a.y, b.y, t) * scale - z;
        }

        /// <summary>Terrain height: the natural hills, flattened to the road near it.</summary>
        private static float GroundHeight(Context ctx, float x, float z, out RoadHit hit)
        {
            hit = NearestRoad(ctx, x, z);
            if (!hit.Main)
            {
                // Out to its barriers the ground belongs to the main road, even where a service road
                // (another layout branching off) is nearer: a branch leaving a banked bend sits higher
                // than the bend's inside edge and would push the ground up through the asphalt.
                RoadHit main = NearestRoad(ctx, x, z, true);
                if (main.Distance < BarrierOffset + 2f) hit = main;
            }
            float natural = NaturalHeight(ctx, x, z, hit.Distance);

            float target, flat, blend;
            if (hit.Tunnel) { target = hit.Height + TunnelCover; flat = 32f; blend = 50f; }
            // Under a banked road the ground sits lower: the heightfield's 8 m triangles cut straight
            // across the bend in the surface at the inside edge and would poke through the asphalt.
            else if (hit.Main) { target = hit.Height - GroundBelowRoad - hit.Bank * GroundCell * 0.75f; flat = 20f; blend = 45f; }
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
                    if (ctx.Spec.Sea != null)
                    {
                        // Sand on the beach and under the shallows.
                        float sd = ShoreDepth(ctx, x, z, out float beach);
                        c = Color.Lerp(c, pal.Sand, Mathf.InverseLerp(-beach - 8f, -beach + 1f, sd));
                        if (y < ctx.Spec.Sea.Level - 0.2f) c = Color.Lerp(pal.Sand, ctx.Spec.Sea.Shallows, Mathf.InverseLerp(0f, -5f, y - ctx.Spec.Sea.Level));
                    }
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

        /// <summary>
        /// The sea: a flat grid at sea level reaching well past the ground, deep blue offshore and
        /// lighter in the shallows, its texture drifting slowly (<see cref="GTR.Tracks.WaterSurface"/>).
        /// </summary>
        private static void BuildSea(Context ctx, Transform parent)
        {
            SeaSpec sea = ctx.Spec.Sea;
            if (sea == null) return;
            Rect b = ctx.GroundBounds;
            const float cell = 48f, reach = 900f;
            float xMin = b.xMin - reach, xMax = b.xMax + reach, zMin = b.yMin - reach, zMax = b.yMax;
            int nx = Mathf.CeilToInt((xMax - xMin) / cell) + 1, nz = Mathf.CeilToInt((zMax - zMin) / cell) + 1;
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var colors = new List<Color>();
            var triangles = new List<int>();
            var index = new int[nx * nz];
            for (int j = 0; j < nz; j++)
            {
                for (int i = 0; i < nx; i++)
                {
                    float x = xMin + i * cell, z = zMin + j * cell;
                    float depth = ShoreDepth(ctx, x, z, out _);
                    index[j * nx + i] = vertices.Count;
                    vertices.Add(new Vector3(x, sea.Level, z));
                    uvs.Add(new Vector2(x, z) / 14f);
                    colors.Add(Color.Lerp(sea.Shallows, sea.Water, Mathf.InverseLerp(0f, 70f, depth)));
                }
            }
            for (int j = 0; j < nz - 1; j++)
            {
                for (int i = 0; i < nx - 1; i++)
                {
                    float x = xMin + (i + 0.5f) * cell, z = zMin + (j + 0.5f) * cell;
                    // Leave out cells well inland (under the hills anyway).
                    if (ShoreDepth(ctx, x, z, out float beach) < -(beach + 3f * cell)) continue;
                    int v00 = index[j * nx + i], v10 = index[j * nx + i + 1], v01 = index[(j + 1) * nx + i], v11 = index[(j + 1) * nx + i + 1];
                    triangles.Add(v00); triangles.Add(v01); triangles.Add(v10);
                    triangles.Add(v10); triangles.Add(v01); triangles.Add(v11);
                }
            }
            var mesh = new Mesh { name = "Sea", indexFormat = vertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            var normals = new Vector3[vertices.Count];
            for (int i = 0; i < normals.Length; i++) normals[i] = Vector3.up;
            mesh.normals = normals;
            mesh.RecalculateBounds();
            GameObject water = AddMeshObject(ctx, parent, "Sea", mesh, ctx.Mat.Water, false);
            water.isStatic = false; // its texture drifts
            water.AddComponent<GTR.Tracks.WaterSurface>();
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
                    SceneryMix mix = ctx.Spec.Scenery;
                    float forest = Mathf.PerlinNoise(px * 0.009f + o.x * 2f, pz * 0.009f + o.y * 2f);
                    float chance = Mathf.InverseLerp(mix.WoodsStart, mix.WoodsFull, forest);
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
                    // (Same draws in the same order as before the other kinds existed, so Copperleaf's woods don't move.)
                    TreeKind kind = PickTree(mix, tr.NextDouble());
                    if (ctx.Spec.Sea != null)
                    {
                        // Nothing in the water; only palms on the sand.
                        float sd = ShoreDepth(ctx, px, pz, out float beach);
                        if (sd > -2f || y < ctx.Spec.Sea.Level + 0.3f) continue;
                        if (sd > -beach - 4f && kind != TreeKind.Palm) continue;
                    }
                    AddTree(chunk, kind, basePos, size, angle, pal, tr);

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

        private enum TreeKind { Deciduous, Evergreen, Palm, UmbrellaPine, Cactus, Bush }

        /// <summary>A kind of tree for a 0..1 roll, by the mix's shares (evergreens first, as the woods always had).</summary>
        private static TreeKind PickTree(SceneryMix mix, double roll)
        {
            TreeKind[] kinds = { TreeKind.Evergreen, TreeKind.Deciduous, TreeKind.Palm, TreeKind.UmbrellaPine, TreeKind.Cactus, TreeKind.Bush };
            float[] weights = { mix.Evergreen, mix.Deciduous, mix.Palm, mix.UmbrellaPine, mix.Cactus, mix.Bush };
            float total = 0f;
            foreach (float w in weights) total += Mathf.Max(0f, w);
            if (total <= 0f) return TreeKind.Deciduous;
            float pick = (float)roll * total;
            for (int i = 0; i < weights.Length; i++)
            {
                float w = Mathf.Max(0f, weights[i]);
                if (w > 0f && pick < w) return kinds[i];
                pick -= w;
            }
            return kinds[weights.Length - 1];
        }

        private static void AddTree(MeshBuilder chunk, TreeKind kind, Vector3 basePos, float size, float angle, Palette pal, System.Random tr)
        {
            switch (kind)
            {
                case TreeKind.Evergreen:
                    // Trunk and two stacked cones.
                    chunk.AddPrism(basePos, 0.35f * size, 0.3f * size, 2.4f * size, 4, pal.Trunk, angle, false, false);
                    chunk.AddPrism(basePos + Vector3.up * 1.8f * size, 3.2f * size, 0f, 6.5f * size, 6, pal.Evergreen, angle, false, true, tr);
                    chunk.AddPrism(basePos + Vector3.up * 5.2f * size, 2.3f * size, 0f, 5.5f * size, 6, pal.Evergreen * 1.08f, angle + 0.4f, false, true, tr);
                    break;

                case TreeKind.Palm:
                {
                    // A slightly curved trunk in three pieces, a fan of drooping fronds on top.
                    float height = (7f + (float)tr.NextDouble() * 4f) * size;
                    Vector3 lean = new Vector3(Mathf.Cos(angle * 2f), 0f, Mathf.Sin(angle * 2f)) * (0.06f + 0.06f * (float)tr.NextDouble());
                    Vector3 p = basePos;
                    for (int k = 0; k < 3; k++)
                    {
                        float piece = height / 3f;
                        float r0 = (0.34f - k * 0.06f) * size, r1 = (0.28f - k * 0.06f) * size;
                        Vector3 next = p + (Vector3.up + lean * (k + 1)).normalized * piece;
                        AddLeaning(chunk, p, next, r0, r1, 5, pal.Trunk * 1.15f, angle);
                        p = next;
                    }
                    int fronds = 7;
                    for (int f = 0; f < fronds; f++)
                    {
                        float a = angle + f * Mathf.PI * 2f / fronds + (float)tr.NextDouble() * 0.3f;
                        Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                        Vector3 side = Vector3.Cross(Vector3.up, dir) * 0.55f * size;
                        float len = (3.2f + (float)tr.NextDouble() * 1.2f) * size;
                        Vector3 mid = p + dir * len * 0.45f + Vector3.up * 0.35f * size;
                        Vector3 tip = p + dir * len - Vector3.up * 1.6f * size;
                        Color leaf = pal.PalmLeaf * (0.9f + 0.2f * (float)tr.NextDouble());
                        AddDoubleTriangle(chunk, p, mid + side, tip, leaf);
                        AddDoubleTriangle(chunk, p, tip, mid - side, leaf * 0.88f);
                    }
                    break;
                }

                case TreeKind.UmbrellaPine:
                {
                    // Tall bare trunk, a wide flat crown.
                    float trunk = (4.5f + (float)tr.NextDouble() * 2f) * size;
                    chunk.AddPrism(basePos, 0.38f * size, 0.26f * size, trunk + 0.8f, 5, pal.Trunk, angle, false, false);
                    float crown = (4.2f + (float)tr.NextDouble() * 1.4f) * size;
                    chunk.AddCrown(basePos + Vector3.up * trunk, crown, 2.6f * size, 7, pal.PineCrown, angle, tr);
                    break;
                }

                case TreeKind.Cactus:
                {
                    // A ribbed column and one or two arms turning up.
                    float height = (2.6f + (float)tr.NextDouble() * 2.6f) * size;
                    float r = 0.32f * size;
                    Color green = pal.Cactus * (0.9f + 0.2f * (float)tr.NextDouble());
                    chunk.AddPrism(basePos, r, r * 0.85f, height, 6, green, angle, true, false, tr);
                    int arms = 1 + tr.Next(2);
                    for (int k = 0; k < arms; k++)
                    {
                        float a = angle + k * Mathf.PI + (float)tr.NextDouble() * 0.6f;
                        Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                        float at = height * (0.35f + 0.25f * (float)tr.NextDouble());
                        Vector3 elbow = basePos + Vector3.up * at + dir * (r + 0.55f * size);
                        AddLeaning(chunk, basePos + Vector3.up * at, elbow, r * 0.6f, r * 0.6f, 5, green * 0.95f, a);
                        chunk.AddPrism(elbow - Vector3.up * 0.15f * size, r * 0.62f, r * 0.55f, height * (0.3f + 0.2f * (float)tr.NextDouble()), 5, green, a, true, false, tr);
                    }
                    break;
                }

                case TreeKind.Bush:
                    chunk.AddCrown(basePos + Vector3.up * 0.1f, (0.9f + (float)tr.NextDouble() * 0.8f) * size, (0.9f + (float)tr.NextDouble() * 0.6f) * size, 5, pal.Bush, angle, tr);
                    break;

                default:
                {
                    Color leaf = pal.Foliage[tr.Next(pal.Foliage.Length)];
                    float trunk = 2.6f * size;
                    chunk.AddPrism(basePos, 0.4f * size, 0.3f * size, trunk + 1f, 4, pal.Trunk, angle, false, false);
                    chunk.AddCrown(basePos + Vector3.up * (trunk - 0.4f), 3.6f * size, 7f * size, 6, leaf, angle, tr);
                    break;
                }
            }
        }

        /// <summary>A tapered tube from <paramref name="a"/> to <paramref name="b"/> (palm trunks, cactus arms).</summary>
        private static void AddLeaning(MeshBuilder mesh, Vector3 a, Vector3 b, float ra, float rb, int sides, Color color, float angle)
        {
            Vector3 axis = (b - a).normalized;
            Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
            Vector3 v = Vector3.Cross(axis, u);
            for (int i = 0; i < sides; i++)
            {
                float a0 = angle + i * Mathf.PI * 2f / sides, a1 = angle + (i + 1) * Mathf.PI * 2f / sides;
                Vector3 d0 = u * Mathf.Cos(a0) + v * Mathf.Sin(a0), d1 = u * Mathf.Cos(a1) + v * Mathf.Sin(a1);
                Color c = color * (0.9f + 0.1f * Mathf.Cos(a0));
                c.a = 1f;
                mesh.AddQuad(a + d0 * ra, b + d0 * rb, b + d1 * rb, a + d1 * ra, c, (d0 + d1).normalized);
            }
        }

        /// <summary>A triangle drawn from both sides (leaves).</summary>
        private static void AddDoubleTriangle(MeshBuilder mesh, Vector3 a, Vector3 b, Vector3 c, Color color)
        {
            color.a = 1f;
            mesh.AddTriangle(a, b, c, color);
            mesh.AddTriangle(a, c, b, color * 0.92f);
        }

        /// <summary>Boulders strewn over the ground (desert venues), clear of the roads.</summary>
        private static void BuildRocks(Context ctx, Transform parent)
        {
            float density = ctx.Spec.Scenery.Rocks;
            if (density <= 0f) return;
            Palette pal = ctx.Spec.Colors;
            Rect b = ctx.GroundBounds;
            var random = new System.Random(ctx.Spec.Seed * 13 + 5);
            var mesh = new MeshBuilder();
            const float step = 18f;
            for (float z = b.yMin + step * 0.5f; z < b.yMax; z += step)
            {
                for (float x = b.xMin + step * 0.5f; x < b.xMax; x += step)
                {
                    double roll = random.NextDouble();
                    float px = x + ((float)random.NextDouble() - 0.5f) * step;
                    float pz = z + ((float)random.NextDouble() - 0.5f) * step;
                    int variant = random.Next(1000);
                    if (roll > density) continue;
                    float y = GroundHeight(ctx, px, pz, out RoadHit hit);
                    if (hit.Distance < BarrierOffset + 6f || NearBuilding(ctx, px, pz) || NearViewPoint(ctx, px, pz)) continue;
                    var r = new System.Random(variant);
                    float size = 0.6f + (float)r.NextDouble() * 1.8f;
                    float angle = (float)r.NextDouble() * Mathf.PI;
                    Color c = pal.Rock * (0.85f + 0.25f * (float)r.NextDouble());
                    c.a = 1f;
                    mesh.AddPrism(new Vector3(px, y - 0.3f * size, pz), 1.1f * size, 0.55f * size, 1.3f * size, 5, c, angle, true, false, r);
                    if (mesh.VertexCount > 60000) break;
                }
            }
            if (!mesh.IsEmpty) AddMeshObject(ctx, parent, "Rocks", mesh.ToMesh("Rocks"), ctx.Mat.Props, false);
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
                    case BuildingKind.Lighthouse:
                        AddLighthouse(mesh, basePos, building);
                        break;
                    case BuildingKind.WaterTower:
                        AddWaterTower(mesh, basePos, rot, building);
                        break;
                    case BuildingKind.Hangar:
                        AddBlock(mesh, basePos, rot, building.Size, building.Height * 0.7f + 1f, building.Wall, building.Wall);
                        AddGableRoof(mesh, basePos + Vector3.up * (building.Height * 0.7f + 1f), rot, building.Size, building.Height * 0.3f, building.Roof);
                        break;
                }
            }
            if (!mesh.IsEmpty) AddMeshObject(ctx, parent, "Buildings", mesh.ToMesh("Buildings"), ctx.Mat.Props, true);
        }

        /// <summary>A round white tower in bands of the roof colour, a lamp room and a cap.</summary>
        private static void AddLighthouse(MeshBuilder mesh, Vector3 basePos, BuildingSpec spec)
        {
            float r = spec.Size.x * 0.5f, h = spec.Height + 1f;
            const int bands = 4;
            for (int i = 0; i < bands; i++)
            {
                float y0 = h * i / bands, y1 = h * (i + 1) / bands;
                float r0 = Mathf.Lerp(r, r * 0.68f, (float)i / bands), r1 = Mathf.Lerp(r, r * 0.68f, (float)(i + 1) / bands);
                mesh.AddPrism(basePos + Vector3.up * y0, r0, r1, y1 - y0, 8, i % 2 == 0 ? spec.Wall : spec.Roof, 0f, false, false);
            }
            Vector3 top = basePos + Vector3.up * h;
            mesh.AddPrism(top, r * 0.95f, r * 0.95f, 0.3f, 8, new Color(0.2f, 0.2f, 0.22f), 0f, true, true);
            mesh.AddPrism(top + Vector3.up * 0.3f, r * 0.55f, r * 0.55f, 2.2f, 8, new Color(1f, 0.92f, 0.6f), 0f, false, false);
            mesh.AddPrism(top + Vector3.up * 2.5f, r * 0.7f, 0f, 1.6f, 8, spec.Roof, 0f, false, true);
        }

        /// <summary>A round tank on four legs, as at a desert airstrip or ranch.</summary>
        private static void AddWaterTower(MeshBuilder mesh, Vector3 basePos, Quaternion rot, BuildingSpec spec)
        {
            float r = spec.Size.x * 0.5f, legs = spec.Height * 0.65f + 1f;
            for (int i = 0; i < 4; i++)
            {
                float a = (i + 0.5f) * Mathf.PI * 0.5f;
                Vector3 foot = basePos + rot * new Vector3(Mathf.Cos(a) * r * 0.8f, 0f, Mathf.Sin(a) * r * 0.8f);
                mesh.AddBox(foot + Vector3.up * legs * 0.5f, rot, new Vector3(0.35f, legs, 0.35f), spec.Roof);
            }
            Vector3 tank = basePos + Vector3.up * legs;
            mesh.AddPrism(tank, r, r, spec.Height * 0.35f, 10, spec.Wall, 0f, false, true);
            mesh.AddPrism(tank + Vector3.up * spec.Height * 0.35f, r * 1.02f, 0f, r * 0.5f, 10, spec.Roof, 0f, false, true);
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
            Color vergeA = ctx.Spec.Colors.VergeA, vergeB = ctx.Spec.Colors.VergeB;
            m.Verge = TestSceneBuilder.MakeMaterial($"{k}/Verge", lit,
                TestSceneBuilder.MakeTexture($"{k}/Verge", 32, (x, y, r) => Color.Lerp(vergeA, vergeB, (float)r.NextDouble())),
                Vector2.one, new Color(0.95f, 0.92f, 0.80f));
            if (ctx.Spec.Sea != null)
            {
                m.Water = TestSceneBuilder.MakeMaterial($"{k}/Water", lit, TestSceneBuilder.MakeTexture($"{k}/Water", 32, WaterPixel), Vector2.one);
                SetFloat(m.Water, "_UseVertexColor", 1f);
                SetFloat(m.Water, "_WetResponse", 1f);
            }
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

        private static Color WaterPixel(int x, int y, System.Random r)
        {
            // Light wave crests in rows, broken up a little.
            float n = 0.86f + (float)r.NextDouble() * 0.06f;
            int crest = (y + (x / 8) * 3) % 8;
            if (crest == 0 && r.NextDouble() < 0.7) n = 1.12f;
            else if (crest == 1) n *= 0.94f;
            return new Color(n, n, n);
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
