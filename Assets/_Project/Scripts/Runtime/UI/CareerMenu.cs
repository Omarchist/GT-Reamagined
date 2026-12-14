using System;
using System.Collections.Generic;
using System.Text;
using GTR.AI;
using GTR.Career;
using GTR.Race;
using GTR.Vehicles;
using UnityEngine;
using UnityEngine.UI;

namespace GTR.UI
{
    /// <summary>
    /// The career pages of the main menu: the career home (level, XP, credits, current car),
    /// first-car choice, events, championships, the event entry page (pick an eligible car and
    /// start), garage, dealership, practice and starting over. Built in code on the main menu's
    /// canvas; <see cref="MainMenu"/> hands over to it while the career is open.
    /// </summary>
    public class CareerMenu
    {
        private enum Page { Home, Starter, Events, Entry, Championships, Garage, Dealer, Practice, Retire }

        private static readonly Color SolidPanel = new Color(0.04f, 0.06f, 0.12f, 0.94f);
        private const int ListRows = 12;

        /// <summary>One of the browse-a-car pages (first car, garage, dealership).</summary>
        private sealed class CarPage
        {
            public RectTransform Root;
            public Text Heading, Sub, Counter;
            public CarInfoPanel Info;
            public RectTransform Prev, Next;
            public int Index;
        }

        private readonly MainMenu _host;
        private readonly Camera _camera;
        private readonly RectTransform _root;
        private readonly CarCatalog _cars;
        private Page _page;

        // Home
        private RectTransform _homePage;
        private MenuList _homeMenu;
        private Text _homeSub, _homeLevel, _homeXp, _homeCredits, _homeNext, _homeCar;
        private RectTransform _homeXpFill;

        // Lists: events, championships, practice
        private RectTransform _eventsPage, _champsPage, _practicePage;
        private MenuList _eventsMenu, _champsMenu, _practiceMenu;
        private Text _eventsSub, _eventsDetail, _champsSub, _champsDetail, _practiceDetail;
        private readonly List<CareerEvent> _eventRows = new List<CareerEvent>();
        private readonly List<CareerChampionship> _champRows = new List<CareerChampionship>();
        private readonly List<string> _practiceRows = new List<string>();
        private int _detailShown = -1;

        // Entry (an event or a championship)
        private RectTransform _entryPage;
        private MenuList _entryMenu;
        private Text _entryHeading, _entrySub, _entryInfo;
        private CarInfoPanel _entryCarInfo;
        private CareerEvent _entryEvent;
        private CareerChampionship _entryChamp;
        private List<CarSpec> _entryCars = new List<CarSpec>();
        private int _entryCarIndex;
        private WeekendFormat _entryFormat;

        // Car pages
        private CarPage _starter, _garage, _dealer;
        private readonly List<CarSpec> _starterCars = new List<CarSpec>();
        private readonly List<CarSpec> _dealerCars = new List<CarSpec>();
        private bool _confirmBuy;

        // Start over
        private RectTransform _retirePage;
        private MenuList _retireMenu;

        // Messages
        private Text _toast;
        private float _toastUntil;

        private static CareerProfile Profile => CareerStore.Current;

        public CareerMenu(MainMenu host, Canvas canvas, Camera camera)
        {
            _host = host;
            _camera = camera;
            _cars = CarCatalog.Load();
            _root = RetroUI.Rect(canvas.transform, "Career", Vector2.zero, Vector2.one);

            if (_cars != null)
            {
                foreach (string id in CareerCalendar.StarterCars)
                {
                    CarSpec spec = _cars.Find(id);
                    if (spec != null) _starterCars.Add(spec);
                }
                foreach (CarSpec spec in _cars.Cars)
                    if (spec != null) _dealerCars.Add(spec);
                _dealerCars.Sort((a, b) => CareerCalendar.DealFor(a).Price.CompareTo(CareerCalendar.DealFor(b).Price));
            }

            BuildHome();
            BuildEvents();
            BuildChampionships();
            BuildEntry();
            BuildPractice();
            BuildRetire();
            _starter = BuildCarPage("Starter", "CHOOSE YOUR FIRST CAR", "< >  change car     ENTER  take this one     ESC  back");
            _garage = BuildCarPage("Garage", "GARAGE", "< >  change car     ENTER  drive this car     ESC  back");
            _dealer = BuildCarPage("Dealership", "DEALERSHIP", "< >  change car     ENTER  buy     ESC  back");

            _toast = RetroUI.Label(RetroUI.Box(_root, "Toast", new Vector2(0.5f, 0f), new Vector2(0f, 20f), new Vector2(400f, 12f)),
                string.Empty, 9, RetroUI.Green, TextAnchor.LowerCenter);
            SetVisible(false);
        }

        // ------------------------------------------------------------ open / close

        public void SetVisible(bool visible)
        {
            _root.gameObject.SetActive(visible);
        }

        /// <summary>Opens the career: the first-car choice for a new one, otherwise home (or back where a race was started from).</summary>
        public void Open()
        {
            SetVisible(true);
            if (!CareerStore.HasCareer)
            {
                ShowStarter();
                return;
            }

            CareerEvent last = CareerRun.Active ? CareerRun.Event : null;
            if (last != null && last.IsRound) { ShowChampionships(last.Championship); return; }
            if (last != null) { ShowEvents(last); return; }
            ShowHome();
        }

        /// <summary>For automated screenshots: "career", "career-events", "career-entry", "career-champs",
        /// "career-garage", "career-dealer", "career-practice", "career-starter".</summary>
        public void Preview(string page)
        {
            SetVisible(true);
            if (!CareerStore.HasCareer && page != "career-starter") page = "career-starter";
            switch (page)
            {
                case "career-starter": ShowStarter(); break;
                case "career-events": ShowEvents(null); break;
                case "career-champs": ShowChampionships(null); break;
                case "career-garage": ShowGarage(); break;
                case "career-dealer": ShowDealer(); break;
                case "career-practice": ShowPractice(); break;
                case "career-entry":
                    CareerEvent pick = null;
                    foreach (CareerEvent e in CareerCalendar.Events)
                        if (Profile != null && Profile.EventUnlocked(e) && Profile.EligibleCars(e.Rules).Count > 0) pick = e;
                    if (pick != null) ShowEntry(pick, null); else ShowHome();
                    break;
                case "career-champ-entry":
                    CareerChampionship champ = null;
                    foreach (CareerChampionship c in CareerCalendar.Championships)
                        if (Profile != null && Profile.ChampionshipUnlocked(c)) champ = c;
                    if (champ != null) ShowEntry(null, champ); else ShowHome();
                    break;
                default:
                    if (CareerStore.HasCareer) ShowHome(); else ShowStarter();
                    break;
            }
        }

