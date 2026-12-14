# Car interiors and the in-car view

Phase 8 gives every car a modelled cockpit and a camera in the driver's seat: a dashboard whose
dials work, a steering wheel that turns with the front wheels, and the same view in replays and
photo mode. Like the rest of each car, the cockpits come from the Blender generator
(`Tools/Blender/cars`, see [CARS.md](CARS.md)), so they are rebuilt with the car and stay in the
late-90s low-poly look.

## In the game

- **Driving:** the camera button cycles chase → bumper → hood → **in car** → chase. The view
  you pick is remembered for the next drive (`GameSession.CameraView`).
- **Replays:** the **IN CAR** camera sits in whichever car the replay follows; switch cars as usual.
- **Photo mode:** the camera style cycles *Orbit car*, *Free* and *In car* (C, or Camera in the
  settings). In car, look round the cockpit with the sticks, arrows or a mouse drag, and zoom.
  Opened from the in-car view (driving or replay), photo mode starts in the driver's seat.

The in-car camera sways a little: the head is thrown forward under braking, back under
acceleration, out of a corner (tilting to keep the horizon level) and glances into the turn.

At night the dash lights come on with the headlamps: the dial markings and the radio glow
through the same lamp channel as the head lamps (`_LampHead`, see [WEATHER.md](WEATHER.md)).

## What each car has

| Car | Drive | Dials | Interior |
| --- | --- | --- | --- |
| Tetsuda Kaze GT Twin Turbo | RHD | twin (speedo, tach) + boost, temp | black, red-striped seats, 2+2 |
| Tetsuda Kaze RC | RHD | race: big centre tach, speedo, oil, temp; shift light | stripped, bucket seat with harness, roll cage, extinguisher |
| Hoshiro Raiden RS | RHD | twin + boost, temp | black with blue check inserts |
| Peyrac Vif 1.9 | LHD | twin white dials + temp, fuel | grey with red pinstripes |
| Ostwerk Falke 3.0 SR | LHD | quad (speedo, tach, temp, oil, fuel, volts) | grey pleated seats, wood strip |
| Granville Rampart V8 | LHD | quad + oil, temp, volts, fuel | navy, pleated bench-style seats |
| Velloro Aurea V12 | LHD | race: big centre tach, speedo, oil, temp | tan leather, black dash |
| Ashcombe Kestrel 1.8 | RHD | twin cream dials + temp, fuel | tan leather, wood dash, wood-rim wheel |
| Arklund Fjell Turbo | LHD | quad + boost, temp, fuel, oil | grey velour, comfort seats |
| Hoshiro Pico 1.3 | RHD | big centre speedo, small tach, fuel | grey plastics, 90s confetti seats |

Every speedometer reads past the car's top speed and every rev counter past its redline
(checked by the cockpit tests against `CarRoster.cs`).

## How it's modelled

`carlib/interior.py` lays the cockpit out from the driver's eye, using the body's own shape
(`CarShape`) so it fits every car:

- **The eye** sits a little behind the windscreen header (`eye_dy`), below the roof (`headroom`),
  and on the driver's side (`rhd`).
- **The steering wheel** hangs in front of and below the eye (`wheel_reach`, `wheel_drop`), its
  column tilted down (`wheel_tilt`).
- **The gauge cluster** sits where a line from the eye through the upper half of the wheel lands,
  so the dials are read through the wheel, as in a real car. The dash's rear edge is placed just
  under the line of sight to the bottom of the dials.
- **Dash, door cards, floor, seats, console, headliner, A-pillar trim, rear-view mirror** and,
  for the race car, the roll cage are closed low-poly solids placed from the body: the door cards
  meet the window sill, the dash front tucks under the windscreen base, the headliner follows the
  roof just inside it.

From inside, the body's panels face away from the camera and aren't drawn (Retro Lit culls back
faces), so the windows are clear without any glass changes; the hood, wings and door mirrors
outside still show. The body's top under the greenhouse is left open for this (the glass covers
it from outside). From outside, the windows stay opaque as before, so the interior is only drawn
while a camera is in the car.

