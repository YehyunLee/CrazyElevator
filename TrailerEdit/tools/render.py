"""Cuts the trailer from captured takes.

The cut list (an EDL module) gives shots on the music timeline. Each shot names a
take, a camera rig and a source frame. Effects that cross a cut (whip pans, zoom
transitions, flashes) are split into the tail of one shot and the head of the
next, so shots render one after another without overlap.

usage: render.py <edl.py> <out.mp4> [--preview] [--from S --to S] [--no-audio]
"""
import argparse, csv, importlib.util, math, pathlib, shutil, subprocess, sys
import numpy as np, cv2

ROOT = pathlib.Path(__file__).resolve().parents[1]
CAPTURES = ROOT / 'captures'
FFMPEG = shutil.which('ffmpeg') or 'ffmpeg'
FPS = 60


def load_edl(path):
    spec = importlib.util.spec_from_file_location('edl', path)
    mod = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(mod)
    return mod


def take_info(take):
    d = CAPTURES / take
    info = {}
    for line in (d / f'{take}_done.txt').read_text().splitlines():
        if ' ' in line:
            k, v = line.split(' ', 1)
            info[k] = v
    return d, int(info.get('firstEncodedFrame', 0)), int(info['fps'])


class Source:
    """Sequential reader of one rig video starting at a source frame."""

    def __init__(self, take, rig, frame, w, h):
        d, first, fps = take_info(take)
        self.path = d / f'{take}_{rig}.mp4'
        self.fps = fps
        local = frame - first
        if local < 0:
            raise ValueError(f'{take}/{rig}: frame {frame} is before the recorded window ({first})')
        self.w, self.h = w, h
        t = max(0.0, (local - .5) / fps)  # half a frame early: the first frame out is exactly `local`
        vf = f'scale={w}:{h}:flags=lanczos' if (w, h) != (1920, 1080) else 'null'
        self.proc = subprocess.Popen([FFMPEG, '-hide_banner', '-loglevel', 'error', '-ss', f'{t:.6f}',
                                      '-i', str(self.path), '-vf', vf, '-f', 'rawvideo', '-pix_fmt', 'bgr24', '-'],
                                     stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, bufsize=w * h * 3 * 4)
        self.pos = -1
        self.frame = None

    def get(self, index):
        """Frame `index` relative to the start frame (non-decreasing)."""
        while self.pos < index:
            raw = self.proc.stdout.read(self.w * self.h * 3)
            if len(raw) < self.w * self.h * 3:
                break  # past the end: hold the last frame
            self.frame = np.frombuffer(raw, np.uint8).reshape(self.h, self.w, 3)
            self.pos += 1
        if self.frame is None:
            raise RuntimeError(f'no frames from {self.path}')
        return self.frame

    def close(self):
        self.proc.stdout.close()
        self.proc.kill()
        self.proc.wait()


# ---------- image operations ----------
def zoom(img, k, cx=.5, cy=.5, dx=0., dy=0., rot=0.):
    if abs(k - 1) < 1e-4 and abs(dx) < .01 and abs(dy) < .01 and abs(rot) < 1e-3:
        return img
    h, w = img.shape[:2]
    m = cv2.getRotationMatrix2D((cx * w, cy * h), rot, k)
    m[0, 2] += dx
    m[1, 2] += dy
    return cv2.warpAffine(img, m, (w, h), flags=cv2.INTER_LINEAR, borderMode=cv2.BORDER_REFLECT)


