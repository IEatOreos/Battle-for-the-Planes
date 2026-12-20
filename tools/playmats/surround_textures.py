# Ground and bark textures for the land around a board (see build_surround.py).
# Usage: python3 surround_textures.py <theme> <out/>
#   themes: courtyard temple astral frost ember crypt sandstone river
# Writes ground_albedo.png (2048, tiles every 6 m), ground_normal.png, bark_albedo.png, bark_normal.png,
# and for ember and astral ground_emission.png (lava cracks / star dust).
import sys, numpy as np
from PIL import Image
from pmcore import fbm, smoothstep
THEME = sys.argv[1]; OUT = sys.argv[2]; f32 = np.float32


def tile_fbm(n, cells, octv, seed, m=None):
    m = m or n
    a = fbm(m, n, cells, octv, seed)
    b = np.roll(np.roll(a, m // 2, 0), n // 2, 1)
    y, x = np.mgrid[0:m, 0:n]
    w = np.clip(np.minimum(np.minimum(x / n, 1 - x / n), np.minimum(y / m, 1 - y / m)) * 6, 0, 1)
    return a * w + b * (1 - w)


def save(a, name): Image.fromarray((np.clip(a, 0, 1) * 255 + 0.5).astype(np.uint8)).save(OUT + name)


def normal_from(h, k):
    gy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) / 2; gx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) / 2
    n = np.stack([-gx * k, gy * k, np.ones_like(h)], -1); n /= np.linalg.norm(n, axis=-1, keepdims=True)
    return n * 0.5 + 0.5


def col(c): return np.array(c, f32)


def mix(a, b, t): return a * (1 - t[..., None]) + b * t[..., None]


def pebbles(n, count, rmin, rmax, seed):
    """a tileable field of small round stones: returns (height, mask)"""
    rng = np.random.default_rng(seed); h = np.zeros((n, n), f32)
    for _ in range(count):
        px, py = rng.uniform(0, n, 2); r = rng.uniform(rmin, rmax); sq = rng.uniform(0.6, 1.0); a = rng.uniform(0, np.pi)
        x0, x1 = int(px - r - 2), int(px + r + 3); y0, y1 = int(py - r - 2), int(py + r + 3)
        yy, xx = np.mgrid[y0:y1, x0:x1]
        dx = xx - px; dy = yy - py
        u = (dx * np.cos(a) + dy * np.sin(a)); v = (-dx * np.sin(a) + dy * np.cos(a)) / sq
        d = np.sqrt(u * u + v * v) / r
        bump = np.sqrt(np.clip(1 - d * d, 0, 1)).astype(f32)
        ys = yy % n; xs = xx % n
        h[ys, xs] = np.maximum(h[ys, xs], bump)
    return h, (h > 0.02).astype(f32)


N = 2048
n1 = tile_fbm(N, 5, 5, 1); n2 = tile_fbm(N, 24, 4, 2); n3 = tile_fbm(N, 3, 3, 3); n4 = tile_fbm(N, 140, 2, 4)
n5 = tile_fbm(N, 60, 3, 5)
emission = None
y, x = np.mgrid[0:N, 0:N].astype(f32)

