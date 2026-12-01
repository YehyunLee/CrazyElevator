"""Beat grid for the main theme: tracked beats snapped to the nearest drum onset.
Writes beats.json next to the EDLs. The EDL reads it to place cuts on the music."""
import json, pathlib, numpy as np, librosa
ROOT = pathlib.Path(__file__).resolve().parents[1]
f = str(pathlib.Path(__file__).resolve().parents[2] / "Assets/Audio/Crazy Elevator Main Theme V2.wav")
y, sr = librosa.load(f, sr=44100, mono=True)
hop = 256
oenv = librosa.onset.onset_strength(y=y, sr=sr, hop_length=hop)
tempo, beats = librosa.beat.beat_track(onset_envelope=oenv, sr=sr, hop_length=hop, tightness=300, start_bpm=116)
bt = librosa.frames_to_time(beats, sr=sr, hop_length=hop)
yp = librosa.effects.percussive(y, margin=3.0)
penv = librosa.onset.onset_strength(y=yp, sr=sr, hop_length=hop)
on = librosa.onset.onset_detect(onset_envelope=penv, sr=sr, hop_length=hop, units='time', backtrack=False)
snapped = []
for b in bt:
    near = on[np.abs(on - b) < .05]
    snapped.append(float(near[np.argmin(np.abs(near - b))]) if len(near) else float(b))
snapped = np.array(snapped)
def idx(t): return int(np.argmin(np.abs(snapped - t)))
anchors = {'drums': idx(16.567), 'breakdown': idx(38.452), 'drop': idx(44.153), 'outro': idx(66.49)}
json.dump({'beats': snapped.round(4).tolist(), 'anchors': anchors, 'tempo': float(np.atleast_1d(tempo)[0])},
          open(ROOT / 'beats.json', 'w'), indent=1)
print('tempo', tempo, 'beats', len(snapped), 'anchors', {k: (v, round(snapped[v], 3)) for k, v in anchors.items()})
d = np.diff(snapped)
print('intervals: mean %.4f min %.4f max %.4f' % (d.mean(), d.min(), d.max()))
odd = [(round(snapped[i], 2), round(d[i], 3)) for i in range(len(d)) if abs(d[i] - np.median(d)) > .04]
print('irregular', odd)
