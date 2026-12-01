"""Alternative elevator-crash sounds to choose from (48 kHz stereo WAVs in sfx_design/options/<name>/).

Each option has big.wav (the crash on the drop), small.wav (every other collision) and riser.wav
(the lead-in that ends on the hit). All bigs are matched in loudness so they compare fairly.

  cartoon   hollow metal BONK, low thump and a springy boing tail
  metal     heavy car-crash crunch with falling metal debris
  cinema    deep trailer boom with a reverse swell and a long hall tail
  elevator  steel-shaft clang, snapping cable twang and a falling broken ding
  arcade    tight bit-crushed fighting-game punch
"""
import pathlib
import numpy as np, soundfile as sf, pyloudnorm as pyln
from scipy.signal import butter, sosfilt, fftconvolve

SR = 48000
ROOT = pathlib.Path(__file__).resolve().parents[1] / 'sfx_design'
OUT = ROOT / 'options'
rng = np.random.default_rng(11)


def T(sec):
    return np.arange(int(sec * SR)) / SR


def env(t, attack, decay):
    return np.clip(t / max(attack, 1e-4), 0, 1) * np.exp(-t * decay)


def sweep(t, f0, f1, rate, shape=np.sin):
    f = f1 + (f0 - f1) * np.exp(-t * rate)
    return shape(2 * np.pi * np.cumsum(f) / SR)


def square(x):
    return np.tanh(np.sin(x) * 6)


def filt(x, kind, f, order=2):
    return sosfilt(butter(order, f, btype=kind, fs=SR, output='sos'), x, axis=0)


def noise(n, ch=2):
    return rng.standard_normal((n, ch)) if ch > 1 else rng.standard_normal(n)


def mono(x):
    return np.repeat(x[:, None], 2, axis=1)


def delay(x, sec):
    d = int(sec * SR)
    return np.concatenate([np.zeros((d,) + x.shape[1:]), x])[:len(x)]


def reverb(x, seconds, wet, bright=6000):
    n = int(seconds * SR)
    t = np.arange(n) / SR
    ir = filt(noise(n), 'low', bright) * np.exp(-t * 6.9 / seconds)[:, None]
    ir /= np.sqrt((ir ** 2).sum(axis=0))
    tail = np.stack([fftconvolve(x[:, c], ir[:, c])[:len(x)] for c in range(2)], axis=1)
    return x + wet * tail


def pad(x, sec):
    return np.concatenate([x, np.zeros((int(sec * SR), 2))])


def finish(x, drive=1.3):
    x = np.tanh(x * drive) / np.tanh(drive)
    fade = int(.03 * SR)
    x[-fade:] *= np.linspace(1, 0, fade)[:, None]
    return x / np.abs(x).max() * 10 ** (-1 / 20)


def stereo_partials(t, partials, detune, level, size=1.0):
    out = np.zeros((len(t), 2))
    for ch, sgn in ((0, -1), (1, 1)):
        out[:, ch] = sum(a * np.sin(2 * np.pi * (f + sgn * detune * (k + 1)) * t + k) * np.exp(-t / (d * size))
                         for k, (f, a, d) in enumerate(partials))
    return out * level * np.clip(t / .0015, 0, 1)[:, None]


# ---------- the options ----------

def cartoon(big):
    t = T(1.4 if big else .7)
    thump = mono(sweep(t, 160, 45, 24) * env(t, .001, 11 if big else 16)) * 1.1
    pitch = 1.0 if big else 1.25
    f = 260 * pitch + (640 - 260) * pitch * np.exp(-t * 18)
    ph = 2 * np.pi * np.cumsum(f) / SR
    pot = (np.sin(ph) + .5 * np.sin(2 * ph + .3) + .32 * np.sin(3.01 * ph) + .2 * np.sin(4.2 * ph)) * env(t, .001, 6 if big else 10)
    bonk = mono(pot) * .55
    tb = np.clip(t - .05, 0, None)
    wob = 1 + .35 * np.exp(-tb * 5) * np.sin(2 * np.pi * 13 * tb)
    boing = mono(np.sin(2 * np.pi * np.cumsum(150 * pitch * wob) / SR) * env(tb, .01, 3.2 if big else 6) * (t > .05)) * .45
    click = filt(noise(len(t)), 'band', [2000, 9000]) * env(t, .0003, 160)[:, None] * .7
    x = thump + bonk + boing + click
    return finish(reverb(x, .35, .25))


