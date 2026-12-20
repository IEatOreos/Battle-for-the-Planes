import sys, time, numpy as np
from pmcore import *
from scipy import ndimage as ndi
from PIL import Image
W = int(sys.argv[1]) if len(sys.argv) > 1 else 1920
H = W * 9 // 16
S = W / 3840.0
t0 = time.time()
yy, xx = np.mgrid[0:H, 0:W].astype(f32)
cx, cy = W / 2, H / 2
dx, dy = xx - cx, yy - cy
ex = np.abs(dx) / (W / 2); ey = np.abs(dy) / (H / 2)
rr = (ex ** 4 + ey ** 4) ** 0.25
edge = smoothstep(0.62, 1.05, rr)
edge2 = smoothstep(0.4, 0.95, rr)
def stretched(cells, oct_, seed, sx=8):
    small = fbm(H, max(8, W // sx), cells / sx, oct_, seed)
    return np.asarray(Image.fromarray(small, 'F').resize((W, H), Image.BICUBIC), f32)

# ---------- river
def river_y(x):
    t = x / W
    return cy + 0.11 * H * np.sin(t * 2 * np.pi * 1.0 + 0.5) + 0.035 * H * np.sin(t * 2 * np.pi * 3.1 + 1.0)
rx = np.linspace(-50 * S, W + 50 * S, 8000); ry = river_y(rx)
m = np.zeros((H, W), bool)
ok = (ry >= 0) & (ry < H) & (rx >= 0) & (rx < W)
m[ry[ok].astype(int), rx[ok].astype(int)] = True
rd = ndi.distance_transform_edt(~m).astype(f32)
rw = (36 + 18 * fbm(H, W, 10, 3, 5)) * S
bank = rw + 70 * S
water_lvl = 8 * S

# ---------- base rolling terrain
n1 = fbm(H, W, 3, 5, 1); n2 = fbm(H, W, 8, 5, 2); n3 = fbm(H, W, 40, 4, 3)
h = 44 * S + (n1 - 0.5) * 70 * S * (0.35 + 0.65 * edge2) + (n2 - 0.5) * 26 * S * (0.4 + edge2)
calm = 1 - smoothstep(0.3, 0.65, rr)
h = h * (1 - calm * 0.6) + calm * 0.6 * blur(h, 40 * S)
h -= 26 * S * np.exp(-(rd / (300 * S)) ** 2)
bt = smoothstep(rw, bank, rd)
h = h * bt + (1 - bt) * (water_lvl + 3 * S)
bed = water_lvl - 16 * S * np.clip(1 - rd / rw, 0, 1) ** 0.6
h = np.where(rd < rw, bed, h)

# ---------- lake (bottom right)
lake_d = np.hypot((xx - 0.865 * W) / (0.10 * W), (yy - 0.87 * H) / (0.115 * H)) + (fbm(H, W, 10, 3, 31) - 0.5) * 0.35
lt = smoothstep(0.95, 1.5, lake_d)
h = h * lt + (1 - lt) * (water_lvl + 3 * S)
lake = lake_d < 1.0
h = np.where(lake, water_lvl - 28 * S * np.clip(1 - lake_d, 0, 1) ** 0.5, h)

# ---------- mountains with radial ridges (top-left)
mt = np.zeros((H, W), f32); ridge_m = np.zeros((H, W), f32)
wn = fbm(H, W, 8, 3, 77); wn2 = fbm(H, W, 24, 3, 78)
for i, (px, py, sx, sy, ph, nr) in enumerate([(0.10, 0.17, 0.085, 0.17, 340, 7), (0.225, 0.08, 0.07, 0.13, 280, 6), (0.035, 0.46, 0.06, 0.14, 220, 5), (0.33, 0.04, 0.055, 0.10, 190, 5), (0.165, 0.36, 0.055, 0.11, 180, 5)]):
    X = (xx - px * W) / (sx * W); Y = (yy - py * H) / (sy * H)
    rho = np.hypot(X, Y); ang = np.arctan2(Y, X)
    a = ang / (2 * np.pi) * nr + (wn - 0.5) * 2.2 + (wn2 - 0.5) * 0.8 + rho * 0.9 + i * 0.37
    tri1 = 1 - np.abs((a % 1.0) - 0.5) * 2
    a2 = a * 2 + 0.3 + (wn2 - 0.5) * 1.5
    tri2 = 1 - np.abs((a2 % 1.0) - 0.5) * 2
    tri = (0.7 * tri1 + 0.3 * tri2 * smoothstep(0.3, 0.7, rho))
    tri = 0.6 + (tri - 0.6) * smoothstep(0.05, 0.35, rho)
    rhoe = rho * (1 - 0.18 * tri) + (wn - 0.5) * 0.15
    cone = np.clip(1 - rhoe, 0, 1)
    prof = cone ** 1.35
    hh = ph * S * prof * (0.72 + 0.28 * tri ** 1.5)
    sel = hh > mt
    mt = np.where(sel, hh, mt); ridge_m = np.where(sel, tri, ridge_m)
rough = (1 - np.abs(fbm(H, W, 40, 4, 301, pers=0.55) - 0.5) * 2) ** 2
mtm = smoothstep(10 * S, 80 * S, mt)
mt = mt + mtm * rough * 26 * S
h = h + mt

# ---------- mesas (right side), two-tier with strata
mesa_m = np.zeros((H, W), f32); mesa_top = np.zeros((H, W), f32)
for (mx, my, mr, mh) in [(0.925, 0.21, 0.07, 240), (0.82, 0.09, 0.055, 190), (0.975, 0.50, 0.045, 160), (0.875, 0.38, 0.032, 120), (0.735, 0.05, 0.028, 130)]:
    d = np.hypot(xx - mx * W, (yy - my * H) * 1.15) / (mr * W) + (fbm(H, W, 22, 3, int(mx * 1000)) - 0.5) * 0.45
    st1 = smoothstep(1.0, 0.94, d); st2 = smoothstep(0.70, 0.65, d)
    hm = mh * S * (0.62 * st1 + 0.38 * st2)
    h = np.maximum(h, hm + 20 * S * st1)
    mesa_m = np.maximum(mesa_m, st1)
    mesa_top = np.maximum(mesa_top, np.maximum(smoothstep(0.64, 0.58, d), smoothstep(0.73, 0.79, d) * smoothstep(0.93, 0.88, d)))
h += (n3 - 0.5) * 3 * S
print('height', time.time() - t0)

# ---------- albedo
gy, gx = np.gradient(h); slope = np.hypot(gx, gy) / S
g1 = fbm(H, W, 6, 4, 41); g2 = fbm(H, W, 25, 4, 42); g3 = fbm(H, W, 900 * S ** 0 , 2, 43)
gA = np.array([0.47, 0.56, 0.30], f32); gB = np.array([0.58, 0.60, 0.36], f32); gC = np.array([0.36, 0.48, 0.27], f32); gD = np.array([0.64, 0.60, 0.38], f32)
t1 = smoothstep(0.35, 0.65, g1)[..., None]; t2 = smoothstep(0.4, 0.7, g2)[..., None]
alb = gA * (1 - t1) + gB * t1
alb = alb * (1 - 0.45 * t2) + gC * 0.45 * t2
dry = smoothstep(0.6, 0.8, fbm(H, W, 4, 3, 44))[..., None] * 0.4
alb = alb * (1 - dry) + gD * dry
alb *= (0.92 + 0.16 * g3)[..., None]
# grass tufts (dark specks + tiny height)
tuft = smoothstep(0.62, 0.72, fbm(H, W, 600 * (W / 3840) ** 0 * 1.0, 2, 45)) * (0.4 + 0.6 * edge2)
alb *= (1 - 0.10 * tuft)[..., None]
h += tuft * 2 * S
# lush near water
lush = np.exp(-((rd - rw) / (120 * S)) ** 2)[..., None] * 0.45
alb = alb * (1 - lush) + gC * lush
# wildflower specks near edges
fl = (fbm(H, W, 700, 1, 46) > 0.80) & (edge2 > 0.4) & (fbm(H, W, 8, 2, 47) > 0.55)
flc = np.where((hash1(np.floor(xx / (6 * S)) + np.floor(yy / (6 * S)) * 1000, 1) > 0.5)[..., None], np.array([0.92, 0.88, 0.70], f32), np.array([0.80, 0.45, 0.55], f32))
alb = np.where(fl[..., None], flc, alb)
# mountain rock + snow
rockc = np.array([0.53, 0.51, 0.48], f32) * (0.78 + 0.35 * rough[..., None]) * (0.9 + 0.2 * g2[..., None])
rk = np.maximum(smoothstep(0.55, 1.0, slope) * smoothstep(20 * S, 60 * S, mt), smoothstep(40 * S, 100 * S, mt))
scree = smoothstep(15 * S, 50 * S, mt) * (1 - rk)
alb = alb * (1 - scree[..., None] * 0.5) + np.array([0.50, 0.52, 0.40], f32) * scree[..., None] * 0.5
alb = alb * (1 - rk[..., None]) + rockc * rk[..., None]
snow = smoothstep(200 * S, 235 * S, h + ridge_m * 45 * S + (g2 - 0.5) * 40 * S) * (mesa_m < 0.1)
alb = alb * (1 - snow[..., None]) + np.array([0.93, 0.95, 0.98], f32) * snow[..., None]
# mesas
mband = 0.5 + 0.5 * np.sin(h / (8 * S) + g2 * 3)
sand = np.array([0.80, 0.50, 0.33], f32) * (0.86 + 0.18 * mband[..., None])
alb = alb * (1 - mesa_m[..., None]) + sand * mesa_m[..., None]
side_alb = alb.copy()
mt_top = np.clip(mesa_top, 0, 1)[..., None] * 0.8
alb = alb * (1 - mt_top) + (gB * 0.85) * mt_top
# gravel banks
sb = smoothstep(rw + 26 * S, rw + 6 * S, rd) * (rd >= rw * 0.92)
sbl = smoothstep(1.22, 1.0, lake_d) * (lake_d >= 0.96)
sbm = np.maximum(sb, sbl)
grav = np.array([0.74, 0.70, 0.58], f32) * (0.85 + 0.3 * fbm(H, W, 500, 2, 48)[..., None])
alb = alb * (1 - sbm[..., None]) + grav * sbm[..., None]
side_alb = side_alb * (1 - sbm[..., None]) + grav * sbm[..., None]
print('albedo', time.time() - t0)

# ---------- path + bridge
bx = 0.27 * W; by = float(river_y(np.array([bx]))[0])
pm = np.zeros((H, W), bool)
tt = np.linspace(0, 1, 4000)
for (x0, y0, x1, y1, wig) in [(bx, by, 0.12 * W, H + 10, 60), (bx, by, 0.40 * W, -10, 45)]:
    px = x0 + (x1 - x0) * tt + wig * S * np.sin(tt * 7); py = y0 + (y1 - y0) * tt
    okp = (px >= 0) & (px < W) & (py >= 0) & (py < H)
    pm[py[okp].astype(int), px[okp].astype(int)] = True
pd = ndi.distance_transform_edt(~pm).astype(f32)
path = smoothstep(12 * S, 7 * S, pd) * (rd > rw + 6 * S) * (mt < 20 * S)
ruts = 1 - 0.25 * np.exp(-((pd - 4 * S) / (1.5 * S)) ** 2)
pc = np.array([0.68, 0.58, 0.42], f32) * ruts[..., None]
alb = alb * (1 - 0.8 * path[..., None]) + pc * 0.8 * path[..., None]
h -= path * 1.5 * S
bl = float(rw.max()) + 34 * S; bw = 24 * S
bm = (np.abs(xx - bx) < bw) & (np.abs(yy - by) < bl)
arch = water_lvl + 10 * S + 10 * S * np.cos(np.clip((yy - by) / bl, -1, 1) * np.pi / 2)
rail = np.abs(np.abs(xx - bx) - bw + 3 * S) < 3 * S
h = np.where(bm, np.maximum(h, arch + rail * 7 * S), h)
bc = np.array([0.66, 0.62, 0.56], f32) * (0.88 + 0.15 * (np.floor((yy - by) / (13 * S)) % 2))[..., None] * (1 - 0.15 * rail)[..., None]
alb = np.where(bm[..., None], bc, alb); side_alb = np.where(bm[..., None], bc * 0.9, side_alb)

# ---------- trees, rocks, reeds
rg = np.random.default_rng(17)
crown_n = fbm(H, W, 500, 2, 81)
tree_mask = np.zeros((H, W), f32)
def tree(x0, y0, rad, kind, col):
    pad = int(rad * 1.3) + 3
    xa, xb = int(max(0, x0 - pad)), int(min(W, x0 + pad)); ya, yb = int(max(0, y0 - pad)), int(min(H, y0 + pad))
    if xa >= xb or ya >= yb: return
    X = xx[ya:yb, xa:xb] - x0; Y = yy[ya:yb, xa:xb] - y0
    R = np.hypot(X, Y) / rad; A = np.arctan2(Y, X)
    cn = crown_n[ya:yb, xa:xb]
    g0 = h[int(np.clip(y0, 0, H - 1)), int(np.clip(x0, 0, W - 1))]
    if kind == 0:   # conifer: star-edged cone
        Re = R * (1 + 0.14 * np.cos(A * 7 + rad))
        ins = Re < 1
        th = g0 + rad * 2.4 * (1 - Re) ** 0.9 + rad * 0.3 + (cn - 0.5) * rad * 0.3
    else:           # broadleaf: lumpy dome of 3-4 lobes
        Re = R * (1 + 0.10 * np.cos(A * 4 + rad) - 0.12 * (cn - 0.5))
        ins = Re < 1
        th = g0 + rad * 0.9 + rad * 1.0 * np.sqrt(np.clip(1 - Re ** 2, 0, 1)) + (cn - 0.5) * rad * 0.45
    cur = h[ya:yb, xa:xb]; sel = ins & (th > cur)
    cur[sel] = th[sel]
    c = np.array(col, f32) * (0.88 + 0.25 * cn[..., None])
    alb[ya:yb, xa:xb][sel] = c[sel]
    side_alb[ya:yb, xa:xb][sel] = c[sel] * 0.75
    tree_mask[ya:yb, xa:xb][ins] = 1
con_cols = [(0.16, 0.30, 0.20), (0.19, 0.34, 0.22), (0.14, 0.27, 0.21)]
leaf_cols = [(0.30, 0.46, 0.20), (0.36, 0.50, 0.22), (0.26, 0.42, 0.22), (0.42, 0.52, 0.24)]
aut_cols = [(0.78, 0.50, 0.18), (0.70, 0.34, 0.16), (0.82, 0.66, 0.26)]
fw = smoothstep(0.35, 0.65, fbm(H, W, 5, 3, 61))
def forest_w(i, j):
    if pd[i, j] < 34 * S or mt[i, j] > 40 * S or rd[i, j] < rw[i, j] + 24 * S or lake_d[i, j] < 1.2 or mesa_m[i, j] > 0.05 or bm[i, j]: return 0
    return float(edge[i, j] * fw[i, j]) * 1.4 + float(smoothstep(15 * S, 0, mt[i, j]) * smoothstep(0, 10 * S, mt[i, j])) * 0.0
pts = []
for _ in range(int(9000)):
    px, py = rg.random() * W, rg.random() * H
    if forest_w(int(py), int(px)) > rg.random(): pts.append((px, py))
    if len(pts) > 2200: break
pts.sort(key=lambda p: p[1])
for (px, py) in pts:
    alt = 1 - min(1, py / H * 1.4)
    kind = 0 if rg.random() < 0.35 + 0.4 * (px < 0.5 * W) * (py < 0.6 * H) else 1
    if kind == 0: col = con_cols[rg.integers(3)]
    else: col = aut_cols[rg.integers(3)] if rg.random() < 0.10 else leaf_cols[rg.integers(4)]
    tree(px, py, (13 + rg.random() * 14) * S, kind, col)
# lone riverside trees
for k in range(90):
    for _ in range(50):
        px, py = rg.random() * W, rg.random() * H
        i, j = int(py), int(px); d = rd[i, j] - rw[i, j]
        if 26 * S < d < 140 * S and pd[i, j] > 30 * S and not bm[i, j] and lake_d[i, j] > 1.2 and rg.random() < 0.3 + 0.7 * edge2[i, j]: break
    else: continue
    tree(px, py, (12 + rg.random() * 10) * S, 1, leaf_cols[rg.integers(4)])
fshade = blur(tree_mask, 8 * S)
alb *= (1 - 0.25 * fshade * (1 - tree_mask))[..., None]
def boulder(px, py, rad, col):
    pad = int(rad) + 2
    xa, xb = int(max(0, px - pad)), int(min(W, px + pad)); ya, yb = int(max(0, py - pad)), int(min(H, py + pad))
    if xa >= xb or ya >= yb: return
    R = np.hypot(xx[ya:yb, xa:xb] - px, (yy[ya:yb, xa:xb] - py) * 1.2) / rad
    th = h[int(np.clip(py, 0, H - 1)), int(np.clip(px, 0, W - 1))] + rad * 0.6 * np.sqrt(np.clip(1 - R ** 2, 0, 1)) + (crown_n[ya:yb, xa:xb] - 0.5) * rad * 0.3
    sel = (R < 1) & (th > h[ya:yb, xa:xb])
    h[ya:yb, xa:xb][sel] = th[sel]; alb[ya:yb, xa:xb][sel] = np.array(col, f32) * (0.85 + 0.3 * crown_n[ya:yb, xa:xb][sel])[..., None]
# rocks along river banks and lake
for k in range(260):
    t = rg.random()
    px = t * W; py = float(river_y(np.array([px]))[0])
    i, j = int(np.clip(py, 0, H - 1)), int(np.clip(px, 0, W - 1))
    side = 1 if rg.random() < 0.5 else -1
    py2 = py + side * (rw[i, j] + rg.normal() * 6 * S)
    if abs(px - bx) < 60 * S: continue
    boulder(px, py2, (4 + rg.random() * 9) * S, (0.60, 0.58, 0.54))
for k in range(60):
    a = rg.random() * 2 * np.pi
    px = 0.865 * W + np.cos(a) * 0.10 * W * 1.02; py = 0.87 * H + np.sin(a) * 0.115 * H * 1.02
    if 0 <= px < W and 0 <= py < H: boulder(px, py, (4 + rg.random() * 8) * S, (0.62, 0.60, 0.55))
# scattered boulders near mountains
for k in range(70):
    px, py = rg.random() * 0.45 * W, rg.random() * 0.65 * H
    if 5 * S < mt[int(py), int(px)] < 60 * S: boulder(px, py, (6 + rg.random() * 12) * S, (0.55, 0.53, 0.50))
# reeds at lake/river edge
for k in range(260):
    if rg.random() < 0.6:
        a = rg.random() * 2 * np.pi; f = 0.93 + rg.random() * 0.12
        px = 0.865 * W + np.cos(a) * 0.10 * W * f; py = 0.87 * H + np.sin(a) * 0.115 * H * f
    else:
        px = rg.random() * W; py = float(river_y(np.array([px]))[0]) + (1 if rg.random() < 0.5 else -1) * rw[int(np.clip(float(river_y(np.array([px]))[0]), 0, H - 1)), int(np.clip(px, 0, W - 1))] * (0.95 + 0.15 * rg.random())
        if rg.random() < 0.6 or edge2[int(np.clip(py, 0, H - 1)), int(np.clip(px, 0, W - 1))] < 0.3: continue
    if not (0 <= px < W and 0 <= py < H): continue
    r_ = (2.5 + rg.random() * 2) * S
    pad = int(r_) + 2
    xa, xb = int(max(0, px - pad)), int(min(W, px + pad)); ya, yb = int(max(0, py - pad)), int(min(H, py + pad))
    R = np.hypot(xx[ya:yb, xa:xb] - px, yy[ya:yb, xa:xb] - py) / r_
    th = water_lvl + (6 + rg.random() * 7) * S * (1 - R)
    sel = (R < 1) & (th > h[ya:yb, xa:xb])
    h[ya:yb, xa:xb][sel] = th[sel]; alb[ya:yb, xa:xb][sel] = np.array([0.55, 0.60, 0.32], f32) * (0.85 + 0.3 * rg.random())
    side_alb[ya:yb, xa:xb][sel] = np.array([0.48, 0.54, 0.28], f32)
print('objects', time.time() - t0)

# ---------- water
water = ((rd < rw) | lake) & ~bm & (h <= water_lvl + 0.5 * S)
depth = np.clip(water_lvl - blur(h, 5 * S), 0, None)
wt = smoothstep(0, 14 * S, depth)[..., None]
shallow = np.array([0.44, 0.68, 0.66], f32); deep = np.array([0.13, 0.33, 0.52], f32)
wc = shallow * (1 - wt) + deep * wt
flow = stretched(160, 3, 91, sx=10)
lakerip = fbm(H, W, 120, 3, 92)
rip = np.where(lake, lakerip, flow)
wc *= (0.94 + 0.12 * rip)[..., None]
edgefoam = np.exp(-((rd - rw) / (3 * S)) ** 2) * (rd <= rw)
wc = wc * (1 - 0.35 * edgefoam[..., None]) + 0.35 * edgefoam[..., None] * np.array([0.88, 0.94, 0.95], f32)
alb = np.where(water[..., None], wc, alb)
hw = np.where(water, water_lvl + (rip - 0.5) * 1.2 * S, h)
spec = np.where(water, 1.4, 0.0).astype(f32)

rgb, _ = shade(hw.astype(f32), alb.astype(f32), S, spec=spec, tilt=0.38, side_alb=side_alb.astype(f32), shadow_len=380, course=10000, strata=mesa_m.astype(f32))
# sun glints on water
gl = water * smoothstep(0.70, 0.78, stretched(400, 2, 93, sx=4)) * 0.12
rgb += gl[..., None]
haze = (1 - yy / H) ** 3 * 0.10
rgb = rgb * (1 - haze[..., None]) + np.array([0.76, 0.83, 0.90], f32) * haze[..., None]
g = np.clip(((xx / W) + (yy / H)) / 2, 0, 1)[..., None]
rgb = rgb * (np.array([1.07, 1.03, 0.96], f32) * (1 - g) + np.array([0.94, 0.98, 1.04], f32) * g)
vig = 1 - 0.20 * smoothstep(0.6, 1.15, rr)
rgb = np.clip(rgb * vig[..., None] * 1.14, 0, 1)
# gentle desaturation for card readability
lum = rgb.mean(-1, keepdims=True)
rgb = lum + (rgb - lum) * 0.88
rgb = rgb * rgb * (3 - 2 * rgb) * 0.3 + rgb * 0.7
save(rgb, sys.argv[2] if len(sys.argv) > 2 else 'terrain2.png')
print('done', time.time() - t0)
