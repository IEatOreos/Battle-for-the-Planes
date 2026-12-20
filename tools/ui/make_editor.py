# Draws the art of the deck editor: white marble, fluted columns, a cornice with dentils, the arched
# niche of the commander, gilded trim and the editor's icons. Everything is drawn from formulas here
# (original art, CC0, nothing copied), with the helpers of make_ui.py.
# Usage: python3 make_editor.py <out_dir/>      (writes PNGs for client-unity/Assets/Resources/UI)
#
# NOTE: since the Astral Archive skin, the ed_ pictures in Resources/UI are the designer's (night-blue stone, gold
# trim, starlit Done plate). Write this script's output somewhere else; copying it over Resources/UI would undo the skin.
#
# All "ed_" pictures are drawn at 2 pixels per layout unit (the menu art is 1:1), so the fine stone
# work stays crisp on large screens; UIKit.cs (Skin) knows this from the name. Sizes and slice borders
# are repeated in UIKit.cs (Skin.EdBorders) and DeckBuilderKit.cs; keep them in step.
import sys, math, numpy as np
import make_ui
from make_ui import f32, TAU, grid, aa, sd_rrect, sd_seg, sd_poly, over, blank, save, brass_grad, noise, BRASS, BRASS_HI, BRASS_LO

S = 2
STONE = np.array([0.930, 0.918, 0.895], f32)       # lit marble
STONE_SH = np.array([0.640, 0.640, 0.700], f32)    # marble in shade (cool, like stone at night)
VEIN = np.array([0.50, 0.50, 0.58], f32)
DEEP = np.array([0.050, 0.055, 0.120], f32)        # the dark between the stones
INK = np.array([0.03, 0.03, 0.07], f32)

def norm(a):
    return (a - a.min()) / max(1e-6, float(a.max() - a.min()))

def marble_rgb(w, h, seed=11, tile=True, grain=1.0, wide=1):
    """white marble with soft grey veins running on a slant; seamless (the noise wraps and the veins
    make a whole number of turns across the picture)"""
    x, y = grid(w, h)
    n1 = norm(noise(w, h, seed, 40 * grain)); n2 = norm(noise(w, h, seed + 1, 13 * grain)); n3 = norm(noise(w, h, seed + 2, 2.5))
    n4 = norm(noise(w, h, seed + 3, 64 * grain)); n5 = norm(noise(w, h, seed + 4, 5.0))
    warp = (n1 - 0.5) * 9.0 + (n2 - 0.5) * 2.6 + (n5 - 0.5) * 0.5
    veins = np.zeros((h, w), f32)
    # (turns across, turns down, sharpness, strength): a few bold veins, then finer ones crossing them
    for i, (ax, ay, sharp, st) in enumerate([(2, 3, 34.0, 0.62), (3, 1, 60.0, 0.36), (1, -2, 90.0, 0.26)]):
        ph = TAU * (ax * wide * x / w + ay * y / h) + warp * (1.0 + 0.35 * i) + i * 1.7
        ridge = 1 - np.abs(np.sin(ph / 2))
        fade = np.clip((norm(noise(w, h, seed + 10 + i, 30 * grain)) - 0.30) * 2.4, 0, 1)      # veins come and go
        veins += st * ridge ** sharp * fade
        veins += st * 0.20 * ridge ** 5 * fade                                                 # the grey haze beside a vein
    base = 1.0 + 0.040 * (n4 - 0.5) + 0.022 * (n3 - 0.5) - 0.035 * (n1 - 0.5)
    col = STONE[None, None, :] * base[..., None]
    col = col + (VEIN - STONE)[None, None, :] * np.clip(veins, 0, 0.80)[..., None]
    col = col + np.array([0.035, 0.008, -0.05], f32) * (np.clip(n2 - 0.55, 0, 1) * 1.6)[..., None]   # a breath of ochre
    return np.clip(col, 0, 1)

def opaque(rgb):
    return np.concatenate([rgb, np.ones(rgb.shape[:2] + (1,), f32)], -1)

def marble():
    """one tile of the wall: 2048 x 512 px for 1024 x 256 units, so a long bar shows little repetition"""
    save(opaque(marble_rgb(2048, 512, wide=2)), 'ed_marble.png')

def bevel():
    """the light and shade on the edges of a marble slab; laid over the marble, 9-sliced"""
    w = h = 64; x, y = grid(w, h)
    im = blank(w, h, (1, 1, 1)); im[..., 3] = 0
    im = over(im, (1, 1, 1), np.clip(1 - y / 7.0, 0, 1) ** 1.6 * 0.85)                      # lit top edge
    im = over(im, (1, 1, 1), np.clip(1 - x / 5.0, 0, 1) ** 1.6 * 0.45)
    im = over(im, STONE_SH * 0.55, np.clip(1 - (h - y) / 9.0, 0, 1) ** 1.5 * 0.62)          # shaded bottom edge
    im = over(im, STONE_SH * 0.55, np.clip(1 - (w - x) / 6.0, 0, 1) ** 1.5 * 0.40)
    d = sd_rrect(x, y, w / 2, h / 2, w / 2, h / 2, 0.01)
    im = over(im, INK, aa(np.abs(d + 0.5) - 0.6) * 0.55)                                    # a thin joint all round
    save(im, 'ed_bevel.png', (1, 1, 1))

