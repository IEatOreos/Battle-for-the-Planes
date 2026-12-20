# stone + leaf atlas textures for the 3D courtyard
import sys, numpy as np
from PIL import Image
from pmcore import fbm, smoothstep, blur
OUT = sys.argv[1]
f32 = np.float32
def tile_fbm(n, cells, octv, seed):
    # tileable-ish: blend with shifted copy
    a = fbm(n, n, cells, octv, seed)
    b = np.roll(a, n // 2, 0); b = np.roll(b, n // 2, 1)
    y, x = np.mgrid[0:n, 0:n] / n
    w = (np.minimum(np.minimum(x, 1 - x), np.minimum(y, 1 - y)) * 2)
    w = np.clip(w * 3, 0, 1)
    return a * w + b * (1 - w)
N = 1024
n1 = tile_fbm(N, 6, 5, 1); n2 = tile_fbm(N, 40, 3, 2); n3 = tile_fbm(N, 3, 3, 3)
base = np.array([0.52, 0.54, 0.49], f32)
alb = base * (0.82 + 0.3 * n1[..., None]) * (0.92 + 0.14 * n2[..., None])
moss = smoothstep(0.58, 0.68, n3)[..., None] * 0.7
alb = alb * (1 - moss) + np.array([0.33, 0.42, 0.20], f32) * moss * (0.85 + 0.3 * n2[..., None])
Image.fromarray((np.clip(alb, 0, 1) * 255).astype(np.uint8)).save(OUT + 'stone_albedo.png')
hgt = n1 * 6 + n2 * 2 + (1 - np.abs(tile_fbm(N, 12, 3, 4) - 0.5) * 2) ** 8 * -3
gy, gx = np.gradient(hgt)
nm = np.stack([-gx * 2, gy * 2, np.ones_like(hgt)], -1); nm /= np.linalg.norm(nm, axis=-1, keepdims=True)
Image.fromarray(((nm * 0.5 + 0.5) * 255).astype(np.uint8)).save(OUT + 'stone_normal.png')
# leaf atlas: 4 x 2 tiles of 256, leaf drawn along x, color fills tile (mesh outline cuts shape)
T = 256
cols = [(0.36, 0.47, 0.22), (0.27, 0.40, 0.20), (0.44, 0.52, 0.26), (0.31, 0.43, 0.26),
        (0.74, 0.55, 0.24), (0.66, 0.44, 0.18), (0.80, 0.63, 0.30), (0.58, 0.38, 0.17)]
atlas = np.zeros((2 * T, 4 * T, 3), f32)
y, x = (np.mgrid[0:T, 0:T].astype(f32) + 0.5) / T
u = x * 2 - 1; v = (y - 0.5) * 2
for i, c in enumerate(cols):
    tx, ty = i % 4, i // 4
    c = np.array(c, f32)
    shade = 0.85 + 0.2 * (1 - np.abs(v))
    rib = np.exp(-(v / 0.035) ** 2)
    veins = np.exp(-((np.abs(v) * 2.2 - (u + 1) * 0.0 - ((u * 6 + np.abs(v) * 4) % 1.0)) ** 2) / 0.004) * (np.abs(v) < 0.8)
    vn = 0.5 + 0.5 * np.cos((np.abs(v) * 3 - u * 6) * np.pi)
    noise = fbm(T, T, 8, 3, 50 + i)
    col = c * (shade * (1 - 0.28 * rib) * (0.94 + 0.06 * vn) * (0.88 + 0.24 * noise))[..., None]
    # brown edge burn on amber leaves
    if i >= 4:
        col = col * (1 - 0.25 * smoothstep(0.6, 1.0, np.abs(v))[..., None])
    atlas[ty * T:(ty + 1) * T, tx * T:(tx + 1) * T] = col
Image.fromarray((np.clip(atlas, 0, 1) * 255).astype(np.uint8)).save(OUT + 'leaf_atlas.png')
print('ok')
