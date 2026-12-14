using System;
using System.Collections.Generic;
using GTR.Career;
using UnityEngine;
using UnityEngine.UI;

namespace GTR.UI
{
    /// <summary>
    /// The payout after a career race: place, prize money, clean-race bonus, XP filling the level
    /// bar (rolling over on a level-up), gifts and unlocks, and the championship table for a round.
    /// </summary>
    public class CareerRewards : MonoBehaviour
    {
        private const float CountSeconds = 1.6f;
        private const float Width = 412f;
        private const float RightColumn = 246f;

        private CareerResult _result;
        private MenuList _menu;
        private Text _xpText, _levelText, _creditsText;
        private RectTransform _xpFill;
        private float _t;

        public void Build(Camera camera, CareerResult result, IList<(string label, Action action, Func<bool> enabled)> actions)
        {
            _result = result;
            Canvas canvas = RetroUI.CreateCanvas(camera, "Career Rewards", 45);
            canvas.transform.SetParent(transform, false);
            Transform root = canvas.transform;
            RetroUI.Panel(RetroUI.Rect(root, "Dim", Vector2.zero, Vector2.one), new Color(0f, 0f, 0f, 0.45f));

            // Left: place, money and XP. Right: the championship table, or what the race unlocked.
            // With a table, the unlock lines go under the money on the left instead.
            bool table = result.Standings != null && result.Standings.Count > 0;
            float width = Width;
            float menuHeight = 8f + 14f * actions.Count;
            float left = 150f + (table ? result.Lines.Count * 10f : 0f)
                         + (result.PoleBonus > 0 ? 11f : 0f) + (result.GridPosition > 0 ? 11f : 0f);
            float right = 52f + (table ? result.Standings.Count * 11f : result.Lines.Count * 10f);
            float height = Mathf.Clamp(Mathf.Max(left, right) + menuHeight, 120f, 232f);
            float bottom = -(height - menuHeight - 2f);

            RectTransform panel = RetroUI.Box(root, "Panel", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(width, height));
            RetroUI.Frame(panel, new Color(0.04f, 0.06f, 0.12f, 0.94f));

            CareerEvent e = result.Event;
            string title = e.IsRound
                ? $"{e.Championship.Name.ToUpperInvariant()}  ·  ROUND {e.Round + 1} OF {e.Championship.Rounds.Count}"
                : e.Name.ToUpperInvariant();
            Line(panel, "Title", 10f, -4f, width - 20f, 16f, title, 12, RetroUI.Accent);
            Line(panel, "Track", 10f, -18f, width - 20f, 10f, CareerCalendar.TrackName(e.Scene), 8, RetroUI.Dim);

            // ---- left column: place and money
            float y = -32f;
            string place = result.Position == 1 ? "YOU WIN!" : $"FINISHED  P{result.Position}  OF {result.Starters}";
            RetroUI.Icon(panel, result.Position <= 3 ? RetroIcon.Trophy : RetroIcon.Flag, new Vector2(0f, 1f), new Vector2(10f, y - 1f),
                result.Position <= 3 ? RetroArt.PlaceColor(result.Position) : RetroUI.Ink);
            Line(panel, "Place", 30f, y, 210f, 16f, place, 14, result.Position == 1 ? RetroUI.Accent : RetroUI.Ink);
            y -= 18f;
            if (result.GridPosition > 0)
            {
                int gained = result.GridPosition - result.Position;
                string from = gained > 0 ? $"Started P{result.GridPosition}, up {gained}"
                    : gained < 0 ? $"Started P{result.GridPosition}, down {-gained}"
                    : $"Started P{result.GridPosition}";
                Line(panel, "Grid", 10f, y, 230f, 10f, from, 8, RetroUI.Dim);
                y -= 11f;
            }
            if (result.FirstWin) { Line(panel, "First", 10f, y, 230f, 10f, "First win in this event", 8, RetroUI.Green); y -= 11f; }

            Row(panel, "Prize", y, "Prize money", CareerProgress.Credits(result.Prize)); y -= 11f;
            Row(panel, "Clean", y, "Clean race bonus", result.Clean ? CareerProgress.Credits(result.CleanBonus) : "reset used"); y -= 11f;
            if (result.PoleBonus > 0) { Row(panel, "Pole", y, "Pole position bonus", CareerProgress.Credits(result.PoleBonus)); y -= 11f; }
            Row(panel, "Xp", y, "Experience", $"+{result.Xp:#,0} XP"); y -= 15f;

            _levelText = Line(panel, "Level", 10f, y, 80f, 10f, string.Empty, 9, RetroUI.Accent);
            RectTransform bar = RetroUI.Rect(panel, "XP Bar", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(62f, y - 8f), new Vector2(230f, y - 2f));
            RetroUI.Panel(bar, new Color(0.10f, 0.12f, 0.16f, 0.95f));
            _xpFill = RetroUI.Rect(bar, "Fill", Vector2.zero, new Vector2(0f, 1f));
            RetroUI.SpriteImage(_xpFill, RetroArt.Gradient, RetroUI.Accent);
            RetroUI.SegmentOverlay(bar);
            y -= 11f;
            _xpText = Line(panel, "XP", 62f, y, 168f, 10f, string.Empty, 8, RetroUI.Dim);
            y -= 13f;
            _creditsText = Line(panel, "Credits", 10f, y, 230f, 10f, string.Empty, 9, RetroUI.Ink);
            y -= 14f;

            if (table) Lines(panel, 10f, y, bottom, result.Lines);
            else
            {
                if (result.Lines.Count > 0) Line(panel, "Unlocked", RightColumn, -32f, 150f, 12f, "REWARDS", 10, RetroUI.Accent);
                Lines(panel, RightColumn, -48f, bottom, result.Lines);
            }

            // ---- right column: championship table
            if (table)
            {
                float x = RightColumn;
                string heading = result.ChampionshipOver
                    ? (result.ChampionshipPosition == 1 ? "CHAMPION!" : $"FINAL STANDINGS  ·  P{result.ChampionshipPosition}")
                    : "CHAMPIONSHIP";
                Line(panel, "Table", x, -32f, 120f, 12f, heading, 10, RetroUI.Accent);
                for (int i = 0; i < result.Standings.Count; i++)
                {
                    ChampionshipEntrant entrant = result.Standings[i];
                    Color color = entrant.player ? RetroUI.Accent : RetroUI.Ink;
                    float ry = -48f - i * 11f;
                    Line(panel, $"P{i}", x, ry, 14f, 10f, (i + 1).ToString(), 8, color);
                    Line(panel, $"N{i}", x + 14f, ry, 80f, 10f, entrant.name, 8, color);
                    Line(panel, $"Pts{i}", x + 94f, ry, 26f, 10f, $"{entrant.points}", 8, color).alignment = TextAnchor.UpperRight;
                }
            }

            RectTransform list = RetroUI.Rect(panel, "Menu", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(12f, 4f), new Vector2(-12f, menuHeight - 4f));
            _menu = new MenuList(list, camera, 10, 14f);
            foreach (var (label, action, enabled) in actions) _menu.AddAction(label, action, enabled);
            _menu.Refresh();
            Animate(0f);
        }

