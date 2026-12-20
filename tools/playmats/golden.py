import sys, time, numpy as np
from pmcore import *
from scipy import ndimage as ndi
W = int(sys.argv[1]) if len(sys.argv) > 1 else 1920
OW, OH = W, W * 9 // 16
H = W * 9 // 16
S = W / 3840.0
t0 = time.time()
yy, xx = np.mgrid[0:H, 0:W].astype(f32)
cx, cy = W / 2, H / 2
dx, dy = xx - cx, yy - cy
r = np.hypot(dx, dy); th = np.arctan2(dy, dx)
ex = np.abs(dx) / (W / 2); ey = np.abs(dy) / (H / 2)
rr = (ex ** 4 + ey ** 4) ** 0.25
edge = smoothstep(0.62, 1.0, rr)

def line(d, w, soft):
    return smoothstep(w + soft, w, np.abs(d))

P = 300 * S  # lattice period
# slabs: big square slabs aligned with lattice (2x2 cells)
gx_ = (xx - cx) / (2 * P); gy_ = (yy - cy) / (2 * P)
fx = gx_ - np.floor(gx_); fy = gy_ - np.floor(gy_)
sd = np.minimum(np.minimum(fx, 1 - fx), np.minimum(fy, 1 - fy)) * 2 * P
sid = (np.floor(gx_) * 31 + np.floor(gy_) * 17)
Rm = 0.36 * H   # medallion radius
Rc = Rm + 30 * S
sd = np.where(r < Rc, np.minimum(Rc - r, sd * 0 + 1e4), np.minimum(sd, r - Rc + 0 * sd))
sid = np.where(r < Rc, 999, sid)
inner = 0.60 * H
# engraving mask (0..1) and inlay mask
eng = np.zeros((H, W), f32); inlay = np.zeros((H, W), f32)
lw = 3.0 * S; sf = 1.5 * S
# octagon lattice outside medallion
u = (xx - cx) / P; v = (yy - cy) / P
lu = (u - np.floor(u) - 0.5) * P; lv = (v - np.floor(v) - 0.5) * P
oct_d = np.maximum(np.maximum(np.abs(lu), np.abs(lv)), (np.abs(lu) + np.abs(lv)) / np.sqrt(2)) - P * 0.42
lat = line(oct_d, lw * 0.8, sf)
# small diamond in each octagon center
dia = line((np.abs(lu) + np.abs(lv)) - P * 0.12, lw * 0.7, sf)
lat = np.maximum(lat, dia)
latmask = smoothstep(Rm + 40 * S, Rm + 70 * S, r)
eng = np.maximum(eng, lat * latmask * 0.85)
# medallion: concentric rings + 8 point star + petal rosette
for R_, w_, inl in [(Rm, 5 * S, 1), (Rm - 22 * S, 2.5 * S, 0), (Rm * 0.78, 3 * S, 1), (Rm * 0.30, 3 * S, 1), (Rm * 0.26, 2 * S, 0)]:
    m = line(r - R_, w_, sf)
    eng = np.maximum(eng, m); inlay = np.maximum(inlay, m * inl)
def sq(ang, half):
    ca, sa = np.cos(ang), np.sin(ang)
    U = dx * ca + dy * sa; V = -dx * sa + dy * ca
    return np.maximum(np.abs(U), np.abs(V)) - half
