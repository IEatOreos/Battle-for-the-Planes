# Floor textures for the four "realm" boards: Astral Observatory, Frostbound Keep, Emberforge Caldera
# and Moonlit Crypt. Outputs floor_albedo.png, floor_normal.png, floor_emission.png and layout.json.
# Usage: python3 realm_floor.py <astral|frost|ember|crypt> <width> <out/>
import sys, json, time, numpy as np
from pmcore import *
from PIL import Image

THEME = sys.argv[1]
Wt = int(sys.argv[2]) if len(sys.argv) > 2 else 2048
OUT = sys.argv[3] if len(sys.argv) > 3 else ''
MARGIN = 1.1
Ht = Wt * 9 // 16
W = Wt / MARGIN; H = Ht / MARGIN
MX = (Wt - W) / 2; MY = (Ht - H) / 2
S = W / 3840.0
t0 = time.time()
yy, xx = np.mgrid[0:Ht, 0:Wt].astype(f32)
xx -= MX; yy -= MY
cx, cy = W / 2, H / 2
dx, dy = xx - cx, yy - cy
r = np.hypot(dx, dy); th = np.arctan2(dy, dx)
ex = np.abs(dx) / (W / 2); ey = np.abs(dy) / (H / 2)
rr = (ex ** 4 + ey ** 4) ** 0.25
edge2 = smoothstep(0.5, 0.98, rr)
U = 2160 * S                                   # one board height, in pixels
bd = np.minimum(np.minimum(xx, W - xx), np.minimum(yy, H - yy))   # distance to the board's edge
TAU = 2 * np.pi
# A quiet middle: the central medallion is a soft floor engraving at about 30% of full strength, so cards on the
# battlefield read clearly; richer colour and glow stay toward the sides and corners.
K = 0.3
mpp_ = 16.0 / W
xm, ym = dx * mpp_, -dy * mpp_                          # table metres, y toward the far side
Q = smoothstep(0.9, 0.0, np.maximum(np.maximum(np.abs(xm) - 5.5, 0), np.maximum(np.maximum(-1.5 - ym, ym - 2.5), 0)))   # behind the creature rows
def seam_shade(f): return f + (1 - f) * 0.6 * Q        # seams in the quiet box are 60% softer

def N(cells, octv=4, seed=0): return fbm(Ht, Wt, cells, octv, seed)
def line(d, w, soft=1.5): return smoothstep(w + soft * S, w, np.abs(d))
def ring(R, w): return line(r - R, w * S)
def spokes(n, w, r0, r1, phase=0.0):
    a = ((th + phase) / TAU * n) % 1.0
    return line(np.minimum(a, 1 - a) * TAU * r / n, w * S) * (r > r0) * (r < r1)
def disc(px, py, rad, soft=1.5): return smoothstep(rad + soft * S, rad - soft * S, np.hypot(xx - px, yy - py))
def seg(x0, y0, x1, y1, w):
    vx, vy = x1 - x0, y1 - y0
    t = np.clip(((xx - x0) * vx + (yy - y0) * vy) / (vx * vx + vy * vy + 1e-6), 0, 1)
    return line(np.hypot(xx - x0 - t * vx, yy - y0 - t * vy), w * S)
def star(px, py, rad, points=4, inner=0.4, rot=0.0):
    """filled star mask"""
    lx, ly = xx - px, yy - py
    a = (np.arctan2(ly, lx) + rot) % (TAU / points) / (TAU / points)      # 0..1 within one point
    a = np.abs(a - 0.5) * 2                                               # 0 at the tip axis... 1 between
    lim = rad * (inner + (1 - inner) * (1 - a) ** 1.6)
    return smoothstep(lim + 1.5 * S, lim - 1.5 * S, np.hypot(lx, ly))
def polar_cells(n, R0_, R1_, phase=0.0):
    """angular cell index, u (0..1 along the arc), v (0..1 inner to outer), mask of the band"""
    a = ((th + phase) / TAU * n) % n
    idx = np.floor(a).astype(np.int64)
    return idx, a - idx, (r - R0_) / (R1_ - R0_), (r > R0_) & (r < R1_)
def glyph_ring(n, R0_, R1_, seed, w=3.0, strokes=4):
    """a ring of made-up rune glyphs: a few strokes between points of a 3 x 4 grid, different per cell"""
    rng = np.random.default_rng(seed)
    idx, u, v, band = polar_cells(n, R0_, R1_)
    out = np.zeros((Ht, Wt), f32)
    ys, xs = np.nonzero(band)
    ci = idx[ys, xs]; uu = u[ys, xs]; vv = v[ys, xs]
    cell_w = TAU * (R0_ + R1_) / 2 / n; cell_h = R1_ - R0_
    px = (uu - 0.5) * cell_w; py = (vv - 0.5) * cell_h
    gx = np.array([-0.26, 0.0, 0.26]) * cell_w; gy = np.array([-0.32, -0.11, 0.11, 0.32]) * cell_h
    acc = np.zeros(len(ys), f32)
    for k in range(strokes):
        a0 = rng.integers(0, 3, n); b0 = rng.integers(0, 4, n)
        a1 = (a0 + rng.integers(0, 3, n)) % 3; b1 = (b0 + rng.integers(1, 4, n)) % 4
        x0 = gx[a0][ci]; y0 = gy[b0][ci]; x1 = gx[a1][ci]; y1 = gy[b1][ci]
        vx, vy = x1 - x0, y1 - y0
        t = np.clip(((px - x0) * vx + (py - y0) * vy) / (vx * vx + vy * vy + 1e-6), 0, 1)
        d = np.hypot(px - x0 - t * vx, py - y0 - t * vy)
        acc = np.maximum(acc, smoothstep(w * S + 1.5 * S, w * S, d))
    out[ys, xs] = acc
    return out
