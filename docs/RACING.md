# Racing, AI and Sandbox

Phase 3 adds AI opponents, race rules and the Sandbox modes.

## Sandbox modes

Title screen → **Sandbox** → mode → car → track → setup (time of day and weather for every
mode, see [WEATHER.md](WEATHER.md); the field as well for a quick race).

| Mode | What it is |
| --- | --- |
| Quick Race | Standing start from a two-wide staggered grid against 1–7 AI cars, 1–20 laps |
| Race Weekend | Practice, qualifying and the race, with the grid set by qualifying (see [WEEKEND.md](WEEKEND.md)) |
| Time Trial | Alone on track with the ghost of your best clean lap for that car and track |
| Free Run | Alone on track with lap timing (what you get when pressing Play in a track scene) |

Quick Race setup (saved between sessions):

| Setting | Choices |
| --- | --- |
| Opponents | 1–7 |
| Laps | 1–20 |
| AI difficulty | Easy, Medium, Hard, Expert |
| Opponent cars | Similar pace (closest estimated lap time on this track), Any, Same as mine |
| Start from | Back of grid, Random, Pole |

## Race rules (`RaceDirector`)

- Cars line up 8 m apart, alternating sides 2.7 m off the centreline, the first 12 m behind
  the line. Pole is on the side the racing line takes into the first corner.
- Everyone is held on the brakes during a 3-second countdown. Lap 1 is timed from the green.
- Position comes from distance covered: completed laps plus the distance into the current lap.
- A lap only counts if the car passed every quarter of it in order (no shortcuts or reversing over
  the line). A lap during which the car was reset (R) still counts for the race but not as a best lap.
- The winner finishes after the set number of laps. Everyone else finishes the next time they
  cross the line, so lapped cars finish a lap down.
- When you finish, an AI driver takes your car round a slow cool-down lap while the results
  are shown. **Race again** restarts with the same settings.

## AI drivers (`AIDriver`, `RacingLine`)

- **Racing line.** Worked out once per track from the centreline: each point is pulled towards the
  midpoint of its neighbours (which straightens the path) while staying 1.5 m inside the edge of
  the road. Long strides first so whole corners move together, then short ones to smooth it. The
  result is close to a minimum-curvature line: wide on entry, clipping the apex, wide on exit.
- **Speed profile.** For each car and skill: the corner speed the tyres allow at each point
  (including downforce), then a forward pass for how fast the car can accelerate (power, drag and
  the grip left over from cornering) and a backward pass for where it has to brake.
- **Driving.** Steers at a point 7–40 m ahead on the line (pure pursuit) with yaw damping to catch
  slides, and works the pedals to match the profile a moment ahead. Uses ABS, traction and
  stability control and the automatic gearbox.
- **Traffic.** Gives room to cars alongside, pulls out to the side with more room (leaning towards
  the next corner's line) to pass, and backs off rather than running into the car ahead.
- **Recovery.** Backs out after 2.5 s stuck, and is put back on the line (at a clear spot) if it's
  upside down, far off the road or still stuck after two tries.

| Difficulty | Corner grip used | Braking grip used | Line wander |
| --- | --- | --- | --- |
| Easy | 76% | 62% | ±1.1 m |
| Medium | 85% | 72% | ±0.7 m |
| Hard | 92% | 82% | ±0.35 m |
| Expert | 97% | 90% | ±0.12 m |

Each AI driver also gets a ±2.5% personal spread so a field doesn't run as one train. Tune the
numbers in `AISkill.For` (Runtime/AI/AIDifficulty.cs).

## Checking the AI

**GTR → AI → Run AI Tests** laps the AI on every built track without entering Play mode and writes
`Logs/ai_tests.txt`: lap times at each difficulty, every car at Hard against the line's estimate,
and a full eight-car race from the grid with offs and resets. From the command line:

`Unity -batchmode -nographics -quit -projectPath . -executeMethod GTR.EditorTools.AI.AITests.RunBatch [-gtrQuick]`

`-gtrQuick` runs only the default car on the GP layout.

## Time Trial ghost (`GhostRunner`)

Every lap is recorded at 30 samples a second. The best clean lap is kept as the ghost and saved to
`<persistent data>/Ghosts/<track>_<car>.ghost`, so it's there next time. The ghost replays from the
start line in step with your lap. It's drawn with **GTR/Ghost**, which leaves out every other pixel
of the low-res screen (a checkerboard), the period-correct way to draw something see-through.
Toggle it in the pause menu.

## Screenshots

**GTR → Capture Game Screenshots** now also captures the Sandbox and race setup pages and a one-lap
quick race on Copperleaf Hills East (your car on autopilot) from the grid to the results.
