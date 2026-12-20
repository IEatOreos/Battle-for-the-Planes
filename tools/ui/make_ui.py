# Draws the interface art for Battle for the Planes: frames, buttons, glows, gems, icons, the card back
# and the emblem. Everything is drawn from formulas here (original art, CC0, nothing copied).
# Usage: python3 make_ui.py <out_dir/>      (writes PNGs for client-unity/Assets/Resources/UI)
import sys, math, numpy as np
from PIL import Image
from scipy import ndimage as ndi
OUT = sys.argv[1] if len(sys.argv) > 1 else './'
f32 = np.float32
TAU = 2 * math.pi

BRASS_HI = np.array([0.96, 0.84, 0.56], f32); BRASS = np.array([0.84, 0.69, 0.38], f32); BRASS_LO = np.array([0.50, 0.37, 0.16], f32)
TEAL = np.array([0.36, 0.90, 0.84], f32); INDIGO_HI = np.array([0.125, 0.145, 0.30], f32); INDIGO_LO = np.array([0.05, 0.058, 0.135], f32)

def grid(w, h):
    y, x = np.mgrid[0:h, 0:w].astype(f32) + 0.5
    return x, y
def aa(d): return np.clip(0.5 - d, 0, 1)
def sd_rrect(x, y, cx, cy, hw, hh, r):
    qx = np.abs(x - cx) - (hw - r); qy = np.abs(y - cy) - (hh - r)
    return np.hypot(np.maximum(qx, 0), np.maximum(qy, 0)) + np.minimum(np.maximum(qx, qy), 0) - r
def sd_seg(x, y, x0, y0, x1, y1):
    vx, vy = x1 - x0, y1 - y0
    t = np.clip(((x - x0) * vx + (y - y0) * vy) / (vx * vx + vy * vy + 1e-9), 0, 1)
    return np.hypot(x - x0 - t * vx, y - y0 - t * vy)
def sd_poly(x, y, pts):
    """signed distance to a convex or concave polygon (negative inside)"""
    d = np.full(x.shape, 1e9, f32); inside = np.zeros(x.shape, bool)
    n = len(pts)
    for i in range(n):
        x0, y0 = pts[i]; x1, y1 = pts[(i + 1) % n]
        d = np.minimum(d, sd_seg(x, y, x0, y0, x1, y1))
        cond = ((y0 <= y) & (y1 > y)) | ((y1 <= y) & (y0 > y))
        with np.errstate(divide='ignore', invalid='ignore'):
            xi = x0 + (y - y0) * (x1 - x0) / (y1 - y0 + 1e-12)
        inside ^= cond & (x < xi)
    return np.where(inside, -d, d)
def over(dst, col, a):
    """composite a colour (3,) or image with alpha a over dst (h, w, 4 premult-free)"""
    a = np.clip(a, 0, 1)[..., None]
    col = np.broadcast_to(np.asarray(col, f32), dst[..., :3].shape)
    out_a = a + dst[..., 3:4] * (1 - a)
    rgb = (col * a + dst[..., :3] * dst[..., 3:4] * (1 - a)) / np.maximum(out_a, 1e-6)
    return np.concatenate([rgb, out_a], -1)
def blank(w, h, col=(1, 1, 1)):
    im = np.zeros((h, w, 4), f32); im[..., :3] = col
    return im
def save(im, name, bleed=None):
    im = np.clip(im, 0, 1)
    if bleed is not None:                      # colour under fully transparent pixels (avoids dark fringes)
        im[..., :3] = np.where(im[..., 3:4] < 1 / 255.0, np.asarray(bleed, f32), im[..., :3])
    Image.fromarray((im * 255 + 0.5).astype(np.uint8), 'RGBA').save(OUT + name)
    print(name, im.shape[1], 'x', im.shape[0])
def brass_grad(x, y, w, h):
    """brass lit from the upper left"""
    t = np.clip(((x / w) + (y / h)) / 2, 0, 1)[..., None]
    return np.where(t < 0.5, BRASS_HI + (BRASS - BRASS_HI) * (t * 2), BRASS + (BRASS_LO - BRASS) * (t * 2 - 1))