def border_band(inner, outer):
    """v 0..1 across a band running round the board edge, and the coordinate along it"""
    along = np.where(np.minimum(xx, W - xx) < np.minimum(yy, H - yy), yy, xx)
    return (bd - inner) / (outer - inner), along

# ---------------------------------------------------------------- slabs
def slabs_rows(row_h, wmin, wmax, seed, warp=14):
    rng = np.random.default_rng(seed)
    wx = xx + (N(6, 3, seed + 11) - 0.5) * warp * S; wy = yy + (N(6, 3, seed + 12) - 0.5) * warp * S
    sid = np.zeros((Ht, Wt), np.int64); dist = np.full((Ht, Wt), 1e4, f32)
    row_h = row_h * S
    for ri in range(-2, int(H / row_h) + 3):
        y0 = ri * row_h; y1 = y0 + row_h
        band = (wy >= y0) & (wy < y1)
        cuts = [-MX - rng.random() * 400 * S]
        while cuts[-1] < W + MX + 500 * S: cuts.append(cuts[-1] + (wmin + rng.random() * (wmax - wmin)) * S)
        cuts = np.array(cuts, f32)
        k = np.clip(np.searchsorted(cuts, wx[band], side='right') - 1, 0, len(cuts) - 2)
        d = np.minimum.reduce([wx[band] - cuts[k], cuts[k + 1] - wx[band], wy[band] - y0, y1 - wy[band]])
        sid[band] = (ri + 5) * 1000 + k; dist[band] = d
    return sid, dist, wx, wy
def slabs_diamond(size, seed):
    """square tiles turned 45 degrees"""
    c = 0.70710678
    u = ((dx) * c + (dy) * c) / (size * S); v = (-(dx) * c + (dy) * c) / (size * S)
    iu = np.floor(u + 0.5); iv = np.floor(v + 0.5)
    fu = np.abs(u + 0.5 - np.floor(u + 0.5) - 0.5); fv = np.abs(v + 0.5 - np.floor(v + 0.5) - 0.5)
    dist = (0.5 - np.maximum(fu, fv)) * size * S
    return (iu * 613 + iv * 7919 + 100000).astype(np.int64), dist.astype(f32), ((iu + iv) % 2).astype(f32)
def slabs_hex(size, seed, warp=10):
    """hexagonal basalt columns seen from above"""
    wx = xx + (N(8, 3, seed + 1) - 0.5) * warp * S; wy = yy + (N(8, 3, seed + 2) - 0.5) * warp * S
    sx, sy = size * S, size * S * 1.7320508
    ax = (wx % sx) - sx / 2; ay = (wy % sy) - sy / 2
    bx = ((wx - sx / 2) % sx) - sx / 2; by = ((wy - sy / 2) % sy) - sy / 2
    useb = (bx * bx + by * by) < (ax * ax + ay * ay)
    lx = np.where(useb, bx, ax); ly = np.where(useb, by, ay)
    cxh = wx - lx; cyh = wy - ly
    dist = sx / 2 - np.maximum.reduce([np.abs(lx), np.abs(0.5 * lx + 0.8660254 * ly), np.abs(-0.5 * lx + 0.8660254 * ly)])
    sid = (np.round(cxh / (sx / 2)) * 911 + np.round(cyh / (sy / 2)) * 3571 + 500000).astype(np.int64)
    return sid, dist.astype(f32)
def medallion(sid, dist, wxr, R):
    med = wxr < R
    sid = sid.copy(); dist = dist.copy()
    sid[med] = 999999; dist[med] = R - wxr[med]
    dist = np.where(~med, np.minimum(dist, np.abs(wxr - R)), dist)
    return sid, dist

emis = np.zeros((Ht, Wt, 3), f32)
lights = []
rough = None

