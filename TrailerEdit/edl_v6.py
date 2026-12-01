"""Crazy Elevator trailer — final cut (v6: longer powers title, the slow-motion run-up restored, designed crash sound).

Rules for this cut (team feedback on v4):
  - mix the two kinds of footage on almost every beat: real gameplay with the HUD (ui_*) and the
    cinematic cameras without UI (v2_*);
  - only three character moments, each one paired: the game's card for a power, the power up close,
    then the game's own popup for it in real gameplay;
  - one line of text at a time, five lines in the whole trailer, never over the HUD, set in the
    style of the game's logo (cream face, extruded shadow).
Music: the game's main theme (116 BPM).
"""
import re, sys, pathlib
sys.path.insert(0, str(pathlib.Path(__file__).parent / 'tools'))
from edl_lib import shot, intro, a, b

C, U, F, S, O = 'v2_w1', 'v2_w2', 'v2_w3', 'v2_w4', 'v2_w0'           # cinematic, no UI
UI = {w: f'ui_w{w}' for w in range(5)}                                  # real gameplay, HUD
WIDE = {w: f'v3_game_w{w}' for w in range(5)}                           # player's view, no HUD
SLOW = 'v2_slow_forest'
CARD0 = 4.52                                                            # first card; one per 4.016 s


def ui(t, w, at=None, sync=None, push=1.06, **kw):
    kw.setdefault('zoom', (1.0, push))
    return shot(t, UI[w], 'screen', at=at, sync=sync, nograde=True, **kw)


def pop(t, w, at, **kw):
    """Real gameplay pushed in on the game's own feedback popup (it sits under the scoreboard)."""
    return shot(t, UI[w], 'screen', at=at, zoom=(1.26, 1.32), centre=(.5, .28), nograde=True, **kw)


def card(t, w, i, **kw):
    return shot(t, UI[w], 'screen', at=CARD0 + 4.016 * i + .85, zoom=(1.22, 1.27), nograde=True, sfx=0,
                fx=['punch'], **kw)


def slow(t, rig, **kw):
    return shot(t, SLOW, rig, at=t + 55.37 - 44.150, sfx=kw.pop('sfx', 0), **kw)


