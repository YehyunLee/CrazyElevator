"""Frame strips for picking moments: strip.py <take> <rig>[,<rig>...] <t0> <t1> [n] -> captures/<take>/strip_<t0>.jpg"""
import sys, pathlib, cv2, numpy as np
ROOT = pathlib.Path(__file__).resolve().parents[1] / 'captures'
take, rigs, t0, t1 = sys.argv[1], sys.argv[2].split(','), float(sys.argv[3]), float(sys.argv[4])
n = int(sys.argv[5]) if len(sys.argv) > 5 else 6
d = ROOT / take
info = dict(l.split(' ', 1) for l in (d / f'{take}_done.txt').read_text().splitlines() if ' ' in l)
fps, first = int(info['fps']), int(info.get('firstEncodedFrame', 0))
rows = []
for rig in rigs:
    cap = cv2.VideoCapture(str(d / f'{take}_{rig}.mp4'))
    tiles = []
    for i in range(n):
        t = t0 + (t1 - t0) * i / max(1, n - 1)
        cap.set(cv2.CAP_PROP_POS_FRAMES, int(round(t * fps)) - first)
        ok, img = cap.read()
        img = cv2.resize(img if ok else np.zeros((540, 960, 3), np.uint8), (480, 270), interpolation=cv2.INTER_AREA)
        cv2.putText(img, f'{rig} {t:.2f}s', (6, 18), cv2.FONT_HERSHEY_SIMPLEX, .5, (0, 0, 0), 3, cv2.LINE_AA)
        cv2.putText(img, f'{rig} {t:.2f}s', (6, 18), cv2.FONT_HERSHEY_SIMPLEX, .5, (255, 255, 255), 1, cv2.LINE_AA)
        tiles.append(img)
    rows.append(np.hstack(tiles))
out = d / f'strip_{t0:.1f}_{"-".join(rigs)}.jpg'
cv2.imwrite(str(out), np.vstack(rows), [cv2.IMWRITE_JPEG_QUALITY, 82])
print(out)
