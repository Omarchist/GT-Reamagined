# Career mode

Phase 5 adds Career: a driver level that grows with XP from races, prize money (credits), a
garage of cars you own, a dealership, single events and championships, and regions and tracks
that open as you level up. Everything is saved between sessions.

Title screen → **Career**. A new career starts by choosing a free first car (Hoshiro Pico 1.3,
Peyrac Vif 1.9 or Ashcombe Kestrel 1.8) with 15,000 Cr in the bank.

| Page | What it does |
| --- | --- |
| Home | Level, XP bar, credits, what the next level brings, your current car |
| Events | Single races by region. Locked ones show the level they open at |
| Championships | Series of rounds with points; the champion wins a car |
| Entry | Pick one of your cars that qualifies (< >) and start |
| Garage | Your cars, where each came from and its record; ENTER makes it your current car |
| Dealership | Every car, cheapest first, with its price and the level it goes on sale |
| Practice | Time Trial (with your ghost) on any unlocked track, in your current car |
| Start over | Deletes the career (asks first) |

Sandbox is unchanged: every car and track, no strings attached.

## Progression

- **XP and levels.** Reaching level *L* takes `1000 × (L − 1)^1.6` XP in total (rounded to 50):
  1,000 for level 2, 5,800 for 4, 13,150 for 6, 33,650 for 10, 111,150 for 20. Levels stop at 40.
- **Prizes.** Each event lists the prize money and XP for a win. Other places get a share:
  100 / 70 / 55 / 45 / 38 / 32 / 27 / 23 %. A race without a reset (R) adds 20 % to both.
- **Level-up rewards.** Level 2 → 5,000 Cr, 3 → Peyrac Vif 1.9, 4 → 10,000 Cr, 5 → Arklund
  Fjell Turbo, 8 → Ostwerk Falke 3.0 SR, 10 → Hoshiro Raiden RS, 13 → Tetsuda Kaze GT Twin Turbo,
  16 → Tetsuda Kaze RC. Any other level pays 2,500 Cr × level. A gift car you already own is paid
  out at its dealership price instead.
- **Unlocks.** Regions, tracks, events, championships and dealership cars each have a level. The
  level-up screen lists what just opened.

### Regions and tracks

| Region | Opens | Tracks (level) |
| --- | --- | --- |
| Copperleaf Valley | 1 | East (1), West (1), Original (2), GP (4) |
| Proving Grounds | 3 | Test Oval (3) |
| Saltwind Coast | 4 | Harbour (4), GP (6) |
| Red Mesa | 7 | Oval (7), Road Course (8) |

Phase 9 events: Harbour Sprint (4), Promenade Classic (5), Lighthouse Trophy (6), Saltwind Night
Race (10), Mesa 500 (7), Infield Challenge (8), Desert Dusk Duel (11), Red Mesa Night Oval (13), and
the Coast to Desert Cup championship (8, gift: Calvesi Fulmine 16V Evo). The Grand Touring
Championship now visits Saltwind GP and both Red Mesa layouts. New dealership cars: Moriya Tsubame
MR-T and Calvesi Fulmine (level 4), Halden Regent V8 (7), Velloro Aurea GTR (14); the Aurea GTR is
also the level 20 gift. `CareerCalendar.cs` is the source of truth.

### Events

Race-only events start from the back of the grid. Each event also has a format (race only,
qualify + race, full weekend) that you can change on its entry page; with qualifying the grid
comes from your time and pole pays 10% of the win prize. See [WEEKEND.md](WEEKEND.md). The AI field is picked from the cars the rules allow, closest
in estimated pace to the car you bring.

| Event | Level | Track | Laps | Rules | AI | Conditions | Win |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Sunday Cup | 1 | CH East | 2 | Max 150 PS | 5, Easy | Day | 5,000 Cr / 600 XP |
| Front-Drive Trophy | 1 | CH West | 2 | Max 150 PS, FF | 5, Easy | Day | 5,500 / 650 |
| Autumn Trophy | 2 | CH Original | 3 | Max 160 PS | 7, Medium | Overcast | 8,000 / 900 |
| Lightweight Challenge | 3 | CH Original | 3 | Max 1,100 kg | 7, Medium | Day | 10,000 / 1,100 |
| Oval Sprint | 3 | Test Oval | 6 | Max 160 PS | 5, Medium | Day | 7,000 / 800 |
| Touring Car Trophy | 4 | CH GP | 3 | Max 250 PS | 7, Medium | Day | 14,000 / 1,500 |
| Twilight 300 | 5 | CH East | 5 | Max 300 PS | 7, Medium | Dusk, time 60x | 16,000 / 1,700 |
| Rain Masters | 6 | CH West | 4 | Max 350 PS | 7, Hard | Heavy rain | 22,000 / 2,200 |
| Rear-Drive Masters | 7 | CH GP | 4 | FR/MR road cars | 7, Hard | Day | 26,000 / 2,600 |
| Oval Thunder | 8 | Test Oval | 12 | Max 400 PS | 7, Hard | Dusk | 20,000 / 2,200 |
| Copperleaf Night Enduro | 9 | CH GP | 8 | Max 350 PS | 7, Hard | Night, time 30x, changeable | 42,000 / 4,200 |
| Supercar Showdown | 11 | CH GP | 5 | Road cars | 7, Hard | Dusk | 60,000 / 5,000 |
| Copperleaf Grand Prix | 14 | CH GP | 6 | Open | 7, Expert | Day | 90,000 / 7,000 |

