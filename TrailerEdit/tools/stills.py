"""Exports clean 1920x1080 stills (no HUD, no text) from the takes, for the itch.io page."""
import pathlib, subprocess, sys
sys.path.insert(0, str(pathlib.Path(__file__).parent))
from render import take_info, FFMPEG
OUT = pathlib.Path(__file__).resolve().parents[1] / 'out' / 'stills'
OUT.mkdir(parents=True, exist_ok=True)
PICKS = [
    ('01_office_boss', 'v2_w0', 'rideB', 5.2), ('02_office_guard_bump', 'v2_w0', 'rideA', 11.15),
    ('03_candy_clown_trio', 'v2_w1', 'rideB', 5.1), ('04_underwater_diver', 'v2_w2', 'chaseB', 24.8),
    ('05_forest_goblin_crash', 'v2_w3', 'chaseB', 42.9), ('06_space_alien', 'v2_w4', 'rideA', 9.5),
    ('07_space_alien_crash', 'v2_w4', 'rideA', 53.33), ('08_slowmo_crash', 'v2_slow_forest', 'rideA', 55.68),
    ('09_confetti', 'v2_slow_confetti', 'chaseA', 34.3), ('10_space_ending', 'v2_w4', 'orbitA', 95.5),
]
for name, take, rig, t in PICKS:
    d, first, fps = take_info(take)
    local = max(0.0, t - first / fps)
    subprocess.run([FFMPEG, '-hide_banner', '-loglevel', 'error', '-y', '-ss', f'{local:.3f}',
                    '-i', str(d / f'{take}_{rig}.mp4'), '-frames:v', '1', str(OUT / f'{name}.png')], check=True)
    print(OUT / f'{name}.png')
