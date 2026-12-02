"""Fits a constant-tempo beat grid to each section of the main theme from its drum onsets.
Writes beats.json: {"sections": {...}, "beats": [...]} used by the EDL to place cuts."""
import json, pathlib, numpy as np, librosa, scipy.signal as ss
ROOT = pathlib.Path(__file__).resolve().parents[1]
f = str(pathlib.Path(__file__).resolve().parents[2] / "Assets/Audio/Crazy Elevator Main Theme V2.wav")
y, sr = librosa.load(f, sr=44100, mono=True)
hop = 128
def onsets(lo, hi, delta):
    sos = ss.butter(4, [lo, hi], btype='band', fs=sr, output='sos')
    env = librosa.onset.onset_strength(y=ss.sosfilt(sos, y), sr=sr, hop_length=hop, n_mels=32, fmax=min(hi * 2, sr / 2))
    env = env / env.max()
    pk = librosa.util.peak_pick(env, pre_max=20, post_max=20, pre_avg=60, post_avg=60, delta=delta, wait=40)
    return pk * hop / sr, env[pk]
hi_t, hi_v = onsets(1500, 6000, .08)
lo_t, lo_v = onsets(35, 130, .08)
all_t = np.concatenate([hi_t, lo_t]); all_v = np.concatenate([hi_v, lo_v])

def fit(anchor, t0, t1, direction=1):
    best = None
    for p in np.arange(.505, .530, .00005):
        k = np.arange(0, int((t1 - t0) / p) + 2) if direction > 0 else -np.arange(0, int((anchor - t0) / p) + 2)
        grid = anchor + k * p
        grid = grid[(grid >= t0 - 1e-6) & (grid <= t1 + 1e-6)]
        d = np.abs(all_t[None, :] - grid[:, None])
        score = (np.exp(-(d / .012) ** 2) * all_v[None, :]).max(axis=1).sum()
        if best is None or score > best[0]:
            best = (score, p, grid)
    return best

sections = {}
# intro: anchored on the drum entrance, counted backwards
for name, anchor, t0, t1, direction in [('intro', 16.567, .2, 16.567, -1), ('A', 16.567, 16.567, 38.9, 1),
                                         ('B', 44.150, 44.150, 66.9, 1)]:
    score, p, grid = fit(anchor, t0, t1, direction)
    grid = np.sort(grid)
    sections[name] = {'anchor': anchor, 'period': round(float(p), 5), 'bpm': round(60 / p, 2),
                      'beats': [round(float(g), 4) for g in grid]}
    print(name, 'period %.5f bpm %.2f score %.1f beats %d' % (p, 60 / p, score, len(grid)))
# breakdown and outro: use the strongest onsets
for name, t0, t1 in [('breakdown', 38.0, 44.15), ('outro', 66.0, 71.8)]:
    sel = (all_t >= t0) & (all_t < t1)
    order = np.argsort(-all_v[sel])
    print(name, 'strong onsets', sorted(np.round(all_t[sel][order[:12]], 3).tolist()))
    sections[name] = {'onsets': sorted(np.round(all_t[sel][order[:16]], 4).tolist())}
beats = sorted(set(sections['intro']['beats'] + sections['A']['beats'] + sections['B']['beats']))
json.dump({'sections': sections, 'beats': beats}, open(ROOT / 'beats.json', 'w'), indent=1)
print('A last beats', sections['A']['beats'][-6:], 'B first', sections['B']['beats'][:4], 'B last', sections['B']['beats'][-6:])