def cornice():
    """the moulding that crowns a wall: stretched sideways. 8 x 52 px (26 units tall), the last 12 px its shadow"""
    w, h = 8, 52; x, y = grid(w, h)
    im = blank(w, h, STONE); im[..., 3] = 0
    def band(y0, y1, top, bottom):
        t = np.clip((y - y0) / max(1e-6, (y1 - y0)), 0, 1)[..., None]
        return (np.asarray(top, f32) + (np.asarray(bottom, f32) - np.asarray(top, f32)) * t), ((y >= y0) & (y < y1)).astype(f32)
    for (y0, y1, a, b) in [
        (0, 4, BRASS_HI, BRASS),                         # gilded top fillet
        (4, 5, BRASS_LO * 0.6, BRASS_LO * 0.6),
        (5, 16, STONE * 1.04, STONE * 0.97),             # the corona: a plain lit face
        (16, 18, STONE_SH * 0.80, STONE_SH * 0.62),      # its underside
        (18, 28, STONE_SH * 0.95, STONE * 1.02),         # cyma: curves out of the shade into the light
        (28, 30, STONE * 1.06, STONE * 1.0),             # fillet
        (30, 32, STONE_SH * 0.70, STONE_SH * 0.58),
        (32, 38, STONE * 0.98, STONE * 0.90),            # bead
        (38, 40, STONE_SH * 0.62, STONE_SH * 0.50),
    ]:
        col, a_ = band(y0, y1, a, b)
        im = over(im, col, a_)
    im = over(im, (0, 0, 0.02), np.clip(1 - (y - 40) / 12.0, 0, 1) ** 1.8 * 0.55 * (y >= 40))     # shadow it casts
    save(im, 'ed_cornice.png', STONE)

def dentils():
    """a row of dentils (the small square teeth under a cornice). One tooth per 28 px; repeats sideways"""
    w, h = 28, 40; x, y = grid(w, h)
    im = blank(w, h, STONE_SH); im[..., 3] = 0
    im = over(im, STONE * 0.97, ((y < 5)).astype(f32))                                     # fillet above
    im = over(im, STONE_SH * 0.55, ((y >= 5) & (y < 6.5)).astype(f32))
    im = over(im, STONE_SH * 0.42, ((y >= 6.5) & (y < 25)).astype(f32))                    # the dark the teeth stand in
    d = sd_rrect(x, y, 9.5, 15, 7.5, 9.5, 0.8)
    t = np.clip((y - 6) / 18.0, 0, 1)[..., None]
    im = over(im, STONE * 1.03 + (STONE * 0.88 - STONE * 1.03) * t, aa(d))
    im = over(im, (1, 1, 1), aa(np.abs(x - 2.6) - 0.6) * ((y > 6.5) & (y < 24)) * 0.55)     # lit left edge of the tooth
    im = over(im, STONE_SH * 0.30, np.clip(1 - (x - 17) / 5.0, 0, 1) * (x >= 17) * ((y > 6.5) & (y < 25)) * 0.55)  # its shadow
    im = over(im, STONE * 0.94, ((y >= 25) & (y < 29)).astype(f32))                        # fillet below
    im = over(im, STONE_SH * 0.5, ((y >= 29) & (y < 30)).astype(f32))
    im = over(im, (0, 0, 0.02), np.clip(1 - (y - 30) / 10.0, 0, 1) ** 1.8 * 0.5 * (y >= 30))
    save(im, 'ed_dentils.png', STONE_SH)

def meander():
    """a Greek key band in gold, cut into dark stone. One key per 40 px; repeats sideways. 40 x 24 px"""
    P, h = 40, 24; x, y = grid(P * 3, h)
    im = blank(P * 3, h, BRASS); im[..., :3] = DEEP; im[..., 3] = 0.0
    a = np.zeros_like(x)
    for k in range(3):
        o = k * P
        pts = [(5, 17.5), (5, 6.5), (33, 6.5), (33, 17.5), (13, 17.5), (13, 12), (25, 12)]
        for (p, q) in zip(pts[:-1], pts[1:]):
            a = np.maximum(a, aa(sd_seg(x, y, p[0] + o, p[1], q[0] + o, q[1]) - 1.25))
    line = np.maximum(aa(np.abs(y - 1.5) - 0.9), aa(np.abs(y - h + 1.5) - 0.9))
    t = np.clip(y / h, 0, 1)[..., None]
    gold = BRASS_HI + (BRASS_LO * 1.3 - BRASS_HI) * t
    im = over(im, gold, np.maximum(a, line))
    save(im[:, P:2 * P], 'ed_meander.png', BRASS)

