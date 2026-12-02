"""Writes a capture config that replays a take's round and slows it down into a moment.

usage: slowmo.py <name> <world> <seed> <impact_frame> <stages> [rigs] [pre_s] [post_s]
  stages: "speed:video_frames,..." after the slowdown begins, e.g. "0.15:250,0.04:40"
          (each stage ramps over 12 frames from the previous speed); the last stage ramps back
          to 1.0 so the impact plays at full speed (and the game's own hit-stop fires).
The script solves when the slowdown must start so the impact lands at the end of the ramp."""
import json, sys, pathlib
ROOT = pathlib.Path(__file__).resolve().parents[1]
name, world, seed, impact = sys.argv[1], int(sys.argv[2]), int(sys.argv[3]), int(sys.argv[4])
stages = [(float(s.split(':')[0]), int(s.split(':')[1])) for s in sys.argv[5].split(',')]
rigs = sys.argv[6].split(',') if len(sys.argv) > 6 else ['chaseA', 'chaseB', 'rideA', 'rideB', 'wide', 'orbitA']
pre = float(sys.argv[7]) if len(sys.argv) > 7 else 2.0
post = float(sys.argv[8]) if len(sys.argv) > 8 else 2.5
RAMP, BACK = 12, 6
# video-frame keys relative to the slowdown start, and game frames they consume
keys, game, v, speed = [(0, 1.0)], 0.0, 0, 1.0
for s, hold in stages:
    game += RAMP * (speed + s) / 2; v += RAMP; keys.append((v, s)); speed = s
    game += hold * s; v += hold; keys.append((v, s))
game += BACK * (speed + 1.0) / 2; v += BACK; keys.append((v, 1.0))
start = impact - int(round(game))       # game frame (= video frame) where the slowdown begins
frames = [start + k for k, _ in keys]
values = [s for _, s in keys]
impact_video = start + v
cfg = {"outDir": str(ROOT / 'captures' / name), "take": name, "world": world, "round": 3, "seed": seed,
       "fps": 60, "captureSeconds": (impact_video + post * 60) / 60 + .5, "postRollSeconds": 30,
       "recordFrom": max(0, start - pre * 60) / 60, "recordTo": (impact_video + post * 60) / 60,
       "width": 1920, "height": 1080, "rigs": rigs, "quality": 80,
       "speedFrames": frames, "speedValues": values}
(ROOT / 'configs' / f'{name}.json').write_text(json.dumps(cfg, indent=1))
print(f'{name}: slowdown starts at video/game frame {start} ({start / 60:.2f}s); impact expected at video frame '
      f'{impact_video} ({impact_video / 60:.2f}s); slow segment {v} frames = {v / 60:.2f}s covering {game:.0f} game frames')
print('keys', list(zip(frames, values)))
