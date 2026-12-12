# Mirrors CardWidget.FindCost and the tile's cost cover, on real card pictures.
# Usage: python cost_preview.py <folder of card .jpg files>   -> writes cost_preview.png and prints each result
import sys, os, numpy as np
from PIL import Image, ImageDraw
CORE_TOP, CORE_BOT = 0.058, 0.088
def find_cost(a):
    H, W = a.shape[:2]
    y0 = round(H*(1-CORE_BOT)); y1 = round(H*(1-CORE_TOP))         # Unity rows (from the bottom)
    rows = [H-1-y for y in range(y0, max(y0+1, y1))]                # the same rows, from the top
    lo, hi = int(0.06*W), int(0.95*W)
    busy = np.zeros(W, bool)
    for r in rows:
        row = a[r]
        med = np.sort(row[lo:hi], axis=0)[(hi-lo)//2]
        busy |= np.abs(row - med).sum(1) > 70
    gap_big = max(3, int(0.022*W)); i = W-1
    while i > W*0.8 and busy[i]: i -= 1
    if i <= W*0.8: return None, busy
    while i > W*0.7 and not busy[i]: i -= 1
    if i <= W*0.75: return None, busy
    right = left = i; run = 0
    while i > W*0.45:
        if busy[i]: left = i; run = 0
        else:
            run += 1
            if run >= gap_big: break
        i -= 1
    if run < gap_big: return None, busy
    # how far up and down the symbols reach: rows where the cost differs from the plain bar beside it
    L, R, sx = int(left - 0.006*W), int(right + 0.002*W) + 1, int(left - 0.016*W)
    def row_busy(r): return (np.abs(a[r, L:R] - a[r, sx]).sum(1) > 70).any()
    mid = int(0.073*H); top = bot = mid
    r = mid; miss = 0
    while r > int(0.025*H):
        r -= 1
        if row_busy(r): top = r; miss = 0
        else:
            miss += 1
            if miss > 2: break
    r = mid; miss = 0
    while r < int(0.12*H):
        r += 1
        if row_busy(r): bot = r; miss = 0
        else:
            miss += 1
            if miss > 2: break
    return (left/W, (right+1)/W, (top-1)/H, (bot+2)/H), busy
def cover(img, span):
    a = np.asarray(img).copy(); H, W = a.shape[:2]
    left, right, sample = span[0]-0.006, span[1]+0.002, span[0]-0.016
    t, b = int(round(span[2]*H)), int(round(span[3]*H))
    col = a[t:b, int(sample*W)].astype(float)
    x0, x1 = int(left*W), int(np.ceil(right*W))
    a[t:b, x0:x1] = col[:, None, :].astype(np.uint8)
    return Image.fromarray(a)
folder = sys.argv[1]
files = sorted(f for f in os.listdir(folder) if f.lower().endswith('.jpg'))
tiles = []
for f in files:
    img = Image.open(os.path.join(folder, f)).convert('RGB').resize((488, 680))
    span, busy = find_cost(np.asarray(img).astype(int))
    print(f, 'cost at x %.3f-%.3f, y %.3f-%.3f' % span if span else 'no cost found (symbols kept)')
    top_before = img.crop((0, 0, 488, 110))
    top_after = (cover(img, span) if span else img).crop((0, 0, 488, 110))
    tiles.append((f, top_before, top_after, span))
sheet = Image.new('RGB', (2*488+30, len(tiles)*132+10), (40, 44, 70)); d = ImageDraw.Draw(sheet)
for k, (f, bf, af, span) in enumerate(tiles):
    y = 10 + k*132
    d.text((10, y), f + ('' if span else '   (no cost found: symbols kept)'), fill=(255, 255, 255))
    sheet.paste(bf, (10, y+16)); sheet.paste(af, (20+488, y+16))
sheet.save(os.path.join(folder, 'cost_preview.png'))
print('wrote', os.path.join(folder, 'cost_preview.png'))