# ================================================================== ASTRAL OBSERVATORY
if THEME == 'astral':
    R0, R1, R2, R3 = 0.085 * U, 0.215 * U, 0.290 * U, 0.345 * U
    sid, dist, checker = slabs_diamond(430, 3)
    sid, dist = medallion(sid, dist, r, R3 + 30 * S)
    seam = 2.2 * S
    # --- brass inlay
    brass = np.zeros((Ht, Wt), f32)
    for R_, w_ in [(R0, 3.5), (R1, 4), (R1 + 16 * S, 1.8), (R2, 4), (R2 - 16 * S, 1.8), (R3, 5), (R3 + 18 * S, 2), (R0 * 0.38, 2.5)]:
        brass = np.maximum(brass, ring(R_, w_))
    brass = np.maximum(brass, star(cx, cy, R0 * 0.95, 8, 0.36) * (1 - star(cx, cy, R0 * 0.80, 8, 0.30)))   # compass star outline
    brass = np.maximum(brass, star(cx, cy, R0 * 0.30, 8, 0.5, np.pi / 8))
    brass = np.maximum(brass, spokes(12, 2.5, R0 + 10 * S, R1 - 4 * S))
    # tick ring between R2 and R3 (an astrolabe scale): 360 ticks, every 5th longer, every 15th longest
    idx, u, v, band = polar_cells(360, R2, R3)
    tick_len = np.where(idx % 15 == 0, 0.78, np.where(idx % 5 == 0, 0.52, 0.30))
    ticks = line((u - 0.5) * TAU * r / 360, 1.3 * S) * (v < tick_len) * band
    brass = np.maximum(brass, ticks)
    # orbit ring with planets between R0 and R1
    for k, (orb, rad) in enumerate([(0.36, 11), (0.55, 16), (0.74, 9), (0.90, 13)]):
        Ro = R0 + (R1 - R0) * orb
        brass = np.maximum(brass, ring(Ro, 1.3))
        a = 0.7 + k * 1.93
        brass = np.maximum(brass, disc(cx + Ro * np.cos(a), cy + Ro * np.sin(a), rad * S))
    # constellations on the outer floor: stars joined by thin lines
    rng = np.random.default_rng(12)
    silver = np.zeros((Ht, Wt), f32); stars_m = np.zeros((Ht, Wt), f32)
    made = 0
    while made < 16:
        px = rng.uniform(0.04, 0.96) * W; py = rng.uniform(0.07, 0.93) * H
        if np.hypot(px - cx, py - cy) < R3 + 190 * S: continue
        made += 1
        pts = [(px, py)]; a = rng.uniform(0, TAU)
        for j in range(rng.integers(3, 6)):
            a += rng.normal(0, 0.9); ln = rng.uniform(70, 150) * S
            pts.append((pts[-1][0] + np.cos(a) * ln, pts[-1][1] + np.sin(a) * ln))
        for (a0, b0), (a1, b1) in zip(pts[:-1], pts[1:]): silver = np.maximum(silver, seg(a0, b0, a1, b1, 0.9))
        for (a0, b0) in pts:
            big = rng.random() < 0.35
            stars_m = np.maximum(stars_m, star(a0, b0, (15 if big else 8) * S, 4, 0.32, rng.uniform(0, 1)))
    # border: double line with a row of small diamonds
    bv, along = border_band(120 * S, 170 * S)
    brass = np.maximum(brass, line(bd - 120 * S, 2.2 * S) + line(bd - 170 * S, 2.2 * S))
    dm = np.abs(((along / (50 * S)) % 1.0) - 0.5) * 2
    brass = np.maximum(brass, ((np.abs(bv - 0.5) * 2 + dm) < 0.42).astype(f32) * (bv > 0) * (bv < 1) * (bd > 100 * S))
    brass = np.clip(brass, 0, 1) * (rr < 1.02)
    # --- glowing runes between R1 and R2
    runes = glyph_ring(36, R1 + 24 * S, R2 - 24 * S, 5, 2.6)
    print('pattern', time.time() - t0)
    # --- height: polished, almost flat; fine seams, inlay nearly flush
    h = np.where(dist < seam, -3 * S, 0.6 * S * hash1(sid, 1))
    h += (N(30, 4, 23) - 0.5) * 1.2 * S
    medm = smoothstep(R3 + 60 * S, R3 + 20 * S, r)
    brass_in = brass * medm; brass_out = brass * (1 - medm)      # the medallion is engraved; the border stays brass
    h += blur(brass_out, 1.0 * S) * 1.6 * S - blur(brass_in, 1.0 * S) * 1.2 * S + blur(stars_m + silver, 0.8 * S) * 1.0 * S
    h -= blur(runes, 1.0 * S) * 2.5 * S
    # --- albedo: midnight marble with pale veins
    n1 = N(5, 5, 41); n2 = N(160, 2, 42)
    warp = N(7, 4, 43) * 6
    vein = np.exp(-((N(14, 5, 44) + 0.05 * np.sin(warp * 3) - 0.5) / 0.007) ** 2) * smoothstep(0.35, 0.6, N(3, 2, 45))
    vein2 = np.exp(-((N(22, 4, 46) - 0.5) / 0.008) ** 2) * 0.5 * smoothstep(0.4, 0.6, N(4, 2, 47))
    base = np.array([0.105, 0.135, 0.275], f32)
    alb = base * (0.80 + 0.45 * n1[..., None]) * (0.94 + 0.12 * n2[..., None]) * (1 + 0.16 * (checker - 0.5))[..., None]
    alb *= (0.93 + 0.14 * hash1(sid, 5))[..., None]
    inside = (r < R3 + 30 * S)
    alb = np.where(inside[..., None], alb * np.array([0.80, 0.86, 1.05], f32), alb)
    v_ = np.clip(vein + vein2, 0, 1)[..., None]
    alb = alb * (1 - 0.38 * v_) + np.array([0.50, 0.60, 0.84], f32) * 0.38 * v_
    alb *= seam_shade(0.35 + 0.65 * smoothstep(seam * 0.4, seam * 1.5, dist))[..., None]
    bcol = np.array([0.86, 0.66, 0.30], f32) * (0.82 + 0.3 * N(60, 3, 48))[..., None]
    alb = alb * (1 - brass_out[..., None]) + bcol * brass_out[..., None]
    alb = (alb * (1 - K * brass_in[..., None]) + bcol * K * brass_in[..., None]) * (1 - 0.22 * brass_in[..., None])
    scol = np.array([0.74, 0.80, 0.90], f32)
    sm = np.clip(silver * 0.8 + stars_m, 0, 1)[..., None]
    alb = alb * (1 - sm) + scol * sm
    alb *= (1 - 0.18 * edge2)[..., None]
    alb = alb * (1 - 0.75 * K * runes[..., None]) + np.array([0.30, 0.85, 0.80], f32) * 0.75 * K * runes[..., None]
    # --- emission: the runes (dim, with little bloom) and the stars
    glow = (runes + blur(runes, 6 * S) * 0.45 + blur(runes, 22 * S) * 0.15) * K
    emis = glow[..., None] * np.array([0.20, 0.95, 0.86], f32)
    sg = stars_m * 0.55 + blur(stars_m, 9 * S) * 0.6
    emis += sg[..., None] * np.array([0.70, 0.82, 1.0], f32)
    cg = disc(cx, cy, R0 * 0.2, 30 * S) * 0.25 * K
    emis += cg[..., None] * np.array([0.25, 0.9, 0.85], f32)
    layout = {"R0": R0, "R1": R1, "R2": R2, "R3": R3}

