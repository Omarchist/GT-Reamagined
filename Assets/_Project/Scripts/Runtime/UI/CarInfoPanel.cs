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
        private readonly Text _name, _stats, _note, _year, _class, _drive;
        private readonly Image[] _bars;
        private readonly Image _drivetrain;
        private readonly RectTransform _yearPill, _classPill, _drivePill;

        public RectTransform Root => _root;

        public CarInfoPanel(RectTransform page, bool withNote = false)
        {
            float height = withNote ? 200f : 176f;
            _root = RetroUI.Box(page, "Info", new Vector2(1f, 0.5f), new Vector2(-10f, 0f), new Vector2(Width, height));
            _root.pivot = new Vector2(1f, 0.5f);
            RetroUI.Frame(_root, RetroUI.PanelColor);
            _name = RetroUI.Label(RetroUI.Rect(_root, "Name", new Vector2(0f, 1f), Vector2.one, new Vector2(8f, -24f), new Vector2(-26f, -4f)),
                string.Empty, 11, RetroUI.Ink, TextAnchor.UpperLeft);
            _name.horizontalOverflow = HorizontalWrapMode.Wrap;

            // Top view of the drivetrain in the corner: driven wheels in gold, the engine in red.
            RectTransform diagram = RetroUI.Box(_root, "Drivetrain", new Vector2(1f, 1f), new Vector2(-6f, -5f), new Vector2(16f, 24f));
            _drivetrain = RetroUI.SpriteImage(diagram, null, Color.white);

            // Badges: year, class, layout.
            _yearPill = Badge("Year", 8f, 28f, new Color(0.16f, 0.19f, 0.30f), out _year, RetroUI.Ink);
            _classPill = Badge("Class", 40f, 46f, new Color(0.30f, 0.18f, 0.02f), out _class, RetroUI.Accent);
            _drivePill = Badge("Layout", 90f, 30f, RetroUI.Red, out _drive, RetroUI.Ink);
            _stats = RetroUI.Label(RetroUI.Rect(_root, "Stats", new Vector2(0f, 1f), Vector2.one, new Vector2(8f, -112f), new Vector2(-6f, -42f)),
                string.Empty, 8, RetroUI.Ink, TextAnchor.UpperLeft);
            _stats.lineSpacing = 1.15f;

            string[] bars = { "POWER", "WEIGHT", "GRIP", "TOP SPEED" };
            Color[] fills = { RetroUI.Red, new Color(0.45f, 0.65f, 1f), RetroUI.Green, RetroUI.Accent };
            _bars = new Image[bars.Length];
            for (int i = 0; i < bars.Length; i++)
            {
                float y = -118f - i * 13f;
                RetroUI.Label(RetroUI.Rect(_root, bars[i], new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(8f, y - 10f), new Vector2(60f, y)),
                    bars[i], 8, RetroUI.Ink, TextAnchor.MiddleLeft);
                RectTransform track = RetroUI.Rect(_root, bars[i] + " Bar", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(62f, y - 9f), new Vector2(-8f, y - 1f));
                RetroUI.Panel(track, new Color(0.10f, 0.12f, 0.16f, 0.95f));
                RectTransform fill = RetroUI.Rect(track, "Fill", Vector2.zero, new Vector2(0.5f, 1f));
                _bars[i] = RetroUI.SpriteImage(fill, RetroArt.Gradient, fills[i]);
                RetroUI.SegmentOverlay(track);
            }

            if (withNote)
            {
                _note = RetroUI.Label(RetroUI.Rect(_root, "Note", new Vector2(0f, 1f), Vector2.one, new Vector2(8f, -196f), new Vector2(-6f, -172f)),
                    string.Empty, 8, RetroUI.Accent, TextAnchor.UpperLeft);
                _note.lineSpacing = 1.15f;
            }
        }

        private RectTransform Badge(string name, float x, float width, Color color, out Text label, Color ink)
        {
            RectTransform pill = RetroUI.Box(_root, name, new Vector2(0f, 1f), new Vector2(x, -27f), new Vector2(width, 12f));
            RetroUI.Pill(pill, color);
            label = RetroUI.Label(RetroUI.Rect(pill, "Text", Vector2.zero, Vector2.one), string.Empty, 8, ink, TextAnchor.MiddleCenter, false);
            return pill;
        }

        /// <summary>Sizes a badge to its text and lines the badges up from the left.</summary>
        private static float Fit(RectTransform pill, Text label, float x)
        {
            float width = Mathf.Max(18f, label.preferredWidth + 8f);
            pill.anchoredPosition = new Vector2(x, pill.anchoredPosition.y);
            pill.sizeDelta = new Vector2(width, pill.sizeDelta.y);
            return x + width + 3f;
        }

        public static string LayoutCode(DriveLayout layout) => layout == DriveLayout.AWD ? "4WD" : layout.ToString();

        public void Show(CarSpec spec, string note = null, Color? noteColor = null)
        {
            if (spec == null) return;
            _name.text = spec.DisplayName;
            _year.text = spec.year.ToString();
            _class.text = string.IsNullOrEmpty(spec.carClass) ? "-" : spec.carClass.ToUpperInvariant();
            _drive.text = LayoutCode(spec.layout);
            float x = Fit(_yearPill, _year, 8f);
            x = Fit(_classPill, _class, x);
            Fit(_drivePill, _drive, x);
            _drivetrain.sprite = RetroArt.Drivetrain(spec.layout);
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
