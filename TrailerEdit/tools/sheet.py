"""Contact sheet of a rendered video: sheet.py <video> <every_seconds> <out.jpg> [cols] [t0] [t1]"""
import sys, cv2, numpy as np
path, every, out = sys.argv[1], float(sys.argv[2]), sys.argv[3]
cols = int(sys.argv[4]) if len(sys.argv) > 4 else 8
t0 = float(sys.argv[5]) if len(sys.argv) > 5 else 0
t1 = float(sys.argv[6]) if len(sys.argv) > 6 else 1e9
cap = cv2.VideoCapture(path)
fps = cap.get(cv2.CAP_PROP_FPS); n = int(cap.get(cv2.CAP_PROP_FRAME_COUNT))
tw, th = 288, 162
tiles = []
t = t0
while t < min(t1, n / fps):
    cap.set(cv2.CAP_PROP_POS_FRAMES, int(round(t * fps)))
    ok, img = cap.read()
    if not ok: break
    img = cv2.resize(img, (tw, th), interpolation=cv2.INTER_AREA)
    cv2.putText(img, f'{t:.2f}', (5, 15), cv2.FONT_HERSHEY_SIMPLEX, .45, (0, 0, 0), 3, cv2.LINE_AA)
    cv2.putText(img, f'{t:.2f}', (5, 15), cv2.FONT_HERSHEY_SIMPLEX, .45, (255, 255, 255), 1, cv2.LINE_AA)
    tiles.append(img); t += every
while len(tiles) % cols: tiles.append(np.zeros((th, tw, 3), np.uint8))
cv2.imwrite(out, np.vstack([np.hstack(tiles[i:i + cols]) for i in range(0, len(tiles), cols)]), [cv2.IMWRITE_JPEG_QUALITY, 80])
print(out, len(tiles))