half = Rm * 0.78 / np.sqrt(2) * 0.999
s1 = sq(0, half); s2 = sq(np.pi / 4, half)
star = line(np.minimum(np.maximum(s1, -s2) * 0 + s1, 1e9), lw, sf) * (s2 > -lw * 2)
star = np.maximum(line(s1, lw, sf) * (s2 > 0 - lw), line(s2, lw, sf) * (s1 > 0 - lw))
eng = np.maximum(eng, star)
# rosette petals in the ring band between Rm*0.78 and Rm-22
band_c = (Rm * 0.78 + Rm - 22 * S) / 2
nP = 32
ph = (th / (2 * np.pi) * nP) % 1.0 - 0.5
petal = line(np.hypot(ph * 2 * np.pi * band_c / nP / 1.0, (r - band_c) * 0.55) - 22 * S, 2 * S, sf)
eng = np.maximum(eng, petal * (r > Rm * 0.78 + 6 * S) * (r < Rm - 28 * S))
# radiating spokes inside small circle
spk = line(((th / (2 * np.pi) * 12) % 1.0 - 0.5) * 2 * np.pi * r / 12, 2 * S, sf) * (r < Rm * 0.26) * (r > 60 * S)
eng = np.maximum(eng, spk)
# border band
bx0 = 150 * S; by0 = 150 * S
bd = np.minimum(np.minimum(xx - bx0, W - bx0 - xx), np.minimum(yy - by0, H - by0 - yy))
eng = np.maximum(eng, line(bd, 4 * S, sf))
eng = np.maximum(eng, line(bd - 60 * S, 2.5 * S, sf))
# chevrons in the band
along = np.where(np.abs(dx) / (W / 2 - bx0) > np.abs(dy) / (H / 2 - by0), yy, xx)
chev = line(np.abs(((along / (60 * S)) % 1.0) - 0.5) * 60 * S - (bd - 30 * S) * 0.0 - np.abs(bd - 30 * S) * 0.9 - 4 * S, 2 * S, sf)
eng = np.maximum(eng, chev * (bd > 6 * S) * (bd < 56 * S))
eng = np.maximum(eng, line(bd, 4 * S, sf))
eng *= (bd > -2 * S)
latmask2 = (bd > 66 * S)
eng = np.where(bd < 66 * S, np.maximum(eng * (bd < 66 * S) * (lat < 0.01 + 1), 0) * np.maximum((bd < 66 * S) * 1.0, 0), eng)
print('pattern', time.time() - t0)

# heights
seam = 2.5 * S
h = 8 * S + 2 * S * hash1(sid, 1)
prof = np.sqrt(1 - (1 - np.clip((sd - seam) / (6 * S), 0, 1)) ** 2)
h = np.where(sd < seam, 2 * S, h - 4 * S * (1 - prof))
wear = fbm(H, W, 30, 5, 3)
h += (wear - 0.5) * 2.0 * S
h -= eng * 3.5 * S
h += inlay * 1.2 * S

# albedo: warm sandstone
base = np.array([0.78, 0.66, 0.50], f32)
tint = 0.92 + 0.12 * hash1(sid, 5)
alb = base * tint[..., None]
mott = fbm(H, W, 12, 5, 7)
alb *= (0.88 + 0.24 * mott)[..., None]
alb *= (0.93 + 0.12 * fbm(H, W, 300, 2, 8))[..., None]
# veins
vn = fbm(H, W, 8, 5, 9)
vein = np.exp(-((vn - 0.5) / 0.004) ** 2)
alb = alb * (1 - 0.12 * vein[..., None])
# medallion stone slightly lighter
alb *= (1 + 0.05 * (r < Rm))[..., None]
alb *= (1 - 0.22 * eng)[..., None]
gold = np.array([0.95, 0.74, 0.30], f32)
alb = alb * (1 - inlay[..., None] * 0.9) + gold * 0.9 * inlay[..., None]
alb *= (0.35 + 0.65 * smoothstep(seam * 0.5, seam * 1.5, sd))[..., None]
spec = 0.15 + 1.4 * inlay
print('albedo', time.time() - t0)

side_alb = alb.copy()
# ---- corner ornaments
def octprism(x0, y0, rad, ht, col, seed, top_col=None, tiers=((1.0, 0.0),)):
    pad = int(rad * 1.2) + 4
    xa, xb = int(max(0, x0 - pad)), int(min(W, x0 + pad)); ya, yb = int(max(0, y0 - pad)), int(min(H, y0 + pad))
    X = xx[ya:yb, xa:xb] - x0; Y = yy[ya:yb, xa:xb] - y0
    od = np.maximum(np.maximum(np.abs(X), np.abs(Y)), (np.abs(X) + np.abs(Y)) / np.sqrt(2))
    cur = h[ya:yb, xa:xb]
    for (rf, hf) in tiers:
        ins = od < rad * rf
        bev = np.clip((rad * rf - od) / (6 * S), 0, 1) ** 0.5
        hh = cur * 0 + ht * hf + ht * 0 + bev * 3 * S + (ht if hf == 0 else 0)
        sel = ins & (hh > cur)
        cur[sel] = hh[sel]
        c = np.array(col, f32) * (0.9 + 0.2 * fbm(yb - ya, xb - xa, 6, 3, seed)[..., None])
        alb[ya:yb, xa:xb][sel] = (c if top_col is None else np.array(top_col, f32))[sel] if top_col is None else np.array(top_col, f32)
        side_alb[ya:yb, xa:xb][sel] = c[sel]