SHOTS = [
    # ===== INTRO: two elevators, one promotion =====
    shot(0.0, 'v2_crane_w0', 'crane', at=0.0, speed=.8, zoom=(1.0, 1.04), sfx=0, **{'in': 'black'}, fade=30,
         note='TWO ELEVATORS: the crane lands on both cars'),
    shot(intro(8), O, 'chaseB', sync=(7.47, intro(10) + .2), note='ONE PROMOTION: the Boss rides; confetti'),
    ui(intro(12), 0, sync=(29.90, intro(14)), note='gameplay: the Boss boards'),
    shot(intro(16), O, 'rideA', sync=(11.10, intro(18)), fx=['shake'], shake_at=intro(18) - intro(16),
         out='whip_u', note='the rival bumps in; the guard watches'),
    shot(intro(20), 'v2_crane_w1', 'crane', at=1.25, speed=.7, **{'in': 'whip_u'}, sfx=0, note='the tower goes up: candy'),
    shot(intro(26), U, 'chaseA', at=1.6, fx=['punch'], sfx=0, note='3: underwater start line'),
    shot(intro(28), F, 'rideA', at=1.6, fx=['punch'], sfx=0, note='2: forest start line'),
    shot(intro(30), S, 'chaseA', at=1.6, fx=['punch'], sfx=0, note='1: space start line'),

    # ===== A: the race, gameplay and cinema in turn =====
    ui(a(0), 1, at=27.62, fx=['punch'], note="the game's START!"),
    shot(a(4), C, 'chaseB', sync=(5.23, a(5)), note='the Trio boards'),
    ui(a(6), 1, sync=(32.45, a(7)), out='whip_u', note='gameplay: candy delivery'),
    shot(a(8), U, 'chaseB', at=24.25, **{'in': 'whip_u'}, note='the Diver boards'),
    ui(a(10), 2, sync=(40.10, a(11)), fx=['shake'], shake_at=a(11) - a(10), shake_amp=12, note='gameplay: bump'),
    shot(a(12), U, 'rideA', sync=(27.73, a(13)), out='whip_u', note='rage quit'),
    shot(a(14), F, 'rideB', sync=(18.73, a(15) + .1), **{'in': 'whip_u'}, note='the fairy boards'),
    ui(a(16), 3, sync=(37.85, a(17)), note='gameplay: forest delivery'),
    shot(a(18), F, 'chaseB', sync=(42.57, a(18) + .05), fx=['shake'], out='whip_u', note='a goblin watches a crash'),
    shot(a(20), S, 'orbitA', at=7.6, **{'in': 'whip_u'}, note='space: planet and UFO'),
    ui(a(22), 4, sync=(29.22, a(23)), note='gameplay: the Alien boards'),

    # ===== powers: card -> up close -> the game's popup =====
    shot(a(24), S, 'rideA', at=9.1, note='EVERY RIDER HAS A POWER (the Alien, close)'),
    card(a(28), 2, 3, note='card: Bubbles'),
    shot(a(29), U, 'rideA', sync=(50.20, a(29) + .3), note='Bubbles fires'),
    pop(a(31), 2, 82.05, note='BUBBLED! FLOATING...'),
    card(a(32), 4, 2, note='card: Star Kid'),
    shot(a(33), S, 'chaseB', sync=(40.55, a(33) + .2), note='Star Kid scores'),
    pop(a(35), 4, 65.25, note='BONK! SEEING STARS'),
    card(a(36), 3, 3, note='card: Pip the Bandit'),
    shot(a(37), F, 'chaseA', sync=(32.80, a(37) + .3), note='Pip delivers and steals'),
    pop(a(39), 3, 43.02, note='STOLE 50 POINTS!'),
    ui(a(40), 3, sync=(44.67, a(41)), push=1.1, note='gameplay: vines sweep the shaft'),

    # ===== BREAKDOWN: slow motion, six angles, into a head-on crash =====
    slow(38.283, 'chaseA', note='slowing down'),
    slow(39.886, 'chaseB', note='the rival drops in'),
    slow(40.887, 'rideA', note='the fairy aboard'),
    slow(41.924, 'rideB', note='the rival, closer'),
    slow(42.458, 'orbitA', note='circling'),
    slow(43.40, 'chaseA', zoom=(1.0, 1.14), note='near silence: right above'),

    # ===== B: the crash on the drop, then chaos =====
    shot(b(0), SLOW, 'rideA', sync=(55.37, b(0) + .02), fx=['flash', 'shake'], shake_amp=36, sfx=0, note='DROP: crash'),
    ui(b(2), 1, sync=(36.55, b(3)), fx=['shake'], shake_at=b(3) - b(2), shake_amp=14, note='gameplay: crash'),
    shot(b(4), C, 'chaseA', at=46.45, note='syrup and a monster'),
    pop(b(6), 1, 92.98, note='RAGE QUIT!'),
    # the VIP: the game's own spotlight reveal, then a car takes the VIP aboard
    shot(b(8), UI[4], 'screen', sync=(76.90, b(9)), zoom=(1.22, 1.28), centre=(.5, .48), nograde=True,
         mute=['Elevator track collision', 'Collision Layer', 'gets point', 'Lane swish', 'Juice coin 8'],
         note='VIP! +250 BONUS POINTS'),
    shot(b(11), UI[4], 'screen', at=79.30, zoom=(1.42, 1.5), centre=(.33, .64), nograde=True, note='VIP ABOARD +250 ON DROP'),
    shot(b(12), S, 'rideA', sync=(37.90, b(13)), fx=['shake'], shake_at=b(13) - b(12), note='fastest crash'),
    # five worlds, one beat each, the player's view without HUD
    shot(b(14), WIDE[0], 'game', at=7.0, nograde=True, note='5 CRAZY WORLDS: office'),
    shot(b(15), WIDE[1], 'game', at=12.0, nograde=True, note='candy'),
    shot(b(16), WIDE[2], 'game', at=25.6, nograde=True, note='underwater'),
    shot(b(17), WIDE[3], 'game', at=33.0, nograde=True, note='forest'),
    shot(b(18), WIDE[4], 'game', at=10.2, nograde=True, note='space'),
    # one beat each, gameplay and cinema in turn
    ui(b(19), 4, sync=(102.23, b(19) + .1), fx=['shake'], shake_amp=12, push=1.1, note='crash'),
    shot(b(20), F, 'chaseA', sync=(51.12, b(20) + .1), fx=['shake'], note='crash close'),
    ui(b(21), 1, sync=(73.53, b(21) + .1), fx=['shake'], shake_amp=12, push=1.1, note='crash'),
    shot(b(22), C, 'rideB', sync=(11.93, b(22) + .05), fx=['shake'], note='candy crash'),
    ui(b(23), 2, sync=(91.45, b(23) + .15), push=1.1, note='rage quit'),
    shot(b(24), U, 'chaseA', sync=(63.15, b(24) + .05), fx=['shake'], note='bump'),
    ui(b(25), 3, sync=(84.42, b(25) + .1), fx=['shake'], shake_amp=12, push=1.1, note='crash'),
    shot(b(26), F, 'rideA', sync=(22.75, b(26) + .05), fx=['shake'], note='fairy crash'),
    shot(b(27), S, 'chaseA', sync=(53.22, b(27) + .1), fx=['shake'], note='alien crash'),
    # time's up: who gets the promotion?
    ui(b(28), 4, at=120.73, push=1.0, note='final seconds'),
    ui(b(32), 4, at=126.0, push=1.04, note='PLAYER 1 IS PROMOTED! / FIRED!'),
    shot(b(40), F, 'chaseA', sync=(51.12, b(41)), fx=['shake'], shake_at=b(41) - b(40), shake_amp=30, note='one more crash'),
    shot(b(42), S, 'chaseB', at=16.0, out='flash', note='last climb'),

    # ===== OUTRO =====
    shot(66.65, 'endcard', 'endcard', at=0.0, nograde=True, sfx=0, **{'in': 'flash'}, note='CRAZY ELEVATORS'),
]
END = b(52) + 1.3

