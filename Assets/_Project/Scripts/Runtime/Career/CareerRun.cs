using System.Collections.Generic;
using GTR.Race;
using GTR.Vehicles;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GTR.Career
{
    /// <summary>What a career race paid out, for the rewards screen.</summary>
    public sealed class CareerResult
    {
        public CareerEvent Event;
        public int Position;
        public int Starters;
        public bool Clean;
        public bool FirstWin;
        public int Prize;
        public int CleanBonus;
        /// <summary>Paid for taking pole position in qualifying.</summary>
        public int PoleBonus;
        /// <summary>Where the player started (1 = pole).</summary>
        public int GridPosition;
        public int Xp;
        public int XpBefore;
        public int XpAfter;
        public int LevelBefore;
        public int LevelAfter;
        public int CreditsAfter;
        /// <summary>Level-ups, gifts, unlocks and championship prizes.</summary>
        public readonly List<string> Lines = new List<string>();

        // Championship rounds.
        public List<ChampionshipEntrant> Standings;
        public bool ChampionshipOver;
        public int ChampionshipPosition;
        public CareerEvent NextRound;

        public int Credits => Prize + CleanBonus + PoleBonus;
    }

    /// <summary>
    /// Carries a career race from the menu into the track scene and its result back: the event,
    /// the car, the format (race only, or a weekend with qualifying, run by <see cref="RaceWeekend"/>),
    /// and (once the player finishes the race) the payout, saved straight away.
    /// </summary>
    public static class CareerRun
    {
        /// <summary>True while driving from the career menus; the menu opens on the career again.</summary>
        public static bool Active { get; private set; }
        /// <summary>The event being raced, or null for practice.</summary>
        public static CareerEvent Event { get; private set; }
        public static string CarId { get; private set; }
        public static WeekendFormat Format { get; private set; }
        public static CareerResult LastResult { get; private set; }

        /// <summary>Starts an event in its usual format.</summary>
        public static void StartEvent(CareerEvent e, string carId) => StartEvent(e, carId, e.Format);

        public static void StartEvent(CareerEvent e, string carId, WeekendFormat format)
        {
            Active = true;
            Event = e;
            CarId = carId;
            Format = format;
            LastResult = null;
            if (format == WeekendFormat.RaceOnly) RaceWeekend.Clear();
            else RaceWeekend.Begin(PlanFor(e, format));
            GameSession.FromMenu = true;
            GameSession.Mode = RaceMode.Career;
            SceneManager.LoadScene(e.Scene);
        }

        /// <summary>An event as a race plan: its race and conditions, and the sessions the format adds.</summary>
        public static RacePlan PlanFor(CareerEvent e, WeekendFormat format)
        {
            return new RacePlan
            {
                Laps = e.Laps,
                Opponents = e.Opponents,
                Difficulty = e.Difficulty,
                Field = FieldChoice.Similar,
                Grid = e.Grid,
                Time = e.Time,
                Weather = e.Weather,
                ClockIndex = e.ClockIndex,
                ChangingWeather = e.ChangingWeather,
                PracticeMinutes = format == WeekendFormat.FullWeekend ? Mathf.Max(1, e.PracticeMinutes) : 0,
                QualifyingMinutes = format == WeekendFormat.RaceOnly ? 0 : Mathf.Max(1, e.QualifyingMinutes),
            };
        }

        /// <summary>Time Trial on an unlocked track in the current car (no prizes).</summary>
        public static void StartPractice(string scene, string carId)
        {
            Active = true;
            Event = null;
            CarId = carId;
            LastResult = null;
            RaceWeekend.Clear();
            GameSession.FromMenu = true;
            GameSession.Mode = RaceMode.TimeTrial;
            SceneManager.LoadScene(scene);
        }

        public static void Clear()
        {
            Active = false;
            Event = null;
            CarId = null;
            Format = WeekendFormat.RaceOnly;
            RaceWeekend.Clear();
        }

        /// <summary>All catalog cars an event's rules let in (the AI field is picked from these).</summary>
        public static List<CarSpec> Pool(CarRules rules)
        {
            var pool = new List<CarSpec>();
            CarCatalog catalog = CarCatalog.Load();
            if (catalog == null) return pool;
            foreach (CarSpec spec in catalog.Cars)
                if (rules.Allows(spec)) pool.Add(spec);
            return pool;
        }

        /// <summary>The AI field kept from round 1 of a championship in progress, or null.</summary>
        public static List<ChampionshipEntrant> FixedField()
        {
            if (Event == null || !Event.IsRound) return null;
            ChampionshipRecord record = CareerStore.Current?.FindChampionship(Event.Championship.Id);
            if (record == null || !record.InProgress || record.nextRound != Event.Round) return null;
            var field = new List<ChampionshipEntrant>();
            foreach (ChampionshipEntrant e in record.entrants)
                if (!e.player) field.Add(e);
            return field.Count > 0 ? field : null;
        }

        /// <summary>
        /// Pays out a finished race and saves the career. <paramref name="standings"/> is the race
        /// order when the player crossed the line.
        /// </summary>
        public static CareerResult Finish(IReadOnlyList<RaceEntrant> standings, int resets)
        {
            CareerProfile profile = CareerStore.Current;
            if (profile == null || Event == null) return null;
            var entrants = new List<(string name, string carId, bool player)>();
            int position = standings.Count;
            for (int i = 0; i < standings.Count; i++)
            {
                RaceEntrant e = standings[i];
                entrants.Add((e.Name, e.Car != null && e.Car.Spec != null ? e.Car.Spec.id : CarId, e.IsPlayer));
                if (e.IsPlayer) position = i + 1;
            }
            int grid = RaceWeekend.PlayerGridPosition();
            LastResult = Apply(profile, Event, CarId, position, entrants, resets == 0, RaceWeekend.PlayerOnPole);
            LastResult.GridPosition = grid;
            CareerStore.Save();
            return LastResult;
        }

        /// <summary>
        /// The rules of a payout, without a race (the tests call this directly): prize and XP by
        /// place, the clean-race and pole bonuses, records, level-ups, and championship points and prizes.
        /// </summary>
        public static CareerResult Apply(CareerProfile profile, CareerEvent e, string carId, int position,
            List<(string name, string carId, bool player)> finishingOrder, bool clean, bool pole = false)
        {
            var result = new CareerResult
            {
                Event = e,
                Position = position,
                Starters = finishingOrder.Count,
                Clean = clean,
                XpBefore = profile.xp,
                LevelBefore = profile.level,
            };

            result.Prize = e.PrizeFor(position);
            result.Xp = e.XpFor(position);
            if (clean)
            {
                result.CleanBonus = Mathf.RoundToInt(result.Prize * CareerProgress.CleanBonus / 50f) * 50;
                result.Xp += Mathf.RoundToInt(result.Xp * CareerProgress.CleanBonus / 50f) * 50;
            }
            if (pole) result.PoleBonus = CareerProgress.PoleBonusFor(e);

            EventRecord record = profile.Record(e.Id);
            result.FirstWin = position == 1 && record.wins == 0;
            record.starts++;
            if (position == 1) record.wins++;
            if (record.best == 0 || position < record.best) record.best = position;

            profile.credits += result.Credits;
            profile.stats.creditsEarned += result.Credits;
            profile.stats.races++;
            if (position == 1) profile.stats.wins++;
            if (position <= 3) profile.stats.podiums++;
            profile.stats.kmRaced += e.Laps * CareerCalendar.TrackLengthKm(e.Scene);
            OwnedCar car = profile.FindCar(carId);
            if (car != null)
            {
                car.races++;
                if (position == 1) car.wins++;
            }

            if (e.IsRound) ScoreRound(profile, e, carId, finishingOrder, result);

            result.Lines.InsertRange(0, profile.AddXp(result.Xp));
            result.XpAfter = profile.xp;
            result.LevelAfter = profile.level;
            result.CreditsAfter = profile.credits;
            return result;
        }

        private static void ScoreRound(CareerProfile profile, CareerEvent e, string carId,
            List<(string name, string carId, bool player)> order, CareerResult result)
        {
            CareerChampionship champ = e.Championship;
            ChampionshipRecord record = profile.Championship(champ.Id);

            // A round raced out of turn (shouldn't happen from the menus) starts the series again.
            if (e.Round == 0 || record.nextRound != e.Round)
            {
                record.entrants.Clear();
                record.nextRound = 0;
                foreach (var entrant in order)
                    record.entrants.Add(new ChampionshipEntrant { name = entrant.player ? "YOU" : entrant.name, carId = entrant.carId, player = entrant.player });
            }

            for (int i = 0; i < order.Count; i++)
            {
                ChampionshipEntrant entrant = Find(record, order[i].name, order[i].player);
                if (entrant == null) continue;
                entrant.points += CareerChampionship.PointsFor(i + 1);
                if (entrant.player) entrant.carId = carId;
            }

            record.nextRound = e.Round + 1;
            result.Standings = record.Standings();
            result.ChampionshipPosition = record.PlayerPosition();

            if (record.nextRound < champ.Rounds.Count)
            {
                result.NextRound = champ.Rounds[record.nextRound];
                return;
            }

            // Final round: the championship prizes, then the series resets so it can be run again.
            result.ChampionshipOver = true;
            int place = result.ChampionshipPosition;
            if (record.best == 0 || place < record.best) record.best = place;
            if (place >= 1 && place <= champ.Bonus.Length && champ.Bonus[place - 1] > 0)
            {
                int bonus = champ.Bonus[place - 1];
                profile.credits += bonus;
                profile.stats.creditsEarned += bonus;
                result.Lines.Add($"Championship P{place} bonus: {CareerProgress.Credits(bonus)}");
            }
            if (place == 1)
            {
                record.titles++;
                if (!string.IsNullOrEmpty(champ.GiftCarId))
                {
                    string line = profile.GiftCar(champ.GiftCarId, $"{champ.Name} prize");
                    if (line != null) result.Lines.AddRange(line.Split('\n'));
                }
            }
            record.nextRound = 0;
            record.entrants.Clear();
        }

        private static ChampionshipEntrant Find(ChampionshipRecord record, string name, bool player)
        {
            foreach (ChampionshipEntrant e in record.entrants)
                if (player ? e.player : (!e.player && e.name == name)) return e;
            return null;
        }
    }
}