# ================================================================== FROSTBOUND KEEP
elif THEME == 'frost':
    R0, R1, R2 = 0.07 * U, 0.265 * U, 0.325 * U
    sid, dist, wx, wy = slabs_rows(400, 360, 720, 5)
    sid, dist = medallion(sid, dist, np.hypot(wx - cx, wy - cy), R2 + 36 * S)
    seam = 3.5 * S
    eng = np.zeros((Ht, Wt), f32)
    for R_, w_ in [(R0, 3.5), (R1, 4), (R2, 5), (R2 + 20 * S, 2.2), (R1 + 14 * S, 2)]:
        eng = np.maximum(eng, ring(R_, w_))
    # snowflake: six arms with three pairs of branches each, and a hexagon at the heart
    arm = np.zeros((Ht, Wt), f32)
    for k in range(6):
        a = k * TAU / 6 + TAU / 12
        ca, sa = np.cos(a), np.sin(a)
        arm = np.maximum(arm, seg(cx + ca * R0, cy + sa * R0, cx + ca * (R1 - 14 * S), cy + sa * (R1 - 14 * S), 3.2))
        for frac, ln in [(0.36, 0.30), (0.58, 0.24), (0.78, 0.15)]:
            bx_ = cx + ca * (R0 + (R1 - R0) * frac); by_ = cy + sa * (R0 + (R1 - R0) * frac)
            for sgn in (-1, 1):
                b = a + sgn * TAU / 6
                arm = np.maximum(arm, seg(bx_, by_, bx_ + np.cos(b) * (R1 - R0) * ln, by_ + np.sin(b) * (R1 - R0) * ln, 2.4))
        # small diamond at the tip
        arm = np.maximum(arm, star(cx + ca * (R1 - 30 * S), cy + sa * (R1 - 30 * S), 20 * S, 4, 0.45, a))
    hexr = np.maximum.reduce([np.abs(dx * np.cos(k * TAU / 6) + dy * np.sin(k * TAU / 6)) for k in range(3)])
    arm = np.maximum(arm, line(hexr - R0 * 1.55, 2.6 * S) + line(hexr - R0 * 0.62, 2.2 * S))
    eng = np.maximum(eng, arm)
    # band of chevrons between R1 and R2
    idx, u, v, band = polar_cells(48, R1 + 14 * S, R2)
    chev = line((np.abs(u - 0.5) * 2 - (1 - v)) * 0.5 * (R2 - R1), 2.0 * S) * band * (v > 0.12) * (v < 0.9)
    eng = np.maximum(eng, chev)
    inlay = ((r > R1) & (r < R1 + 14 * S)).astype(f32) + ((r > R2) & (r < R2 + 20 * S)).astype(f32)
    # border: a chain of lozenges between two lines
    bv, along = border_band(150 * S, 215 * S)
    eng = np.maximum(eng, line(bd - 150 * S, 2.6 * S) + line(bd - 215 * S, 2.6 * S))
    loz = np.abs(((along / (65 * S)) % 1.0) - 0.5) * 2
    eng = np.maximum(eng, line((np.abs(bv - 0.5) * 2 + loz - 0.8) * 20 * S, 2.0 * S) * (bv > 0.05) * (bv < 0.95))
    eng *= (rr < 1.0)
    print('pattern', time.time() - t0)
    hi_n = N(90, 4, 21)
    chips = np.clip((hi_n - 0.47) * 4, 0, 1) * (1 - smoothstep(0, 40 * S, dist)) * (0.8 + 0.8 * edge2)
    t_ = np.clip((dist - seam) / (10 * S), 0, 1)
    prof = np.sqrt(1 - (1 - t_) ** 2)
    h = np.where(dist < seam, -6 * S * (1 - 0.5 * Q), 3 * S * hash1(sid, 1) + 6 * S * prof - 10 * S * chips)
    h += (N(40, 5, 23) - 0.5) * 4 * S
    crn = N(12, 4, 31)
    crack = np.exp(-((crn - 0.5) / 0.0022) ** 2) * (N(4, 2, 32) > 0.55)
    h -= crack * 4 * S
    engs = blur(eng, 1.0 * S)
    h -= engs * 4.5 * S
    # snow: drifts over the outer floor and blown into corners, thin frost everywhere else
    sn = N(5, 4, 51); sn2 = N(26, 4, 52)
    drift = smoothstep(0.74, 1.0, rr + (sn - 0.5) * 0.50 + (sn2 - 0.5) * 0.12)
    drift = np.maximum(drift, smoothstep(0.70, 0.80, sn) * smoothstep(0.55, 0.8, rr) * 0.85)
    seamz = 1 - smoothstep(seam, seam + 22 * S, dist)
    frost = np.clip(seamz * smoothstep(0.35, 0.6, N(30, 3, 53)) + smoothstep(0.52, 0.72, N(60, 4, 54)) * 0.6, 0, 1) * (1 - drift)
    frost = np.maximum(frost, engs * 0.55 * smoothstep(0.3, 0.7, N(14, 3, 55)))
    snowh = blur(drift, 14 * S) * 16 * S * (0.75 + 0.5 * N(10, 3, 56)) + (N(110, 3, 57) - 0.5) * 2.0 * S * drift
    h = h * (1 - drift) + (h * 0.15 + snowh) * drift
    base = np.array([0.50, 0.57, 0.66], f32)
    n1 = N(8, 5, 41); n2 = N(300, 2, 42)
    alb = base * (0.93 + 0.14 * hash1(sid, 5))[..., None] * (0.82 + 0.34 * n1[..., None]) * (0.93 + 0.12 * n2[..., None])
    alb = alb * (1 + (hash1(sid, 9) - 0.5)[..., None] * np.array([0.06, 0.0, -0.08], f32))
    alb *= (1 - 0.34 * engs)[..., None]
    ia = np.clip(inlay, 0, 1) * (0.7 + 0.3 * N(40, 3, 45))
    alb = alb * (1 - 0.8 * 0.45 * ia[..., None]) + np.array([0.78, 0.84, 0.92], f32) * 0.8 * 0.45 * ia[..., None]
    pa = engs * smoothstep(0.25, 0.6, N(30, 3, 44)) * (r < R2)
    alb = alb * (1 - 0.6 * K * pa[..., None]) + np.array([0.20, 0.42, 0.68], f32) * 0.6 * K * pa[..., None]
    alb *= seam_shade(0.32 + 0.68 * smoothstep(seam * 0.5, seam * 1.6, dist))[..., None]
    alb *= (1 - 0.45 * crack)[..., None]
    alb *= (1 - 0.18 * chips)[..., None]
    fcol = np.array([0.86, 0.92, 0.98], f32)
    alb = alb * (1 - 0.62 * frost[..., None]) + fcol * 0.62 * frost[..., None]
    scol = np.array([0.90, 0.94, 1.0], f32) * (0.90 + 0.12 * N(18, 4, 58))[..., None] * (0.97 + 0.06 * N(500, 1, 59))[..., None]
    scol = scol * (1 - 0.10 * smoothstep(0.3, 0.9, blur(drift, 30 * S) - drift + 0.5))[..., None]
    alb = alb * (1 - drift[..., None]) + scol * drift[..., None]
    # faint cold light in the carved snowflake
    g = (blur(arm, 2 * S) + blur(arm, 16 * S) * 0.35) * K * (1 - drift)
    emis = g[..., None] * np.array([0.25, 0.62, 1.0], f32) * 0.55
    layout = {"R0": R0, "R1": R1, "R2": R2}

