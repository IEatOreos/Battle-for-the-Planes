# Finds the mana cost in a Scryfall 'normal' card picture and covers it with the name bar's own colour.
# Usage: python cost_cover2.py <folder of card .jpg files>  -> writes cost_preview2.png and prints each result.
# This is the reference for client-unity/Assets/Scripts/CostCover.cs (the game's copy, which must give the same
# result pixel for pixel); it was tuned on 33 real card pictures of many frames.
#
# find_cost(a, n, wide): a = the card as an HxWx3 array resized to 488x680; n = number of mana symbols (count
#   of '{' in the mana cost); wide = how many of them are hybrid or Phyrexian ('{' holding a '/'), which are
#   drawn larger. Returns (x0, x1, y0, y1) as shares of W and H, y from the top, x1/y1 exclusive, or None when
#   the bar or the cost is not recognised with confidence (then keep the symbols). n = 0 returns None.
# fill(a, span): covers the rectangle; see its notes for how to build the same thing in Unity.
# Only per-pixel loops and medians; numpy is used here just for brevity.
import sys, os, numpy as np
from PIL import Image, ImageDraw

W, H = 488, 680
NEAR = 60           # |dR|+|dG|+|dB| under which a pixel counts as the bar's own colour
PITCH = 24.5        # px per mana symbol at 488 px wide (shadow to rim)
PITCH_WIDE = 28.5   # px per hybrid or Phyrexian symbol ('/' inside the braces), drawn larger
SPECKLED = 3.5      # bar grain (median deviation of brightness) above which the fill gets the bar's grain
GRAINY = 6          # grain above which the side colour is sampled over 12 px instead of 4


def row_ref(a, y, x0, x1):
    """Bar colour of row y: median of the pixels around the row's most common brightness (+-20)."""
    px = a[y, x0:x1]
    lum = px.sum(1) // 3
    hist = np.bincount(lum, minlength=256)
    win = np.convolve(hist, np.ones(41, int), mode='same')
    peak = int(np.argmax(win))
    sel = px[np.abs(lum - peak) <= 20]
    return np.median(sel, axis=0), len(sel) / len(px)


