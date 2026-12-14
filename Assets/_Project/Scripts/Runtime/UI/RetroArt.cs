using System.Collections.Generic;
using GTR.Vehicles;
using GTR.Weather;
using UnityEngine;

namespace GTR.UI
{
    /// <summary>Small pixel-art icons drawn by <see cref="RetroArt"/>.</summary>
    public enum RetroIcon
    {
        None,
        Flag, Stopwatch, Sun, Moon, Dawn, Cloud, Rain, Trophy, Car, Cog, Film, Cone, Coin, Lock, Star,
        Garage, Wheel, Power, Back, Calendar, Road, Helmet, Gearbox, Note, Speaker, Monitor, Camera,
        ArrowLeft, ArrowRight, ArrowUp, ArrowDown,
    }

    /// <summary>
    /// All of the UI's graphics, drawn pixel by pixel in code at start-up: icons, bevelled panel
    /// edges, gradients, the speed-stripe motif, the tachometer face, drivetrain diagrams and track
    /// maps. Nothing is loaded from disk, so every picture is original and stays chunky and
    /// point-filtered like the rest of the game. Sprites use 100 pixels per unit, so one texel is one
    /// virtual pixel on a <see cref="RetroUI"/> canvas.
    /// </summary>
    public static class RetroArt
    {
        private const float PixelsPerUnit = 100f;

        public static readonly Color Gold = new Color(1f, 0.80f, 0.22f);
        public static readonly Color Silver = new Color(0.80f, 0.84f, 0.90f);
        public static readonly Color Bronze = new Color(0.86f, 0.52f, 0.28f);
        public static readonly Color Orange = new Color(1f, 0.50f, 0.12f);

        /// <summary>Gold, silver and bronze for the top three, plain ink after that.</summary>
        public static Color PlaceColor(int position)
        {
            switch (position)
            {
                case 1: return Gold;
                case 2: return Silver;
                case 3: return Bronze;
                default: return RetroUI.Ink;
            }
        }

        /// <summary>Sun, moon or a sunrise for a time of day (a star for random).</summary>
        public static RetroIcon TimeIcon(TimeOfDay time)
        {
            switch (time)
            {
                case TimeOfDay.Dawn:
                case TimeOfDay.Dusk: return RetroIcon.Dawn;
                case TimeOfDay.Night: return RetroIcon.Moon;
                case TimeOfDay.Day: return RetroIcon.Sun;
                default: return RetroIcon.Star;
            }
        }

        /// <summary>The sky at a clock hour: night, a low sun around dawn and dusk, or the sun.</summary>
        public static RetroIcon TimeIcon(float hour)
        {
            hour = Mathf.Repeat(hour, 24f);
            if (hour < 5.5f || hour >= 20f) return RetroIcon.Moon;
            if (hour < 8f || hour >= 17.5f) return RetroIcon.Dawn;
            return RetroIcon.Sun;
        }

        public static Color TimeColor(RetroIcon icon) =>
            icon == RetroIcon.Moon ? new Color(0.75f, 0.82f, 1f) : icon == RetroIcon.Dawn ? Orange : icon == RetroIcon.Sun ? Gold : RetroUI.Dim;

        /// <summary>Cloud or rain for the weather; dry has no icon (a star for random).</summary>
        public static RetroIcon WeatherIcon(WeatherKind kind)
        {
            switch (kind)
            {
                case WeatherKind.Overcast: return RetroIcon.Cloud;
                case WeatherKind.LightRain:
                case WeatherKind.HeavyRain: return RetroIcon.Rain;
                case WeatherKind.Dry: return RetroIcon.None;
                default: return RetroIcon.Star;
            }
        }

        public static Color WeatherColor(WeatherKind kind) =>
            kind == WeatherKind.HeavyRain ? new Color(0.45f, 0.65f, 1f) : kind == WeatherKind.LightRain ? new Color(0.65f, 0.8f, 1f)
            : kind == WeatherKind.Overcast ? Silver : RetroUI.Dim;

        private static Texture2D NewTexture(int w, int h, string name)
        {
            return new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = name,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };
        }

