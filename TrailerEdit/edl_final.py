"""Crazy Elevator gameplay trailer — final cut list.

Music: the game's main theme, 116 BPM (tools/grid.py).
  intro 0.03-16.57 light | A 16.57-38.28 drums | breakdown 38.28-44.15 (near silence 43.4-44.1)
  | B 44.15-66.65 drums | outro 66.65-71.72
Story without words: an ordinary office elevator -> the tower holds crazier worlds -> 3-2-1 -> GO
-> one world after another -> slow motion into a head-on crash on the drop -> chaos -> a quiet last image.
Every frame is captured gameplay (CPU vs CPU rounds, no HUD, no text).
Takes: v2_w0..w4 = office, candy, underwater, forest, space (seeds 101-105, round 3);
v2_crane_w0/w1 = swinging world reveals; v2_slow_forest / v2_slow_confetti = in-engine slow motion.
(v2 = re-shot with the cabin's LED floor counter hidden, so no digits appear.)
"""
import sys, pathlib
sys.path.insert(0, str(pathlib.Path(__file__).parent / 'tools'))
from edl_lib import shot, grid4, intro, a, b, P

C, U, F, S, O = 'v2_w1', 'v2_w2', 'v2_w3', 'v2_w4', 'v2_w0'  # candy, underwater, forest, space, office
SLOW = 'v2_slow_forest'
SLOW_OFFSET = 55.37 - 44.150      # slow take time = timeline time + offset: the crash lands on the drop
def slow(t, rig, **kw):
    return shot(t, SLOW, rig, at=t + SLOW_OFFSET, sfx=kw.pop('sfx', 0), **kw)

