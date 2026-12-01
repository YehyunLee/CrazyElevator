"""Mixes the trailer soundtrack: the game's main theme plus the game's own sound
effects, placed where they happened in the captured takes.

usage: mix.py <edl.py> <out.wav> [--report]

Sound effects come from each take's <take>_sfx.csv (frame, clip, volume, file),
which the capture build writes as the game plays them. Every shot with sound
switched on contributes the effects that fired inside its source window.
"""
import argparse, csv, importlib.util, math, pathlib, sys
from collections import defaultdict
import numpy as np, soundfile as sf
from scipy.signal import resample_poly
import pyloudnorm as pyln

ROOT = pathlib.Path(__file__).resolve().parents[1]
CAPTURES = ROOT / 'captures'
GAME_AUDIO = ROOT.parent / 'Assets' / 'Audio'
SR = 48000
FPS = 60

# Level for each game clip in the trailer (0 drops it). Unlisted clips use DEFAULT_GAIN.
CLIP_GAIN = {
    'Elevator track collision': 1.25, 'Collision Layer': 1.1, 'Juice boing': .3,
    'Elevator arrival ding': .22, 'Juice pop': .8, 'gets point': .18,
    'Juice coin 1': .8, 'Juice coin 2': .8, 'Juice coin 3': .85, 'Juice coin 4': .9,
    'Juice coin 5': .9, 'Juice coin 6': .95, 'Juice coin 7': 1., 'Juice coin 8': 1.,
    'Juice boost': .7, 'Lane swish': .2, 'Elevator tone': 0., 'Rival Cheer 1': .7,
    'Rival Cheer 2': .7, 'Countdown 1': 0., 'Countdown 2': 0., 'Countdown 3': 0.,
    'Round Start': 0., 'Start stinger': 0., 'World selected chime': 0., 'Final Seconds': 0.,
    'Grumble 1': .55, 'Grumble 2': .6, 'Grumble 3': .7, 'Rage quit': 1.,
    'Juice ink splat': 1., 'Passenger kick whoosh': .8, 'Track turn': .3, 'Warp': .9,
    'Star bonk': 1., 'Bubble shot': .9, 'Juice splat': .9,
}
DEFAULT_GAIN = .75
# Clips that may only sound this often (seconds) so repeats do not machine-gun.
MIN_GAP = defaultdict(lambda: .05, {'Lane swish': .5, 'Juice boing': .25, 'Elevator arrival ding': .4,
                                    'gets point': .3, 'Grumble 1': .6, 'Grumble 2': .6, 'Grumble 3': .6})


def load_edl(path):
    spec = importlib.util.spec_from_file_location('edl', path)
    mod = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(mod)
    return mod


_cache = {}


