"""Ranks the collisions of a take by how fast the cars closed in (world units/s)."""
import csv, sys, pathlib
ROOT = pathlib.Path(__file__).resolve().parents[1] / 'captures'
take = sys.argv[1]
d = ROOT / take
log = {int(r['frame']): r for r in csv.DictReader(open(d / f'{take}_log.csv'))}
out = []
for e in csv.DictReader(open(d / f'{take}_events.csv')):
    if e['event'] != 'collision':
        continue
    f = int(e['frame'])
    a, b = log.get(f - 12), log.get(f)
    a0 = log.get(f - 40)
    if not a or not b or not a0:
        continue
    def gap(r):
        return ((float(r['ax']) - float(r['bx'])) ** 2 + (float(r['ay']) - float(r['by'])) ** 2) ** .5
    closing = (gap(a) - gap(b)) / (12 / 60)
    approach = gap(a0)
    vert = abs(float(b['ay']) - float(b['by'])) > abs(float(b['ax']) - float(b['bx']))
    out.append((closing, f, approach, vert, b['aphase'], b['bphase']))
for c, f, ap, v, pa, pb in sorted(out, reverse=True)[:12]:
    print(f'{f / 60:6.2f}s f{f:5d} closing {c:6.1f} u/s  gap 0.67s before {ap:5.1f}  {"vertical" if v else "sideways"}  A {pa} B {pb}')
