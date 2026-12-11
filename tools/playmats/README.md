# Playmat generators

Scripts that make the playmat art in `client-unity/Assets/Resources/Playmats`. The art they produce is
CC0 (see the CREDITS.md there); these scripts are part of the repository and under its license.

Needs Python 3 with `numpy`, `scipy` and `pillow`; the 3D courtyard also needs Blender's Python module
(`pip install bpy`, which matches a specific Python version) or can be run inside Blender.

```sh
cd tools/playmats
mkdir -p out
# Overgrown Courtyard (3D board for Unity + a Cycles preview render)
python3 floor_tex.py 4096 out/          # floor_albedo.png, floor_normal.png, layout.json
python3 textures3d.py out/              # stone_albedo.png, stone_normal.png, leaf_atlas.png
python3 build_courtyard.py out/ out/courtyard_preview.png 3840 64 out/board.fbx
# Jungle Sun Temple (3D board)
mkdir -p temple
python3 temple_floor.py 4096 temple/
python3 temple_textures.py temple/      # stone, mosaic, tropical leaf atlas
python3 build_temple.py temple/ temple/preview.png 3840 64 temple/board.fbx
# The four "realm" boards: astral (Astral Observatory), frost (Frostbound Keep),
# ember (Emberforge Caldera), crypt (Moonlit Crypt)
mkdir -p astral
python3 realm_floor.py astral 4096 astral/     # floor albedo, normal, emission (glowing inlays), layout.json
python3 realm_textures.py astral astral/       # stone, accent and leaf textures
python3 build_realm.py astral astral/ astral/preview.png 1920 72 astral/board.fbx   # also writes lights.json
# A menu background: the same scene from a low camera with depth of field
#   last argument = "camera x,y,z, look-at x,y,z, lens mm" in board metres (x right, y far, z up)
python3 build_realm.py astral astral/ home.png 3840 64 - "-4.4,-7.4,6.4,-0.6,0.5,0,30"
# Flat image playmats (3840x2160)
python3 golden.py 3840 out/sandstone-medallion.png
python3 terrain2.py 3840 out/river-valley.png
```

Then copy `board.fbx` and the textures into `Resources/Playmats/<board id>/` (floor albedo as JPG,
floor normal map scaled to 2048 wide; for the realm boards also `floor_emission.jpg` at 2048 wide and
`lights.json`), and the flat images as JPG into `Resources/Playmats/`. A 640 x 360 JPG of each board goes
in `Resources/Playmats/thumbs/<board id>.jpg` for the gallery, and menu backgrounds go in
`Resources/Backgrounds/` as JPG. `Playmats.cs` lists the boards and their lighting.

The board is 17.6 x 9.9 m (Blender metres = Unity units); the game camera frames the central 16 x 9 m
from 20 m away, tilted 12 degrees. `Playmats.cs` in the client sets up the same camera and a matching sun.
