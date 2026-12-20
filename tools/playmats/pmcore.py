import numpy as np
from PIL import Image
from scipy import ndimage as ndi
f32 = np.float32

def fbm(H, W, cells, octaves=5, seed=0, pers=0.5, lac=2.0):
    rng = np.random.default_rng(seed)
    out = np.zeros((H, W), f32); amp = 1.0; tot = 0; c = cells
    for o in range(octaves):
        ch = max(2, int(round(c * H / W))) + 3; cw = int(round(c)) + 3
        g = rng.random((ch, cw)).astype(f32)
        im = Image.fromarray(g, 'F')
        # crop margin so edges aren't clamped
        sx = W / (cw - 3); sy = H / (ch - 3)
        big = im.resize((int(cw * sx), int(ch * sy)), Image.BICUBIC)
        a = np.asarray(big, f32)
        ox = int(1.5 * sx); oy = int(1.5 * sy)
        out += amp * a[oy:oy + H, ox:ox + W]
        tot += amp; amp *= pers; c *= lac
    return out / tot

def smoothstep(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)

def hash1(i, salt=0.0):
    i = np.asarray(i, np.float64)
    return (np.abs(np.sin(i * 12.9898 + salt * 78.233) * 43758.5453) % 1.0).astype(f32)

def blur(a, s):
    return ndi.gaussian_filter(a, s, mode='nearest')

def shift(a, dy, dx):
    """value at (y+dy, x+dx), edge clamped"""
    H, W = a.shape
    ys = np.clip(np.arange(H) + dy, 0, H - 1); xs = np.clip(np.arange(W) + dx, 0, W - 1)
    return a[ys][:, xs]

def shade(h, albedo, S, light=(-0.55, -0.62, 0.56), sun=(1.0, 0.95, 0.85), amb=(0.50, 0.55, 0.60),
          sun_k=1.05, amb_k=0.48, shadow_len=260, spec=None, tilt=0.33, side_alb=None, course=90, strata=None):
    """h: height px (world), albedo HxWx3. returns screen RGB"""
    H, W = h.shape
    L = np.array(light, f32); L /= np.linalg.norm(L)
    gy, gx = np.gradient(h)
    n = np.stack([-gx, -gy, np.ones_like(h)], -1); n /= np.linalg.norm(n, axis=-1, keepdims=True)
    ndl = np.clip((n * L).sum(-1), 0, 1)
    # cast shadows (soft)
    u = np.array([L[0], L[1]], f32); u /= np.linalg.norm(u)
    tane = L[2] / np.hypot(L[0], L[1])
    sh = np.zeros_like(h)
    hs = blur(h, 0.8 * S)
    s = 1.0
    steps = []
    while s < shadow_len * S:
        steps.append(s); s = s * 1.12 + 1
    for s in steps:
        dx = int(round(s * u[0])); dy = int(round(s * u[1]))
        if dx == 0 and dy == 0: continue
        occ = shift(hs, dy, dx) - hs - s * tane
        soft = 1.5 + s * 0.06
        sh = np.maximum(sh, np.clip(occ / soft, 0, 1))
    lit = 1 - sh
    lit = blur(lit, 1.0 * S)
    # ambient occlusion
    ao = np.ones_like(h)
    for sg, k in ((3, 0.035), (12, 0.012), (40, 0.004)):
        d = h - blur(h, sg * S)
        ao *= np.clip(1 + d * k / S ** 0.0, 0.35, 1.08)
    ao = np.clip(ao, 0.3, 1.0)
    sunc = np.array(sun, f32) * sun_k; ambc = np.array(amb, f32) * amb_k
    # sky term: surfaces facing up get more ambient
    sky = 0.75 + 0.25 * n[..., 2]
    light_rgb = ambc * (ao * sky)[..., None] + sunc * (ndl * lit)[..., None] * (0.55 + 0.45 * ao)[..., None]
    col = albedo * light_rgb
    if spec is not None:
        V = np.array([0, 0.35, 1], f32); V /= np.linalg.norm(V)
        Hh = L + V; Hh /= np.linalg.norm(Hh)
        sp = np.clip((n * Hh).sum(-1), 0, 1) ** 24 * lit * spec
        col = col + sp[..., None] * sunc * 0.6
    # side face color (south faces, only ambient)
    sa = albedo if side_alb is None else side_alb
    side_col = sa * (ambc * 0.95 + sunc * 0.10)
    # tilted view raymarch
    h0 = h - h.min()
    dmax = int(np.ceil(h0.max() * tilt)) + 1
    pad = np.concatenate([h0, np.repeat(np.minimum(h0[-1:], blur(h0, 80 * S)[-1:] * 0.5), dmax + 2, 0)], 0)
    idx = np.full((H, W), -1, np.int32); zhit = np.zeros((H, W), f32)
    for d in range(dmax, -1, -1):
        z = d / tilt
        hit = (idx < 0) & (pad[d:d + H] >= z)
        idx[hit] = d; zhit[hit] = z
    idx[idx < 0] = 0
    rows = np.clip(np.arange(H)[:, None] + idx, 0, H - 1); cols = np.arange(W)[None, :]
    htop = h0[rows, cols]
    sidew = smoothstep(1.2 / tilt, 2.4 / tilt, htop - zhit)
    # vertical AO on side faces: darker toward bottom
    vf = np.clip(zhit / np.maximum(htop, 1e-3), 0, 1)
    zi = np.clip(zhit.astype(np.int32), 0, H - 1)
    sn = fbm(H, W, 120, 4, 777)
    stex = 0.82 + 0.36 * sn[zi, cols]
    zc = zhit / (course * S)
    fr = zc - np.floor(zc)
    joint = (np.minimum(fr, 1 - fr) < 0.07) & (htop > course * S * 1.3)
    stex = stex * np.where(joint, 0.55, 1.0)
    # lighter top lip just under the edge
    lipb = 1 + 0.25 * smoothstep(5 * S, 0, htop - zhit)
    sc = side_col[rows, cols] * ((0.55 + 0.45 * vf) * stex * lipb)[..., None]
    if strata is not None:
        st = strata[rows, cols]
        band = 0.82 + 0.18 * np.sin(zhit / (7 * S) + 2 * sn[zi, cols]) + 0.08 * np.sin(zhit / (2.5 * S))
        sc = sc * (1 - st + st * band)[..., None]
    tc = col[rows, cols]
    out = tc * (1 - sidew[..., None]) + sc * sidew[..., None]
    return out, idx

def save(rgb, path, W=None, H=None):
    a = np.clip(rgb, 0, 1) ** (1 / 1.0)
    im = Image.fromarray((a * 255 + 0.5).astype(np.uint8))
    if W: im = im.resize((W, H), Image.LANCZOS)
    im.save(path, optimize=True)
    return im
