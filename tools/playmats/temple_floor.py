# Floor textures for the jungle sun-temple board: carved sandstone with a sun medallion,
# step-fret bands, radiating rays, cracks and wear. Outputs albedo, normal map and layout.json.
import sys, json, time, numpy as np
from pmcore import *
from scipy import ndimage as ndi
from PIL import Image
Wt = int(sys.argv[1]) if len(sys.argv) > 1 else 2048
OUT = sys.argv[2] if len(sys.argv) > 2 else ''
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
# A quiet middle: behind the creature rows the seams and carved rays are softer, and the medallion's paint is faded
mpp_ = 16.0 / W
xm, ym = dx * mpp_, -dy * mpp_                          # table metres, y toward the far side
Q = smoothstep(0.9, 0.0, np.maximum(np.maximum(np.abs(xm) - 5.5, 0), np.maximum(np.maximum(-1.5 - ym, ym - 2.5), 0)))
def line(d, w, soft=1.5):
    return smoothstep(w + soft * S, w, np.abs(d))

# step-fret tile (1 = groove)
FRET = np.array([[c == '#' for c in row] for row in [
    "##########",
    ".........#",
    ".#######.#",
    ".#.....#.#",
    ".#.###.#.#",
    ".#.#.#.#.#",
    ".#.#...#.#",
    ".#.#####.#",
    ".#.......#",
    ".#########"]], f32)
def fret(u, v):
    """Mesoamerican-style stepped frieze. u along the band (tiles), v across 0..1 -> groove mask.
    Each tile holds a stepped pyramid outline (4 steps) with a small square spiral inside,
    and the gaps between pyramids hold the same shape upside down."""
    f = u % 1.0
    inb = (v >= 0) & (v < 1)
    w = 0.045
    def stair(fu, vv):
        p = np.floor((1 - np.abs(fu - 0.5) * 2) * 4.0 + 1e-6) / 4.0   # 0, .25, .5, .75, 1 steps
        hgt = 0.1 + 0.8 * p
        top = np.abs(vv - (1 - hgt)) < w                               # treads
        # risers: where the step level changes
        q = (1 - np.abs(fu - 0.5) * 2) * 4.0
        riser = (np.abs(q - np.round(q)) * 0.125 < w * 0.5) & (vv > (1 - hgt) - 0.001) & (vv < 1 - (0.1 + 0.8 * np.clip(np.floor(q - 0.5) / 4.0, 0, 1)) + w)
        # small square spiral near the top of the pyramid
        sx = (fu - 0.5) / 0.22; sy = (vv - 0.62) / 0.22
        ring1 = (np.maximum(np.abs(sx), np.abs(sy)) > 0.75) & (np.maximum(np.abs(sx), np.abs(sy)) < 1.0) & ~((sx > 0.3) & (sy < 0) & (sy > -0.75))
        ring2 = (np.maximum(np.abs(sx), np.abs(sy)) < 0.3)
        return top | riser | ring1 | ring2
    up = stair(f, v)
    down = stair((f + 0.5) % 1.0, 1 - v) & (v < 0.35)
    return ((up | down) & inb).astype(np.float32)

def fret_fill(u, v):
    """(up, down) filled stepped pyramids for painting"""
    f = u % 1.0
    def body(fu, vv):
        p = np.floor((1 - np.abs(fu - 0.5) * 2) * 4.0 + 1e-6) / 4.0
        return vv > 1 - (0.1 + 0.8 * p)
    inb = (v >= 0) & (v < 1)
    up = body(f, v) & inb
    down = body((f + 0.5) % 1.0, 1 - v) & (v < 0.35) & inb & ~up
    return up.astype(np.float32), down.astype(np.float32)

R0 = 0.20 * 2160 * S      # inner sun disk
R1 = 0.33 * 2160 * S      # rays ring outer
R2 = R1 + 0.075 * 2160 * S  # fret band outer
eng = np.zeros((Ht, Wt), f32); paint = np.zeros((Ht, Wt), f32); inlay = np.zeros((Ht, Wt), f32)
# concentric rings
for R_, w_ in [(R0, 4), (R0 - 26 * S, 2.5), (R1, 4), (R2, 5), (R2 + 22 * S, 2.5), (R0 * 0.45, 3)]:
    eng = np.maximum(eng, line(r - R_, w_ * S))