if THEME in ('courtyard', 'river', 'temple', 'crypt'):
    P = {
        'courtyard': dict(grass=(0.24, 0.36, 0.13), grass2=(0.36, 0.44, 0.17), dirt=(0.36, 0.29, 0.20), moss=(0.16, 0.28, 0.12), dirt_t=(0.60, 0.70), peb=(0.52, 0.52, 0.48)),
        'river':     dict(grass=(0.33, 0.39, 0.18), grass2=(0.44, 0.48, 0.24), dirt=(0.42, 0.36, 0.24), moss=(0.24, 0.31, 0.15), dirt_t=(0.66, 0.76), peb=(0.55, 0.53, 0.48)),
        'temple':    dict(grass=(0.13, 0.25, 0.09), grass2=(0.20, 0.31, 0.10), dirt=(0.30, 0.21, 0.13), moss=(0.10, 0.20, 0.08), dirt_t=(0.50, 0.66), peb=(0.62, 0.52, 0.38)),
        'crypt':     dict(grass=(0.16, 0.19, 0.13), grass2=(0.27, 0.27, 0.18), dirt=(0.17, 0.15, 0.14), moss=(0.12, 0.17, 0.13), dirt_t=(0.48, 0.62), peb=(0.36, 0.36, 0.40)),
    }[THEME]
    # grass: two tones of blades (fine streaky noise), darker clumps, bare earth patches and pebbles
    blades = tile_fbm(N, 400, 1, 7, N)
    alb = mix(col(P['grass']), col(P['grass2']), smoothstep(0.35, 0.75, n2 * 0.6 + blades * 0.4))
    alb = mix(alb, col(P['moss']), smoothstep(0.55, 0.75, n5) * 0.7)
    alb *= (0.82 + 0.3 * n4[..., None]) * (0.9 + 0.2 * n1[..., None])
    dirt = smoothstep(P['dirt_t'][0], P['dirt_t'][1], n3 * 0.75 + n2 * 0.25)
    dcol = col(P['dirt']) * (0.85 + 0.3 * n4[..., None])
    alb = mix(alb, dcol, dirt)
    ph, pm = pebbles(N, 260 if THEME != 'temple' else 120, 3, 9, 11)
    pm = pm * smoothstep(0.3, 0.7, dirt + 0.25)
    alb = mix(alb, col(P['peb']) * (0.7 + 0.4 * ph[..., None]), pm)
    if THEME == 'temple':          # fallen leaves on the jungle floor
        lv = smoothstep(0.62, 0.70, tile_fbm(N, 90, 2, 21)) * smoothstep(0.4, 0.6, n3)
        alb = mix(alb, col((0.38, 0.27, 0.12)) * (0.8 + 0.4 * n4[..., None]), lv * 0.8)
    if THEME == 'crypt':           # pale dead grass in tufts
        dg = smoothstep(0.58, 0.72, tile_fbm(N, 70, 3, 22))
        alb = mix(alb, col((0.42, 0.40, 0.30)) * (0.8 + 0.3 * blades[..., None]), dg * 0.55)
    hgt = n1 * 6 + n2 * 2 + blades * 1.2 - dirt * 1.0 + ph * 2.5 * pm
    save(alb, 'ground_albedo.png'); save(normal_from(hgt, 1.6), 'ground_normal.png')
elif THEME == 'frost':
    drift = tile_fbm(N, 8, 4, 31)
    alb = col((0.86, 0.90, 0.96)) * (0.92 + 0.10 * n2[..., None]) * (0.96 + 0.06 * n4[..., None])
    alb = mix(alb, col((0.70, 0.78, 0.90)), smoothstep(0.45, 0.25, drift) * 0.5)          # blue hollows
    ph, pm = pebbles(N, 70, 4, 14, 12)
    pm = pm * smoothstep(0.62, 0.75, n3)
    alb = mix(alb, col((0.38, 0.40, 0.44)) * (0.7 + 0.5 * ph[..., None]), pm * 0.85)
    hgt = drift * 10 + n2 * 1.5 + n4 * 0.5 + ph * pm * 3
    save(alb, 'ground_albedo.png'); save(normal_from(hgt, 1.4), 'ground_normal.png')
elif THEME == 'ember':
    crk = (1 - np.abs(tile_fbm(N, 9, 4, 41) - 0.5) * 2) ** 40
    crk2 = (1 - np.abs(tile_fbm(N, 22, 3, 42) - 0.5) * 2) ** 50
    hot = smoothstep(0.45, 0.65, n3)                       # some regions glow more
    alb = col((0.10, 0.09, 0.09)) * (0.7 + 0.6 * n1[..., None]) * (0.85 + 0.3 * n4[..., None])
    alb = mix(alb, col((0.26, 0.22, 0.20)), smoothstep(0.6, 0.8, n2) * 0.6)                 # ash
    glow = np.clip(crk * (0.15 + 0.9 * hot) + crk2 * 0.45 * hot, 0, 1)
    alb = mix(alb, col((0.85, 0.30, 0.06)), glow * 0.8)
    emission = np.stack([glow, glow ** 1.6 * 0.42, glow ** 3 * 0.08], -1)
    hgt = n1 * 5 + n2 * 2 - (crk + crk2) * 3
    save(alb, 'ground_albedo.png'); save(normal_from(hgt, 1.8), 'ground_normal.png')
