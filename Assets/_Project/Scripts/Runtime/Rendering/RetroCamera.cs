using UnityEngine;
using UnityEngine.UI;

namespace GTR.Rendering
{
    /// <summary>
    /// Renders this camera into a small render texture (e.g. 240 lines tall) and shows it
    /// full-screen with point filtering, colour depth reduction and dithering.
    /// Also publishes the virtual resolution so the Retro Lit shader can snap vertices to it, and
    /// the distance where its affine texture warp starts.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    [DisallowMultipleComponent]
    public class RetroCamera : MonoBehaviour
    {
        private static readonly int SnapResolutionId = Shader.PropertyToID("_GTR_SnapResolution");
        private static readonly int AffineStartId = Shader.PropertyToID("_GTR_AffineStart");
        private static readonly int ColorLevelsId = Shader.PropertyToID("_ColorLevels");
        private static readonly int DitherStrengthId = Shader.PropertyToID("_DitherStrength");
        private static readonly int SaturationId = Shader.PropertyToID("_Saturation");
        private static readonly int TintId = Shader.PropertyToID("_Tint");
        private static readonly int LiftId = Shader.PropertyToID("_Lift");
        private static readonly int ScanlinesId = Shader.PropertyToID("_Scanlines");
        private static readonly int VignetteId = Shader.PropertyToID("_Vignette");

        [Header("Resolution")]
        [Tooltip("Vertical resolution of the game image. 240 is classic; 480 is the 'hi-res' mode.")]
        [Range(120, 720)] [SerializeField] private int verticalResolution = 240;

        [Tooltip("Vertex snap grid. 0 uses the render resolution; lower values wobble more.")]
        [SerializeField] private Vector2Int snapResolutionOverride = Vector2Int.zero;

        [Header("Texture warp")]
        [Tooltip("Textures nearer the camera than this (metres) are drawn perspective-correct; further away " +
                 "they warp like a 90s console's. Lower values bring the warp closer, which smears the " +
                 "big ground polygons at the bottom of the screen.")]
        [Range(1f, 100f)] [SerializeField] private float textureWarpStart = 15f;

        [Header("Colour")]
        [Tooltip("32 levels per channel = 15-bit colour.")]
        [Range(2, 256)] [SerializeField] private int colorLevels = 32;
        [Range(0f, 1f)] [SerializeField] private float ditherStrength = 1f;

        [Header("Setup")]
        [SerializeField] private Shader screenShader;

        private Camera _camera;
        private RenderTexture _target;
        private GameObject _output;
        private RawImage _image;
        private Material _screenMaterial;
        private Camera _screenCamera;
        private Vector2Int _lastScreenSize;

        private ScreenLook _look = ScreenLook.Normal;

        public int VerticalResolution
        {
            get => verticalResolution;
            set { verticalResolution = Mathf.Clamp(value, 120, 720); Rebuild(); }
        }

        /// <summary>Colour levels per channel: 32 = 15-bit colour, 256 = full colour.</summary>
        public int ColorLevels
        {
            get => colorLevels;
            set => colorLevels = Mathf.Clamp(value, 2, 256);
        }

        public float DitherStrength
        {
            get => ditherStrength;
            set => ditherStrength = Mathf.Clamp01(value);
        }

        /// <summary>Colour grading and screen effects (photo mode filters). <see cref="ScreenLook.Normal"/> changes nothing.</summary>
        public ScreenLook Look
        {
            get => _look;
            set => _look = value;
        }

        /// <summary>The low-resolution image the camera renders into (null while disabled).</summary>
        public RenderTexture Target => _target;

        private void OnEnable()
        {
            _camera = GetComponent<Camera>();
            CreateOutput();
            Rebuild();
        }

        private void OnDisable()
        {
            if (_camera != null) _camera.targetTexture = null;
            ReleaseTarget();
            if (_output != null) Destroy(_output);
            if (_screenMaterial != null) Destroy(_screenMaterial);
            Shader.SetGlobalVector(SnapResolutionId, Vector4.zero);
            Shader.SetGlobalFloat(AffineStartId, 0f);
        }

        private void LateUpdate()
        {
            var screen = new Vector2Int(Screen.width, Screen.height);
            if (screen != _lastScreenSize) Rebuild();

            ApplyScreenSettings();
        }

        private void ApplyScreenSettings()
        {
            if (_screenMaterial != null) ApplyTo(_screenMaterial);
        }