def noise(w, h, seed, s=1.0):
    r = np.random.default_rng(seed).random((h, w)).astype(f32)
    return ndi.gaussian_filter(r, s, mode='wrap')

# ------------------------------------------------------------------ panels and buttons (9-sliced)
def panel():
    w = h = 192; x, y = grid(w, h)
    im = blank(w, h, INDIGO_LO)
    d = sd_rrect(x, y, w / 2, h / 2, w / 2 - 3, h / 2 - 3, 12)
    t = (y / h)[..., None]
    fill = INDIGO_HI + (INDIGO_LO - INDIGO_HI) * t ** 0.8
    fill = fill * (0.96 + 0.08 * noise(w, h, 1, 0.8)[..., None] / 0.5 * 0.5)
    im = over(im, fill, aa(d) * 0.965)
    # inner shadow under the top edge and a faint sheen
    im = over(im, (0, 0, 0), aa(d + 3) * np.clip(1 - (-d) / 16, 0, 1) * 0.35)
    # brass edge: a bevelled 3.2 px band, then a hairline inset by 9 px
    band = aa(np.abs(d + 1.9) - 1.6)
    im = over(im, brass_grad(x, y, w, h), band)
    im = over(im, BRASS_HI, aa(np.abs(d + 0.9) - 0.45) * 0.55 * np.clip(1.3 - (x + y) / (w + h) * 2, 0, 1))
    im = over(im, (0.03, 0.03, 0.06), aa(np.abs(d + 4.0) - 0.5) * 0.7)
    hair = aa(np.abs(d + 10.5) - 0.55)
    im = over(im, BRASS, hair * 0.45)
    # corner ornaments: a small diamond with two short strokes at each corner
    for sx in (0, 1):
        for sy in (0, 1):
            cx = 18.5 if sx == 0 else w - 18.5; cy = 18.5 if sy == 0 else h - 18.5
            dd = np.abs(x - cx) + np.abs(y - cy) - 5.5
            im = over(im, INDIGO_LO, aa(dd - 2.2))
            im = over(im, BRASS_HI, aa(dd))
            im = over(im, BRASS_LO, aa(np.abs(dd + 2.5) - 0.3) * 0.5)
    save(im, 'panel.png', INDIGO_LO)

def soft(name, radius, top, bottom, rim, outline=0.0):
    """white, tintable rounded shape with a little depth"""
    w = h = 96; x, y = grid(w, h)
    im = blank(w, h)
    d = sd_rrect(x, y, w / 2, h / 2, w / 2 - 1, h / 2 - 1, radius)
    t = (y / h)[..., None]
    v = top + (bottom - top) * t
    im = over(im, np.repeat(v, 3, -1), aa(d))
    if outline: im = over(im, (outline, outline, outline), aa(np.abs(d + 0.8) - 0.8) * 0.9)
    if rim:      # a lit upper lip
        lip = aa(np.abs(d + 2.3) - 0.6) * np.clip(1 - y / (h * 0.45), 0, 1)
        im = over(im, (1.35, 1.35, 1.35), lip * rim)
        im = over(im, (0, 0, 0), aa(np.abs(d + 2.3) - 0.6) * np.clip((y - h * 0.6) / (h * 0.4), 0, 1) * rim * 0.5)
    save(im, name, (1, 1, 1))

def button_primary():
    w, h = 128, 96; x, y = grid(w, h)
    im = blank(w, h, (0.1, 0.4, 0.38))
    d = sd_rrect(x, y, w / 2, h / 2, w / 2 - 2, h / 2 - 2, 14)
    t = (y / h)[..., None]
    hi = np.array([0.24, 0.76, 0.69], f32); lo = np.array([0.05, 0.36, 0.35], f32)
    fill = hi + (lo - hi) * t ** 0.9
    im = over(im, fill, aa(d))
    im = over(im, (0.62, 1.0, 0.94), aa(d + 5) * np.clip(1 - y / (h * 0.5), 0, 1) ** 2 * 0.34)       # glassy top
    im = over(im, (0, 0.08, 0.09), aa(d + 4) * np.clip((y - h * 0.62) / (h * 0.38), 0, 1) * 0.35)
    im = over(im, brass_grad(x, y, w, h), aa(np.abs(d + 1.7) - 1.5))
    im = over(im, (0.02, 0.05, 0.06), aa(np.abs(d + 3.8) - 0.5) * 0.75)
    im = over(im, BRASS_HI, aa(np.abs(d + 0.8) - 0.4) * 0.5 * np.clip(1.2 - y / h * 1.6, 0, 1))
    save(im, 'button_primary.png', (0.1, 0.4, 0.38))