def disc(x0, y0, rad, z, col, side_col=None, dome=0.0, sp=0.0):
    pad = int(rad) + 3
    xa, xb = int(max(0, x0 - pad)), int(min(W, x0 + pad)); ya, yb = int(max(0, y0 - pad)), int(min(H, y0 + pad))
    R = np.hypot(xx[ya:yb, xa:xb] - x0, yy[ya:yb, xa:xb] - y0) / rad
    ins = R < 1
    hh = z + dome * np.sqrt(np.clip(1 - R ** 2, 0, 1)) + 2 * S * np.clip((1 - R) * 8, 0, 1)
    cur = h[ya:yb, xa:xb]; sel = ins & (hh > cur); cur[sel] = hh[sel]
    alb[ya:yb, xa:xb][sel] = np.array(col, f32)
    side_alb[ya:yb, xa:xb][sel] = np.array(side_col if side_col else col, f32)
    spec[ya:yb, xa:xb][sel] = sp

def ring(x0, y0, r0, r1, z, col, sp=0.8):
    pad = int(r1) + 3
    xa, xb = int(max(0, x0 - pad)), int(min(W, x0 + pad)); ya, yb = int(max(0, y0 - pad)), int(min(H, y0 + pad))
    R = np.hypot(xx[ya:yb, xa:xb] - x0, yy[ya:yb, xa:xb] - y0)
    ins = (R < r1) & (R > r0)
    t = (R - r0) / (r1 - r0)
    hh = z + 6 * S * np.sin(np.clip(t, 0, 1) * np.pi)
    cur = h[ya:yb, xa:xb]; sel = ins & (hh > cur); cur[sel] = hh[sel]
    alb[ya:yb, xa:xb][sel] = np.array(col, f32); side_alb[ya:yb, xa:xb][sel] = np.array(col, f32) * 0.8
    spec[ya:yb, xa:xb][sel] = sp

def leaf(x0, y0, L, wd, ang, col, curl, z0=None, lift=0.0):
    pad = int(L * 0.6) + 4
    xa, xb = int(max(0, x0 - pad)), int(min(W, x0 + pad)); ya, yb = int(max(0, y0 - pad)), int(min(H, y0 + pad))
    if xa >= xb or ya >= yb: return
    X = xx[ya:yb, xa:xb] - x0; Y = yy[ya:yb, xa:xb] - y0
    ca, sa = np.cos(ang), np.sin(ang)
    U = (X * ca + Y * sa) / (L / 2); V = (-X * sa + Y * ca)
    V = V - curl * U ** 2 * wd
    hw = wd * np.clip(1 - U ** 2, 0, 1) ** 0.75 * (1 - 0.25 * U)
    inside = (np.abs(U) < 1) & (np.abs(V) < hw)
    vn = np.where(hw > 0, V / np.maximum(hw, 1e-3), 0)
    thick = (2.0 + 2.5 * (1 - vn ** 2)) * S
    cur = h[ya:yb, xa:xb]
    under = ndi.uniform_filter(cur, size=max(3, int(L * 0.5))) if z0 is None else z0 - lift * (U + 1) / 2 * L * 0.5
    nh = under + thick + 1 * S
    cur[inside] = np.maximum(cur[inside], nh[inside] if np.ndim(nh) else nh)
    rib = np.exp(-(vn / 0.08) ** 2) * (np.abs(U) < 0.95)
    rim = smoothstep(0.75, 1.0, np.abs(vn))
    c = np.array(col, f32) * (0.85 + 0.2 * (1 - np.abs(vn)))[..., None]
    c = c * (1 - 0.3 * rib[..., None]) * (1 - 0.3 * rim[..., None])
    alb[ya:yb, xa:xb][inside] = c[inside]
    side_alb[ya:yb, xa:xb][inside] = c[inside] * 0.7
    spec[ya:yb, xa:xb][inside] = 0.3

