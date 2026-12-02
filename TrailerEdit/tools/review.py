"""Review sheets for a take: thumbnails every N seconds with the events that happen near them.

usage: review.py <take_dir> <rig> [every_seconds] [start_s] [end_s]
Writes <take_dir>/review_<rig>.jpg (for picking moments; never used in the trailer).
"""
import csv, sys, pathlib, cv2, numpy as np

take_dir = pathlib.Path(sys.argv[1]); rig = sys.argv[2]
every = float(sys.argv[3]) if len(sys.argv) > 3 else 2.0
start = float(sys.argv[4]) if len(sys.argv) > 4 else 0.0
end = float(sys.argv[5]) if len(sys.argv) > 5 else 1e9
take = take_dir.name
done = dict(l.split(' ', 1) for l in (take_dir / f'{take}_done.txt').read_text().split('\n') if ' ' in l)
fps = int(done['fps']); first = int(done.get('firstEncodedFrame', 0))
events = list(csv.DictReader(open(take_dir / f'{take}_events.csv')))
cap = cv2.VideoCapture(str(take_dir / f'{take}_{rig}.mp4'))
n = int(cap.get(cv2.CAP_PROP_FRAME_COUNT))
tw, th = 384, 216
tiles = []
t = start
while t < end:
    f = int(round(t * fps)) - first
    if f >= n: break
    cap.set(cv2.CAP_PROP_POS_FRAMES, f)
    ok, img = cap.read()
    if not ok: break
    img = cv2.resize(img, (tw, th), interpolation=cv2.INTER_AREA)
    near = [e for e in events if abs(int(e['frame']) - (f + first)) <= every * fps / 2
            and not e['event'].startswith('points')]
    label = f"{t:5.1f}s f{f + first}"
    cv2.rectangle(img, (0, 0), (tw, 18), (0, 0, 0), -1)
    cv2.putText(img, label, (4, 13), cv2.FONT_HERSHEY_SIMPLEX, .42, (255, 255, 255), 1, cv2.LINE_AA)
    y = th - 6
    for e in near[-4:][::-1]:
        txt = f"{e['event']} @{int(e['frame'])/fps:.1f}"
        col = (60, 60, 255) if e['event'] == 'collision' else (60, 220, 60) if e['event'].startswith('happy') else (255, 200, 80)
        cv2.rectangle(img, (0, y - 13), (len(txt) * 8 + 6, y + 3), (0, 0, 0), -1)
        cv2.putText(img, txt, (3, y), cv2.FONT_HERSHEY_SIMPLEX, .42, col, 1, cv2.LINE_AA)
        y -= 17
    tiles.append(img)
    t += every
cols = 6
while len(tiles) % cols: tiles.append(np.zeros((th, tw, 3), np.uint8))
rows = [np.hstack(tiles[i:i + cols]) for i in range(0, len(tiles), cols)]
out = take_dir / f'review_{rig}.jpg'
cv2.imwrite(str(out), np.vstack(rows), [cv2.IMWRITE_JPEG_QUALITY, 80])
print(out, len(tiles), 'tiles')