def fillet():
    """a gilded line: 8 x 8 px, stretched sideways"""
    w, h = 8, 8; x, y = grid(w, h)
    im = blank(w, h, BRASS); im[..., 3] = 0
    t = np.clip((y - 1.5) / 5.0, 0, 1)[..., None]
    im = over(im, BRASS_HI + (BRASS_LO - BRASS_HI) * t ** 1.3, ((y >= 1.5) & (y < 6.5)).astype(f32))
    im = over(im, (1, 0.97, 0.80), aa(np.abs(y - 2.4) - 0.5) * 0.8)
    im = over(im, INK, (aa(np.abs(y - 1.0) - 0.5) + aa(np.abs(y - 7.0) - 0.5)) * 0.7)
    save(im, 'ed_fillet.png', BRASS)

# ------------------------------------------------------------------ the column
SHAFT_W, SHAFT_IN = 60, 26       # picture width, half width of the shaft itself (px)

def shaft_shade(x, cx, half, flutes=7):
    """brightness across a fluted shaft lit from the upper left"""
    u = np.clip((x - cx) / half, -1, 1)
    round_ = 0.70 + 0.42 * np.sqrt(np.clip(1 - u * u, 0, 1)) * (1 - 0.34 * u) - 0.10 * (u > 0) * u
    ph = ((u + 1) / 2 * flutes) % 1.0
    groove = 0.74 + 0.32 * np.clip(np.sin(ph * math.pi), 0, 1) ** 0.7        # each flute is a hollow
    groove = groove - 0.34 * np.exp(-((ph - 0.12) / 0.10) ** 2) + 0.14 * np.exp(-((ph - 0.84) / 0.09) ** 2)
    arris = 1 - 0.0 * ph
    return np.clip(round_ * groove * arris, 0, 1.25)

def shaft():
    w, h = SHAFT_W, 8; x, y = grid(w, h)
    im = blank(w, h, STONE); im[..., 3] = 0
    sh = shaft_shade(x, w / 2, SHAFT_IN)[..., None]
    col = STONE_SH * 0.55 + (STONE * 1.06 - STONE_SH * 0.55) * np.clip(sh, 0, 1.1)
    im = over(im, col, aa(np.abs(x - w / 2) - SHAFT_IN))
    im = over(im, INK, aa(np.abs(np.abs(x - w / 2) - SHAFT_IN + 0.5) - 0.6) * 0.45)
    save(im, 'ed_shaft.png', STONE)

def stone_band(im, x, y, cx, y0, y1, half, bulge=0.0, tone=1.0, round_=1.5):
    """one horizontal member of a capital or base, lit from above and from the left"""
    cy = (y0 + y1) / 2; hh = (y1 - y0) / 2
    d = sd_rrect(x, y, cx, cy, half, hh, min(round_, hh))
    v = np.clip((y - y0) / max(1e-6, (y1 - y0)), 0, 1)
    u = np.clip((x - cx) / half, -1, 1)
    lit = (1.05 - 0.30 * v ** 1.4) if bulge == 0 else (0.70 + 0.42 * np.clip(np.sin(np.clip(v, 0, 1) * math.pi), 0, 1) ** 0.8 * (1.0 - 0.35 * (v - 0.35)))
    lit = lit * (1.0 - 0.16 * u) * tone
    col = STONE_SH * 0.5 + (STONE * 1.06 - STONE_SH * 0.5) * np.clip(lit, 0, 1.1)[..., None]
    im = over(im, col, aa(d))
    im = over(im, INK, aa(np.abs(d + 0.4) - 0.5) * 0.30)
    return im

