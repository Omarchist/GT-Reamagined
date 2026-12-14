# Cars

Fourteen fictional late-80s and 90s cars (ten from Phase 3, four added in Phase 9). Every make, model, badge and
livery is made up for this game; the cars evoke a class of car without copying a real model.

They are modelled in Blender by a Python generator in `Tools/Blender/cars`, so every car can
be rebuilt, tweaked or added to from data. The look is "semi-realistic": proportions, panel
lines, lights and wheels read as real cars, but the polygons stay visible, like a late-90s
console racer with a bit more detail.

## Roster

| Car | Year | Class | Layout | Look |
| --- | --- | --- | --- | --- |
| Tetsuda Kaze GT Twin Turbo | 1994 | Sports coupe | FR | Red fastback GT, rear wing, round tail lamps |
| Tetsuda Kaze RC | 1994 | GT race car | FR | Race version of the Kaze: flares, splitter, high wing, #23 livery |
| Hoshiro Raiden RS | 1996 | Sports sedan | 4WD | Blue rally-bred sedan, hood scoop, tall wing, gold wheels |
| Peyrac Vif 1.9 | 1989 | Hot hatch | FF | White three-door with dark lower body and red pinstripe |
| Ostwerk Falke 3.0 SR | 1992 | Sports sedan | FR | Silver four-door, full-width grille, multi-spoke wheels |
| Granville Rampart V8 | 1993 | Muscle coupe | FR | Dark blue fastback, twin white stripes, full-width tail lamps |
| Velloro Aurea V12 | 1995 | Supercar | MR | Yellow mid-engine wedge, pop-up lamps, side intakes, quad exhausts |
| Ashcombe Kestrel 1.8 | 1991 | Roadster | FR | British racing green, black soft top, round lamps |
| Arklund Fjell Turbo | 1993 | Estate | FR | Dark red wagon with roof rails |
| Hoshiro Pico 1.3 | 1990 | City car | FF | Pale blue three-door, steel wheels, black bumpers |
| Moriya Tsubame MR-T | 1991 | Sports coupe | MR | Orange mid-engine turbo two-seater, pop-up lamps, side scoops |
| Calvesi Fulmine 16V Evo | 1992 | Rally hatch | 4WD | Red five-door with flared arches, quad lamps, rally stripe |
| Halden Regent V8 | 1996 | Grand tourer | FR | Dark teal long-hood fastback, wood and tan leather inside |
| Velloro Aurea GTR | 1995 | GT race car | MR | Endurance version of the Aurea: orange and black #7, high wing |

Each car is about 3,800 to 4,300 triangles including its four 16-sided wheels and its cockpit
(about 1,100 to 1,300 of those), with one 1024×1024 paint texture and one 1024×1024 interior
texture. The cockpits are described in [INTERIORS.md](INTERIORS.md).

## Files

```
Tools/Blender/cars/build_cars.py        entry point
Tools/Blender/cars/carlib/roster.py     the cars (one dictionary each)
Tools/Blender/cars/carlib/spec.py       every tunable parameter, with defaults
Tools/Blender/cars/carlib/shape.py      body and greenhouse loft
Tools/Blender/cars/carlib/parts.py      wheels, mirrors, wings, exhausts, scoops, rails
Tools/Blender/cars/carlib/paint.py      paints the texture (lights, grilles, panel lines, liveries)
Tools/Blender/cars/carlib/interior.py   the cockpit: dash, dials, seats, doors, steering wheel, cage
Tools/Blender/cars/carlib/interior_paint.py  paints the interior texture (fabrics, dials, wood, labels)
Assets/_Project/Art/Cars/<id>/<id>.fbx         model used by Unity
Assets/_Project/Art/Cars/<id>/<id>_Paint.png   its texture
Assets/_Project/Art/Cars/<id>/<id>_Glow.png    lamp mask, 256×256: red = headlamps, green = tail lamps (docs/WEATHER.md)
Assets/_Project/Art/Cars/<id>/<id>_Interior.png       cockpit texture
Assets/_Project/Art/Cars/<id>/<id>_Interior_Glow.png  cockpit lamp mask: red = dash lights
Assets/_Project/Art/Cars/<id>/<id>_Cockpit.json       eye point, field of view, dials and steering (docs/INTERIORS.md)
Art/Blender/Cars/<id>.blend                    the same car as a Blender scene
```

The `.blend` files live outside `Assets` so Unity doesn't try to import them. Open one in
Blender to look at or hand-edit a car; it uses the texture next to the FBX.

## Rebuilding the cars

With Blender 4.2 or newer (built and tested with Blender 5.3):

```
blender --background --python Tools/Blender/cars/build_cars.py -- [options]
```

or with the Blender Python module (`pip install bpy` in a Python version it supports):

```
python Tools/Blender/cars/build_cars.py [options]
```

