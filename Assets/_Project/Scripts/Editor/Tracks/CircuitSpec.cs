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
        public int Seed = 1;

        public readonly List<LayoutSpec> Layouts = new List<LayoutSpec>();
        public readonly List<TunnelSpec> Tunnels = new List<TunnelSpec>();
        public readonly List<HillSpec> Hills = new List<HillSpec>();
        public readonly List<BuildingSpec> Buildings = new List<BuildingSpec>();

        public Palette Colors = new Palette();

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

    /// <summary>A smooth bump added to the natural terrain.</summary>
    internal struct HillSpec
    {
        public Vector2 Centre;
        public float Height;
        public float Radius;
    }

    internal enum BuildingKind { Box, Grandstand, House, Tower }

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
    }
}
