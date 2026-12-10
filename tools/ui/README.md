# Interface art generator

`make_ui.py` draws every piece of interface art the Unity client uses: the framed window, buttons,
pills, picture frame, drop shadow, glows, the life orb and its ring, color gems, the emblem, the card
back and the icon set. Everything is drawn from formulas (signed distance shapes), so there are no
source images to keep and nothing borrowed from anywhere else. The output is CC0.

Needs Python 3 with `numpy`, `scipy` and `pillow`.

```sh
python3 tools/ui/make_ui.py client-unity/Assets/Resources/UI/
```

`make_pieces.py` draws the frames of the board pieces (what a card becomes on the battlefield): for each
outline (creature, token, planeswalker, land, artifact, enchantment) a mask, a tintable name plate, a brass
rim and a soft shadow, plus the power/toughness badge and the "tapped" icon. It reuses the helpers of
`make_ui.py` and writes to the same folder. The sizes in it are repeated in `Pieces.cs`; keep them in step.

```sh
python3 tools/ui/make_pieces.py client-unity/Assets/Resources/UI/
```

`UIKit.cs` (`Skin`) loads the files by name and slices the stretchable ones; the slice borders are
listed there and must match the sizes used in `make_ui.py`. Unity import settings for the folder are
applied automatically by `Assets/Editor/PlaymatImportSettings.cs`.
