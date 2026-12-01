"""End card built from the game's own title screen: the menu buttons are painted out, the real
CRAZY / ELEVATORS logo stamps in (like the game's intro), and a one-line tagline in the logo's style drops under it.

usage: endcard.py <menu_frame.png> <out.mp4> [seconds] [tagline] [sub]
"""
import sys, math, subprocess, shutil, pathlib
import numpy as np, cv2
sys.path.insert(0, str(pathlib.Path(__file__).parent))
from titles import render_title

src, out = sys.argv[1], sys.argv[2]
secs = float(sys.argv[3]) if len(sys.argv) > 3 else 5.0
tagline = sys.argv[4] if len(sys.argv) > 4 else 'LOCAL 1V1 ELEVATOR CHAOS'
sub = sys.argv[5] if len(sys.argv) > 5 else ''
FPS = 60
menu = cv2.imread(src)
H, W = menu.shape[:2]

# clean wall: the band between the logo and the buttons, tiled down over the buttons
plate = menu.copy()
band = menu[462:506, 200:1036]
y = 506
while y < 905:
    hgt = min(band.shape[0], 905 - y)
    plate[y:y + hgt, 200:1036] = band[:hgt]
    y += hgt
# logo sprites, lifted off the wall (anything brighter / more saturated than the purple wall)
wall = np.median(menu[462:506, 200:1060].reshape(-1, 3), axis=0)
def sprite(y0, y1, x0=215, x1=900):
    crop = menu[y0:y1, x0:x1].astype(np.float32)
    diff = np.abs(crop - wall).sum(axis=2)
    alpha = np.clip((diff - 25) / 40, 0, 1)
    alpha = cv2.GaussianBlur(alpha, (3, 3), 0)
    return crop, alpha, (x0, y0)
crazy = sprite(175, 335)
elev = sprite(335, 462)
# the wall behind the logo
y = 175
while y < 462:
    hgt = min(band.shape[0], 462 - y)
    plate[y:y + hgt, 200:1012] = band[:hgt, :812]
    y += hgt

tag = render_title(dict(text=tagline, sub=sub or None, style='logo', depth='coral', size=52))

def blit(frame, rgb, alpha, origin, k=1.0, centre=None, a=1.0, dy=0.0):
    h, w = alpha.shape
    cx, cy = centre if centre else (origin[0] + w / 2, origin[1] + h / 2)
    m = np.float32([[k, 0, cx - k * w / 2], [0, k, cy - k * h / 2 + dy]])
    warped = cv2.warpAffine(rgb, m, (W, H))
    wa = cv2.warpAffine(alpha, m, (W, H))[..., None] * a
    return frame * (1 - wa) + warped * wa

def ease_slam(t, dur=.16):
    if t <= 0: return None
    if t < dur: return 1.8 - .86 * (t / dur)
    if t < dur + .1: return .94 + .06 * ((t - dur) / .1)
    return 1.0

ff = shutil.which('ffmpeg') or 'ffmpeg'
enc = subprocess.Popen([ff, '-hide_banner', '-loglevel', 'error', '-y', '-f', 'rawvideo', '-pix_fmt', 'bgr24',
                        '-s', f'{W}x{H}', '-r', str(FPS), '-i', '-', '-c:v', 'libx264', '-crf', '12', '-preset', 'slow',
                        '-pix_fmt', 'yuv420p', out], stdin=subprocess.PIPE)
n = int(secs * FPS)
tag_rgb = tag[..., 2::-1].astype(np.float32)
tag_a = tag[..., 3].astype(np.float32) / 255
for i in range(n):
    t = i / FPS
    f = plate.astype(np.float32)
    shake = 0
    k1 = ease_slam(t - .10)
    if k1:
        f = blit(f, *crazy, k=k1)
        if t - .10 < .3: shake = 9 * math.exp(-(t - .26) / .08) if t > .26 else 0
    k2 = ease_slam(t - .45)
    if k2:
        f = blit(f, *elev, k=k2)
        if .61 < t < .9: shake = max(shake, 7 * math.exp(-(t - .61) / .08))
    if t > 1.0:
        u = min(1, (t - 1.0) / .3)
        drop = (1 - (1 - u) ** 3)
        f = blit(f, tag_rgb, tag_a, (0, 0), k=1.0, centre=(548, 545), a=u, dy=-60 * (1 - drop))
    if shake:
        m = np.float32([[1, 0, shake * math.sin(t * 90)], [0, 1, shake * math.cos(t * 77)]])
        f = cv2.warpAffine(f, m, (W, H), borderMode=cv2.BORDER_REFLECT)
    fade = min(1, t / .12)
    f = f * fade
    enc.stdin.write(np.clip(f, 0, 255).astype(np.uint8).tobytes())
enc.stdin.close(); enc.wait()
print(out)
