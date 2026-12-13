using UnityEngine;

namespace GTR.Vehicles
{
    /// <summary>
    /// Optional grip override for a collider. Without one, grip is guessed from the object name:
    /// "Ground"/"Grass" is slippery, "Verge" a little less, everything else is tarmac.
    /// </summary>
    public class Surface : MonoBehaviour
    {
        [Range(0.1f, 1.2f)] public float grip = 1f;

        public static float GripOf(Collider collider)
        {
            if (collider == null) return 1f;
            if (collider.TryGetComponent(out Surface surface)) return surface.grip;
            string n = collider.gameObject.name;
            if (n.Contains("Ground") || n.Contains("Grass")) return 0.6f;
            if (n.Contains("Verge")) return 0.8f;
            return 1f;
        }
    }
}
