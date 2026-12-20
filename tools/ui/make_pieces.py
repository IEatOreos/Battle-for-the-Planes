# Draws the frames of the board pieces: the art-first shapes a card takes while it is on the battlefield.
# Everything is drawn from formulas (original art, CC0, nothing copied), with the helpers of make_ui.py.
# Usage: python3 make_pieces.py <out_dir/>      (writes PNGs for client-unity/Assets/Resources/UI)
#
# Each shape gets four pictures, all on the same canvas (S pixels per layout unit):
#   piece_<shape>_mask    the silhouette in white: the dark backing of the piece and the cut-out for the art
#   piece_<shape>_plate   the name plate and a thin trim around the art, white so the game tints it in the card's color
#   piece_<shape>_rim     the brass edge, the line between art and plate, and the small ornaments
#   piece_<shape>_soft    the silhouette with a soft edge on a padded canvas: the piece's shadow and its glow
# The sizes and plate heights below are repeated in CardWidget.cs (PieceShapes); keep the two in step.
import sys, math, numpy as np
import make_ui
from make_ui import f32, grid, aa, sd_rrect, sd_seg, over, blank, save, brass_grad, BRASS, BRASS_HI, BRASS_LO

S = 3            # pixels per layout unit
PAD = 28         # units of padding around the silhouette in the _soft picture

# shape -> (width, height, plate height) in layout units
SHAPES = {
    'creature': (136, 112, 24),   # a card that is a creature: wide (1.22 : 1), soft corners, the name in a strip on top
    'token':    (136, 112, 24),   # a creature token: the same, with an arched top and a flatter base
    'walker':   (124, 156, 44),   # a planeswalker: upright with a pointed arch
    'land':     (124, 96, 24),    # a land: a low tile
    'artifact': (124, 96, 24),    # an artifact: a low tile with cut corners
    'enchant':  (124, 114, 24),   # an enchantment (and anything else): a tile with round ends, as deep as
                                  # Scryfall's art crop is tall, so its whole picture shows
}
# card tiles (what the game uses now): the top of the real card - its own frame, name bar and art, down to
# just above the type line, closed by the card's own top border turned over - in a thin dark bezel, like the big online clients' board. No plate: the card's
# own picture carries the name and the color. 'tile' for creatures, 'tile_low' for everything else.
SHAPES.update({
    'tile':     (136, 114, 0),
    'tile_low': (124, 104, 0),
    # a creature token: the creature tile with an arched top, its shoulders curving up TOKEN_ARCH units to the
    # middle; the bottom edge and the stat plaque line up with an ordinary creature's (CardWidget.TileCrop)
    'tile_token': (136, 114, 0),
})
TILES = {'tile', 'tile_low', 'tile_token'}
TOKEN_ARCH = 14.0   # units the arch rises above the shoulders (Pieces.TokenTile.Arch)
TOKEN_EDGE = 5.0    # units of black border along the arch: a card's own border at a tile's width
TILE_BEZEL = 1.0   # units of dark edge around the picture (CardWidget.TileBezel)
# shapes whose name plate is a narrow strip along the top (the art fills everything under it)
PLATE_TOP = {'creature', 'token'}

def sd_rrect4(x, y, cx, cy, hw, hh, r_top, r_bottom):
    """rounded rectangle with one radius for the two top corners and another for the two bottom ones"""
    r = np.where(y < cy, f32(r_top), f32(r_bottom))
    qx = np.abs(x - cx) - (hw - r); qy = np.abs(y - cy) - (hh - r)
    return np.hypot(np.maximum(qx, 0), np.maximum(qy, 0)) + np.minimum(np.maximum(qx, qy), 0) - r

def sd_chamfer(x, y, cx, cy, hw, hh, c):
    """rectangle with its four corners cut off at 45 degrees, c units along each edge"""
    qx = np.abs(x - cx); qy = np.abs(y - cy)
    return np.maximum.reduce([qx - hw, qy - hh, (qx + qy - (hw + hh - c)) / math.sqrt(2)])