# sun rays between R0 and R1: 16 trapezoid cells with an inner chevron
NR = 16
a = (th / (2 * np.pi) * NR) % 1.0
rayline = line((a - 0.5) * 2 * np.pi * r / NR, 3 * S) * 0 + line(np.minimum(a, 1 - a) * 2 * np.pi * r / NR, 3 * S)
eng = np.maximum(eng, rayline * (r > R0) * (r < R1))
tt = (r - R0) / (R1 - R0)
chev = line((np.abs(a - 0.5) * 2 * np.pi * r / NR) * 1.2 - (tt * (R1 - R0) - 0.25 * (R1 - R0)) * 0.6, 2.5 * S)
eng = np.maximum(eng, chev * (r > R0 + 20 * S) * (r < R1 - 20 * S) * (np.abs(a - 0.5) < 0.42))
inlay = np.maximum(inlay, ((r > R0 - 26 * S) & (r < R0)).astype(f32))
# fret band ring
band_v = (r - R1 - 12 * S) / (R2 - R1 - 24 * S)
NF = 22
fm = fret(th / (2 * np.pi) * NF, band_v)
fu_, fd_ = fret_fill(th / (2 * np.pi) * NF, band_v)
fm = blur(fm.astype(f32), 1.2 * S)
eng = np.maximum(eng, smoothstep(0.3, 0.6, fm))
paint = np.maximum(paint, blur(fu_, 1.5 * S))
teal = blur(fd_, 1.5 * S)
# outer rays continuing to the border, with arc steps
NO = 16
ao = ((th + np.pi / NO) / (2 * np.pi) * NO) % 1.0
oray = line(np.minimum(ao, 1 - ao) * 2 * np.pi * r / NO, 3 * S) * (r > R2 + 22 * S) * (rr < 0.93)
eng = np.maximum(eng, oray)
for R_ in [R2 + 22 * S + 330 * S, R2 + 22 * S + 700 * S]:
    eng = np.maximum(eng, line(r - R_, 3 * S) * (rr < 0.93))
# small fret motifs at the ray tips on the second arc
tipm = np.zeros_like(eng)
Rt = R2 + 22 * S + 515 * S
for k in range(NO):
    ang = (k + 0.5) * 2 * np.pi / NO - np.pi / NO + np.pi / NO
    ang = (k) * 2 * np.pi / NO
    px, py = cx + Rt * np.cos(ang), cy + Rt * np.sin(ang)
    sz = 90 * S
    u = (dx * np.cos(ang + np.pi / 2) + dy * np.sin(ang + np.pi / 2)) / sz + 0.5
    v = ((xx - px) * np.cos(ang) + (yy - py) * np.sin(ang)) / sz + 0.5
    near = (np.abs(r - Rt) < sz) & (np.cos(th - ang) > 0.9)
    m = fret(np.clip(u - np.floor(u) * 0 , 0, 0.999), v) * (u >= 0) * (u < 1) * near
    tipm = np.maximum(tipm, m)
tipm = blur(tipm, 1.2 * S)
eng = np.maximum(eng, smoothstep(0.3, 0.6, tipm) * (rr < 0.93))
paint = np.maximum(paint, smoothstep(0.3, 0.6, tipm) * 0.7)
# border fret band around the board
bd = np.minimum(np.minimum(xx + 0 * S, W - xx), np.minimum(yy, H - yy))
bb0, bb1 = 150 * S, 260 * S
along = np.where(np.minimum(xx, W - xx) < np.minimum(yy, H - yy), yy, xx)
bm = fret(along / (bb1 - bb0) * 0.8, (bd - bb0) / (bb1 - bb0))
bu_, bdn_ = fret_fill(along / (bb1 - bb0) * 0.8, (bd - bb0) / (bb1 - bb0))
bm = blur(bm.astype(f32), 1.2 * S)
eng = np.maximum(eng, smoothstep(0.3, 0.6, bm))
paint = np.maximum(paint, blur(bu_, 1.5 * S))
teal = np.maximum(teal, blur(bdn_, 1.5 * S))
eng = np.maximum(eng, line(bd - bb0 + 14 * S, 3 * S) + line(bd - bb1 - 14 * S, 3 * S))
print('pattern', time.time() - t0)

# slabs: large irregular-ish rectangles outside the medallion, seams follow nothing in particular
rng = np.random.default_rng(5)
wx = xx + (fbm(Ht, Wt, 6, 3, 11) - 0.5) * 14 * S; wy = yy + (fbm(Ht, Wt, 6, 3, 12) - 0.5) * 14 * S
sid = np.zeros((Ht, Wt), np.int64); dist = np.full((Ht, Wt), 1e4, f32)
row_h = 420 * S
for ri in range(-2, int(H / row_h) + 3):
    y0 = ri * row_h; y1 = y0 + row_h
    band = (wy >= y0) & (wy < y1)
    cuts = [-MX - rng.random() * 400 * S]
    while cuts[-1] < W + MX + 500 * S:
        cuts.append(cuts[-1] + (380 + rng.random() * 380) * S)
    cuts = np.array(cuts, f32)
    k = np.clip(np.searchsorted(cuts, wx[band], side='right') - 1, 0, len(cuts) - 2)
    d = np.minimum.reduce([wx[band] - cuts[k], cuts[k + 1] - wx[band], wy[band] - y0, y1 - wy[band]])
    sid[band] = (ri + 5) * 1000 + k; dist[band] = d
wr = np.hypot(wx - cx, wy - cy)
med = wr < R2 + 40 * S
sid[med] = 999999; dist[med] = (R2 + 40 * S) - wr[med]
dist = np.where(~med, np.minimum(dist, np.abs(wr - (R2 + 40 * S))), dist)

