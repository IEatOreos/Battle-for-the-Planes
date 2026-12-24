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
| Engine server (`server/`) | Working. Starts a 1-vs-1 Commander game with any of Forge's 184 Commander precon decks, you vs the Forge AI, or a four-player Commander free-for-all against three AIs. Tested by a script that plays full games to the end. Also searches the whole card collection and edits decks by Forge's rules (Commander and 60-card formats), and starts 60-card duels. Plays AI vs AI games for you to watch (pause, 1x, 2x, 4x) and writes a log of every one, to find the cards the AI plays badly. |
| Protocol (`protocol/README.md`) | v0.4 documented: game state, events, every player decision, card search and the deck editor. |
| Unity client (`client-unity/`) | Main menu (Home, Decks with new/clone/delete, Settings, About, battle setup with a battlefield gallery), fifteen battlefields (seven 3D boards, eight painted), cards that glide between zones, glow for playable cards and targets, hover preview with card art, windows for every choice the engine asks for, the stack, a game log, a pause menu, victory/defeat screens. Four-player Commander from the Play menu: you and three AIs, one on each side of the table, each with its own difficulty and deck; click a portrait to choose who to attack; commander damage on each portrait. Ranked play on three ladders, Constructed, Commander and Four-Player (a Commander free-for-all scored by place: 1st gains, 3rd and 4th lose, 2nd earns BP back for its damage and knockouts), on a ladder of 75,000 ranked bots that look like players: each has a hidden skill, a deck of its own that suits it and a record of its own, climbs by the same rules, and plays while you're away, so the ladder moves and about 6% end a month in Mythic. The top 1,500 of Mythic are numbered, like Arena. Everyone, bots included, starts each season Unranked; wins add and losses take Battle Points (more for a win and less for a loss in the low ranks, like Arena) from Bronze Tier 4 up to Mythic, and each monthly season ends with rewards by rank. A full deck editor: searchable card collection with filters, deck list and table views, sideboard, commander, mana curve and statistics, undo, paste and copy of decklists. Every menu has its own full-screen background. AI difficulty Easy, Normal or Hard (hidden skill levels Novice to Master underneath, used by the ranked bots) and a play style (aggressive, balanced, defensive, or the way its deck wants), or a personality instead: Gambler (risky all-in attacks, coin flips and dice), Control Mage (counters and removal held for your turn, mana kept open) or Hoarder (builds a big board, then one overwhelming swing); every deck is rated for power from Casual to Elite, and an AI with no deck picked brings one that suits its difficulty. Events: Quick Draft (three packs of a set with seven other drafters), Sealed (six packs) and Cube Draft (the cube of the week), each a 40-card deck played until 7 wins or 3 losses, with coins in, prizes of coins and packs out, and the drafted or opened cards kept (Cube's aren't); and the Planeswalker Gauntlet, one of your decks against all six AI difficulties in a row. Format queues: Standard, Alchemy, Historic, Pioneer and Timeless Play (both decks follow the format's rules) and Commander Play. In ranked, the format queues and the draft events the opponents are bots shown as players (names, ranks, borders); Bot Match, the Duels and the Gauntlet say they are AI. Compile-checked against Unity's real libraries. |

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
   - **Decks** shows every deck with its commander's art. Click a deck to select it, then **Use this
     deck**, or **Edit deck** to open it in the deck editor (a ready-made deck opens as your own copy).
     **New deck** starts a Commander deck or a 60-card deck, empty or from a pasted decklist;
     **Clone** makes your own editable copy; **Delete** removes one of your own decks.
   - **About** has the credits and the fan content notice.
   - The big **PLAY** button at the bottom opens the game modes. Pick **Commander Duel**, choose the AI's
     deck, and press **START GAME**. With a 60-card deck selected it is a **60-card Duel** instead
     (20 life, no commanders).

That's it. To stop, press **▶** again.

### The deck editor

The card collection is on the left, your deck on the right.

- **Find cards:** type in the search box (a name, or words like `t:dragon`, `o:flying`, `mv>=5`), switch
  the color gems and card-type buttons in the marble bar, and open **Filters** for mana value, rarity,
  set, sorting and card size. Only cards your deck is allowed to hold are shown unless you say otherwise.
- **Add and remove:** click a card to add a copy, right-click it to take one out. The studs under a card
  show how many copies the deck holds. In the list on the right, click a row to take a copy out and
  right-click it for more (move to the sideboard, choose another printing, make it the commander).
