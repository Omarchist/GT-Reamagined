# Weather and time of day

Phase 4 adds time of day (dawn to night) and rain, picked before every drive. Everything is
drawn in the game's retro style: per-vertex sun light, hard-banded clouds, single-pixel stars,
thin rain streaks and blobby spray.

## Picking the conditions

Title → **Sandbox** → mode → car → track → setup page. Quick Race shows the field settings
followed by the conditions; Time Trial and Free Run show only the conditions. Saved between
sessions.

| Setting | Choices |
| --- | --- |
| Time of day | Dawn (06:18), Day (14:00), Dusk (18:42), Night (22:30), Random |
| Weather | Dry, Overcast, Light rain, Heavy rain, Random |
| Time passing | Off, 10x, 30x, 60x, 120x: the clock runs this much faster than real time during the drive |
| Changing weather | Off, On: every one to three minutes the weather moves a step (dry ↔ overcast ↔ light rain ↔ heavy rain) |

Random is picked when the track loads, and again on **Restart**. A track scene played straight
from the editor uses the settings on its **Weather** object (Day, Dry by default).

The HUD shows the clock and weather under the car and track names, e.g. `18:42  LIGHT RAIN`,
or `09:10  DRY  WET TRACK` while a track dries out. Changes are called out in the middle of the
screen: RAIN, HEAVY RAIN, RAIN EASING, RAIN HAS STOPPED.

## Time of day (`WeatherSystem`, `Atmosphere`)

- **Daytime is the track as built.** The track's own sun, ambient colours, fog and sky colour are
  the 09:30–16:30 look, so a dry day race looks exactly as before.
- Dawn, morning, golden hour, dusk, twilight and night are colour keyframes (sky overhead,
  horizon/fog, sun colour, three ambient colours, fog distance) blended by the hour.
- The sun rises at 06:00 and sets at 19:00, climbing to 38° and moving from east to west; at
  night the directional light becomes a pale blue moon. The swap happens with the sun just below
  the horizon, where both are dark, so it doesn't pop.
- **Sky dome** (`GTR/Retro Sky`): gradient from the horizon (the fog colour, so the scenery fades
  into it) to the top of the sky, the sun disc and glow, the moon, stars at night, and clouds in
  four hard bands that close into a grey lid when it's overcast.
- **Fog** closes in at night and in rain (heavy rain: about 125 m), which is also what hides the
  edge of the world.

## Lights

The Retro Lit shader now lights everything per pixel from up to 32 of the game's own lights
(`RetroLights`), picked each frame by distance to the camera. They use half-Lambert shading, so
a headlight skimming along the road still lights it up the way old racing games did.

| Light | Where | When |
| --- | --- | --- |
| Headlights | Each car's nose: a 26° spot reaching 60 m | Dark (dusk onwards) or any rain |
| Tail lamps | Each car's tail: a small red glow | With the headlights, brighter when braking |
| Brake lamps | Glow on the car model | Whenever the driver brakes (also on the grid) |
| Floodlights | Towers every 60 m outside the barriers (outside of corners, alternating on straights) | Dark, and a little in heavy rain |
| Tunnel lamps | Every tunnel lamp | Dark |

**Car lamps glow** from a lamp mask the Blender generator now paints next to each car's
texture: `Assets/_Project/Art/Cars/<id>/<id>_Glow.png`, red channel the headlamps, green the tail
lamps (see `paint.py`). Cars with pop-up lamps keep them shut and light their bumper lamps.
`CarLamps` sets `_LampHead` and `_LampTail` per car. Lamps are seen further through fog than the
car itself.

## Rain

- **Grip** (`TrackConditions`): wet tarmac has 72% of dry grip at full wetness, grass and verges
  80% of their (already low) grip. On a soaked track the tyres lose up to another 12% above
  about 140 km/h (standing water). Braking distances and cornering speeds follow from the tyre
  model; see the wet columns in the driving tests.
- **Wetness** lags the rain: light rain leaves the road about 64% wet, heavy rain 100%. The road
  soaks in under a minute in heavy rain and takes three to six minutes to dry once it stops.
- **AI** plans its speeds around the wet grip, plus a small extra margin (4% at full wetness),
  and re-plans as the track gets wetter or dries.
- **Wet road look**: darker asphalt, darker still in puddles, sky reflections at a glancing
  angle, and glints of the sun, moon, headlights and tail lamps stretched along the road.
  Materials opt in with Retro Lit's **Gets Wet** (`_WetResponse`): road and start line 1,
  kerbs 0.85, verges 0.35, barriers and concrete 0.3, grass 0.2.
- **Falling rain** (`RainEffect`, `GTR/Retro Rain`): up to 3,200 thin streaks in a box that
  wraps around the camera, animated entirely on the GPU. Streaks line up with the drop's speed
  relative to the camera, so they fly at you at speed. Drops in a headlight beam light up. No
  rain falls on the camera under a roof (tunnels, the start gantry).
- **Spray** (`WetSpray`, `GTR/Retro Spray`): every car's rear tyres throw up spray in proportion
  to speed and wetness; at night it glows red in the tail lamps of the car in front.

## Checking it

- **GTR → Cars → Run Driving Tests**: new columns for 100-0 km/h braking and circle grip on a
  soaked track.
- **GTR → AI → Run AI Tests**: new section 4, the default car at every difficulty on a soaked
  Copperleaf Hills GP (lap time, the line's wet and dry estimates, offs, resets).
- **GTR → Capture Game Screenshots**: now ends with the conditions setup page and short races at
  dusk, at night, in heavy rain, at night in light rain and on an overcast dawn
  (`13_*` to `18_*`).

After pulling this change, run **GTR → Build Main Menu** so the track scenes get their weather,
floodlights and wet materials, and let Unity reimport the cars (it picks up the lamp masks).