        /// <summary>Level-ups, gifts and unlocks, as many as fit above <paramref name="bottom"/>.</summary>
        private static void Lines(RectTransform panel, float x, float y, float bottom, List<string> lines)
        {
            float w = x < RightColumn ? 230f : Width - RightColumn - 6f;
            for (int i = 0; i < lines.Count; i++)
            {
                bool last = y - 20f < bottom;
                if (last && i < lines.Count - 1)
                {
                    Line(panel, "More", x, y, w, 10f, $"...and {lines.Count - i} more", 8, RetroUI.Dim);
                    return;
                }
                string text = lines[i];
                bool big = text.StartsWith("LEVEL ");
                Line(panel, $"Line{i}", x, y, w, 10f, big ? $"LEVEL UP!  {text.Substring(6)}" : text, big ? 9 : 8,
                    big ? RetroUI.Accent : RetroUI.Ink);
                y -= 10f;
            }
        }

        private static Text Line(RectTransform panel, string name, float x, float y, float w, float h, string text, int size, Color color)
        {
            RectTransform rect = RetroUI.Rect(panel, name, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x, y - h), new Vector2(x + w, y));
            return RetroUI.Label(rect, text, size, color, TextAnchor.UpperLeft);
        }

        private static void Row(RectTransform panel, string name, float y, string label, string value)
        {
            Line(panel, name, 10f, y, 120f, 10f, label, 8, RetroUI.Dim);
            Line(panel, name + " Value", 130f, y, 100f, 10f, value, 8, RetroUI.Ink).alignment = TextAnchor.UpperRight;
        }

        /// <summary>Call every frame while the rewards are showing.</summary>
        public void Tick()
        {
            _menu.Tick();
            if (_t < 1f)
            {
                _t = Mathf.Min(1f, _t + Time.unscaledDeltaTime / CountSeconds);
                Animate(_t);
            }
        }

        private void Animate(float t)
        {
            float eased = 1f - (1f - t) * (1f - t);
            int xp = Mathf.RoundToInt(Mathf.Lerp(_result.XpBefore, _result.XpAfter, eased));
            int level = CareerProgress.LevelForXp(xp);
            _levelText.text = $"LEVEL {level}";
            _xpFill.anchorMax = new Vector2(CareerProgress.LevelProgress(xp), 1f);
            _xpText.text = level >= CareerProgress.MaxLevel
                ? $"{xp:#,0} XP  ·  top level"
                : $"{xp:#,0} / {CareerProgress.XpForLevel(level + 1):#,0} XP";
            int credits = Mathf.RoundToInt(Mathf.Lerp(_result.CreditsAfter - _result.Credits, _result.CreditsAfter, eased));
            _creditsText.text = $"Credits   {CareerProgress.Credits(credits)}";
        }
    }
}