        private void Show(Page page)
        {
            _page = page;
            _homePage.gameObject.SetActive(page == Page.Home);
            _eventsPage.gameObject.SetActive(page == Page.Events);
            _champsPage.gameObject.SetActive(page == Page.Championships);
            _entryPage.gameObject.SetActive(page == Page.Entry);
            _practicePage.gameObject.SetActive(page == Page.Practice);
            _retirePage.gameObject.SetActive(page == Page.Retire);
            _starter.Root.gameObject.SetActive(page == Page.Starter);
            _garage.Root.gameObject.SetActive(page == Page.Garage);
            _dealer.Root.gameObject.SetActive(page == Page.Dealer);
            _detailShown = -1;
            _confirmBuy = false;
        }

        private void Toast(string text, Color? color = null)
        {
            _toast.text = text;
            _toast.color = color ?? RetroUI.Green;
            _toastUntil = Time.unscaledTime + 3f;
        }

        private CarSpec Car(string id) => _cars != null && !string.IsNullOrEmpty(id) ? _cars.Find(id) : null;

        private static RectTransform NewPage(RectTransform root, string name) =>
            RetroUI.Rect(root, name, Vector2.zero, Vector2.one);

        private static Text Heading(RectTransform page, string text) => RetroUI.Heading(page, text);

        private static Text Sub(RectTransform page) =>
            RetroUI.Label(RetroUI.Box(page, "Sub", new Vector2(0f, 1f), new Vector2(14f, -28f), new Vector2(380f, 12f)),
                string.Empty, 9, RetroUI.Dim, TextAnchor.UpperLeft);

        /// <summary>A panel down the right-hand side for the selected entry's details.</summary>
        private static Text DetailPanel(RectTransform page, float height = 172f)
        {
            RectTransform panel = RetroUI.Box(page, "Detail", new Vector2(1f, 1f), new Vector2(-10f, -44f), new Vector2(178f, height));
            RetroUI.Frame(panel, SolidPanel);
            Text text = RetroUI.Label(RetroUI.Rect(panel, "Text", Vector2.zero, Vector2.one, new Vector2(8f, 6f), new Vector2(-6f, -6f)),
                string.Empty, 8, RetroUI.Ink, TextAnchor.UpperLeft);
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.lineSpacing = 1.1f;
            text.supportRichText = true;
            return text;
        }

        private MenuList ListPanel(RectTransform page, float width = 214f)
        {
            float height = 14f + 13f * ListRows;
            RectTransform panel = RetroUI.Box(page, "List", new Vector2(0f, 1f), new Vector2(14f, -44f), new Vector2(width, height));
            RetroUI.Frame(panel, SolidPanel);
            RectTransform rows = RetroUI.Rect(panel, "Rows", Vector2.zero, Vector2.one, new Vector2(8f, 6f), new Vector2(-6f, -8f));
            return new MenuList(rows, _camera, 9, 13f) { MaxVisible = ListRows };
        }

        // ------------------------------------------------------------ home

        private void BuildHome()
        {
            _homePage = NewPage(_root, "Home");
            Heading(_homePage, "CAREER");
            _homeSub = Sub(_homePage);

            // Top right, clear of the car on the turntable (left of centre).
            RectTransform card = RetroUI.Box(_homePage, "Driver", new Vector2(1f, 1f), new Vector2(-18f, -10f), new Vector2(200f, 66f));
            RetroUI.Frame(card, RetroUI.PanelColor);
            _homeLevel = RetroUI.Label(RetroUI.Rect(card, "Level", new Vector2(0f, 1f), Vector2.one, new Vector2(8f, -20f), new Vector2(-8f, -4f)),
                string.Empty, 13, RetroUI.Accent, TextAnchor.UpperLeft);
            _homeCredits = RetroUI.Label(RetroUI.Rect(card, "Credits", new Vector2(0f, 1f), Vector2.one, new Vector2(8f, -20f), new Vector2(-22f, -5f)),
                string.Empty, 10, RetroUI.Ink, TextAnchor.UpperRight);
            RetroUI.Icon(card, RetroIcon.Coin, new Vector2(1f, 1f), new Vector2(-6f, -4f), RetroArt.Gold);
            RectTransform bar = RetroUI.Rect(card, "XP Bar", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(8f, -30f), new Vector2(-8f, -22f));
            RetroUI.Panel(bar, new Color(0.10f, 0.12f, 0.16f, 0.95f));
            _homeXpFill = RetroUI.Rect(bar, "Fill", Vector2.zero, new Vector2(0f, 1f));
            RetroUI.SpriteImage(_homeXpFill, RetroArt.Gradient, RetroUI.Accent);
            RetroUI.SegmentOverlay(bar);
            _homeXp = RetroUI.Label(RetroUI.Rect(card, "XP", new Vector2(0f, 1f), Vector2.one, new Vector2(8f, -42f), new Vector2(-8f, -31f)),
                string.Empty, 8, RetroUI.Dim, TextAnchor.UpperLeft);
            _homeNext = RetroUI.Label(RetroUI.Rect(card, "Next", new Vector2(0f, 1f), Vector2.one, new Vector2(8f, -62f), new Vector2(-8f, -44f)),
                string.Empty, 8, RetroUI.Ink, TextAnchor.UpperLeft);
            _homeNext.horizontalOverflow = HorizontalWrapMode.Wrap;

            _homeCar = RetroUI.Label(RetroUI.Box(_homePage, "Car", new Vector2(0f, 0f), new Vector2(14f, 34f), new Vector2(240f, 12f)),
                string.Empty, 9, RetroUI.Ink, TextAnchor.LowerLeft);

            RectTransform panel = RetroUI.Box(_homePage, "Menu", new Vector2(1f, 0f), new Vector2(-18f, 24f), new Vector2(170f, 130f));
            RetroUI.Frame(panel, RetroUI.PanelColor);
            RectTransform list = RetroUI.Rect(panel, "List", Vector2.zero, Vector2.one, new Vector2(10f, 4f), new Vector2(-6f, -6f));
            _homeMenu = new MenuList(list, _camera, 12, 17f)
                .AddAction("Events", () => ShowEvents(null)).WithIcon(RetroIcon.Flag)
                .AddAction("Championships", () => ShowChampionships(null)).WithIcon(RetroIcon.Trophy, RetroArt.Gold)
                .AddAction("Garage", ShowGarage).WithIcon(RetroIcon.Garage, RetroArt.Silver)
                .AddAction("Dealership", ShowDealer).WithIcon(RetroIcon.Coin, RetroArt.Gold)
                .AddAction("Practice", ShowPractice).WithIcon(RetroIcon.Stopwatch, RetroUI.Green)
                .AddAction("Start over", ShowRetire).WithIcon(RetroIcon.Power, RetroUI.Red)
                .AddAction("Back", () => _host.BackToTitle()).WithIcon(RetroIcon.Back, RetroUI.Dim);

            MainMenu.Footer(_homePage, "ENTER  choose     ESC  title screen");
        }