def action_button():
    """the big in-game buttons (OK, End turn, Pass): a glossy capsule in two layers. The fill is white
    and shaded, so the game tints it any colour; the rim is brass and is drawn over it untinted."""
    w = h = 96; x, y = grid(w, h)
    d = sd_rrect(x, y, w / 2, h / 2, w / 2 - 2, h / 2 - 2, 44)
    t = (y / h)[..., None]
    im = blank(w, h)
    im = over(im, np.repeat(1.0 - 0.42 * t ** 1.1, 3, -1), aa(d))                                   # lit from above
    im = over(im, (1, 1, 1), aa(d + 6) * np.clip(1 - y / (h * 0.46), 0, 1) ** 1.6 * 0.42)           # glassy top
    im = over(im, (0, 0, 0), aa(d + 3) * np.clip((y - h * 0.58) / (h * 0.42), 0, 1) ** 1.4 * 0.30)  # shade below
    im = over(im, (1, 1, 1), aa(np.abs(d + 5.5) - 0.7) * np.clip((y - h * 0.7) / (h * 0.3), 0, 1) * 0.45)  # light bouncing up
    save(im, 'action_fill.png', (1, 1, 1))
    im = blank(w, h, BRASS)
    im = over(im, (0.02, 0.03, 0.06), aa(np.abs(d + 3.9) - 0.6) * 0.55)
    im = over(im, brass_grad(x, y, w, h), aa(np.abs(d + 1.6) - 1.4))
    im = over(im, BRASS_HI, aa(np.abs(d + 0.7) - 0.4) * 0.6 * np.clip(1.2 - y / h * 1.6, 0, 1))
    save(im, 'action_rim.png', BRASS)
    # the glowing edge of the coloured pills (white, tinted a lighter shade of the pill's colour): a bright
    # outline, brighter along the top, and a band of gloss across the upper half
    im = blank(w, h)
    im = over(im, (1, 1, 1), aa(np.abs(d + 1.4) - 1.2) * (0.55 + 0.45 * np.clip(1 - y / h * 1.4, 0, 1)))
    im = over(im, (1, 1, 1), aa(d + 4) * np.clip(1 - y / (h * 0.5), 0, 1) ** 2 * 0.38)
    save(im, 'action_edge.png', (1, 1, 1))

def frame():
    w = h = 96; x, y = grid(w, h)
    im = blank(w, h, BRASS)
    d = sd_rrect(x, y, w / 2, h / 2, w / 2 - 2, h / 2 - 2, 9)
    im = over(im, (0.02, 0.02, 0.05), aa(np.abs(d + 4.6) - 1.0) * 0.8)
    im = over(im, brass_grad(x, y, w, h), aa(np.abs(d + 2.0) - 1.6))
    im = over(im, BRASS_HI, aa(np.abs(d + 1.0) - 0.4) * 0.5 * np.clip(1.3 - (x + y) / (w + h) * 2, 0, 1))
    save(im, 'frame.png', BRASS)

def shadow_and_glows():
    w = h = 128; x, y = grid(w, h)
    d = sd_rrect(x, y, w / 2, h / 2, w / 2 - 36, h / 2 - 36, 10)
    im = blank(w, h, (0, 0, 0)); im[..., 3] = np.clip(1 - d / 34, 0, 1) ** 2.2 * 0.62
    save(im, 'shadow.png', (0, 0, 0))
    im = blank(w, h); im[..., 3] = np.exp(-(np.maximum(np.abs(d) - 1.5, 0) / 9.0) ** 1.35) * np.where(d < 0, np.exp(-(-d / 7.0)), 1.0)
    save(im, 'frame_glow.png', (1, 1, 1))
    r = np.hypot(x - w / 2, y - h / 2) / (w / 2)
    im = blank(w, h); im[..., 3] = np.clip(1 - r, 0, 1) ** 2.2
    save(im, 'glow.png', (1, 1, 1))
    # vignette: dark toward the corners
    w, h = 512, 288; x, y = grid(w, h)
    r = np.hypot((x - w / 2) / (w / 2), (y - h / 2) / (h / 2) * 0.92)
    im = blank(w, h, (0.01, 0.01, 0.04)); im[..., 3] = np.clip((r - 0.45) / 0.95, 0, 1) ** 1.7 * 0.9
    save(im, 'vignette.png', (0.01, 0.01, 0.04))