rg = np.random.default_rng(5)
leafcols = [(0.24, 0.46, 0.30), (0.30, 0.52, 0.28), (0.20, 0.40, 0.32), (0.36, 0.56, 0.30)]
flowercols = [(0.80, 0.22, 0.20), (0.62, 0.30, 0.62), (0.95, 0.86, 0.70), (0.90, 0.55, 0.20)]
stone2 = (0.74, 0.58, 0.40)
bronze = (0.70, 0.50, 0.24); teal = (0.30, 0.58, 0.54)
def planter(x0, y0, rad, ht, big=True, seed=0):
    # stepped octagonal pedestal
    octprism(x0, y0, rad, ht * 0.55, stone2, seed)
    octprism(x0, y0, rad * 0.82, ht * 0.80, (0.80, 0.64, 0.45), seed + 1)
    # urn
    disc(x0, y0, rad * 0.70, ht * 0.80, teal, side_col=(0.26, 0.50, 0.46), dome=ht * 0.25, sp=0.6)
    ring(x0, y0, rad * 0.58, rad * 0.72, ht * 1.02, bronze, 1.2)
    disc(x0, y0, rad * 0.58, ht * 0.98, (0.22, 0.16, 0.10))  # soil
    # foliage spilling out
    n = 46 if big else 26
    for j in range(n):
        a = rg.random() * 2 * np.pi
        dist = rad * (0.15 + rg.random() * 0.75)
        L = (70 + rg.random() * 90) * S * (1 if big else 0.8)
        lx = x0 + np.cos(a) * (dist + L * 0.35); ly = y0 + np.sin(a) * (dist + L * 0.35)
        z = ht * 1.05 + 30 * S * (1 - dist / rad) + 12 * S * rg.random()
        leaf(lx, ly, L, L * (0.18 + 0.1 * rg.random()), a + (rg.random() - 0.5) * 0.6, np.array(leafcols[rg.integers(4)]) * (0.85 + 0.3 * rg.random()), (rg.random() - 0.5) * 0.6, z0=z, lift=0.35)
    for j in range(14 if big else 7):
        a = rg.random() * 2 * np.pi; dist = rad * rg.random() * 0.8
        fx_ = x0 + np.cos(a) * dist; fy_ = y0 + np.sin(a) * dist
        col = flowercols[rg.integers(4)]
        for p in range(5):
            pa = p * 2 * np.pi / 5 + rg.random()
            leaf(fx_ + np.cos(pa) * 9 * S, fy_ + np.sin(pa) * 9 * S, 22 * S, 8 * S, pa, col, 0, z0=ht * 1.05 + 50 * S)
        disc(fx_, fy_, 5 * S, ht * 1.05 + 56 * S, (0.95, 0.80, 0.30))

# upper corners: big planters + a carved obelisk stub
planter(300 * S, 330 * S, 190 * S, 210 * S, True, 1)
planter(W - 300 * S, 330 * S, 190 * S, 210 * S, True, 2)
octprism(640 * S, 190 * S, 70 * S, 260 * S, (0.82, 0.66, 0.46), 3)
disc(640 * S, 190 * S, 40 * S, 262 * S, bronze, dome=30 * S, sp=1.2)
octprism(W - 640 * S, 190 * S, 70 * S, 260 * S, (0.82, 0.66, 0.46), 4)
disc(W - 640 * S, 190 * S, 40 * S, 262 * S, bronze, dome=30 * S, sp=1.2)
# lower corners: smaller planters
planter(250 * S, H - 230 * S, 130 * S, 110 * S, False, 5)
planter(W - 250 * S, H - 230 * S, 130 * S, 110 * S, False, 6)
# ground foliage creeping along the top edge between pillars
for (gx0, gy0, nn) in [(380 * S, 60 * S, 22), (W - 380 * S, 60 * S, 22), (90 * S, 520 * S, 16), (W - 90 * S, 520 * S, 16), (360 * S, H - 80 * S, 12), (W - 360 * S, H - 80 * S, 12)]:
    for j in range(nn):
        L = (60 + rg.random() * 70) * S
        leaf(gx0 + rg.normal() * 70 * S, gy0 + rg.normal() * 55 * S, L, L * 0.25, rg.random() * 6.3, np.array(leafcols[rg.integers(4)]) * (0.8 + 0.3 * rg.random()), (rg.random() - 0.5) * 0.6)
print('ornaments', time.time() - t0)

rgb, _ = shade(h.astype(f32), alb.astype(f32), S, spec=spec.astype(f32), tilt=0.33, side_alb=side_alb.astype(f32),
               sun=(1.0, 0.93, 0.80), amb=(0.58, 0.55, 0.56), course=70)
g = np.clip(((xx / W) + (yy / H)) / 2, 0, 1)[..., None]
rgb = rgb * (np.array([1.06, 1.02, 0.95], f32) * (1 - g) + np.array([0.96, 0.97, 1.02], f32) * g)
vig = 1 - 0.22 * smoothstep(0.55, 1.15, rr)
rgb = np.clip(rgb * vig[..., None] * 1.12, 0, 1)
rgb = rgb * rgb * (3 - 2 * rgb) * 0.3 + rgb * 0.7
save(rgb, sys.argv[2] if len(sys.argv) > 2 else 'golden.png', OW, OH)
print('done', time.time() - t0)
