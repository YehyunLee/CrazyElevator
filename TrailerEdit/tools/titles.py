"""Kinetic titles in the game's own look: LemonMilk Bold on a riveted plaque, like the game's UI cards.

A title is a dict in the cut list's TITLES:
  dict(t=start, end=stop, text='TWO ELEVATORS', sub='optional second line', style='plaque'|'bare'|'big',
       color='coral'|'teal'|'brass'|'paper', pos=(x, y) centre as a fraction of the frame, tilt=-3)
It slams in (scale overshoot, a few frames), holds with a slow drift, and snaps out.
"""
import math, pathlib
import numpy as np, cv2
from PIL import Image, ImageDraw, ImageFont, ImageFilter

FONTS = pathlib.Path(__file__).resolve().parents[2] / 'Assets' / 'Resources' / 'Fonts'
BOLD = str(FONTS / 'LemonMilk-Bold.otf')
REGULAR = str(FONTS / 'LemonMilk-Regular.otf')

# The game's palette (MenuPresentation.cs), RGB.
PALETTE = {
    'ink': (50, 36, 45), 'wall': (72, 55, 78), 'paper': (255, 242, 213), 'brass': (238, 180, 91),
    'teal': (104, 182, 168), 'coral': (231, 128, 113), 'metal': (113, 72, 52),
}


def _font(path, size):
    return ImageFont.truetype(path, size)


LOGO_FACE = (253, 224, 168)
LOGO_DEPTH = {'teal': (31, 116, 98), 'orange': (216, 112, 16), 'coral': (196, 86, 72)}


def render_logo_text(spec, scale=1.0):
    """Title in the style of the game's logo: cream face, solid extruded shadow, thin black edge."""
    size = int(spec.get('size', 120) * scale)
    face = _font(BOLD, size)
    text = spec['text']
    bb = face.getbbox(text)
    tw, th = bb[2] - bb[0], bb[3] - bb[1]
    depth = max(3, int(size * .085))
    pad = int(size * .3)
    W, H = tw + pad * 2 + depth * 2, th + pad * 2 + depth * 2
    img = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    ox, oy = pad - bb[0], pad - bb[1]
    # soft contact shadow so the words read over busy gameplay
    soft = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    ImageDraw.Draw(soft).text((ox + depth, oy + depth * 1.6), text, font=face, fill=(20, 12, 24, 150))
    img.alpha_composite(soft.filter(ImageFilter.GaussianBlur(size * .07)))
    d = ImageDraw.Draw(img)
    col = LOGO_DEPTH[spec.get('depth', 'teal')]
    edge = max(2, int(size * .025))
    d.text((ox + .4 * (depth + edge), oy + depth + edge), text, font=face, fill=(0, 0, 0, 255))
    for k in range(depth, 0, -1):
        d.text((ox + .4 * k, oy + k), text, font=face, fill=(*col, 255))
    d.text((ox, oy), text, font=face, fill=(*LOGO_FACE, 255))
    return np.array(img)