def hblur(img, px):
    px = int(px)
    if px < 3:
        return img
    small = cv2.resize(img, (img.shape[1] // 2, img.shape[0] // 2), interpolation=cv2.INTER_AREA)
    k = max(3, px // 2) | 1
    small = cv2.blur(small, (k, 1))
    return cv2.resize(small, (img.shape[1], img.shape[0]), interpolation=cv2.INTER_LINEAR)


def vblur(img, px):
    px = int(px)
    if px < 3:
        return img
    small = cv2.resize(img, (img.shape[1] // 2, img.shape[0] // 2), interpolation=cv2.INTER_AREA)
    k = max(3, px // 2) | 1
    small = cv2.blur(small, (1, k))
    return cv2.resize(small, (img.shape[1], img.shape[0]), interpolation=cv2.INTER_LINEAR)


def radial_blur(img, amount, steps=6):
    if amount < .004:
        return img
    acc = img.astype(np.float32)
    for i in range(1, steps):
        acc += zoom(img, 1 + amount * i / steps).astype(np.float32)
    return (acc / steps).astype(np.uint8)


def mix(a, b, t):
    return cv2.addWeighted(a, 1 - t, b, t, 0)


def flash(img, a, color=(255, 255, 255)):
    if a <= .003:
        return img
    layer = np.empty_like(img)
    layer[:] = color
    return mix(img, layer, min(1., a))


def rgb_split(img, px):
    px = int(round(px))
    if px < 1:
        return img
    out = img.copy()
    out[:, px:, 2] = img[:, :-px, 2]   # red right
    out[:, :-px, 0] = img[:, px:, 0]   # blue left
    return out


class Grade:
    """Gentle contrast and saturation lift plus a soft vignette."""

    def __init__(self, w, h, contrast=.10, saturation=1.10, vignette=.16):
        x = np.arange(256) / 255.
        curve = x + contrast * (x - .5) * (1 - abs(2 * x - 1))  # soft S around mid grey
        self.lut = np.clip(curve * 255 + .5, 0, 255).astype(np.uint8)
        self.sat = saturation
        yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
        r = np.sqrt(((xx - w / 2) / (w / 2)) ** 2 + ((yy - h / 2) / (h / 2)) ** 2) / math.sqrt(2)
        self.vig = (1 - vignette * np.clip(r - .35, 0, 1) ** 1.6 / .65 ** 1.6)[..., None].astype(np.float32)

    def __call__(self, img):
        img = cv2.LUT(img, self.lut)
        if abs(self.sat - 1) > .01:
            hsv = cv2.cvtColor(img, cv2.COLOR_BGR2HSV).astype(np.float32)
            hsv[..., 1] = np.clip(hsv[..., 1] * self.sat, 0, 255)
            img = cv2.cvtColor(hsv.astype(np.uint8), cv2.COLOR_HSV2BGR)
        return (img.astype(np.float32) * self.vig).astype(np.uint8)


def ease_out(t):
    t = min(1., max(0., t))
    return 1 - (1 - t) ** 3


def ease_in(t):
    t = min(1., max(0., t))
    return t ** 3


GRID_BG = (46, 29, 27)  # deep navy (BGR), close to the game's shaft background


def grid_frame(tiles, w, h, ts, pop):
    """2x2 split with a thin gutter; with pop > 0 each panel springs in one after another."""
    gap = max(4, w // 240)
    canvas = np.empty((h, w, 3), np.uint8)
    canvas[:] = GRID_BG
    tw, th = (w - 3 * gap) // 2, (h - 3 * gap) // 2
    for k, tile in enumerate(tiles):
        x = gap + (k % 2) * (tw + gap)
        y = gap + (k // 2) * (th + gap)
        appear = k * pop
        if pop and ts < appear:
            continue
        u = 1.0 if not pop else min(1., (ts - appear) / .14)
        s = .82 + .18 * (1 - (1 - u) ** 3) + .03 * math.sin(min(1., u) * math.pi)
        cw, ch = max(2, int(tw * s)), max(2, int(th * s))
        small = cv2.resize(tile, (cw, ch), interpolation=cv2.INTER_AREA)
        ox, oy = x + (tw - cw) // 2, y + (th - ch) // 2
        x0, y0 = max(ox, 0), max(oy, 0)
        x1, y1 = min(ox + cw, w), min(oy + ch, h)
        canvas[y0:y1, x0:x1] = small[y0 - oy:y1 - oy, x0 - ox:x1 - ox]
    return canvas


# ---------- shot rendering ----------
def shot_frames(shot, nxt, prev, n, w, h, beats):
    """Yields n frames for one shot, with its head/tail transition effects."""
    sources = shot.get('grid') or [(shot['take'], shot['rig'], shot['src'])]
    readers = [Source(t, r, f, w // (2 if shot.get('grid') else 1), h // (2 if shot.get('grid') else 1))
               for (t, r, f) in sources]
    speed = shot.get('speed', 1.0)
    ramp = shot.get('ramp')  # list of (shot-relative seconds, speed) keys
    fx = set(shot.get('fx', []))
    head = shot.get('in', prev.get('out_to') if prev else None) or 'cut'
    tail = shot.get('out', 'cut')
    shake_at = shot.get('shake_at', 0.0 if 'shake' in fx else None)
    flash_at = shot.get('flash_at', 0.0 if 'flash' in fx else None)
    zoom_from, zoom_to = shot.get('zoom', (1.0, 1.0))
    centre = shot.get('centre', (.5, .5))
    t0 = shot['t']
    src_pos = 0.0
    rng = np.random.default_rng(int(t0 * 1000))
    shake_seed = rng.uniform(0, 100, 4)
    for k in range(n):
        ts = k / FPS
        # source position (supports a playback speed ramp)
        if ramp:
            sp = np.interp(ts, [a for a, _ in ramp], [b for _, b in ramp])
        else:
            sp = speed
        idx = int(round(src_pos)) if sp > 0 else int(round(src_pos))
        if shot.get('grid'):
            tiles = [r.get(idx) for r in readers]
            img = grid_frame(tiles, w, h, ts, shot.get('pop', 0.0))
        else:
            img = readers[0].get(idx)
        src_pos += sp
        # framing: slow push / pull across the shot, plus a beat punch
        u = k / max(1, n - 1)
        kz = zoom_from + (zoom_to - zoom_from) * (u * u * (3 - 2 * u))
        if 'punch' in fx:
            kz *= 1 + .10 * (1 - ease_out(k / 9))
        if 'beatpunch' in fx:
            tb = t0 + ts
            last = max([b for b in beats if b <= tb + 1e-6], default=-9)
            kz *= 1 + .035 * math.exp(-(tb - last) / .09)
        dx = dy = rot = 0.
        if shake_at is not None and ts >= shake_at:
            a = math.exp(-(ts - shake_at) / .16) * shot.get('shake_amp', 22)
            tt = (ts - shake_at) * 38
            dx += a * math.sin(tt * 1.7 + shake_seed[0]) * math.cos(tt * .63 + shake_seed[1])
            dy += a * .8 * math.sin(tt * 2.1 + shake_seed[2])
            rot += a * .045 * math.sin(tt * 1.3 + shake_seed[3])
        # head transition
        if head == 'whip_l' or head == 'whip_r':
            p = k / 7
            if p < 1:
                sgn = -1 if head == 'whip_l' else 1
                dx += sgn * -w * .35 * (1 - ease_out(p))
        if head == 'whip_u' or head == 'whip_d':
            p = k / 7
            if p < 1:
                sgn = -1 if head == 'whip_u' else 1
                dy += sgn * -h * .35 * (1 - ease_out(p))
        if head == 'zoom':
            p = k / 8
            if p < 1:
                kz *= 1 + .35 * (1 - ease_out(p))
        # tail transition
        frames_left = n - 1 - k
        if tail in ('whip_l', 'whip_r') and frames_left < 6:
            p = 1 - frames_left / 6
            sgn = -1 if tail == 'whip_l' else 1
            dx += sgn * w * .35 * ease_in(p)
        if tail in ('whip_u', 'whip_d') and frames_left < 6:
            p = 1 - frames_left / 6
            sgn = -1 if tail == 'whip_u' else 1
            dy += sgn * h * .35 * ease_in(p)
        if tail == 'zoom' and frames_left < 6:
            kz *= 1 + .45 * ease_in(1 - frames_left / 6)
        if shot.get('mask'):  # paint over source UI bits (e.g. "press Y to skip"), in source pixels
            img = img.copy()
            sx, sy = img.shape[1] / 1920, img.shape[0] / 1080
            for (x0, y0, x1, y1) in shot['mask']:
                img[int(y0 * sy):int(y1 * sy), int(x0 * sx):int(x1 * sx)] = 0
        img = zoom(img, kz, centre[0], centre[1], dx, dy, rot)
        # blur for whips and zooms
        if head in ('whip_l', 'whip_r') and k < 7:
            img = hblur(img, 160 * (1 - ease_out(k / 7)))
        if head in ('whip_u', 'whip_d') and k < 7:
            img = vblur(img, 160 * (1 - ease_out(k / 7)))
        if tail in ('whip_l', 'whip_r') and frames_left < 6:
            img = hblur(img, 160 * ease_in(1 - frames_left / 6))
        if tail in ('whip_u', 'whip_d') and frames_left < 6:
            img = vblur(img, 160 * ease_in(1 - frames_left / 6))
        if head == 'zoom' and k < 8:
            img = radial_blur(img, .06 * (1 - ease_out(k / 8)))
        if tail == 'zoom' and frames_left < 6:
            img = radial_blur(img, .07 * ease_in(1 - frames_left / 6))
        if shake_at is not None and 0 <= ts - shake_at < .25:
            img = rgb_split(img, 9 * (1 - (ts - shake_at) / .25))
        if flash_at is not None and ts >= flash_at:
            img = flash(img, .85 * math.exp(-(ts - flash_at) / .05))
        if head == 'flash':
            img = flash(img, .9 * math.exp(-ts / .06))
        if tail == 'flash' and frames_left < 4:
            img = flash(img, .9 * (1 - frames_left / 4))
        if head == 'black':
            img = flash(img, 1 - ease_out(k / shot.get('fade', 12)), (0, 0, 0))
        if tail == 'black':
            img = flash(img, 1 - ease_out(frames_left / shot.get('fade_out', 12)), (0, 0, 0))
        yield img
    for r in readers:
        r.close()


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('edl')
    ap.add_argument('out')
    ap.add_argument('--preview', action='store_true')
    ap.add_argument('--from', dest='t_from', type=float, default=None)
    ap.add_argument('--to', dest='t_to', type=float, default=None)
    ap.add_argument('--audio', default=None, help='finished mix (wav) to mux')
    ap.add_argument('--crf', type=int, default=15)
    args = ap.parse_args()
    edl = load_edl(args.edl)
    shots = edl.SHOTS
    end = edl.END
    beats = list(getattr(edl, 'BEATS', []))
    w, h = (960, 540) if args.preview else (1920, 1080)
    grade = Grade(w, h, **getattr(edl, 'GRADE', {}))
    from titles import Titles
    titles = Titles(getattr(edl, 'TITLES', []), w, h)
    t_from = args.t_from if args.t_from is not None else 0.0
    t_to = args.t_to if args.t_to is not None else end
    cmd = [FFMPEG, '-hide_banner', '-loglevel', 'error', '-y', '-f', 'rawvideo', '-pix_fmt', 'bgr24',
           '-s', f'{w}x{h}', '-r', str(FPS), '-i', '-']
    if args.audio:
        cmd += ['-ss', f'{t_from:.4f}', '-t', f'{t_to - t_from:.4f}', '-i', args.audio]
    cmd += ['-c:v', 'libx264', '-preset', 'medium' if args.preview else 'slow', '-crf', str(args.crf + (6 if args.preview else 0)),
            '-tune', 'animation', '-pix_fmt', 'yuv420p', '-r', str(FPS), '-g', '120']
    if args.audio:
        cmd += ['-c:a', 'aac', '-b:a', '320k', '-shortest']
    cmd += ['-movflags', '+faststart', args.out]
    enc = subprocess.Popen(cmd, stdin=subprocess.PIPE)
    written = 0
    total_frames = int(round(end * FPS))
    for i, shot in enumerate(shots):
        start = int(round(shot['t'] * FPS))
        stop = int(round(shots[i + 1]['t'] * FPS)) if i + 1 < len(shots) else total_frames
        if stop <= int(round(t_from * FPS)) or start >= int(round(t_to * FPS)):
            continue
        n = stop - start
        prev = shots[i - 1] if i > 0 else None
        nxt = shots[i + 1] if i + 1 < len(shots) else None
        for k, img in enumerate(shot_frames(shot, nxt, prev, n, w, h, beats)):
            f = start + k
            if f < t_from * FPS or f >= t_to * FPS:
                continue
            img = img if shot.get('nograde') else grade(img)
            enc.stdin.write(titles.apply(img if img.flags.writeable else img.copy(), f / FPS).tobytes())
            written += 1
        print(f"shot {i:02d} {shot['t']:6.2f}s {shot.get('take', 'grid')}/{shot.get('rig', '')} {n} frames", flush=True)
    enc.stdin.close()
    enc.wait()
    print('wrote', args.out, written, 'frames')


if __name__ == '__main__':
    main()