def sd_ogive(x, y, cx, top, hw, bottom, e, r_bottom):
    """pointed arch: two circle arcs meeting in a point at the top, straight sides, soft bottom corners"""
    R = hw + e
    rise = math.sqrt(R * R - e * e)
    spring = top + rise                                   # where the arcs meet the straight sides
    left = np.hypot(x - (cx + e), y - spring) - R         # arc centred right of the middle bounds the left side
    right = np.hypot(x - (cx - e), y - spring) - R
    arch = np.maximum(left, right)
    body = sd_rrect4(x, y, cx, (top + bottom) / 2, hw, (bottom - top) / 2, 0.01, r_bottom)
    return np.where(y < spring, arch, body)

def silhouette(shape, x, y, w, h, grow=0.0):
    """signed distance (pixels, negative inside) to the outline of a shape on a w x h pixel canvas"""
    cx, cy = w / 2, h / 2
    hw, hh = w / 2 - 1.0 * S, h / 2 - 1.0 * S              # one unit of margin for the soft edge
    if shape == 'creature': d = sd_rrect(x, y, cx, cy, hw, hh, 10 * S)
    elif shape == 'token':  d = sd_rrect4(x, y, cx, cy, hw, hh, 34 * S, 7 * S)
    elif shape == 'walker': d = sd_ogive(x, y, cx, 1.0 * S, hw, h - 1.0 * S, 22 * S, 10 * S)
    elif shape == 'land':   d = sd_rrect(x, y, cx, cy, hw, hh, 9 * S)
    elif shape == 'artifact': d = sd_chamfer(x, y, cx, cy, hw, hh, 15 * S)
    elif shape == 'tile_token':
        # a circle through both shoulders and the top of the arch, cutting the top off a round-cornered tile
        top = cy - hh; rise = TOKEN_ARCH * S
        R = (hw * hw + rise * rise) / (2 * rise)
        a, c = sd_rrect(x, y, cx, cy, hw, hh, 6 * S), np.hypot(x - cx, y - (top + R)) - R
        k = 6 * S                                          # a smooth union of the two cuts: round shoulders
        m = np.maximum(k - np.abs(a - c), 0) / k
        d = np.maximum(a, c) + m * m * k / 4
    elif shape in TILES:    d = sd_rrect(x, y, cx, cy, hw, hh, 6 * S)
    else:                   d = sd_rrect(x, y, cx, cy, hw, hh, 17 * S)
    return d - grow