def render_title(spec, scale=1.0):
    """RGBA image (numpy, premultiplied later) of one title at its final size."""
    style = spec.get('style', 'plaque')
    if style == 'logo':
        return render_logo_text(spec, scale)
    text = spec['text']
    sub = spec.get('sub')
    size = int(spec.get('size', 96 if style != 'big' else 150) * scale)
    face = _font(BOLD, size)
    sub_face = _font(BOLD, int(size * .42))
    pad_x, pad_y = int(size * .55), int(size * .34)
    tb = face.getbbox(text)
    tw, th = tb[2] - tb[0], tb[3] - tb[1]
    sw = sh = 0
    if sub:
        sbb = sub_face.getbbox(sub)
        sw, sh = sbb[2] - sbb[0], sbb[3] - sbb[1]
    gap = int(size * .28) if sub else 0
    w = max(tw, sw) + pad_x * 2
    h = th + gap + sh + pad_y * 2
    shadow = int(size * .09)
    canvas = Image.new('RGBA', (w + shadow * 3, h + shadow * 3), (0, 0, 0, 0))
    d = ImageDraw.Draw(canvas)
    face_col = PALETTE[spec.get('color', 'coral')]
    if style == 'plaque':
        r = int(size * .16)
        d.rounded_rectangle([shadow, shadow * 2, w + shadow, h + shadow * 2], r, fill=(*PALETTE['ink'], 235))
        d.rounded_rectangle([0, 0, w, h], r, fill=(*face_col, 255))
        inset = int(size * .1)
        d.rounded_rectangle([inset, inset, w - inset, h - inset], max(2, r - inset // 2),
                            outline=(*PALETTE['paper'], 120), width=max(2, int(size * .03)))
        rv = max(3, int(size * .05))
        for cx, cy in ((inset * 2, inset * 2), (w - inset * 2, inset * 2), (inset * 2, h - inset * 2),
                       (w - inset * 2, h - inset * 2)):
            d.ellipse([cx - rv, cy - rv, cx + rv, cy + rv], fill=(*PALETTE['paper'], 200))
        text_col, stroke_col, stroke = PALETTE['paper'], PALETTE['ink'], max(2, int(size * .045))
    else:
        text_col = PALETTE['paper'] if spec.get('color') in (None, 'paper') else face_col
        stroke_col, stroke = PALETTE['ink'], max(3, int(size * .07))
        # soft shadow under bare text
        sh_layer = Image.new('RGBA', canvas.size, (0, 0, 0, 0))
        sd = ImageDraw.Draw(sh_layer)
        sd.text((pad_x - tb[0] + shadow, pad_y - tb[1] + shadow * 2), text, font=face, fill=(0, 0, 0, 170),
                stroke_width=stroke, stroke_fill=(0, 0, 0, 170))
        canvas.alpha_composite(sh_layer.filter(ImageFilter.GaussianBlur(size * .06)))
        d = ImageDraw.Draw(canvas)
    d.text((pad_x + (w - 2 * pad_x - tw) // 2 - tb[0], pad_y - tb[1]), text, font=face, fill=(*text_col, 255),
           stroke_width=stroke, stroke_fill=(*stroke_col, 255))
    if sub:
        sbb = sub_face.getbbox(sub)
        sub_col = PALETTE['ink'] if style == 'plaque' else PALETTE['brass']
        d.text((pad_x + (w - 2 * pad_x - sw) // 2 - sbb[0], pad_y + th + gap - sbb[1]), sub, font=sub_face,
               fill=(*sub_col, 255), stroke_width=0 if style == 'plaque' else max(2, stroke // 2),
               stroke_fill=(*PALETTE['ink'], 255))
    return np.array(canvas)


class Titles:
    def __init__(self, specs, w, h):
        self.specs = specs
        self.w, self.h = w, h
        self.cache = {}

    def _img(self, i):
        if i not in self.cache:
            self.cache[i] = render_title(self.specs[i], scale=self.w / 1920)
        return self.cache[i]

    def apply(self, frame, t):
        for i, s in enumerate(self.specs):
            if not (s['t'] <= t < s['end']):
                continue
            img = self._img(i)
            age, left = t - s['t'], s['end'] - t
            # slam in: 1.45 -> 0.94 -> 1.0, then a slow push; snap out over 5 frames
            if age < .09:
                k = 1.22 - .25 * (age / .09)
            elif age < .19:
                k = .97 + .03 * ((age - .09) / .1)
            else:
                k = 1.0 + .018 * (age - .19)
            alpha = min(1.0, age / .05)
            if left < .085:
                k *= .7 + .3 * (left / .085)
                alpha *= left / .085
            tilt = s.get('tilt', 0.0) * (1 if age > .1 else 1 + 2 * (1 - age / .1))
            self._blit(frame, img, s.get('pos', (.5, .5)), k, tilt, alpha)
        return frame

    def _blit(self, frame, img, pos, k, tilt, alpha):
        h, w = img.shape[:2]
        cx, cy = pos[0] * self.w, pos[1] * self.h
        m = cv2.getRotationMatrix2D((w / 2, h / 2), tilt, k)
        m[0, 2] += cx - w / 2
        m[1, 2] += cy - h / 2
        rgba = cv2.warpAffine(img, m, (self.w, self.h), flags=cv2.INTER_LINEAR, borderValue=(0, 0, 0, 0))
        a = rgba[..., 3:4].astype(np.float32) / 255 * alpha
        if a.max() <= 0:
            return
        ys, xs = np.nonzero(a[..., 0] > 0)
        y0, y1, x0, x1 = ys.min(), ys.max() + 1, xs.min(), xs.max() + 1
        rgb = rgba[y0:y1, x0:x1, 2::-1].astype(np.float32)  # RGB -> BGR
        aa = a[y0:y1, x0:x1]
        region = frame[y0:y1, x0:x1].astype(np.float32)
        frame[y0:y1, x0:x1] = (region * (1 - aa) + rgb * aa).astype(np.uint8)
