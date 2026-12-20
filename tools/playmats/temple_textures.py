# Warm stone, mosaic and tropical leaf textures for the sun-temple board.
import sys, numpy as np
from PIL import Image
from pmcore import fbm, smoothstep, blur, hash1
OUT = sys.argv[1]; f32 = np.float32
def tile_fbm(n, cells, octv, seed):
    a = fbm(n, n, cells, octv, seed)
    b = np.roll(np.roll(a, n // 2, 0), n // 2, 1)
    y, x = np.mgrid[0:n, 0:n] / n
    w = np.clip(np.minimum(np.minimum(x, 1 - x), np.minimum(y, 1 - y)) * 6, 0, 1)
    return a * w + b * (1 - w)
def save(a, name): Image.fromarray((np.clip(a, 0, 1) * 255 + 0.5).astype(np.uint8)).save(OUT + name)
def normal_from(hgt, k):
    gy, gx = np.gradient(hgt)
    n = np.stack([-gx * k, gy * k, np.ones_like(hgt)], -1); n /= np.linalg.norm(n, axis=-1, keepdims=True)
    return n * 0.5 + 0.5
N = 1024
# warm sandstone blocks
n1 = tile_fbm(N, 6, 5, 1); n2 = tile_fbm(N, 40, 3, 2); n3 = tile_fbm(N, 3, 3, 3)
alb = np.array([0.80, 0.60, 0.40], f32) * (0.80 + 0.32 * n1[..., None]) * (0.92 + 0.14 * n2[..., None])
moss = smoothstep(0.70, 0.78, n3)[..., None] * 0.5
alb = alb * (1 - moss) + np.array([0.36, 0.42, 0.18], f32) * moss
save(alb, 'stone_albedo.png')
crk = (1 - np.abs(tile_fbm(N, 10, 3, 4) - 0.5) * 2) ** 10
save(normal_from(n1 * 8 + n2 * 2 - crk * 4, 2.0), 'stone_normal.png')
# mosaic: jittered tesserae coloured by a stepped pattern, with grout
T = 32                      # tesserae per tile edge
y, x = np.mgrid[0:N, 0:N].astype(f32)
cell = N / T
jx = x + (tile_fbm(N, 60, 2, 5) - 0.5) * cell * 0.5; jy = y + (tile_fbm(N, 60, 2, 6) - 0.5) * cell * 0.5
cx_ = np.floor(jx / cell) % T; cy_ = np.floor(jy / cell) % T
fx = jx / cell - np.floor(jx / cell); fy = jy / cell - np.floor(jy / cell)
grout = np.minimum(np.minimum(fx, 1 - fx), np.minimum(fy, 1 - fy))
# pattern on the tessera grid: stepped diagonal bands + border rows
k = (cy_ + np.floor(cx_ / 2)) % 10
pal = np.array([[0.22, 0.58, 0.54], [0.70, 0.28, 0.18], [0.88, 0.80, 0.62], [0.82, 0.62, 0.22]], f32)
idx = np.select([k < 3, k < 4, k < 7, k < 8], [0, 2, 1, 2], 3).astype(int)
idx = np.where(idx == 3, 2, idx)
idx = np.where((cy_ < 2) | (cy_ >= T - 2), 3, idx)
col = pal[idx] * (0.85 + 0.25 * hash1(cx_ * 131 + cy_ * 7, 3))[..., None]
col *= (0.9 + 0.15 * tile_fbm(N, 8, 3, 7))[..., None]
gm = smoothstep(0.04, 0.10, grout)[..., None]
alb = col * gm + np.array([0.55, 0.47, 0.38], f32) * (1 - gm)
save(alb, 'mosaic_albedo.png')
save(normal_from(smoothstep(0.03, 0.12, grout) * 4 + n2 * 0.5, 2.0), 'mosaic_normal.png')
# tropical leaf + petal atlas (4 x 2 tiles), drawn along x
TS = 256
cols = [(0.20, 0.44, 0.20), (0.26, 0.50, 0.18), (0.16, 0.36, 0.20), (0.32, 0.52, 0.22),
        (0.86, 0.16, 0.12), (0.95, 0.70, 0.18), (0.92, 0.40, 0.14), (0.18, 0.40, 0.24)]
atlas = np.zeros((2 * TS, 4 * TS, 3), f32)
yy, xx = (np.mgrid[0:TS, 0:TS].astype(f32) + 0.5) / TS
u = xx * 2 - 1; v = (yy - 0.5) * 2
for i, c in enumerate(cols):
    c = np.array(c, f32)
    if i < 4 or i == 7:
        rib = np.exp(-(v / 0.04) ** 2)
        lat = np.exp(-(((np.abs(v) * 1.6 + u * 1.0) * 5) % 1.0 - 0.5) ** 2 / 0.006) * (np.abs(v) > 0.06)
        tone = (0.82 + 0.25 * (1 - np.abs(v))) * (1 + 0.35 * rib) * (1 - 0.18 * lat)
        tone *= 0.9 + 0.2 * fbm(TS, TS, 6, 3, 60 + i)
        col = c * tone[..., None]
        col = col * (1 - 0.3 * smoothstep(0.8, 1.0, np.abs(v)))[..., None]
    else:
        tone = 0.75 + 0.35 * (1 - np.abs(v)) * (0.5 + 0.5 * (u + 1) / 2)
        col = c * tone[..., None]
        col = col * (1 - 0.35 * np.exp(-((u + 1) / 0.25) ** 2))[..., None]   # darker throat
    atlas[(i // 4) * TS:(i // 4 + 1) * TS, (i % 4) * TS:(i % 4 + 1) * TS] = col
save(atlas, 'leaf_atlas.png')
print('ok')