def piece(shape):
    wu, hu, plate_u = SHAPES[shape]
    w, h = wu * S, hu * S
    x, y = grid(w, h)
    d = silhouette(shape, x, y, w, h)
    if shape in TILES:
        tile(shape, x, y, w, h, d)
        return
    top = shape in PLATE_TOP
    seam = (plate_u + 1.0) * S if top else h - (plate_u + 1.0) * S   # y of the line between the art and the plate
    art_side = (lambda v: aa(v)) if not top else (lambda v: aa(-v))   # 1 on the art's side of a line y - seam = v

    # ---- mask: the whole silhouette
    im = blank(w, h); im[..., 3] = aa(d / 1.0)
    save(im, 'piece_%s_mask.png' % shape, (1, 1, 1))

    # ---- plate (white, tinted in the game): the name plate, lit from above, and a trim line around the art
    im = blank(w, h)
    inside = aa(d + 2.0 * S)
    on_plate = aa(seam - y) if not top else aa(y - seam)
    t = np.clip(((y - seam) if not top else y) / (plate_u * S), 0, 1)[..., None]
    v = 1.0 - 0.20 * t                                    # a little darker toward the bottom
    lip = (y - seam - 3.0 * S) if not top else (y - 3.0 * S)
    v = v + 0.10 * np.exp(-(lip / (2.2 * S)) ** 2)[..., None]   # a lit lip along the plate's upper edge
    im = over(im, np.repeat(v, 3, -1), inside * on_plate)
    im = over(im, (0.55, 0.55, 0.55), inside * on_plate * np.clip(1 - (-d - 4.4 * S) / (5.0 * S), 0, 1) * 0.35)  # shade toward the rim
    trim = aa(np.abs(d + 5.6 * S) - 0.55 * S) * art_side(y - seam + 1.5 * S if not top else y - seam - 1.5 * S)
    im = over(im, (1, 1, 1), trim * 0.95)
    save(im, 'piece_%s_plate.png' % shape, (1, 1, 1))

    # ---- rim: brass edge, seam, ornaments
    im = blank(w, h, BRASS)
    im = over(im, (0.02, 0.02, 0.05), aa(np.abs(d + 0.6 * S) - 0.6 * S) * 0.95)            # dark outer line
    band = aa(np.abs(d + 2.7 * S) - 1.55 * S)
    bevel = np.clip(1 - np.abs(d + 2.7 * S) / (1.55 * S), 0, 1)[..., None]
    im = over(im, brass_grad(x, y, w, h) * (0.78 + 0.34 * bevel), band)
    lit = np.clip(1.25 - (x / w + y / h) * 1.3, 0, 1)
    im = over(im, BRASS_HI * 1.08, aa(np.abs(d + 1.7 * S) - 0.32 * S) * 0.75 * lit)        # bright upper-left lip
    im = over(im, (0.02, 0.02, 0.05), aa(np.abs(d + 4.6 * S) - 0.35 * S) * 0.85)           # dark inner line
    # the seam between art and plate: a brass bar with dark hairlines
    in_rim = aa(d + 4.4 * S)
    im = over(im, (0.02, 0.02, 0.05), aa(np.abs(y - seam) - 1.45 * S) * in_rim * 0.9)
    bar = aa(np.abs(y - seam) - 0.95 * S) * in_rim
    tb = np.clip(1 - np.abs(y - seam) / (0.95 * S), 0, 1)[..., None]
    im = over(im, brass_grad(x, y, w, h) * (0.80 + 0.30 * tb), bar)
    # a diamond socket in the middle of the seam (the game sets the card's color gem into it)
    dd = np.abs(x - w / 2) + np.abs(y - seam); dia = (6.6 if plate_u > 30 else 5.8) * S
    im = over(im, (0.02, 0.02, 0.05), aa(dd - dia - 0.9 * S))
    im = over(im, BRASS_HI, aa(dd - dia)); im = over(im, BRASS_LO, aa(dd - dia + 1.6 * S)); im = over(im, BRASS_HI, aa(dd - dia + 3.6 * S) * 0.8)
    if shape == 'walker':                                  # a keystone at the top of the arch
        ky = 3.4 * S
        dd = np.abs(x - w / 2) * 0.85 + np.abs(y - ky)
        im = over(im, (0.02, 0.02, 0.05), aa(dd - 5.0 * S) * aa(d))
        im = over(im, BRASS_HI, aa(dd - 4.1 * S) * aa(d + 0.6 * S)); im = over(im, BRASS_LO, aa(dd - 2.0 * S) * aa(d + 0.6 * S))
    if shape == 'artifact':                                # rivets at the cut corners
        for sx in (-1, 1):
            for sy in (-1, 1):
                rx, ry = w / 2 + sx * (w / 2 - 9.5 * S), h / 2 + sy * (h / 2 - 9.5 * S)
                rr = np.hypot(x - rx, y - ry)
                im = over(im, (0.02, 0.02, 0.05), aa(rr - 2.6 * S)); im = over(im, BRASS_HI, aa(rr - 1.9 * S)); im = over(im, BRASS_LO, aa(rr - 0.8 * S) * 0.7)
    save(im, 'piece_%s_rim.png' % shape, BRASS)

    # ---- soft: shadow and glow, on a padded canvas
    W2, H2 = w + 2 * PAD * S, h + 2 * PAD * S
    x2, y2 = grid(W2, H2)
    d2 = silhouette(shape, x2 - PAD * S, y2 - PAD * S, w, h)
    im = blank(W2, H2); im[..., 3] = np.clip(1 - np.maximum(d2, 0) / (PAD * 0.86 * S), 0, 1) ** 2.2
    save(im, 'piece_%s_soft.png' % shape, (1, 1, 1))

def tile(shape, x, y, w, h, d):
    """a card tile: the mask, an empty plate, a plain dark edge (the card's own black border does the rest), and
    the soft picture"""
    im = blank(w, h); im[..., 3] = aa(d / 1.0)
    save(im, 'piece_%s_mask.png' % shape, (1, 1, 1))
    save(blank(w, h), 'piece_%s_plate.png' % shape, (1, 1, 1))
    dark = np.array([0.075, 0.068, 0.055], f32)           # the black of a card's border
    im = blank(w, h, dark)
    edge = TILE_BEZEL * S
    if shape == 'tile_token':
        # along the arch the card's picture is replaced by its frame color (CardWidget.TileCrop), so the rim
        # draws the card's black border there itself, as thick as the border down the card's sides
        shoulder = (1.0 + TOKEN_ARCH) * S
        edge = np.where(y < shoulder, TOKEN_EDGE * S, edge)
    inner = d + edge
    im = over(im, dark, aa(d) * aa(-inner))
    save(im, 'piece_%s_rim.png' % shape, dark)
    W2, H2 = w + 2 * PAD * S, h + 2 * PAD * S
    x2, y2 = grid(W2, H2)
    d2 = silhouette(shape, x2 - PAD * S, y2 - PAD * S, w, h)
    im = blank(W2, H2); im[..., 3] = np.clip(1 - np.maximum(d2, 0) / (PAD * 0.86 * S), 0, 1) ** 2.2
    save(im, 'piece_%s_soft.png' % shape, (1, 1, 1))

