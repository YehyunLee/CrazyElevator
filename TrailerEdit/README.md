# Crazy Elevator trailer kit

Everything that made the gameplay trailer: a capture build of the game, the
recorded takes, the cut list and the tools that render it. The trailer has no
text, no voice and no camera footage: every frame is captured gameplay.

## Where things are

| Path | What |
| --- | --- |
| `out/CrazyElevator_Trailer_Final_1080p60.mp4` | **The final trailer** (1920x1080, 60 fps, H.264 + AAC, -14 LUFS), rendered from `edl_v6.py` |
| `edl_v6.py` | **Final cut list**: v5 plus a longer powers title, the six-angle slow-motion run-up into the crash (no VIP), and the designed crash sound |
| `edl_v5.py` | Previous cut: gameplay with the HUD and cinematic shots in turn, three power trios (card, close-up, in-game popup), five one-line titles in the logo's style, VIP, results, logo |
| `edl_v4.py` | Previous cut (more cards and cutaways, more titles) |
| `edl_v3.py` | Earlier cut: gameplay view without HUD, passenger roll call |
| `edl_final.py` | First cut list (v2), kept for comparison |
| `captures/v2_*/` | The takes the trailer uses: one MP4 per camera, a per-frame log, events, sound log, sound clips |
| `out/stills/`, `out/CrazyElevator_Trailer_stills.jpg` | Clean screenshots for itch.io, and a frame-every-1.5 s sheet of the cut |
| `sfx_design/` | Designed crash sounds (`tools/impact.py`): used for every collision, layered under the game's own crash cue |
| `REVIEW.md` | Calls made, what was not checked, weakest parts, upload notes |
| `configs/*.json` | One capture config per take (world, seed, cameras, slow-motion keys) |
| `tools/` | Capture helpers and the editor (see below) |
| `../Assets/Trailer/` | Capture code inside the Unity project (not part of the shipped game) |

## How the footage was made

The capture code is `Assets/Trailer/` plus a few small trailer-only switches in the game
scripts. All of them are keyed on `TrailerHooks.Active`, which is only true when the capture
player starts with `-trailer <config.json>`, so normal play and normal builds are unaffected:

- both elevators are CPU-driven, the world and round are fixed per take, the world
  reveal confirms itself, ability cutaways and the VIP pause are skipped;
- player input is ignored, so typing while a take records cannot pause it;
- game time runs on a fixed 1/60 s clock (including the countdown, lane changes and
  hit-stop, which normally use the real-time clock), and destinations use a seeded
  random generator. The same seed therefore replays the same round, frame for frame;
- every sound effect the game plays is logged with its frame, and its clip saved,
  so the editor can rebuild the sound in sync;
- the HUD never appears (it is drawn on screen, the cameras render to textures), and world-space
  text plus the cabin's seven-segment floor counter are hidden from the trailer cameras.

`TrailerDirector` adds cameras that render straight to 1920x1080 textures (so the
HUD, which is drawn on screen, never appears), hides world-space text, and pipes
each camera to ffmpeg:

| Camera | Shot |
| --- | --- |
| `game` | exactly the player's shaft view, minus the HUD |
| `wide` | long-lens two-shot of both cars |
| `crane` | world reveal: from above the top floor down to the start line |
| `chaseA` / `chaseB` | follow camera on the coral / teal car, lags a little so speed reads |
| `rideA` / `rideB` | eye-level three-quarter view: riders in the glass car and on the landing |
| `orbitA` | slow orbit around the coral car |
| `flyby`, `lowA`, `cabinA` | extra angles, configured per take |

Slow motion is real in-engine slow motion: a take can carry speed keys
(`speedFrames` / `speedValues`) that slow the whole game clock, so every frame is a new
rendered frame. `tools/slowmo.py` writes such a config so that a chosen impact lands at
the end of the slowdown and plays at full speed (the game's own hit-stop still fires).

## Re-recording

```sh
./build.sh                      # batch-mode build of Builds/Trailer/CrazyElevatorTrailer.app (close the editor first)
./capture.sh configs/hero_w1.json   # one take (runs in the background, does not take focus)
./hero_all.sh 1 2 3 4 0         # full takes with all 8 cameras, for picking new angles (about 9 minutes each)
./slow_all.sh v2_w0 v2_w1 ...   # any list of configs, one after another
python3 tools/slowmo.py slow_forest 3 104 3067 "0.16:230,0.05:45"   # slow-motion take config
```

Seeds 101-105 (office, candy, underwater, forest, space; round 3) were used. If the
game changes, the same seeds will play differently: re-scout with `tools/moments.py`
and `tools/angles.py` and update the cut list.

## Re-cutting

```sh
V=<python with numpy, opencv-python, soundfile, scipy, pyloudnorm>  # plus ffmpeg on PATH
$V tools/mix.py edl_v6.py out/mix.wav                    # music + game sound effects, -14 LUFS
$V tools/render.py edl_v6.py out/trailer.mp4 --audio out/mix.wav
$V tools/render.py edl_v6.py out/preview.mp4 --preview --from 40 --to 50   # quick look
$V tools/board.py edl_v6.py out/board.jpg                # storyboard of every shot
```

The music is the game's own `Crazy Elevator Main Theme V2.wav` (116 BPM).
`tools/grid.py` fits its beat grid; the cut list places every cut and impact on it.

## Screen takes (v4)

`configs/ui_*.json` set `"screen": true`: the player opens a 1920x1080 borderless window and records
the finished screen, so the HUD, world roulette, passenger cards (`"cards": true`), ability cutaways
(`"cutaways": true`), the VIP reveal (`"vipIntro": true`) and the results screen all appear exactly as
players see them. Both seats are labelled as players, not CPU. Titles are drawn by `tools/titles.py`
in the game's LemonMilk font and palette; `tools/endcard.py` builds the logo end card from the title
screen (`python tools/endcard.py <menu_frame.png> captures/endcard/endcard_endcard.mp4 6`).