        private void ShowHome()
        {
            Show(Page.Home);
            CareerProfile p = Profile;
            if (p == null) { ShowStarter(); return; }

            _homeSub.text = $"{p.stats.races} races  ·  {p.stats.wins} wins  ·  {p.garage.Count} cars";
            _homeLevel.text = $"LEVEL {p.level}";
            _homeCredits.text = CareerProgress.Credits(p.credits);
            _homeXpFill.anchorMax = new Vector2(CareerProgress.LevelProgress(p.xp), 1f);
            _homeXp.text = p.level >= CareerProgress.MaxLevel
                ? $"{p.xp:#,0} XP  ·  top level"
                : $"{p.xp:#,0} / {CareerProgress.XpForLevel(p.level + 1):#,0} XP";
            _homeNext.text = NextGoal(p);

            CarSpec car = Car(p.currentCarId);
            _homeCar.text = car != null ? $"YOUR CAR   {car.DisplayName}" : string.Empty;
            _host.DisplayCar(car);
            _homeMenu.Refresh();
        }

        /// <summary>"Level 5: Arklund Fjell Turbo, Touring Car Trophy": what the next level brings.</summary>
        private string NextGoal(CareerProfile p)
        {
            if (p.level >= CareerProgress.MaxLevel) return "Top level reached.";
            int next = p.level + 1;
            LevelReward reward = CareerCalendar.RewardFor(next);
            var parts = new List<string>();
            CarSpec gift = Car(reward.CarId);
            if (gift != null) parts.Add(gift.DisplayName);
            else if (reward.Credits > 0) parts.Add(CareerProgress.Credits(reward.Credits));
            foreach (string line in CareerCalendar.UnlocksAt(next))
            {
                int colon = line.IndexOf(": ", StringComparison.Ordinal);
                if (!line.StartsWith("On sale")) parts.Add(colon >= 0 ? line.Substring(colon + 2) : line);
            }
            return $"Level {next}:  " + string.Join(", ", parts.GetRange(0, Mathf.Min(parts.Count, 3)));
        }

        // ------------------------------------------------------------ events

        private void BuildEvents()
        {
            _eventsPage = NewPage(_root, "Events");
            Heading(_eventsPage, "EVENTS");
            _eventsSub = Sub(_eventsPage);
            _eventsMenu = ListPanel(_eventsPage);
            _eventsDetail = DetailPanel(_eventsPage);
            MainMenu.Footer(_eventsPage, "ENTER  enter event     ESC  back");

            foreach (CareerRegion region in CareerCalendar.Regions)
            {
                bool any = false;
                foreach (CareerEvent e in CareerCalendar.Events)
                {
                    if (e.RegionId != region.Id) continue;
                    if (!any)
                    {
                        _eventsMenu.AddHeading(region.Name.ToUpperInvariant());
                        _eventRows.Add(null);
                        any = true;
                    }
                    CareerEvent ev = e;
                    _eventsMenu.AddDynamicAction(() => EventLabel(ev), () => EnterEvent(ev), () => !Unlocked(ev))
                        .WithIcon(() => EventIcon(ev, out _), () => { EventIcon(ev, out Color c); return c; });
                    _eventRows.Add(ev);
                }
            }
            _eventsMenu.AddAction("Back", ShowHome).WithIcon(RetroIcon.Back, RetroUI.Dim);
            _eventRows.Add(null);
        }

        private bool Unlocked(CareerEvent e) => Profile != null && Profile.EventUnlocked(e) && Application.CanStreamedLevelBeLoaded(e.Scene);

        private string EventLabel(CareerEvent e)
        {
            CareerProfile p = Profile;
            if (p == null) return e.Name;
            if (!p.EventUnlocked(e)) return $"{e.Name}   Lv {Mathf.Max(e.Level, CareerCalendar.TrackLevel(e.Scene))}";
            EventRecord record = p.FindRecord(e.Id);
            if (record == null || record.best == 0) return e.Name + "   NEW";
            return record.best == 1 ? $"{e.Name}   WON" : $"{e.Name}   P{record.best}";
        }

        /// <summary>The status picture in front of an event: lock, star for new, a trophy in the colour of your best finish.</summary>
        private RetroIcon EventIcon(CareerEvent e, out Color color)
        {
            CareerProfile p = Profile;
            color = RetroUI.Dim;
            if (p == null) return RetroIcon.Flag;
            if (!p.EventUnlocked(e)) return RetroIcon.Lock;
            EventRecord record = p.FindRecord(e.Id);
            if (record == null || record.best == 0) { color = RetroUI.Accent; return RetroIcon.Star; }
            if (record.best <= 3) { color = RetroArt.PlaceColor(record.best); return RetroIcon.Trophy; }
            color = RetroUI.Ink;
            return RetroIcon.Flag;
        }

        private void ShowEvents(CareerEvent select)
        {
            Show(Page.Events);
            CareerProfile p = Profile;
            _eventsSub.text = $"Level {p.level}  ·  {CareerProgress.Credits(p.credits)}";
            int index = select != null ? _eventRows.IndexOf(select) : -1;
            if (index >= 0) _eventsMenu.Selected = index; else _eventsMenu.SelectFirst();
            _eventsMenu.Refresh();
            _host.DisplayCar(null);
        }

        private void EnterEvent(CareerEvent e)
        {
            if (!Profile.EventUnlocked(e))
            {
                Toast($"Reach level {Mathf.Max(e.Level, CareerCalendar.TrackLevel(e.Scene))} to enter {e.Name}.", RetroUI.Red);
                return;
            }
            if (!Application.CanStreamedLevelBeLoaded(e.Scene))
            {
                Toast("That track isn't built yet: run GTR > Build Main Menu.", RetroUI.Red);
                return;
            }
            ShowEntry(e, null);
        }