# ================================================================== EMBERFORGE CALDERA
elif THEME == 'ember':
    R0, R1, R2 = 0.075 * U, 0.250 * U, 0.325 * U
    sid, dist = slabs_hex(250, 7)
    sid, dist = medallion(sid, dist, r, R2 + 34 * S)
    seam = 4.0 * S
    eng = np.zeros((Ht, Wt), f32)
    for R_, w_ in [(R0 * 0.5, 3), (R1 - 26 * S, 2.5), (R2, 5), (R2 + 20 * S, 2.5)]:
        eng = np.maximum(eng, ring(R_, w_))
    # flame teeth pointing outward between R1 and R2
    idx, u, v, band = polar_cells(32, R1 + 16 * S, R2 - 10 * S)
    tooth = line((np.abs(u - 0.5) * 2 - (1 - v) * 0.92) * 0.5 * TAU * r / 32, 2.4 * S) * band
    eng = np.maximum(eng, tooth)
    copper = ((np.abs(u - 0.5) * 2 < (1 - v) * 0.92 - 0.16) & band).astype(f32) * K
    # lava: a ring channel at R1, eight spokes from the heart, and the heart itself
    chan = np.maximum(ring(R1, 9), spokes(8, 7, R0, R1, TAU / 16))
    chan = np.maximum(chan, ring(R0, 8))
    heart = star(cx, cy, R0 * 0.78, 8, 0.45, TAU / 16) * (1 - disc(cx, cy, R0 * 0.26))
    chan = np.maximum(chan, heart * 0.0)
    eng = np.maximum(eng, star(cx, cy, R0 * 0.86, 8, 0.45, TAU / 16) * (1 - star(cx, cy, R0 * 0.72, 8, 0.45, TAU / 16)))
    # lava seams between the columns, more of them toward the edges and in a few veins across the floor
    ln_ = N(4, 4, 61); ln2 = N(14, 3, 62)
    field = smoothstep(0.52, 0.86, rr * 0.75 + (ln_ - 0.5) * 0.9 + (ln2 - 0.5) * 0.2)
    field = np.maximum(field, np.exp(-((N(3, 3, 63) - 0.5) / 0.035) ** 2) * 0.9) * (r > R2 + 60 * S) * (1 - 0.75 * Q)
    seamz = 1 - smoothstep(seam * 0.6, seam * 2.2, dist)
    lava = np.clip(seamz * field * 1.4, 0, 1)
    lava = np.maximum(lava, chan * K * 0.5)      # the medallion's channels glow only faintly
    bv, along = border_band(150 * S, 200 * S)
    eng = np.maximum(eng, (line(bd - 150 * S, 2.6 * S) + line(bd - 200 * S, 2.6 * S)) * (1 - field))
    eng *= (rr < 1.0)
    print('pattern', time.time() - t0)
    colh = hash1(sid, 1)
    t_ = np.clip((dist - seam) / (14 * S), 0, 1)
    prof = np.sqrt(1 - (1 - t_) ** 2)
    hi_n = N(90, 4, 21)
    chips = np.clip((hi_n - 0.5) * 4, 0, 1) * (1 - smoothstep(0, 36 * S, dist))
    h = np.where(dist < seam, -9 * S * (1 - 0.5 * Q), 9 * S * colh * (r > R2 + 34 * S) + 7 * S * prof - 9 * S * chips)
    h += (N(45, 5, 23) - 0.5) * 5 * S
    pits = smoothstep(0.74, 0.84, N(380, 2, 63))
    h -= pits * 3.5 * S
    engs = blur(eng, 1.0 * S)
    h -= engs * 5 * S
    h -= blur(chan, 2 * S) * 9 * S
    crk = np.exp(-((N(16, 4, 31) - 0.5) / 0.002) ** 2) * (N(4, 2, 32) > 0.5)
    h -= crk * 4 * S
    n1 = N(8, 5, 41); n2 = N(300, 2, 42)
    base = np.array([0.215, 0.20, 0.215], f32)
    alb = base * (0.70 + 0.65 * hash1(sid, 5))[..., None] * (0.78 + 0.42 * n1[..., None]) * (0.90 + 0.18 * n2[..., None])
    inside = (r < R2 + 34 * S)
    alb = np.where(inside[..., None], np.array([0.25, 0.225, 0.22], f32) * (0.80 + 0.4 * n1[..., None]) * (0.9 + 0.18 * n2[..., None]), alb)
    # rust and ash
    rust = smoothstep(0.55, 0.75, N(20, 4, 47))[..., None] * 0.30
    alb = alb * (1 - rust) + np.array([0.36, 0.20, 0.13], f32) * rust
    ash = smoothstep(0.60, 0.80, N(34, 4, 48))[..., None] * 0.22
    alb = alb * (1 - ash) + np.array([0.46, 0.44, 0.43], f32) * ash
    cm = copper * (0.75 + 0.25 * N(50, 3, 49))
    alb = alb * (1 - 0.85 * cm[..., None]) + np.array([0.74, 0.40, 0.20], f32) * 0.85 * cm[..., None]
    alb *= (1 - 0.4 * engs)[..., None]
    alb *= seam_shade(0.25 + 0.75 * smoothstep(seam * 0.5, seam * 1.8, dist))[..., None]
    alb *= (1 - 0.2 * pits)[..., None] * (1 - 0.4 * crk)[..., None]
    # emission: white-yellow core, orange body, deep red halo that warms the stone beside it
    core = blur(lava, 1.2 * S); body = blur(lava, 5 * S); halo = blur(lava, 22 * S); wide = blur(lava, 70 * S)
    flick = 0.65 + 0.7 * N(70, 3, 71)
    emis = (core[..., None] * np.array([1.0, 0.78, 0.30], f32) * 1.25 + body[..., None] * np.array([1.0, 0.36, 0.05], f32) * 0.9
            + halo[..., None] * np.array([0.85, 0.13, 0.02], f32) * 0.75 + wide[..., None] * np.array([0.5, 0.06, 0.01], f32) * 0.5) * flick[..., None]
    emis += (crk * field * 0.5)[..., None] * np.array([1.0, 0.3, 0.05], f32)
    alb = alb * (1 - np.clip(body * 1.2, 0, 1)[..., None] * 0.85) + np.array([0.9, 0.35, 0.08], f32) * np.clip(body * 1.2, 0, 1)[..., None] * 0.85
    layout = {"R0": R0, "R1": R1, "R2": R2}

