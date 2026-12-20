# uishot: pictures of the deck editor without opening Unity

The deck editor (`DeckBuilder*.cs`) and the main menu (`MainMenu*.cs`, with `Meta/` for the profile, catalog and art slots) build their screens from code. This tool compiles that same code
against a small stand-in for the parts of Unity it uses, runs it against a real engine server, clicks
through it like a player would, checks what happens, and draws each screen to a PNG. It is a quick way to
see a change and to catch a broken click, and it runs anywhere Mono and Node do. It is not a replacement
for looking at the game in Unity: the stand-in lays things out the way Unity's UI does, but it is not Unity.

| file | what it is |
|------|------------|
| `UnityStub.cs` | The stand-in: `GameObject`, `RectTransform` (anchors, pivots, sizes), `Image`, `RawImage`, `Text`, `Button`, `InputField`, `ScrollRect`, the grid and vertical layouts, masks, `TextAsset`, `Resources`, `PlayerPrefs`, a clock, and `Stage.Dump`, which writes the screen out as JSON. |
| `FakeCardImages.cs` | Stands in for `CardImages.cs` (no downloads). Point `CARD_ART` at a folder of card pictures named like the game's own cache to see real cards; without it every card shows the editor's own stand-in face. |
| `MenuStubs.cs` | Stand-ins for what the main menu touches but the pictures don't need: the battlefield catalogue (eight of the game's battlefields, so battle setup's strip scrolls; picking one keeps it like the game does). The Settings page is the real one. |
| `Shots.cs` | The script: walks through a ready-made Commander deck, a 60-card deck from a pasted list, a brand-new Commander deck, the menu's Decks page with its New deck window, Settings, the AI Opponent page, and the `meta` walk (Home, inbox, Options, Packs, Store, Profile, Mastery, a tracked game, Achievements and the next day), the `craft` walk (the Craft switch over the cards turning gold, the four diamonds over each card, Redeem Wildcards with the card in the middle, minus / Craft / plus, the stacked wildcards, the cost and the not-enough warning, closing without a change, the wildcard wallet with the Wildcard Track and the Vault, crafting a deck's missing cards, and wildcards from packs), the `packs` walk (the pack opening frame by frame, Skip to end, Reveal all, hover inspection, odd pack sizes, late or empty answers, Esc mid-tear, reduced motion, missing art), the `aetherdrift` walk (Aetherdrift's Play and Collector Boosters: each with its own count, wrapper and name on the Packs page and in the Store, both opening as DFT, a refused Collector Booster coming back as one, and the counts after a relaunch), and the `ranked` walk (the BP rules on both ladders, the Profile's rank tiles, the Season Rank window's rewards and every rank, the Play menu's Constructed Ranked and Commander Ranked, battle setup as a ranked game, and a new season's rewards), and the `playflow` walk (from the Play menu to the table: ranked and four-player battle setups closed without starting leave no ladder, table or history behind, Play again keeps the ladder, a start the engine refuses leaves nothing waiting, Recently Played lists only games that started, decks with cards to earn or broken rules, the battlefield strip, and the Step 2.7 checks: the Play panel's art, bands and layer positions, the deck shelves and dock, starters kept by their deck id, battle setup's portrait over its box, the silver seats and ranked overlays, each motion and sound cue firing once, mute and reduced motion, Escape and Cancel during the shuffle, and Watch AI vs AI's guard), and the `events` walk (Quick Draft from the Play menu: the lobby and its set picker, the entry, all 42 picks on the draft screen, the deck builder by hand and by Auto Build, a win and a loss counted once, Retire and Claim Prizes; the Sealed and Cube lobbies; the Gauntlet with no deck, then with a starter, a stage won and the run abandoned), with checks and named screens. The `packs`, `aetherdrift`, `ranked`, `motion`, `battle` and `playflow` walks play the engine themselves, so they run with no server. The meta walk keeps its profile in the temp folder and starts it fresh each run. |
| `render.html` | Draws one dumped screen on a canvas: 9-sliced sprites, tints, repeating textures, masks, textured meshes (the flat pack pouch), and text in the game's fonts with wrapping, best fit and rich text. |
| `shoot.js` | Opens `render.html` for every dumped screen in a headless Chromium (Playwright) and saves the PNGs. |
| `build.sh` | Compiles everything into `uishot.exe`. |

## Running it

Needs a C# compiler (Roslyn `csc`), Mono or .NET to run the result, a `Newtonsoft.Json.dll`, Node with
Playwright, and the engine server listening on 127.0.0.1:7777 (`run-server.bat`, or
`java -jar server/target/planes-server.jar`).

```sh
# from the repository folder
NEWTONSOFT=/path/to/Newtonsoft.Json.dll OUT=/tmp/uishot bash tools/uishot/build.sh
mono /tmp/uishot/uishot.exe /tmp/shots            # runs the script; add "commander", "sixty", "fresh", "menu", "opponent", "meta", "play", "watch", "packs", "aetherdrift", "craft", "ranked", "reset", "battle", "motion", "playflow" or "events" for one walk
node tools/uishot/shoot.js /tmp/shots 2           # draws every screen at 2x (3840 x 2160)
```

`uishot.exe` prints one line per check and ends with `ALL STEPS PASSED`, or says where it stopped and
writes that screen as `zz-where-it-stopped`. It saves and deletes one test deck ("Stompy") on the way.

With Mono and a `Newtonsoft.Json.dll` built for .NET Standard (the one Unity ships), also pass
`CSC="mono /path/to/csc.exe"` and `EXTRA_REFS="-r:/usr/lib/mono/4.5/Facades/netstandard.dll"`.

## When the editor changes

A new Unity call in `DeckBuilder*.cs`, `MainMenu.cs`, `UIKit.cs` or `MenuKit.cs` that the stand-in doesn't know shows up
as a compile error in `build.sh`: add it to `UnityStub.cs` (only what layout and drawing need). The script
finds things on screen by the names the editor gives them (`"Search"`, `"DeckCount"`, `"Tabsideboard"`...),
so renaming one means renaming it in `Shots.cs` too.

## The engine's own start checks

`tools/start_guard_test.py` (engine running) checks that `start_game` refuses a deck it can't play, instead of
dealing a random ready-made deck: an id that doesn't exist, a 60-card deck at a four-player table, and one of
your decks with cards you haven't earned. Run it with `python tools/start_guard_test.py`.
