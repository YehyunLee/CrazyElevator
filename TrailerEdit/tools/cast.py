"""Boarding gallery: for each take:seconds:car, the boarding car's ride and chase frames just before boarding."""
import sys, pathlib, cv2, numpy as np
sys.path.insert(0, str(pathlib.Path(__file__).parent))
from render import take_info
out = sys.argv[1]; specs = sys.argv[2:]
tw, th = 320, 180; caps = {}; rows = []
for spec in specs:
    take, t, car = spec.split(':'); t = float(t)
    d, first, fps = take_info(take)
    tiles = []
    for rig, dt in ((f'ride{car}', -.5), (f'ride{car}', 0.), (f'chase{car}', -.5)):
        key = (take, rig)
        if key not in caps: caps[key] = cv2.VideoCapture(str(d / f'{take}_{rig}.mp4'))
        caps[key].set(cv2.CAP_PROP_POS_FRAMES, int(round((t + dt) * fps)) - first)
        ok, img = caps[key].read()
        img = cv2.resize(img, (tw, th)) if ok else np.zeros((th, tw, 3), np.uint8)
        cv2.putText(img, f'{take} {t + dt:.1f} {rig}', (4, 14), cv2.FONT_HERSHEY_SIMPLEX, .4, (255, 255, 255), 1)
        tiles.append(img)
    rows.append(np.hstack(tiles))
half = (len(rows) + 1) // 2
L, R = rows[:half], rows[half:]
while len(R) < len(L): R.append(np.zeros_like(rows[0]))
cv2.imwrite(out, np.vstack([np.hstack([a, b]) for a, b in zip(L, R)]), [cv2.IMWRITE_JPEG_QUALITY, 78])
print(out, len(rows))
