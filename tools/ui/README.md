# Interface art generator

`make_ui.py` draws every piece of interface art the Unity client uses: the framed window, buttons,
pills, picture frame, drop shadow, glows, the life orb and its ring, color gems, the emblem, the card
back and the icon set. Everything is drawn from formulas (signed distance shapes), so there are no
source images to keep and nothing borrowed from anywhere else. The output is CC0.

Needs Python 3 with `numpy`, `scipy` and `pillow`.

```sh
python3 tools/ui/make_ui.py client-unity/Assets/Resources/UI/
```

`make_pieces.py` draws the frames of the board pieces (what a card becomes on the battlefield, including the
arched `tile_token` for creature tokens; `python3 tools/ui/make_pieces.py <out>/ tile_token` redraws just that one): for each
outline (creature, token, planeswalker, land, artifact, enchantment) a mask, a tintable name plate, a brass
rim and a soft shadow, plus the power/toughness badge and the "tapped" icon. It reuses the helpers of
`make_ui.py` and writes to the same folder. The sizes in it are repeated in `Pieces.cs`; keep them in step.

```sh
python3 tools/ui/make_pieces.py client-unity/Assets/Resources/UI/
```

`make_editor.py` draws the deck editor's stonework (files starting with `ed_`): a seamless white marble,
the bevel that turns a rectangle of it into a slab, a cornice, dentils, a Greek key band, a fluted column
with its capital and base, the small columns of the mana curve, the arched niche the commander sits in,
tintable plates and insets, the stand-in card face and its mist, the page-arrow medallion, and the editor's
icons. They are drawn at 2 pixels per layout unit and loaded at 200 pixels per unit, so they stay sharp on
a 4K screen. It also reuses the helpers of `make_ui.py`.

```sh
python3 tools/ui/make_editor.py client-unity/Assets/Resources/UI/
```

`make_crafting.py` draws the crafting art: the wildcard icon, the hammer (craft) icon, the lotus that shows
the wildcards beside the gold, and the wildcard's own card face. They are white and grey; the game tints them
by rarity.

```sh
python3 tools/ui/make_crafting.py client-unity/Assets/Resources/UI/
```

`UIKit.cs` (`Skin`) loads the files by name and slices the stretchable ones; the slice borders are
listed there and must match the sizes used in `make_ui.py`. Unity import settings for the folder are
applied automatically by `Assets/Editor/PlaymatImportSettings.cs`.
