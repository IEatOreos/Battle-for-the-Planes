# Draws the crafting art: the wildcard icon, the hammer (craft) icon, the lotus (wildcards by the gold), and the wildcard's own card face that
# shows when a pack card turns out to be a wildcard. White and grey only: the game tints them by rarity
# (common slate, uncommon silver, rare gold, mythic orange). Original shapes drawn from formulas (CC0).
# Usage: python3 tools/ui/make_crafting.py client-unity/Assets/Resources/UI/
import sys, math, numpy as np
sys.path.insert(0, __import__('os').path.dirname(__file__))
import make_ui
from make_ui import grid, aa, sd_rrect, sd_seg, sd_poly, over, blank, f32

OUT = sys.argv[1] if len(sys.argv) > 1 else './'
make_ui.OUT = OUT


def star(x, y, cx, cy, r_out, r_in, points, turn=0.0):
    """signed distance to a star polygon"""
    pts = []
    for i in range(points * 2):
        a = turn + math.pi * i / points - math.pi / 2
        r = r_out if i % 2 == 0 else r_in
        pts.append((cx + r * math.cos(a), cy + r * math.sin(a)))
    return sd_poly(x, y, pts)


def wildcard_icon(x, y):
    """a card standing upright with a four-pointed spark cut out of its middle and a small spark above it"""
    card = sd_rrect(x, y, 58, 68, 30, 42, 7)
    spark = star(x, y, 58, 70, 23, 6.5, 4)
    body = aa(card) * (1 - aa(np.abs(spark) - 2.6))         # the spark's outline is cut out of the card
    small = aa(star(x, y, 100, 26, 15, 4, 4))
    return np.maximum(body * (1 - aa(star(x, y, 100, 26, 19, 6.5, 4))), small)


def hammer_icon(x, y):
    """a smith's hammer leaning to the right"""
    c, s = math.cos(math.radians(-40)), math.sin(math.radians(-40))
    # rotate the plane about the middle
    u = (x - 64) * c - (y - 64) * s + 64
    v = (x - 64) * s + (y - 64) * c + 64
    head = sd_rrect(u, v, 64, 36, 34, 14, 4)
    face = sd_rrect(u, v, 98, 36, 6, 18, 3)
    handle = sd_rrect(u, v, 64, 78, 7, 40, 5)
    out = np.maximum.reduce([aa(head), aa(face), aa(handle)])
    return out


def petal(x, y, bx, by, tx, ty, wide):
    """a pointed petal from a base point to a tip: the union of discs along the axis, widest a third of the way up"""
    out = np.zeros_like(x)
    n = 24
    for i in range(n + 1):
        t = i / n
        cx, cy = bx + (tx - bx) * t, by + (ty - by) * t
        r = wide * math.sin(math.pi * min(1.0, t * 1.25 + 0.06)) * (1 - t) ** 0.35
        if r < 1.2:
            continue
        out = np.maximum(out, aa(np.hypot(x - cx, y - cy) - r))
    return out


def lotus_icon(x, y):
    """the wildcards' mark beside the coins: a lotus of five petals over a shallow bowl"""
    bx, by = 64, 98
    out = np.zeros_like(x)
    for ang, length, wide in ((-56, 60, 13), (56, 60, 13), (-28, 74, 14.5), (28, 74, 14.5), (0, 86, 16)):
        a = math.radians(ang)
        tx, ty = bx + length * math.sin(a), by - length * math.cos(a)
        p = petal(x, y, bx, by, tx, ty, wide)
        # a dark seam between the petals so each reads on its own
        seam = petal(x, y, bx, by, tx, ty, wide + 3.4) - p
        out = np.maximum(out * (1 - seam), p)
    bowl = sd_poly(x, y, [(22, 100), (106, 100), (90, 116), (38, 116)])
    out = np.maximum(out * (1 - aa(bowl - 3)), aa(bowl))
    return out


def icons():
    make_ui.icon('wildcard', wildcard_icon)
    make_ui.icon('hammer', hammer_icon)
    make_ui.icon('lotus', lotus_icon)


def face():
    """the wildcard's card face: a luminous rounded card, a frame line, rays and a large spark"""
    w, h = 400, 560
    x, y = grid(w, h)
    cx, cy = w / 2, h / 2 - 20
    im = blank(w, h)
    card = sd_rrect(x, y, cx, h / 2, w / 2 - 4, h / 2 - 4, 26)
    r = np.hypot((x - cx) / w, (y - cy) / h)
    shade = np.clip(1.0 - r * 1.25, 0.28, 1.0)
    im[..., :3] = shade[..., None]
    im[..., 3] = aa(card)
    # rays from the middle
    ang = np.arctan2(y - cy, x - cx)
    rays = (0.5 + 0.5 * np.cos(ang * 16)) ** 6 * np.clip(1 - r * 1.6, 0, 1)
    im = over(im, (1, 1, 1), rays * 0.35 * aa(card))
    # an inner frame line and a second one, thinner
    frame = sd_rrect(x, y, cx, h / 2, w / 2 - 22, h / 2 - 22, 16)
    im = over(im, (1, 1, 1), make_ui.stroke(frame, 4) * 0.9)
    frame2 = sd_rrect(x, y, cx, h / 2, w / 2 - 32, h / 2 - 32, 12)
    im = over(im, (0.55, 0.55, 0.55), make_ui.stroke(frame2, 1.6) * 0.8)
    # a ring and the spark
    ring = np.hypot(x - cx, y - cy) - 112
    im = over(im, (1, 1, 1), make_ui.stroke(ring, 5) * 0.85)
    im = over(im, (1, 1, 1), make_ui.stroke(np.hypot(x - cx, y - cy) - 124, 1.5) * 0.6)
    glow = np.exp(-((x - cx) ** 2 + (y - cy) ** 2) / (2 * 70 ** 2))
    im = over(im, (1, 1, 1), glow * 0.55)
    sp = star(x, y, cx, cy, 96, 22, 4)
    im = over(im, (0.25, 0.25, 0.25), aa(sp - 6) * 0.6)     # a dark edge so the spark reads on the light middle
    im = over(im, (1, 1, 1), aa(sp))
    sp2 = star(x, y, cx, cy, 62, 12, 4, math.pi / 4)
    im = over(im, (1, 1, 1), aa(sp2) * 0.75)
    # a band for the name at the foot
    band = sd_rrect(x, y, cx, h - 92, w / 2 - 46, 30, 10)
    im = over(im, (0.08, 0.08, 0.08), aa(band) * 0.55)
    im = over(im, (1, 1, 1), make_ui.stroke(band, 2) * 0.7)
    im[..., 3] *= aa(card)
    make_ui.save(im, 'wildcard_face.png', (1, 1, 1))


if __name__ == '__main__':
    icons()
    face()