def find_cost(a, n, wide=0, debug=None):
    if n <= 0:
        return None
    a = a.astype(int)
    lumimg = a.sum(2) // 3
    dbg = debug if debug is not None else {}

    # 1. The bar's inside. Start from a plain-looking row (most of it one colour) and grow up and down while
    #    at least a third of the row stays close to the colour of the row before (name letters cover the rest).
    xa, xb = int(0.06 * W), int(0.94 * W)
    def grow(y, ref, step):
        while 12 <= y + step <= 100:
            px = a[y + step, xa:xb]
            m = np.abs(px - ref).sum(1) < 75
            if m.mean() < 0.3:
                break
            new = np.median(px[m], axis=0)
            if np.abs(new - ref).sum() >= 75:
                break
            y += step; ref = new; refs[y] = new
        return y
    best = None
    tried = set()
    for y in sorted(range(28, 72), key=lambda y: abs(y - 50)):
        ref, share = row_ref(a, y, xa, xb)
        if share < 0.6 or ref.mean() < 45 or y in tried:
            continue
        refs = np.zeros((H, 3)); refs[y] = ref
        t, b = grow(y, ref, -1), grow(y, ref, 1)
        tried.update(range(t, b + 1))
        if 26 <= b - t + 1 <= 44 and (best is None or b - t > best[1] - best[0]):
            best = (t, b, refs)
    if best is None:
        dbg['fail'] = 'no bar'; return None
    top, bot, refs = best
    rlum = refs.mean(1)
    dbg['rows'] = (top, bot)

    near = lambda y, x: np.abs(a[y, x] - refs[y]).sum() < NEAR
    dark = lambda y, x: lumimg[y, x] < min(90, 0.45 * rlum[y])

    # 2. The rounded right end: find its dark outline on the bar's second row (no symbols reach it),
    #    then follow the outline down, row by row.
    y = top + 1
    x = int(0.80 * W)
    while x < W - 4 and not dark(y, x):
        x += 1
    if x >= int(0.985 * W):
        dbg['fail'] = 'no cap'; return None
    outl = {y: x}
    for y in range(top + 2, bot):
        p = outl[y - 1]
        for dx in (0, 1, -1, 2, -2):
            if dark(y, p + dx):
                outl[y] = p + dx; break
        else:
            dbg['fail'] = 'lost cap at %d' % y; return None
    # walk left from the tracked pixel to the outline's inner edge (outline at most 5 px thick)
    capin = {}
    for y, x in outl.items():
        k = 0
        while k < 5 and dark(y, x - 1):
            x -= 1; k += 1
        capin[y] = x - 1      # last pixel inside the bar
    dbg['cap'] = (min(capin.values()), max(capin.values()))
    xs = list(outl.values())
    mid = (top + bot) // 2
    # the outline must bulge right in the middle, like a rounded end
    if not (outl[mid] >= outl[top + 1] + 2 and max(xs) - min(xs) <= 14):
        dbg['fail'] = 'cap shape'; return None

    # 3. The symbols' right edge. The rightmost dark pixel left of the outline on the middle rows (rims,
    #    shadows and glyphs are dark), then on to the right while the columns still differ from the bar.
    core = range(mid - 10, mid + 11)          # the symbols' middle rows
    colbusy = lambda x: sum(0 if near(y, x) else 1 for y in core)
    coldark = lambda x: sum(1 if dark(y, x) else 0 for y in core)
    edges = []
    for y in core:
        x = capin[y] - 2
        while x > int(0.55 * W) and not dark(y, x):
            x -= 1
        edges.append(x)
    Rd = sorted(edges)[-3]
    capmin = min(capin[y] for y in core)
    # 4. The first symbol's left edge: walk left over columns with dark pixels (gaps up to 6 px between
    #    symbols), stopping at a wider gap once past where the symbols should start.
    width = (n - wide) * PITCH + wide * PITCH_WIDE      # from the left of the first shadow to the last rim
    Lexp = int(round(Rd + 1 - width))
    Ld, gap, x = Rd, 0, Rd
    while x >= Lexp - 10:
        if coldark(x) >= 1:
            Ld, gap = x, 0
        else:
            gap += 1
            if gap > 6 and x <= Lexp + PITCH / 2:
                break
        x -= 1
    # The last symbol's rim can be pale (plain numbers) and has a soft glow: go right while the columns
    # still differ from the bar, and at least to where n symbols end. Never closer than 3 px to the cap.
    Rb = Rd
    while Rb + 1 <= min(capmin - 3, Rd + 5) and colbusy(Rb + 1) >= 4:
        Rb += 1
    R = max(Rb, min(capmin - 3, int(round(Ld + width - 1))))
    L = Ld
    while L > Ld - 3 and colbusy(L - 1) >= 3:   # the soft glow left of the first symbol
        L -= 1
    dbg.update(Rd=Rd, R=R, Ld=Ld, L=L, Lexp=Lexp, w=R - Ld + 1)
    if not (width - 10 <= Rd - Ld + 1 and width - 6 <= R - Ld + 1 <= width + 5) or gap <= 6:
        dbg['fail'] = 'width'; return None
    # rows the symbols reach: from their dark rows, out while the row still differs from the bar
    cap_at = lambda y: capin[min(max(y, top + 1), bot - 1)]
    span_x = lambda y: range(Ld, min(R, cap_at(y) - 2) + 1)      # never count the cap's own outline
    rowbusy = lambda y: sum(0 if near(y, x) else 1 for x in span_x(y))
    sy = [y for y in range(top, bot + 1) if sum(1 if dark(y, x) else 0 for x in span_x(y)) >= 2]
    sy0, sy1 = min(sy), max(sy)
    d0, d1 = sy0, sy1
    while sy0 - 1 > max(top, d0 - 5) and rowbusy(sy0 - 1) >= 4:
        sy0 -= 1
    while sy1 + 1 < min(bot, d1 + 3) and rowbusy(sy1 + 1) >= 4:
        sy1 += 1
    dbg['sy'] = (sy0, sy1)
    # 5. The rectangle: the symbols plus a 1-2 px margin, kept inside the bar and left of its rounded end.
    y0, y1 = max(top, sy0 - 1), min(bot, sy1 + 1)
    x0 = L - 2
    x1 = min(R + 2, min(cap_at(y) for y in range(y0, y1 + 1)) - 1)     # 1 px clear of the outline
    if x1 < R - 1:
        dbg['fail'] = 'cap too close'; return None
    # name letters (dark, or light on a dark bar) right next to the cost: covering would clip them
    letter = lambda y, x: dark(y, x) or lumimg[y, x] > rlum[y] + 70
    if any(letter(y, x) for y in core for x in range(x0 - 3, x0)):
        dbg['fail'] = 'name touches cost'; return None
    return (x0 / W, (x1 + 1) / W, y0 / H, (y1 + 1) / H)