def divider():
    w, h = 512, 32; x, y = grid(w, h)
    im = blank(w, h, BRASS)
    fade = np.clip(1 - np.abs(x - w / 2) / (w / 2), 0, 1) ** 0.8
    im = over(im, BRASS, aa(np.abs(y - h / 2) - 0.7) * fade * (np.abs(x - w / 2) > 26))
    dd = np.abs(x - w / 2) + np.abs(y - h / 2)
    im = over(im, BRASS_HI, aa(dd - 7)); im = over(im, BRASS_LO, aa(np.abs(dd - 4) - 0.4) * 0.6)
    for sx in (-1, 1):
        d2 = np.abs(x - w / 2 - sx * 18) + np.abs(y - h / 2)
        im = over(im, BRASS, aa(d2 - 3))
    save(im, 'divider.png', BRASS)

# ------------------------------------------------------------------ orbs, gems
def orbs():
    w = h = 256; x, y = grid(w, h)
    cx = cy = w / 2; r = np.hypot(x - cx, y - cy)
    R = 104
    im = blank(w, h)
    nz = np.sqrt(np.clip(1 - (r / R) ** 2, 0, 1))
    lam = np.clip(0.42 + 0.72 * (nz * 0.72 - (x - cx) / R * 0.30 - (y - cy) / R * 0.50), 0, 1.4)
    im = over(im, np.repeat(lam[..., None], 3, -1), aa(r - R))
    im = over(im, (0, 0, 0), aa(r - R) * np.clip((r / R) ** 6, 0, 1) * 0.55)                       # dark limb
    hl = np.exp(-(((x - cx + 34) / 40) ** 2 + ((y - cy + 46) / 24) ** 2))
    im = over(im, (1.6, 1.6, 1.6), aa(r - R) * hl * 0.5)
    save(im, 'orb.png', (1, 1, 1))
    im = blank(w, h, BRASS)
    band = aa(np.abs(r - 112) - 9)
    ang = np.arctan2(y - cy, x - cx)
    lit = np.clip(0.55 - 0.5 * np.cos(ang - math.radians(225)) * 1.0, 0, 1)[..., None]
    col = BRASS_LO + (BRASS_HI - BRASS_LO) * lit
    bevel = np.clip(1 - np.abs(r - 112) / 9, 0, 1)[..., None]
    im = over(im, col * (0.72 + 0.4 * bevel), band)
    im = over(im, (0.03, 0.03, 0.06), aa(np.abs(r - 102.5) - 0.8) * 0.8 + aa(np.abs(r - 121.5) - 0.8) * 0.8)
    for k in range(8):                                                                               # studs
        a = k * TAU / 8 + TAU / 16
        dd = np.hypot(x - cx - 112 * math.cos(a), y - cy - 112 * math.sin(a))
        im = over(im, BRASS_HI, aa(dd - 3.4)); im = over(im, BRASS_LO, aa(np.abs(dd - 3.4) - 0.5) * 0.6)
    save(im, 'orb_ring.png', BRASS)