def badge_plaque():
    """the power/toughness plaque of a card tile: a muted pale face in a darker bevelled rim, like the stat box
    printed on a card"""
    w, h = 50 * S, 24 * S; x, y = grid(w, h)
    d = sd_rrect(x, y, w / 2, h / 2, w / 2 - 1.0 * S, h / 2 - 1.0 * S, 5.5 * S)
    rim_hi = np.array([0.46, 0.42, 0.36], f32); rim_lo = np.array([0.17, 0.15, 0.12], f32)
    im = blank(w, h, rim_lo)
    im = over(im, (0.03, 0.03, 0.03), aa(d))                                   # dark outline
    t = (y / h)[..., None]
    im = over(im, rim_hi + (rim_lo - rim_hi) * t, aa(d + 0.8 * S))            # the bevel, lit from above
    face_hi = np.array([0.88, 0.86, 0.80], f32); face_lo = np.array([0.74, 0.71, 0.64], f32)
    face = sd_rrect(x, y, w / 2, h / 2, w / 2 - 3.6 * S, h / 2 - 3.6 * S, 3.6 * S)
    im = over(im, (0.10, 0.09, 0.07), aa(face - 0.45 * S) * 0.9)              # a dark line round the face
    im = over(im, face_hi + (face_lo - face_hi) * t, aa(face))
    save(im, 'piece_badge_plaque.png', rim_lo)

def badge():
    """the power/toughness plate: dark glass with a brass edge"""
    w, h = 50 * S, 28 * S; x, y = grid(w, h)
    d = sd_rrect(x, y, w / 2, h / 2, w / 2 - 1.0 * S, h / 2 - 1.0 * S, 8.5 * S)
    im = blank(w, h, BRASS)
    im = over(im, (0.02, 0.02, 0.05), aa(d))
    t = (y / h)[..., None]
    hi = np.array([0.17, 0.19, 0.36], f32); lo = np.array([0.055, 0.06, 0.14], f32)
    im = over(im, hi + (lo - hi) * t, aa(d + 0.9 * S))
    band = aa(np.abs(d + 2.2 * S) - 1.25 * S)
    bevel = np.clip(1 - np.abs(d + 2.2 * S) / (1.25 * S), 0, 1)[..., None]
    im = over(im, brass_grad(x, y, w, h) * (0.78 + 0.34 * bevel), band)
    im = over(im, (0.02, 0.02, 0.05), aa(np.abs(d + 3.8 * S) - 0.3 * S) * 0.8)
    im = over(im, (1, 1, 1), aa(d + 4.4 * S) * np.clip(1 - y / (h * 0.5), 0, 1) ** 2 * 0.10)     # glassy top
    save(im, 'piece_badge.png', BRASS)

def badge_light():
    """the power/toughness plate of a creature: pale enamel with a brass edge, for dark digits"""
    w, h = 50 * S, 28 * S; x, y = grid(w, h)
    d = sd_rrect(x, y, w / 2, h / 2, w / 2 - 1.0 * S, h / 2 - 1.0 * S, 8.5 * S)
    im = blank(w, h, BRASS)
    im = over(im, (0.02, 0.02, 0.05), aa(d))
    t = (y / h)[..., None]
    hi = np.array([0.97, 0.95, 0.89], f32); lo = np.array([0.80, 0.76, 0.66], f32)
    im = over(im, hi + (lo - hi) * t, aa(d + 0.9 * S))
    band = aa(np.abs(d + 2.2 * S) - 1.25 * S)
    bevel = np.clip(1 - np.abs(d + 2.2 * S) / (1.25 * S), 0, 1)[..., None]
    im = over(im, brass_grad(x, y, w, h) * (0.78 + 0.34 * bevel), band)
    im = over(im, (0.02, 0.02, 0.05), aa(np.abs(d + 3.8 * S) - 0.3 * S) * 0.5)
    save(im, 'piece_badge_light.png', BRASS)