def side_colours(a, span):
    """Per row of the rectangle: the plain bar's colour at its left edge and at its right edge.
    Returns (left, right, grain): two Nx3 arrays (N = rows) and how speckled the bar is."""
    ai = a.astype(int)
    x0, x1 = int(round(span[0] * W)), int(round(span[1] * W))
    y0, y1 = int(round(span[2] * H)), int(round(span[3] * H))
    def plain_px(rows, xa, xb, like, tol):
        px = ai[rows[0]:rows[1], xa:xb].reshape(-1, 3)
        return px[np.abs(px - like).sum(1) < tol]
    def plain_median(rows, xa, xb, like, tol):
        ok = plain_px(rows, xa, xb, like, tol)
        return np.median(ok, axis=0) if len(ok) >= 4 else None
    # Sample right next to the cost (find_cost made sure no letters are there): 4 px x 5 rows. On a speckled
    # bar that is too few pixels and the rows come out striped, so there take 12 px.
    probe = plain_px((y0, y1), x0 - 4, x0, row_ref(ai, (y0 + y1) // 2, max(0, x0 - 40), x0)[0], 2 * NEAR)
    lum = probe.sum(1) / 3
    grain = float(np.median(np.abs(lum - np.median(lum)))) if len(lum) else 0.0
    sw = 12 if grain >= GRAINY else 4
    left = []
    for y in range(y0, y1):
        ref, _ = row_ref(ai, y, max(0, x0 - 40), x0)
        cl = plain_median((y - 2, y + 3), x0 - sw, x0, ref, NEAR)
        left.append(ref if cl is None else cl)
    left = np.array(left)
    # How the bar's colour changes from left to right across the cost, measured on the plain rows just
    # above and just below the rectangle, blended between the two down the rows.
    def delta(rows, like):
        l = plain_median(rows, x0 - sw, x0, like, NEAR)
        r = plain_median(rows, x1 - 4, x1, like, NEAR)
        return np.zeros(3) if l is None or r is None else r - l
    dt, db = delta((y0 - 3, y0), left[0]), delta((y1, y1 + 3), left[-1])
    s = np.linspace(0, 1, len(left))[:, None]
    right = left + dt * (1 - s) + db * s
    return left, right, grain


def fill(a, span, speckle=True):
    """Cover the rectangle. Each row runs from its left colour to its right colour. On a speckled bar a smooth
    fill shows as a blank box, so with speckle=True the bar's own speckle is added back: the pixels of a
    letter-free strip just left of the cost, each minus the median of its 3x5 neighbourhood, repeated back and
    forth across with a scrambled start per row."""
    a = a.copy(); ai = a.astype(int)
    x0, x1 = int(round(span[0] * W)), int(round(span[1] * W))
    y0, y1 = int(round(span[2] * H)), int(round(span[3] * H))
    left, right, grain = side_colours(a, span)
    t = (np.arange(x0, x1) - x0 + 0.5) / (x1 - x0)          # 0 at the left edge, 1 at the right
    rows = [left[k] * (1 - t)[:, None] + right[k] * t[:, None] for k in range(y1 - y0)]
    if speckle and grain >= SPECKLED:
        # strip: up to 16 columns left of the cost with no letter pixels on these rows
        rl = left.sum(1) / 3
        def letter_free(x):
            lum = ai[y0:y1, x].sum(1) / 3
            return np.all((lum > 0.45 * rl) & (lum < rl + 70))
        sx = x0
        while sx > x0 - 16 and letter_free(sx - 1):
            sx -= 1
        sw = x0 - sx
        if sw >= 6:
            period = 2 * sw - 2
            for k, y in enumerate(range(y0, y1)):
                # only the fine grain: each pixel minus the median of its 3x5 neighbourhood (no shine or streaks)
                res = np.array([ai[y, x] - np.median(ai[y - 1:y + 2, max(sx, x - 2):min(x0, x + 3)].reshape(-1, 3), axis=0)
                                for x in range(sx, x0)])
                off = (k * 7 + k * k * 3) % period            # scrambled per row: no columns or diagonals line up
                idx = [(i + off) % period for i in range(x1 - x0)]
                idx = [x0 - sx - 1 - (p if p < sw else period - p) for p in idx]   # back and forth
                rows[k] = rows[k] + res[idx]
    for k, y in enumerate(range(y0, y1)):
        a[y, x0:x1] = np.clip(np.round(rows[k]), 0, 255).astype(np.uint8)
    return a


COSTS = {  # (symbols, of which hybrid/Phyrexian) per sample card: count of '{', and of '{' holding a '/'
    "Aang's Journey": (1, 0), "Abandoned Sarcophagus": (1, 0), "Abby, Merciless Soldier": (3, 0), "Aboroth": (3, 0),
    "Abstruse Archaic": (1, 0), "Abzan Falconer": (2, 0), "Acidic Slime": (3, 0), "Act of Aggression": (3, 2),
    "Adeline, Resplendent Cathar": (3, 0), "Adrix and Nev, Twincasters": (3, 0), "Ajani Steadfast": (2, 0),
    "Akroma's Vengeance": (3, 0), "Alela, Cunning Conqueror": (3, 0), "All Is Dust": (1, 0), "Alpha Deathclaw": (3, 0),
    "Assassin's Trophy": (2, 0), "Bloodbraid Elf": (3, 0), "Cold-Eyed Selkie": (3, 2), "Dinosaur Cat Token": (0, 0),
    "Drake Token": (0, 0), "Elspeth, Sun's Champion": (3, 0), "Elvish Mystic": (1, 0), "Forest": (0, 0), "Grave Titan": (3, 0),
    "Gray Merchant of Asphodel": (3, 0), "Loyal Unicorn": (2, 0), "Mutavault": (0, 0), "Mystic Confluence": (3, 0),
    "Mystic Forge": (1, 0), "Mystic Monastery": (0, 0), "Night's Whisper": (2, 0), "Spitting Image": (3, 2),
}

if __name__ == '__main__':
    folder = sys.argv[1]
    files = sorted(f for f in os.listdir(folder) if f.lower().endswith('.jpg'))
    tiles = []
    for f in files:
        n, wide = COSTS.get(f.split('_')[0], (0, 0))
        img = Image.open(os.path.join(folder, f)).convert('RGB').resize((W, H))
        a = np.asarray(img)
        dbg = {}
        span = find_cost(a, n, wide, dbg)
        print(f, 'n=%d' % n, 'cost at x %.3f-%.3f, y %.3f-%.3f' % span if span else 'none (symbols kept)',
              dbg if '-v' in sys.argv else '')
        after = Image.fromarray(fill(a, span)) if span else img
        tiles.append((f, img.crop((0, 0, W, 110)), after.crop((0, 0, W, 110)), span))
    sheet = Image.new('RGB', (2 * W + 30, len(tiles) * 132 + 10), (40, 44, 70)); d = ImageDraw.Draw(sheet)
    for k, (f, bf, af, span) in enumerate(tiles):
        y = 10 + k * 132
        d.text((10, y), f + ('' if span else '   (none: symbols kept)'), fill=(255, 255, 255))
        sheet.paste(bf, (10, y + 16)); sheet.paste(af, (20 + W, y + 16))
    sheet.save(os.path.join(folder, 'cost_preview2.png'))
    print('wrote', os.path.join(folder, 'cost_preview2.png'))
