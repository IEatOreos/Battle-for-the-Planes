import sys, time, numpy as np
from pmcore import *
from scipy import ndimage as ndi
from PIL import Image
Wt = int(sys.argv[1]) if len(sys.argv) > 1 else 2048
MARGIN = 1.1                     # texture spans 1.1x the board in each direction
Ht = Wt * 9 // 16
W = int(round(Wt / MARGIN)); H = int(round(Ht / MARGIN))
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
edge = smoothstep(0.66, 1.0, rr)
edge2 = smoothstep(0.50, 0.95, rr)
R0 = 0.30 * 2160 * S; R1 = R0 + 0.085 * 2160 * S; R2 = R1 + 0.075 * 2160 * S
seam = 3.2 * S; bev = 9 * S
warp = 7 * S
wx = xx + (fbm(Ht, Wt, 6, 3, 11) - 0.5) * 2 * warp
wy = yy + (fbm(Ht, Wt, 6, 3, 12) - 0.5) * 2 * warp
# ---- stone ids + distance to stone edge
sid = np.zeros((Ht, Wt), np.int64); dist = np.zeros((Ht, Wt), f32)
top = np.zeros((Ht, Wt), f32)
# rectangular slabs (running bond, varied widths)
rng = np.random.default_rng(3)
row_h = 300 * S
oy = (cy - R2) % row_h - row_h - 2 * row_h
nrows = int((H + MY - oy) / row_h) + 3
for ri in range(nrows):
    y0 = oy + ri * row_h; y1 = y0 + row_h
    band = (wy >= y0) & (wy < y1)
    cuts = [-MX - rng.random() * 300 * S]
    while cuts[-1] < W + MX + 400 * S:
        cuts.append(cuts[-1] + (230 + rng.random() * 260) * S)
    cuts = np.array(cuts, f32)
    k = np.searchsorted(cuts, wx[band], side='right') - 1
    k = np.clip(k, 0, len(cuts) - 2)
    l = cuts[k]; rgt = cuts[k + 1]
    d = np.minimum.reduce([wx[band] - l, rgt - wx[band], wy[band] - y0, y1 - wy[band]])
    sid[band] = ri * 1000 + k; dist[band] = d
wr = np.hypot(wx - cx, wy - cy); wth = np.arctan2(wy - cy, wx - cx)
# arc paver ring
m = (wr >= R1) & (wr < R2)
N2 = 30; seg = 2 * np.pi / N2
a = (wth[m] + np.pi) / seg; k = np.floor(a)
d = np.minimum.reduce([wr[m] - R1, R2 - wr[m], (a - k) * seg * wr[m], (k + 1 - a) * seg * wr[m]])
sid[m] = 200000 + k.astype(np.int64); dist[m] = d
# wedge ring
m = (wr >= R0) & (wr < R1)
N1 = 24; seg = 2 * np.pi / N1
a = (wth[m] + np.pi + seg / 2) / seg; k = np.floor(a)
d = np.minimum.reduce([wr[m] - R0, R1 - wr[m], (a - k) * seg * wr[m], (k + 1 - a) * seg * wr[m]])
sid[m] = 100000 + k.astype(np.int64); dist[m] = d
wedge = m.astype(f32)
# disk
m = wr < R0
sid[m] = 50000; dist[m] = R0 - wr[m]
disk = m.astype(f32)
print('ids', time.time() - t0)

