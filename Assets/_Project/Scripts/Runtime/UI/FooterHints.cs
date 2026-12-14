using UnityEngine;
using UnityEngine.UI;

namespace GTR.UI
{
    /// <summary>
    /// Draws a page's control hints as key caps ("[ENTER] choose  [ESC] back"). Watches the hidden
    /// source text made by <see cref="RetroUI.Footer"/> and rebuilds the caps when it changes, so
    /// pages can keep setting the footer's text as before.
    /// </summary>
    public class FooterHints : MonoBehaviour
    {
        // Light text on a dark cap: dark 7-pixel text on a pale cap washes out at 240 lines.
        private static readonly Color CapColor = new Color(0.20f, 0.23f, 0.33f);

        private Text _source;
        private RectTransform _hints;
        private string _shown;

        public void Init(Text source, RectTransform hints)
        {
            _source = source;
            _hints = hints;
            var layout = hints.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.spacing = 3f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            var fit = hints.gameObject.AddComponent<ContentSizeFitter>();
            fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            Rebuild();
        }

        private void LateUpdate()
        {
            if (_source != null && _source.text != _shown) Rebuild();
        }

        private void Rebuild()
        {
            if (_hints == null) return;
            _shown = _source.text ?? string.Empty;
            for (int i = _hints.childCount - 1; i >= 0; i--)
            {
                GameObject child = _hints.GetChild(i).gameObject;
                child.SetActive(false);
                Destroy(child);
            }

            string[] hints = _shown.Split(new[] { "     " }, System.StringSplitOptions.RemoveEmptyEntries);
            for (int h = 0; h < hints.Length; h++)
            {
                string hint = hints[h].Trim();
                if (hint.Length == 0) continue;
                if (h > 0) Spacer(6f);

                // Only "KEY  action" hints get a cap; captions like "Career: level up..." stay plain text.
                string key = null, action = hint;
                int split = hint.IndexOf("  ", System.StringComparison.Ordinal);
                if (split > 0 && hint.IndexOf(": ", System.StringComparison.Ordinal) < 0)
                {
                    key = hint.Substring(0, split).Trim();
                    action = hint.Substring(split).Trim();
                }

                if (!string.IsNullOrEmpty(key)) Cap(key.ToUpperInvariant());
                if (!string.IsNullOrEmpty(action)) Word(action);
            }
        }

        private void Spacer(float width)
        {
            RectTransform rect = RetroUI.Rect(_hints, "Gap", Vector2.zero, Vector2.zero);
            var element = rect.gameObject.AddComponent<LayoutElement>();
            element.preferredWidth = width;
            element.preferredHeight = 10f;
        }

        private void Cap(string key)
        {
            RectTransform cap = RetroUI.Rect(_hints, "Cap " + key, Vector2.zero, Vector2.zero);
            RetroUI.Pill(cap, CapColor);
            var layout = cap.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(4, 4, 1, 1);
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            RectTransform label = RetroUI.Rect(cap, "Key", Vector2.zero, Vector2.zero);
            RetroUI.Label(label, key, 8, RetroUI.Accent, TextAnchor.MiddleCenter, false);
        }

        private void Word(string text)
        {
            RectTransform rect = RetroUI.Rect(_hints, "Hint", Vector2.zero, Vector2.zero);
            RetroUI.Label(rect, text, 8, RetroUI.Ink, TextAnchor.MiddleLeft);
        }
    }
}
