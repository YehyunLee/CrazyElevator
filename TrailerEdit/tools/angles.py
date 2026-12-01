"""Moment x camera grid: angles.py <out.jpg> <rigs,comma> <take>:<seconds>:<label> ..."""
import sys, pathlib, cv2, numpy as np
sys.path.insert(0, str(pathlib.Path(__file__).parent))
from render import take_info
out, rigs = sys.argv[1], sys.argv[2].split(',')
tw, th = 384, 216
caps, rows = {}, []
for spec in sys.argv[3:]:
    take, t, label = spec.split(':', 2)
    d, first, fps = take_info(take)
    tiles = []
    for rig in rigs:
        key = (take, rig)
        path = d / f'{take}_{rig}.mp4'
        if key not in caps:
            caps[key] = cv2.VideoCapture(str(path)) if path.exists() else None
        img = np.zeros((th, tw, 3), np.uint8)
        if caps[key] is not None:
            caps[key].set(cv2.CAP_PROP_POS_FRAMES, int(round(float(t) * fps)) - first)
            ok, frame = caps[key].read()
            if ok: img = cv2.resize(frame, (tw, th), interpolation=cv2.INTER_AREA)
        cv2.putText(img, f'{rig} {label} {t}', (5, 16), cv2.FONT_HERSHEY_SIMPLEX, .45, (0, 0, 0), 3, cv2.LINE_AA)
        cv2.putText(img, f'{rig} {label} {t}', (5, 16), cv2.FONT_HERSHEY_SIMPLEX, .45, (255, 255, 255), 1, cv2.LINE_AA)
        tiles.append(img)
    rows.append(np.hstack(tiles))
cv2.imwrite(out, np.vstack(rows), [cv2.IMWRITE_JPEG_QUALITY, 80])
print(out)
