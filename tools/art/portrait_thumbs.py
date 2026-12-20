#!/usr/bin/env python3
"""Makes the small copies of the portraits (Resources/Art/avatar/small/NNN.jpg, 512 x 512) from the full ones
(Resources/Art/avatar/NNN.png, 1024 x 1024). Grids and small rings use the small copy, so a page of 100 portraits
keeps about a quarter of the memory. Run it again after adding or changing a portrait:

    python3 tools/art/portrait_thumbs.py

Needs Pillow (pip install pillow). Only portraits whose small copy is missing or older are made again.
"""
import glob
import os
import sys

from PIL import Image

SIZE = 512
QUALITY = 95

root = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "client-unity", "Assets", "Resources", "Art", "avatar")
small = os.path.join(root, "small")
os.makedirs(small, exist_ok=True)
made = 0
for src in sorted(glob.glob(os.path.join(root, "[0-9][0-9][0-9].png"))):
    dst = os.path.join(small, os.path.basename(src)[:-4] + ".jpg")
    if os.path.exists(dst) and os.path.getmtime(dst) >= os.path.getmtime(src):
        continue
    with Image.open(src) as im:
        im = im.convert("RGB")
        if im.size != (SIZE, SIZE):
            im = im.resize((SIZE, SIZE), Image.LANCZOS)
        im.save(dst, "JPEG", quality=QUALITY, subsampling=0, optimize=True)
    made += 1
print("made %d small portraits in %s" % (made, os.path.normpath(small)), file=sys.stderr)
