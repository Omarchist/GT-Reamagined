using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace GTR.EditorTools.Tracks
{
    /// <summary>
    /// Saltwind Bay: a summer seaside circuit. A flat-out run along the promenade, a loop round the
    /// lighthouse headland above the cliffs, a climb to the hilltop hairpin, the clifftop road through
    /// the Gull Rock tunnel and a twisting descent through the old town back to the harbour. Original design.
    ///
    /// Layouts (both run anticlockwise):
    ///   GP       2.7 km  the whole venue: promenade, headland, hilltop hairpin, clifftop, old town.
    ///   Harbour  1.9 km  promenade and Fisherman's Lane, back along Chapel Road above the town.
    ///
    /// Menu: GTR > Tracks > Saltwind Bay.
    /// </summary>
    internal static class SaltwindBay
    {
        private const string Menu = "GTR/Tracks/Saltwind Bay/";

        [MenuItem(Menu + "Build All Layouts", priority = 20)]
        public static void BuildAll() => CircuitBuilder.BuildLayouts(Create(), null);

        [MenuItem(Menu + "GP", priority = 40)]
        public static void BuildGP() => CircuitBuilder.BuildLayouts(Create(), "GP");

        [MenuItem(Menu + "Harbour", priority = 41)]
        public static void BuildHarbour() => CircuitBuilder.BuildLayouts(Create(), "Harbour");

        private static Vector3 P(float east, float north, float height) => new Vector3(east, height, north);

        public static CircuitSpec Create()
        {
            var spec = new CircuitSpec
            {
                TrackName = "Saltwind Bay",
                AssetKey = "SaltwindBay",
                PlanScale = 1.25f,
                Seed = 2207,
                // Phase 9: a higher headland and cliff road (the promenade stays just above the sea).
                HeightScale = 1.6f,
            };

            // ---------------- sections of the venue ----------------
            // The promenade, eastbound along the beach.
            var promenade = new[] { P(-300, -60, 3.0f), P(-180, -64, 3.0f), P(-60, -62, 3.2f), P(60, -60, 3.5f), P(150, -60, 4.0f) };

            // Round the lighthouse headland, high above the water, then up the east side.
            var headland = new[]
            {
                P(215, -66, 4.8f), P(258, -88, 6.5f), P(284, -126, 9.0f), P(304, -168, 11.5f), P(336, -196, 13.5f),
                P(376, -194, 14.5f), P(402, -164, 15.0f), P(410, -120, 15.0f), P(398, -74, 15.5f),
            };
            var eastClimb = new[] { P(378, -30, 16.5f), P(362, 16, 18.5f) };

            // Up to the hilltop hairpin and back west along the clifftop, through Gull Rock.
            var hilltop = new[]
            {
                P(352, 40, 19.0f), P(368, 70, 21.0f), P(384, 118, 23.5f), P(372, 166, 26.0f), P(342, 196, 27.5f),
                P(302, 200, 28.0f), P(268, 184, 27.5f),
            };
            var clifftop = new[] { P(232, 196, 27.0f), P(186, 214, 26.0f), P(130, 212, 25.0f), P(70, 224, 24.0f), P(10, 220, 22.5f) };

            // Down through the old town to the harbour hairpin.
            var oldTown = new[] { P(-46, 206, 20.5f), P(-94, 186, 18.0f), P(-126, 152, 15.0f) };
            var townSquare = new[] { P(-160, 128, 13.0f), P(-208, 116, 11.0f) };
            var chicane = new[] { P(-248, 94, 9.0f), P(-262, 62, 7.5f) };
            var harbour = new[] { P(-300, 40, 6.2f), P(-342, 30, 5.2f), P(-382, 8, 4.3f), P(-396, -26, 3.6f), P(-372, -56, 3.1f) };

            // Harbour layout: Fisherman's Lane up from the promenade, Chapel Road west above the town.
            var lane = new[] { P(214, -52, 4.8f), P(258, -26, 7.0f), P(280, 16, 10.0f) };
            var chapelRoad = new[]
            {
                P(262, 62, 13.5f), P(196, 90, 13.5f), P(110, 90, 12.5f), P(36, 100, 11.8f),
                P(-40, 108, 12.0f), P(-108, 120, 12.6f),
            };

            // ---------------- layouts ----------------
            spec.Layouts.Add(new LayoutSpec
            {
                Name = "GP",
                Points = Join(promenade, headland, eastClimb, hilltop, clifftop, oldTown, townSquare, chicane, harbour),
                StartLine = new Vector2(-140, -63),
            });
            spec.Layouts.Add(new LayoutSpec
            {
                Name = "Harbour",
                Points = Join(promenade, lane, chapelRoad, townSquare, chicane, harbour),
                StartLine = new Vector2(-140, -63),
            });

            // ---------------- coast and terrain ----------------
            spec.Sea = new SeaSpec
            {
                Level = 0f,
                // (east, north, beach width): a long beach in front of the town, cliffs round the headland.
                Shore = new[]
                {
                    new Vector3(-900, -95, 16), new Vector3(150, -95, 18), new Vector3(205, -112, 5), new Vector3(250, -160, 2),
                    new Vector3(300, -222, 2), new Vector3(360, -240, 2), new Vector3(420, -232, 2), new Vector3(460, -185, 2),
                    new Vector3(480, -120, 3), new Vector3(520, -100, 10), new Vector3(900, -100, 14),
                },
            };
            spec.Tunnels.Add(new TunnelSpec { Entry = new Vector2(150, 212), Exit = new Vector2(44, 222) });
            spec.Hills.Add(new HillSpec { Centre = new Vector2(96, 238), Height = 14f, Radius = 46f });   // Gull Rock
            spec.Hills.Add(new HillSpec { Centre = new Vector2(20, 360), Height = 30f, Radius = 150f });  // hills behind the town
            spec.Hills.Add(new HillSpec { Centre = new Vector2(420, 260), Height = 18f, Radius = 90f });  // above the hairpin

            // ---------------- what grows ----------------
            spec.Scenery = new SceneryMix
            {
                Deciduous = 0.30f, Evergreen = 0.14f, UmbrellaPine = 0.32f, Palm = 0.24f,
                WoodsStart = 0.36f, WoodsFull = 0.72f,
            };
            spec.Colors = new Palette
            {
                Sky = new Color(0.60f, 0.76f, 0.92f),
                Fog = new Color(0.76f, 0.85f, 0.92f),
                SunColor = new Color(1.00f, 0.95f, 0.84f),
                SunEuler = new Vector3(48f, 15f, 0f),
                AmbientSky = new Color(0.62f, 0.70f, 0.82f),
                AmbientEquator = new Color(0.60f, 0.58f, 0.52f),
                AmbientGround = new Color(0.30f, 0.27f, 0.22f),
                GrassMown = new Color(0.50f, 0.58f, 0.30f),
                GrassMeadow = new Color(0.72f, 0.68f, 0.42f),
                LeafLitter = new Color(0.78f, 0.68f, 0.48f),
                Foliage = new[]
                {
                    new Color(0.42f, 0.50f, 0.30f), // olive
                    new Color(0.34f, 0.46f, 0.24f),
                    new Color(0.50f, 0.56f, 0.34f),
                    new Color(0.30f, 0.42f, 0.22f),
                },
                Evergreen = new Color(0.16f, 0.30f, 0.18f), // cypress
                Trunk = new Color(0.36f, 0.28f, 0.20f),
                VergeA = new Color(0.46f, 0.54f, 0.28f),
                VergeB = new Color(0.58f, 0.60f, 0.34f),
                Sand = new Color(0.90f, 0.82f, 0.62f),
                PalmLeaf = new Color(0.30f, 0.52f, 0.22f),
                PineCrown = new Color(0.22f, 0.38f, 0.20f),
            };

            // ---------------- buildings ----------------
            var white = new Color(0.92f, 0.90f, 0.84f);
            var ochre = new Color(0.86f, 0.72f, 0.48f);
            var pink = new Color(0.90f, 0.74f, 0.68f);
            var terracotta = new Color(0.72f, 0.36f, 0.22f);
            var blue = new Color(0.24f, 0.42f, 0.62f);
            var stand = new Color(0.78f, 0.80f, 0.82f);
            var stone = new Color(0.66f, 0.64f, 0.58f);

            void House(string name, float x, float z, float w, float d, float h, float yaw, Color wall) =>
                spec.Buildings.Add(new BuildingSpec { Name = name, Kind = BuildingKind.House, Centre = new Vector2(x, z), Size = new Vector2(w, d), Height = h, Yaw = yaw, Wall = wall, Roof = terracotta });

            spec.Buildings.Add(new BuildingSpec { Name = "Pit Building", Kind = BuildingKind.Box, Centre = new Vector2(-200, -36), Size = new Vector2(120, 10), Height = 6f, Yaw = 0f, Wall = white, Roof = blue });
            spec.Buildings.Add(new BuildingSpec { Name = "Race Control", Kind = BuildingKind.Tower, Centre = new Vector2(-270, -30), Size = new Vector2(9, 9), Height = 15f, Yaw = 0f, Wall = white, Roof = blue });
            spec.Buildings.Add(new BuildingSpec { Name = "Promenade Grandstand", Kind = BuildingKind.Grandstand, Centre = new Vector2(10, -34), Size = new Vector2(110, 14), Height = 9f, Yaw = 0f, Wall = stand, Roof = blue });
            spec.Buildings.Add(new BuildingSpec { Name = "Hotel Miramar", Kind = BuildingKind.Box, Centre = new Vector2(110, -22), Size = new Vector2(46, 14), Height = 16f, Yaw = 0f, Wall = pink, Roof = terracotta });
            spec.Buildings.Add(new BuildingSpec { Name = "Beach Hotel", Kind = BuildingKind.Box, Centre = new Vector2(-90, -24), Size = new Vector2(36, 12), Height = 12f, Yaw = 0f, Wall = white, Roof = terracotta });
            spec.Buildings.Add(new BuildingSpec { Name = "Lighthouse", Kind = BuildingKind.Lighthouse, Centre = new Vector2(392, -218), Size = new Vector2(6, 6), Height = 17f, Yaw = 0f, Wall = white, Roof = new Color(0.78f, 0.16f, 0.12f) });
            spec.Buildings.Add(new BuildingSpec { Name = "Harbour Wall", Kind = BuildingKind.Box, Centre = new Vector2(-430, -150), Size = new Vector2(150, 8), Height = 4f, Yaw = 12f, Wall = stone, Roof = stone });
            spec.Buildings.Add(new BuildingSpec { Name = "Harbour Mole", Kind = BuildingKind.Box, Centre = new Vector2(-500, -112), Size = new Vector2(8, 70), Height = 4f, Yaw = 0f, Wall = stone, Roof = stone });
            spec.Buildings.Add(new BuildingSpec { Name = "Chapel", Kind = BuildingKind.Tower, Centre = new Vector2(60, 140), Size = new Vector2(8, 8), Height = 14f, Yaw = 8f, Wall = white, Roof = terracotta });

            // Old town and the harbour front.
            House("Town House 1", -200, 160, 14, 10, 7f, 20f, white);
            House("Town House 2", -232, 140, 12, 10, 8f, 25f, ochre);
            House("Town House 3", -180, 192, 14, 9, 6f, 10f, pink);
            House("Town House 4", -260, 170, 12, 10, 7f, -10f, white);
            House("Town House 5", -300, 110, 14, 10, 6f, 30f, ochre);
            House("Town House 6", -330, 80, 12, 10, 6f, 15f, white);
            House("Town Hall", -150, 80, 20, 14, 9f, 0f, ochre);
            House("Harbour Cafe", -430, 0, 14, 10, 5f, 70f, white);
            House("Net Store", -440, 40, 18, 10, 6f, 80f, pink);
            House("Harbour Master", -380, 70, 12, 10, 7f, 10f, white);

            // Villas on the hill.
            House("Villa Alta", 180, 150, 16, 12, 6f, 15f, white);
            House("Villa Rosa", 260, 120, 14, 12, 6f, -20f, pink);
            House("Villa Sole", -20, 280, 16, 12, 6f, 5f, ochre);
            House("Hill Farm", 200, 300, 14, 10, 5f, 30f, white);
            House("Cliff House", 240, 250, 12, 10, 6f, -10f, white);
            House("Headland Cottage", 340, -110, 10, 8, 5f, 25f, white);

            return spec;
        }

        private static Vector3[] Join(params Vector3[][] parts)
        {
            var list = new List<Vector3>();
            foreach (var part in parts) list.AddRange(part);
            return list.ToArray();
        }
    }
}
