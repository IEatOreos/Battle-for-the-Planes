# Usage: python widen_done.py ed_done.png ed_done_wide.png 1290   (the deck editor's wide Done plate)
# Widens the designer's Done plate (ed_done.png, 656 x 232) to a long bar without stretching its corners or its stars:
# the two ends and the middle (with the top and bottom stars) are kept as drawn, and a plain stretch of the plate is
# repeated between them.
import sys
from PIL import Image
src, dst, width = sys.argv[1], sys.argv[2], int(sys.argv[3])
im = Image.open(src).convert("RGBA")
w, h = im.size
L, C0, C1, R = 250, 250, 406, 406          # left end | middle with the stars | right end
tile = im.crop((180, 0, 245, h))
left, mid, right = im.crop((0, 0, L, h)), im.crop((C0, 0, C1, h)), im.crop((R, 0, w, h))
gap = (width - L - (C1 - C0) - (w - R)) // 2
out = Image.new("RGBA", (width, h))
def run(x, n):
    for i in range(0, n, tile.width):
        piece = tile if i + tile.width <= n else tile.crop((0, 0, n - i, h))
        out.paste(piece, (x + i, 0))
x = 0
out.paste(left, (x, 0)); x += L
run(x, gap); x += gap
out.paste(mid, (x, 0)); x += mid.width
rest = width - x - right.width
run(x, rest); x += rest
out.paste(right, (x, 0))
out.save(dst)
print(out.size)
