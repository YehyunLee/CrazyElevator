"""Storyboard of a cut list: first / middle / last source frame of every shot.
usage: board.py <edl.py> <out.jpg> [shot_from shot_to]"""
import sys, pathlib, importlib.util, cv2, numpy as np
sys.path.insert(0, str(pathlib.Path(__file__).parent))
from render import take_info, CAPTURES
spec = importlib.util.spec_from_file_location('edl', sys.argv[1]); edl = importlib.util.module_from_spec(spec); spec.loader.exec_module(edl)
shots = edl.SHOTS
s0 = int(sys.argv[3]) if len(sys.argv) > 3 else 0
s1 = int(sys.argv[4]) if len(sys.argv) > 4 else len(shots)
tw, th = 320, 180
caps = {}
def frame(take, rig, f):
    d, first, fps = take_info(take)
    key = (take, rig)
    if key not in caps:
        caps[key] = cv2.VideoCapture(str(d / f'{take}_{rig}.mp4'))
    cap = caps[key]
    cap.set(cv2.CAP_PROP_POS_FRAMES, max(0, f - first))
    ok, img = cap.read()
    return cv2.resize(img, (tw, th), interpolation=cv2.INTER_AREA) if ok else np.zeros((th, tw, 3), np.uint8)
rows = []
for i in range(s0, s1):
    s = shots[i]
    t1 = shots[i + 1]['t'] if i + 1 < len(shots) else edl.END
    dur = t1 - s['t']
    n = dur * 60 * s.get('speed', 1.0)
    tiles = []
    for u in (0, .5, 1):
        if s.get('grid'):
            sub = [frame(tk, rg, int(f + u * (n - 1))) for tk, rg, f in s['grid']]
            img = cv2.resize(np.vstack([np.hstack(sub[:2]), np.hstack(sub[2:])]), (tw, th))
        else:
            img = frame(s['take'], s['rig'], int(s['src'] + u * (n - 1)))
        tiles.append(img)
    label = np.zeros((th, 260, 3), np.uint8)
    lines = [f"#{i}  t={s['t']:.2f}  {dur:.2f}s", f"{s.get('take', 'grid')}", f"{s.get('rig', '')}",
             f"src {s.get('src', 0) / 60:.2f}s  x{s.get('speed', 1.0)}", ' '.join(s.get('fx', [])),
             f"in {s.get('in', '')} out {s.get('out', '')}", s.get('note', '')[:30]]
    for k, line in enumerate(lines):
        cv2.putText(label, line, (8, 22 + k * 23), cv2.FONT_HERSHEY_SIMPLEX, .5, (255, 255, 255), 1, cv2.LINE_AA)
    rows.append(np.hstack([label] + tiles))
cv2.imwrite(sys.argv[2], np.vstack(rows), [cv2.IMWRITE_JPEG_QUALITY, 80])
print(sys.argv[2], len(rows), 'shots')