        private static Sprite MakeSprite(Texture2D tex, Vector4 border = default)
        {
            Sprite sprite = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f),
                PixelsPerUnit, 0, SpriteMeshType.FullRect, border);
            sprite.name = tex.name;
            sprite.hideFlags = HideFlags.DontSave;
            return sprite;
        }

        // ------------------------------------------------------------ icons

        private static readonly Dictionary<RetroIcon, Sprite> Icons = new Dictionary<RetroIcon, Sprite>();

        /// <summary>
        /// A white icon (tint it with the Image colour) with a dark outline already drawn round it.
        /// Patterns: '#' full, '+' dark shade, '.' clear.
        /// </summary>
        public static Sprite Icon(RetroIcon icon)
        {
            if (icon == RetroIcon.None) return null;
            if (Icons.TryGetValue(icon, out Sprite sprite) && sprite != null) return sprite;
            string[] rows = Pattern(icon);
            int pw = rows[0].Length, ph = rows.Length;
            int w = pw + 2, h = ph + 2;
            Texture2D tex = NewTexture(w, h, "Icon " + icon);
            var pixels = new Color32[w * h];

            char At(int ax, int ay) => ax < 0 || ay < 0 || ax >= pw || ay >= ph ? '.' : rows[ay][ax];

            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int px = x - 1, py = ph - 1 - (y - 1); // pattern row 0 is the top
                    char c = At(px, py);
                    Color32 color = new Color32(0, 0, 0, 0);
                    if (c == '#') color = new Color32(255, 255, 255, 255);
                    else if (c == '+') color = new Color32(70, 74, 86, 255);
                    else
                    {
                        bool edge = false;
                        for (int dy = -1; dy <= 1 && !edge; dy++)
                            for (int dx = -1; dx <= 1 && !edge; dx++)
                                if (At(px + dx, py + dy) != '.') edge = true;
                        if (edge) color = new Color32(0, 0, 0, 210);
                    }
                    pixels[y * w + x] = color;
                }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            sprite = MakeSprite(tex);
            Icons[icon] = sprite;
            return sprite;
        }

        private static string[] Pattern(RetroIcon icon)
        {
            switch (icon)
            {
                case RetroIcon.Flag: return new[]
                {
                    "#.##++##++##",
                    "#.##++##++##",
                    "#.++##++##++",
                    "#.++##++##++",
                    "#.##++##++##",
                    "#.##++##++##",
                    "#...........",
                    "#...........",
                    "#...........",
                    "#...........",
                    "#...........",
                };
                case RetroIcon.Stopwatch: return new[]
                {
                    "....####....",
                    ".....##.....",
                    "...######...",
                    "..#......#..",
                    ".#....#...#.",
                    ".#....#...#.",
                    ".#....###.#.",
                    ".#........#.",
                    ".#........#.",
                    "..#......#..",
                    "...######...",
                };
                case RetroIcon.Sun: return new[]
                {
                    ".....#.....",
                    ".#...#...#.",
                    "..#.....#..",
                    "....###....",
                    "...#####...",
                    "##.#####.##",
                    "...#####...",
                    "....###....",
                    "..#.....#..",
                    ".#...#...#.",
                    ".....#.....",
                };
                case RetroIcon.Moon: return new[]
                {
                    "...####....",
                    "..###......",
                    ".###.......",
                    ".###.......",
                    "####.......",
                    "####.......",
                    "####.......",
                    ".###.......",
                    ".####....#.",
                    "..#######..",
                    "...#####...",
                };
                case RetroIcon.Dawn: return new[]
                {
                    "............",
                    ".....##.....",
                    "..#..##..#..",
                    "...#....#...",
                    ".....##.....",
                    "...######...",
                    "#.########.#",
                    "############",
                    "............",
                    "..########..",
                    "............",
                    "....####....",
                };
                case RetroIcon.Cloud: return new[]
                {
                    "....###.....",
                    "...#####....",
                    "..######.##.",
                    ".###########",
                    "############",
                    "############",
                    ".##########.",
                };
                case RetroIcon.Rain: return new[]
                {
                    "....###.....",
                    "...#####....",
                    "..######.##.",
                    ".###########",
                    "############",
                    ".##########.",
                    "............",
                    "..#...#...#.",
                    ".#...#...#..",
                    "............",
                    "...#...#....",
                    "..#...#.....",
                };
                case RetroIcon.Trophy: return new[]
                {
                    "..########..",
                    "#.########.#",
                    "#.########.#",
                    ".#.######.#.",
                    "...######...",
                    "....####....",
                    ".....##.....",
                    ".....##.....",
                    "....####....",
                    "...######...",
                    "...######...",
                };
                case RetroIcon.Car: return new[]
                {
                    "....#####...",
                    "...#+++#+#..",
                    ".###########",
                    "############",
                    "############",
                    "##++####++##",
                    "..++....++..",
                };
                case RetroIcon.Cog: return new[]
                {
                    "....####....",
                    ".##.####.##.",
                    ".##########.",
                    "..###..###..",
                    "####....####",
                    "###......###",
                    "###......###",
                    "####....####",
                    "..###..###..",
                    ".##########.",
                    ".##.####.##.",
                    "....####....",
                };
                case RetroIcon.Film: return new[]
                {
                    "############",
                    "#+#+#+#+#+##",
                    "############",
                    "#...#......#",
                    "#...##.....#",
                    "#...###....#",
                    "#...##.....#",
                    "#...#......#",
                    "############",
                    "#+#+#+#+#+##",
                    "############",
                };
                case RetroIcon.Cone: return new[]
                {
                    ".....##.....",
                    ".....##.....",
                    "....####....",
                    "....++++....",
                    "...######...",
                    "...######...",
                    "..++++++++..",
                    "..########..",
                    ".##########.",
                    "############",
                };
                case RetroIcon.Coin: return new[]
                {
                    "...######...",
                    "..########..",
                    ".###++++###.",
                    "###+####+###",
                    "###+########",
                    "###+########",
                    "###+########",
                    "###+####+###",
                    ".###++++###.",
                    "..########..",
                    "...######...",
                };
                case RetroIcon.Lock: return new[]
                {
                    "...####...",
                    "..#....#..",
                    "..#....#..",
                    "..#....#..",
                    "##########",
                    "##########",
                    "####++####",
                    "####++####",
                    "#####+####",
                    "##########",
                };
                case RetroIcon.Star: return new[]
                {
                    ".....##.....",
                    ".....##.....",
                    "....####....",
                    "############",
                    ".##########.",
                    "..########..",
                    "...######...",
                    "...######...",
                    "..###..###..",
                    "..##....##..",
                    ".##......##.",
                };
                case RetroIcon.Garage: return new[]
                {
                    ".....##.....",
                    "...######...",
                    ".##########.",
                    "############",
                    ".##########.",
                    ".#........#.",
                    ".#.######.#.",
                    ".#........#.",
                    ".#.######.#.",
                    ".#........#.",
                    ".#.######.#.",
                };
                case RetroIcon.Wheel: return new[]
                {
                    "...######...",
                    "..#......#..",
                    ".#........#.",
                    "#..........#",
                    "#..........#",
                    "############",
                    "#....##....#",
                    "#....##....#",
                    ".#...##...#.",
                    "..#..##..#..",
                    "...######...",
                };
                case RetroIcon.Power: return new[]
                {
                    ".....##.....",
                    "..#..##..#..",
                    ".#...##...#.",
                    "#....##....#",
                    "#....##....#",
                    "#..........#",
                    "#..........#",
                    ".#........#.",
                    "..#......#..",
                    "...######...",
                };
                case RetroIcon.Back: return new[]
                {
                    "...#.......",
                    "..##.......",
                    ".##########",
                    "###########",
                    ".##########",
                    "..##.......",
                    "...#.......",
                };
                case RetroIcon.Calendar: return new[]
                {
                    "..#....#....",
                    "############",
                    "############",
                    "#..........#",
                    "#.##.##.##.#",
                    "#.##.##.##.#",
                    "#..........#",
                    "#.##.##.##.#",
                    "#.##.##.##.#",
                    "#..........#",
                    "############",
                };
                case RetroIcon.Road: return new[]
                {
                    "....#..#....",
                    "....#..#....",
                    "...#....#...",
                    "...#.##.#...",
                    "..#......#..",
                    "..#..##..#..",
                    ".#........#.",
                    ".#...##...#.",
                    "#..........#",
                    "#....##....#",
                };
                case RetroIcon.Helmet: return new[]
                {
                    "...######...",
                    ".##########.",
                    "############",
                    "####++++++++",
                    "###+++++++++",
                    "####++++++++",
                    "############",
                    "############",
                    ".##########.",
                    "..########..",
                };
                case RetroIcon.Gearbox: return new[]
                {
                    "#...#...#",
                    "#...#...#",
                    "#...#...#",
                    "#########",
                    "#...#...#",
                    "#...#...#",
                    "#...#...#",
                };
                case RetroIcon.Note: return new[]
                {
                    "....######..",
                    "....######..",
                    "....#....#..",
                    "....#....#..",
                    "....#....#..",
                    "....#....#..",
                    "..###..###..",
                    ".####.####..",
                    ".####.####..",
                    "..##...##...",
                };
                case RetroIcon.Speaker: return new[]
                {
                    "......#.....",
                    ".....##..#..",
                    "....###...#.",
                    "#######.#..#",
                    "#######..#.#",
                    "#######..#.#",
                    "#######.#..#",
                    "....###...#.",
                    ".....##..#..",
                    "......#.....",
                };
                case RetroIcon.Monitor: return new[]
                {
                    "############",
                    "#..........#",
                    "#.+.+.+.+..#",
                    "#..........#",
                    "#.+.+.+.+..#",
                    "#..........#",
                    "############",
                    ".....##.....",
                    "...######...",
                };
                case RetroIcon.Camera: return new[]
                {
                    "...###......",
                    "############",
                    "#....##....#",
                    "#...#..#...#",
                    "#..#....#..#",
                    "#..#....#..#",
                    "#...#..#...#",
                    "#....##....#",
                    "############",
                };
                case RetroIcon.ArrowLeft: return new[]
                {
                    "...#",
                    "..##",
                    ".###",
                    "####",
                    ".###",
                    "..##",
                    "...#",
                };
                case RetroIcon.ArrowRight: return new[]
                {
                    "#...",
                    "##..",
                    "###.",
                    "####",
                    "###.",
                    "##..",
                    "#...",
                };
                case RetroIcon.ArrowUp: return new[]
                {
                    "...#...",
                    "..###..",
                    ".#####.",
                    "#######",
                };
                default: return new[]
                {
                    "#######",
                    ".#####.",
                    "..###..",
                    "...#...",
                };
            }
        }

        // ------------------------------------------------------------ panels

        private static Sprite _frame, _gradient, _fade, _band, _pill, _circle, _stripes, _segments;

        /// <summary>
        /// A bevelled edge for panels (sliced, clear in the middle): a dark outline, a lit top and
        /// left edge and a shaded bottom and right edge. Drawn untinted over the panel's fill.
        /// </summary>
        public static Sprite Frame
        {
            get
            {
                if (_frame != null) return _frame;
                const int s = 12;
                Texture2D tex = NewTexture(s, s, "Frame");
                var px = new Color32[s * s];
                Color32 outline = new Color32(0, 0, 0, 220);
                Color32 light = new Color32(150, 165, 200, 255);
                Color32 dark = new Color32(24, 28, 44, 255);
                Color32 clear = new Color32(0, 0, 0, 0);
                for (int y = 0; y < s; y++)
                    for (int x = 0; x < s; x++)
                    {
                        int d = Mathf.Min(Mathf.Min(x, y), Mathf.Min(s - 1 - x, s - 1 - y));
                        Color32 c = clear;
                        if (d == 0) c = outline;
                        else if (d == 1) c = (y == s - 2 && x < s - 2) || (x == 1 && y > 1) ? light : dark;
                        px[y * s + x] = c;
                    }
                tex.SetPixels32(px);
                tex.Apply(false, true);
                return _frame = MakeSprite(tex, new Vector4(3f, 3f, 3f, 3f));
            }
        }

        /// <summary>White at the top fading to grey at the bottom: tint it for a lit panel.</summary>
        public static Sprite Gradient
        {
            get
            {
                if (_gradient != null) return _gradient;
                const int h = 32;
                Texture2D tex = NewTexture(4, h, "Gradient");
                var px = new Color32[4 * h];
                for (int y = 0; y < h; y++)
                {
                    byte v = (byte)Mathf.RoundToInt(Mathf.Lerp(140f, 255f, y / (h - 1f)));
                    for (int x = 0; x < 4; x++) px[y * 4 + x] = new Color32(v, v, v, 255);
                }
                tex.SetPixels32(px);
                tex.Apply(false, true);
                return _gradient = MakeSprite(tex);
            }
        }

        /// <summary>White, solid on the left fading to clear on the right (highlights, heading bands).</summary>
        public static Sprite Fade
        {
            get
            {
                if (_fade != null) return _fade;
                const int w = 32;
                Texture2D tex = NewTexture(w, 2, "Fade");
                var px = new Color32[w * 2];
                for (int x = 0; x < w; x++)
                {
                    float t = x / (w - 1f);
                    byte a = (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(1.25f - t * 1.25f));
                    px[x] = px[w + x] = new Color32(255, 255, 255, a);
                }
                tex.SetPixels32(px);
                tex.Apply(false, true);
                return _fade = MakeSprite(tex);
            }
        }

        /// <summary>White, clear at both ends and solid in the middle (banners, underlines).</summary>
        public static Sprite Band
        {
            get
            {
                if (_band != null) return _band;
                const int w = 32;
                Texture2D tex = NewTexture(w, 2, "Band");
                var px = new Color32[w * 2];
                for (int x = 0; x < w; x++)
                {
                    float t = Mathf.Abs(x / (w - 1f) * 2f - 1f);
                    byte a = (byte)Mathf.RoundToInt(255f * Mathf.Clamp01((1f - t) * 3f));
                    px[x] = px[w + x] = new Color32(255, 255, 255, a);
                }
                tex.SetPixels32(px);
                tex.Apply(false, true);
                return _band = MakeSprite(tex);
            }
        }

        /// <summary>A rounded white lozenge with a dark rim (badges, key caps, lamps). Sliced.</summary>
        public static Sprite Pill
        {
            get
            {
                if (_pill != null) return _pill;
                string[] rows =
                {
                    "..oooooo..",
                    ".o######o.",
                    "o########o",
                    "o########o",
                    "o########o",
                    "o########o",
                    "o########o",
                    "o########o",
                    ".o######o.",
                    "..oooooo..",
                };
                return _pill = FromRows(rows, "Pill", new Vector4(4f, 4f, 4f, 4f));
            }
        }

        /// <summary>A filled white circle with a dark rim, 9 pixels across (dots, lamps, hubs).</summary>
        public static Sprite Circle
        {
            get
            {
                if (_circle != null) return _circle;
                string[] rows =
                {
                    "...ooo...",
                    ".oo###oo.",
                    ".o#####o.",
                    "o#######o",
                    "o#######o",
                    "o#######o",
                    ".o#####o.",
                    ".oo###oo.",
                    "...ooo...",
                };
                return _circle = FromRows(rows, "Circle", Vector4.zero);
            }
        }

        private static Sprite FromRows(string[] rows, string name, Vector4 border)
        {
            int w = rows[0].Length, h = rows.Length;
            Texture2D tex = NewTexture(w, h, name);
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    char c = rows[h - 1 - y][x];
                    px[y * w + x] = c == '#' ? new Color32(255, 255, 255, 255)
                        : c == 'o' ? new Color32(0, 0, 0, 200)
                        : new Color32(0, 0, 0, 0);
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return MakeSprite(tex, border);
        }

        /// <summary>The game's motif: three slanted racing stripes, red, orange and gold (drawn untinted).</summary>
        public static Sprite Stripes
        {
            get
            {
                if (_stripes != null) return _stripes;
                const int w = 26, h = 16;
                Texture2D tex = NewTexture(w, h, "Stripes");
                var px = new Color32[w * h];
                Color32[] colors =
                {
                    new Color32(230, 52, 40, 255),
                    new Color32(255, 128, 30, 255),
                    new Color32(255, 200, 40, 255),
                };
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        // Each stripe leans right by one pixel every two rows.
                        int sx = x - y / 2;
                        Color32 c = new Color32(0, 0, 0, 0);
                        for (int s = 0; s < 3; s++)
                        {
                            int left = 1 + s * 6;
                            if (sx >= left && sx < left + 4) c = colors[s];
                            else if ((sx == left - 1 || sx == left + 4) && c.a == 0) c = new Color32(0, 0, 0, 160);
                        }
                        if (y == 0 || y == h - 1)
                        {
                            // Darken the top and bottom rows a touch so the stripes read as solid bars.
                            if (c.a == 255) c = new Color32((byte)(c.r * 0.7f), (byte)(c.g * 0.7f), (byte)(c.b * 0.7f), 255);
                        }
                        px[y * w + x] = c;
                    }
                tex.SetPixels32(px);
                tex.Apply(false, true);
                return _stripes = MakeSprite(tex);
            }
        }

        /// <summary>A 6-pixel tile with a dark gap on its right: tile it over a bar to split it into segments.</summary>
        public static Sprite Segments
        {
            get
            {
                if (_segments != null) return _segments;
                Texture2D tex = NewTexture(6, 2, "Segments");
                tex.wrapMode = TextureWrapMode.Repeat;
                var px = new Color32[12];
                for (int y = 0; y < 2; y++)
                    for (int x = 0; x < 6; x++)
                        px[y * 6 + x] = x == 5 ? new Color32(4, 6, 12, 255) : new Color32(0, 0, 0, 0);
                tex.SetPixels32(px);
                tex.Apply(false, true);
                return _segments = MakeSprite(tex);
            }
        }

        // ------------------------------------------------------------ 3x5 digits for gauge faces

        private static readonly string[][] Digits =
        {
            new[] { "###", "#.#", "#.#", "#.#", "###" },
            new[] { ".#.", "##.", ".#.", ".#.", "###" },
            new[] { "###", "..#", "###", "#..", "###" },
            new[] { "###", "..#", ".##", "..#", "###" },
            new[] { "#.#", "#.#", "###", "..#", "..#" },
            new[] { "###", "#..", "###", "..#", "###" },
            new[] { "###", "#..", "###", "#.#", "###" },
            new[] { "###", "..#", "..#", ".#.", ".#." },
            new[] { "###", "#.#", "###", "#.#", "###" },
            new[] { "###", "#.#", "###", "..#", "###" },
        };

        private static void DrawNumber(Color32[] px, int size, int number, int cx, int cy, Color32 color)
        {
            string text = number.ToString();
            int width = text.Length * 4 - 1;
            int x0 = cx - width / 2, y0 = cy + 2; // y0 = top row
            for (int i = 0; i < text.Length; i++)
            {
                string[] glyph = Digits[text[i] - '0'];
                for (int gy = 0; gy < 5; gy++)
                    for (int gx = 0; gx < 3; gx++)
                    {
                        if (glyph[gy][gx] != '#') continue;
                        int x = x0 + i * 4 + gx, y = y0 - gy;
                        if (x >= 0 && y >= 0 && x < size && y < size) px[y * size + x] = color;
                    }
            }
        }

        // ------------------------------------------------------------ tachometer

        public const float DialStartAngle = 225f;
        public const float DialSweep = 270f;

        private static readonly Dictionary<int, Sprite> Dials = new Dictionary<int, Sprite>();

        /// <summary>The top of a rev counter's scale: the redline plus a bit, rounded up to the next thousand.</summary>
        public static float DialMax(float redlineRpm) => Mathf.Ceil((redlineRpm + 400f) / 1000f) * 1000f;

        /// <summary>Angle (degrees, anticlockwise from the right) of a reading 0..1 on the dial.</summary>
        public static float DialAngle(float fraction) => DialStartAngle - DialSweep * Mathf.Clamp01(fraction);

        /// <summary>
        /// A rev counter face for a car: bezel, numbered thousands, half-thousand ticks and the red
        /// zone from the redline. The needle and hub are separate images on top.
        /// </summary>
        public static Sprite Dial(float redlineRpm, int size = 64)
        {
            float max = DialMax(redlineRpm);
            int key = Mathf.RoundToInt(redlineRpm) * 1000 + size;
            if (Dials.TryGetValue(key, out Sprite cached) && cached != null) return cached;

            Texture2D tex = NewTexture(size, size, $"Dial {redlineRpm:0}");
            var px = new Color32[size * size];
            float c = size * 0.5f, R = size * 0.5f - 0.5f;
            float red = Mathf.Clamp01(redlineRpm / max);
            Color32 tickMajor = new Color32(240, 240, 230, 255), tickMinor = new Color32(140, 148, 165, 255);
            Color32 redZone = new Color32(220, 40, 30, 255);

            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - c, dy = y + 0.5f - c;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    Color32 col = new Color32(0, 0, 0, 0);
                    float lit = Mathf.Clamp01(dy / R * 0.5f + 0.5f); // 1 at the top
                    if (r > R + 0.5f) { px[y * size + x] = col; continue; }
                    if (r > R - 0.8f) col = new Color32(0, 0, 0, 230);
                    else if (r > R - 3f)
                    {
                        byte v = (byte)Mathf.RoundToInt(Mathf.Lerp(90f, 215f, lit));
                        col = new Color32(v, (byte)(v + 6 > 255 ? 255 : v + 6), (byte)(v + 18 > 255 ? 255 : v + 18), 255);
                    }
                    else if (r > R - 4f) col = new Color32(6, 8, 14, 255);
                    else
                    {
                        float f = Mathf.Lerp(0.55f, 1f, lit);
                        col = new Color32((byte)(36 * f), (byte)(42 * f), (byte)(60 * f), 240);
                    }

                    // The scale: angle measured from the start of the sweep.
                    float angle = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
                    float along = Mathf.Repeat(DialStartAngle - angle, 360f);
                    if (along <= DialSweep + 0.5f && r <= R - 4f)
                    {
                        float v = along / DialSweep;
                        if (v >= red && r > R - 8f) col = redZone;
                        float rpm = v * max;
                        float nearest = Mathf.Round(rpm / 500f) * 500f;
                        float pixelsOff = Mathf.Abs(rpm - nearest) / max * DialSweep * Mathf.Deg2Rad * r;
                        bool major = Mathf.RoundToInt(nearest) % 1000 == 0;
                        if (pixelsOff < 0.7f)
                        {
                            if (major && r > R - 11f) col = tickMajor;
                            else if (!major && r > R - 7.5f) col = tickMinor;
                        }
                    }
                    px[y * size + x] = col;
                }

            int thousands = Mathf.RoundToInt(max / 1000f);
            for (int k = 0; k <= thousands; k++)
            {
                float a = DialAngle(k * 1000f / max) * Mathf.Deg2Rad;
                float nr = R - 16f;
                int nx = Mathf.RoundToInt(c + Mathf.Cos(a) * nr - 0.5f);
                int ny = Mathf.RoundToInt(c + Mathf.Sin(a) * nr - 0.5f);
                DrawNumber(px, size, k, nx, ny, k * 1000f >= redlineRpm ? redZone : tickMajor);
            }

            tex.SetPixels32(px);
            tex.Apply(false, true);
            Sprite sprite = MakeSprite(tex);
            Dials[key] = sprite;
            return sprite;
        }

        // ------------------------------------------------------------ drivetrain diagram

        private static readonly Dictionary<DriveLayout, Sprite> Drivetrains = new Dictionary<DriveLayout, Sprite>();

        /// <summary>
        /// A car seen from above, nose up: the driven wheels are lit gold and the engine block sits
        /// where the engine does (front or middle).
        /// </summary>
        public static Sprite Drivetrain(DriveLayout layout)
        {
            if (Drivetrains.TryGetValue(layout, out Sprite cached) && cached != null) return cached;
            string[] rows =
            {
                "....oooooooo....",
                "...o########o...",
                "..o##########o..",
                "ffo##eeeeee##off",
                "ffo##eeeeee##off",
                "ffo##eeeeee##off",
                "ffo##eeeeee##off",
                "..o##########o..",
                "..o###wwwwww#o..",
                "..o##w######wo..",
                "..o##w######wo..",
                "..o##w#mmmm#wo..",
                "..o##w#mmmm#wo..",
                "..o##w#mmmm#wo..",
                "..o##w######wo..",
                "..o###wwwwww#o..",
                "..o##########o..",
                "rro##########orr",
                "rro##########orr",
                "rro##########orr",
                "rro##########orr",
                "..o##########o..",
                "...o########o...",
                "....oooooooo....",
            };
            int w = 16, h = rows.Length;
            Texture2D tex = NewTexture(w, h, "Drivetrain " + layout);
            var px = new Color32[w * h];
            bool frontDriven = layout == DriveLayout.FF || layout == DriveLayout.AWD;
            bool rearDriven = layout != DriveLayout.FF;
            bool midEngine = layout == DriveLayout.MR;
            Color32 body = new Color32(70, 80, 105, 255), outline = new Color32(0, 0, 0, 220);
            Color32 driven = new Color32(255, 200, 40, 255), free = new Color32(120, 126, 140, 255);
            Color32 engine = new Color32(230, 60, 40, 255), cabin = new Color32(150, 190, 230, 255);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    string row = rows[h - 1 - y];
                    char ch = x < row.Length ? row[x] : '.';
                    Color32 col;
                    switch (ch)
                    {
                        case '#': col = body; break;
                        case 'o': col = outline; break;
                        case 'f': col = frontDriven ? driven : free; break;
                        case 'r': col = rearDriven ? driven : free; break;
                        case 'e': col = midEngine ? body : engine; break;
                        case 'm': col = midEngine ? engine : body; break;
                        case 'w': col = cabin; break;
                        default: col = new Color32(0, 0, 0, 0); break;
                    }
                    px[y * w + x] = col;
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            Sprite sprite = MakeSprite(tex);
            Drivetrains[layout] = sprite;
            return sprite;
        }

        // ------------------------------------------------------------ track maps

        /// <summary>Where a 0..1 map point lands on a map texture, as a 0..1 fraction of its size.</summary>
        public static Vector2 MapPoint(Vector2 point, int size) =>
            (point * (size - 9) + Vector2.one * 4f) / size;

        /// <summary>
        /// Draws a track map: a dark edge under a light road, a chequered start line, and an arrow
        /// a little way after the start showing which way the lap runs.
        /// </summary>
        public static Texture2D TrackMap(Vector2[] outline, int size, Texture2D reuse = null, bool thick = true)
        {
            Texture2D tex = reuse;
            if (tex == null || tex.width != size)
                tex = NewTexture(size, size, "Track Map");
            var pixels = new Color32[size * size];
            Color32 road = new Color32(235, 235, 225, 255), shade = new Color32(10, 14, 26, 255);
            Color32 black = new Color32(20, 20, 24, 255), white = new Color32(250, 250, 250, 255);
            Color32 gold = new Color32(255, 200, 40, 255);

            void Plot(int x, int y, Color32 col, int r)
            {
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        int px = x + dx, py = y + dy;
                        if (px >= 0 && py >= 0 && px < size && py < size) pixels[py * size + px] = col;
                    }
            }
            Vector2 P(Vector2 a) => a * (size - 9) + Vector2.one * 4f;
            void Line(Vector2 a, Vector2 b, Color32 col, int r)
            {
                Vector2 pa = P(a), pb = P(b);
                int steps = Mathf.CeilToInt(Vector2.Distance(pa, pb)) + 1;
                for (int s = 0; s <= steps; s++)
                {
                    Vector2 p = Vector2.Lerp(pa, pb, s / (float)steps);
                    Plot(Mathf.RoundToInt(p.x), Mathf.RoundToInt(p.y), col, r);
                }
            }

            if (outline != null && outline.Length > 3)
            {
                int under = thick ? 2 : 1, over = thick ? 1 : 0;
                for (int pass = 0; pass < 2; pass++)
                    for (int i = 0; i < outline.Length; i++)
                        Line(outline[i], outline[(i + 1) % outline.Length], pass == 0 ? shade : road, pass == 0 ? under : over);

                // Start line: a little chequered block across the road.
                Vector2 s0 = P(outline[0]);
                int sx = Mathf.RoundToInt(s0.x), sy = Mathf.RoundToInt(s0.y);
                for (int dy = -2; dy <= 2; dy++)
                    for (int dx = -2; dx <= 2; dx++)
                    {
                        int x = sx + dx, y = sy + dy;
                        if (x < 0 || y < 0 || x >= size || y >= size) continue;
                        bool edge = Mathf.Abs(dx) == 2 || Mathf.Abs(dy) == 2;
                        pixels[y * size + x] = edge ? shade : ((dx + dy) & 1) == 0 ? white : black;
                    }

                // Direction: a gold chevron a short way round the lap.
                int ahead = Mathf.Min(outline.Length - 1, Mathf.Max(2, outline.Length / 14));
                Vector2 at = P(outline[ahead]);
                Vector2 dir = (P(outline[Mathf.Min(outline.Length - 1, ahead + 1)]) - P(outline[ahead - 1])).normalized;
                if (dir.sqrMagnitude > 0.5f)
                {
                    Vector2 side = new Vector2(-dir.y, dir.x);
                    for (int t = 0; t <= 3; t++)
                    {
                        Vector2 tip = at + dir * (2 - t);
                        Plot(Mathf.RoundToInt(tip.x + side.x * t), Mathf.RoundToInt(tip.y + side.y * t), gold, 0);
                        Plot(Mathf.RoundToInt(tip.x - side.x * t), Mathf.RoundToInt(tip.y - side.y * t), gold, 0);
                    }
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false);
            return tex;
        }

        /// <summary>
        /// Scales a centreline seen from above into 0..1, keeping its shape and centring it.
        /// <paramref name="scale"/> and <paramref name="offset"/> map any other world point the same way.
        /// </summary>
        public static Vector2[] Normalise(Vector3[] centreline, out float scale, out Vector2 offset, int maxPoints = 400)
        {
            scale = 1f;
            offset = Vector2.zero;
            if (centreline == null || centreline.Length < 2) return null;
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = new Vector2(float.MinValue, float.MinValue);
            foreach (Vector3 p in centreline)
            {
                min = Vector2.Min(min, new Vector2(p.x, p.z));
                max = Vector2.Max(max, new Vector2(p.x, p.z));
            }
            Vector2 extent = max - min;
            float span = Mathf.Max(extent.x, extent.y, 1f);
            scale = 1f / span;
            offset = -min * scale + (Vector2.one - extent * scale) * 0.5f;
            int step = Mathf.Max(1, centreline.Length / maxPoints);
            var points = new List<Vector2>();
            for (int i = 0; i < centreline.Length; i += step)
                points.Add(new Vector2(centreline[i].x, centreline[i].z) * scale + offset);
            return points.ToArray();
        }
    }
}
