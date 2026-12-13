using UnityEngine;

namespace GTR.Vehicles
{
    /// <summary>
    /// A soft dark patch under the car, laid on whatever is below it. Period-correct stand-in
    /// for real shadows, and it stops cars looking like they float.
    /// </summary>
    public class BlobShadow : MonoBehaviour
    {
        [SerializeField] private float maxHeight = 3f;
        [SerializeField] private float lift = 0.03f;

        private Transform _car;
        private Rigidbody _body;
        private Renderer _renderer;
        private readonly RaycastHit[] _hits = new RaycastHit[6];

        private void Awake()
        {
            _car = transform.parent;
            _body = _car != null ? _car.GetComponent<Rigidbody>() : null;
            _renderer = GetComponent<Renderer>();
        }

        private void LateUpdate()
        {
            if (_car == null) return;
            Vector3 origin = _car.position + Vector3.up * 1f;
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, _hits, maxHeight + 1f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            RaycastHit ground = default;
            for (int i = 0; i < count; i++)
            {
                if (_body != null && _hits[i].rigidbody == _body) continue;
                if (_hits[i].distance < best) { best = _hits[i].distance; ground = _hits[i]; }
            }

            bool found = best < float.MaxValue;
            _renderer.enabled = found;
            if (!found) return;

            Vector3 forward = Vector3.ProjectOnPlane(_car.forward, ground.normal).normalized;
            transform.SetPositionAndRotation(ground.point + ground.normal * lift,
                Quaternion.LookRotation(-ground.normal, forward));
        }
    }
}