`carlib/interior_paint.py` paints the interior atlas (1024², `<id>_Interior.png`) the same way the
body is painted, from 3D positions: seat fabrics (`seat_pattern`: stripes, check, pleats,
confetti, race harness), door cards (seams, handle, speaker), vents, glovebox and maker's name,
radio and heater controls, warning lamps, and the **dials**, drawn from the same gauge list
the game uses for the needles (scale, numbers, red band, sweep angles). The dials get about six
times the texels of the rest. `<id>_Interior_Glow.png` (1024², the same size as the atlas so the dial numbers stay sharp) is the
dash-light mask (red channel).

Interior options live in each car's `interior=dict(...)` in `carlib/roster.py`; every option and
its default is in `INTERIOR_DEFAULTS` in `carlib/interior.py`.

## Files

```
Assets/_Project/Art/Cars/<id>/<id>.fbx                  now also has Interior and SteeringWheel
Assets/_Project/Art/Cars/<id>/<id>_Interior.png         interior atlas
Assets/_Project/Art/Cars/<id>/<id>_Interior_Glow.png    dash lights mask
Assets/_Project/Art/Cars/<id>/<id>_Cockpit.json         eye, steering axis and ratio, dials (Unity space)
Assets/_Project/Scripts/Runtime/Vehicles/CarCockpit.cs  needles, wheel, shift light, showing the interior
Assets/_Project/Scripts/Runtime/Cameras/CockpitView.cs  the in-car camera (driving, replays, photo mode)
Assets/_Project/Scripts/Editor/Cars/CockpitTests.cs     checks
```

The model hierarchy gains two children, both with identity rotation like the rest:

```
<id>
  Body, Wheel_FL, Wheel_FR, Wheel_RL, Wheel_RR
  Interior         dash, seats, trim, dial faces: one mesh, the <id>_Interior material
  SteeringWheel    origin at the hub; turned about the column axis from the cockpit data
```

`CarModelPostprocessor` gives the `_Interior` material its texture and glow mask, a slightly
darker base colour (the cabin is under a roof) and no texture warp, and adds a `CarCockpit` to
the model from `<id>_Cockpit.json`, with the Interior and SteeringWheel renderers switched off.

`CarCockpit.SetViewed(viewer, true)` shows the interior; each camera passes itself and takes
itself away again, so the driving view, a replay and photo mode don't hide it under each other.
While it's shown, the steering wheel turns `SteerAngle × steeringRatio` (clockwise for right),
and needles (built on first use, one per dial) read revs, speed, boost (from throttle and revs),
oil pressure, volts, temperature and fuel. Cameras in the car use a 0.03 m near plane and the
cockpit's own field of view (56°), and put their own back when they leave.

## Rebuilding and checking

Rebuild the cars as in [CARS.md](CARS.md); `--cockpit-previews` renders just the in-car previews
(driver's view, a wide look at the dash, and a cutaway with the body hidden) to
`Screenshots/Blender/Cars`; `--previews` renders them with the outside views.

In Unity:

```
Unity -batchmode -nographics -quit -projectPath . -executeMethod GTR.EditorTools.Cars.CockpitTests.RunBatch
```

writes `Logs/cockpit_tests.txt`: every car has a cockpit (eye inside the car and on the right side,
wheel in front of it, interior hidden, dial scales cover redline and top speed), the rev counter,
speedometer and road ahead are in sight from the eye, needles point at the right numbers and the
wheel turns the right way, and the in-car cameras sit at the eye and give the camera back.

**GTR → Capture Cockpit Screenshots** (or `PlayCapture.Run -gtrOnly cockpit`) drives every car in
a short quick race from the in-car view, then night, rain, a replay's in-car camera and photo mode
in the driver's seat (`70_`–`85_`).
