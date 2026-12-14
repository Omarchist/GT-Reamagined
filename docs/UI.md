# HUD and menu graphics

Every picture in the HUD and menus is drawn in code at start-up by `GTR.UI.RetroArt`: no image
files, so it's all original, point-filtered and as chunky as the rest of the game. Sprites use 100
pixels per unit, so one texel is one virtual pixel on a `RetroUI` canvas (240 lines tall).

## The kit (`RetroArt`, `RetroUI`)

| Piece | Where it's used |
| --- | --- |
| `RetroIcon` pixel icons (flag, stopwatch, sun/moon/dawn, cloud/rain, trophy, car, cog, film, cone, coin, lock, star, garage, wheel, power, back, calendar, road, helmet, gearbox, note, speaker, monitor, camera, arrows). 12×12 patterns in `RetroArt.Pattern` (`#` full, `+` dark, `.` clear); a dark outline is added automatically. White, so tint them with the Image colour. | Menu rows, HUD, results |
| `RetroUI.Frame(rect, colour)` | Every panel: a top-lit gradient fill with a bevelled edge (dark outline, light top/left, shaded bottom/right). |
| `RetroUI.Heading(page, text)` | Page titles: a dark band fading right, a gold rule and the red/orange/gold racing stripes. |
| `RetroUI.Footer(page, text)` | Control hints along the bottom as key caps. Text format is unchanged: hints split by five spaces, key and action by two ("ENTER  choose     ESC  back"). `FooterHints` rebuilds the caps when the text changes. |
| `RetroUI.Pill`, `SegmentOverlay`, `RetroArt.Stripes/Fade/Band/Gradient/Circle` | Badges, segmented stat and XP bars, highlights, lamps, dots. |
| `RetroArt.Dial(redline)` | Rev counter face per car: numbered thousands (baked 3×5 digits), half-thousand ticks, red zone from the redline. Scale tops out at `DialMax` (redline + 400, rounded up to 1000). |
| `RetroArt.Drivetrain(layout)` | Top view of a car with the driven wheels gold and the engine red (front or mid). |
| `RetroArt.TrackMap(outline, size)` | Track maps: dark edge, light road, chequered start, gold arrow for direction. `Normalise` turns a `TrackInfo.Centreline` into an outline. |

## Menus

`MenuList` draws the selected row with a gold highlight bar and pointer; option values sit on the
right between arrows; scrolling lists show up/down arrows. `WithIcon(icon, colour)` puts an icon in
front of the last row added, and `WithIcon(() => icon, () => colour)` lets it change with the row
(career events and championships: lock, star for new, trophy in gold/silver/bronze, calendar for a
championship in progress). The car page shows year/class/layout badges, the drivetrain diagram and
segmented stat bars; the race setup page has a conditions preview with big sky and weather icons.

## HUD (`RaceHud`)

- Bottom right: rev counter dial with a needle, shift light, speed and gear. In-car view swaps it
  for the compact speed/gear box (the dash has its own dials).
- Top left: gold lap header with a chequered flag; current, last and best laps.
- Position badge: place in gold/silver/bronze for the podium, with its ending (1ST, 2ND...), field
  size and race clock (session clock in practice/qualifying).
- Bottom left: mini-map with a dot for every car (yours gold, on top), then AT/MT and ABS/TCS/ESC
  lamps that light amber when the assist acts.
- Top right: car and track, then the clock and weather as icons plus text.
- Centre: messages on a banner; the countdown also shows three start lights (red one by one, then green).

## Checking changes

`PlayCapture.Run -gtrOnly ui` captures the menus, two career pages and a one-lap quick race
(`100_`–`115_` in `Screenshots`). The editor can't run in the cloud, so changes here are
uncompiled until opened in Unity.