def gem():
    w = h = 128; x, y = grid(w, h)
    cx = cy = w / 2
    im = blank(w, h)
    dd = np.abs(x - cx) + np.abs(y - cy)
    R = 58
    # four outer facets lit from the upper left, a flat table in the middle
    fac = np.select([(x < cx) & (y < cy), (x >= cx) & (y < cy), (x < cx) & (y >= cy)], [1.12, 0.92, 0.78], 0.58)
    fac = np.where(dd < R * 0.50, 0.98 - 0.14 * (x - cx + y - cy) / R, fac)
    im = over(im, np.repeat(fac[..., None], 3, -1), aa(dd - R))
    im = over(im, (0.12, 0.12, 0.14), aa(np.abs(dd - R + 1.5) - 1.5) * 0.9)                         # rim
    im = over(im, (0.2, 0.2, 0.22), aa(np.abs(dd - R * 0.50) - 0.6) * 0.5)
    for (a0, b0, a1, b1) in [(cx - R, cy, cx - R * 0.5, cy), (cx + R * 0.5, cy, cx + R, cy), (cx, cy - R, cx, cy - R * 0.5), (cx, cy + R * 0.5, cx, cy + R)]:
        im = over(im, (0.2, 0.2, 0.22), aa(sd_seg(x, y, a0, b0, a1, b1) - 0.6) * 0.45)
    hl = np.exp(-(((x - cx + 14) / 9) ** 2 + ((y - cy + 16) / 5) ** 2))
    im = over(im, (1.7, 1.7, 1.7), hl * 0.75 * aa(dd - R))
    save(im, 'gem.png', (1, 1, 1))

# ------------------------------------------------------------------ icons (white, tintable)
def icon(name, draw):
    w = h = 128; x, y = grid(w, h)
    a = np.clip(draw(x, y), 0, 1)
    im = blank(w, h); im[..., 3] = a
    save(im, 'icon_' + name + '.png', (1, 1, 1))
def stroke(d, w): return aa(np.abs(d) - w / 2)
def hourglass(x, y):
    """waiting: an hourglass, sand mostly run through"""
    caps = np.maximum(aa(sd_rrect(x, y, 64, 20, 34, 6, 3)), aa(sd_rrect(x, y, 64, 108, 34, 6, 3)))
    glass = sd_poly(x, y, [(36, 26), (92, 26), (68, 64), (92, 102), (36, 102), (60, 64)])
    shell = stroke(glass, 6)
    sand_top = aa(sd_poly(x, y, [(50, 42), (78, 42), (64, 60)]))
    sand_low = aa(sd_poly(x, y, [(64, 76), (86, 98), (42, 98)]))
    stream = aa(sd_seg(x, y, 64, 60, 64, 84) - 1.8)
    return np.maximum.reduce([caps, shell, sand_top * 0.9, sand_low * 0.9, stream * 0.9])
def skip(x, y):
    """pass until my turn: two chevrons pointing on"""
    out = np.zeros_like(x)
    for ox in (-18, 18):
        out = np.maximum.reduce([out, aa(sd_seg(x, y, 46 + ox, 34, 74 + ox, 64) - 7), aa(sd_seg(x, y, 74 + ox, 64, 46 + ox, 94) - 7)])
    return out