        private string EventDetail(CareerEvent e)
        {
            CareerProfile p = Profile;
            var sb = new StringBuilder();
            sb.Append($"<color=#FFC826><size=10>{e.Name.ToUpperInvariant()}</size></color>\n");
            sb.Append(TrackLine(e)).Append('\n');
            sb.Append(e.ConditionsText()).Append('\n');
            sb.Append(e.Rules.Describe()).Append('\n');
            sb.Append($"{e.Opponents + 1} cars  ·  {AISkill.Label(e.Difficulty)} AI\n");
            sb.Append(FormatLine(e, e.Format)).Append("\n\n");
            sb.Append("PRIZES\n");
            for (int pos = 1; pos <= 3; pos++)
                sb.Append($"{Ordinal(pos)}   {CareerProgress.Credits(e.PrizeFor(pos))}   {e.XpFor(pos):#,0} XP\n");
            sb.Append($"No resets: +{CareerProgress.CleanBonus * 100f:0}%\n\n");

            if (!p.EventUnlocked(e))
                sb.Append($"<color=#EB3A2E>LOCKED  ·  reach level {Mathf.Max(e.Level, CareerCalendar.TrackLevel(e.Scene))}</color>");
            else
            {
                EventRecord record = p.FindRecord(e.Id);
                if (record != null && record.best > 0)
                    sb.Append($"YOUR BEST  {Ordinal(record.best)}  ·  {record.starts} {(record.starts == 1 ? "start" : "starts")}, {record.wins} {(record.wins == 1 ? "win" : "wins")}\n");
                if (p.EligibleCars(e.Rules).Count == 0)
                    sb.Append("<color=#EB3A2E>None of your cars qualify.</color>");
            }
            return sb.ToString();
        }

        private static string GridName(CareerEvent e)
        {
            switch (e.Grid)
            {
                case GridStart.Pole: return "from pole";
                case GridStart.Random: return "random grid";
                default: return "from the back";
            }
        }

        /// <summary>How an event is run in a format: "Qualifying 5 min, then the race  ·  pole +1,600 Cr".</summary>
        private static string FormatLine(CareerEvent e, WeekendFormat format)
        {
            string pole = $"pole +{CareerProgress.Credits(CareerProgress.PoleBonusFor(e))}";
            switch (format)
            {
                case WeekendFormat.QualifyingAndRace:
                    return $"Qualifying {e.QualifyingMinutes} min, then the race  ·  {pole}";
                case WeekendFormat.FullWeekend:
                    return $"Practice {e.PracticeMinutes} min, qualifying {e.QualifyingMinutes} min, race  ·  {pole}";
                default:
                    return $"Race only, {GridName(e)}";
            }
        }

        private static string TrackLine(CareerEvent e)
        {
            float km = CareerCalendar.TrackLengthKm(e.Scene);
            string distance = km > 0f ? $" ({e.Laps * km:0.0} km)" : string.Empty;
            return $"{CareerCalendar.TrackName(e.Scene)}  ·  {e.Laps} {(e.Laps == 1 ? "lap" : "laps")}{distance}";
        }

        private static string Ordinal(int n)
        {
            switch (n)
            {
                case 1: return "1st";
                case 2: return "2nd";
                case 3: return "3rd";
                default: return $"{n}th";
            }
        }

        // ------------------------------------------------------------ championships

        private void BuildChampionships()
        {
            _champsPage = NewPage(_root, "Championships");
            Heading(_champsPage, "CHAMPIONSHIPS");
            _champsSub = Sub(_champsPage);
            _champsMenu = ListPanel(_champsPage);
            _champsDetail = DetailPanel(_champsPage);
            MainMenu.Footer(_champsPage, "ENTER  enter championship     ESC  back");

            foreach (CareerRegion region in CareerCalendar.Regions)
            {
                bool any = false;
                foreach (CareerChampionship c in CareerCalendar.Championships)
                {
                    if (c.RegionId != region.Id) continue;
                    if (!any)
                    {
                        _champsMenu.AddHeading(region.Name.ToUpperInvariant());
                        _champRows.Add(null);
                        any = true;
                    }
                    CareerChampionship champ = c;
                    _champsMenu.AddDynamicAction(() => ChampLabel(champ), () => EnterChampionship(champ),
                        () => Profile == null || !Profile.ChampionshipUnlocked(champ))
                        .WithIcon(() => ChampIcon(champ, out _), () => { ChampIcon(champ, out Color c); return c; });
                    _champRows.Add(champ);
                }
            }
            _champsMenu.AddAction("Back", ShowHome).WithIcon(RetroIcon.Back, RetroUI.Dim);
            _champRows.Add(null);
        }

        private RetroIcon ChampIcon(CareerChampionship c, out Color color)
        {
            CareerProfile p = Profile;
            color = RetroUI.Dim;
            if (p == null) return RetroIcon.Trophy;
            if (!p.ChampionshipUnlocked(c)) return RetroIcon.Lock;
            ChampionshipRecord record = p.FindChampionship(c.Id);
            if (record != null && record.InProgress) { color = RetroUI.Green; return RetroIcon.Calendar; }
            if (record != null && record.titles > 0) { color = RetroArt.Gold; return RetroIcon.Trophy; }
            if (record != null && record.best > 0) { color = RetroArt.PlaceColor(record.best); return record.best <= 3 ? RetroIcon.Trophy : RetroIcon.Flag; }
            color = RetroUI.Accent;
            return RetroIcon.Star;
        }

        private string ChampLabel(CareerChampionship c)
        {
            CareerProfile p = Profile;
            if (p == null) return c.Name;
            if (!p.ChampionshipUnlocked(c)) return $"{c.Name}   Lv {ChampLevel(c)}";
            ChampionshipRecord record = p.FindChampionship(c.Id);
            if (record != null && record.InProgress) return $"{c.Name}   R{record.nextRound + 1}/{c.Rounds.Count}";
            if (record != null && record.titles > 0) return $"{c.Name}   CHAMPION";
            if (record != null && record.best > 0) return $"{c.Name}   P{record.best}";
            return c.Name + "   NEW";
        }

        private static int ChampLevel(CareerChampionship c)
        {
            int level = c.Level;
            foreach (CareerEvent round in c.Rounds) level = Mathf.Max(level, CareerCalendar.TrackLevel(round.Scene));
            return level;
        }

