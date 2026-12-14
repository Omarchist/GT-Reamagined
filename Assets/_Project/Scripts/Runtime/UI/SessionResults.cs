using System;
using System.Collections.Generic;
using GTR.Race;
using UnityEngine;
using UnityEngine.UI;

namespace GTR.UI
{
    /// <summary>
    /// The classification after practice or qualifying: everyone's best lap, the gap to the
    /// fastest and how many laps they did. After qualifying it's the starting grid.
    /// </summary>
    public class SessionResults : MonoBehaviour
    {
        private const float RowHeight = 12f;

        private MenuList _menu;

        public void Build(Camera camera, SessionDirector session, string trackName, IList<(string label, Action action, Func<bool> enabled)> actions)
        {
            Canvas canvas = RetroUI.CreateCanvas(camera, "Session Results", 40);
            canvas.transform.SetParent(transform, false);
            Transform root = canvas.transform;
            RetroUI.Panel(RetroUI.Rect(root, "Dim", Vector2.zero, Vector2.one), new Color(0f, 0f, 0f, 0.35f));

            IReadOnlyList<RaceEntrant> standings = session.Standings;
            int count = standings.Count;
            float menuHeight = 8f + 14f * actions.Count;
            float height = 56f + count * RowHeight + menuHeight;
            RectTransform panel = RetroUI.Box(root, "Panel", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(340f, height));
            RetroUI.Frame(panel, new Color(0.04f, 0.06f, 0.12f, 0.92f));

            bool qualifying = session.Kind == SessionKind.Qualifying;
            string title = qualifying ? "QUALIFYING  ·  STARTING GRID" : $"{RaceWeekend.SessionName(session.Kind)} RESULTS";
            RetroUI.SpriteImage(RetroUI.Box(panel, "Stripes", new Vector2(0f, 1f), new Vector2(8f, -4f), new Vector2(26f, 16f)), RetroArt.Stripes, Color.white);
            RetroUI.Label(RetroUI.Rect(panel, "Title", new Vector2(0f, 1f), Vector2.one, new Vector2(38f, -20f), new Vector2(-10f, -4f)),
                title, 14, RetroUI.Accent, TextAnchor.MiddleLeft);
            RetroUI.Label(RetroUI.Rect(panel, "Track", new Vector2(0f, 1f), Vector2.one, new Vector2(10f, -20f), new Vector2(-10f, -4f)),
                trackName, 8, RetroUI.Dim, TextAnchor.MiddleRight);

            RaceEntrant me = session.Player;
            string note = me == null ? string.Empty
                : me.BestLap <= 0f ? (qualifying ? "No time set: you start from the back." : "No time set.")
                : qualifying ? (me.Position == 1 ? "POLE POSITION!" : $"You start P{me.Position}.")
                : $"Your best: {LapTimer.Format(me.BestLap)}, P{me.Position}.";
            if (HasSimulated(standings)) note += "  * laps worked out after the session was ended early";
            RetroUI.Label(RetroUI.Rect(panel, "Note", new Vector2(0f, 1f), Vector2.one, new Vector2(10f, -32f), new Vector2(-10f, -22f)),
                note, 8, me != null && me.Position == 1 && me.BestLap > 0f ? RetroUI.Accent : RetroUI.Ink, TextAnchor.MiddleLeft);

            float[] columns = { 10f, 30f, 98f, 214f, 262f, 306f };
            string[] headings = { "POS", "DRIVER", "CAR", "BEST LAP", "GAP", "LAPS" };
            for (int c = 0; c < columns.Length; c++)
                Cell(panel, $"H{c}", columns[c], -44f, headings[c], RetroUI.Dim);

            for (int r = 0; r < count; r++)
            {
                RaceEntrant e = standings[r];
                float y = -56f - r * RowHeight;
                Color color = e.IsPlayer ? RetroUI.Accent : RetroUI.Ink;
                string best = e.BestLap > 0f ? LapTimer.Format(e.BestLap) + (e.Simulated ? "*" : string.Empty) : "--:--.---";
                string[] cells =
                {
                    (r + 1).ToString(),
                    e.IsPlayer ? "YOU" : e.Name,
                    e.Car != null && e.Car.Spec != null ? e.Car.Spec.DisplayName : "?",
                    best,
                    session.GapText(e),
                    e.Laps != null ? e.Laps.LapsCompleted.ToString() : "0",
                };
                if (r % 2 == 1)
                    RetroUI.Panel(RetroUI.Rect(panel, $"Stripe{r}", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(6f, y - RowHeight), new Vector2(-6f, y)),
                        new Color(1f, 1f, 1f, 0.04f));
                for (int c = 0; c < columns.Length; c++)
                    Cell(panel, $"R{r}C{c}", columns[c], y, cells[c], c == 0 && r < 3 && e.BestLap > 0f ? RetroArt.PlaceColor(r + 1) : color);
            }

            RectTransform list = RetroUI.Rect(panel, "Menu", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(12f, 4f), new Vector2(-12f, menuHeight - 4f));
            _menu = new MenuList(list, camera, 10, 14f);
            foreach (var (label, action, enabled) in actions) _menu.AddAction(label, action, enabled);
            _menu.Refresh();
        }

        private static bool HasSimulated(IReadOnlyList<RaceEntrant> standings)
        {
            foreach (RaceEntrant e in standings) if (e.Simulated) return true;
            return false;
        }

        private static Text Cell(RectTransform panel, string name, float x, float y, string text, Color color)
        {
            RectTransform rect = RetroUI.Rect(panel, name, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x, y - RowHeight), new Vector2(x + 116f, y));
            return RetroUI.Label(rect, text, 8, color, TextAnchor.MiddleLeft);
        }

        /// <summary>Call every frame while the results are showing.</summary>
        public void Tick() => _menu.Tick();
    }
}
