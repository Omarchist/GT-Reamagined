# Phase 9 content

## Tracks

Both are generated like Copperleaf Hills (data in `Scripts/Editor/Tracks`, built by `CircuitBuilder`;
`Circuits.All()` lists every circuit for GTR > Build Main Menu).

| Track | Layouts | Look |
| --- | --- | --- |
| Saltwind Bay (`SaltwindBay.cs`) | GP 2.67 km, Harbour 1.89 km | Seaside town: promenade, headland tunnel, clifftop, lighthouse, harbour chicane, palms and umbrella pines, sea with beach and shallows |
| Red Mesa Speedway (`RedMesaSpeedway.cs`) | Oval 2.57 km (14° banking), Road Course 2.86 km | Desert speedway under red mesas: grandstands, water tower, hangar, motel and diner, cacti, scrub, rocks |

Generator additions: `CircuitSpec.Banks` (banked corners; the road, kerbs and barriers tilt and
`TrackInfo.BankAt` feeds the AI's corner speeds), `CircuitSpec.Sea` (shoreline, beach, animated
water via `WaterSurface`), `SceneryMix` (deciduous, evergreen, palm, umbrella pine, cactus, bush,
rocks), mesa hills, and lighthouse / water tower / hangar buildings.

Elevation: `CircuitSpec.HeightScale` stretches the plan heights and hills, `Undulation` (metres, over
`UndulationWavelength`) adds rolling crests and dips that fade out near the start lines, and
`HeightSmoothing` averages the profile so crests stay round (radius 550 m or more, grades up to about
12%). Copperleaf Hills climbs 0 to 32 m (×1.6 plus 2.5 m undulation), Saltwind Bay 5 to 45 m (×1.6),
and the Red Mesa Road Course crosses a 13 m infield crest. The Red Mesa Oval stays flat apart from its banking.

Build them from the GTR menu or batch:
`-executeMethod GTR.EditorTools.Tracks.TrackPreviewCapture.BuildAndCaptureAll -gtrTracks SaltwindBay,RedMesaSpeedway`.
`AITests` drives the new GP, Oval and Road Course layouts too.

## Cars

Four new cars in `carlib/roster.py` (bodies and cockpits) and `CarRoster.cs` (driving data): see
[CARS.md](CARS.md). Rebuild every car from one Blender build (the texture atlas packing differs
between Blender versions; see [INTERIORS.md](INTERIORS.md)).

## Menus

The track list shows a map of the highlighted layout (the centreline, read from the built scene by
`MainMenuBuilder` into `TrackCatalog.Entry.outline`, with the start line marked). Options gained
music volume, sound volume and music in races.

## In-car fixes

- Door mirrors and the rear-view mirror show the road behind (`CarMirrors`: one small backward
  camera shared by the three glasses; Options > In-car mirrors turns it off).
- In the in-car view the HUD speed panel becomes a compact readout in the top right corner.
- No rain drops are drawn inside the cabin (`_GTR_RainNear` starts the rain 3.2 m out in the car).

## Performance

URP shadow maps are off (nothing in the game casts URP shadows: cars use blob shadows and the
Retro Lit shader has no shadow pass). Car sounds stop the voices they aren't using.

Screenshots: `PlayCapture.Run -gtrOnly phase9`.