### Championships

Points 10-8-6-5-4-3-2-1. The field (drivers and cars) is fixed at round 1 and kept to the end.
Progress is saved after every round; **Give up championship** on its entry page clears it. When the
last round is done the bonus is paid, the champion gets the car, and the series can be run again.

| Championship | Level | Rules | AI | Rounds | Each round (win) | Champion |
| --- | --- | --- | --- | --- | --- | --- |
| Clubman Series | 2 | Max 160 PS | Medium | East 3, West 3 (dawn), Original 3 | 6,000 / 700 | 20,000 Cr + Ashcombe Kestrel 1.8 |
| Sport 350 Series | 6 | Max 350 PS | Hard | West 3, East 4 (dusk), Original 3 (light rain), GP 3 | 15,000 / 1,600 | 60,000 Cr + Granville Rampart V8 |
| Grand Touring Championship | 12 | Open | Expert | Original 4, West 4 (dusk), Oval 10 (night), East 5 (heavy rain), GP 5 | 40,000 / 4,000 | 200,000 Cr + Velloro Aurea V12 |

2nd and 3rd in a championship pay half and 30 % of the champion's bonus.

### Dealership

| Car | Price | On sale |
| --- | --- | --- |
| Hoshiro Pico 1.3 | 9,800 | 1 |
| Peyrac Vif 1.9 | 16,500 | 1 |
| Ashcombe Kestrel 1.8 | 19,500 | 1 |
| Arklund Fjell Turbo | 34,000 | 3 |
| Granville Rampart V8 | 52,000 | 4 |
| Ostwerk Falke 3.0 SR | 58,000 | 5 |
| Hoshiro Raiden RS | 74,000 | 6 |
| Tetsuda Kaze GT Twin Turbo | 79,000 | 6 |
| Velloro Aurea V12 | 260,000 | 10 |
| Tetsuda Kaze RC | 420,000 | 12 |

A car added later without a listed price is priced and gated from its power.

## Adding content

Everything lives in `Runtime/Career/CareerCalendar.cs`:

- **New track or layout:** add it to a region with `.Track(scene, level)` (or add a new
  `CareerRegion`), then give it events or championship rounds. The scene name is the one in the
  track catalog (GTR > Build Main Menu).
- **New event:** add a `CareerEvent` to `Events`: track, level, laps, opponents, AI difficulty, car
  rules (`CarRules`: max PS, max weight, drive layouts, road cars only), conditions, prize and XP.
- **New championship:** a `CareerChampionship` with `.Round(scene, laps, time, weather)` calls.
- **New car:** add it to `Deals` (price and level), and optionally to a level reward or a
  championship prize.

Then run **GTR → Career → Run Career Tests**: it checks every track, car and event is real, that
each event has a car you could own by its level, and prints how fast a steady driver levels up.

## How it fits together

- `CareerProfile` is the save: level, XP, credits, garage (`OwnedCar`), event records,
  championships in progress, stats. The rules that change it (payouts, gifts, buying) are methods on
  it and on `CareerRun.Apply`, so they can be tested without a race.
- `CareerStore` saves it as JSON to `<persistent data>/Career/career.json`, keeping the previous
  save as `career.bak`; a broken save falls back to the backup. On Linux that's
  `~/.config/unity3d/<company>/Reamagined/Career/`.
- `CareerRun` carries the event and car from the menu into the track scene
  (`GameSession.Mode = RaceMode.Career`). `RaceSession` sets the race up from the event (laps, AI,
  field, grid, conditions), and when you cross the line calls `CareerRun.Finish`, which pays out and
  saves straight away. The race order at that moment is the result.
- After the results board, **Continue** opens `CareerRewards`: place, prize money, clean-race
  bonus, XP filling the level bar, level-ups and unlocks, and the table for a championship round.
  Then **Race again**, **Next round** or **Back to career**.
- Quitting a race from the pause menu pays nothing; a championship stays on the same round.
- `CareerMenu` builds the career pages on the main menu's canvas. `MenuList` gained scrolling
  (`MaxVisible`), headings and rows whose text changes.

## Checking

- **GTR → Career → Run Career Tests** (or
  `Unity -batchmode -nographics -quit -projectPath . -executeMethod GTR.EditorTools.Career.CareerTests.RunBatch`)
  writes `Logs/career_tests.txt`. It uses a temporary save, never your own.
- **GTR → Capture Career Screenshots** (or `PlayCapture.Run -gtrOnly career`) captures the career
  pages and a career race through to the rewards on a throwaway save (`20_` to `30_` shots). The full
  **Capture Game Screenshots** run includes them at the end.
