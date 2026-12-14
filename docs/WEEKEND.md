# Race weekends

Phase 6 adds race weekends: practice, then qualifying, then the race, with the grid set by
qualifying times. They're a Sandbox mode of their own and a format for Career events.

## Sandbox: Race Weekend

Title → **Sandbox** → **Race Weekend** → car → track → setup (saved between sessions):

| Setting | Choices |
| --- | --- |
| Practice | Off, 3, 5, 10, 15, 20, 30 min |
| Qualifying | Off, 3, 5, 8, 10, 15, 20 min |
| Race laps | 1–20 |
| Opponents | 1–7 |
| AI difficulty | Easy, Medium, Hard, Expert |
| Opponent cars | Similar pace, Any, Same as mine |
| Time of day, weather, time passing, changing weather | as for every mode, see [WEATHER.md](WEATHER.md) |

The grid comes from qualifying; with qualifying off, from practice; with both off, it's random.
Race laps, opponents, difficulty and opponent cars are the same settings Quick Race uses.

## Practice and qualifying (`SessionDirector`)

- **On track together.** You start in the pole slot behind the line; the AI cars are spread evenly
  round the rest of the lap, so everyone starts with an out-lap and the traffic is spread out.
  Everyone is held for two seconds, then the session clock starts.
- **Times.** Each car's best clean lap counts. A lap with a reset (R) doesn't count
  ("NOT COUNTED"). The HUD's position board shows your place by best lap and the time left; a
  timing tower on the left lists the best laps (you're always on it, on the last row if need be).
  "1 MINUTE LEFT" is called in sessions longer than 90 seconds.
- **Chequered flag.** When the clock runs out, a lap already under way may be finished. The
  session is over for each car the next time it crosses the line. For you that's when the results
  come up, or straight away if you weren't on a clean lap.
- **Ending early.** Pause → **End session** stops it now. The AI then gets the laps it would still
  have done (whole laps in the time left, plus a clean lap already under way), each worked out
  from its pace with a ±0.6% spread, keeping its best. Its pace is its real best lap if it has
  one; otherwise the lap its speed profile plans for (car, skill, track grip), times how much
  slower the AI cars that did set times were than their plans this session (1.04 before anyone
  has; the AI tests print the measured ratio). Worked-out times are marked `*` on the results.
- **Results.** Position, driver, car, best lap, gap to the fastest and laps. After qualifying it's
  the starting grid ("POLE POSITION!" or "You start P5"). Then **Continue** to the next session,
  **Repeat** this one, or leave.
- **The race** is a normal race (see [RACING.md](RACING.md)) from that grid. The HUD says where
  you started ("RACE WEEKEND · FROM P3"). After it: **Race again** (same grid), **New weekend**
  (back to practice with a new field) or **Exit to menu**.

### What carries between sessions (`RaceWeekend`)

Each session is its own load of the track scene; `RaceWeekend` carries the rest:

- **The field.** Picked in the first session and kept to the end: names, cars, and each driver's
  personal pace spread (seeded), so a driver who's quick in qualifying is quick in the race.
- **The times** of practice and qualifying.
- **Conditions.** A random time of day or weather is picked once for the whole weekend. Every
  session starts at the chosen time of day. With changing weather on, the clouds, rain and the
  water on the track carry on from where the last session ended.

Leaving to the menu ends the weekend.

## Career

Every event and championship has a **Format** on its entry page:

| Format | What happens |
| --- | --- |
| Race only | The race, from the event's grid (the back) |
| Qualify + race | Qualifying, then the race from the grid it sets |
| Full weekend | Practice, qualifying, then the race |

Each event has a default and its own session lengths; you can change the format before you start.
Taking **pole** pays a bonus of 10% of the event's win prize (shown on the entry page). The rewards
screen shows where you started and how many places you made up. Payouts are only for the race;
leaving during practice or qualifying pays nothing and a championship stays on the same round.

| Event / championship | Default format | Practice | Qualifying |
| --- | --- | --- | --- |
| Twilight 300, Rain Masters, Rear-Drive Masters | Qualify + race | | 5 min |
| Oval Thunder | Qualify + race | | 3 min |
| Copperleaf Night Enduro | Full weekend | 10 min | 8 min |
| Supercar Showdown | Full weekend | 5 min | 8 min |
| Copperleaf Grand Prix | Full weekend | 10 min | 10 min |
| Sport 350 Series (each round) | Qualify + race | | 5 min |
| Grand Touring Championship (each round) | Full weekend | 5 min | 8 min |
| Everything else | Race only | 5 min | 5 min |

Set them on `CareerEvent` / `CareerChampionship` in `Runtime/Career/CareerCalendar.cs` with
`Format`, `PracticeMinutes` and `QualifyingMinutes` (a championship passes its own to every round).

## How it fits together

- `RacePlan` is everything a race or weekend is set up with: laps, field, conditions, session
  lengths. `RacePlan.FromSandbox` makes one from the menu settings, `CareerRun.PlanFor` from an
  event and a format. Quick races and career races without a weekend use one too.
- `RaceWeekend` (static) holds the weekend: the plan, which session is next, the field, the times,
  the weather. Its rules (session order, the grid from times, simulated laps) are static functions.
- `RaceSession` reads `RaceWeekend.Session` when the track loads and runs practice or qualifying
  with a `SessionDirector`, or the race with a `RaceDirector` from `RaceWeekend.GridOrder()`.
  `SessionResults` is the board after a session; `RaceHud.SetSession` adds the timing tower.
- `WeatherSystem.Capture` / `Restore` carry the weather from one session into the next.

## Checking

- **GTR → Race Weekend → Run Weekend Tests** (or
  `Unity -batchmode -nographics -quit -projectPath . -executeMethod GTR.EditorTools.Weekend.WeekendTests.RunBatch`)
  writes `Logs/weekend_tests.txt`: session order, the grid from times (ties, no time, no
  qualifying), the worked-out laps, the menu choices, and the career formats and pole bonus.
- **GTR → AI → Run AI Tests** now prints each car's flying lap against its line estimate and the
  average ratio, which is what the worked-out laps assume before anyone has set a time.
- **GTR → Capture Race Weekend Screenshots** (or `PlayCapture.Run -gtrOnly weekend`) captures the
  Sandbox page, the setup, practice with its timing, practice results, qualifying, the grid and the
  race start (`40_` to `48_` shots). The full **Capture Game Screenshots** run includes them.