def tap_icon():
    """a bent arrow: this permanent is tapped (white, tintable)"""
    w = h = 128; x, y = grid(w, h)
    cx, cy = 64, 68
    r = np.hypot(x - cx, y - cy); a = np.arctan2(y - cy, x - cx)
    # three quarters of a ring, open at the upper right, with an arrow head at the open end
    ring = aa(np.abs(r - 34) - 7.5) * ((a > -0.25) | (a < -1.75))
    tip = make_ui.sd_poly(x, y, [(cx + 6, cy - 58), (cx + 42, cy - 36), (cx + 4, cy - 12)])
    a_img = np.maximum(ring, aa(tip - 1.5))
    im = blank(w, h); im[..., 3] = np.clip(a_img, 0, 1)
    save(im, 'icon_tap.png', (1, 1, 1))

def attack_crest():
    """the mark of an attacker: a red blade rising from behind the piece, toward the enemy"""
    w, h = 80 * S, 56 * S; x, y = grid(w, h)
    cx = w / 2
    pts = [(cx, 5 * S), (cx + 30 * S, 50 * S), (cx, 37 * S), (cx - 30 * S, 50 * S)]
    d = make_ui.sd_poly(x, y, pts) - 2.0 * S                     # rounded a little
    im = blank(w, h, (0.95, 0.25, 0.20))
    im[..., 3] = np.clip(1 - np.maximum(d, 0) / (9.0 * S), 0, 1) ** 2.0 * 0.80      # red glow
    im = over(im, (0.25, 0.02, 0.03), aa(d))
    t = np.clip(-d / (9.0 * S), 0, 1)[..., None]                 # 0 at the edge, 1 deep inside
    edge = np.array([0.90, 0.20, 0.18], f32); core = np.array([1.0, 0.80, 0.42], f32)
    im = over(im, edge + (core - edge) * t ** 0.8, aa(d + 1.1 * S))
    im = over(im, (1.0, 0.95, 0.80), aa(np.abs(d + 1.9 * S) - 0.35 * S) * 0.55 * np.clip(1.2 - y / h * 1.4, 0, 1))
    save(im, 'piece_attack.png', (0.95, 0.25, 0.20))

def block_shield():
    """the mark of a blocker: a small blue shield"""
    w, h = 40 * S, 44 * S; x, y = grid(w, h)
    cx = w / 2
    # flat top, straight shoulders, sides curving to a point
    top = 8 * S; mid = 22 * S; tip = 38 * S; hw = 13 * S
    qx = np.abs(x - cx)
    side = np.where(y < mid, qx - hw, qx - hw * np.sqrt(np.clip(1 - ((y - mid) / (tip - mid)) ** 2, 0, 1)) + np.where(y > tip, (y - tip), 0))
    d = np.maximum(side, top - y) * 0.9
    im = blank(w, h, (0.40, 0.66, 1.0))
    im[..., 3] = np.clip(1 - np.maximum(d, 0) / (6.0 * S), 0, 1) ** 2.0 * 0.75
    im = over(im, (0.03, 0.06, 0.16), aa(d))
    t = np.clip((y - top) / (tip - top), 0, 1)[..., None]
    hi = np.array([0.62, 0.82, 1.0], f32); lo = np.array([0.20, 0.42, 0.86], f32)
    fill = hi + (lo - hi) * t
    fill = fill * np.where(x < cx, 1.06, 0.90)[..., None]        # two facets
    im = over(im, fill, aa(d + 1.2 * S))
    im = over(im, (0.95, 0.98, 1.0), aa(np.abs(d + 2.6 * S) - 0.5 * S) * 0.85)
    save(im, 'piece_block.png', (0.40, 0.66, 1.0))

if __name__ == '__main__':
    make_ui.OUT = sys.argv[1] if len(sys.argv) > 1 else './'
    only = sys.argv[2:]          # optional: just these shapes (e.g. tile_token), and none of the badges
    for s in SHAPES:
        if not only or s in only: piece(s)
    if only: sys.exit(0)
    badge(); badge_light(); badge_plaque(); tap_icon(); attack_crest(); block_shield()