def icons():
    def home(x, y):
        roof = sd_poly(x, y, [(64, 20), (112, 62), (100, 62), (100, 66), (28, 66), (28, 62), (16, 62)])
        body = sd_rrect(x, y, 64, 84, 30, 22, 3)
        door = sd_rrect(x, y, 64, 92, 9, 14, 2)
        return np.maximum(aa(roof), aa(body)) * (1 - aa(door))
    def decks(x, y):
        out = np.zeros_like(x)
        for i, (ox, oy, al) in enumerate([(-14, 8, 0.45), (-4, 2, 0.7), (8, -4, 1.0)]):
            d = sd_rrect(x, y, 64 + ox, 64 + oy, 26, 36, 5)
            out = out * (1 - aa(d - 3)) + aa(d) * al
        return out
    def gear(x, y):
        r = np.hypot(x - 64, y - 64); a = np.arctan2(y - 64, x - 64)
        teeth = 40 + 9 * np.clip(np.cos(a * 8) * 3.0, -1, 1) * 0.5 + 4.5
        return aa(r - teeth) * (1 - aa(r - 17))
    def info(x, y):
        r = np.hypot(x - 64, y - 64)
        ring = stroke(r - 44, 8)
        dot = aa(np.hypot(x - 64, y - 42) - 6.5)
        stem = aa(sd_rrect(x, y, 64, 72, 5.5, 19, 3))
        return np.maximum.reduce([ring, dot, stem])
    def power(x, y):
        r = np.hypot(x - 64, y - 68); a = np.arctan2(y - 68, x - 64)
        ring = stroke(r - 38, 9) * (np.abs(a + math.pi / 2) > 0.62)
        stem = aa(sd_rrect(x, y, 64, 40, 4.6, 24, 4.5))
        return np.maximum(ring, stem)
    def play(x, y): return aa(sd_poly(x, y, [(42, 26), (102, 64), (42, 102)]) - 3)
    def search(x, y):
        r = np.hypot(x - 54, y - 54)
        return np.maximum(stroke(r - 28, 9), aa(sd_seg(x, y, 76, 76, 104, 104) - 5.5))
    def close(x, y): return np.maximum(aa(sd_seg(x, y, 34, 34, 94, 94) - 6), aa(sd_seg(x, y, 94, 34, 34, 94) - 6))
    def back(x, y): return np.maximum(aa(sd_seg(x, y, 78, 28, 42, 64) - 6), aa(sd_seg(x, y, 42, 64, 78, 100) - 6))
    def check(x, y): return np.maximum(aa(sd_seg(x, y, 28, 66, 52, 90) - 6.5), aa(sd_seg(x, y, 52, 90, 100, 38) - 6.5))
    def swords(x, y):
        out = np.zeros_like(x)
        for s in (-1, 1):
            x0, y0, x1, y1 = 64 - s * 38, 100, 64 + s * 34, 24
            blade = aa(sd_seg(x, y, 64 - s * 24, 84, x1, y1) - 4.2)
            guard = aa(sd_seg(x, y, 64 - s * 36, 72, 64 - s * 14, 94) - 3.6)
            grip = aa(sd_seg(x, y, x0, y0, 64 - s * 26, 86) - 4.6)
            out = np.maximum.reduce([out, blade, guard, grip])
        return out
    def skull_free_tomb(x, y):     # graveyard: a rounded headstone on a base
        stone = np.maximum(aa(sd_rrect(x, y, 64, 70, 26, 34, 4)), aa(np.hypot(x - 64, y - 48) - 26))
        base = aa(sd_rrect(x, y, 64, 106, 40, 7, 3))
        mark = aa(np.abs(x - 64) + np.abs(y - 60) - 12)      # a plain diamond cut into the stone
        return np.maximum(stone * (1 - mark), base)
    def exile(x, y):               # exile: a ring with a slash of light leaving it
        r = np.hypot(x - 64, y - 64); a = np.arctan2(y - 64, x - 64)
        ring = stroke(r - 36, 8) * (np.abs(((a - 0.8) + math.pi) % TAU - math.pi) > 0.5)
        ray = aa(sd_seg(x, y, 64, 64, 108, 22) - 4.5); core = aa(r - 10)
        return np.maximum.reduce([ring, ray, core])
    def library(x, y):
        out = np.zeros_like(x)
        for i in range(4):
            d = sd_rrect(x, y, 64, 34 + i * 20, 38, 6.5, 3)
            out = np.maximum(out, aa(d) * (1.0 - 0.12 * i))
        return out
    def hand(x, y):
        out = np.zeros_like(x)
        for i, ang in enumerate((-0.5, -0.17, 0.17, 0.5)):
            ca, sa = math.cos(ang), math.sin(ang)
            lx = (x - 64) * ca + (y - 120) * sa; ly = -(x - 64) * sa + (y - 120) * ca
            d = sd_rrect(lx, ly, 0, -62, 17, 27, 4)
            out = out * (1 - aa(d - 3)) + aa(d) * (0.6 + 0.13 * i)
        return out
    def arrow_up(x, y): return np.maximum.reduce([aa(sd_seg(x, y, 64, 30, 34, 62) - 6), aa(sd_seg(x, y, 64, 30, 94, 62) - 6), aa(sd_seg(x, y, 64, 34, 64, 100) - 6)])
    def arrow_down(x, y): return arrow_up(x, 128 - y)
    def pause(x, y): return np.maximum(aa(sd_rrect(x, y, 46, 64, 9, 32, 4)), aa(sd_rrect(x, y, 82, 64, 9, 32, 4)))
    def flag(x, y): return np.maximum(aa(sd_rrect(x, y, 38, 64, 4.5, 44, 3)), aa(sd_poly(x, y, [(44, 24), (100, 34), (84, 48), (100, 64), (44, 70)]) - 1))
    def opponent(x, y):            # the AI opponent: a hooded figure with two glowing eyes
        hood = np.maximum(aa(np.hypot(x - 64, y - 50) - 31), aa(sd_poly(x, y, [(36, 56), (92, 56), (100, 98), (28, 98)])))
        shoulders = aa(sd_rrect(x, y, 64, 104, 48, 14, 12))
        face = aa((np.hypot((x - 64) / 17, (y - 60) / 22) - 1) * 17)
        eyes = np.maximum(aa((np.hypot((x - 56) / 5.5, (y - 62) / 3.4) - 1) * 4), aa((np.hypot((x - 72) / 5.5, (y - 62) / 3.4) - 1) * 4))
        return np.maximum(np.maximum(hood, shoulders) * (1 - face), eyes)
    for n, f in [('opponent', opponent), ('home', home), ('decks', decks), ('settings', gear), ('about', info), ('quit', power), ('play', play), ('search', search),
                 ('close', close), ('back', back), ('check', check), ('swords', swords), ('graveyard', skull_free_tomb), ('exile', exile),
                 ('library', library), ('hand', hand), ('up', arrow_up), ('down', arrow_down), ('pause', pause), ('flag', flag),
                 ('hourglass', hourglass), ('skip', skip)]:
        icon(n, f)