def capital():
    """an Ionic capital: a thin abacus, two scrolls with gilded eyes, and the neck of the shaft. 96 x 64 px"""
    w, h = 96, 64; x, y = grid(w, h)
    cx = w / 2
    im = blank(w, h, STONE); im[..., 3] = 0
    # neck of the shaft, with a bead
    sh = shaft_shade(x, cx, SHAFT_IN)[..., None]
    neck = aa(np.abs(x - cx) - SHAFT_IN) * ((y >= 34)).astype(f32)
    im = over(im, STONE_SH * 0.55 + (STONE * 1.06 - STONE_SH * 0.55) * np.clip(sh, 0, 1.1), neck)
    im = over(im, (0, 0, 0.03), neck * np.clip(1 - (y - 40) / 12.0, 0, 1) * 0.45)          # shade under the scrolls
    im = stone_band(im, x, y, cx, 50, 56, SHAFT_IN + 3, bulge=1)
    # the cushion between the scrolls
    im = stone_band(im, x, y, cx, 14, 36, 33, bulge=1, tone=0.98)
    for k in range(-2, 3):                                                                  # egg-and-dart, simplified
        ex = cx + k * 11
        e = ((x - ex) / 4.4) ** 2 + ((y - 25) / 7.5) ** 2
        im = over(im, STONE * 1.05, aa((np.sqrt(e) - 1) * 4.4) * (np.abs(x - cx) < 26))
        im = over(im, STONE_SH * 0.5, aa(np.abs((np.sqrt(e) - 1) * 4.4 - 1.3) - 0.6) * 0.55 * (np.abs(x - cx) < 27))
    # the scrolls
    for s in (-1, 1):
        vx, vy, R = cx + s * 31, 27, 15.5
        dx, dy = (x - vx) * s, y - vy                      # mirrored so both turn inward
        r = np.hypot(dx, dy); th = np.arctan2(dy, dx)
        u = dx / R; v = dy / R
        lit = 0.86 + 0.20 * np.sqrt(np.clip(1 - (r / R) ** 2, 0, 1)) - 0.16 * v - 0.10 * u * s
        col = STONE_SH * 0.5 + (STONE * 1.06 - STONE_SH * 0.5) * np.clip(lit, 0, 1.1)[..., None]
        im = over(im, col, aa(r - R))
        pitch = 5.4
        sp = (r - (th + math.pi) / TAU * pitch) % pitch
        groove = aa(np.abs(sp - pitch / 2) - 0.75) * aa(r - R + 1.2) * (r > 3.6)
        im = over(im, STONE_SH * 0.42, groove * 0.70)
        im = over(im, (1, 1, 1), aa(np.abs(sp - pitch / 2 - 1.35) - 0.5) * aa(r - R + 1.2) * (r > 3.6) * 0.45)
        im = over(im, INK, aa(np.abs(r - R + 0.4) - 0.5) * 0.35)
        im = over(im, BRASS_LO, aa(r - 4.2)); im = over(im, BRASS_HI, aa(r - 3.0))          # the eye
        im = over(im, (1, 1, 0.9), aa(np.hypot(dx + 1.0, dy + 1.0) - 1.0) * 0.8)
    # abacus on top, with a gilded line
    im = stone_band(im, x, y, cx, 2, 12, 46, tone=1.02, round_=1.0)
    im = over(im, BRASS, ((np.abs(y - 6.8) < 0.9) & (np.abs(x - cx) < 43)).astype(f32) * 0.9)
    save(im, 'ed_capital.png', STONE)

def base():
    """an Attic base: two rounds with a hollow between them, on a square plinth. 96 x 44 px"""
    w, h = 96, 44; x, y = grid(w, h)
    cx = w / 2
    im = blank(w, h, STONE); im[..., 3] = 0
    sh = shaft_shade(x, cx, SHAFT_IN)[..., None]
    im = over(im, STONE_SH * 0.55 + (STONE * 1.06 - STONE_SH * 0.55) * np.clip(sh, 0, 1.1), aa(np.abs(x - cx) - SHAFT_IN) * (y < 6))
    im = stone_band(im, x, y, cx, 4, 13, SHAFT_IN + 5, bulge=1)
    im = stone_band(im, x, y, cx, 13, 19, SHAFT_IN + 2, tone=0.62)                          # the hollow, in shade
    im = stone_band(im, x, y, cx, 19, 30, SHAFT_IN + 10, bulge=1)
    im = stone_band(im, x, y, cx, 30, 43, 46, tone=0.98, round_=1.0)
    save(im, 'ed_base.png', STONE)

def curve_column():
    """the little column of the mana curve chart: 24 x 48 px, sliced so the shaft stretches (top 12, bottom 8)"""
    w, h = 24, 48; x, y = grid(w, h)
    cx = w / 2
    im = blank(w, h, STONE); im[..., 3] = 0
    sh = shaft_shade(x, cx, 8, 3)[..., None]
    im = over(im, STONE_SH * 0.55 + (STONE * 1.06 - STONE_SH * 0.55) * np.clip(sh, 0, 1.1), aa(np.abs(x - cx) - 8) * ((y > 8) & (y < 42)))
    im = stone_band(im, x, y, cx, 1, 6, 11.5, tone=1.02, round_=1.0)
    im = stone_band(im, x, y, cx, 6, 11, 9.5, bulge=1)
    im = stone_band(im, x, y, cx, 41, 47, 11.5, tone=0.96, round_=1.0)
    im = over(im, BRASS, ((np.abs(y - 3.4) < 0.8) & (np.abs(x - cx) < 10)).astype(f32) * 0.9)
    save(im, 'ed_curvecol.png', STONE)

