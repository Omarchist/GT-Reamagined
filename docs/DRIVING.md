# Driving model

Phase 2 replaces the arcade placeholder with a physical car model. Everything a car does
comes from its `CarSpec` (Assets/_Project/Data/Cars), generated from `CarRoster.cs`.

## How a car is simulated (`VehicleController`)

Physics runs at 120 Hz.

- **Suspension.** Each wheel casts a ray down from its mount. Spring rate and damping come from
  a bounce frequency and damping ratio per car, so heavy and light cars feel consistent.
  Anti-roll bars link left and right. A bump stop catches the last 2 cm.
- **Tyres.** A combined-slip model: slip ratio (wheelspin/locking) and slip angle (sliding
  sideways) share one friction budget, peaking around 12% slip and 8°, falling to about 80%
  when fully sliding. Grip scales with load (slightly less than linear) and the surface:
  grass and dirt ("Ground") about 60%, verges 80%, tarmac 100%. A `Surface` component on a
  collider overrides that.
- **Wheels** spin up and down with their own inertia plus the engine's, substepped four times
  per physics step with a semi-implicit update so they stay stable.
- **Engine.** A torque curve from peak power, peak torque rpm and a "torque rise" (turbo and
  big engines are punchier low down), a rev limiter, engine braking, and a simple clutch that
  slips below about 1.4× idle so the car can launch.
- **Gearbox and differentials.** 5 or 6 gears per car. Final drive and drag are derived from the
  car's target top speed, so each car levels off at its quoted top speed near peak power.
  FF, FR, MR and four-wheel drive (with a torque split), each axle with a limited-slip setting.
- **Brakes** with front bias and a handbrake on the rear wheels.
- **Aero.** Drag on every car; downforce on the race car and supercar, split front/rear.

## Assists (`DrivingAssists`)

Chosen in Options or the pause menu, saved between sessions.

| Assist | What it does |
| --- | --- |
| ABS | Eases the brake on any wheel that starts to lock |
| Traction control | Cuts power when the driven wheels spin |
| Stability control | Brakes the outside front wheel to catch a spin, the inside rear to tighten understeer |
| Automatic gearbox | Shifts for you; hold brake at a standstill to reverse |

The HUD shows AT/MT and lights ABS, TCS and ESC when they intervene.

## Tuning a car

1. Edit its entry in `Scripts/Editor/Cars/CarRoster.cs`.
2. **GTR → Cars → Build Car Catalog**.
3. **GTR → Cars → Run Driving Tests** writes `Logs/driving_tests.txt`: 0-100, 0-200, quarter
   mile, top speed, 100-0 braking distance, cornering g on a circle and body slip in a lane change.
   From the command line:
   `Unity -batchmode -nographics -quit -projectPath . -executeMethod GTR.EditorTools.Cars.DrivingTests.RunBatch`

## Playing

**GTR → Build Main Menu** builds the car catalog, rebuilds every track scene, writes the track
list and the MainMenu scene, and sets the build scene list. Open `Scenes/MainMenu.unity` and
press Play, or press Play in any track scene to drive the default car straight away.

**GTR → Capture Game Screenshots** plays through the menu and a track and saves screenshots to
`Screenshots/Game`. From the command line (not batch mode, it needs Play mode):
`Unity -projectPath . -executeMethod GTR.EditorTools.PlayCapture.Run`
