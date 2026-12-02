"""Helpers for writing cut lists against the music.

Times on the trailer timeline are seconds. Source moments are seconds in a take
(the take's own clock: 0 = the round's countdown starts). `sync` pins a source
moment (e.g. an impact) to a timeline moment (e.g. a downbeat)."""
import json, pathlib

ROOT = pathlib.Path(__file__).resolve().parents[1]
FPS = 60
_grid = json.load(open(ROOT / 'beats.json'))
SECTIONS = _grid['sections']
BEATS = _grid['beats']
INTRO = SECTIONS['intro']['beats']          # 32 beats, the last one is the drum entrance
A_BEATS = SECTIONS['A']['beats']            # from the drum entrance (16.567)
B_BEATS = SECTIONS['B']['beats']            # from the drop (44.150)
P = SECTIONS['B']['period']


def intro(i):
    """Intro beat i counted from the first downbeat (0 = 0.025 s); intro(32) is the drum entrance."""
    return A_BEATS[0] - (32 - i) * SECTIONS['intro']['period']


def a(i):
    """Section A beat i, counting from the drum entrance (beat 0)."""
    return A_BEATS[0] + i * SECTIONS['A']['period']


def b(i):
    """Section B beat i, counting from the drop (beat 0); continues into the outro."""
    return B_BEATS[0] + i * SECTIONS['B']['period']


def shot(t, take, rig, at=None, sync=None, **kw):
    """One shot starting at timeline time t.
    at:   take seconds shown at the start of the shot
    sync: (take seconds, timeline seconds) that must line up inside the shot"""
    speed = kw.get('speed', 1.0)
    if sync is not None:
        at = sync[0] - (sync[1] - t) * speed
    if at is None:
        raise ValueError('shot needs at= or sync=')
    d = dict(t=round(t, 4), take=take, rig=rig, src=int(round(at * FPS)))
    d.update(kw)
    return d


def grid4(t, sources, **kw):
    """2x2 split: sources = [(take, rig, take_seconds_at_start), ...] x4."""
    d = dict(t=round(t, 4), grid=[(tk, rg, int(round(s * FPS))) for tk, rg, s in sources], sfx=0)
    d.update(kw)
    return d
