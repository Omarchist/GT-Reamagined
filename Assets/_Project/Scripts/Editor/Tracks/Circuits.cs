using System.Collections.Generic;

namespace GTR.EditorTools.Tracks
{
    /// <summary>Every venue the game ships, in menu order. Add a new circuit's spec here.</summary>
    internal static class Circuits
    {
        public static List<CircuitSpec> All() => new List<CircuitSpec>
        {
            CopperleafHills.Create(),
            SaltwindBay.Create(),
            RedMesaSpeedway.Create(),
        };

        /// <summary>Builds every layout of every venue.</summary>
        public static void BuildAll()
        {
            foreach (CircuitSpec spec in All()) CircuitBuilder.BuildLayouts(spec, null);
        }
    }
}
