using System;
using System.Collections.Generic;
using GTR.Vehicles;
using UnityEngine;

namespace GTR.Career
{
    [Serializable]
    public class OwnedCar
    {
        public string carId;
        /// <summary>How it was got, e.g. "Starter car", "Bought", "Level 5 gift", "Clubman Series prize".</summary>
        public string source;
        public string acquiredUtc;
        public int races;
        public int wins;
    }

    [Serializable]
    public class EventRecord
    {
        public string eventId;
        /// <summary>Best finishing place (0 = never finished).</summary>
        public int best;
        public int starts;
        public int wins;
    }

    [Serializable]
    public class ChampionshipEntrant
    {
        public string name;
        public string carId;
        public bool player;
        public int points;
    }

    [Serializable]
    public class ChampionshipRecord
    {
        public string championshipId;
        /// <summary>The next round to race (0 = not started).</summary>
        public int nextRound;
        /// <summary>The field, fixed at round 1 and kept to the end.</summary>
        public List<ChampionshipEntrant> entrants = new List<ChampionshipEntrant>();
        /// <summary>Best final championship place (0 = never completed).</summary>
        public int best;
        public int titles;

        public bool InProgress => nextRound > 0;

        /// <summary>Entrants by points, ties broken by the order they were entered.</summary>
        public List<ChampionshipEntrant> Standings()
        {
            var list = new List<ChampionshipEntrant>(entrants);
            var order = new Dictionary<ChampionshipEntrant, int>();
            for (int i = 0; i < entrants.Count; i++) order[entrants[i]] = i;
            list.Sort((a, b) => a.points != b.points ? b.points.CompareTo(a.points) : order[a].CompareTo(order[b]));
            return list;
        }

        public int PlayerPosition()
        {
            List<ChampionshipEntrant> standings = Standings();
            for (int i = 0; i < standings.Count; i++)
                if (standings[i].player) return i + 1;
            return 0;
        }
    }

    [Serializable]
    public class CareerStats
    {
        public int races;
        public int wins;
        public int podiums;
        public int creditsEarned;
        public float kmRaced;
    }

    /// <summary>
    /// One career save: driver level and XP, credits, the garage and results. Saved as JSON by
    /// <see cref="CareerStore"/>. Rules that change it (rewards, buying, gifts) live here so the
    /// tests can run them without a race.
    /// </summary>
    [Serializable]
    public class CareerProfile
    {
        public const int CurrentVersion = 1;

        public int version = CurrentVersion;
        public string startedUtc;
        public int xp;
        public int level = 1;
        public int credits;
        public string currentCarId;
        public List<OwnedCar> garage = new List<OwnedCar>();
        public List<EventRecord> events = new List<EventRecord>();
        public List<ChampionshipRecord> championships = new List<ChampionshipRecord>();
        public CareerStats stats = new CareerStats();

        public static CareerProfile New(string starterCarId)
        {
            var profile = new CareerProfile
            {
                startedUtc = Now(),
                credits = CareerCalendar.StartingCredits,
            };
            profile.AddCar(starterCarId, "Starter car");
            profile.currentCarId = starterCarId;
            return profile;
        }

        private static string Now() => DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");

        // ------------------------------------------------------------ garage

        public bool Owns(string carId) => FindCar(carId) != null;

        public OwnedCar FindCar(string carId)
        {
            foreach (OwnedCar car in garage)
                if (car.carId == carId) return car;
            return null;
        }

        public OwnedCar AddCar(string carId, string source)
        {
            OwnedCar car = FindCar(carId);
            if (car != null) return car;
            car = new OwnedCar { carId = carId, source = source, acquiredUtc = Now() };
            garage.Add(car);
            if (string.IsNullOrEmpty(currentCarId)) currentCarId = carId;
            return car;
        }

        /// <summary>
        /// Gives a car as a reward. If it's already in the garage, pays its dealership price instead.
        /// Returns lines for the rewards screen (split on newlines).
        /// </summary>
        public string GiftCar(string carId, string source)
        {
            CarCatalog catalog = CarCatalog.Load();
            CarSpec spec = catalog != null ? catalog.Find(carId) : null;
            string name = spec != null ? spec.DisplayName : carId;
            if (spec == null && catalog != null) return null; // not in this build
            if (Owns(carId))
            {
                CarDeal deal = CareerCalendar.DealFor(spec);
                int cash = deal != null ? deal.Price : 0;
                credits += cash;
                stats.creditsEarned += cash;
                return $"{source}: {name}\n  already in your garage: +{CareerProgress.Credits(cash)}";
            }
            AddCar(carId, source);
            return $"{source}: {name}";
        }

