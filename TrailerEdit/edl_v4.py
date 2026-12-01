"""Crazy Elevator trailer — cut list v4 (store-page style).

Team feedback: real gameplay with the game's UI, show what each passenger's power does,
text and the logo are welcome. Footage:
  ui_w0..w4   the real window (HUD, world reveal, passenger cards, ability cutaways, VIP, results)
  v2_*        trailer cameras without HUD (close inserts, slow motion), same seeds
  endcard     the logo end card made from the title screen (tools/endcard.py)
Music: the game's main theme (116 BPM). Titles use the game's font and palette (tools/titles.py).
"""
import sys, pathlib
sys.path.insert(0, str(pathlib.Path(__file__).parent / 'tools'))
from edl_lib import shot, grid4, intro, a, b, P

C, U, F, S, O = 'v2_w1', 'v2_w2', 'v2_w3', 'v2_w4', 'v2_w0'
UI = {w: f'ui_w{w}' for w in range(5)}
SLOW = 'v2_slow_forest'
SKIP = [(700, 1028, 1220, 1080)]          # "PRESS Y TO SKIP" under ability cutaways
CARD0 = 4.52                                 # first passenger card; one every 4.016 s

def ui(t, w, at=None, sync=None, push=1.06, **kw):
    """Real gameplay with the HUD, with a slow push-in."""
    kw.setdefault('zoom', (1.0, push))
    return shot(t, UI[w], 'screen', at=at, sync=sync, nograde=True, **kw)

def card(t, w, i, **kw):
    """A passenger card from the game's round intro, while its little demo plays."""
    return shot(t, UI[w], 'screen', at=CARD0 + 4.016 * i + .85, zoom=(1.22, 1.27), centre=(.5, .5),
                nograde=True, sfx=0, **kw)

def cutaway(t, w, at, **kw):
    """The game's own ability cutaway (letterboxed, captioned by the game)."""
    return shot(t, UI[w], 'screen', at=at, mask=SKIP, nograde=True, **kw)

def slow(t, rig, **kw):
    return shot(t, SLOW, rig, at=t + 55.37 - 44.150, sfx=kw.pop('sfx', 0), **kw)

