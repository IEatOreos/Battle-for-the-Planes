# Stone, accent and leaf textures for the four "realm" boards, and for the land around the two painted boards.
# Usage: python3 realm_textures.py <astral|frost|ember|crypt|sandstone|river> <out/>
import sys, numpy as np
from PIL import Image
from pmcore import fbm, smoothstep, blur, hash1
THEME = sys.argv[1]; OUT = sys.argv[2]; f32 = np.float32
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
n1 = tile_fbm(N, 6, 5, 1); n2 = tile_fbm(N, 40, 3, 2); n3 = tile_fbm(N, 3, 3, 3); n4 = tile_fbm(N, 90, 2, 8)
crk = (1 - np.abs(tile_fbm(N, 10, 3, 4) - 0.5) * 2) ** 10
P = {
    # stone base, stone stain colour + threshold, accent kind
    'astral': dict(stone=(0.15, 0.18, 0.34), stain=(0.50, 0.60, 0.84), st=(0.66, 0.70), k=0.35),
    'frost':  dict(stone=(0.50, 0.56, 0.64), stain=(0.88, 0.93, 0.98), st=(0.52, 0.62), k=0.8),
    'ember':  dict(stone=(0.21, 0.195, 0.20), stain=(0.40, 0.22, 0.14), st=(0.62, 0.72), k=0.45),
    'crypt':  dict(stone=(0.34, 0.34, 0.42), stain=(0.22, 0.30, 0.24), st=(0.60, 0.70), k=0.6),
    'sandstone': dict(stone=(0.74, 0.56, 0.36), stain=(0.52, 0.36, 0.22), st=(0.60, 0.72), k=0.45),
    'river':  dict(stone=(0.44, 0.43, 0.41), stain=(0.36, 0.42, 0.24), st=(0.58, 0.70), k=0.55),
}[THEME]
alb = np.array(P['stone'], f32) * (0.78 + 0.36 * n1[..., None]) * (0.92 + 0.14 * n2[..., None])
st = smoothstep(P['st'][0], P['st'][1], n3)[..., None] * P['k']
if THEME == 'astral':        # thin pale veins instead of blotches
    st = (np.exp(-((tile_fbm(N, 7, 4, 9) - 0.5) / 0.012) ** 2))[..., None] * P['k']
alb = alb * (1 - st) + np.array(P['stain'], f32) * st
save(alb, 'stone_albedo.png')
rough = {'astral': 1.5, 'frost': 6, 'ember': 9, 'crypt': 8, 'sandstone': 5, 'river': 9}[THEME]
save(normal_from(n1 * rough + n2 * 2 - crk * (1 if THEME == 'astral' else 4), 2.0), 'stone_normal.png')

# accent ("mosaic" slot): star enamel / snow / obsidian / verdigris bronze
y, x = np.mgrid[0:N, 0:N].astype(f32)
if THEME == 'astral':
    col = np.array([0.07, 0.10, 0.26], f32) * (0.85 + 0.3 * n1[..., None])
    rng = np.random.default_rng(3); hgt = n2 * 0.3
    stars = np.zeros((N, N), f32)
    for i in range(120):
        px, py = rng.uniform(0, N, 2); rad = rng.choice([2.5, 3.5, 6])
        for ox in (-N, 0, N):
            for oy in (-N, 0, N):
                d = np.hypot(x - px - ox, y - py - oy)
                stars = np.maximum(stars, smoothstep(rad + 1, rad - 1, d))
    band = (smoothstep(10, 6, np.abs((y % 256) - 128 + 0 * x)) * 0)
    col = col * (1 - stars[..., None]) + np.array([0.90, 0.72, 0.34], f32) * stars[..., None]
    hgt = hgt + stars * 1.5
elif THEME == 'frost':
    col = np.array([0.90, 0.94, 1.0], f32) * (0.90 + 0.12 * n1[..., None]) * (0.97 + 0.05 * n4[..., None])
    hgt = n1 * 10 + n2 * 1.5 + n4 * 0.6
elif THEME == 'ember':
    sheen = tile_fbm(N, 4, 4, 11)
    col = np.array([0.045, 0.04, 0.055], f32) * (0.7 + 0.8 * n1[..., None]) + np.array([0.10, 0.04, 0.16], f32) * smoothstep(0.55, 0.8, sheen)[..., None] * 0.5
    hgt = n1 * 3 + (1 - np.abs(tile_fbm(N, 5, 3, 12) - 0.5) * 2) ** 6 * 5
