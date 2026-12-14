using System;
using System.Collections.Generic;
using UnityEngine;

namespace GTR.Race
{
    /// <summary>Tracks the menu can load. Written by GTR > Build Main Menu. Lives at Resources/TrackCatalog.</summary>
    [CreateAssetMenu(menuName = "GTR/Track Catalog", fileName = "TrackCatalog")]
    public class TrackCatalog : ScriptableObject
    {
        public const string ResourcePath = "TrackCatalog";

        [Serializable]
        public class Entry
        {
            public string displayName;
            [Tooltip("Scene name as listed in Build Profiles.")]
            public string sceneName;
            public float lengthKm;
            [Tooltip("Track map for the menu: the centreline seen from above, scaled into 0..1, starting at the start line.")]
            public Vector2[] outline;
        }

        [SerializeField] private List<Entry> tracks = new List<Entry>();

        public IReadOnlyList<Entry> Tracks => tracks;
        public void SetTracks(List<Entry> list) => tracks = list;

        public static TrackCatalog Load() => Resources.Load<TrackCatalog>(ResourcePath);
    }
}