# ------------------------------------------------------------------ emblem and card back
def ring_art(x, y, cx, cy, S, im, core=True):
    """the game's emblem: five planes (gems) on a brass ring around an aether core. S = outer radius."""
    r = np.hypot(x - cx, y - cy); a = np.arctan2(y - cy, x - cx)
    w = x.shape[1]; h = x.shape[0]
    if core:
        glow = np.exp(-(r / (S * 0.50)) ** 2)
        im = over(im, TEAL * 0.9, glow * 0.55)
        swirl = 0.5 + 0.5 * np.sin(a * 3 + r / S * 9.0)
        im = over(im, (0.80, 1.0, 0.98), np.exp(-(r / (S * 0.22)) ** 2) * (0.55 + 0.35 * swirl))
        # rays
        rays = np.clip(np.cos(a * 10) * 0.5 + 0.5, 0, 1) ** 6 * np.exp(-(r / (S * 0.62)) ** 2) * (r > S * 0.2)
        im = over(im, TEAL, rays * 0.35)
    lit = np.clip(0.55 - 0.5 * np.cos(a - math.radians(225)), 0, 1)[..., None]
    for R_, wd in [(S * 0.80, S * 0.055), (S * 0.62, S * 0.018), (S * 0.96, S * 0.014)]:
        band = aa(np.abs(r - R_) - wd)
        bev = np.clip(1 - np.abs(r - R_) / wd, 0, 1)[..., None]
        im = over(im, (BRASS_LO + (BRASS_HI - BRASS_LO) * lit) * (0.7 + 0.4 * bev), band)
        im = over(im, (0.02, 0.02, 0.05), aa(np.abs(r - R_ - wd - 0.8) - 0.7) * 0.6 + aa(np.abs(r - R_ + wd + 0.8) - 0.7) * 0.6)
    # tick marks between the two outer rings
    tk = aa(np.abs(((a / TAU * 60) % 1.0) - 0.5) * TAU * r / 60 - S * 0.006) * (r > S * 0.865) * (r < S * 0.94)
    im = over(im, BRASS, tk * 0.8)
    cols = [(0.94, 0.90, 0.74), (0.27, 0.55, 0.90), (0.51, 0.39, 0.59), (0.88, 0.33, 0.24), (0.27, 0.69, 0.37)]
    for k, c in enumerate(cols):
        ang = -math.pi / 2 + k * TAU / 5
        gx, gy = cx + S * 0.80 * math.cos(ang), cy + S * 0.80 * math.sin(ang)
        dd = np.abs(x - gx) + np.abs(y - gy); G_ = S * 0.135
        im = over(im, (0.02, 0.02, 0.05), aa(dd - G_ - S * 0.02))
        im = over(im, BRASS_HI, aa(dd - G_ - S * 0.008))
        fac = np.select([(x < gx) & (y < gy), (x >= gx) & (y < gy), (x < gx) & (y >= gy)], [1.15, 0.92, 0.76], 0.55)
        fac = np.where(dd < G_ * 0.5, 1.0, fac)
        im = over(im, np.asarray(c, f32) * fac[..., None], aa(dd - G_ + S * 0.012))
        hl = np.exp(-(((x - gx + G_ * 0.25) / (G_ * 0.16)) ** 2 + ((y - gy + G_ * 0.3) / (G_ * 0.09)) ** 2))
        im = over(im, (1, 1, 1), hl * 0.7 * aa(dd - G_))
    return im