def metal(big):
    t = T(1.6 if big else .75)
    n = len(t)
    thud = mono(sweep(t, 115, 40, 17) * env(t, .002, 5.5 if big else 10)) * 1.2
    crunch = filt(noise(n), 'low', 3200) * env(t, .001, 9 if big else 15)[:, None] * .7
    body = filt(noise(n), 'band', [250, 1300]) * env(t, .002, 5 if big else 10)[:, None] * .6
    grind = filt(noise(n), 'band', [900, 2600]) * (env(t, .01, 7) * (.6 + .4 * np.sin(2 * np.pi * 37 * t)))[:, None] * .35
    clatter = np.zeros((n, 2))
    hits = 16 if big else 6
    for i in range(hits):  # bolts and panels falling after the hit
        at = .02 + rng.exponential(.18 if big else .08)
        if at > t[-1] - .1:
            continue
        tt = np.clip(t - at, 0, None)
        partials = [(rng.uniform(1400, 6500), rng.uniform(.4, 1), rng.uniform(.02, .07)) for _ in range(3)]
        ping = sum(a * np.sin(2 * np.pi * f * tt) * np.exp(-tt / d) for f, a, d in partials) * (t >= at)
        pan = rng.uniform(-.8, .8)
        lvl = .28 * np.exp(-at * 3)
        clatter[:, 0] += ping * lvl * (1 - pan) / 2
        clatter[:, 1] += ping * lvl * (1 + pan) / 2
    clang = stereo_partials(t, [(287, 1, .5), (691, .7, .35), (1103, .5, .25), (1693, .35, .18)], 1.6, .3, 1 if big else .5)
    x = thud + crunch + body + grind + clatter * 2.2 + clang
    return finish(reverb(x, .5, .2), 1.6)


def cinema(big):
    t = T(3.0 if big else .9)
    n = len(t)
    sub = mono(sweep(t, 72, 28, 3.5) * env(t, .003, 1.4 if big else 6)) * 1.1
    tom = mono(sweep(t, 190, 68, 13) * env(t, .001, 8 if big else 13)) * 1.0
    burst = filt(noise(n), 'band', [180, 5000]) * env(t, .0005, 26)[:, None] * .8
    low_noise = filt(noise(n), 'low', 400) * env(t, .002, 3 if big else 9)[:, None] * .5
    x = sub + tom + burst + low_noise
    return finish(reverb(x, 2.6 if big else .8, .55 if big else .3, bright=3500), 1.5)


