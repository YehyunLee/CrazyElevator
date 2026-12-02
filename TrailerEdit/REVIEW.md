# Trailer review notes

## What it is

`out/CrazyElevator_Trailer_1080p60.mp4`: 72.3 s, 1920x1080, 60 fps, H.264 High (about 18 Mbps)
+ AAC 320 kbps, 166 MB. Measured on the final file: -14.0 LUFS integrated, true peak -1.6 dBTP. Every frame is captured gameplay from the real game (CPU vs CPU rounds):
no HUD, no titles, no captions, no voice-over, no camera footage. World-space text in the game
(destination numbers, sign labels, speech-bubble text) and the cabin's LED floor counter are hidden
in the capture build. The sound is the game's own main theme plus the game's own sound effects,
placed where they happened.

## Structure (cut to the main theme, 116 BPM)

| Time | Music | Picture |
| --- | --- | --- |
| 0:00-0:10 | light intro | An ordinary office elevator: tower reveal, the Boss boards, confetti delivery, the rival bumps in while a guard watches |
| 0:10-0:16 | intro build | Whip up into the candy tower, then "3-2-1" (the game's own countdown sounds) at the underwater, forest and space start lines |
| 0:16-0:38 | drums in | GO: launch bump in candy. A world tour: candy, underwater, forest, space, each a real sequence cut between angles (pickups, bumps, rage quits, confetti, a goblin watching a crash, the Alien). Then a bubble trap, a kick, a bump |
| 0:38-0:44 | breakdown | In-engine slow motion: a fairy rides up while the rival car drops from above, nearly frozen in the near-silent bar |
| 0:44 | the drop | Head-on crash exactly on the drop (flash, shake, the game's hit-stop) |
| 0:44-1:06 | drums | Chaos: crashes in every world, syrup + monster, whirlpool, current, a split screen of four worlds, rage quits, confetti, one-beat cuts |
| 1:06-1:12 | outro | Slow-motion confetti, then the coral car alone in space with the planet and UFO; fade to black on the elevator's arrival ding |

## Calls I made (and why)

- **Music**: the game's own `Crazy Elevator Main Theme V2.wav`. It is 71.7 s with a clear intro, drums,
  breakdown and drop, so the whole trailer follows its shape and every cut sits on its beat grid.
- **Office first**: the least colourful world opens the trailer on purpose. "An ordinary elevator"
  makes the jump to candy, underwater, forest and space feel crazy, which matches the name.
- **CPU vs CPU**: both cars are driven by the game's own CPU logic, so the footage is real
  gameplay. A trailer-only breaker sends one car away when the two CPUs pin each other.
- **No HUD at all**: the HUD is drawn on screen (IMGUI), and the trailer cameras render to
  textures, so it never appears. Score, timer and labels are text, and you asked for none.
- **Slow motion is real**: the game clock itself is slowed (every frame newly rendered), and
  speeds back up so the impact plays at full speed and triggers the game's own hit-stop.
- **Loudness**: -14 LUFS (YouTube's playback level) with true peaks under -1 dBTP after AAC.

## Not checked, or weakest parts

- **Nobody has listened to the mix.** I placed and measured everything (beat alignment of the
  countdown, the drop crash and the split-screen pops is within ~50 ms; loudness and peaks are
  measured), but I cannot hear it. Listen once on headphones and on laptop speakers.
- The game's effects bus sits about 8.5 LU under the music. If you want the crashes louder or the
  confetti chimes quieter, change `CLIP_GAIN` or `SFX_BUS` in `tools/mix.py` / `edl_final.py` and re-mix.
- The breakdown slow motion is five similar forest angles; it reads as tension, but it is the
  least varied stretch.
- Some candy shots are busy (candy canes everywhere); the cars are easiest to read in underwater,
  forest and space.
- Tiny blank dark plates remain where the cabin's LED counter was (no digits). The first render
  still showed a mirrored floor number there; every take was re-shot with the counter hidden.
- In the office round the two CPUs still pin each other after 22 s; only its first 15 s are used.
  This is a real CPU bug worth fixing in the game (two CPU cars bumping in one spot forever).

## Also in `out/`

- `CrazyElevator_Trailer_stills.jpg`: one frame every 1.5 s, for a quick look at the whole cut.
- `stills/`: ten clean 1920x1080 in-game screenshots (no HUD, no text) for the itch.io page.
- `mix_final.wav`: the soundtrack on its own (48 kHz, 24-bit).

## Upload

- YouTube: upload the MP4 as is (1080p60). Title, description and tags carry the words; the
  video has none. Use a still from 0:30 (the Alien) or 0:44 (the crash) as the thumbnail.
- itch.io: paste the YouTube link into "Gameplay video or trailer" on the edit page so it sits
  at the top of the page.
