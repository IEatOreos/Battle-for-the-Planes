# Battle for the Planes

A free, open-source, fan-made Commander game for PC. You play against an AI opponent on an animated
playmat, with real card art loaded from Scryfall.

- **Rules engine:** [Forge](https://github.com/Card-Forge/forge), running as a separate background program
  (it knows the rules of 30,000+ cards and brings a capable AI).
- **Game client:** Unity (C#). It handles the table, cards, animations and menus.

> **Battle for the Planes is unofficial Fan Content permitted under the Fan Content Policy. Not
> approved/endorsed by Wizards. Portions of the materials used are property of Wizards of the Coast.
> ©Wizards of the Coast LLC.**

The game is and will stay **free**: no purchases, no paid extras, no ads. See [Ground rules](#ground-rules).

---

## Status: vertical slice (v0.1)

| Part | State |
|------|-------|
| Engine server (`server/`) | Working. Starts a 1-vs-1 Commander game with any of Forge's 184 Commander precon decks, you vs the Forge AI. Tested by a script that plays full games to the end. |
| Protocol (`protocol/README.md`) | v0.1 documented: game state, events, every player decision. |
| Unity client (`client-unity/`) | Main menu (Home, Decks with import/clone/delete, Settings, About, battle setup with a battlefield gallery), eight battlefields (six lit 3D boards, two painted), cards that glide between zones, glow for playable cards and targets, hover preview with card art, windows for every choice the engine asks for, the stack, a game log, a pause menu, victory/defeat screens. Every menu has its own full-screen background. Compile-checked against Unity's real libraries. |

---

## How to play it on your PC (step by step)

You only need to do steps 1–5 once. Everything is free.

### 1. Install Git

Git downloads this project and keeps it up to date.

1. Go to <https://git-scm.com/download/win> and download **"64-bit Git for Windows Setup"**.
2. Run it and click **Next** on every screen (the defaults are fine).

### 2. Install Java (JDK 21)

Java runs the rules engine.

1. Go to <https://adoptium.net/temurin/releases/?version=21&os=windows&arch=x64&package=jdk>.
2. Download the **.msi** installer for **JDK 21**, Windows, x64.
3. Run it. On the screen with a list of features, click **"Set JAVA_HOME variable"** and choose
   **"Will be installed on local hard drive"**. Then Next until it finishes.

### 3. Download the project

1. Open the **Start menu**, type `cmd`, and open **Command Prompt**.
2. Go to the folder where you want the project, for example your Documents:
   ```
   cd %USERPROFILE%\Documents
   ```
3. Download it (this also fetches the Forge engine; it's large, so give it a few minutes):
   ```
   git clone --recurse-submodules --shallow-submodules https://github.com/IEatOreos/Battle-for-the-Planes.git
   ```
   You now have a folder `Documents\Battle-for-the-Planes`.

### 4. Build the rules engine

1. Open the `Battle-for-the-Planes` folder in File Explorer.
2. Double-click **`build-server.bat`**.
3. A black window builds everything. The first time takes about 3–10 minutes. When it says
   **"Done!"**, press any key to close it.

(If it says *Build FAILED*, copy the text from the window and send it to Claude.)

### 5. Install Unity

1. Download **Unity Hub** from <https://unity.com/download> and install it. Sign in or create a free
   Unity account when it asks (the free **Personal** license is fine).
2. In Unity Hub, click **Installs** (left side) → **Install Editor**.
3. Pick the newest **Unity 6.3 LTS** version (the one labelled LTS) and click **Install**. You don't need
   any extra modules; just continue. This download is big and takes a while.

### 6. Open the game in Unity and press Play

1. In Unity Hub, click **Projects** (left side) → the arrow next to **Add** → **Add project from disk**.
2. Select the folder `Documents\Battle-for-the-Planes\client-unity` and click **Add Project** (or
   **Select Folder**).
3. If Hub shows a warning about the editor version, choose the Unity 6.3 version you installed.
4. Click the project to open it. **The first opening takes several minutes** while Unity imports
   things. If Unity asks about the "new Input System" or to restart, click **Yes**.
5. When the editor is open, press the **▶ Play** button at the top center.
6. The game starts the rules engine by itself (the first start takes 20–60 seconds while it loads every
   card), then shows the main menu:
   - **Home** shows the deck you'll play with and your record against the AI.
   - **Decks** shows every deck with its commander's art. Click a deck to select it (click again to see
     its card list), then **Use this deck**. **Import** lets you paste a decklist from any deck website;
     **Clone** makes your own editable copy; **Delete** removes one of your own decks.
   - **About** has the credits and the fan content notice.
   - The big **PLAY** button at the bottom opens the game modes. Pick **Commander Duel**, choose the AI's
     deck, and press **START GAME**.

That's it. To stop, press **▶** again.

**If something goes wrong:** at the bottom of the Unity editor there is a **Console** tab. Red lines there
are errors. Copy them (click a line, then Ctrl+C) and send them to Claude.

### How to play

- **Glowing teal** card = you can play it right now. **Drag it from your hand onto the table** to play it:
  its mana is paid for you automatically. (Clicking it works too; then you pay yourself, or press **Auto**.)
- Hover over a card in your hand to hold it up large. Drag cards along your hand to put them in the
  order you like.
- **Glowing orange** card or portrait = the game is asking you to pick it (a target, a card to discard...).
  Click it.
- The players are the round portraits in the middle of the table (the opponent's at the top, yours at the
  bottom), with their life on the plate beneath. Click a portrait to pick that player.
- **Attacking**: on your turn the creatures that can attack glow and the rest dim. Click each one you want
  to attack with, then press **"2 Attackers"** (or **All Attack** / **No Attacks**, **Cancel Attacks** to
  start over). Each attacker then lunges at what it hits.
- **Blocking**: drag a line from one of your glowing creatures onto an attacker (or click your creature,
  then the attacker), then press **"1 Blocker"** (or **No Blocks**, **Cancel Blocks**).
- **Targets**: the spell shows large on the right with an arc to the target under the pointer. Click a
  glowing target, then **Submit** (or **Cancel**).
- Hover over any card to see it large, with what its keywords mean. **Graveyard** / **Exile** buttons
  under each player show those zones.
- **Pass until my turn** skips ahead.

### Updating later

In Command Prompt, inside the project folder:

```
git pull
git submodule update --init --depth 1
```

then double-click `build-server.bat` again.

---

## Look and feel

The goal is the *feel* of a polished digital card game: a rich battlefield, smooth card motion, glows,
satisfying feedback. The *look* is our own, though: the "aether night" theme (deep indigo, teal and brass),
the framed windows, buttons, icons, emblem and card back are all original, drawn by code
(`tools/ui/make_ui.py` writes them to `client-unity/Assets/Resources/UI`). Titles are set in Cinzel and text
in Alegreya Sans, both under the SIL Open Font License (`client-unity/Assets/Resources/Fonts`).

There are eight battlefields to play on, picked from a gallery in the menu or the pause menu:
six 3D boards lit in-engine behind the cards (Overgrown Courtyard, Jungle Sun Temple, Astral Observatory,
Frostbound Keep, Emberforge Caldera, Moonlit Crypt), with glowing floor inlays, small coloured lights and
drifting motes, and two painted boards (Sandstone Medallion, River Valley). Each menu page sits on a
full-screen render of one of those scenes. All of it is original and CC0; how it was made is in
`client-unity/Assets/Resources/Playmats/CREDITS.md` and `tools/playmats/`.
We deliberately don't copy Wizards' official digital games' layouts, art or logos: that's one of the
conditions of the Fan Content Policy, and look-alikes are what tends to get fan projects taken down.

## Project layout

```
forge/            Forge (git submodule, GPL-3.0) - the rules engine, unmodified
server/           planes-server: runs Forge with no window and talks to the client over localhost
protocol/         README.md - the message format between server and client (versioned)
client-unity/     the Unity project (open this folder in Unity Hub)
tools/            smoke_test_client.py - a bot that plays a full game against the server
build-server.bat  builds server/target/planes-server.jar (Windows); build-server.sh for macOS/Linux
run-server.bat    starts the engine by hand (Unity normally does this itself)
```

How it fits together:

```
[Unity client (C#)]  <-- JSON lines over TCP 127.0.0.1:7777 -->  [planes-server.jar (Java)]
 table, animation, menus, Scryfall art                            Forge rules engine + Forge AI
```

Forge runs as its **own process**; nothing from Forge is linked into the Unity game. The server
implements Forge's GUI interface (`IGuiGame`) without a window: every question Forge would show in a
dialog becomes a `request` message, and the board is streamed as `state` snapshots plus `event`
messages for animation. Details in [protocol/README.md](protocol/README.md).

## For developers

- Build the server: `build-server.bat` (or `./mvnw -pl server -am package -DskipTests`). Java 17+.
- Run it: `java -jar server/target/planes-server.jar` (from the repository folder). Options:
  `--port 7777`, `--forge-dir path/to/forge/forge-gui`.
- Test it without Unity: `python tools/smoke_test_client.py` (plays a whole game as a bot and prints
  what happens; add `--debug` to print the hand each turn).
- Update Forge: `cd forge && git fetch --depth 1 origin master && git checkout FETCH_HEAD`, then update
  `<forge.version>` in `server/pom.xml` if Forge's version changed, rebuild, and commit the new submodule
  commit.

### Roadmap (next steps)

1. Run the client in Unity on a real PC and fix whatever shows up.
2. Interactive combat damage assignment and "divide X" effects (currently automatic, see protocol).
3. Better animations: attack swings, damage numbers, spell casting effects, card draw.
4. Sound and music (original or properly licensed).
5. Deck builder: search all cards and add them one by one (importing pasted lists already works).
6. Bundle Java with the game so players don't need to install it; a one-click Windows build.

## Ground rules

These follow the [Wizards of the Coast Fan Content Policy](https://company.wizards.com/en/legal/fancontentpolicy)
and the licenses we build on. None of this is legal advice.

1. **Always free.** No charge for the game, no paid cosmetics, no paid early access, no ads.
2. **The Fan Content Policy notice** (top of this page) appears in the README and on the About page of the game's main menu.
3. **No Wizards logos or trademarks, and no copies of their official games' look.** Our name, theme,
   battlefields, interface art and card back are original.
4. **No bundled card art.** Images are fetched at runtime from the [Scryfall API](https://scryfall.com/docs/api),
   following its guidelines (rate limit, User-Agent, local cache, attribution, never paywalled).
5. **GPL-3.0.** Forge is GPL-3.0; it is used unmodified as a submodule, with its license and credits
   intact. This project's own code (server and client) is also released under GPL-3.0, see
   [LICENSE](LICENSE).
6. The Fan Content Policy is Wizards choosing not to enforce some rights, not a guarantee. Free,
   non-commercial, clearly unofficial projects have operated on this basis for years.

## Credits

- [Forge](https://github.com/Card-Forge/forge) and its many contributors: rules engine, card scripts, AI,
  Commander precon decklists.
- [Scryfall](https://scryfall.com): card images and data.
- Battlefield, menu and interface art: original, made for this project with Blender and Python, CC0
  (see `tools/playmats/` and `tools/ui/`).
- Fonts: [Cinzel](https://github.com/NDISCOVER/Cinzel) and [Alegreya Sans](https://github.com/huertatipografica/Alegreya-Sans),
  SIL Open Font License 1.1.
