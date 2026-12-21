# Battle for the Planes: where things stand

_Last updated 2026-12-21 by Claude. Update this page after every change to the game._

## The current build

| | |
|---|---|
| **Build on Marshall's PC** | `local/combined-2026-12-21`, commit `aa36fdb`: every feature branch combined, plus the bot card logic. |
| **Engine** | Builds cleanly (`build-server.bat`). The bots can play 1,928 more cards than stock Forge, and 428 more "usable" ones. |
| **Main branch** | `main` is from December 14 and far behind. Nothing merges into it until Marshall says so. |
| **Backup** | `pc-backup/2026-12-21` on GitHub keeps every local branch and stash that was on the PC. |

## What is in the game

- **Menus:** Home, Decks (with animated deck boxes), Packs and the store, crafting with wildcards, Settings
  (with a debug account reset), About, and the Play panel with battle setup (Step 2.7 design).
- **Play:** Commander Duel and 60-card Duel against the AI, four-player Commander against three AIs,
  AI vs AI watch mode at 1x, 2x and 4x, format queues (Standard, Alchemy, Historic, Pioneer, Timeless,
  Commander Play), and Events: Quick Draft, Sealed, Cube Draft and the Planeswalker Gauntlet.
- **Ranked:** Constructed, Commander and Four-Player ladders, with 75,000 ranked bots shown as players
  and the artist's emblems for every rank and tier.
- **AI:** Easy, Normal and Hard (hidden skill levels Novice to Master), play styles, and three
  personalities: Gambler, Control Mage and Hoarder. A deck power rating from Casual to Elite.
- **Battle screen:** fifteen battlefields (3D and painted, including guild boards such as Rakdos Gorge,
  Azorius Highcourt and Izzet Stormcoil), art-first board pieces, the stack, battle audio (46 sounds),
  25 unlockable avatar borders and 19 sleeves.
- **Deck editor:** the Astral Archive look, search and filters, list and table views, statistics,
  printings, paste and copy of decklists.
- **Packs:** pack wrappers for the newest sets, Aetherdrift Play and Collector Boosters, and the
  rebuilt pack opening with rare and uncommon reveal sounds. Packs cost 1,000 coins, Collector
  Boosters 2,500.

## Creative director handoffs already built

| Handoff | Built in |
|---|---|
| Match Setup 03 layout | `claude/project-thread-0l2xiz` |
| Recording handoff (combat and deck editor pass) | combined build |
| Ranked rank and tier emblems | `claude/project-thread-5p1k3h` |
| Menu Step 1.7, art and motion | `claude/project-thread-73khe8` |
| Handoff 3.2, deck library and editor fixes | combined build |
| Step 2.7, Play panel, deck shelves, battle setup, motion and sound | `claude/project-thread-8hbiiq` |
| Review 3.6, safe saves and ownership | `claude/project-thread-9azl06` |

## Open work

- **Bots learning every card:** in progress on `claude/project-thread-wpc1vq` (wave 64 so far).
  The cards bots still can't play well are listed in the project files under `ai-card-flags/`.
- **Unfinished game modes:** built and waiting for Marshall's review.
- **Merging into main:** waiting for Marshall's go-ahead.

## Where to find things

- Game code and its README: <https://github.com/IEatOreos/Battle-for-the-Planes>
- Art slots that still need art: `docs/art-slots.md` in the repo.
- Design docs: `docs/` (avatar borders, pack opening, ranked play, wildcard crafting).
