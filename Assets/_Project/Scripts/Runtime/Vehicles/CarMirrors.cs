using GTR.Race;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace GTR.Vehicles
{
    /// <summary>
    /// Working mirrors for the car someone is sitting in: one small camera above the cabin looks
    /// back over the tail into a low-resolution texture, and the rear-view mirror and both door
    /// mirrors each show their own part of it, flipped like a mirror. Late-90s cheap, so one render
    /// at a handful of pixels feeds all three. Created by <see cref="CarCockpit"/> while the
    /// interior is shown, if <see cref="GameSession.Mirrors"/> is on.
    /// </summary>
    public class CarMirrors : MonoBehaviour
    {
        private const int Width = 192;
        private const int Height = 48;
        private const float VerticalFov = 24f;     // degrees; the texture is 4:1, so about 81° across
        private const float PitchDown = 2f;
        private const float FarClip = 350f;
        private const float DoorYaw = 21f;          // door mirrors look this far out from straight back
        private const float DoorHalfWidth = 14f;    // and see this many degrees either side of that
        private const float RearHalfWidth = 15f;

        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionId = Shader.PropertyToID("_Emission");
        private static readonly int GlowMapId = Shader.PropertyToID("_GlowMap");
        private static readonly int AffineId = Shader.PropertyToID("_AffineStrength");
        private static readonly int WetId = Shader.PropertyToID("_WetResponse");

        private CarCockpit _cockpit;
        private Camera _camera;
        private RenderTexture _texture;
        private Material _material;
        private Mesh _mesh;
        private GameObject _glass;

        /// <summary>Live mirrors in the in-car view (Options).</summary>
        public static bool Enabled => GameSession.Mirrors;

        public RenderTexture Texture => _texture;
        public Camera MirrorCamera => _camera;

        public static CarMirrors Create(CarCockpit cockpit)
        {
            var go = new GameObject("Mirrors");
            go.layer = cockpit.gameObject.layer;
            go.transform.SetParent(cockpit.transform, false);
            var mirrors = go.AddComponent<CarMirrors>();
            mirrors.Build(cockpit);
            return mirrors;
        }

        public void SetActive(bool on)
        {
            if (_camera != null) _camera.enabled = on;
            if (_glass != null) _glass.SetActive(on);
        }

        private void Build(CarCockpit cockpit)
        {
            _cockpit = cockpit;
            CockpitData data = cockpit.Data;

            _texture = new RenderTexture(Width, Height, 16)
            {
                name = "GTR Mirrors",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                useMipMap = false,
                antiAliasing = 1,
            };
            _texture.Create();

            // The camera sits over the middle of the cabin at eye height and sees nothing nearer
            // than the car's tail, so the car itself (and its interior) stays out of the picture.
            float tail = TailZ(cockpit.transform);
            Vector3 eye = data.eye;
            var cameraObject = new GameObject("Mirror Camera");
            cameraObject.transform.SetParent(transform, false);
            cameraObject.transform.localPosition = new Vector3(0f, eye.y + 0.05f, eye.z);
            cameraObject.transform.localRotation = Quaternion.Euler(PitchDown, 180f, 0f);
            _camera = cameraObject.AddComponent<Camera>();
            _camera.targetTexture = _texture;
            _camera.fieldOfView = VerticalFov;
            _camera.nearClipPlane = Mathf.Max(0.3f, eye.z - tail + 0.25f);
            _camera.farClipPlane = FarClip;
            _camera.depth = -10f;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.allowHDR = false;
            _camera.allowMSAA = false;
            _camera.cullingMask = ~(1 << 5); // not the UI layer
            UniversalAdditionalCameraData extra = _camera.GetUniversalAdditionalCameraData();
            extra.renderShadows = false;
            extra.renderPostProcessing = false;
            extra.antialiasing = AntialiasingMode.None;
            extra.requiresDepthOption = CameraOverrideOption.Off;
            extra.requiresColorOption = CameraOverrideOption.Off;

            _material = MakeMaterial(cockpit);
            _mesh = BuildGlass(data);
            if (_mesh != null)
            {
                _glass = new GameObject("Mirror Glass");
                _glass.layer = gameObject.layer;
                _glass.transform.SetParent(transform, false);
                _glass.AddComponent<MeshFilter>().sharedMesh = _mesh;
                var renderer = _glass.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = _material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
        }

        private void LateUpdate()
        {
            if (_camera == null || !_camera.enabled) return;
            // Same sky and clear as the game camera (it changes with the time of day).
            Camera main = Camera.main;
            if (main != null && main != _camera)
            {
                _camera.clearFlags = main.clearFlags;
                _camera.backgroundColor = main.backgroundColor;
            }
        }

        /// <summary>The rear end of the car's body, in the cockpit's space (from its meshes).</summary>
        private static float TailZ(Transform root)
        {
            float tail = -2.2f;
            bool any = false;
            foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null || filter.GetComponent<CarMirrors>() != null) continue;
                Bounds b = filter.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = new Vector3(
                        (i & 1) == 0 ? b.min.x : b.max.x,
                        (i & 2) == 0 ? b.min.y : b.max.y,
                        (i & 4) == 0 ? b.min.z : b.max.z);
                    Vector3 local = root.InverseTransformPoint(filter.transform.TransformPoint(corner));
                    if (!any || local.z < tail) tail = local.z;
                    any = true;
                }
            }
            return tail;
        }

        private Material MakeMaterial(CarCockpit cockpit)
        {
            // A copy of the interior's Retro Lit material, fully self-lit, showing the mirror texture.
            Material source = null;
            foreach (Renderer r in cockpit.GetComponentsInChildren<Renderer>(true))
            {
                if (r.sharedMaterial != null && r.sharedMaterial.HasProperty(EmissionId)) { source = r.sharedMaterial; break; }
            }
            Material m = source != null ? new Material(source) : new Material(Shader.Find("GTR/Retro Lit"));
            m.name = "GTR Mirror Glass (runtime)";
            m.mainTextureScale = Vector2.one;
            m.mainTextureOffset = Vector2.zero;
            if (m.HasProperty(BaseMapId)) m.SetTexture(BaseMapId, _texture);
            if (m.HasProperty(GlowMapId)) m.SetTexture(GlowMapId, Texture2D.blackTexture);
            if (m.HasProperty(BaseColorId)) m.SetColor(BaseColorId, new Color(0.86f, 0.89f, 0.92f));
            if (m.HasProperty(EmissionId)) m.SetFloat(EmissionId, 1f);
            if (m.HasProperty(AffineId)) m.SetFloat(AffineId, 0f);
            if (m.HasProperty(WetId)) m.SetFloat(WetId, 0f);
            return m;
        }

        // ------------------------------------------------------------------ glass

        /// <summary>One mesh for every mirror's glass, each quad mapped onto its view in the texture.</summary>
        private static Mesh BuildGlass(CockpitData data)
        {
            var mesh = new MeshParts();
            if (data.mirrorSize.x > 0.01f && data.mirrorCentre != Vector3.zero)
            {
                float halfV = HalfHeightFor(RearHalfWidth, data.mirrorSize);
                mesh.Add(data.mirrorCentre, data.mirrorNormal, data.mirrorSize, 0f, RearHalfWidth, halfV, -1.5f);
            }
            if (data.doorMirrors != null)
            {
                foreach (CockpitMirror m in data.doorMirrors)
                {
                    if (m == null || m.size.x < 0.01f) continue;
                    // Left mirror (x < 0) looks back and to the left, the right one to the right.
                    float yaw = m.centre.x < 0f ? DoorYaw : -DoorYaw;
                    float halfV = HalfHeightFor(DoorHalfWidth, m.size);
                    mesh.Add(m.centre, m.normal, m.size, yaw, DoorHalfWidth, halfV, -2f);
                }
            }
            return mesh.ToMesh();
        }

        /// <summary>Vertical half-angle that keeps the glass's own shape for a given horizontal half-angle.</summary>
        private static float HalfHeightFor(float halfWidth, Vector2 size)
        {
            float aspect = Mathf.Max(0.5f, size.x / Mathf.Max(0.01f, size.y));
            return Mathf.Min(VerticalFov * 0.5f, halfWidth / aspect);
        }

        /// <summary>
        /// Texture coordinate across the mirror camera's picture for a direction <paramref name="yaw"/>
        /// degrees from straight back (positive = towards the car's left, which is the right of the
        /// picture of a camera facing backwards).
        /// </summary>
        public static float U(float yaw)
        {
            float tanHalf = Mathf.Tan(VerticalFov * 0.5f * Mathf.Deg2Rad) * Width / Height;
            return 0.5f + Mathf.Tan(yaw * Mathf.Deg2Rad) / (2f * tanHalf);
        }

        /// <summary>Texture coordinate up the picture for a pitch in degrees (positive = up).</summary>
        public static float V(float pitch)
        {
            float tanHalf = Mathf.Tan(VerticalFov * 0.5f * Mathf.Deg2Rad);
            return 0.5f + Mathf.Tan(pitch * Mathf.Deg2Rad) / (2f * tanHalf);
        }

        private sealed class MeshParts
        {
            private readonly System.Collections.Generic.List<Vector3> _v = new System.Collections.Generic.List<Vector3>();
            private readonly System.Collections.Generic.List<Vector3> _n = new System.Collections.Generic.List<Vector3>();
            private readonly System.Collections.Generic.List<Vector2> _uv = new System.Collections.Generic.List<Vector2>();
            private readonly System.Collections.Generic.List<int> _t = new System.Collections.Generic.List<int>();

            /// <summary>
            /// A quad on the glass (raised a few millimetres towards the driver), showing the view
            /// <paramref name="yaw"/> ± <paramref name="halfWidth"/> degrees across and
            /// ± <paramref name="halfHeight"/> degrees (offset by <paramref name="pitch"/>) up and down.
            /// </summary>
            public void Add(Vector3 centre, Vector3 normal, Vector2 size, float yaw, float halfWidth, float halfHeight, float pitch)
            {
                Vector3 n = normal.sqrMagnitude > 1e-6f ? normal.normalized : Vector3.back;
                Vector3 up = Vector3.ProjectOnPlane(Vector3.up, n);
                up = up.sqrMagnitude > 1e-6f ? up.normalized : Vector3.up;
                // The driver looks along -n; their right on the glass.
                Vector3 right = Vector3.Cross(up, -n).normalized;
                Vector3 c = centre + n * 0.004f;
                Vector3 hx = right * (size.x * 0.5f), hy = up * (size.y * 0.5f);

                // A mirror's left edge shows what's behind on the left: the right of the
                // backward-facing camera's picture.
                float uLeft = U(yaw + halfWidth), uRight = U(yaw - halfWidth);
                float vBottom = V(pitch - halfHeight), vTop = V(pitch + halfHeight);

                int b = _v.Count;
                _v.Add(c - hx - hy); _uv.Add(new Vector2(uLeft, vBottom));
                _v.Add(c - hx + hy); _uv.Add(new Vector2(uLeft, vTop));
                _v.Add(c + hx + hy); _uv.Add(new Vector2(uRight, vTop));
                _v.Add(c + hx - hy); _uv.Add(new Vector2(uRight, vBottom));
                for (int i = 0; i < 4; i++) _n.Add(n);
                // Both windings, so the glass shows whichever way the data faces.
                _t.AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 });
                _t.AddRange(new[] { b, b + 2, b + 1, b, b + 3, b + 2 });
            }

            public Mesh ToMesh()
            {
                if (_v.Count == 0) return null;
                var mesh = new Mesh { name = "Mirror Glass" };
                mesh.SetVertices(_v);
                mesh.SetNormals(_n);
                mesh.SetUVs(0, _uv);
                mesh.SetTriangles(_t, 0);
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        private void OnDestroy()
        {
            if (_camera != null) _camera.targetTexture = null;
            if (_texture != null) { _texture.Release(); Destroy(_texture); }
            if (_material != null) Destroy(_material);
            if (_mesh != null) Destroy(_mesh);
        }
    }
}