# ------------------------------------------------------------------ the commander's niche
def niche(name, wu, hu=120):
    """an arched opening in a marble wall, with a gilded rim and a keystone; the commander's art shows
    through it. wu x hu layout units."""
    w, h = wu * S, hu * S; x, y = grid(w, h)
    cx = w / 2
    m = 9 * S                          # stone left and right of the opening
    top, sill = 9 * S, h - 7 * S       # crown of the arch, top of the sill
    rise = 20 * S
    half = w / 2 - m
    R = (half * half + rise * rise) / (2 * rise)             # circle through the springing points and the crown
    arc = np.hypot(x - cx, y - (top + R)) - R                # < 0 below the arch line
    d = np.maximum.reduce([arc, np.abs(x - cx) - half, y - sill])    # < 0 inside the opening
    stone = marble_rgb(w, h, seed=5 + wu, tile=False, grain=0.8)
    shade = 1.0 - 0.10 * np.clip(y / h, 0, 1)
    im = opaque(stone * shade[..., None])
    im[..., 3] = 1 - aa(d)                                  # the opening itself is clear
    # the reveal: dark just inside the opening, deeper under the arch
    inner = np.clip(1 - (-d) / (9.0 * S), 0, 1) ** 1.7 * aa(d)
    im = over(im, (0, 0, 0.02), inner * 0.78 * np.clip(1.25 - (y - top) / (h * 0.8), 0.35, 1))
    # voussoir joints fanning from the arch, and one course line
    ang = np.arctan2(y - (top + R), x - cx)
    span = math.asin(min(1.0, half / R))
    k = (ang + math.pi / 2) / (span / 4.5)
    joint = aa(np.abs(k - np.round(k)) * (span / 4.5) * (R + 6 * S) - 0.7) * (d > 0) * (d < 13 * S) * (y < top + rise + 4 * S)
    im = over(im, STONE_SH * 0.55, joint * 0.40)
    im = over(im, STONE_SH * 0.55, aa(np.abs(d - 13 * S) - 0.7) * 0.42 * (y < sill))
    # gilded rim round the opening
    rim = aa(np.abs(d - 1.6 * S) - 1.1 * S)
    im = over(im, brass_grad(x, y, w, h), rim)
    im = over(im, (1, 0.97, 0.82), aa(np.abs(d - 2.2 * S) - 0.5) * 0.55 * np.clip(1.2 - y / h * 1.4, 0, 1))
    im = over(im, INK, (aa(np.abs(d - 0.3 * S) - 0.6) + aa(np.abs(d - 2.9 * S) - 0.6)) * 0.6)
    # keystone
    kw0, kw1, k0, k1 = 9 * S, 6.5 * S, 1 * S, top + 5 * S
    key = sd_poly(x, y, [(cx - kw0, k0), (cx + kw0, k0), (cx + kw1, k1), (cx - kw1, k1)])
    im = over(im, STONE * 1.04, aa(key))
    im = over(im, INK, aa(np.abs(key) - 0.6) * 0.5)
    dd = np.abs(x - cx) + np.abs(y - (k0 + k1) / 2) - 3.4 * S
    im = over(im, BRASS_LO, aa(dd - 1.2)); im = over(im, BRASS_HI, aa(dd))
    # sill: lit top edge, and the slab's outer joint
    im = over(im, (1, 1, 1), aa(np.abs(y - sill - 1.2) - 0.8) * 0.75 * (np.abs(x - cx) < half + 4 * S))
    edge = sd_rrect(x, y, w / 2, h / 2, w / 2, h / 2, 0.01)
    im = over(im, (1, 1, 1), np.clip(1 - y / 5.0, 0, 1) * 0.6 * (d > 0))
    im = over(im, INK, aa(np.abs(edge + 0.5) - 0.6) * 0.5)
    save(im, name)

# ------------------------------------------------------------------ small parts (9-sliced)
def plate():
    """a small stone tablet, white so the game tints it: list rows, chips, tabs. 48 px, border 12"""
    w = h = 48; x, y = grid(w, h)
    im = blank(w, h)
    d = sd_rrect(x, y, w / 2, h / 2, w / 2 - 1, h / 2 - 1, 7)
    v = (1.0 - 0.14 * (y / h))[..., None]
    im = over(im, np.repeat(v, 3, -1), aa(d))
    im = over(im, (1.3, 1.3, 1.3), aa(np.abs(d + 1.6) - 0.6) * np.clip(1 - y / (h * 0.5), 0, 1) * 0.55)
    im = over(im, (0, 0, 0), aa(np.abs(d + 1.4) - 0.6) * np.clip((y - h * 0.55) / (h * 0.45), 0, 1) * 0.30)
    im[..., 3] = aa(d)
    save(im, 'ed_plate.png', (1, 1, 1))

def inset():
    """a field cut into the stone: the search box, the wells of the lists. 64 px, border 16"""
    w = h = 64; x, y = grid(w, h)
    im = blank(w, h, DEEP); im[..., 3] = 0
    d = sd_rrect(x, y, w / 2, h / 2 - 1, w / 2 - 1, h / 2 - 2, 9)
    im = over(im, (1, 1, 1), aa(sd_rrect(x, y, w / 2, h / 2 + 0.6, w / 2 - 1, h / 2 - 2, 9)) * 0.55)   # lit lower lip
    im = over(im, DEEP * 0.9, aa(d))
    im = over(im, (0, 0, 0), aa(d) * np.clip(1 - (-d) / 11.0, 0, 1) ** 1.5 * np.clip(1.15 - y / h * 1.3, 0, 1) * 0.75)
    im = over(im, INK, aa(np.abs(d + 0.5) - 0.6) * 0.8)
    save(im, 'ed_inset.png', DEEP)

