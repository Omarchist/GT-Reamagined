using System;
using System.Collections.Generic;
using GTR.Audio;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GTR.UI
{
    /// <summary>
    /// Helpers for building chunky, low-resolution UI in code. Canvases render through the
    /// retro camera, so text and panels get the same pixels and dithering as the game.
    /// Layout units are "virtual pixels" of a 240-line screen.
    /// </summary>
    public static class RetroUI
    {
        public const float ReferenceHeight = 240f;

        public static readonly Color Ink = new Color(0.96f, 0.96f, 0.92f);
        public static readonly Color Dim = new Color(0.72f, 0.75f, 0.80f);
        public static readonly Color Accent = new Color(1f, 0.78f, 0.15f);
        public static readonly Color Red = new Color(0.92f, 0.22f, 0.18f);
        public static readonly Color Green = new Color(0.35f, 0.85f, 0.35f);
        public static readonly Color PanelColor = new Color(0.04f, 0.06f, 0.12f, 0.78f);

        private static Font _font;
        public static Font Font => _font != null ? _font : (_font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));

        private static Material _onTop;

        /// <summary>
        /// The default UI material, but drawn over everything: canvases sit just past the camera's
        /// near plane, so a bonnet or a door right in front of an onboard or replay camera would
        /// otherwise cover the HUD.
        /// </summary>
        public static Material OnTopMaterial
        {
            get
            {
                if (_onTop != null) return _onTop;
                _onTop = new Material(Canvas.GetDefaultCanvasMaterial()) { name = "GTR UI (on top)" };
                _onTop.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
                return _onTop;
            }
        }

        public static Canvas CreateCanvas(Camera camera, string name, int sortingOrder)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = camera.nearClipPlane + 0.05f;
            canvas.sortingOrder = sortingOrder;
            canvas.pixelPerfect = false;

            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(ReferenceHeight * 16f / 9f, ReferenceHeight);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;
            return canvas;
        }

        public static RectTransform Rect(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 offsetMin = default, Vector2 offsetMax = default)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
            return rect;
        }

        /// <summary>A rectangle anchored at a corner/edge with a fixed size in virtual pixels.</summary>
        public static RectTransform Box(Transform parent, string name, Vector2 anchor, Vector2 position, Vector2 size)
        {
            RectTransform rect = Rect(parent, name, anchor, anchor);
            rect.pivot = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        public static Image Panel(RectTransform rect, Color color)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            image.material = OnTopMaterial;
            return image;
        }

        /// <summary>
        /// A styled panel: a top-lit gradient fill in <paramref name="color"/> with a bevelled edge
        /// (dark outline, light top and left, shaded bottom and right). Returns the fill.
        /// </summary>
        public static Image Frame(RectTransform rect, Color color)
        {
            Image fill = Panel(rect, new Color(Mathf.Min(1f, color.r * 1.7f), Mathf.Min(1f, color.g * 1.7f), Mathf.Min(1f, color.b * 1.7f), color.a));
            fill.sprite = RetroArt.Gradient;
            fill.type = Image.Type.Simple;
            RectTransform edgeRect = Rect(rect, "Edge", Vector2.zero, Vector2.one);
            edgeRect.SetAsFirstSibling();
            Image edge = SpriteImage(edgeRect, RetroArt.Frame, Color.white);
            edge.type = Image.Type.Sliced;
            edge.fillCenter = false;
            return fill;
        }

        /// <summary>An image showing a sprite, tinted <paramref name="color"/>.</summary>
        public static Image SpriteImage(RectTransform rect, Sprite sprite, Color color)
        {
            Image image = Panel(rect, color);
            image.sprite = sprite;
            return image;
        }

        /// <summary>A pixel icon at its natural size (times <paramref name="scale"/>), placed like <see cref="Box"/>.</summary>
        public static Image Icon(Transform parent, RetroIcon icon, Vector2 anchor, Vector2 position, Color color, float scale = 1f)
        {
            Sprite sprite = RetroArt.Icon(icon);
            Vector2 size = sprite != null ? sprite.rect.size * scale : Vector2.one * 14f * scale;
            Image image = SpriteImage(Box(parent, "Icon " + icon, anchor, position, size), sprite, color);
            image.enabled = sprite != null;
            return image;
        }

        /// <summary>Swaps an icon image's picture, keeping it at natural size times <paramref name="scale"/>.</summary>
        public static void SetIcon(Image image, RetroIcon icon, float scale = 1f)
        {
            if (image == null) return;
            Sprite sprite = RetroArt.Icon(icon);
            image.enabled = sprite != null;
            if (sprite == null || image.sprite == sprite) return;
            image.sprite = sprite;
            image.rectTransform.sizeDelta = sprite.rect.size * scale;
        }

        /// <summary>A rounded badge (sliced lozenge) in <paramref name="color"/>.</summary>
        public static Image Pill(RectTransform rect, Color color)
        {
            Image image = SpriteImage(rect, RetroArt.Pill, color);
            image.type = Image.Type.Sliced;
            return image;
        }

        /// <summary>Splits a bar into segments: tiles a gap every 6 pixels over the whole rect.</summary>
        public static Image SegmentOverlay(RectTransform bar)
        {
            RectTransform rect = Rect(bar, "Segments", Vector2.zero, Vector2.one);
            Image image = SpriteImage(rect, RetroArt.Segments, Color.white);
            image.type = Image.Type.Tiled;
            return image;
        }

        /// <summary>
        /// A page title: a dark band fading to the right with a gold underline, the racing-stripe
        /// motif, then the text. Takes the place of a 16-pixel heading at (14, -10).
        /// </summary>
        public static Text Heading(RectTransform page, string text, float width = 300f)
        {
            RectTransform band = Box(page, "Heading Band", new Vector2(0f, 1f), new Vector2(0f, -6f), new Vector2(width, 21f));
            SpriteImage(band, RetroArt.Fade, new Color(0.02f, 0.04f, 0.12f, 0.85f)).type = Image.Type.Simple;
            RectTransform line = Box(page, "Heading Line", new Vector2(0f, 1f), new Vector2(0f, -27f), new Vector2(width, 1f));
            SpriteImage(line, RetroArt.Fade, Accent);
            RectTransform stripes = Box(page, "Stripes", new Vector2(0f, 1f), new Vector2(8f, -9f), new Vector2(26f, 16f));
            SpriteImage(stripes, RetroArt.Stripes, Color.white);
            return Label(Box(page, "Heading", new Vector2(0f, 1f), new Vector2(38f, -10f), new Vector2(width, 16f)),
                text, 14, Accent, TextAnchor.UpperLeft);
        }

        /// <summary>
        /// The control hints along the bottom of a page, drawn as key caps: "ENTER  choose     ESC  back"
        /// (hints split by five spaces, key and action by two). Returns the text, which can be changed later.
        /// </summary>
        public static Text Footer(RectTransform page, string text)
        {
            RectTransform bar = Rect(page, "Footer Bar", Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 18f));
            Panel(bar, new Color(0.01f, 0.02f, 0.06f, 0.82f));
            RectTransform line = Rect(bar, "Line", new Vector2(0f, 1f), Vector2.one, Vector2.zero, new Vector2(0f, 1f));
            SpriteImage(line, RetroArt.Band, Accent * new Color(1f, 1f, 1f, 0.8f));
            Text source = Label(Box(page, "Footer", new Vector2(0.5f, 0f), new Vector2(0f, 6f), new Vector2(400f, 12f)),
                text, 8, Dim, TextAnchor.LowerCenter);
            source.enabled = false;
            RectTransform hints = Box(bar, "Hints", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(10f, 12f));
            source.gameObject.AddComponent<FooterHints>().Init(source, hints);
            return source;
        }

        public static Text Label(RectTransform rect, string text, int size, Color color, TextAnchor alignment, bool shadow = true)
        {
            var label = rect.gameObject.AddComponent<Text>();
            label.font = Font;
            label.text = text;
            label.fontSize = size;
            label.color = color;
            label.alignment = alignment;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;
            label.material = OnTopMaterial;
            if (shadow)
            {
                var s = rect.gameObject.AddComponent<Shadow>();
                s.effectColor = new Color(0f, 0f, 0f, 0.85f);
                s.effectDistance = new Vector2(1f, -1f);
            }
            return label;
        }

        /// <summary>Maps the mouse into the retro camera's low-res image.</summary>
        public static bool TryGetPointer(Camera camera, out Vector2 position)
        {
            position = default;
            Mouse mouse = Mouse.current;
            if (mouse == null || camera == null || Screen.width <= 0 || Screen.height <= 0) return false;
            Vector2 p = mouse.position.ReadValue();
            float w = camera.targetTexture != null ? camera.targetTexture.width : Screen.width;
            float h = camera.targetTexture != null ? camera.targetTexture.height : Screen.height;
            position = new Vector2(p.x * w / Screen.width, p.y * h / Screen.height);
            return true;
        }
    }

    /// <summary>Menu navigation from keyboard and gamepad, read straight from the devices.</summary>
    public static class MenuInput
    {
        private static int _stickFrame = -1;
        private static Vector2Int _stickNow, _stickBefore;

        private static Vector2Int Stick()
        {
            if (_stickFrame != Time.frameCount)
            {
                _stickFrame = Time.frameCount;
                _stickBefore = _stickNow;
                Vector2 v = Gamepad.current != null ? Gamepad.current.leftStick.ReadValue() : Vector2.zero;
                _stickNow = new Vector2Int(v.x > 0.6f ? 1 : v.x < -0.6f ? -1 : 0, v.y > 0.6f ? 1 : v.y < -0.6f ? -1 : 0);
            }
            return _stickNow;
        }

        private static bool StickPressed(Vector2Int dir)
        {
            Vector2Int now = Stick();
            return (dir.x != 0 && now.x == dir.x && _stickBefore.x != dir.x) ||
                   (dir.y != 0 && now.y == dir.y && _stickBefore.y != dir.y);
        }

        private static bool Key(Func<Keyboard, bool> keyboard, Func<Gamepad, bool> gamepad)
        {
            return (Keyboard.current != null && keyboard(Keyboard.current)) ||
                   (Gamepad.current != null && gamepad(Gamepad.current));
        }

        public static bool Up => StickPressed(Vector2Int.up) || Key(k => k.upArrowKey.wasPressedThisFrame || k.wKey.wasPressedThisFrame, g => g.dpad.up.wasPressedThisFrame);
        public static bool Down => StickPressed(Vector2Int.down) || Key(k => k.downArrowKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame, g => g.dpad.down.wasPressedThisFrame);
        public static bool Left => StickPressed(Vector2Int.left) || Key(k => k.leftArrowKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame, g => g.dpad.left.wasPressedThisFrame || g.leftShoulder.wasPressedThisFrame);
        public static bool Right => StickPressed(Vector2Int.right) || Key(k => k.rightArrowKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame, g => g.dpad.right.wasPressedThisFrame || g.rightShoulder.wasPressedThisFrame);
        public static bool Confirm => Key(k => k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame, g => g.buttonSouth.wasPressedThisFrame || g.startButton.wasPressedThisFrame);
        public static bool Back => PlayBack(Key(k => k.escapeKey.wasPressedThisFrame || k.backspaceKey.wasPressedThisFrame, g => g.buttonEast.wasPressedThisFrame));
        private static bool PlayBack(bool pressed)
        {
            if (pressed) GameAudio.Ui(UiSound.Back);
            return pressed;
        }

        public static bool MouseClicked => Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
        public static bool MouseMoved => Mouse.current != null && Mouse.current.delta.ReadValue().sqrMagnitude > 0.5f;
    }

    /// <summary>
    /// A vertical list of menu rows. Rows either run an action or cycle a value with left/right.
    /// Works with keyboard, gamepad and mouse. Set <see cref="MaxVisible"/> to scroll a long list.
    /// The selected row gets a gold highlight bar and pointer; rows can carry an icon
    /// (<see cref="WithIcon(RetroIcon, Color?)"/>), and option values sit on the right between arrows.
    /// </summary>
    public class MenuList
    {
        private const float ArrowSpace = 9f;
        private const float IconSpace = 16f;

        private class Row
        {
            public string Label;
            public Func<string> DynamicLabel;
            public Func<bool> Muted;
            public Func<string> Value;
            public Action Confirm;
            public Action<int> Change;
            public Func<bool> Enabled;
            public bool Heading;
            public Func<bool> Shown;
            public Text Text;
            public RectTransform Rect;
            public Image Highlight, Pointer, Icon, Scroll, ValueLeft, ValueRight, Rule;
            public Text ValueText;
            public Func<RetroIcon> IconOf;
            public Func<Color> IconColor;
        }

        private readonly RectTransform _root;
        private readonly Camera _camera;
        private readonly List<Row> _rows = new List<Row>();
        private readonly int _fontSize;
        private readonly float _rowHeight;

        private int _first;

        public int Selected { get; set; }
        public RectTransform Root => _root;
        public int Count => _rows.Count;
        /// <summary>Rows shown at once (0 = all). The list scrolls to keep the selected row in view.</summary>
        public int MaxVisible { get; set; }

        public MenuList(RectTransform root, Camera camera, int fontSize = 12, float rowHeight = 16f)
        {
            _root = root;
            _camera = camera;
            _fontSize = fontSize;
            _rowHeight = rowHeight;
        }

        public MenuList AddAction(string label, Action confirm, Func<bool> enabled = null)
        {
            Add(new Row { Label = label, Confirm = confirm, Enabled = enabled });
            return this;
        }

        /// <summary>
        /// A row whose text can change (e.g. an event's status). Muted rows are drawn dim but can
        /// still be selected, so a locked entry can show why it's locked.
        /// </summary>
        public MenuList AddDynamicAction(Func<string> label, Action confirm, Func<bool> muted = null, Func<bool> enabled = null)
        {
            Add(new Row { Label = label(), DynamicLabel = label, Confirm = confirm, Muted = muted, Enabled = enabled });
            return this;
        }

        /// <summary>Shows the last row added only while <paramref name="shown"/> is true (hidden rows take no space).</summary>
        public MenuList ShownWhen(Func<bool> shown)
        {
            if (_rows.Count > 0) _rows[_rows.Count - 1].Shown = shown;
            return this;
        }

        /// <summary>Puts an icon in front of the last row added (white unless a colour is given).</summary>
        public MenuList WithIcon(RetroIcon icon, Color? color = null)
        {
            Color c = color ?? RetroUI.Ink;
            return WithIcon(() => icon, () => c);
        }

        /// <summary>An icon in front of the last row added that can change with the row (e.g. a status: trophy, lock, star).</summary>
        public MenuList WithIcon(Func<RetroIcon> icon, Func<Color> color)
        {
            if (_rows.Count == 0) return this;
            Row row = _rows[_rows.Count - 1];
            row.IconOf = icon;
            row.IconColor = color;
            if (row.Icon == null)
            {
                row.Icon = RetroUI.Icon(row.Rect, RetroIcon.None, new Vector2(0f, 0.5f), new Vector2(ArrowSpace, 0f), Color.white);
                row.Icon.rectTransform.pivot = new Vector2(0f, 0.5f);
                row.Text.rectTransform.offsetMin = new Vector2(ArrowSpace + IconSpace, 0f);
            }
            return this;
        }

        /// <summary>A heading row that can't be selected.</summary>
        public MenuList AddHeading(string label)
        {
            Add(new Row { Label = label, Enabled = () => false, Heading = true });
            return this;
        }

        public MenuList AddOption(string label, Func<string> value, Action<int> change)
        {
            Add(new Row { Label = label, Value = value, Change = change, Confirm = () => change(1) });
            return this;
        }

        private void Add(Row row)
        {
            int index = _rows.Count;
            row.Rect = RetroUI.Rect(_root, row.Label, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0f, -(index + 1) * _rowHeight), new Vector2(0f, -index * _rowHeight));

            // Highlight bar behind the selected row: gold fading out to the right.
            RectTransform bar = RetroUI.Rect(row.Rect, "Highlight", Vector2.zero, Vector2.one, new Vector2(-4f, 1f), new Vector2(2f, -1f));
            row.Highlight = RetroUI.SpriteImage(bar, RetroArt.Fade, new Color(RetroUI.Accent.r, RetroUI.Accent.g * 0.8f, 0.05f, 0.42f));
            row.Highlight.enabled = false;

            row.Pointer = RetroUI.Icon(row.Rect, RetroIcon.ArrowRight, new Vector2(0f, 0.5f), new Vector2(0f, 0f), RetroUI.Accent);
            row.Pointer.rectTransform.pivot = new Vector2(0f, 0.5f);
            row.Pointer.enabled = false;

            RectTransform textRect = RetroUI.Rect(row.Rect, "Text", Vector2.zero, Vector2.one, new Vector2(ArrowSpace, 0f), Vector2.zero);
            row.Text = RetroUI.Label(textRect, row.Label, _fontSize, RetroUI.Ink, TextAnchor.MiddleLeft);

            if (row.Value != null)
            {
                RectTransform valueRect = RetroUI.Rect(row.Rect, "Value", Vector2.zero, Vector2.one, new Vector2(ArrowSpace, 0f), new Vector2(-10f, 0f));
                row.ValueText = RetroUI.Label(valueRect, string.Empty, _fontSize, RetroUI.Ink, TextAnchor.MiddleRight);
                row.ValueRight = RetroUI.Icon(row.Rect, RetroIcon.ArrowRight, new Vector2(1f, 0.5f), new Vector2(-2f, 0f), RetroUI.Accent);
                row.ValueLeft = RetroUI.Icon(row.Rect, RetroIcon.ArrowLeft, new Vector2(1f, 0.5f), new Vector2(-40f, 0f), RetroUI.Accent);
            }

            if (row.Heading)
            {
                RectTransform rule = RetroUI.Rect(row.Rect, "Rule", Vector2.zero, new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(0f, 2f));
                row.Rule = RetroUI.SpriteImage(rule, RetroArt.Fade, RetroUI.Accent * new Color(1f, 1f, 1f, 0.7f));
                textRect.offsetMin = Vector2.zero;
            }

            row.Scroll = RetroUI.Icon(row.Rect, RetroIcon.ArrowDown, new Vector2(1f, 0.5f), new Vector2(row.Value != null ? -60f : -2f, 0f), RetroUI.Dim);
            row.Scroll.enabled = false;
            _rows.Add(row);
        }

        private static bool IsShown(Row row) => row.Shown == null || row.Shown();
        private bool IsEnabled(Row row) => IsShown(row) && (row.Enabled == null || row.Enabled());

        /// <summary>Call every frame while the menu is showing.</summary>
        public void Tick()
        {
            if (_rows.Count == 0) return;

            if (MenuInput.Up) Move(-1);
            if (MenuInput.Down) Move(1);

            Row current = _rows[Mathf.Clamp(Selected, 0, _rows.Count - 1)];
            if (current.Change != null)
            {
                if (MenuInput.Left) { current.Change(-1); GameAudio.Ui(UiSound.Change); }
                if (MenuInput.Right) { current.Change(1); GameAudio.Ui(UiSound.Change); }
            }
            if (MenuInput.Confirm && IsEnabled(current)) Activate(current);

            if (RetroUI.TryGetPointer(_camera, out Vector2 pointer))
            {
                for (int i = 0; i < _rows.Count; i++)
                {
                    if (!_rows[i].Rect.gameObject.activeSelf) continue;
                    if (!RectTransformUtility.RectangleContainsScreenPoint(_rows[i].Rect, pointer, _camera)) continue;
                    if (MenuInput.MouseMoved) Selected = i;
                    if (MenuInput.MouseClicked && i == Selected && IsEnabled(_rows[i])) Activate(_rows[i]);
                }
            }

            Refresh();
        }

        private static void Activate(Row row)
        {
            if (row.Confirm == null) return;
            GameAudio.Ui(row.Change != null ? UiSound.Change : row.Label == "Back" ? UiSound.Back : UiSound.Confirm);
            row.Confirm();
        }

        private void Move(int direction)
        {
            if (_rows.Count > 1) GameAudio.Ui(UiSound.Move);
            for (int tries = 0; tries < _rows.Count; tries++)
            {
                Selected = (Selected + direction + _rows.Count) % _rows.Count;
                if (IsEnabled(_rows[Selected])) return;
            }
        }

        /// <summary>Selects the first row that can be selected (after rebuilding a list that starts with a heading).</summary>
        public void SelectFirst()
        {
            Selected = 0;
            _first = 0;
            if (_rows.Count > 0 && !IsEnabled(_rows[0])) Move(1);
        }

        public void Refresh()
        {
            if (MaxVisible > 0 && _rows.Count > MaxVisible)
            {
                if (Selected < _first) _first = Selected;
                if (Selected >= _first + MaxVisible) _first = Selected - MaxVisible + 1;
                // Keep a heading above the first row in view when scrolling back up.
                if (_first > 0 && _first == Selected && _rows[_first - 1].Heading) _first--;
                _first = Mathf.Clamp(_first, 0, _rows.Count - MaxVisible);
            }
            else _first = 0;

            int hiddenAbove = 0;
            for (int i = 0; i < _rows.Count; i++)
            {
                Row row = _rows[i];
                if (!IsShown(row))
                {
                    if (row.Rect.gameObject.activeSelf) row.Rect.gameObject.SetActive(false);
                    hiddenAbove++;
                    continue;
                }
                int slot = i - _first - hiddenAbove;
                bool visible = MaxVisible <= 0 || (slot >= 0 && slot < MaxVisible);
                if (row.Rect.gameObject.activeSelf != visible) row.Rect.gameObject.SetActive(visible);
                if (!visible) continue;
                row.Rect.offsetMin = new Vector2(0f, -(slot + 1) * _rowHeight);
                row.Rect.offsetMax = new Vector2(0f, -slot * _rowHeight);

                bool selected = i == Selected;
                string label = row.DynamicLabel != null ? row.DynamicLabel() : row.Label;
                if (row.Heading)
                {
                    row.Text.text = label;
                    row.Text.color = RetroUI.Accent * new Color(1f, 1f, 1f, 0.85f);
                    continue;
                }

                bool enabled = IsEnabled(row);
                bool muted = row.Muted != null && row.Muted();
                Color color = !enabled || (muted && !selected) ? RetroUI.Dim
                    : selected ? (muted ? Color.Lerp(RetroUI.Accent, RetroUI.Dim, 0.5f) : RetroUI.Accent)
                    : RetroUI.Ink;
                row.Text.text = label;
                row.Text.color = color;
                row.Highlight.enabled = selected && enabled;
                row.Pointer.enabled = selected && enabled;

                if (row.Icon != null)
                {
                    RetroUI.SetIcon(row.Icon, row.IconOf != null ? row.IconOf() : RetroIcon.None);
                    Color tint = row.IconColor != null ? row.IconColor() : RetroUI.Ink;
                    if (!enabled || (muted && !selected)) tint = Color.Lerp(tint, RetroUI.Dim, 0.6f) * new Color(1f, 1f, 1f, 0.8f);
                    row.Icon.color = tint;
                }

                if (row.ValueText != null)
                {
                    string value = row.Value();
                    row.ValueText.text = value;
                    row.ValueText.color = selected ? RetroUI.Ink : RetroUI.Dim;
                    float width = row.ValueText.preferredWidth;
                    row.ValueLeft.rectTransform.anchoredPosition = new Vector2(-14f - width, 0f);
                    row.ValueLeft.enabled = selected;
                    row.ValueRight.enabled = selected;
                }

                bool more = MaxVisible > 0 && ((slot == 0 && _first > 0) || (slot == MaxVisible - 1 && i < _rows.Count - 1));
                row.Scroll.enabled = more;
                if (more) RetroUI.SetIcon(row.Scroll, slot == 0 ? RetroIcon.ArrowUp : RetroIcon.ArrowDown);
            }
        }
    }
}