TITLES = [
    dict(t=intro(4), end=intro(8) - .06, text='TWO ELEVATORS', style='logo', depth='teal', size=130, pos=(.5, .2)),
    dict(t=intro(8) + .04, end=intro(12) - .06, text='ONE PROMOTION', style='logo', depth='orange', size=130, pos=(.5, .2)),
    dict(t=a(24) + .03, end=a(28) - .06, text='EVERY RIDER HAS A POWER', style='logo', depth='teal', size=104, pos=(.5, .82)),
    dict(t=b(14) + .03, end=b(19) - .05, text='5 CRAZY WORLDS', style='logo', depth='orange', size=124, pos=(.5, .13)),
]
MUSIC = {'file': str(pathlib.Path(__file__).resolve().parents[1] / 'Assets/Audio/Crazy Elevator Main Theme V2.wav'),
         'offset': 0.0, 'gain': 1.0, 'automation': [(b(52) + .05, b(52) + .65, 1.0, 0.0)]}
CLIP_GAIN = {'Round Start': .9, 'Start stinger': .6, 'Final Seconds': .6, 'Guide Step': 0., 'Elevator track collision': .75,
             'Collision Layer': 0.}
# each world has its own crash sound (sfx_design/options/, made by tools/impact_options.py)
WORLD_HIT = {0: 'elevator', 1: 'cartoon', 2: 'cinema', 3: 'metal', 4: 'arcade'}  # office, candy, underwater, forest, space


def hit(world, kind):
    return f'sfx_design/options/{WORLD_HIT[world]}/{kind}.wav'


def take_world(take):
    m = re.search(r'_w(\d)', take)
    return int(m.group(1)) if m else 3 if 'forest' in take else 0


CLIP_REPLACE = {'Elevator track collision': lambda take: hit(take_world(take), 'small')}
EXTRA_SFX = [
    (intro(4) + .02, 'Juice pop', .6), (intro(8) + .06, 'Juice pop', .6),
    (intro(26), 'Countdown 3', .9), (intro(28), 'Countdown 2', .9), (intro(30), 'Countdown 1', .9),
    (a(24) + .05, 'Juice pop', .6), (a(28), 'Juice pop', .5), (a(32), 'Juice pop', .5), (a(36), 'Juice pop', .5),
    (b(0) - .5, hit(3, 'riser'), .9), (b(0), hit(3, 'big'), 1.0),  # the drop crash is in the forest
    (b(14) + .05, 'Juice pop', .7),
    (66.65 + .10, hit(0, 'small'), .6), (66.65 + .45, 'Juice boing', .8),
    (END - .75, 'Elevator arrival ding', 1.0),
]
SFX_BUS = .42
LUFS = -14.0