SHOTS = [
    # ===== INTRO: an ordinary office elevator... =====
    shot(0.0, 'v2_crane_w0', 'crane', at=0.0, speed=.8, zoom=(1.0, 1.03), sfx=0,
         **{'in': 'black'}, fade=30, note='office tower'),
    shot(intro(8), O, 'rideB', sync=(5.28, intro(10)), note='the Boss boards'),
    shot(intro(12), O, 'chaseB', sync=(7.47, intro(14)), note='delivered: confetti'),
    shot(intro(16), O, 'rideA', sync=(11.10, intro(18)), fx=['shake'], shake_at=intro(18) - intro(16),
         out='whip_u', note='the rival bumps in; the guard watches'),
    # ...but the tower goes up into other worlds
    shot(intro(20), 'v2_crane_w1', 'crane', at=1.25, speed=.7, **{'in': 'whip_u'}, sfx=0, note='candy tower'),
    shot(intro(26), U, 'chaseA', at=1.6, fx=['punch'], sfx=0, note='3: underwater start line'),
    shot(intro(28), F, 'rideA', at=1.6, fx=['punch'], sfx=0, note='2: forest start line'),
    shot(intro(30), S, 'chaseA', at=1.6, fx=['punch'], sfx=0, note='1: space start line'),

    # ===== A: GO =====
    # candy: launch bump, the Trio boards, bump at the stop, delivery
    shot(a(0), C, 'chaseA', sync=(3.68, a(0) + .03), fx=['flash', 'shake'], note='GO: launch bump'),
    shot(a(2), C, 'chaseB', sync=(5.23, a(3)), note='the Trio boards'),
    shot(a(4), C, 'rideA', sync=(5.77, a(5)), fx=['shake'], shake_at=a(5) - a(4), note='bump at the stop'),
    shot(a(6), C, 'rideB', sync=(7.83, a(7)), out='whip_u', note='confetti delivery'),
    # underwater: the Diver boards, two bumps, a rider rage-quits
    shot(a(8), U, 'chaseB', at=24.25, **{'in': 'whip_u'}, note='Diver boards'),
    shot(a(10), U, 'rideB', sync=(25.65, a(11)), fx=['shake'], shake_at=a(11) - a(10), note='bump'),
    shot(a(12), U, 'chaseA', sync=(27.00, a(12) + .04), fx=['shake'], note='bump again'),
    shot(a(14), U, 'rideA', sync=(27.73, a(15)), out='whip_u', note='rage quit'),
    # forest: the fairy, confetti, a goblin watches an oil spin and a crash
    shot(a(16), F, 'rideB', sync=(18.73, a(17) + .1), **{'in': 'whip_u'}, note='fairy boards'),
    shot(a(18), F, 'chaseA', sync=(32.80, a(19) - .1), note='confetti'),
    shot(a(20), F, 'chaseA', at=41.85, note='goblin + oil spin'),
    shot(a(22), F, 'chaseB', sync=(42.57, a(22) + .05), fx=['shake'], out='whip_u', note='goblin watches the crash'),
    # space: planet and UFO, the Alien, a crash, confetti
    shot(a(24), S, 'orbitA', at=7.6, **{'in': 'whip_u'}, note='space: planet + UFO'),
    shot(a(26), S, 'rideA', sync=(10.00, a(27) + .15), note='the Alien boards'),
    shot(a(28), S, 'chaseA', sync=(10.38, a(28) + .05), fx=['shake'], note='crash'),
    shot(a(30), S, 'chaseA', sync=(12.88, a(31)), note='confetti'),
    # the rest of the game: rage quit, bubble trap, a kick by a tornado, baby + bump, the fairy climbs
    shot(a(32), C, 'rideA', sync=(41.22, a(33)), note='candy rage quit'),
    shot(a(34), U, 'rideA', sync=(50.20, a(35) - .2), note='bubble trap'),
    shot(a(36), C, 'rideB', sync=(25.32, a(37)), note='kick at the shared stop'),
    shot(a(38), C, 'chaseA', sync=(37.00, a(39)), fx=['shake'], shake_at=a(39) - a(38), note='baby + bump'),
    shot(a(40), F, 'chaseA', at=49.25, note='fairy car climbs'),

    # ===== BREAKDOWN: slow motion into a head-on crash =====
    slow(38.283, 'chaseA', note='slowing down'),
    slow(39.886, 'chaseB', note='rival drops in'),
    slow(40.887, 'rideA', note='fairy aboard'),
    slow(41.924, 'rideB', note='rival closer'),
    slow(42.458, 'orbitA', note='circling'),
    slow(43.40, 'chaseA', zoom=(1.0, 1.14), note='near silence: right above'),

    # ===== B: the crash on the drop, then chaos =====
    shot(b(0), SLOW, 'rideA', sync=(55.37, b(0) + .02), fx=['flash', 'shake'], shake_amp=36, note='DROP: crash'),
    shot(b(2), C, 'rideA', sync=(81.28, b(3)), fx=['shake'], shake_at=b(3) - b(2), note='bump'),
    shot(b(4), U, 'rideA', sync=(40.08, b(5)), fx=['shake'], shake_at=b(5) - b(4), note='bump'),
    shot(b(6), F, 'chaseA', sync=(55.87, b(7)), fx=['shake'], shake_at=b(7) - b(6), note='bump'),
    shot(b(8), C, 'chaseA', at=46.45, note='syrup + monster'),
    shot(b(10), U, 'orbitA', at=18.1, note='whirlpool'),
    shot(b(12), U, 'rideA', at=55.9, note='current'),
    shot(b(14), S, 'chaseA', sync=(40.55, b(15)), note='space confetti'),
    grid4(b(16), [(C, 'chaseB', 30.3), (U, 'chaseA', 29.8), (F, 'chaseA', 60.3), (S, 'chaseA', 25.8)],
          pop=P, note='four worlds at once'),
    shot(b(20), U, 'rideB', sync=(68.55, b(21) - .15), note='rage quit'),
    shot(b(22), C, 'chaseA', sync=(14.85, b(23)), note='confetti + monster'),
    shot(b(24), O, 'chaseB', sync=(14.45, b(25)), note='office confetti + monster'),
    shot(b(26), C, 'chaseB', sync=(40.53, b(27)), fx=['shake'], shake_at=b(27) - b(26), note='vertical crash'),
    shot(b(28), S, 'rideA', sync=(37.90, b(29)), fx=['shake'], shake_at=b(29) - b(28), note='fastest crash'),
    shot(b(30), S, 'chaseA', sync=(53.22, b(31)), fx=['shake'], shake_at=b(31) - b(30), note='alien + crash'),
    # one beat each
    shot(b(32), U, 'chaseA', sync=(73.40, b(32) + .05), fx=['shake'], note='tornado crash'),
    shot(b(33), F, 'rideA', sync=(22.75, b(33) + .05), fx=['shake'], note='fairy crash'),
    shot(b(34), C, 'rideA', sync=(72.02, b(34) + .12), note='confetti'),
    shot(b(35), S, 'rideA', at=9.25, note='giant alien'),
    shot(b(36), U, 'chaseA', sync=(63.15, b(36) + .05), fx=['shake'], note='bump'),
    shot(b(37), F, 'chaseB', sync=(60.28, b(37) + .15), note='confetti + tornado'),
    shot(b(38), C, 'rideB', sync=(11.93, b(38) + .05), fx=['shake'], note='candy crash'),
    shot(b(39), O, 'chaseA', at=14.25, note='monster'),
    shot(b(40), F, 'chaseA', sync=(51.12, b(41)), fx=['shake'], shake_at=b(41) - b(40), shake_amp=30,
         note='the crash again, full speed'),
    shot(b(42), S, 'chaseB', at=16.0, out='flash', note='last climb'),

    # ===== OUTRO =====
    shot(66.65, 'v2_slow_confetti', 'chaseA', at=33.0, **{'in': 'flash'}, note='slow confetti'),
    shot(b(48), S, 'orbitA', at=93.9, out='black', fade_out=50, note='alone in space'),
]
END = b(52) + 1.3
MUSIC = {'file': str(pathlib.Path(__file__).resolve().parents[1] / 'Assets/Audio/Crazy Elevator Main Theme V2.wav'),
         'offset': 0.0, 'gain': 1.0, 'automation': [(b(52) + .05, b(52) + .65, 1.0, 0.0)]}
EXTRA_SFX = [
    (intro(26), 'Countdown 3', .9), (intro(28), 'Countdown 2', .9), (intro(30), 'Countdown 1', .9),
    (a(0), 'Round Start', .8),
    (intro(20) - .06, 'Juice boost', .7), (a(8) - .06, 'Juice boost', .6),
    (a(16) - .06, 'Juice boost', .6), (a(24) - .06, 'Juice boost', .6),
    (b(0) - .32, 'Juice boost', .55), (b(0), 'Collision Layer', 1.6),
    (b(16), 'Juice pop', .7), (b(17), 'Juice pop', .7), (b(18), 'Juice pop', .7), (b(19), 'Juice pop', .7),
    (66.68, 'Juice coin 6', .7), (66.75, 'SFX_cheer_02', .6),
    (END - .75, 'Elevator arrival ding', 1.0),
]
SFX_BUS = .42
LUFS = -14.0
