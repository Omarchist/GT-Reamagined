# GT Reamagined (working title)

An original racing sim with the look and feel of late-90s console racers: low-poly cars,
a 240-line image, wobbly vertices, warped textures and dithered 15-bit colour, paired
with modern features like AI difficulty levels, driving assists, weather, time of day
and a level-based career.

All cars, tracks, brands and art are fictional and made for this project.

See [docs/ROADMAP.md](docs/ROADMAP.md) for the development phases.

## Screenshots

Phase 2 (driving, cars and menus):

| | |
| --- | --- |
| ![Title screen](docs/screenshots/phase2/01-title-screen.png) | ![Car select: Hoshiro Raiden RS](docs/screenshots/phase2/02-car-select-hoshiro-raiden-rs.png) |
| Title screen | Car select: Hoshiro Raiden RS |
| ![Car select: Hoshiro Pico 1.3](docs/screenshots/phase2/03-car-select-hoshiro-pico.png) | ![Track select](docs/screenshots/phase2/04-track-select.png) |
| Car select: Hoshiro Pico 1.3 | Track select |
| ![Options](docs/screenshots/phase2/05-options.png) | ![In race at Copperleaf Hills](docs/screenshots/phase2/06-in-race-copperleaf-hills.png) |
| Options | In race at Copperleaf Hills Original |

## Requirements

- Unity 6.7 LTS (6000.7.x) via Unity Hub
- Universal Render Pipeline (URP) and the Input System package

## First-time setup

The repository holds our own code and assets. Unity's generated project settings are
added once, from the official URP template:

1. Clone this repository (for example with GitHub Desktop).
2. In Unity Hub, create a **new** project with the **Universal 3D** template and Unity 6.7 LTS.
   Put it anywhere, for example your Desktop. Open it once, then close Unity.
3. From that new project, copy these three folders into the cloned repository:
   - `Assets/Settings`  →  `Assets/Settings`
   - `Packages`  →  `Packages`
   - `ProjectSettings`  →  `ProjectSettings`
4. In Unity Hub, choose **Add → Add project from disk** and pick the cloned repository folder. Open it.
5. If Unity reports that the Input System package is missing, install it from
   **Window → Package Manager** and let Unity restart.
6. Commit everything Unity created (the three folders above and the new `.meta` files) and push.
   You can delete the temporary template project afterwards.

## Try it

1. Menu **GTR → Build Main Menu**. This builds the cars, the tracks and the menu (it takes a minute).
2. Open `Assets/_Project/Scenes/MainMenu.unity` and press **Play**.
3. Choose **Sandbox**, then a mode, a car and a track:
   - **Quick Race**: a standing start against up to seven AI cars. Set the laps, AI difficulty
     (Easy, Medium, Hard, Expert), which cars they drive and where you start on the grid.
   - **Time Trial**: drive alone against the ghost of your best lap.
   - **Free Run**: just drive, with lap timing.

| Action | Keyboard | Gamepad |
| --- | --- | --- |
| Throttle / brake | W / S or ↑ / ↓ | Right / left trigger |
| Steer | A / D or ← / → | Left stick |
| Handbrake | Space | B / Circle |
| Shift up / down (manual) | E / Q | RB / LB |
| Change camera | C | Y / Triangle |
| Reset to track | R | Select / Share |
| Pause | Esc | Start |

With the automatic gearbox, hold brake at a standstill to reverse. Assists (ABS, traction
control, stability control, gearbox) are in Options and the pause menu. See
[docs/DRIVING.md](docs/DRIVING.md) for how the cars are simulated and tuned, and
[docs/RACING.md](docs/RACING.md) for the AI drivers, race rules and ghosts.

## Tweaking the retro look

Select **Main Camera** and adjust **Retro Camera** while playing:

- **Vertical Resolution**: 240 is the classic look, 480 is sharper.
- **Snap Resolution Override**: lower values make vertices wobble more.
- **Texture Warp Start**: textures nearer than this (15 m by default) are drawn perspective-correct;
  further away they warp like a 90s console's. Bringing it much closer makes the big ground
  polygons at the bottom of the screen smear.
- **Colour Levels** and **Dither Strength**: 32 levels is 15-bit colour.

Each material using **GTR/Retro Lit** also has **Vertex Snap Strength** and
**Affine Texture Warp** sliders.

## Project layout

```
Assets/_Project/
  Art/Cars/          car models (FBX) and paint textures, generated in Blender
  Scripts/Runtime/   game code (GTR.Runtime assembly)
    Rendering/       retro camera
    Input/           driver input (player, later the wheel)
    AI/              AI drivers and racing lines
    Race/            race session, race rules, lap timing, ghosts
    Vehicles/        cars
    Cameras/         chase / bumper / hood cameras
    UI/              menus, HUD, results
    Tracks/          track info (name, layout, centreline)
  Scripts/Editor/    editor tools (GTR.Editor assembly)
    Tracks/          circuit builder, track definitions, preview capture
    Cars/            car import settings, showroom preview capture, driving tests
    AI/              AI lap tests
  Shaders/           GTR/Retro Lit, GTR/Retro Screen, GTR/Ghost
  Scenes/            scenes
  Generated/         assets created by editor tools
Art/Blender/Cars/    the cars as Blender scenes
Tools/Blender/cars/  car generator (Blender Python)
docs/                roadmap and design notes
```
