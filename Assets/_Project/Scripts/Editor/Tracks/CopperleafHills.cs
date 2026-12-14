using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace GTR.EditorTools.Tracks
{
    /// <summary>
    /// Copperleaf Hills: a short, technical circuit in wooded autumn hills, with a tunnel
    /// through a ridge, a climbing hairpin and a downhill run of esses. Original design.
    ///
    /// Layouts (all run anticlockwise):
    ///   Original  2.4 km  the classic loop: main straight, Maple climb, tunnel, Lantern hairpin,
    ///                     north esses, the short Orchard bypass and the western descent.
    ///   GP        2.6 km  the full venue, adding the Summit loop and its hilltop hairpin.
    ///   East      1.5 km  east half: tunnel and hairpin, back down the Link road chicane.
    ///   West      1.85 km west half: up the Link road, Summit loop and the western descent.
    ///
    /// Menu: GTR > Tracks > Copperleaf Hills.
    /// </summary>
    internal static class CopperleafHills
    {
        private const string Menu = "GTR/Tracks/Copperleaf Hills/";

        [MenuItem(Menu + "Build All Layouts", priority = 20)]
        public static void BuildAll() => CircuitBuilder.BuildLayouts(Create(), null);

        [MenuItem(Menu + "GP", priority = 40)]
        public static void BuildGP() => CircuitBuilder.BuildLayouts(Create(), "GP");

        [MenuItem(Menu + "Original", priority = 41)]
        public static void BuildOriginal() => CircuitBuilder.BuildLayouts(Create(), "Original");

        [MenuItem(Menu + "East", priority = 42)]
        public static void BuildEast() => CircuitBuilder.BuildLayouts(Create(), "East");

        [MenuItem(Menu + "West", priority = 43)]
        public static void BuildWest() => CircuitBuilder.BuildLayouts(Create(), "West");

        // Plan coordinates below are (east, north) with height third, before PlanScale.
        private static Vector3 P(float east, float north, float height) => new Vector3(east, height, north);

        public static CircuitSpec Create()
        {
            var spec = new CircuitSpec
            {
                TrackName = "Copperleaf Hills",
                AssetKey = "CopperleafHills",
                PlanScale = 1.25f,
                Seed = 1031,
                // Phase 9: steeper valley and ridge, plus rolling crests and dips between the plan points.
                HeightScale = 1.6f,
                Undulation = 2.5f,
            };

            // ---------------- sections of the venue ----------------
            // Main straight, eastbound along the valley floor.
            var mainWest = new[] { P(-230, 0, 0.0f), P(-120, 0, 0.2f) };
            var mainMid = new[] { P(-20, 0, 0.5f), P(60, 0, 0.8f) };
            var mainEast = new[] { P(150, 0, 1.5f) };

            // Maple (long climbing left), the ridge tunnel, Lantern hairpin, north esses.
            var east = new[]
            {
                P(225, 6, 2.5f), P(268, 34, 4.5f), P(285, 80, 7.5f), P(286, 130, 11f),
                P(280, 180, 13.5f), P(268, 230, 15.5f), P(262, 275, 17f),
                P(267, 318, 18.5f), P(256, 350, 19.5f), P(236, 361, 19.8f), P(216, 348, 19.2f),
                P(184, 334, 18f), P(148, 322, 16f), P(112, 328, 14f), P(78, 346, 12.5f), P(45, 336, 10.5f),
            };
            var northMid = new[] { P(10, 318, 9f) };
            var northWest = new[] { P(-40, 312, 8f), P(-100, 316, 7f), P(-150, 322, 6.5f) };

            // Summit loop (GP and West): climbs to a hilltop hairpin and drops back down.
            var summit = new[]
            {
                P(-180, 345, 8.5f), P(-196, 390, 12.5f), P(-212, 432, 17f), P(-232, 458, 19.5f), P(-260, 462, 21f),
                P(-278, 440, 21f), P(-284, 405, 19f), P(-300, 368, 17f), P(-326, 336, 15f), P(-346, 300, 13.5f),
            };
            // Orchard bypass (Original): skips the Summit loop.
            var orchard = new[] { P(-200, 312, 7f), P(-250, 302, 9f), P(-305, 288, 11.5f) };

            // Western descent with esses and the final long left onto the straight.
            var west = new[]
            {
                P(-360, 258, 12f), P(-368, 222, 10f), P(-360, 178, 8f), P(-336, 146, 6.5f), P(-338, 108, 5f),
                P(-360, 74, 3.5f), P(-366, 38, 2f), P(-350, 10, 1f), P(-316, -4, 0.3f), P(-276, -2, 0f),
            };

            // Link road through the middle of the valley, stored southbound, with a chicane.
            var link = new[]
            {
                P(-8, 290, 8f), P(-20, 250, 7f), P(-22, 205, 6f), P(4, 172, 4.8f), P(-4, 136, 4f),
                P(-26, 108, 3.2f), P(-24, 70, 2.2f), P(-14, 36, 1f),
            };

            // ---------------- layouts ----------------
            spec.Layouts.Add(new LayoutSpec
            {
                Name = "Original",
                Points = Join(mainWest, mainMid, mainEast, east, northMid, northWest, orchard, west),
                StartLine = new Vector2(20, 0),
            });
            spec.Layouts.Add(new LayoutSpec
            {
                Name = "GP",
                Points = Join(mainWest, mainMid, mainEast, east, northMid, northWest, summit, west),
                StartLine = new Vector2(20, 0),
            });
            spec.Layouts.Add(new LayoutSpec
            {
                Name = "East",
                Points = Join(new[] { P(40, 2, 0.7f) }, mainEast, east, new[] { P(20, 322, 9.4f) }, link),
                StartLine = new Vector2(110, 0),
            });
            spec.Layouts.Add(new LayoutSpec
            {
                Name = "West",
                Points = Join(mainWest, new[] { P(-60, 0, 0.35f), P(-28, 14, 0.6f) }, Reverse(link),
                    new[] { P(-26, 306, 8.6f) }, northWest, summit, west),
                StartLine = new Vector2(-150, 0),
            });

            // ---------------- terrain ----------------
            spec.Tunnels.Add(new TunnelSpec { Entry = new Vector2(284, 155), Exit = new Vector2(265, 252) });
            spec.Hills.Add(new HillSpec { Centre = new Vector2(276, 205), Height = 16f, Radius = 70f });   // the ridge
            spec.Hills.Add(new HillSpec { Centre = new Vector2(-250, 440), Height = 9f, Radius = 85f });   // summit
            spec.Hills.Add(new HillSpec { Centre = new Vector2(140, 170), Height = 8f, Radius = 60f });    // infield knoll
            spec.Hills.Add(new HillSpec { Centre = new Vector2(-180, 160), Height = 7f, Radius = 60f });   // west infield

            // ---------------- buildings ----------------
            var cream = new Color(0.86f, 0.82f, 0.72f);
            var slate = new Color(0.36f, 0.40f, 0.46f);
            var brick = new Color(0.62f, 0.32f, 0.24f);
            var timber = new Color(0.55f, 0.40f, 0.28f);
            var stand = new Color(0.70f, 0.72f, 0.74f);
            var green = new Color(0.22f, 0.38f, 0.28f);

            spec.Buildings.Add(new BuildingSpec { Name = "Pit Building", Kind = BuildingKind.Box, Centre = new Vector2(-50, -27), Size = new Vector2(140, 10), Height = 6f, Yaw = 0f, Wall = cream, Roof = slate });
            spec.Buildings.Add(new BuildingSpec { Name = "Race Control", Kind = BuildingKind.Tower, Centre = new Vector2(-136, -29), Size = new Vector2(9, 9), Height = 17f, Yaw = 0f, Wall = cream, Roof = brick });
            spec.Buildings.Add(new BuildingSpec { Name = "Main Grandstand", Kind = BuildingKind.Grandstand, Centre = new Vector2(115, 24), Size = new Vector2(90, 14), Height = 9f, Yaw = 0f, Wall = stand, Roof = green });
            spec.Buildings.Add(new BuildingSpec { Name = "Maple Grandstand", Kind = BuildingKind.Grandstand, Centre = new Vector2(302, -16), Size = new Vector2(50, 12), Height = 8f, Yaw = 135f, Wall = stand, Roof = brick });
            spec.Buildings.Add(new BuildingSpec { Name = "Lantern Grandstand", Kind = BuildingKind.Grandstand, Centre = new Vector2(238, 386), Size = new Vector2(40, 10), Height = 7f, Yaw = 0f, Wall = stand, Roof = green });
            spec.Buildings.Add(new BuildingSpec { Name = "Farmhouse", Kind = BuildingKind.House, Centre = new Vector2(60, 140), Size = new Vector2(14, 10), Height = 5f, Yaw = 20f, Wall = cream, Roof = brick });
            spec.Buildings.Add(new BuildingSpec { Name = "Orchard Barn", Kind = BuildingKind.House, Centre = new Vector2(-150, 185), Size = new Vector2(18, 11), Height = 6f, Yaw = -15f, Wall = brick, Roof = slate });
            spec.Buildings.Add(new BuildingSpec { Name = "Summit Lodge", Kind = BuildingKind.House, Centre = new Vector2(-80, 420), Size = new Vector2(16, 10), Height = 5f, Yaw = 10f, Wall = timber, Roof = green });
            spec.Buildings.Add(new BuildingSpec { Name = "Ridge Cottage", Kind = BuildingKind.House, Centre = new Vector2(180, 432), Size = new Vector2(12, 9), Height = 5f, Yaw = -30f, Wall = cream, Roof = slate });
            spec.Buildings.Add(new BuildingSpec { Name = "Valley Mill", Kind = BuildingKind.House, Centre = new Vector2(-425, 150), Size = new Vector2(15, 10), Height = 6f, Yaw = 75f, Wall = timber, Roof = brick });

            return spec;
        }

        private static Vector3[] Join(params Vector3[][] parts)
        {
            var list = new List<Vector3>();
            foreach (var part in parts) list.AddRange(part);
            return list.ToArray();
        }

        private static Vector3[] Reverse(Vector3[] points)
        {
            var copy = (Vector3[])points.Clone();
            System.Array.Reverse(copy);
            return copy;
        }
    }
}