        private void ShowChampionships(CareerChampionship select)
        {
            Show(Page.Championships);
            CareerProfile p = Profile;
            _champsSub.text = $"Level {p.level}  ·  {CareerProgress.Credits(p.credits)}  ·  points 10-8-6-5-4-3-2-1";
            int index = select != null ? _champRows.IndexOf(select) : -1;
            if (index >= 0) _champsMenu.Selected = index; else _champsMenu.SelectFirst();
            _champsMenu.Refresh();
            _host.DisplayCar(null);
        }

        private void EnterChampionship(CareerChampionship c)
        {
            if (!Profile.ChampionshipUnlocked(c))
            {
                Toast($"Reach level {ChampLevel(c)} to enter the {c.Name}.", RetroUI.Red);
                return;
            }
            foreach (CareerEvent round in c.Rounds)
                if (!Application.CanStreamedLevelBeLoaded(round.Scene))
                {
                    Toast("A track in this championship isn't built yet: run GTR > Build Main Menu.", RetroUI.Red);
                    return;
                }
            ShowEntry(null, c);
        }

        private string ChampDetail(CareerChampionship c)
        {
            CareerProfile p = Profile;
            var sb = new StringBuilder();
            sb.Append($"<color=#FFC826><size=10>{c.Name.ToUpperInvariant()}</size></color>\n");
            sb.Append(c.Rules.Describe()).Append('\n');
            sb.Append($"{c.Opponents + 1} cars  ·  {AISkill.Label(c.Difficulty)} AI\n\n");
            ChampionshipRecord record = p.FindChampionship(c.Id);
            for (int i = 0; i < c.Rounds.Count; i++)
            {
                CareerEvent round = c.Rounds[i];
                bool next = record != null && record.InProgress && record.nextRound == i;
                string mark = record != null && record.InProgress && i < record.nextRound ? "done " : next ? "next " : string.Empty;
                sb.Append($"R{i + 1}  {CareerCalendar.TrackName(round.Scene)}, {round.Laps} laps  {mark}\n");
            }
            sb.Append($"\nEach round  {CareerProgress.Credits(c.RoundPrize)} + {c.RoundXp:#,0} XP for a win\n");
            CarSpec gift = Car(c.GiftCarId);
            sb.Append($"Champion  {CareerProgress.Credits(c.Bonus[0])}{(gift != null ? " + " + gift.DisplayName : string.Empty)}\n\n");

            if (!p.ChampionshipUnlocked(c))
                sb.Append($"<color=#EB3A2E>LOCKED  ·  reach level {ChampLevel(c)}</color>");
            else if (record != null && record.InProgress)
                sb.Append($"In progress: P{record.PlayerPosition()} after {record.nextRound} {(record.nextRound == 1 ? "round" : "rounds")}");
            else if (record != null && record.best > 0)
                sb.Append($"Best finish: {Ordinal(record.best)}{(record.titles > 0 ? $"  ·  {record.titles}x champion" : string.Empty)}");
            return sb.ToString();
        }

        // ------------------------------------------------------------ entry

        private void BuildEntry()
        {
            _entryPage = NewPage(_root, "Entry");
            _entryHeading = Heading(_entryPage, string.Empty);
            _entrySub = Sub(_entryPage);

            RectTransform panel = RetroUI.Box(_entryPage, "Panel", new Vector2(0f, 1f), new Vector2(14f, -44f), new Vector2(236f, 176f));
            RetroUI.Frame(panel, RetroUI.PanelColor);
            _entryInfo = RetroUI.Label(RetroUI.Rect(panel, "Info", new Vector2(0f, 1f), Vector2.one, new Vector2(8f, -102f), new Vector2(-6f, -6f)),
                string.Empty, 8, RetroUI.Ink, TextAnchor.UpperLeft);
            _entryInfo.horizontalOverflow = HorizontalWrapMode.Wrap;
            _entryInfo.lineSpacing = 1.1f;
            _entryInfo.supportRichText = true;

            RectTransform rows = RetroUI.Rect(panel, "Rows", Vector2.zero, new Vector2(1f, 0f), new Vector2(8f, 4f), new Vector2(-6f, 74f));
            _entryMenu = new MenuList(rows, _camera, 10, 14f)
                .AddOption("Car", () => _entryCars.Count > 0 ? _entryCars[_entryCarIndex].DisplayName : "none eligible", ChangeEntryCar).WithIcon(RetroIcon.Car, RetroArt.Silver)
                .AddOption("Format", () => RaceWeekend.FormatName(_entryFormat), ChangeEntryFormat).WithIcon(RetroIcon.Calendar)
                .AddDynamicAction(StartLabel, StartEntry, null, () => _entryCars.Count > 0).WithIcon(RetroIcon.Flag, RetroUI.Green)
                .AddAction("Give up championship", GiveUp).ShownWhen(() => ChampInProgress() != null).WithIcon(RetroIcon.Power, RetroUI.Red)
                .AddAction("Back", BackFromEntry).WithIcon(RetroIcon.Back, RetroUI.Dim);

            _entryCarInfo = new CarInfoPanel(_entryPage, true);
            MainMenu.Footer(_entryPage, "< >  change car or format     ENTER  start     ESC  back");
        }

        private ChampionshipRecord ChampInProgress()
        {
            if (_entryChamp == null || Profile == null) return null;
            ChampionshipRecord record = Profile.FindChampionship(_entryChamp.Id);
            return record != null && record.InProgress ? record : null;
        }

        private CarRules EntryRules => _entryEvent != null ? _entryEvent.Rules : _entryChamp.Rules;

        private CareerEvent EntryRace()
        {
            if (_entryEvent != null) return _entryEvent;
            ChampionshipRecord record = ChampInProgress();
            int round = record != null ? Mathf.Clamp(record.nextRound, 0, _entryChamp.Rounds.Count - 1) : 0;
            return _entryChamp.Rounds[round];
        }

        private string StartLabel()
        {
            if (_entryEvent != null) return _entryFormat == WeekendFormat.RaceOnly ? "Start race" : "Start weekend";
            if (_entryChamp == null) return "Start";
            ChampionshipRecord record = ChampInProgress();
            return record == null ? "Start championship" : $"Start round {record.nextRound + 1}";
        }

