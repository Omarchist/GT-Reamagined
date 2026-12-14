# Sound and music

Every sound and song is generated in code when the game starts (`Scripts/Runtime/Audio`); there are
no recorded samples. Clips are mono at 22,050 Hz, which is part of the retro sound.

| File | Does |
| --- | --- |
| `Synth.cs` | Noise, biquad filters, seamless loops (`Synth.Loop` runs the excitation through the filter twice and keeps the second pass) |
| `EngineSound.cs` | Engine loops per engine type, plus turbo, blow-off, squeal, rumble, wind, scrape, impact and shift sounds |
| `CarAudio.cs` | On every car (added by `CarFactory`): mixes the sounds from rpm, throttle, slip and contacts |
| `GameAudio.cs` | One object across scenes: owns the audio listener (follows `Camera.main`), menu sounds, music, rain, pause |
| `MusicComposer.cs` | Five original songs written as data and played by a small synthesizer |
| `MenuSounds.cs` | Menu blips and the rain loop |

## Engines

`CarSpec.cylinders`, `engineLayout` (Inline, V, Flat) and `turbo` (set in `CarRoster.cs`) pick the
voice. Each engine type gets three loops: on throttle at 2,000 and 5,500 rpm and lifted at 3,500 rpm.
`CarAudio` pitches them to the live rpm, crossfades low to high through the rev range and on to off
with the throttle. The firing pattern is the character: an even inline four buzzes, a cross-plane
V8 burbles (uneven bank pulses), a flat four drums (unequal headers), a V12 howls. Turbo cars add
a whistle that follows boost and a blow-off when you lift on boost.

In replays the throttle isn't recorded, so engine load is read from rpm and speed changes; tyre
slip comes from the car's motion in both live driving and replays.

## Music

| Song | Where | Tempo |
| --- | --- | --- |
| Showroom Lounge | Menus | 96 |
| Copperleaf Sunrise, Neon Harbour, Red Mesa Heat, Night Oval | Races (one at random per session) | 124–164 |

Each song is 32 bars: groove, then chords and arpeggio, then the lead tune (a two-bar motif and an
answer, fitted to each chord), then a varied lead. Notes that ring past the end wrap to the start,
so the loop is seamless. Songs are composed on worker threads at start-up (about 2 s in total).

## Options

Music volume, Sound volume (0–10) and Music in races (on/off), stored in `GameSession`.
A stopped game clock (pause menu, paused replay, photo mode) pauses the world's sounds;
menu sounds and music carry on.
