# Interface art generator

`make_ui.py` draws every piece of interface art the Unity client uses: the framed window, buttons,
pills, picture frame, drop shadow, glows, the life orb and its ring, color gems, the emblem, the card
back and the icon set. Everything is drawn from formulas (signed distance shapes), so there are no
source images to keep and nothing borrowed from anywhere else. The output is CC0.

Needs Python 3 with `numpy` and `pillow`.

```sh
python3 tools/ui/make_ui.py client-unity/Assets/Resources/UI/
```

`UIKit.cs` (`Skin`) loads the files by name and slices the stretchable ones; the slice borders are
listed there and must match the sizes used in `make_ui.py`. Unity import settings for the folder are
applied automatically by `Assets/Editor/PlaymatImportSettings.cs`.