        private void ShowEntry(CareerEvent e, CareerChampionship c)
        {
            _entryEvent = e;
            _entryChamp = c;
            Show(Page.Entry);
            CareerProfile p = Profile;

            // The current car if it qualifies, otherwise the first one that does.
            _entryCars = p.EligibleCars(EntryRules);
            _entryCarIndex = Mathf.Max(0, _entryCars.FindIndex(s => s.id == p.currentCarId));

            if (e != null)
            {
                _entryHeading.text = e.Name.ToUpperInvariant();
                _entrySub.text = TrackLine(e);
            }
            else
            {
                _entryHeading.text = c.Name.ToUpperInvariant();
                _entrySub.text = $"{c.Rounds.Count} rounds  ·  {AISkill.Label(c.Difficulty)} AI  ·  {c.Rules.Describe()}";
            }
            _entryFormat = EntryRace().Format;
            RefreshEntry();
            _entryMenu.Selected = _entryCars.Count > 0 ? 2 : 0;
            _entryMenu.Refresh();
        }

        private void RefreshEntry()
        {
            CareerProfile p = Profile;
            var sb = new StringBuilder();
            if (_entryEvent != null)
            {
                CareerEvent e = _entryEvent;
                sb.Append(e.ConditionsText()).Append('\n');
                sb.Append(e.Rules.Describe()).Append('\n');
                sb.Append($"{e.Opponents + 1} cars  ·  {AISkill.Label(e.Difficulty)} AI\n");
                sb.Append($"Win: {CareerProgress.Credits(e.Prize)} and {e.Xp:#,0} XP\n");
                sb.Append($"<color=#FFC826>{FormatLine(e, _entryFormat)}</color>\n");
            }
            else
            {
                CareerChampionship c = _entryChamp;
                ChampionshipRecord record = ChampInProgress();
                CareerEvent next = EntryRace();
                sb.Append($"<color=#FFC826>ROUND {next.Round + 1} OF {c.Rounds.Count}</color>  {CareerCalendar.TrackName(next.Scene)}, {next.Laps} laps\n");
                sb.Append(next.ConditionsText()).Append('\n');
                sb.Append($"<color=#FFC826>{FormatLine(next, _entryFormat)}</color>\n");
                if (record != null)
                {
                    List<ChampionshipEntrant> standings = record.Standings();
                    for (int i = 0; i < standings.Count && i < 3; i++)
                    {
                        ChampionshipEntrant entrant = standings[i];
                        string row = $"{i + 1}  {entrant.name}  {entrant.points} pts";
                        sb.Append(entrant.player ? $"<color=#FFC826>{row}</color>" : row).Append('\n');
                    }
                    int mine = record.PlayerPosition();
                    if (mine > 3) sb.Append($"<color=#FFC826>{mine}  YOU</color>\n");
                }
                else
                {
                    CarSpec gift = Car(c.GiftCarId);
                    sb.Append($"Champion wins {CareerProgress.Credits(c.Bonus[0])}\n");
                    if (gift != null) sb.Append($"and the {gift.DisplayName}\n");
                }
            }

            if (_entryCars.Count == 0)
            {
                var names = new List<string>();
                foreach (CarSpec spec in CareerRun.Pool(EntryRules))
                {
                    CarDeal deal = CareerCalendar.DealFor(spec);
                    if (deal.Level <= p.level) names.Add(spec.DisplayName);
                    if (names.Count == 3) break;
                }
                sb.Append("<color=#EB3A2E>None of your cars qualify.</color>");
                if (names.Count > 0) sb.Append($"\nOn sale: {string.Join(", ", names)}");
                _entryCarInfo.Root.gameObject.SetActive(false);
                _host.DisplayCar(null);
            }
            else
            {
                CarSpec car = _entryCars[_entryCarIndex];
                OwnedCar owned = p.FindCar(car.id);
                _entryCarInfo.Root.gameObject.SetActive(true);
                _entryCarInfo.Show(car, owned != null ? $"{owned.source}\n{owned.races} races  ·  {owned.wins} wins" : null);
                _host.DisplayCar(car);
            }
            _entryInfo.text = sb.ToString();
        }

        private void ChangeEntryCar(int direction)
        {
            if (_entryCars.Count == 0) return;
            _entryCarIndex = (_entryCarIndex + direction + _entryCars.Count) % _entryCars.Count;
            RefreshEntry();
        }

        private void ChangeEntryFormat(int direction)
        {
            int count = Enum.GetValues(typeof(WeekendFormat)).Length;
            _entryFormat = (WeekendFormat)(((int)_entryFormat + direction + count) % count);
            RefreshEntry();
        }

        private void StartEntry()
        {
            if (_entryCars.Count == 0) return;
            CarSpec car = _entryCars[_entryCarIndex];
            Profile.currentCarId = car.id;
            CareerStore.Save();
            CareerRun.StartEvent(EntryRace(), car.id, _entryFormat);
        }

        private void GiveUp()
        {
            ChampionshipRecord record = ChampInProgress();
            if (record == null) return;
            record.nextRound = 0;
            record.entrants.Clear();
            CareerStore.Save();
            Toast($"Left the {_entryChamp.Name}. Points cleared.", RetroUI.Dim);
            RefreshEntry();
            _entryMenu.Selected = 2;
            _entryMenu.Refresh();
        }

        private void BackFromEntry()
        {
            if (_entryChamp != null) ShowChampionships(_entryChamp);
            else ShowEvents(_entryEvent);
        }

        // ------------------------------------------------------------ practice

        private void BuildPractice()
        {
            _practicePage = NewPage(_root, "Practice");
            Heading(_practicePage, "PRACTICE");
            Sub(_practicePage).text = "Time trial with your ghost, in your current car. No prizes, no pressure.";
            _practiceMenu = ListPanel(_practicePage);
            _practiceDetail = DetailPanel(_practicePage, 110f);
            MainMenu.Footer(_practicePage, "ENTER  drive     ESC  back");

            foreach (CareerRegion region in CareerCalendar.Regions)
            {
                _practiceMenu.AddHeading(region.Name.ToUpperInvariant());
                _practiceRows.Add(null);
                foreach (CareerTrack track in region.Tracks)
                {
                    string scene = track.Scene;
                    _practiceMenu.AddDynamicAction(() => PracticeLabel(scene), () => Practice(scene),
                        () => Profile == null || !Profile.TrackUnlocked(scene) || !Application.CanStreamedLevelBeLoaded(scene));
                    _practiceRows.Add(scene);
                }
            }
            _practiceMenu.AddAction("Back", ShowHome);
            _practiceRows.Add(null);
        }