elif THEME == 'sandstone':   # glazed terracotta tiles for planters and trims
    col = np.array([0.62, 0.30, 0.16], f32) * (0.85 + 0.3 * n1[..., None]) * (0.95 + 0.08 * n4[..., None])
    hgt = n1 * 3 + n2 * 1
elif THEME == 'river':       # layered red mesa rock
    band = 0.5 + 0.5 * np.sin(y / N * 2 * np.pi * 9 + tile_fbm(N, 5, 3, 14) * 5)
    col = np.array([0.58, 0.32, 0.20], f32) * (0.75 + 0.35 * band[..., None]) * (0.85 + 0.3 * n2[..., None])
    hgt = band * 4 + n2 * 2
else:
    pat = smoothstep(0.40, 0.70, tile_fbm(N, 22, 4, 13))[..., None] * 0.7
    col = np.array([0.27, 0.21, 0.14], f32) * (0.8 + 0.4 * n1[..., None]) * (1 - pat) + np.array([0.22, 0.38, 0.34], f32) * (0.8 + 0.4 * n2[..., None]) * pat
    hgt = n1 * 4 + n2 * 2 + pat[..., 0] * 1.5
save(col, 'mosaic_albedo.png')
save(normal_from(hgt, 2.0), 'mosaic_normal.png')

# leaf + petal atlas (4 x 2 tiles of 256): tiles 0-3 and 7 leaves, 4-6 petals
TS = 256
cols = {
    'astral': [(0.10, 0.24, 0.30), (0.13, 0.30, 0.34), (0.08, 0.20, 0.28), (0.16, 0.32, 0.38),
               (0.55, 0.80, 1.00), (0.80, 0.90, 1.00), (0.45, 0.95, 0.90), (0.10, 0.26, 0.26)],
    'frost':  [(0.13, 0.28, 0.22), (0.16, 0.32, 0.24), (0.11, 0.24, 0.22), (0.20, 0.34, 0.28),
               (0.86, 0.93, 1.00), (0.70, 0.86, 1.00), (0.93, 0.96, 1.00), (0.14, 0.27, 0.24)],
    'ember':  [(0.16, 0.12, 0.10), (0.20, 0.14, 0.11), (0.12, 0.10, 0.10), (0.24, 0.16, 0.12),
               (1.00, 0.42, 0.10), (1.00, 0.70, 0.20), (0.90, 0.20, 0.08), (0.14, 0.11, 0.10)],
    'crypt':  [(0.16, 0.24, 0.20), (0.20, 0.27, 0.21), (0.13, 0.20, 0.20), (0.25, 0.29, 0.22),
               (0.56, 0.32, 0.80), (0.86, 0.86, 0.96), (0.40, 0.24, 0.66), (0.15, 0.22, 0.20)],
    'sandstone': [(0.14, 0.34, 0.12), (0.18, 0.40, 0.14), (0.11, 0.28, 0.12), (0.24, 0.44, 0.16),
               (0.90, 0.16, 0.12), (1.00, 0.72, 0.16), (0.72, 0.16, 0.50), (0.20, 0.36, 0.14)],
    'river':  [(0.12, 0.26, 0.10), (0.18, 0.34, 0.12), (0.08, 0.20, 0.10), (0.26, 0.40, 0.14),
               (0.86, 0.46, 0.10), (0.92, 0.72, 0.18), (0.70, 0.22, 0.08), (0.10, 0.22, 0.12)],
}[THEME]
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
        if THEME == 'frost':          # snow on the tips and edges of the needles
            sn = smoothstep(0.35, 0.8, u * 0.6 + np.abs(v) * 0.5 + fbm(TS, TS, 5, 3, 80 + i) * 0.5)[..., None]
            col = col * (1 - 0.85 * sn) + np.array([0.92, 0.96, 1.0], f32) * 0.85 * sn
    else:
        tone = 0.75 + 0.35 * (1 - np.abs(v)) * (0.5 + 0.5 * (u + 1) / 2)
        col = c * tone[..., None]
        col = col * (1 - 0.35 * np.exp(-((u + 1) / 0.25) ** 2))[..., None]
    atlas[(i // 4) * TS:(i // 4 + 1) * TS, (i % 4) * TS:(i % 4 + 1) * TS] = col
save(atlas, 'leaf_atlas.png')
print('ok')