SHOTS = [
    # ===== INTRO: the pitch, in the game's own UI =====
    shot(0.0, 'v2_crane_w0', 'crane', at=0.0, speed=.8, zoom=(1.0, 1.04), sfx=0, **{'in': 'black'}, fade=30,
         note='office tower: TWO ELEVATORS / ONE PROMOTION'),
    ui(intro(8), 0, sync=(29.90, intro(10)), note='PICK UP PASSENGERS (the Boss)'),
    ui(intro(12), 0, sync=(32.08, intro(14)), note='DELIVER THEM FAST'),
    ui(intro(16), 0, sync=(35.72, intro(18)), fx=['shake'], shake_at=intro(18) - intro(16), shake_amp=12,
       out='whip_u', note='BUMP YOUR RIVAL'),
    ui(intro(20), 4, sync=(2.07, intro(23)), push=1.0, **{'in': 'whip_u'}, note='world roulette lands on SPACE'),
    ui(intro(24), 4, at=3.3, push=1.0, note="round 3: what's new"),
    ui(intro(26), 1, sync=(24.62, intro(26) + .02), speed=.967, push=1.0, note='the real 3-2-1'),

    # ===== A: START, then every rider has a power =====
    ui(a(0), 1, at=27.62, fx=['punch'], note='START!'),
    shot(a(4), C, 'chaseB', sync=(5.23, a(5)), note='the Trio boards'),
    shot(a(6), C, 'rideB', sync=(7.83, a(7)), out='whip_u', note='confetti delivery'),
    ui(a(8), 2, at=50.0, push=1.1, **{'in': 'whip_u'}, note='EVERY RIDER HAS A POWER'),
    card(a(10), 0, 2, note='Hunter'), card(a(11), 1, 0, note='Mom + Baby'), card(a(12), 1, 3, note='Bouncer'),
    card(a(13), 2, 1, note='Handyman'), card(a(14), 2, 2, note='Diver'), card(a(15), 2, 4, note='Inky'),
    card(a(16), 3, 0, note='Fairy'), card(a(17), 3, 1, note='Goblin'), card(a(18), 3, 2, note='Mushroom'),
    card(a(19), 3, 3, note='Pip'), card(a(20), 3, 4, note='Cupid'), card(a(21), 4, 1, note='Alien'),
    card(a(22), 4, 2, note='Star Kid'), card(a(23), 4, 3, note='Robo'),
    # ...and here is what they do
    cutaway(a(24), 3, 30.65, note='Mushroom: spores guard against vines'),
    cutaway(a(26), 3, 47.45, note='Fairy: fireflies reveal a safe route'),
    cutaway(a(28), 3, 107.85, note='Goblin: cuts through vines'),
    shot(a(30), U, 'rideA', sync=(50.20, a(31) - .2), note='Bubbles traps the rival'),
    shot(a(32), S, 'chaseB', sync=(40.55, a(32) + .2), note='Star Kid stuns the rival'),
    shot(a(34), S, 'chaseB', sync=(17.33, a(34) + .5), note='Robo magnets a coin'),
    cutaway(a(36), 1, 49.95, note='Grandma: slows the elevator'),
    cutaway(a(38), 2, 29.95, note='Handyman: clears rust'),
    cutaway(a(40), 1, 105.85, note='Mom + Baby: patience drains faster'),

    # ===== BREAKDOWN: slow motion, then the VIP =====
    slow(38.283, 'chaseA', note='slowing down'),
    shot(40.70, UI[4], 'screen', at=75.55, nograde=True, note='VIP reveal: +250'),

    # ===== B: the crash on the drop, then sabotage and chaos =====
    shot(b(0), SLOW, 'rideA', sync=(55.37, b(0) + .02), fx=['flash', 'shake'], shake_amp=36, note='DROP: crash'),
    ui(b(2), 1, sync=(36.55, b(3)), fx=['shake'], shake_at=b(3) - b(2), shake_amp=14, note='SABOTAGE YOUR RIVAL'),
    ui(b(4), 3, sync=(43.00, b(5)), push=1.12, centre=(.5, .45), note='STEAL THEIR COINS (Pip)'),
    ui(b(6), 2, sync=(82.00, b(7)), push=1.12, note='bubble shot'),
    ui(b(8), 1, sync=(92.90, b(9)), push=1.12, note='RIDERS RAGE QUIT'),
    ui(b(10), 3, sync=(44.70, b(11)), push=1.1, note='DODGE WORLD HAZARDS (vines)'),
    shot(b(12), U, 'orbitA', at=18.3, note='whirlpool, close'),
    grid4(b(14), [(UI[1], 'screen', 60.0), (UI[2], 'screen', 60.0), (UI[3], 'screen', 60.0), (UI[4], 'screen', 60.0)],
          pop=P, nograde=True, note='5 CRAZY WORLDS'),
    ui(b(18), 0, at=40.2, note='LOCAL 1V1 ON ONE SCREEN'),
    # one beat each
    ui(b(20), 4, sync=(62.52, b(20) + .1), fx=['shake'], shake_amp=12, push=1.1, note='crash'),
    shot(b(21), S, 'rideA', sync=(37.90, b(21) + .1), fx=['shake'], note='crash close'),
    ui(b(22), 1, sync=(73.53, b(22) + .1), fx=['shake'], shake_amp=12, push=1.1, note='crash'),
    shot(b(23), F, 'chaseA', sync=(51.12, b(23) + .1), fx=['shake'], note='crash close'),
    ui(b(24), 4, sync=(102.23, b(24) + .1), fx=['shake'], shake_amp=12, push=1.1, note='crash'),
    shot(b(25), C, 'rideB', sync=(11.93, b(25) + .05), fx=['shake'], note='candy crash'),
    ui(b(26), 2, sync=(91.50, b(26) + .15), push=1.1, note='rage quit'),
    shot(b(27), U, 'chaseA', sync=(63.15, b(27) + .05), fx=['shake'], note='bump'),
    # the clock runs out: who gets promoted?
    ui(b(28), 4, at=120.73, push=1.0, note='final seconds'),
    ui(b(32), 4, at=126.0, push=1.04, note='PLAYER 1 IS PROMOTED! / FIRED!'),
    shot(b(40), F, 'chaseA', sync=(51.12, b(41)), fx=['shake'], shake_at=b(41) - b(40), shake_amp=30, note='one more crash'),
    shot(b(42), S, 'chaseB', at=16.0, out='flash', note='last climb'),

    # ===== OUTRO: logo =====
    shot(66.65, 'endcard', 'endcard', at=0.0, nograde=True, sfx=0, **{'in': 'flash'}, note='CRAZY ELEVATORS'),
]
END = b(52) + 1.3