        public enum BuyResult { Bought, AlreadyOwned, NeedsLevel, NotEnoughCredits }

        public BuyResult CanBuy(CarSpec spec)
        {
            if (Owns(spec.id)) return BuyResult.AlreadyOwned;
            CarDeal deal = CareerCalendar.DealFor(spec);
            if (level < deal.Level) return BuyResult.NeedsLevel;
            if (credits < deal.Price) return BuyResult.NotEnoughCredits;
            return BuyResult.Bought;
        }

        public BuyResult Buy(CarSpec spec)
        {
            BuyResult result = CanBuy(spec);
            if (result != BuyResult.Bought) return result;
            credits -= CareerCalendar.DealFor(spec).Price;
            AddCar(spec.id, "Bought");
            return result;
        }

        // ------------------------------------------------------------ unlocks

        public bool TrackUnlocked(string scene) => level >= CareerCalendar.TrackLevel(scene);

        public bool RegionUnlocked(CareerRegion region) => region != null && level >= region.Level;

        public bool EventUnlocked(CareerEvent e) =>
            e != null && level >= e.Level && TrackUnlocked(e.Scene);

        public bool ChampionshipUnlocked(CareerChampionship c)
        {
            if (c == null || level < c.Level) return false;
            foreach (CareerEvent round in c.Rounds)
                if (!TrackUnlocked(round.Scene)) return false;
            return true;
        }

        /// <summary>Owned cars that may enter, in garage order.</summary>
        public List<CarSpec> EligibleCars(CarRules rules)
        {
            var list = new List<CarSpec>();
            CarCatalog catalog = CarCatalog.Load();
            if (catalog == null) return list;
            foreach (OwnedCar owned in garage)
            {
                CarSpec spec = catalog.Find(owned.carId);
                if (spec != null && rules.Allows(spec)) list.Add(spec);
            }
            return list;
        }

        // ------------------------------------------------------------ records

        public EventRecord Record(string eventId)
        {
            foreach (EventRecord r in events)
                if (r.eventId == eventId) return r;
            var record = new EventRecord { eventId = eventId };
            events.Add(record);
            return record;
        }

        public EventRecord FindRecord(string eventId)
        {
            foreach (EventRecord r in events)
                if (r.eventId == eventId) return r;
            return null;
        }

        public ChampionshipRecord Championship(string id)
        {
            foreach (ChampionshipRecord r in championships)
                if (r.championshipId == id) return r;
            var record = new ChampionshipRecord { championshipId = id };
            championships.Add(record);
            return record;
        }

        public ChampionshipRecord FindChampionship(string id)
        {
            foreach (ChampionshipRecord r in championships)
                if (r.championshipId == id) return r;
            return null;
        }

        // ------------------------------------------------------------ XP

        /// <summary>Adds XP and hands out the rewards of every level gained. Returns lines for the rewards screen.</summary>
        public List<string> AddXp(int amount)
        {
            var lines = new List<string>();
            xp = Mathf.Max(0, xp + amount);
            int reached = CareerProgress.LevelForXp(xp);
            while (level < reached)
            {
                level++;
                LevelReward reward = CareerCalendar.RewardFor(level);
                lines.Add($"LEVEL {level}");
                if (reward.Credits > 0)
                {
                    credits += reward.Credits;
                    stats.creditsEarned += reward.Credits;
                    lines.Add($"Level {level} gift: {CareerProgress.Credits(reward.Credits)}");
                }
                if (!string.IsNullOrEmpty(reward.CarId))
                {
                    string line = GiftCar(reward.CarId, $"Level {level} gift");
                    if (line != null) lines.AddRange(line.Split('\n'));
                }
                lines.AddRange(CareerCalendar.UnlocksAt(level));
            }
            return lines;
        }

        /// <summary>Fixes anything a hand-edited or older save could get wrong.</summary>
        public void Repair()
        {
            garage ??= new List<OwnedCar>();
            events ??= new List<EventRecord>();
            championships ??= new List<ChampionshipRecord>();
            stats ??= new CareerStats();
            foreach (ChampionshipRecord c in championships) c.entrants ??= new List<ChampionshipEntrant>();
            garage.RemoveAll(c => c == null || string.IsNullOrEmpty(c.carId));
            xp = Mathf.Max(0, xp);
            level = Mathf.Clamp(Mathf.Max(level, CareerProgress.LevelForXp(xp)), 1, CareerProgress.MaxLevel);
            if (garage.Count == 0) AddCar(CareerCalendar.StarterCars[0], "Starter car");
            if (FindCar(currentCarId) == null) currentCarId = garage[0].carId;
            version = CurrentVersion;
        }
    }
}