elif THEME == 'astral':
    # midnight flagstones (1.5 m) with thin gold seams, pale veins and a dust of tiny stars
    S = N // 4
    gx = np.minimum(x % S, S - x % S); gy = np.minimum(y % S, S - y % S)
    seam = smoothstep(5, 2, np.minimum(gx, gy))
    cell = (x // S) + (y // S) * 4
    tone = (0.85 + 0.3 * ((cell * 0.6180339) % 1.0))[..., None]
    alb = col((0.08, 0.10, 0.22)) * tone * (0.8 + 0.4 * n1[..., None]) * (0.92 + 0.12 * n4[..., None])
    vein = np.exp(-((tile_fbm(N, 7, 4, 51) - 0.5) / 0.010) ** 2)
    alb = mix(alb, col((0.42, 0.50, 0.78)), vein * 0.45)
    alb = mix(alb, col((0.78, 0.60, 0.28)), seam)
    rng = np.random.default_rng(52); st = np.zeros((N, N), f32)
    for _ in range(900):
        px, py = rng.integers(0, N, 2); r = rng.choice([1, 1, 1, 2])
        st[max(0, py - r):py + r + 1, max(0, px - r):px + r + 1] = rng.uniform(0.4, 1.0)
    st *= (1 - seam)
    alb = mix(alb, col((0.75, 0.95, 1.0)), st * 0.8)
    emission = np.stack([st * 0.35, st * 0.85, st * 0.85], -1)
    hgt = n1 * 2 + n2 * 1 - seam * 3
    save(alb, 'ground_albedo.png'); save(normal_from(hgt, 1.6), 'ground_normal.png')
elif THEME == 'sandstone':
    warp = tile_fbm(N, 4, 3, 61) * 260 + tile_fbm(N, 12, 2, 62) * 40
    rip = 0.5 + 0.5 * np.sin((y + warp) / N * 2 * np.pi * 26)
    alb = col((0.80, 0.62, 0.40)) * (0.86 + 0.2 * n1[..., None]) * (0.93 + 0.1 * n4[..., None])
    alb = mix(alb, col((0.66, 0.46, 0.28)), smoothstep(0.55, 0.75, n3) * 0.55)
    alb *= (0.94 + 0.1 * rip[..., None])
    ph, pm = pebbles(N, 60, 3, 8, 13)
    alb = mix(alb, col((0.55, 0.42, 0.30)) * (0.7 + 0.4 * ph[..., None]), pm * smoothstep(0.55, 0.7, n2))
    hgt = rip * 1.6 + n1 * 5 + n2 * 1
    save(alb, 'ground_albedo.png'); save(normal_from(hgt, 1.5), 'ground_normal.png')
if emission is not None: save(emission, 'ground_emission.png')

# bark: vertical fissures, 512 x 512, wraps around trunks
B = 512
bx = tile_fbm(B, 26, 3, 71, B); by = tile_fbm(B, 3, 3, 72, B)
fis = (1 - np.abs(tile_fbm(B, 3, 2, 73, B) * 0.3 + np.sin(np.mgrid[0:B, 0:B][1] / B * 2 * np.pi * 9 + by * 6) * 0.5)) ** 3
fis = np.clip(fis, 0, 1).astype(f32)
BARK = {'courtyard': (0.30, 0.25, 0.19), 'temple': (0.42, 0.34, 0.24), 'astral': (0.62, 0.66, 0.78), 'frost': (0.26, 0.20, 0.17),
        'ember': (0.07, 0.06, 0.06), 'crypt': (0.20, 0.19, 0.20), 'sandstone': (0.46, 0.37, 0.26), 'river': (0.30, 0.23, 0.16)}[THEME]
balb = col(BARK)[None, None] * (0.75 + 0.45 * bx[..., None]) * (1 - 0.45 * fis[..., None])
if THEME == 'temple' or THEME == 'sandstone':          # palm trunks: rings
    ring = 0.5 + 0.5 * np.sin(np.mgrid[0:B, 0:B][0] / B * 2 * np.pi * 10)
    balb *= (0.8 + 0.25 * ring[..., None])
if THEME == 'ember':                                       # charred wood with a few live embers in the cracks
    balb = mix(balb, col((0.9, 0.32, 0.05)), np.clip(fis - 0.75, 0, 1) * 2.4 * smoothstep(0.55, 0.7, by))
save(balb, 'bark_albedo.png'); save(normal_from(bx * 4 - fis * 6, 1.5), 'bark_normal.png')
print('ok', THEME)