- **Look closer:** rest the mouse on any card or row for a large view. The second view button lays the
  deck out on the table in piles by cost. The small columns under the deck's name are its mana curve;
  click them for the full statistics.
- **Stay legal:** the line at the bottom of the deck panel says "Ready to play" or what is still wrong
  (click it for the full list). The mountain button adds basic lands in your spells' colors.
- **Undo, redo** (Ctrl+Z, Ctrl+Y), **paste a decklist**, **copy the decklist** and the **...** menu
  (save a copy, rename, clear) are at the bottom. **DONE** saves and closes; the back arrow asks first
  if there is anything unsaved.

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
The deck editor is built like a small temple: a white marble frieze over the collection, and the deck
standing between two fluted columns under a cornice, with its commander in an arched niche
(`tools/ui/make_editor.py`). Mana costs are shown with our own lettered discs, not Wizards' symbols.

The battlefield gallery offers seven 3D boards (Overgrown Courtyard, Jungle Sun Temple, Astral Observatory,
Frostbound Keep, Emberforge Caldera, Moonlit Crypt and Drowned Orrery 3D) and five painted boards
(Sandstone Medallion, River Valley, Orrery Painting, The Blind Eternities and Canopy Vista).

Choose **Drowned Orrery 3D** from **Battlefield > Change** on the home screen or **Change battlefield**
in the pause menu. The choice carries over to the next match. Click the pearl to speed up the rings
or the stone steps on the right to switch between day and night. Turning off **Battlefield ambience**
stops the moving rings, particles and automatic lighting cycle. The steps still work.

The project documents its original battlefield art in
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
                  deck_editor_test.py, constructed_game_test.py - checks of the deck editor's engine side
                  ui/ - draws the interface art     uishot/ - pictures of the deck editor without Unity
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
- Test the deck editor's engine side: `python tools/deck_editor_test.py` (search, filters, every edit,
  saving) and `python tools/constructed_game_test.py` (builds a 60-card deck and plays a few turns with it).
- Test the events and the format queues: `python tools/limited_test.py` (a whole Quick Draft, deck building, an event game, Sealed and Cube) and `python tools/play_formats_test.py` (deck legality per format, refusals, and a game in each of the six formats).
- Play a four-player Commander game with the test bot: `python tools/smoke_test_client.py 900 --four` (add `--passive` to be knocked out first, `--watch-rest` to keep watching).
- See the deck editor without Unity: [tools/uishot](tools/uishot/README.md).
- Teach the bots a card that Forge marks "AI:RemoveDeck:All" (the AI can't play it): bot logic per effect type
  lives in `server/src/main/java/planes/server/ai/` and replaces Forge's at start up, without changing the
  submodule. The bench checks it: `java -cp server/target/planes-server.jar planes.server.BotBench` sets up a
  board where each card is the right play (scenarios in `server/src/main/resources/planes/ai/bench/`), lets two
  bots play it out and checks what they did. `--flatmc` runs it as in a real game, `--forge-logic` shows what
  Forge's own logic does with the flag cleared, `--verbose` prints the game log and the AI's decisions of a
  failed run. Cards that pass go in `server/src/main/resources/planes/ai/freed-cards.txt`, which the server
  unflags at start up. The bots play the ones that are also in `careful-cards.txt` only when a look ahead, a few turns
  played out in copies of the game, says it pays (`CarefulPlay` and `LongLook`, at most 8 seconds a decision); their
  boards are the `careful-*.txt` files, about 90 minutes of playing, so they run only by name:
  `java -cp server/target/planes-server.jar planes.server.BotBench --runs 1 --flatmc careful-a-b.txt`.
- Update Forge: `cd forge && git fetch --depth 1 origin master && git checkout FETCH_HEAD`, then update
  `<forge.version>` in `server/pom.xml` if Forge's version changed, rebuild, and commit the new submodule
  commit.

### Roadmap (next steps)

1. Run the client in Unity on a real PC and fix whatever shows up.
2. Interactive combat damage assignment and "divide X" effects (currently automatic, see protocol).
3. Better animations: attack swings, damage numbers, spell casting effects, card draw.
4. Sound and music (original or properly licensed).
5. Deck editor: drag and drop, and a way to mark favourite cards.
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
