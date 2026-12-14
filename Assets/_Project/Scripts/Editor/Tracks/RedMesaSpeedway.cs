using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace GTR.EditorTools.Tracks
{
    /// <summary>
    /// Red Mesa Speedway: a desert tri-oval under red rock mesas. Two long straights (the front one
    /// kinked into a tri-oval in front of the grandstands) and two banked bends, plus an infield road
    /// course of esses and hairpins. Original design.
    ///
    /// Layouts (both run anticlockwise):
    ///   Oval         2.6 km  flat out: banked at 14° in turns 1-2 and 3-4.
    ///   Road Course  2.9 km  the front straight and turn 1, then into the infield, back onto the
    ///                        oval for the banked turns 3-4.
    ///
    /// Menu: GTR > Tracks > Red Mesa Speedway.
    /// </summary>
    internal static class RedMesaSpeedway
    {
        private const string Menu = "GTR/Tracks/Red Mesa Speedway/";

        [MenuItem(Menu + "Build All Layouts", priority = 20)]
        public static void BuildAll() => CircuitBuilder.BuildLayouts(Create(), null);

        [MenuItem(Menu + "Oval", priority = 40)]
        public static void BuildOval() => CircuitBuilder.BuildLayouts(Create(), "Oval");

        [MenuItem(Menu + "Road Course", priority = 41)]
        public static void BuildRoadCourse() => CircuitBuilder.BuildLayouts(Create(), "Road Course");

        private static Vector3 P(float east, float north, float height) => new Vector3(east, height, north);

        public static CircuitSpec Create()
        {
            var spec = new CircuitSpec
            {
                TrackName = "Red Mesa Speedway",
                AssetKey = "RedMesaSpeedway",
                PlanScale = 1.2f,
                Seed = 3319,
            };

            const float h = 0.5f;
            // ---------------- sections of the venue ----------------
            // Front straight, eastbound, kinked towards the grandstands (the "tri" of the tri-oval).
            var front = new[] { P(-260, 0, h), P(-130, -14, h), P(0, -24, h), P(130, -14, h) };
            // Turn 1 into the start of turn 2, round a 210 m radius.
            var turn1 = new[] { P(260, 0, h), P(327, 13.3f, h), P(383.7f, 51.3f, h) };
            var turn2 = new[] { P(421.7f, 108, h), P(435, 175, h), P(421.7f, 242, h), P(383.7f, 298.7f, h), P(327, 336.7f, h), P(260, 350, h) };
            var back = new[] { P(130, 350, h), P(0, 350, h), P(-130, 350, h) };
            var turns34 = new[]
            {
                P(-260, 350, h), P(-327, 336.7f, h), P(-383.7f, 298.7f, h), P(-421.7f, 242, h), P(-435, 175, h),
                P(-421.7f, 108, h), P(-383.7f, 51.3f, h), P(-327, 13.3f, h),
            };

            // Road course: off the banking at the exit of turn 1, round the infield, onto the back straight.
            // It climbs over the infield crest (13 m) and drops back to the oval; the oval itself stays flat so the banking reads true.
            var infield = new[]
            {
                P(418.6f, 101, h), P(408, 162, 1.5f), P(372, 196, 3.5f), P(326, 190, 5.5f), P(300, 172, 7.5f),
                P(240, 128, 9.5f), P(170, 112, 11f), P(118, 140, 12.5f), P(112, 196, 13f), P(80, 246, 11.5f),
                P(24, 250, 9f), P(-24, 214, 7f), P(-70, 172, 5.5f), P(-128, 166, 4.5f), P(-172, 200, 4f),
                P(-160, 252, 3f), P(-112, 292, 2f), P(-128, 334, 1f), P(-200, 352, h),
            };

            // ---------------- layouts ----------------
            spec.Layouts.Add(new LayoutSpec
            {
                Name = "Oval",
                Points = Join(front, turn1, turn2, back, turns34),
                StartLine = new Vector2(-40, -23),
            });
            spec.Layouts.Add(new LayoutSpec
            {
                Name = "Road Course",
                Points = Join(front, turn1, infield, turns34),
                StartLine = new Vector2(-40, -23),
            });

            // Banking in both ends of the oval (the infield hairpins inside the rings stay flat).
            spec.Banks.Add(new BankSpec { Centre = new Vector2(260, 175), InnerRadius = 152f, OuterRadius = 205f, Degrees = 14f });
            spec.Banks.Add(new BankSpec { Centre = new Vector2(-260, 175), InnerRadius = 152f, OuterRadius = 205f, Degrees = 14f });

            // ---------------- terrain ----------------
            spec.Hills.Add(new HillSpec { Centre = new Vector2(-560, 470), Height = 42f, Radius = 95f, Mesa = true });
            spec.Hills.Add(new HillSpec { Centre = new Vector2(520, 500), Height = 34f, Radius = 80f, Mesa = true });
            spec.Hills.Add(new HillSpec { Centre = new Vector2(610, -170), Height = 38f, Radius = 90f, Mesa = true });
            spec.Hills.Add(new HillSpec { Centre = new Vector2(-610, -160), Height = 28f, Radius = 70f, Mesa = true });
            spec.Hills.Add(new HillSpec { Centre = new Vector2(60, 540), Height = 24f, Radius = 60f, Mesa = true });
            spec.Hills.Add(new HillSpec { Centre = new Vector2(80, 180), Height = 10f, Radius = 130f });   // infield crest under the road course

            // ---------------- what grows ----------------
            spec.Scenery = new SceneryMix
            {
                Deciduous = 0f, Evergreen = 0f, Cactus = 0.4f, Bush = 0.6f,
                WoodsStart = 0.30f, WoodsFull = 1.6f, Rocks = 0.08f,
            };
            spec.Colors = new Palette
            {
                Sky = new Color(0.64f, 0.78f, 0.92f),
                Fog = new Color(0.88f, 0.80f, 0.68f),
                SunColor = new Color(1.00f, 0.90f, 0.72f),
                SunEuler = new Vector3(44f, -60f, 0f),
                AmbientSky = new Color(0.66f, 0.68f, 0.78f),
                AmbientEquator = new Color(0.66f, 0.54f, 0.44f),
                AmbientGround = new Color(0.36f, 0.24f, 0.18f),
                GrassMown = new Color(0.80f, 0.60f, 0.42f),   // packed red dirt
                GrassMeadow = new Color(0.88f, 0.72f, 0.50f), // sand
                LeafLitter = new Color(0.70f, 0.42f, 0.28f),  // red dust
                Trunk = new Color(0.40f, 0.32f, 0.22f),
                VergeA = new Color(0.80f, 0.64f, 0.44f),
                VergeB = new Color(0.88f, 0.72f, 0.52f),
                Sand = new Color(0.90f, 0.76f, 0.54f),
                Cactus = new Color(0.32f, 0.48f, 0.28f),
                Bush = new Color(0.56f, 0.54f, 0.34f),
                Rock = new Color(0.66f, 0.36f, 0.24f),
            };

            // ---------------- buildings ----------------
            var stand = new Color(0.82f, 0.82f, 0.80f);
            var red = new Color(0.70f, 0.20f, 0.14f);
            var teal = new Color(0.20f, 0.50f, 0.52f);
            var adobe = new Color(0.86f, 0.70f, 0.52f);
            var steel = new Color(0.70f, 0.72f, 0.74f);

            spec.Buildings.Add(new BuildingSpec { Name = "Main Grandstand", Kind = BuildingKind.Grandstand, Centre = new Vector2(0, -66), Size = new Vector2(260, 26), Height = 16f, Yaw = 180f, Wall = stand, Roof = red });
            spec.Buildings.Add(new BuildingSpec { Name = "Turn 1 Grandstand", Kind = BuildingKind.Grandstand, Centre = new Vector2(210, -50), Size = new Vector2(90, 18), Height = 11f, Yaw = 172f, Wall = stand, Roof = teal });
            spec.Buildings.Add(new BuildingSpec { Name = "Turn 4 Grandstand", Kind = BuildingKind.Grandstand, Centre = new Vector2(-210, -50), Size = new Vector2(90, 18), Height = 11f, Yaw = 188f, Wall = stand, Roof = teal });
            spec.Buildings.Add(new BuildingSpec { Name = "Pit Building", Kind = BuildingKind.Box, Centre = new Vector2(-60, 34), Size = new Vector2(200, 12), Height = 6f, Yaw = 0f, Wall = adobe, Roof = red });
            spec.Buildings.Add(new BuildingSpec { Name = "Race Control", Kind = BuildingKind.Tower, Centre = new Vector2(80, 36), Size = new Vector2(10, 10), Height = 18f, Yaw = 0f, Wall = adobe, Roof = teal });
            spec.Buildings.Add(new BuildingSpec { Name = "Water Tower", Kind = BuildingKind.WaterTower, Centre = new Vector2(-330, -110), Size = new Vector2(10, 10), Height = 22f, Yaw = 0f, Wall = steel, Roof = red });
            spec.Buildings.Add(new BuildingSpec { Name = "Hangar", Kind = BuildingKind.Hangar, Centre = new Vector2(360, -110), Size = new Vector2(44, 26), Height = 12f, Yaw = 10f, Wall = steel, Roof = new Color(0.55f, 0.56f, 0.58f) });
            spec.Buildings.Add(new BuildingSpec { Name = "Mesa Motel", Kind = BuildingKind.Box, Centre = new Vector2(-430, -150), Size = new Vector2(60, 12), Height = 5f, Yaw = 20f, Wall = adobe, Roof = teal });
            spec.Buildings.Add(new BuildingSpec { Name = "Diner", Kind = BuildingKind.House, Centre = new Vector2(-470, -60), Size = new Vector2(18, 10), Height = 4f, Yaw = 80f, Wall = new Color(0.90f, 0.88f, 0.80f), Roof = red });
            spec.Buildings.Add(new BuildingSpec { Name = "Infield Garages", Kind = BuildingKind.Hangar, Centre = new Vector2(-10, 110), Size = new Vector2(60, 20), Height = 8f, Yaw = 0f, Wall = adobe, Roof = red });
            spec.Buildings.Add(new BuildingSpec { Name = "Ranch House", Kind = BuildingKind.House, Centre = new Vector2(560, 260), Size = new Vector2(18, 12), Height = 5f, Yaw = -15f, Wall = adobe, Roof = red });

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