        /// <summary>Sets a Retro Screen material to this camera's colour depth, dithering and look.</summary>
        public void ApplyTo(Material material)
        {
            if (material == null) return;
            material.SetFloat(ColorLevelsId, colorLevels);
            material.SetFloat(DitherStrengthId, ditherStrength);
            material.SetFloat(SaturationId, _look.Saturation);
            material.SetColor(TintId, _look.Tint);
            material.SetFloat(LiftId, _look.Lift);
            material.SetFloat(ScanlinesId, _look.Scanlines);
            material.SetFloat(VignetteId, _look.Vignette);
        }

        /// <summary>
        /// The last frame as the player sees it (colour depth, dithering and screen effects
        /// applied), scaled up by whole pixels. For photos; the caller destroys the texture.
        /// </summary>
        public Texture2D CaptureFrame(int upscale)
        {
            // Normally our own target; a capture tool may have pointed the camera somewhere else.
            RenderTexture source = _camera != null && _camera.targetTexture != null ? _camera.targetTexture : _target;
            if (source == null) return null;
            upscale = Mathf.Clamp(upscale, 1, 8);
            var output = new RenderTexture(source.width * upscale, source.height * upscale, 0) { name = "GTR Photo" };
            output.Create();
            ApplyScreenSettings();
            if (_screenMaterial != null) Graphics.Blit(source, output, _screenMaterial);
            else Graphics.Blit(source, output);

            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = output;
            var image = new Texture2D(output.width, output.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, output.width, output.height), 0, 0);
            image.Apply();
            // Blit leaves the output active; don't release it while it's still bound.
            RenderTexture.active = previous == output ? null : previous;
            output.Release();
            Destroy(output);
            return image;
        }

        private void OnValidate()
        {
            if (isActiveAndEnabled && Application.isPlaying) Rebuild();
        }

        private void Rebuild()
        {
            if (_camera == null) return;

            _lastScreenSize = new Vector2Int(Screen.width, Screen.height);
            float aspect = Screen.height > 0 ? (float)Screen.width / Screen.height : 4f / 3f;
            int height = verticalResolution;
            int width = Mathf.Max(1, Mathf.RoundToInt(height * aspect));

            if (_target == null || _target.width != width || _target.height != height)
            {
                _camera.targetTexture = null;
                ReleaseTarget();
                _target = new RenderTexture(width, height, 24)
                {
                    name = "GTR Retro Target",
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                    useMipMap = false,
                    antiAliasing = 1
                };
                _target.Create();
                _camera.targetTexture = _target;
                if (_image != null) _image.texture = _target;
            }

            Vector2 snap = snapResolutionOverride.x > 0 && snapResolutionOverride.y > 0
                ? (Vector2)snapResolutionOverride
                : new Vector2(width, height);
            Shader.SetGlobalVector(SnapResolutionId, new Vector4(snap.x, snap.y, 0f, 0f));
            Shader.SetGlobalFloat(AffineStartId, textureWarpStart);
        }

        private void CreateOutput()
        {
            if (_output != null) return;

            _output = new GameObject("Retro Output");
            _output.transform.SetParent(transform, false);

            // A camera that draws nothing but clears the real screen, so Unity always has
            // something rendering to the display; the overlay canvas then covers it.
            _screenCamera = _output.AddComponent<Camera>();
            _screenCamera.cullingMask = 0;
            _screenCamera.clearFlags = CameraClearFlags.SolidColor;
            _screenCamera.backgroundColor = Color.black;
            _screenCamera.depth = _camera.depth - 1;

            var canvas = _output.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = -1000; // HUD canvases draw on top

            var imageObject = new GameObject("Game Image", typeof(RectTransform));
            imageObject.transform.SetParent(_output.transform, false);
            var rect = (RectTransform)imageObject.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            _image = imageObject.AddComponent<RawImage>();
            _image.raycastTarget = false;

            if (screenShader == null) screenShader = Shader.Find("GTR/Retro Screen");
            if (screenShader != null)
            {
                _screenMaterial = new Material(screenShader) { name = "GTR Retro Screen (runtime)" };
                _image.material = _screenMaterial;
            }
            else
            {
                Debug.LogWarning("RetroCamera: 'GTR/Retro Screen' shader not found, showing the image without dithering.");
            }
        }

        private void ReleaseTarget()
        {
            if (_target == null) return;
            _target.Release();
            Destroy(_target);
            _target = null;
        }
    }

    /// <summary>
    /// Colour grading and screen effects applied when the low-res image goes to the screen:
    /// saturation, a tint (sepia, cool), lifted blacks (faded film), scanlines and a vignette.
    /// </summary>
    [System.Serializable]
    public struct ScreenLook
    {
        public float Saturation;
        public Color Tint;
        public float Lift;
        public float Scanlines;
        public float Vignette;

        public static ScreenLook Normal => new ScreenLook { Saturation = 1f, Tint = Color.white };
    }
}
