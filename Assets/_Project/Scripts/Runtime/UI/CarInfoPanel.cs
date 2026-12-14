using GTR.Vehicles;
using UnityEngine;
using UnityEngine.UI;

namespace GTR.UI
{
    /// <summary>
    /// The car details panel on the right of the car pages: name, year and class, figures and
    /// stat bars, plus an optional note at the bottom (price, where the car came from).
    /// </summary>
    public class CarInfoPanel
    {
        private const float Width = 160f;

        private readonly RectTransform _root;
        private readonly Text _name, _sub, _stats, _note;
        private readonly Image[] _bars;

        public RectTransform Root => _root;

        public CarInfoPanel(RectTransform page, bool withNote = false)
        {
            float height = withNote ? 200f : 176f;
            _root = RetroUI.Box(page, "Info", new Vector2(1f, 0.5f), new Vector2(-10f, 0f), new Vector2(Width, height));
            _root.pivot = new Vector2(1f, 0.5f);
            RetroUI.Panel(_root, RetroUI.PanelColor);
            _name = RetroUI.Label(RetroUI.Rect(_root, "Name", new Vector2(0f, 1f), Vector2.one, new Vector2(8f, -24f), new Vector2(-6f, -4f)),
                string.Empty, 11, RetroUI.Ink, TextAnchor.UpperLeft);
            _name.horizontalOverflow = HorizontalWrapMode.Wrap;
            _sub = RetroUI.Label(RetroUI.Rect(_root, "Sub", new Vector2(0f, 1f), Vector2.one, new Vector2(8f, -38f), new Vector2(-6f, -26f)),
                string.Empty, 8, RetroUI.Accent, TextAnchor.UpperLeft);
            _stats = RetroUI.Label(RetroUI.Rect(_root, "Stats", new Vector2(0f, 1f), Vector2.one, new Vector2(8f, -112f), new Vector2(-6f, -42f)),
                string.Empty, 8, RetroUI.Ink, TextAnchor.UpperLeft);
            _stats.lineSpacing = 1.15f;

            string[] bars = { "POWER", "WEIGHT", "GRIP", "TOP SPEED" };
            _bars = new Image[bars.Length];
            for (int i = 0; i < bars.Length; i++)
            {
                float y = -118f - i * 13f;
                RetroUI.Label(RetroUI.Rect(_root, bars[i], new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(8f, y - 10f), new Vector2(60f, y)),
                    bars[i], 8, RetroUI.Ink, TextAnchor.MiddleLeft);
                RectTransform track = RetroUI.Rect(_root, bars[i] + " Bar", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(62f, y - 8f), new Vector2(-8f, y - 2f));
                RetroUI.Panel(track, new Color(0.15f, 0.17f, 0.2f, 0.9f));
                RectTransform fill = RetroUI.Rect(track, "Fill", Vector2.zero, new Vector2(0.5f, 1f));
                _bars[i] = RetroUI.Panel(fill, RetroUI.Accent);
            }

            if (withNote)
            {
                _note = RetroUI.Label(RetroUI.Rect(_root, "Note", new Vector2(0f, 1f), Vector2.one, new Vector2(8f, -196f), new Vector2(-6f, -172f)),
                    string.Empty, 8, RetroUI.Accent, TextAnchor.UpperLeft);
                _note.lineSpacing = 1.15f;
            }
        }

        public void Show(CarSpec spec, string note = null, Color? noteColor = null)
        {
            if (spec == null) return;
            _name.text = spec.DisplayName;
            _sub.text = $"{spec.year}  ·  {spec.carClass}  ·  {LayoutName(spec.layout)}";
            _stats.text =
                $"Power      {spec.peakPowerPS:0} PS @ {spec.peakPowerRpm:0} rpm\n" +
                $"Torque     {spec.PeakTorque:0} N·m @ {spec.peakTorqueRpm:0} rpm\n" +
                $"Weight     {spec.massKg:0} kg  ({spec.frontWeight * 100f:0}/{(1f - spec.frontWeight) * 100f:0})\n" +
                $"Gearbox    {spec.GearCount}-speed\n" +
                $"Top speed  {spec.topSpeedKmh:0} km/h";

            SetBar(0, Mathf.InverseLerp(50f, 550f, spec.peakPowerPS));
            SetBar(1, Mathf.InverseLerp(700f, 1700f, spec.massKg));
            SetBar(2, Mathf.InverseLerp(0.8f, 1.4f, spec.tyreGrip));
            SetBar(3, Mathf.InverseLerp(140f, 330f, spec.topSpeedKmh));

            if (_note != null)
            {
                _note.text = note ?? string.Empty;
                _note.color = noteColor ?? RetroUI.Accent;
            }
        }

        private void SetBar(int index, float fraction)
        {
            RectTransform fill = _bars[index].rectTransform;
            fill.anchorMax = new Vector2(Mathf.Clamp(fraction, 0.04f, 1f), 1f);
        }

        public static string LayoutName(DriveLayout layout)
        {
            switch (layout)
            {
                case DriveLayout.FF: return "Front-wheel drive";
                case DriveLayout.FR: return "Rear-wheel drive";
                case DriveLayout.MR: return "Mid-engine RWD";
                default: return "Four-wheel drive";
            }
        }
    }
}
