using UnityEngine;

namespace GTR.Tracks
{
    /// <summary>
    /// Slowly drifts the texture of a track's sea (built by CircuitBuilder), so the waves move.
    /// Uses its own copy of the material and stops with the game clock in a live replay.
    /// </summary>
    [RequireComponent(typeof(Renderer))]
    public class WaterSurface : MonoBehaviour
    {
        [SerializeField] private Vector2 drift = new Vector2(0.012f, 0.02f);
        [SerializeField] private float swell = 0.015f;

        private Material _material;
        private Vector2 _baseOffset;

        private void Start()
        {
            var r = GetComponent<Renderer>();
            if (r == null || r.sharedMaterial == null) { enabled = false; return; }
            _material = r.material; // instance, so the asset isn't touched
            _baseOffset = _material.mainTextureOffset;
        }

        private void Update()
        {
            if (_material == null) return;
            float t = Time.time;
            Vector2 offset = _baseOffset + drift * t + new Vector2(Mathf.Sin(t * 0.7f), Mathf.Cos(t * 0.53f)) * swell;
            _material.mainTextureOffset = new Vector2(Mathf.Repeat(offset.x, 1f), Mathf.Repeat(offset.y, 1f));
        }

        private void OnDestroy()
        {
            if (_material != null) Destroy(_material);
        }
    }
}