def elevator(big):
    t = T(2.2 if big else .8)
    n = len(t)
    thud = mono(sweep(t, 120, 42, 18) * env(t, .001, 7 if big else 12)) * 1.1
    crunch = filt(noise(n), 'low', 2400) * env(t, .001, 14)[:, None] * .45
    bell = [(r * 196, a, d) for r, a, d in [(.56, .9, 1.1), (.92, .7, .9), (1.19, .65, .8), (1.71, .5, .6),
                                             (2.0, .45, .55), (2.74, .35, .4), (3.0, .3, .35), (3.76, .22, .25)]]
    clang = stereo_partials(t, bell, 1.1, .38, 1 if big else .4)
    # snapping cable: a plucked low string that sags in pitch
    m = int(.9 * SR)
    period = SR / 62
    buf = rng.uniform(-1, 1, int(period) + 2)
    twang = np.zeros(m)
    pos = 0.0
    for i in range(m):
        k = int(pos) % len(buf)
        twang[i] = buf[k]
        buf[k] = .5 * (buf[k] + buf[(k + 1) % len(buf)]) * .998
        pos += 1 - .25 * i / m
    twang = filt(twang, 'low', 1800) * np.exp(-np.arange(m) / SR * 3)
    tw = np.zeros(n)
    tw[int(.02 * SR):int(.02 * SR) + min(m, n - int(.02 * SR))] = twang[:n - int(.02 * SR)]
    # the floor-arrival ding, breaking and sliding down
    td = np.clip(t - .06, 0, None)
    f = 1318 * (1 - .22 * (1 - np.exp(-td * 2.2)))
    ding = (np.sin(2 * np.pi * np.cumsum(f) / SR) + .4 * np.sin(2 * np.pi * np.cumsum(f * 2.76) / SR)) * env(td, .002, 2.6) * (t > .06)
    x = thud + crunch + clang + mono(tw) * (.5 if big else .25) + mono(ding) * (.22 if big else .12)
    return finish(reverb(x, 1.2 if big else .5, .3))


def arcade(big):
    t = T(.9 if big else .45)
    n = len(t)
    kick = mono(sweep(t, 170, 48, 30) * env(t, .001, 10 if big else 16)) * 1.2
    sq = sweep(t, 460, 70, 16, shape=square) * env(t, .001, 9 if big else 15) * .5
    nz = rng.standard_normal(n) * env(t, .0005, 15 if big else 24) * .8
    crushed = sq + nz
    hold = 5
    crushed = np.repeat(crushed[::hold], hold)[:n]
    crushed = np.round(crushed * 8) / 8
    crushed = filt(crushed, 'low', 7000)
    snap = filt(noise(n), 'high', 3000) * env(t, .0002, 90)[:, None] * .6
    x = kick + mono(crushed) + snap
    return finish(delay(x, 0) + .25 * delay(x, .075) * np.array([1, .3]) + .25 * delay(x, .11) * np.array([.3, 1]), 1.8)


def swell(seconds=.7):
    """Reverse-reverb swell that ends on the hit (for the cinema option)."""
    t = T(seconds)
    n = len(t)
    src = filt(noise(n), 'band', [200, 6000]) * env(t, .001, 30)[:, None]
    tail = reverb(src, seconds, 1.0, bright=5000)[::-1]
    tail *= ((t / seconds) ** 1.5)[:, None]
    return tail / np.abs(tail).max() * 10 ** (-6 / 20)


OPTIONS = {'cartoon': cartoon, 'metal': metal, 'cinema': cinema, 'elevator': elevator, 'arcade': arcade}

if __name__ == '__main__':
    meter = pyln.Meter(SR)
    ref, _ = sf.read(ROOT / 'impact_big.wav')
    ref_l = meter.integrated_loudness(pad(ref[:int(.8 * SR)], 0))
    ref_s, _ = sf.read(ROOT / 'impact_small.wav')
    ref_sl = meter.integrated_loudness(pad(ref_s, .1))
    riser, _ = sf.read(ROOT / 'impact_riser.wav')
    for name, fn in OPTIONS.items():
        d = OUT / name
        d.mkdir(parents=True, exist_ok=True)
        for kind, target in (('big', ref_l), ('small', ref_sl)):
            x = fn(kind == 'big')
            head = x[:int(.8 * SR)] if kind == 'big' else pad(x, .1)
            g = 10 ** ((target - meter.integrated_loudness(head)) / 20)
            x = x * min(g, 10 ** (-1 / 20) / np.abs(x).max())
            sf.write(d / f'{kind}.wav', x, SR, subtype='PCM_24')
        sf.write(d / 'riser.wav', swell() if name == 'cinema' else riser, SR, subtype='PCM_24')
    print('wrote', ', '.join(OPTIONS))