# per-stone attributes
u1 = hash1(sid, 1); u2 = hash1(sid, 2); u3 = hash1(sid, 3); u4 = hash1(sid, 4)
base = 4 * S * u1 + 14 * S * wedge  # wedges are raised
base += (1 - disk) * (1 - wedge) * 0
tiltx = (u2 - 0.5) * 0.012; tilty = (u3 - 0.5) * 0.012
base = base + (tiltx * (xx - cx) + tilty * (yy - cy)) * (1 - disk) * 0.08
# bevel profile
t = np.clip((dist - seam) / bev, 0, 1)
prof = np.sqrt(1 - (1 - t) ** 2)
hi_n = fbm(Ht, Wt, 90, 4, 21)
lo_n = fbm(Ht, Wt, 10, 5, 22)
chips = np.clip((hi_n - 0.47) * 4, 0, 1) * (1 - smoothstep(0, 36 * S, dist)) * (0.85 + 0.8 * edge2)
h = np.where(dist < seam, -5 * S, base + 6 * S * prof - 11 * S * chips)
# surface undulation + wear (calmer in the middle)
surf = (fbm(Ht, Wt, 40, 5, 23) - 0.5)
h += surf * (2.5 + 3.5 * edge2) * S
# chisel tooling: fine parallel grooves, a random direction per stone, softened where worn
ang = hash1(sid, 11) * np.pi
q = (xx * np.cos(ang) + yy * np.sin(ang)) / (16 * S) + (fbm(Ht, Wt, 60, 2, 61) - 0.5) * 1.2
tool = 0.5 + 0.5 * np.sin(q * 2 * np.pi)
toolamt = (0.4 + 0.6 * hash1(sid, 12)) * (1 - 0.8 * disk) * smoothstep(0.35, 0.6, fbm(Ht, Wt, 18, 3, 65)) * (0.55 + 0.45 * edge2) * smoothstep(seam, seam + 14 * S, dist)
wornpatch = smoothstep(0.52, 0.72, fbm(Ht, Wt, 10, 4, 62))
toolamt = toolamt * (1 - 0.75 * wornpatch)
h += (tool - 0.5) * 1.6 * S * toolamt
# drafted margin: a smooth chiselled band around each stone's edge
margin = smoothstep(seam + 20 * S, seam + 26 * S, dist)
h -= (1 - margin) * smoothstep(seam, seam + 8 * S, dist) * 1.2 * S * (1 - disk)
# pitting and worn hollows
pits = smoothstep(0.80, 0.88, fbm(Ht, Wt, 420, 2, 63)) * (0.25 + 0.75 * edge2)
h -= pits * 2.5 * S
hollow = smoothstep(0.55, 0.78, fbm(Ht, Wt, 14, 4, 64))
h -= hollow * 3.5 * S
# subtle engraved ring in disk
ring_r = R0 * 0.82
eng = np.exp(-((wr - ring_r) / (4 * S)) ** 2) * disk
h -= eng * 2.5 * S
# cracks
crn = fbm(Ht, Wt, 14, 4, 31)
crack = np.exp(-((crn - 0.5) / 0.0028) ** 2) * smoothstep(0.32, 0.9, rr) * (fbm(Ht, Wt, 4, 2, 32) > 0.5)
h -= crack * 4 * S

# ---- channels: four curved channels from ring to edges
cm = np.zeros((Ht, Wt), bool)
for q in range(4):
    ac = np.arctan2(9, 16)
    a0 = [ac, np.pi - ac, np.pi + ac, 2 * np.pi - ac][q] - 0.28
    s = np.linspace(0, 1, 4000)
    rad = R1 + s * 0.8 * W
    ang = a0 + 0.42 * np.clip((rad - R1) / (0.36 * W), 0, 3) ** 1.2
    px = (cx + MX + rad * np.cos(ang) * 1.0).astype(int); py = (cy + MY + rad * np.sin(ang)).astype(int)
    ok = (px >= 0) & (px < Wt) & (py >= 0) & (py < Ht)
    cm[py[ok], px[ok]] = True
cd = ndi.distance_transform_edt(~cm).astype(f32)
cw = 40 * S
chan_d = np.sqrt(np.clip(1 - (cd / cw) ** 2, 0, 1))
chan = chan_d * smoothstep(R1, R1 + 6 * S, wr)
h = np.where(chan > 0, np.minimum(h, 6 * S - chan * 20 * S), h)
chan_floor = (cd < cw - 6 * S) & (wr > R1)
# channel rim: thin raised lip stone
lip = np.exp(-((cd - cw) / (4 * S)) ** 2) * (wr > R1)
print('height', time.time() - t0)