Y = .74  # titles sit above the HUD's bottom bar
TITLES = [
    dict(t=intro(2), end=intro(7) - .05, text='TWO ELEVATORS', sub='ONE PROMOTION', color='coral', size=110),
    dict(t=intro(8) + .05, end=intro(12) - .05, text='PICK UP PASSENGERS', color='teal', pos=(.5, Y), size=76),
    dict(t=intro(12) + .05, end=intro(16) - .05, text='DELIVER THEM FAST', color='brass', pos=(.5, Y), size=76),
    dict(t=intro(16) + .05, end=intro(20) - .1, text='BUMP YOUR RIVAL', color='coral', pos=(.5, Y), size=76, tilt=-2),
    dict(t=intro(26) + .02, end=intro(28) - .04, text='3', style='big', color='brass', size=260),
    dict(t=intro(28) + .02, end=intro(30) - .04, text='2', style='big', color='coral', size=260),
    dict(t=intro(30) + .02, end=a(0) - .04, text='1', style='big', color='teal', size=260),
    dict(t=a(8) + .02, end=a(10) - .03, text='EVERY RIDER', sub='HAS A POWER', color='teal', size=120),
    dict(t=a(30) + .05, end=a(32) - .04, text='BUBBLES TRAPS YOUR RIVAL', style='bare', color='paper', pos=(.5, .84), size=64),
    dict(t=a(32) + .05, end=a(34) - .04, text='STAR KID STUNS YOUR RIVAL', style='bare', color='paper', pos=(.5, .84), size=64),
    dict(t=a(34) + .05, end=a(36) - .04, text='ROBO PULLS IN COINS', style='bare', color='paper', pos=(.5, .84), size=64),
    dict(t=b(2) + .03, end=b(4) - .03, text='SABOTAGE YOUR RIVAL', color='coral', pos=(.5, Y), size=80, tilt=-2),
    dict(t=b(4) + .03, end=b(6) - .03, text='STEAL THEIR COINS', color='brass', pos=(.5, Y), size=76),
    dict(t=b(8) + .03, end=b(10) - .03, text='BUMP TOO MUCH, RIDERS QUIT', color='coral', pos=(.5, Y), size=70),
    dict(t=b(10) + .03, end=b(12) - .03, text='DODGE WORLD HAZARDS', color='teal', pos=(.5, Y), size=76),
    dict(t=b(14) + .1, end=b(18) - .05, text='5 CRAZY WORLDS', style='big', color='brass', size=130),
    dict(t=b(18) + .03, end=b(20) - .03, text='LOCAL 1V1', sub='ONE SCREEN  ·  TWO PLAYERS', color='teal', pos=(.5, Y), size=84),
]
MUSIC = {'file': str(pathlib.Path(__file__).resolve().parents[1] / 'Assets/Audio/Crazy Elevator Main Theme V2.wav'),
         'offset': 0.0, 'gain': 1.0, 'automation': [(b(52) + .05, b(52) + .65, 1.0, 0.0)]}
# the game's own sounds from the UI takes: countdown, cards and VIP are part of the show now
CLIP_GAIN = {'Countdown 1': 1.0, 'Countdown 2': 1.0, 'Countdown 3': 1.0, 'Round Start': .9, 'Start stinger': .6,
             'Roulette lock': .8, 'Guide Step': .0, 'Final Seconds': .6}
EXTRA_SFX = [
    (intro(2), 'Juice pop', .8), (intro(8), 'Juice pop', .6), (intro(12), 'Juice pop', .6), (intro(16), 'Juice pop', .6),
    (a(8), 'Juice pop', .8), (b(2), 'Juice pop', .6), (b(4), 'Juice pop', .6), (b(8), 'Juice pop', .6),
    (b(10), 'Juice pop', .6), (b(18), 'Juice pop', .6),
    (b(0) - .32, 'Juice boost', .55), (b(0), 'Collision Layer', 1.6),
    (b(14), 'Juice pop', .7), (b(15), 'Juice pop', .7), (b(16), 'Juice pop', .7), (b(17), 'Juice pop', .7),
    (66.65 + .10, 'Collision Layer', .9), (66.65 + .45, 'Juice boing', .8),
    (END - .75, 'Elevator arrival ding', 1.0),
]
SFX_BUS = .42
LUFS = -14.0
