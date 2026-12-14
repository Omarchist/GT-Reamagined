using System.Collections.Generic;
using UnityEngine;

namespace GTR.EditorTools.Tracks
{
    /// <summary>
    /// Everything the <see cref="CircuitBuilder"/> needs to know about one venue: its
    /// layouts, tunnels, extra hills, buildings and palette. Plan positions are written as
    /// (x = east, z = north) and scaled by <see cref="PlanScale"/>; heights are in metres.
    /// </summary>
    internal sealed class CircuitSpec
    {
        public string TrackName;
        public string AssetKey;          // used for folder and scene names
        public float PlanScale = 1f;
        /// <summary>Multiplies every control point height and hill height (more climb and drop).</summary>
        public float HeightScale = 1f;
        /// <summary>Rolling crests and dips laid over the road, in metres (0 = none). Fades out near the start lines.</summary>
        public float Undulation = 0f;
        public float UndulationWavelength = 420f;
        /// <summary>Samples (4 m each) either side used to smooth the road's height profile, so crests stay drivable at speed.</summary>
        public int HeightSmoothing = 6;
        public int Seed = 1;

        public readonly List<LayoutSpec> Layouts = new List<LayoutSpec>();
        public readonly List<TunnelSpec> Tunnels = new List<TunnelSpec>();
        public readonly List<HillSpec> Hills = new List<HillSpec>();
        public readonly List<BuildingSpec> Buildings = new List<BuildingSpec>();
        public readonly List<BankSpec> Banks = new List<BankSpec>();

        public Palette Colors = new Palette();
        public SceneryMix Scenery = new SceneryMix();
        /// <summary>Optional coastline: land north of it, sea south of it (null = inland venue).</summary>
        public SeaSpec Sea;

        public LayoutSpec FindLayout(string name) => Layouts.Find(l => l.Name == name);
    }

    internal sealed class LayoutSpec
    {
        public string Name;              // shown in menus and on TrackInfo, e.g. "GP"
        public Vector3[] Points;         // control points: x = east, y = height, z = north
        public Vector2 StartLine;        // plan position of the start/finish line
    }

    /// <summary>A tunnel on any layout whose centreline passes both points.</summary>
    internal struct TunnelSpec
    {
        public Vector2 Entry;
        public Vector2 Exit;
    }

    /// <summary>A smooth bump added to the natural terrain, or a flat-topped mesa with steep sides.</summary>
    internal struct HillSpec
    {
        public Vector2 Centre;
        public float Height;
        public float Radius;
        public bool Mesa;
    }

    /// <summary>
    /// Banking on the main road where it bends inside a ring round <see cref="Centre"/>: the outside of the
    /// bend is raised, up to <see cref="Degrees"/> where the bend's radius is the ring's middle radius,
    /// less in gentler parts. Plan units, like the rest of the spec.
    /// </summary>
    internal struct BankSpec
    {
        public Vector2 Centre;
        public float InnerRadius;
        public float OuterRadius;
        public float Degrees;
    }

    /// <summary>
    /// The coast: <see cref="Shore"/> runs west to east as (x = east, y = north, z = beach width) in plan
    /// units; south of it the ground drops into the sea at <see cref="Level"/> metres. Where the beach
    /// width is small the land ends in a cliff.
    /// </summary>
    internal sealed class SeaSpec
    {
        public float Level = 0f;
        public Vector3[] Shore;
        public Color Water = new Color(0.16f, 0.42f, 0.58f);
        public Color Shallows = new Color(0.32f, 0.62f, 0.66f);
    }

    /// <summary>What grows on the venue: the share of each kind of tree and how thick the woods are.</summary>
    internal sealed class SceneryMix
    {
        public float Deciduous = 0.82f;
        public float Evergreen = 0.18f;
        public float Palm;
        public float UmbrellaPine;
        public float Cactus;
        public float Bush;
        /// <summary>Forest noise below this grows nothing, above <see cref="WoodsFull"/> every spot is planted.</summary>
        public float WoodsStart = 0.30f;
        public float WoodsFull = 0.62f;
        /// <summary>Rocks scattered on the ground (0 = none).</summary>
        public float Rocks;
    }

    internal enum BuildingKind { Box, Grandstand, House, Tower, Lighthouse, WaterTower, Hangar }

    internal struct BuildingSpec
    {
        public string Name;
        public BuildingKind Kind;
        public Vector2 Centre;
        public Vector2 Size;             // x along the building, y deep
        public float Height;
        public float Yaw;                // degrees
        public Color Wall;
        public Color Roof;
    }

    internal sealed class Palette
    {
        public Color Sky = new Color(0.74f, 0.76f, 0.79f);
        public Color Fog = new Color(0.79f, 0.74f, 0.67f);
        public Color SunColor = new Color(1.00f, 0.86f, 0.68f);
        public Vector3 SunEuler = new Vector3(30f, 45f, 0f);
        public Color AmbientSky = new Color(0.60f, 0.61f, 0.68f);
        public Color AmbientEquator = new Color(0.55f, 0.48f, 0.42f);
        public Color AmbientGround = new Color(0.28f, 0.22f, 0.18f);

        public Color GrassMown = new Color(0.52f, 0.60f, 0.30f);
        public Color GrassMeadow = new Color(0.72f, 0.63f, 0.33f);
        public Color LeafLitter = new Color(0.80f, 0.46f, 0.20f);

        public Color[] Foliage =
        {
            new Color(0.80f, 0.20f, 0.08f), // maple red
            new Color(0.93f, 0.45f, 0.10f), // orange
            new Color(0.95f, 0.64f, 0.16f), // amber
            new Color(0.92f, 0.80f, 0.26f), // yellow
            new Color(0.62f, 0.26f, 0.10f), // rust
        };
        public Color Evergreen = new Color(0.17f, 0.32f, 0.20f);
        public Color Trunk = new Color(0.30f, 0.22f, 0.16f);

        // Verge texture (two greens for grass, two sands for a desert) and the newer scenery.
        public Color VergeA = new Color(0.38f, 0.50f, 0.22f);
        public Color VergeB = new Color(0.50f, 0.58f, 0.27f);
        public Color Sand = new Color(0.86f, 0.78f, 0.58f);
        public Color PalmLeaf = new Color(0.26f, 0.48f, 0.20f);
        public Color PineCrown = new Color(0.20f, 0.36f, 0.20f);
        public Color Cactus = new Color(0.30f, 0.46f, 0.26f);
        public Color Bush = new Color(0.46f, 0.48f, 0.28f);
        public Color Rock = new Color(0.62f, 0.38f, 0.26f);
    }
}
