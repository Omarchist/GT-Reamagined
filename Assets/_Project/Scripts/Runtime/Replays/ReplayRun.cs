namespace GTR.Replays
{
    /// <summary>
    /// Carries a saved replay picked in the menu into the track scene (the race session plays it
    /// instead of a drive), and brings the menu back to the replays list afterwards.
    /// </summary>
    public static class ReplayRun
    {
        /// <summary>The replay to play when the track scene loads (cleared once it starts).</summary>
        public static ReplayData Pending { get; set; }

        /// <summary>Set while a saved replay plays, so the menu opens on the replays list.</summary>
        public static bool ReturnToList { get; set; }

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Pending = null;
            ReturnToList = false;
        }
    }
}
