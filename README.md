# GT Reamagined (working title)

An original racing sim with the look and feel of late-90s console racers: low-poly cars,
a 240-line image, wobbly vertices, warped textures and dithered 15-bit colour, paired
with modern features like AI difficulty levels, driving assists, weather, time of day
and a level-based career.

All cars, tracks, brands and art are fictional and made for this project.

See [docs/ROADMAP.md](docs/ROADMAP.md) for the development phases.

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

1. Menu **GTR → Build Test Scene**. This generates `Assets/_Project/Scenes/TestTrack.unity`.
2. Press **Play**.

| Action | Keyboard | Gamepad |
| --- | --- | --- |
| Throttle / brake | W / S or ↑ / ↓ | Right / left trigger |
| Steer | A / D or ← / → | Left stick |
| Handbrake | Space | B / Circle |
| Change camera | C | Y / Triangle |
| Reset car | R | Select / Share |
| Toggle help | F1 | |

The car in Phase 1 is a placeholder for testing the look and controls. Real driving
physics arrive in Phase 2.

## Tweaking the retro look

Select **Main Camera** and adjust **Retro Camera** while playing:

- **Vertical Resolution**: 240 is the classic look, 480 is sharper.
- **Snap Resolution Override**: lower values make vertices wobble more.
- **Colour Levels** and **Dither Strength**: 32 levels is 15-bit colour.

Each material using **GTR/Retro Lit** also has **Vertex Snap Strength** and
**Affine Texture Warp** sliders.

## Project layout

```
Assets/_Project/
  Scripts/Runtime/   game code (GTR.Runtime assembly)
    Rendering/       retro camera
    Input/           driver input (player, later AI and wheel)
    Vehicles/        cars
    Cameras/         chase / bumper / hood cameras
    UI/              HUD
  Scripts/Editor/    editor tools (GTR.Editor assembly)
  Shaders/           GTR/Retro Lit, GTR/Retro Screen
  Scenes/            scenes
  Generated/         assets created by editor tools
docs/                roadmap and design notes
```