# ---- albedo
stone = np.array([0.50, 0.53, 0.48], f32)
tint = np.stack([0.94 + 0.10 * u4, 0.95 + 0.08 * u1, 0.92 + 0.08 * u2], -1)
alb = stone * tint
alb *= (0.90 + 0.10 * hash1(sid, 7))[..., None]
alb[disk > 0] *= np.array([1.04, 1.03, 1.0], f32)
alb[wedge > 0] *= np.array([0.90, 0.93, 0.90], f32)
stain = lo_n - 0.5
alb *= (1 + stain * (0.18 + 0.35 * edge2))[..., None]
speck = fbm(Ht, Wt, 400, 2, 41) - 0.5
alb *= (1 + speck * (0.10 + 0.12 * edge2))[..., None]
# greenish weathering in low spots and near edges
green = np.array([0.38, 0.46, 0.33], f32)
gw = np.clip(smoothstep(0.45, 0.75, fbm(Ht, Wt, 18, 4, 42)) * (0.25 + 0.75 * edge2), 0, 1) * 0.45
alb = alb * (1 - gw[..., None]) + green * gw[..., None]
# lighter worn bevel tops
alb *= (1 + 0.10 * (prof * (dist < seam + bev * 1.4)))[..., None]
alb *= (1 - 0.04 * (tool - 0.5) * toolamt)[..., None]
alb *= (1 - 0.12 * pits)[..., None]
alb *= (1 + 0.07 * hollow * (1 - edge2))[..., None]   # polished, foot-worn hollows
alb *= (1 - 0.18 * chips)[..., None]
# seams dark
alb *= (0.35 + 0.65 * smoothstep(seam * 0.6, seam * 1.6, dist))[..., None]
# engraving darker
alb *= (1 - 0.25 * eng)[..., None]
alb *= (1 - 0.5 * crack)[..., None]
# channel floor: damp darker stone
alb = alb * (1 - 0.42 * chan[..., None]) + chan[..., None] * np.array([-0.02, 0.01, 0.0], f32)
alb = alb * (1 + 0.08 * lip[..., None])

# ---- moss: in seams and cracks near edges, patches near border
mn = fbm(Ht, Wt, 60, 5, 51)
seamz = 1 - smoothstep(seam, seam + 14 * S, dist)
moss_cov = np.clip(seamz * smoothstep(0.55, 0.95, rr) * 1.1 * smoothstep(0.35, 0.6, fbm(Ht, Wt, 25, 3, 55)) + smoothstep(0.58, 0.42, mn) * smoothstep(0.78, 1.08, rr) * 1.1 + chan * edge2 * 0.6 + crack * edge2, 0, 1)
moss_cov = np.clip(moss_cov * smoothstep(0.30, 0.55, fbm(Ht, Wt, 120, 3, 52) * 0.6 + mn * 0.6), 0, 1)
moss_cov = smoothstep(0.25, 0.6, moss_cov)
mtex = fbm(Ht, Wt, 500, 3, 53)
mosscol = np.stack([0.30 + 0.10 * mtex, 0.37 + 0.12 * mtex, 0.18 + 0.05 * mtex], -1) * (0.85 + 0.3 * fbm(Ht, Wt, 30, 3, 54))[..., None]
alb = alb * (1 - moss_cov[..., None]) + mosscol * moss_cov[..., None]
h = np.maximum(h, h * (1 - moss_cov) + moss_cov * (np.maximum(h, 0) + (2 + 3 * mtex) * S))
print('albedo', time.time() - t0)

OUT = sys.argv[2] if len(sys.argv) > 2 else ''

import json
# outputs: albedo (sRGB), tangent-space normal (OpenGL, +Y up), roughness-ish gloss
a = np.clip(alb, 0, 1)
Image.fromarray((a * 255 + 0.5).astype(np.uint8)).save(OUT + 'floor_albedo.png')
gyy, gxx = np.gradient(h.astype(np.float32))
k = 1.6
n = np.stack([-gxx * k, gyy * k, np.ones_like(h)], -1)
n /= np.linalg.norm(n, axis=-1, keepdims=True)
Image.fromarray(((n * 0.5 + 0.5) * 255 + 0.5).astype(np.uint8)).save(OUT + 'floor_normal.png')
# metric layout for the 3D builder (meters): board is 16 x 9, texture spans MARGIN x that
mpp = 16.0 / W
json.dump({"margin": MARGIN, "R0": R0 * mpp, "R1": R1 * mpp, "R2": R2 * mpp, "N1": 24,
           "seam": seam * mpp, "wedge_h": 14 * S * mpp}, open(OUT + 'layout.json', 'w'), indent=1)
print('done', time.time() - t0)