# ================================================================== MOONLIT CRYPT
elif THEME == 'crypt':
    R0, R1, R2, R3 = 0.105 * U, 0.215 * U, 0.300 * U, 0.345 * U
    sid, dist, wx, wy = slabs_rows(360, 300, 640, 9, 18)
    sid, dist = medallion(sid, dist, np.hypot(wx - cx, wy - cy), R3 + 34 * S)
    seam = 3.8 * S
    eng = np.zeros((Ht, Wt), f32)
    for R_, w_ in [(R0, 4), (R0 + 16 * S, 2), (R1, 3), (R2, 4), (R3, 5), (R3 + 20 * S, 2.4)]:
        eng = np.maximum(eng, ring(R_, w_))
    silver = np.zeros((Ht, Wt), f32)
    # the eight phases of the moon between R1 and R2
    Rm = (R1 + R2) / 2; am = (R2 - R1) * 0.36
    for k in range(8):
        a = -np.pi / 2 + k * TAU / 8
        px, py = cx + Rm * np.cos(a), cy + Rm * np.sin(a)
        lx, ly = xx - px, yy - py
        d = np.hypot(lx, ly)
        inside = smoothstep(am + 1.5 * S, am - 1.5 * S, d)
        p = k / 8.0
        lim = np.sqrt(np.clip(am * am - ly * ly, 0, None))
        if p <= 0.5: lit = lx > np.cos(TAU * p) * lim - (2 * S if k == 4 else 0)
        else: lit = lx < -np.cos(TAU * p) * lim
        if k == 0: lit = np.zeros_like(lit)
        silver = np.maximum(silver, inside * lit)
        eng = np.maximum(eng, line(d - am, 2.4 * S))
    eng = np.maximum(eng, spokes(8, 2.2, R1, R2, TAU / 16))
    # the heart: a crescent inside a ring of thorns
    cres = disc(cx, cy, R0 * 0.62) * (1 - disc(cx + R0 * 0.24, cy - R0 * 0.05, R0 * 0.52))
    silver = np.maximum(silver, cres)
    idx, u, v, band = polar_cells(40, R0 * 0.74, R0 * 0.97)
    eng = np.maximum(eng, line((np.abs(u - 0.5) * 2 - v) * 0.5 * TAU * r / 40, 1.8 * S) * band)
    # thorn band between R2 and R3: a wavy stem with barbs
    idx, u, v, band = polar_cells(28, R2 + 8 * S, R3 - 8 * S)
    stem = line((v - 0.5 - 0.22 * np.sin(u * TAU)) * (R3 - R2), 2.2 * S) * band
    barb = line((np.abs(u - 0.5) - np.abs(v - 0.5 - 0.22 * np.sin(u * TAU)) * 0.55) * TAU * r / 28, 1.6 * S) * band * (np.abs(v - 0.5) < 0.42)
    eng = np.maximum(eng, np.maximum(stem, barb * 0.9))
    runes = glyph_ring(30, R0 + 26 * S, R1 - 10 * S, 17, 2.6, 3)
    # border: two lines and a row of small crosses
    bv, along = border_band(150 * S, 210 * S)
    eng = np.maximum(eng, line(bd - 150 * S, 2.6 * S) + line(bd - 210 * S, 2.6 * S))
    fa = (along / (90 * S)) % 1.0 - 0.5
    cross = (line(fa * 90 * S, 2.0 * S) * (np.abs(bv - 0.5) < 0.30) + line((bv - 0.42) * 60 * S, 2.0 * S) * (np.abs(fa) < 0.15)) * (bv > 0) * (bv < 1)
    eng = np.maximum(eng, cross)
    eng *= (rr < 1.0)
    print('pattern', time.time() - t0)
    hi_n = N(90, 4, 21)
    chips = np.clip((hi_n - 0.44) * 4, 0, 1) * (1 - smoothstep(0, 46 * S, dist)) * (0.8 + 0.8 * edge2)
    t_ = np.clip((dist - seam) / (10 * S), 0, 1)
    prof = np.sqrt(1 - (1 - t_) ** 2)
    h = np.where(dist < seam, -7 * S * (1 - 0.5 * Q), 4 * S * hash1(sid, 1) + 6 * S * prof - 12 * S * chips)
    h += (N(40, 5, 23) - 0.5) * 6 * S
    h -= smoothstep(0.55, 0.78, N(12, 4, 64)) * 5 * S
    crack = np.exp(-((N(12, 4, 31) - 0.5) / 0.0026) ** 2) * (N(4, 2, 32) > 0.48)
    crack = np.maximum(crack, np.exp(-((N(26, 3, 33) - 0.5) / 0.0016) ** 2) * (N(5, 2, 34) > 0.5))
    h -= crack * 5 * S
    engs = blur(np.maximum(eng, runes), 1.0 * S)
    h -= engs * 4.5 * S
    h += blur(silver, 1.2 * S) * 1.5 * S
    base = np.array([0.33, 0.33, 0.41], f32)
    n1 = N(8, 5, 41); n2 = N(300, 2, 42)
    alb = base * (0.86 + 0.26 * hash1(sid, 5))[..., None] * (0.78 + 0.42 * n1[..., None]) * (0.92 + 0.14 * n2[..., None])
    alb = alb * (1 + (hash1(sid, 9) - 0.5)[..., None] * np.array([0.05, -0.03, 0.10], f32))
    alb *= (1 - 0.36 * engs)[..., None]
    sv = silver * (0.80 + 0.2 * N(40, 3, 45)) * smoothstep(0.2, 0.45, N(22, 3, 46) + 0.25) * K
    alb = alb * (1 - 0.88 * sv[..., None]) + np.array([0.80, 0.83, 0.92], f32) * 0.88 * sv[..., None]
    alb *= seam_shade(0.28 + 0.72 * smoothstep(seam * 0.5, seam * 1.6, dist))[..., None]
    alb *= (1 - 0.5 * crack)[..., None] * (1 - 0.22 * chips)[..., None]
    # lichen and damp soil in the seams near the edges
    seamz = 1 - smoothstep(seam, seam + 18 * S, dist)
    lich = np.clip(seamz * smoothstep(0.5, 0.95, rr) * smoothstep(0.4, 0.6, N(25, 3, 55)) + smoothstep(0.60, 0.48, N(50, 4, 56)) * smoothstep(0.92, 1.1, rr)
                   + smoothstep(0.68, 0.8, N(9, 4, 58)) * 0.6 * edge2, 0, 1)
    lich = smoothstep(0.3, 0.6, lich)
    lcol = np.array([0.22, 0.29, 0.24], f32) * (0.8 + 0.4 * N(400, 2, 57))[..., None]
    alb = alb * (1 - 0.85 * lich[..., None]) + lcol * 0.85 * lich[..., None]
    alb *= (1 - 0.22 * edge2)[..., None]
    g = (runes + blur(runes, 6 * S) * 0.4 + blur(runes, 24 * S) * 0.15) * K
    emis = g[..., None] * np.array([0.62, 0.42, 1.0], f32) * 0.9
    mg = (silver * 0.16 + blur(silver, 20 * S) * 0.08) * K
    emis += mg[..., None] * np.array([0.62, 0.72, 1.0], f32)
    alb = alb * (1 - 0.6 * K * runes[..., None]) + np.array([0.60, 0.45, 0.95], f32) * 0.6 * K * runes[..., None]
    layout = {"R0": R0, "R1": R1, "R2": R2, "R3": R3}
else:
    raise SystemExit('unknown theme ' + THEME)
print('surface', time.time() - t0)

Image.fromarray((np.clip(alb, 0, 1) * 255 + 0.5).astype(np.uint8)).save(OUT + 'floor_albedo.png')
gyy, gxx = np.gradient(h.astype(f32))
n = np.stack([-gxx * 1.6, gyy * 1.6, np.ones_like(h)], -1); n /= np.linalg.norm(n, axis=-1, keepdims=True)
Image.fromarray(((n * 0.5 + 0.5) * 255 + 0.5).astype(np.uint8)).save(OUT + 'floor_normal.png')
Image.fromarray((np.clip(emis, 0, 1) * 255 + 0.5).astype(np.uint8)).save(OUT + 'floor_emission.png')
mpp = 16.0 / W
out = {"margin": MARGIN}
out.update({k: v * mpp for k, v in layout.items()})
json.dump(out, open(OUT + 'layout.json', 'w'))
print('done', time.time() - t0)
