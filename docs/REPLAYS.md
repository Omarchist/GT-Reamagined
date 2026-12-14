# Replays and photo mode

Phase 7 adds replays of every drive, watched with TV-style trackside cameras or from on board,
and a photo mode that stops the game anywhere to frame and save a shot in the retro style.

## Watching a replay

Every drive is recorded, in every mode: quick races, race weekend sessions, career events, Time
Trial and Free Run. **Watch replay** is on the pause menu (the race so far) and on the results
of a race, practice or qualifying (the whole session, including the cool-down lap).

Watching a replay of the race in progress stops the race: the cars leave physics, the AI, the
lap timers and the race clock stand still, and closing the replay puts everything back exactly
as it was (positions, speeds, revs, the session clock, the weather), then the pause menu or the
results come back.

| Control | Keyboard | Gamepad |
| --- | --- | --- |
| Pause / play | Space or Enter | A |
| Car in focus (in running order) | ← → or A D | D-pad ← →, bumpers |
| Camera | ↑ ↓ or W S | D-pad ↑ ↓ |
| Rewind / fast forward (×4, while held) | Q / E | Left / right trigger |
| Slower / faster (×1/8 to ×4) | Z / X | in the menu |
| Back to the start | Home or R | in the menu |
| Photo mode | P | Y |
| Hide the overlay | H | X |
| Replay menu | Esc | B or Start |

Click the time bar at the bottom to jump. The replay stops at the end; play again to start over.
The replay menu has the camera, car, speed and overlay as options, **Photo mode**,
**Save replay** and **Back** (or **Exit replay** for a saved one).

### Cameras (`ReplayCamera`)

| Camera | What it shows |
| --- | --- |
| TV | Trackside cameras, one about every 115 m, picking the car up as it approaches and zooming to keep it in frame as it passes |
| Chase | Behind the car, like the driving chase view |
| Bumper, Hood | The driving views |
| In car | The driver's view from the cockpit, dials and steering wheel working (see [INTERIORS.md](INTERIORS.md)); cars without a cockpit use the hood view |
| Side | Low on the car's flank, looking along it |
| Aerial | High behind and to one side |

The TV cameras are worked out from the track's centreline when the replay opens: each stands on
the outside of the bend ahead, back from the edge of the road and up on the ground there. A few
positions are tried for each (further back, higher, the other side) and the one that sees most of
its stretch of road wins. Under a roof (the tunnel) the camera goes on the wall. Each camera covers
from 60% of the gap before it to 40% after it. When it can't see the car (a hill, a tunnel wall),
the next or previous camera takes over if it can, otherwise the aerial view stands in.

### Overlay

Top left, the running order (positions as they were at that moment; in practice and qualifying,
by best lap). Top right, REPLAY, the camera, the speed and the race clock (race time, time left in
a session, or the lap time when driving alone). Bottom left, the car in focus: position, driver,
car, lap and speed. Bottom, the time bar.

## Saved replays

**Save replay** in the replay menu writes it to `<persistentDataPath>/Replays` (on Linux
`~/.config/unity3d/<company>/Reamagined/Replays`), a few MB per 10 minutes with 8 cars.
Title → **Replays** lists them, newest first; **Enter** loads the track and plays it (the cars are
rebuilt from their ids, with no physics), **Del** or gamepad **X** twice deletes one. Leaving a
saved replay goes back to the list.

## Photo mode (`PhotoMode`)

From the pause menu (**Photo mode**) or a replay (**P** / gamepad **Y**). The game stops (rain
hangs in the air); the camera is free.

| Control | Keyboard | Gamepad |
| --- | --- | --- |
| Orbit the car / move (free camera) | W A S D | Left stick |
| Orbit / look (free camera) | Arrows, mouse drag | Right stick |
| Closer, further / down, up | Q E, mouse wheel | Triggers |
| Zoom | Z X (wheel in the free camera) | Bumpers |
| Tilt | [ ] | D-pad ← → |
| Orbit car ↔ free camera | C | Left stick click |
| Take photo | Enter or Space | A |
| Settings | Tab | Y or Start |
| Hide the help | H | X |
| Leave | Esc | B |

Settings (kept until the game closes):

| Setting | Choices |
| --- | --- |
| Camera | Orbit car, Free |
| Car | any car on track |
| Zoom, Tilt | 10–90°, ±45° |
| Picture | 240, 480 or 720 lines |
| Colour | 15-bit (the game's), 24-bit, 9-bit, 6-bit |
| Dither | On, Off |
| Film | Normal, Vivid, Faded, Mono, Sepia, Cool |
| Scanlines, Vignette | Off, Soft, Strong |
| Frame | None, Cinema (2.39:1 bars) |

Photos are saved as PNG to `<persistentDataPath>/Photos` (Options → **Open photos folder**),
named `Reamagined_<date>_<time>.png`. They're the retro picture exactly as on screen without photo
mode's own text, scaled up by whole pixels to about 1440 lines (240 lines ×6, 480 ×3, 720 ×2).
Film, scanlines and vignette are done by the Retro Screen shader (`RetroCamera.Look`), so what you
see is what you save.

## How it works

- **Recording (`ReplayRecorder`).** The race session adds one to every drive. 30 times a second of
  game time it stores each car's position, rotation and velocity, the front wheels' steering, how
  far each wheel hangs, the wheel speeds, revs, gear, brake pedal, race position and laps, plus the
  race clock, time of day, clouds, rain and water on the track. It keeps the last 45 minutes.
- **Showing (`ReplayPlayer`).** Blends between the two samples around the moment shown.
  `VehicleController.BeginReplay` makes the body kinematic and `ShowReplayPose` places the car and
  its wheels (they turn at the recorded speed, backwards when rewinding); the lamps, spray and the
  overlay's speed read the recorded state. `EndReplay` restores the car exactly.
  `WeatherSystem.Held` stops the clock and weather moving while `ShowMoment` shows the recorded one.
- **The race clock (`GameClock`).** Race and session timing read `GameClock.Now`, which stands
  still while a replay of the race in progress is on (Unity's own clock keeps running so the rain
  and spray move in the replay).
- **Files (`ReplayData`).** Gzipped binary: a header (track scene and name, title, date, laps,
  length, drivers and car ids), then the frames.

## Checking changes

`GTR > Replays > Run Replay Tests`, or in batch:

    Unity -batchmode -nographics -quit -projectPath . -executeMethod GTR.EditorTools.Replay.ReplayTests.RunBatch

writes `Logs/replay_tests.txt`: finding and blending samples, trimming, saving and loading, the
race clock, two AI cars recorded on a real track then shown and handed back to physics exactly,
and the TV cameras on every track (how many see their road, and that every 5 m of the lap has one).

Screenshots: `GTR > Capture Replay Screenshots`, or `PlayCapture.Run -gtrOnly replay` (shots 50–68:
photo mode from the pause menu, the replay cameras and menu, photo mode's settings and filters, a
saved photo, the replays list and a saved replay). Replays it saves go to `Temp/capture_replays`.
