using System;
using System.Collections.Generic;
using GTR.Race;
using UnityEngine;
using UnityEngine.UI;

namespace GTR.UI
{
    /// <summary>
    /// The results board after a quick race: finishing order, times or gaps, best laps.
    /// Cars still running fill in as they cross the line.
    /// </summary>
    public class RaceResults : MonoBehaviour
    {
        private const float RowHeight = 12f;

        private RaceDirector _race;
        private MenuList _menu;
        private readonly List<Text[]> _rows = new List<Text[]>();
        private float _refresh;

        public void Build(Camera camera, RaceDirector race, string trackName, Action restart, Action exit)
        {
            Build(camera, race, trackName, new List<(string, Action, Func<bool>)>
            {
                ("Race again", restart, null),
                ("Exit to menu", exit, () => Application.CanStreamedLevelBeLoaded(GameSession.MainMenuScene)),
            });
        }

        /// <summary>The board with its own menu rows under it (a career race just has "Continue").</summary>
        public void Build(Camera camera, RaceDirector race, string trackName, IList<(string label, Action action, Func<bool> enabled)> actions)
        {
            _race = race;
            Canvas canvas = RetroUI.CreateCanvas(camera, "Results", 40);
            canvas.transform.SetParent(transform, false);
            Transform root = canvas.transform;
            RetroUI.Panel(RetroUI.Rect(root, "Dim", Vector2.zero, Vector2.one), new Color(0f, 0f, 0f, 0.35f));

            int count = race.Entrants.Count;
            float menuHeight = 8f + 14f * actions.Count;
            float height = 44f + count * RowHeight + menuHeight;
            RectTransform panel = RetroUI.Box(root, "Panel", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(330f, height));
            RetroUI.Frame(panel, new Color(0.04f, 0.06f, 0.12f, 0.92f));

            RetroUI.SpriteImage(RetroUI.Box(panel, "Stripes", new Vector2(0f, 1f), new Vector2(8f, -4f), new Vector2(26f, 16f)), RetroArt.Stripes, Color.white);
            RetroUI.Label(RetroUI.Rect(panel, "Title", new Vector2(0f, 1f), Vector2.one, new Vector2(38f, -20f), new Vector2(-10f, -4f)),
                "RACE RESULTS", 14, RetroUI.Accent, TextAnchor.MiddleLeft);
            RetroUI.SpriteImage(RetroUI.Rect(panel, "Rule", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(8f, -24f), new Vector2(-8f, -23f)),
                RetroArt.Band, RetroUI.Accent);
            RetroUI.Label(RetroUI.Rect(panel, "Track", new Vector2(0f, 1f), Vector2.one, new Vector2(10f, -20f), new Vector2(-10f, -4f)),
                $"{trackName}  ·  {race.TotalLaps} {(race.TotalLaps == 1 ? "lap" : "laps")}", 8, RetroUI.Dim, TextAnchor.MiddleRight);

            float[] columns = { 10f, 30f, 100f, 222f, 270f };
            string[] headings = { "POS", "DRIVER", "CAR", "TIME", "BEST LAP" };
            for (int c = 0; c < columns.Length; c++)
                Cell(panel, $"H{c}", columns[c], -34f, headings[c], RetroUI.Dim);

            for (int r = 0; r < count; r++)
            {
                float y = -46f - r * RowHeight;
                var cells = new Text[columns.Length];
                if (r % 2 == 1)
                    RetroUI.Panel(RetroUI.Rect(panel, $"Stripe{r}", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(6f, y - RowHeight), new Vector2(-6f, y)),
                        new Color(1f, 1f, 1f, 0.04f));
                for (int c = 0; c < columns.Length; c++) cells[c] = Cell(panel, $"R{r}C{c}", columns[c], y, string.Empty, RetroUI.Ink);
                _rows.Add(cells);
            }

            RectTransform list = RetroUI.Rect(panel, "Menu", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(12f, 4f), new Vector2(-12f, menuHeight - 4f));
            _menu = new MenuList(list, camera, 10, 14f);
            foreach (var (label, action, enabled) in actions) _menu.AddAction(label, action, enabled);
            _menu.Refresh();
            Fill();
        }

        private static Text Cell(RectTransform panel, string name, float x, float y, string text, Color color)
        {
            RectTransform rect = RetroUI.Rect(panel, name, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x, y - RowHeight), new Vector2(x + 120f, y));
            return RetroUI.Label(rect, text, 8, color, TextAnchor.MiddleLeft);
        }

        /// <summary>Call every frame while the results are showing.</summary>
        public void Tick()
        {
            _menu.Tick();
            _refresh -= Time.unscaledDeltaTime;
            if (_refresh <= 0f) Fill();
        }

        private void Fill()
        {
            _refresh = 0.25f;
            IReadOnlyList<RaceEntrant> standings = _race.Standings;
            for (int r = 0; r < _rows.Count && r < standings.Count; r++)
            {
                RaceEntrant e = standings[r];
                Text[] cells = _rows[r];
                cells[0].text = e.Position.ToString();
                cells[1].text = e.Name;
                cells[2].text = e.Car != null && e.Car.Spec != null ? e.Car.Spec.DisplayName : "?";
                cells[3].text = _race.ResultText(e);
                cells[4].text = LapTimer.Format(e.BestLap);
                Color color = e.IsPlayer ? RetroUI.Accent : e.Finished ? RetroUI.Ink : RetroUI.Dim;
                foreach (Text cell in cells) cell.color = color;
                if (e.Position <= 3 && e.Finished) cells[0].color = RetroArt.PlaceColor(e.Position);
            }
        }
    }
}