def load_clip(path):
    path = pathlib.Path(path)
    if path not in _cache:
        data, sr = sf.read(str(path), dtype='float32', always_2d=True)
        if data.shape[1] == 1:
            data = np.repeat(data, 2, axis=1)
        data = data[:, :2]
        if sr != SR:
            g = math.gcd(sr, SR)
            data = resample_poly(data, SR // g, sr // g, axis=0).astype(np.float32)
        _cache[path] = data
    return _cache[path]


def find_game_clip(name):
    for ext in ('.wav', '.mp3'):
        for p in GAME_AUDIO.rglob(name + ext):
            return p
    return None


def add(bus, clip, t, gain, pan=0.):
    start = int(round(t * SR))
    if start >= len(bus) or gain <= 0:
        return
    if start < 0:
        clip = clip[-start:]
        start = 0
    end = min(len(bus), start + len(clip))
    l, r = math.cos((pan + 1) * math.pi / 4) * math.sqrt(2), math.sin((pan + 1) * math.pi / 4) * math.sqrt(2)
    bus[start:end, 0] += clip[:end - start, 0] * gain * l
    bus[start:end, 1] += clip[:end - start, 1] * gain * r


def limit(x, ceiling_db, lookahead=.0015, release=.06):
    """Look-ahead limiter on the 4x-oversampled peak so true peaks stay under the ceiling."""
    ceiling = 10 ** (ceiling_db / 20)
    over = np.abs(resample_poly(x, 4, 1, axis=0)).max(axis=1)
    peak = over.reshape(-1, 4).max(axis=1)[:len(x)] if len(over) >= 4 * len(x) else np.abs(x).max(axis=1)
    need = np.minimum(1.0, ceiling / np.maximum(peak, 1e-9))
    la = max(1, int(lookahead * SR))
    # gain must already be down `la` samples before each peak: running minimum over the window ahead
    from scipy.ndimage import minimum_filter1d, uniform_filter1d
    g = minimum_filter1d(need, size=2 * la + 1, origin=0)
    # smooth: short attack ramp, exponential release
    g = uniform_filter1d(g, size=la)
    g = np.minimum(g, need)
    a = np.exp(-1.0 / (release * SR))
    out = np.empty_like(g)
    cur = 1.0
    for i in range(len(g)):  # release only (attack already handled by the look-ahead window)
        cur = g[i] if g[i] < cur else g[i] + (cur - g[i]) * a
        out[i] = cur
    y = x * out[:, None]
    tp = np.abs(resample_poly(y, 4, 1, axis=0)).max()
    if tp > ceiling:
        y *= ceiling / tp
    return y.astype(np.float32)


def shot_window(shots, i, end):
    s = shots[i]
    t1 = shots[i + 1]['t'] if i + 1 < len(shots) else end
    return s['t'], t1


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('edl')
    ap.add_argument('out')
    ap.add_argument('--report', action='store_true')
    args = ap.parse_args()
    edl = load_edl(args.edl)
    shots, end = edl.SHOTS, edl.END
    n = int(math.ceil((end + 2) * SR))
    music = np.zeros((n, 2), np.float32)
    sfx = np.zeros((n, 2), np.float32)

    # --- music ---
    m = getattr(edl, 'MUSIC', {})
    track = load_clip(m.get('file', GAME_AUDIO / 'Crazy Elevator Main Theme V2.wav'))
    offset = m.get('offset', 0.0)          # where the track starts on the timeline
    trim = m.get('trim', 0.0)              # seconds cut from the start of the track
    body = track[int(trim * SR):]
    add(music, body, offset, m.get('gain', 1.0))
    for (t0, t1, g0, g1) in m.get('automation', []):   # linear gain ramps
        a, b = int(t0 * SR), int(t1 * SR)
        music[a:b] *= np.linspace(g0, g1, max(1, b - a))[:, None].astype(np.float32)
        if g1 == 0:
            music[b:] = 0

    # --- game sound effects from the shots ---
    last_time = {}
    placed = defaultdict(int)
    for i, shot in enumerate(shots):
        gain_shot = shot.get('sfx', 1.0)
        if not gain_shot or shot.get('grid'):
            continue
        t0, t1 = shot_window(shots, i, end)
        take = shot['take']
        rows = list(csv.DictReader(open(CAPTURES / take / f'{take}_sfx.csv')))
        speed = shot.get('speed', 1.0)
        src0 = shot['src']
        src1 = src0 + (t1 - t0) * FPS * speed
        mute = set(shot.get('mute', []))
        for r in rows:
            f = int(r['frame'])
            if not (src0 - 2 <= f < src1):
                continue
            name = r['clip']
            if name in mute:
                continue
            g = {**CLIP_GAIN, **getattr(edl, 'CLIP_GAIN', {})}.get(name, DEFAULT_GAIN) * gain_shot * float(r['volume']) / .65
            if g <= 0:
                continue
            t = t0 + (f - src0) / (FPS * speed)
            if t < t0 - .02 or t >= t1 + .3:
                continue
            if t - last_time.get(name, -9) < MIN_GAP[name]:
                continue
            path = CAPTURES / take / r['file'] if r['file'] else None
            swap = getattr(edl, 'CLIP_REPLACE', {}).get(name)
            if callable(swap):  # a sound chosen per take (e.g. per world)
                swap = swap(take)
            if swap:  # a designed sound in place of the game's clip
                path = ROOT / swap
            if path is None or not path.exists():
                path = find_game_clip(name)
                if path is None:
                    continue
            clip = load_clip(path)
            if np.abs(clip).max() < 1e-5:  # compressed clips can dump silent; use the asset
                alt = find_game_clip(name)
                if alt is None:
                    continue
                clip = load_clip(alt)
            add(sfx, clip, t, g, pan=shot.get('pan', 0.))
            last_time[name] = t
            placed[name] += 1

    # --- extra hits: (time, clip name or path, gain) ---
    for (t, name, g) in getattr(edl, 'EXTRA_SFX', []):
        p = pathlib.Path(name)
        if not p.is_absolute() and (ROOT / name).exists():
            p = ROOT / name
        if not p.exists():
            p = next(CAPTURES.rglob(f'sfx/{name.replace(" ", "_")}.wav'), None) or find_game_clip(name)
        if p is None:
            print('missing extra sfx', name, file=sys.stderr)
            continue
        add(sfx, load_clip(p), t, g)
        placed['extra:' + pathlib.Path(name).stem] += 1

    sfx *= getattr(edl, 'SFX_BUS', .55)
    # duck the music a little under loud effects
    env = np.abs(sfx).max(axis=1)
    win = int(.03 * SR)
    env = np.convolve(env, np.ones(win) / win, mode='same')
    duck = 1 - np.clip(env * 1.6, 0, .35)
    rel = int(.18 * SR)
    duck = np.minimum.accumulate(duck[::-1])[::-1] if False else duck
    # smooth release
    kernel = np.exp(-np.arange(rel) / (rel / 4))
    kernel /= kernel.sum()
    duck = 1 - np.convolve(1 - duck, kernel, mode='full')[:len(duck)]
    mixbus = music * duck[:, None] + sfx
    if args.report:
        mtr = pyln.Meter(SR)
        lm, ls = mtr.integrated_loudness(music[:int(end * SR)]), mtr.integrated_loudness(sfx[:int(end * SR)])
        print(f'music bus {lm:.1f} LUFS, sfx bus {ls:.1f} LUFS (sfx {ls - lm:+.1f} LU vs music)')
        sf.write(args.out.replace('.wav', '_sfx.wav'), sfx[:int(end * SR)], SR, subtype='PCM_24')

    # --- master: fades, loudness, true-peak ceiling ---
    mixbus = mixbus[:int(end * SR)]
    fade = int(getattr(edl, 'FADE_OUT', 0.0) * SR)
    if fade:
        mixbus[-fade:] *= np.linspace(1, 0, fade)[:, None]
    meter = pyln.Meter(SR)
    target = getattr(edl, 'LUFS', -14.0)
    ceiling_db = -3.0  # leaves room for AAC overshoot: the encoded file stays under -1 dBTP
    for _ in range(3):
        loud = meter.integrated_loudness(mixbus)
        mixbus *= 10 ** ((target - loud) / 20)
        mixbus = limit(mixbus, ceiling_db)
    sf.write(args.out, mixbus, SR, subtype='PCM_24')
    final = meter.integrated_loudness(mixbus)
    tp = 20 * math.log10(np.abs(resample_poly(mixbus, 4, 1, axis=0)).max() + 1e-12)
    print(f'wrote {args.out}: {len(mixbus) / SR:.2f}s, {final:.1f} LUFS, true peak {tp:.1f} dBTP')
    if args.report:
        for k, v in sorted(placed.items(), key=lambda kv: -kv[1]):
            print(f'  {v:4d}  {k}')


if __name__ == '__main__':
    main()