def card():
    """the body of a card drawn by the game itself while its picture loads. 96 px, border 26"""
    w = h = 96; x, y = grid(w, h)
    im = blank(w, h, (0.07, 0.07, 0.09)); im[..., 3] = 0
    d = sd_rrect(x, y, w / 2, h / 2, w / 2 - 0.5, h / 2 - 0.5, 19)
    im = over(im, (0.060, 0.062, 0.085), aa(d))
    im = over(im, (0.30, 0.31, 0.38), aa(np.abs(d + 1.0) - 0.6) * 0.8)
    save(im, 'ed_card.png', (0.06, 0.062, 0.085))

def cloud():
    """mist that stands in for a card's illustration until Scryfall's picture arrives (tinted in the card's color)"""
    w, h = 256, 192; x, y = grid(w, h)
    a = norm(noise(w, h, 21, 26)); b = norm(noise(w, h, 22, 9)); c = norm(noise(w, h, 23, 3))
    v = 0.30 + 0.55 * (a * 0.6 + b * 0.3 + c * 0.1) + 0.18 * np.exp(-(((x - w * 0.5) / (w * 0.42)) ** 2 + ((y - h * 0.55) / (h * 0.5)) ** 2))
    v = v * (0.72 + 0.28 * np.clip(1 - np.hypot((x - w / 2) / (w / 2), (y - h / 2) / (h / 2)) ** 2 * 0.6, 0, 1))
    save(opaque(np.repeat(np.clip(v, 0, 1)[..., None], 3, -1)), 'ed_cloud.png')

def medallion():
    """a round marble boss with a gilded ring: the page arrows. 128 px"""
    w = h = 128; x, y = grid(w, h)
    cx = cy = w / 2; r = np.hypot(x - cx, y - cy)
    im = blank(w, h, STONE); im[..., 3] = 0
    im = over(im, (0, 0, 0.02), np.clip(1 - (r - 50) / 12.0, 0, 1) ** 2 * 0.55 * (r > 44))       # soft shadow
    stone = marble_rgb(w, h, seed=31, tile=False, grain=0.5)
    nz = np.sqrt(np.clip(1 - (r / 52) ** 2, 0, 1))
    lit = 0.80 + 0.22 * nz - 0.16 * (x - cx) / 52 - 0.20 * (y - cy) / 52
    im = over(im, stone * np.clip(lit, 0, 1.12)[..., None], aa(r - 52))
    ang = np.arctan2(y - cy, x - cx)
    glit = np.clip(0.55 - 0.5 * np.cos(ang - math.radians(225)), 0, 1)[..., None]
    im = over(im, BRASS_LO + (BRASS_HI - BRASS_LO) * glit, aa(np.abs(r - 47) - 2.6))
    im = over(im, INK, (aa(np.abs(r - 43.8) - 0.6) + aa(np.abs(r - 50.2) - 0.6)) * 0.6)
    im = over(im, INK, aa(np.abs(r - 52) - 0.6) * 0.5)
    save(im, 'ed_medallion.png', STONE)