        private string PracticeLabel(string scene)
        {
            string name = CareerCalendar.TrackName(scene);
            if (Profile != null && !Profile.TrackUnlocked(scene)) return $"{name}   Lv {CareerCalendar.TrackLevel(scene)}";
            float km = CareerCalendar.TrackLengthKm(scene);
            return km > 0f ? $"{name}   {km:0.00} km" : name;
        }

        private void ShowPractice()
        {
            Show(Page.Practice);
            _practiceMenu.SelectFirst();
            _practiceMenu.Refresh();
            _host.DisplayCar(null);
        }

        private void Practice(string scene)
        {
            if (!Profile.TrackUnlocked(scene))
            {
                Toast($"Reach level {CareerCalendar.TrackLevel(scene)} to drive here.", RetroUI.Red);
                return;
            }
            if (!Application.CanStreamedLevelBeLoaded(scene))
            {
                Toast("That track isn't built yet: run GTR > Build Main Menu.", RetroUI.Red);
                return;
            }
            CareerRun.StartPractice(scene, Profile.currentCarId);
        }

        private string PracticeDetail(string scene)
        {
            CareerTrack track = CareerCalendar.Track(scene, out CareerRegion region);
            var sb = new StringBuilder();
            sb.Append($"<color=#FFC826><size=10>{CareerCalendar.TrackName(scene).ToUpperInvariant()}</size></color>\n");
            if (region != null) sb.Append(region.Blurb).Append("\n\n");
            CarSpec car = Car(Profile.currentCarId);
            if (car != null) sb.Append($"Car: {car.DisplayName}\n");
            sb.Append("Time of day and weather from the Sandbox setup.");
            if (track != null && !Profile.TrackUnlocked(scene))
                sb.Append($"\n\n<color=#EB3A2E>LOCKED  ·  reach level {CareerCalendar.TrackLevel(scene)}</color>");
            return sb.ToString();
        }

        // ------------------------------------------------------------ car pages

        private CarPage BuildCarPage(string name, string heading, string footer)
        {
            var page = new CarPage { Root = NewPage(_root, name) };
            page.Heading = Heading(page.Root, heading);
            page.Sub = Sub(page.Root);
            page.Counter = RetroUI.Label(RetroUI.Box(page.Root, "Counter", new Vector2(0f, 1f), new Vector2(14f, -40f), new Vector2(200f, 12f)),
                string.Empty, 9, RetroUI.Dim, TextAnchor.UpperLeft);
            page.Info = new CarInfoPanel(page.Root, true);

            page.Prev = RetroUI.Box(page.Root, "Prev", new Vector2(0f, 0.5f), new Vector2(10f, 0f), new Vector2(18f, 28f));
            page.Prev.pivot = new Vector2(0f, 0.5f);
            RetroUI.Label(page.Prev, "<", 22, RetroUI.Ink, TextAnchor.MiddleCenter);
            page.Next = RetroUI.Box(page.Root, "Next", new Vector2(1f, 0.5f), new Vector2(-174f, 0f), new Vector2(18f, 28f));
            page.Next.pivot = new Vector2(1f, 0.5f);
            RetroUI.Label(page.Next, ">", 22, RetroUI.Ink, TextAnchor.MiddleCenter);

            MainMenu.Footer(page.Root, footer);
            return page;
        }

        /// <summary>Left/right through the cars, ENTER to act on one. Returns the step taken (0 if none).</summary>
        private int TickCarPage(CarPage page, int count, Action confirm, Action back)
        {
            if (count == 0)
            {
                if (MenuInput.Back) back();
                return 0;
            }

            int step = 0;
            if (MenuInput.Left || MenuInput.Up) step = -1;
            if (MenuInput.Right || MenuInput.Down) step = 1;

            if (MenuInput.MouseClicked && RetroUI.TryGetPointer(_camera, out Vector2 pointer))
            {
                if (RectTransformUtility.RectangleContainsScreenPoint(page.Prev, pointer, _camera)) step = -1;
                else if (RectTransformUtility.RectangleContainsScreenPoint(page.Next, pointer, _camera)) step = 1;
                else if (pointer.x < _camera.pixelWidth * 0.6f) { confirm(); return 0; }
            }

            if (step != 0) page.Index = (page.Index + step + count) % count;
            if (MenuInput.Confirm) confirm();
            else if (MenuInput.Back) back();
            return step;
        }

        // First car

        private void ShowStarter()
        {
            Show(Page.Starter);
            _starter.Sub.text = "A free car to start your career.";
            _starter.Index = Mathf.Clamp(_starter.Index, 0, Mathf.Max(0, _starterCars.Count - 1));
            RefreshStarter();
        }

        private void RefreshStarter()
        {
            if (_starterCars.Count == 0) return;
            CarSpec car = _starterCars[_starter.Index];
            _starter.Counter.text = $"{_starter.Index + 1} / {_starterCars.Count}";
            _starter.Info.Show(car, $"Starting credits: {CareerProgress.Credits(CareerCalendar.StartingCredits)}\nENTER  take this one");
            _host.DisplayCar(car);
        }

        private void PickStarter()
        {
            if (_starterCars.Count == 0) return;
            CarSpec car = _starterCars[_starter.Index];
            CareerStore.StartNew(car.id);
            ShowHome();
            Toast($"Welcome to your career. The {car.DisplayName} is yours.");
        }

        // Garage

        private void ShowGarage()
        {
            Show(Page.Garage);
            CareerProfile p = Profile;
            _garage.Index = Mathf.Max(0, p.garage.FindIndex(c => c.carId == p.currentCarId));
            RefreshGarage();
        }

        private void RefreshGarage()
        {
            CareerProfile p = Profile;
            _garage.Sub.text = $"{p.garage.Count} {(p.garage.Count == 1 ? "car" : "cars")}  ·  {CareerProgress.Credits(p.credits)}";
            if (p.garage.Count == 0) return;
            _garage.Index = Mathf.Clamp(_garage.Index, 0, p.garage.Count - 1);
            OwnedCar owned = p.garage[_garage.Index];
            CarSpec car = Car(owned.carId);
            _garage.Counter.text = $"{_garage.Index + 1} / {p.garage.Count}";
            bool current = owned.carId == p.currentCarId;
            string note = $"{owned.source}  ·  {owned.races} races, {owned.wins} wins\n" + (current ? "YOUR CURRENT CAR" : "ENTER  drive this car");
            if (car != null) _garage.Info.Show(car, note, current ? RetroUI.Green : RetroUI.Accent);
            _host.DisplayCar(car);
        }