| Option | Does |
| --- | --- |
| `--cars id1,id2` | only these cars (default: all) |
| `--previews` | also render studio previews to `Screenshots/Blender/Cars` (not committed), cockpit renders included |
| `--cockpit-previews` | only the cockpit renders (driver's view, dash, cutaway) |
| `--list` | list the roster |

A full rebuild takes about two minutes. The FBX, texture and `.blend` are overwritten in place,
so Unity reimports them and keeps their `.meta` files (and anything that references them).

## Adding or changing a car

1. Add or edit an entry in `carlib/roster.py`. Anything not set comes from `DEFAULTS` in
   `carlib/spec.py`, which lists every parameter with a comment: overall package (length,
   width, wheelbase, wheel size), the plan and side profile, greenhouse and roof style
   (`notch`, `fast`, `hatch`, `wagon`), lights, grille, wings, exhausts, wheels, paint,
   stripes and race livery.
2. Rebuild just that car: `--cars <id> --previews`, and look at the previews.
3. In Unity, the new folder under `Assets/_Project/Art/Cars` is picked up automatically.

Keep names fictional: no real manufacturer names, badges or another game's branding.

## In Unity

`CarModelPostprocessor` (Scripts/Editor/Cars) sets the import for everything under
`Assets/_Project/Art/Cars`: metre scale with no extra rotation, imported normals (they carry
the faceted shading), no cameras, lights or animation, and an embedded material that uses
**GTR/Retro Lit** with the paint texture. Textures are point-filtered for crisp texels.
Cars use half-strength affine texture warp so liveries and plates stay readable; change
`CarAffineStrength` there, or the material's slider, to taste. Like everything else, the warp
only shows beyond the Retro Camera's **Texture Warp Start** distance (15 m by default).

Each model is a single hierarchy:

```
<id>                 root, identity transform (the car's origin is on the ground under its centre)
  Body               body, glass, lights, mirrors, wing, exhausts: one mesh, one material
  Interior           cockpit: dash, dials, seats, doors, pedals, cage (second material, hidden until viewed)
  SteeringWheel      origin at the hub, turned by CarCockpit
  Wheel_FL           front left wheel, origin at the wheel centre
  Wheel_FR
  Wheel_RL
  Wheel_RR
```

- The car faces **+Z**, with +X to its right and +Y up, in metres.
- All children have identity rotation and scale. Right-hand wheels are already turned to
  face outwards, so every wheel spins about its local X axis and steers about local Y.
- `GTR.Vehicles.CarVisual` finds the wheels by name and turns them:
  `UpdateWheels(distanceTravelled, steerAngleDegrees)`. Its `WheelRadius` and `Wheelbase`
  come from the model.

The test scene and the generated tracks put the player in the car named by
`TestSceneBuilder.PlayerCarId` (the Hoshiro Raiden RS): the model sits under a "Test Car" object
with the Rigidbody, a box collider sized from the model, and the Phase 1 arcade controller, which
also spins and steers the wheels through `CarVisual`. Change the id and rebuild the scene to drive
another car. If the model is missing, the old box placeholder is used.

**GTR → Cars → Capture Showroom Previews** renders every car in a plain studio with the retro
look (320×240, dithered, vertex snapping) and a clean shot, plus a line-up of the roster, to
`Screenshots/Cars`. Its `report.txt` lists each car's size, triangle count and wheel positions
as a quick check that the import is right. From the command line:

```
Unity -batchmode -projectPath . -executeMethod GTR.EditorTools.Cars.CarShowroom.CaptureBatch
```

(Rendering needs a GPU, so don't add `-nographics`.)

## How the generator works

- **Body.** A car is lofted from cross-sections along its length, twelve points per side
  from the rocker panel over the shoulder to the centre of the hood or roof. Curves along the
  length shape the plan view (nose and tail rounding, flared arches, waist), the beltline, hood,
  deck and tumblehome. Wheel arches are cut by the same sections, with walls down into the
  wheel wells. Bumpers close the ends.
- **Greenhouse.** A second loft from the windscreen base over the roof to the rear glass, so
  notchbacks, fastbacks, hatchbacks and wagons come from the same code.
- **Details** are separate small meshes merged into the body: mirrors, wings with endplates,
  exhaust tips, hood scoops, roof rails and splitters. Wheels are 16-sided with tyre walls,
  tread and a dished rim.
- **Shading.** Edges sharper than about 24° stay hard and the rest are smoothed, which gives
  the "you can see the faces" look without the body looking like folded paper.
- **Texture.** Every face is tagged with what it is (side, hood, glass, grille, tyre…). The
  painter walks the UV layout texel by texel and paints from the 3D position: headlights,
  grilles, tail lamps, panel and door lines, handles, plates, stripes, numbers and lettering
  (a small built-in pixel font), with colours rounded to 15-bit like the game's screen.
