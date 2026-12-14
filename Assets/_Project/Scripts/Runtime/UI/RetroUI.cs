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
    /// </summary>
    public class MenuList
    {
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
            row.Text = RetroUI.Label(row.Rect, row.Label, _fontSize, RetroUI.Ink, TextAnchor.MiddleLeft);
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
                string value = row.Value != null ? $"   < {row.Value()} >" : string.Empty;
                if (row.Heading)
                {
                    row.Text.text = label;
                    row.Text.color = RetroUI.Accent * new Color(1f, 1f, 1f, 0.85f);
                    continue;
                }
                row.Text.text = (selected ? "> " : "  ") + label + value;
                if (MaxVisible > 0 && ((slot == 0 && _first > 0) || (slot == MaxVisible - 1 && i < _rows.Count - 1)))
                    row.Text.text += slot == 0 ? "   ^" : "   v";
                bool muted = row.Muted != null && row.Muted();
                row.Text.color = !IsEnabled(row) || (muted && !selected) ? RetroUI.Dim
                    : selected ? (muted ? Color.Lerp(RetroUI.Accent, RetroUI.Dim, 0.5f) : RetroUI.Accent)
                    : RetroUI.Ink;
            }
        }
    }
}
