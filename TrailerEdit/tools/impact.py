"""Designed elevator-crash sounds for the trailer (48 kHz stereo WAVs in sfx_design/).

  impact_big.wav    sub boom + punch + transient + metal clang + debris crunch (the drop crash)
  impact_small.wav  the same recipe, tighter (every other collision in the trailer)
  impact_riser.wav  0.5 s filtered-noise whoosh that ends exactly on the hit
The game's own "Collision Layer" cue is still layered on top in the mix.
"""
import pathlib
import numpy as np, soundfile as sf
from scipy.signal import butter, sosfilt

SR = 48000
OUT = pathlib.Path(__file__).resolve().parents[1] / 'sfx_design'
OUT.mkdir(exist_ok=True)
rng = np.random.default_rng(7)


def env(n, attack, decay):
    t = np.arange(n) / SR
    a = np.clip(t / max(attack, 1e-4), 0, 1)
    return a * np.exp(-t * decay)


def sweep(n, f0, f1, rate):
    t = np.arange(n) / SR
    f = f1 + (f0 - f1) * np.exp(-t * rate)
    return np.sin(2 * np.pi * np.cumsum(f) / SR)


def band(x, lo, hi):
    return sosfilt(butter(2, [lo, hi], btype='band', fs=SR, output='sos'), x)


def low(x, hi):
    return sosfilt(butter(2, hi, btype='low', fs=SR, output='sos'), x)


def impact(seconds, sub_decay, clang_level, crunch_decay, size):
    n = int(seconds * SR)
    t = np.arange(n) / SR
    sub = sweep(n, 95, 36, 16) * env(n, .002, sub_decay) * 1.0
    punch = sweep(n, 210, 62, 30) * env(n, .001, 11) * 1.35
    click = band(rng.standard_normal(n), 1800, 9000) * env(n, .0003, 140) * 1.3
    out = np.zeros((n, 2))
    for ch, detune in ((0, -1.3), (1, 1.3)):
        crunch = low(rng.standard_normal(n), 2600) * env(n, .001, crunch_decay) * .55
        grains = (rng.random(n) < 900 / SR) * rng.standard_normal(n) * 2.2
        debris = band(grains, 900, 7000) * np.exp(-t * crunch_decay * .7) * .5
        partials = [(311, 1.0, 1.4), (743, .7, 1.1), (1187, .55, .9), (1663, .42, .65), (2477, .3, .45), (3301, .22, .3)]
        clang = sum(a * np.sin(2 * np.pi * (f + detune * (k + 1)) * t + k) * np.exp(-t / (d * size))
                    for k, (f, a, d) in enumerate(partials)) * env(n, .0015, 0) * clang_level
        out[:, ch] = sub + punch + click + crunch + debris + clang
    out = np.tanh(out * 1.4) / np.tanh(1.4)
    return out / np.abs(out).max() * 10 ** (-1 / 20)


def riser(seconds):
    n = int(seconds * SR)
    t = np.arange(n) / SR
    u = t / seconds
    noise = rng.standard_normal((n, 2))
    out = np.zeros((n, 2))
    blocks = 24
    for b in range(blocks):  # sweep a band-pass up as the whoosh builds
        a, z = b * n // blocks, (b + 1) * n // blocks
        centre = 300 * (14 ** ((b + .5) / blocks))
        for ch in range(2):
            out[a:z, ch] = band(noise[:, ch], centre * .6, min(centre * 1.6, 20000))[a:z]
    out *= (u ** 2.2)[:, None]
    return out / np.abs(out).max() * 10 ** (-6 / 20)


sf.write(OUT / 'impact_big.wav', impact(1.6, 4.2, .32, 7, 1.0), SR, subtype='PCM_24')
sf.write(OUT / 'impact_small.wav', impact(.75, 9, .22, 13, .55), SR, subtype='PCM_24')
sf.write(OUT / 'impact_riser.wav', riser(.5), SR, subtype='PCM_24')
print('wrote', sorted(p.name for p in OUT.glob('*.wav')))