def emblem():
    w = h = 512; x, y = grid(w, h)
    im = blank(w, h, BRASS)
    im = ring_art(x, y, w / 2, h / 2, 236, im)
    save(im, 'emblem.png', BRASS * 0.6)
def cardback():
    w, h = 720, 1008; x, y = grid(w, h)
    im = blank(w, h, (0.05, 0.04, 0.10))
    d = sd_rrect(x, y, w / 2, h / 2, w / 2 - 1, h / 2 - 1, 34)
    im = over(im, (0.035, 0.03, 0.06), aa(d))
    d1 = sd_rrect(x, y, w / 2, h / 2, w / 2 - 28, h / 2 - 28, 22)
    r = np.hypot(x - w / 2, y - h / 2)
    t = np.clip(r / 560, 0, 1)[..., None]
    fill = np.array([0.20, 0.13, 0.36], f32) + (np.array([0.055, 0.045, 0.13], f32) - np.array([0.20, 0.13, 0.36], f32)) * t
    a = np.arctan2(y - h / 2, x - w / 2)
    # woven diamond lattice
    u = (x + y) / 34.0; v = (x - y) / 34.0
    lat = np.minimum(np.abs(u - np.round(u)), np.abs(v - np.round(v))) * 34.0
    fill = fill * (1 + 0.20 * aa(lat - 0.9)[..., None]) * (0.94 + 0.12 * noise(w, h, 3, 1.2)[..., None])
    im = over(im, fill, aa(d1))
    im = over(im, brass_grad(x, y, w, h), aa(np.abs(d1) - 3.2))
    im = over(im, BRASS, aa(np.abs(d1 + 14) - 0.9) * 0.7)
    im = over(im, (0.02, 0.02, 0.05), aa(np.abs(d1 + 5.2) - 0.8) * 0.8)
    # sunburst behind the emblem
    rays = np.clip(np.cos(a * 16) * 0.5 + 0.5, 0, 1) ** 3 * np.exp(-(r / 330) ** 2) * (r > 150)
    im = over(im, BRASS, rays * 0.22 * aa(d1 + 16))
    # corner fans
    for sx in (0, 1):
        for sy in (0, 1):
            cx = 62 if sx == 0 else w - 62; cy = 62 if sy == 0 else h - 62
            rr_ = np.hypot(x - cx, y - cy)
            for R_ in (26, 44):
                im = over(im, BRASS, aa(np.abs(rr_ - R_) - 1.1) * aa(d1 + 16) * 0.8)
            dd = np.abs(x - cx) + np.abs(y - cy)
            im = over(im, BRASS_HI, aa(dd - 9))
    im = ring_art(x, y, w / 2, h / 2, 215, im)
    # small diamonds above and below
    for cy in (h / 2 - 330, h / 2 + 330):
        dd = np.abs(x - w / 2) + np.abs(y - cy)
        im = over(im, BRASS_HI, aa(dd - 16)); im = over(im, (0.06, 0.05, 0.13), aa(dd - 9)); im = over(im, TEAL, aa(dd - 4.5))
        for s in (-1, 1):
            im = over(im, BRASS, aa(sd_seg(x, y, w / 2 + s * 30, cy, w / 2 + s * 130, cy) - 1.1) * 0.8)
    save(im, 'cardback.png', (0.035, 0.03, 0.06))

if __name__ == '__main__':      # make_pieces.py imports the drawing helpers above without redrawing all of this
    panel(); soft('panel_soft.png', 14, 1.0, 0.86, 0.22); soft('button.png', 12, 1.10, 0.80, 0.55, 0.30)
    soft('pill.png', 46, 1.0, 0.9, 0.0); button_primary(); action_button(); frame(); shadow_and_glows(); divider(); orbs(); gem(); icons(); emblem(); cardback()