seam = 3.5 * S
hi_n = fbm(Ht, Wt, 90, 4, 21)
chips = np.clip((hi_n - 0.47) * 4, 0, 1) * (1 - smoothstep(0, 40 * S, dist)) * (0.8 + 0.8 * edge2)
t_ = np.clip((dist - seam) / (10 * S), 0, 1)
prof = np.sqrt(1 - (1 - t_) ** 2)
h = np.where(dist < seam, -6 * S * (1 - 0.5 * Q), 3 * S * hash1(sid, 1) + 6 * S * prof - 11 * S * chips)
h += (fbm(Ht, Wt, 40, 5, 23) - 0.5) * (3 + 3 * edge2) * S
h -= smoothstep(0.55, 0.78, fbm(Ht, Wt, 12, 4, 64)) * 4 * S
pits = smoothstep(0.80, 0.88, fbm(Ht, Wt, 420, 2, 63)) * (0.3 + 0.7 * edge2)
h -= pits * 2.5 * S
crn = fbm(Ht, Wt, 12, 4, 31)
crack = np.exp(-((crn - 0.5) / 0.0022) ** 2) * (fbm(Ht, Wt, 4, 2, 32) > 0.55)
crn2 = fbm(Ht, Wt, 26, 3, 33)
crack = np.maximum(crack, np.exp(-((crn2 - 0.5) / 0.0015) ** 2) * smoothstep(0.6, 0.95, rr) * (fbm(Ht, Wt, 5, 2, 34) > 0.55))
h -= crack * 4 * S
engs = blur(eng, 1.0 * S)
h -= engs * 4.5 * S * (1 - 0.4 * Q)
medm = smoothstep(R2 + 60 * S, R2 + 20 * S, r)          # the central medallion
print('height', time.time() - t0)

# albedo: warm sandstone, sun-bleached centre, red ochre in carved frets, faded turquoise inlay
base = np.array([0.82, 0.60, 0.38], f32)
n1 = fbm(Ht, Wt, 8, 5, 41); n2 = fbm(Ht, Wt, 300, 2, 42)
alb = base * (0.95 + 0.10 * hash1(sid, 5))[..., None] * (0.86 + 0.26 * n1[..., None]) * (0.93 + 0.12 * n2[..., None])
alb = alb * (1 - 0.25 * edge2[..., None]) + np.array([0.62, 0.42, 0.26], f32) * 0.25 * edge2[..., None]
alb *= (1 + 0.08 * (1 - smoothstep(0.0, 0.6, rr)))[..., None]
alb *= (1 - 0.30 * engs * (1 - 0.6 * Q))[..., None]
pa = paint * smoothstep(0.30, 0.65, fbm(Ht, Wt, 30, 3, 44)) * (0.6 + 0.4 * fbm(Ht, Wt, 200, 2, 46)) * (1 - 0.65 * medm)
alb = alb * (1 - 0.5 * pa[..., None]) + np.array([0.60, 0.25, 0.16], f32) * 0.5 * pa[..., None]
ia = np.maximum(inlay, teal * 0.8) * smoothstep(0.30, 0.55, fbm(Ht, Wt, 40, 3, 45)) * (1 - 0.65 * medm)
alb = alb * (1 - 0.6 * ia[..., None]) + np.array([0.30, 0.62, 0.56], f32) * 0.6 * ia[..., None]
f_ = 0.30 + 0.70 * smoothstep(seam * 0.5, seam * 1.6, dist)
alb *= (f_ + (1 - f_) * 0.6 * Q)[..., None]
alb *= (1 - 0.45 * crack)[..., None]
alb *= (1 - 0.20 * chips)[..., None]
alb *= (1 - 0.15 * pits)[..., None]
# moss and dark soil creeping into seams near the edges
seamz = 1 - smoothstep(seam, seam + 16 * S, dist)
moss = np.clip(seamz * smoothstep(0.6, 0.95, rr) * smoothstep(0.4, 0.6, fbm(Ht, Wt, 25, 3, 55)) + smoothstep(0.58, 0.45, fbm(Ht, Wt, 50, 4, 56)) * smoothstep(0.95, 1.12, rr), 0, 1)
moss = smoothstep(0.3, 0.6, moss)
mcol = np.array([0.32, 0.40, 0.16], f32) * (0.8 + 0.4 * fbm(Ht, Wt, 400, 2, 57))[..., None]
alb = alb * (1 - moss[..., None]) + mcol * moss[..., None]
h += moss * 2 * S

a = np.clip(alb, 0, 1)
Image.fromarray((a * 255 + 0.5).astype(np.uint8)).save(OUT + 'floor_albedo.png')
gyy, gxx = np.gradient(h.astype(f32))
n = np.stack([-gxx * 1.6, gyy * 1.6, np.ones_like(h)], -1); n /= np.linalg.norm(n, axis=-1, keepdims=True)
Image.fromarray(((n * 0.5 + 0.5) * 255 + 0.5).astype(np.uint8)).save(OUT + 'floor_normal.png')
mpp = 16.0 / W
json.dump({"margin": MARGIN, "R0": R0 * mpp, "R1": R1 * mpp, "R2": R2 * mpp}, open(OUT + 'layout.json', 'w'))
print('done', time.time() - t0)