        private void ChooseGarageCar()
        {
            CareerProfile p = Profile;
            if (p.garage.Count == 0) return;
            OwnedCar owned = p.garage[_garage.Index];
            if (owned.carId == p.currentCarId) return;
            p.currentCarId = owned.carId;
            CareerStore.Save();
            CarSpec car = Car(owned.carId);
            Toast($"Now driving the {(car != null ? car.DisplayName : owned.carId)}.");
            RefreshGarage();
        }

        // Dealership

        private void ShowDealer()
        {
            Show(Page.Dealer);
            RefreshDealer();
        }

        private void RefreshDealer()
        {
            CareerProfile p = Profile;
            _dealer.Sub.text = $"Level {p.level}  ·  {CareerProgress.Credits(p.credits)}";
            if (_dealerCars.Count == 0) return;
            _dealer.Index = Mathf.Clamp(_dealer.Index, 0, _dealerCars.Count - 1);
            CarSpec car = _dealerCars[_dealer.Index];
            CarDeal deal = CareerCalendar.DealFor(car);
            _dealer.Counter.text = $"{_dealer.Index + 1} / {_dealerCars.Count}";

            string price = CareerProgress.Credits(deal.Price);
            string note;
            Color color;
            switch (p.CanBuy(car))
            {
                case CareerProfile.BuyResult.AlreadyOwned:
                    note = $"{price}\nIN YOUR GARAGE"; color = RetroUI.Green; break;
                case CareerProfile.BuyResult.NeedsLevel:
                    note = $"{price}\nOn sale at level {deal.Level}"; color = RetroUI.Dim; break;
                case CareerProfile.BuyResult.NotEnoughCredits:
                    note = $"{price}\nNeed {CareerProgress.Credits(deal.Price - p.credits)} more"; color = RetroUI.Red; break;
                default:
                    note = _confirmBuy ? $"{price}\nENTER again to buy" : $"{price}\nENTER  buy"; color = RetroUI.Accent; break;
            }
            _dealer.Info.Show(car, note, color);
            _host.DisplayCar(car);
        }

        private void BuyDealerCar()
        {
            if (_dealerCars.Count == 0) return;
            CarSpec car = _dealerCars[_dealer.Index];
            CareerProfile.BuyResult can = Profile.CanBuy(car);
            if (can != CareerProfile.BuyResult.Bought) return;
            if (!_confirmBuy)
            {
                _confirmBuy = true;
                RefreshDealer();
                return;
            }
            _confirmBuy = false;
            Profile.Buy(car);
            CareerStore.Save();
            Toast($"Bought the {car.DisplayName}. It's in your garage.");
            RefreshDealer();
        }

        // ------------------------------------------------------------ start over

        private void BuildRetire()
        {
            _retirePage = NewPage(_root, "Start Over");
            Heading(_retirePage, "START OVER?");
            RectTransform panel = RetroUI.Box(_retirePage, "Panel", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(240f, 80f));
            RetroUI.Frame(panel, SolidPanel);
            RetroUI.Label(RetroUI.Rect(panel, "Text", new Vector2(0f, 1f), Vector2.one, new Vector2(10f, -36f), new Vector2(-10f, -8f)),
                "Your level, credits, cars and results\nwill be deleted.", 9, RetroUI.Ink, TextAnchor.UpperLeft);
            RectTransform rows = RetroUI.Rect(panel, "Rows", Vector2.zero, new Vector2(1f, 0f), new Vector2(10f, 6f), new Vector2(-10f, 36f));
            _retireMenu = new MenuList(rows, _camera, 10, 14f)
                .AddAction("Keep my career", ShowHome)
                .AddAction("Delete and start over", () =>
                {
                    CareerStore.Delete();
                    ShowStarter();
                    Toast("Career deleted. Pick a car to start again.", RetroUI.Dim);
                });
        }

        private void ShowRetire()
        {
            Show(Page.Retire);
            _retireMenu.Selected = 0;
            _retireMenu.Refresh();
            _host.DisplayCar(null);
        }

        // ------------------------------------------------------------ tick

        public void Tick()
        {
            if (_toast.text.Length > 0 && Time.unscaledTime > _toastUntil) _toast.text = string.Empty;

            switch (_page)
            {
                case Page.Home:
                    _homeMenu.Tick();
                    if (MenuInput.Back) _host.BackToTitle();
                    break;
                case Page.Events:
                    _eventsMenu.Tick();
                    UpdateDetail(_eventsMenu, i => _eventRows[i] != null ? EventDetail(_eventRows[i]) : null, _eventsDetail);
                    if (MenuInput.Back) ShowHome();
                    break;
                case Page.Championships:
                    _champsMenu.Tick();
                    UpdateDetail(_champsMenu, i => _champRows[i] != null ? ChampDetail(_champRows[i]) : null, _champsDetail);
                    if (MenuInput.Back) ShowHome();
                    break;
                case Page.Practice:
                    _practiceMenu.Tick();
                    UpdateDetail(_practiceMenu, i => _practiceRows[i] != null ? PracticeDetail(_practiceRows[i]) : null, _practiceDetail);
                    if (MenuInput.Back) ShowHome();
                    break;
                case Page.Entry:
                    _entryMenu.Tick();
                    if (MenuInput.Back) BackFromEntry();
                    break;
                case Page.Retire:
                    _retireMenu.Tick();
                    if (MenuInput.Back) ShowHome();
                    break;
                case Page.Starter:
                    if (TickCarPage(_starter, _starterCars.Count, PickStarter, () => _host.BackToTitle()) != 0) RefreshStarter();
                    break;
                case Page.Garage:
                    if (TickCarPage(_garage, Profile.garage.Count, ChooseGarageCar, ShowHome) != 0) RefreshGarage();
                    break;
                case Page.Dealer:
                    if (TickCarPage(_dealer, _dealerCars.Count, BuyDealerCar, ShowHome) != 0)
                    {
                        _confirmBuy = false;
                        RefreshDealer();
                    }
                    break;
            }
        }

        private void UpdateDetail(MenuList menu, Func<int, string> detail, Text target)
        {
            if (menu.Selected == _detailShown) return;
            _detailShown = menu.Selected;
            string text = menu.Selected >= 0 && menu.Selected < menu.Count ? detail(menu.Selected) : null;
            target.transform.parent.gameObject.SetActive(text != null);
            if (text != null) target.text = text;
        }
    }
}
