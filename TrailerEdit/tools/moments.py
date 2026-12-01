"""Lists the notable moments of a take (events + sound log) on one timeline.
usage: moments.py <take> [t0 t1]"""
import csv, sys, pathlib
ROOT = pathlib.Path(__file__).resolve().parents[1] / 'captures'
take = sys.argv[1]
t0 = float(sys.argv[2]) if len(sys.argv) > 2 else 0
t1 = float(sys.argv[3]) if len(sys.argv) > 3 else 999
d = ROOT / take
fps = 60
log = {int(r['frame']): r for r in csv.DictReader(open(d / f'{take}_log.csv'))}
rows = []
for e in csv.DictReader(open(d / f'{take}_events.csv')):
    if e['event'].startswith('points'):
        continue
    rows.append((int(e['frame']), e['event'] + ':' + e['detail']))
SKIP = {'Lane swish', 'Elevator tone', 'Juice boing', 'gets point', 'Elevator arrival ding', 'Countdown 1', 'Countdown 2',
        'Countdown 3', 'Elevator track collision', 'Collision Layer', 'Juice pop', 'Round Start', 'Start stinger',
        'World selected chime', 'clip', 'Track turn'}
for s in csv.DictReader(open(d / f'{take}_sfx.csv')):
    if s['clip'] in SKIP:
        continue
    rows.append((int(s['frame']), '~' + s['clip']))
rows.sort()
last = None
for f, what in rows:
    t = f / fps
    if not (t0 <= t <= t1):
        continue
    r = log.get(f)
    extra = ''
    if r:
        dx = float(r['ax']) - float(r['bx']); dy = float(r['ay']) - float(r['by'])
        extra = f"  A({float(r['ax']):6.1f},{float(r['ay']):6.1f} {r['aphase']:>8}) B({float(r['bx']):6.1f},{float(r['by']):6.1f} {r['bphase']:>8}) gap {(dx*dx+dy*dy)**.5:5.1f}"
    print(f'{t:6.2f}s f{f:5d}  {what:28s}{extra}')