# ------------------------------------------------------------------ icons (white, tintable, 128 px)
def icons():
    icon, stroke = make_ui.icon, make_ui.stroke
    seg = lambda x, y, a, b, c, d, wd: aa(sd_seg(x, y, a, b, c, d) - wd)
    mx = lambda *a: np.maximum.reduce(list(a))
    def nxt(x, y): return mx(seg(x, y, 50, 28, 86, 64, 6), seg(x, y, 86, 64, 50, 100, 6))
    def plus(x, y): return mx(seg(x, y, 30, 64, 98, 64, 7), seg(x, y, 64, 30, 64, 98, 7))
    def minus(x, y): return seg(x, y, 30, 64, 98, 64, 7)
    def filt(x, y):       # three sliders
        out = np.zeros_like(x)
        for (yy, kx) in [(34, 84), (64, 46), (94, 72)]:
            out = mx(out, seg(x, y, 22, yy, 106, yy, 3.6) * (1 - aa(np.hypot(x - kx, y - yy) - 14)), stroke(np.hypot(x - kx, y - yy) - 10, 6))
        return out
    def undo(x, y, flip=False):
        if flip: x = 128 - x
        r = np.hypot(x - 80, y - 68)
        bend = stroke(r - 24, 9) * (x >= 80)
        return mx(seg(x, y, 30, 44, 80, 44, 4.5), bend, seg(x, y, 80, 92, 46, 92, 4.5), seg(x, y, 24, 44, 46, 24, 4.5), seg(x, y, 24, 44, 46, 64, 4.5))
    def redo(x, y): return undo(x, y, True)
    def trash(x, y):
        lid = mx(seg(x, y, 28, 36, 100, 36, 4.6), aa(sd_rrect(x, y, 64, 26, 14, 6, 3)) * (1 - aa(sd_rrect(x, y, 64, 28, 8, 4, 2))))
        can = aa(sd_poly(x, y, [(36, 46), (92, 46), (86, 108), (42, 108)]) - 3)
        slots = mx(seg(x, y, 54, 58, 55, 96, 2.6), seg(x, y, 74, 58, 73, 96, 2.6))
        return mx(lid, can * (1 - slots))
    def lst(x, y):
        out = np.zeros_like(x)
        for yy in (36, 64, 92):
            out = mx(out, aa(np.hypot(x - 28, y - yy) - 6.5), seg(x, y, 48, yy, 104, yy, 5))
        return out
    def table(x, y):      # piles of cards side by side
        out = np.zeros_like(x)
        for i, (hh) in enumerate((70, 50, 84)):
            cxp = 30 + i * 34
            out = mx(out, aa(sd_rrect(x, y, cxp, 24 + hh / 2, 12, hh / 2, 3)))
            for k in range(1, int(hh // 16)):
                out = out * (1 - aa(np.abs(y - (24 + k * 16)) - 1.4) * (np.abs(x - cxp) < 13))
        return out
    def stats(x, y):
        out = seg(x, y, 20, 106, 108, 106, 3.5)
        for (cxp, hh) in [(36, 34), (64, 66), (92, 48)]:
            out = mx(out, aa(sd_rrect(x, y, cxp, 98 - hh / 2, 10, hh / 2, 2.5)))
        return out
    def crown(x, y):
        body = aa(sd_poly(x, y, [(24, 92), (18, 40), (44, 64), (64, 28), (84, 64), (110, 40), (104, 92)]) - 2)
        band = aa(sd_rrect(x, y, 64, 102, 42, 5.5, 2.5))
        jewels = mx(aa(np.hypot(x - 18, y - 36) - 6), aa(np.hypot(x - 64, y - 24) - 6.5), aa(np.hypot(x - 110, y - 36) - 6))
        return mx(body, band, jewels)
    def land(x, y):
        a = aa(sd_poly(x, y, [(10, 104), (50, 32), (70, 68), (84, 50), (118, 104)]) - 2)
        snow = aa(sd_poly(x, y, [(50, 32), (60, 50), (52, 46), (46, 54), (40, 50)]) - 0.5)
        return a * (1 - snow * 0.0)
    def more(x, y): return mx(*[aa(np.hypot(x - cxp, y - 64) - 9) for cxp in (30, 64, 98)])
    def copy(x, y):
        back = stroke(sd_rrect(x, y, 54, 52, 26, 32, 6), 7) * (1 - aa(sd_rrect(x, y, 76, 76, 30, 36, 6)))
        return mx(back, aa(sd_rrect(x, y, 76, 76, 26, 32, 6)))
    def imp(x, y):        # an arrow dropping into a tray
        arrow = mx(seg(x, y, 64, 18, 64, 70, 6), seg(x, y, 40, 50, 64, 74, 6), seg(x, y, 88, 50, 64, 74, 6))
        tray = mx(seg(x, y, 22, 82, 22, 104, 5.5), seg(x, y, 22, 104, 106, 104, 5.5), seg(x, y, 106, 104, 106, 82, 5.5))
        return mx(arrow, tray)
    def exp(x, y):        # an arrow rising out of a tray
        arrow = mx(seg(x, y, 64, 22, 64, 74, 6), seg(x, y, 40, 44, 64, 20, 6), seg(x, y, 88, 44, 64, 20, 6))
        tray = mx(seg(x, y, 22, 82, 22, 104, 5.5), seg(x, y, 22, 104, 106, 104, 5.5), seg(x, y, 106, 104, 106, 82, 5.5))
        return mx(arrow, tray)
    def swap(x, y):
        top = mx(seg(x, y, 24, 44, 100, 44, 5.5), seg(x, y, 80, 24, 102, 44, 5.5), seg(x, y, 80, 64, 102, 44, 5.5))
        bot = mx(seg(x, y, 28, 86, 104, 86, 5.5), seg(x, y, 48, 66, 26, 86, 5.5), seg(x, y, 48, 106, 26, 86, 5.5))
        return mx(top, bot)
    def pencil(x, y):
        ca, sa = math.cos(-math.pi / 4), math.sin(-math.pi / 4)
        lx = (x - 64) * ca + (y - 64) * sa; ly = -(x - 64) * sa + (y - 64) * ca
        body = aa(sd_rrect(lx, ly, 6, 0, 34, 11, 3))
        tip = aa(sd_poly(lx, ly, [(-32, -11), (-32, 11), (-54, 0)]) - 1)
        gap = aa(np.abs(lx + 30) - 2.0)
        return mx(body, tip) * (1 - gap * 0.9)
    def warn(x, y):
        tri = aa(sd_poly(x, y, [(64, 16), (116, 106), (12, 106)]) - 5)
        mark = mx(aa(sd_rrect(x, y, 64, 62, 5.5, 20, 4)), aa(np.hypot(x - 64, y - 94) - 6.5))
        return tri * (1 - mark)
    def grid_(x, y):
        out = np.zeros_like(x)
        for i in range(3):
            for j in range(2):
                out = mx(out, aa(sd_rrect(x, y, 30 + i * 34, 40 + j * 48, 12, 19, 3.5)))
        return out
    def save_(x, y):      # a seal: disc with a check cut out
        r = np.hypot(x - 64, y - 64)
        chk = mx(seg(x, y, 40, 66, 56, 82, 6), seg(x, y, 56, 82, 90, 46, 6))
        return aa(r - 48) * (1 - chk)
    # card types, in our own shapes
    def t_creature(x, y):     # three claw marks
        out = np.zeros_like(x)
        for k, (x0, top, bot) in enumerate([(34, 30, 92), (62, 22, 104), (90, 30, 92)]):
            for t in np.linspace(0, 1, 26):
                yy = top + (bot - top) * t; xx = x0 + 10 * math.sin(t * 2.2) - 6 * t
                out = mx(out, aa(np.hypot(x - xx, y - yy) - (2.0 + 7.5 * math.sin(t * math.pi) ** 0.8)))
        return out
    def t_instant(x, y): return aa(sd_poly(x, y, [(74, 12), (32, 70), (58, 70), (48, 116), (98, 52), (70, 52)]) - 2)
    def t_sorcery(x, y):      # a flame
        out = np.zeros_like(x)
        for t in np.linspace(0, 1, 40):
            yy = 110 - 92 * t; xx = 64 + 12 * math.sin(t * 5.0) * (t ** 1.2)
            out = mx(out, aa(np.hypot(x - xx, y - yy) - 30 * (1 - t) ** 0.75 * (0.35 + 0.65 * min(1, t * 6 + 0.55))))
        hole = np.zeros_like(x)
        for t in np.linspace(0, 1, 20):
            yy = 104 - 40 * t; xx = 64 + 4 * math.sin(t * 4.0)
            hole = mx(hole, aa(np.hypot(x - xx, y - yy) - 13 * (1 - t) ** 0.8))
        return out * (1 - hole * 0.85)
    def t_artifact(x, y):     # a goblet
        cup = aa(sd_poly(x, y, [(30, 20), (98, 20), (88, 54), (72, 66), (56, 66), (40, 54)]) - 3)
        stem = aa(sd_rrect(x, y, 64, 82, 6, 16, 3))
        foot = aa(sd_poly(x, y, [(40, 108), (88, 108), (76, 96), (52, 96)]) - 3)
        return mx(cup, stem, foot)
    def t_enchant(x, y):      # sparkles
        def star(cx, cy, R):
            dx, dy = np.abs(x - cx) / R, np.abs(y - cy) / R
            return aa((dx ** 0.62 + dy ** 0.62 - 1) * R * 0.5)
        return mx(star(54, 70, 44), star(98, 30, 20), star(100, 100, 13))
    def t_walker(x, y):       # a cloaked figure
        head = aa(np.hypot(x - 64, y - 34) - 17)
        cloak = aa(sd_poly(x, y, [(64, 52), (92, 64), (104, 112), (24, 112), (36, 64)]) - 4)
        return mx(head, cloak) * (1 - seg(x, y, 64, 70, 64, 112, 2.2))
    def t_land(x, y): return land(x, y)
    def t_multi(x, y):        # three overlapping rings
        return mx(*[stroke(np.hypot(x - cxp, y - cyp) - 24, 8) for (cxp, cyp) in [(64, 42), (42, 80), (86, 80)]])
    for n, f in [('next', nxt), ('plus', plus), ('minus', minus), ('filter', filt), ('undo', undo), ('redo', redo), ('trash', trash),
                 ('list', lst), ('table', table), ('stats', stats), ('crown', crown), ('land', land), ('more', more), ('copy', copy),
                 ('import', imp), ('export', exp), ('swap', swap), ('pencil', pencil), ('warn', warn), ('grid', grid_), ('seal', save_),
                 ('t_creature', t_creature), ('t_instant', t_instant), ('t_sorcery', t_sorcery), ('t_artifact', t_artifact),
                 ('t_enchantment', t_enchant), ('t_walker', t_walker), ('t_land', t_land), ('t_multi', t_multi)]:
        icon(n, f)

if __name__ == '__main__':
    marble(); bevel(); cornice(); dentils(); meander(); fillet(); shaft(); capital(); base(); curve_column()
    niche('ed_niche.png', 404); niche('ed_niche_half.png', 198)
    plate(); inset(); card(); cloud(); medallion(); icons()
