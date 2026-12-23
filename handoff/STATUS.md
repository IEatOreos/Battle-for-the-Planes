# Battle for the Planes: where things stand

_Last updated 2026-12-23 after the Step 9.12 corrections and their Unity evidence (sandbox only). Phase 9 as first delivered is on Marshall's PC since 2026-12-22. Update this page after every change to the game._

## The current build

| | |
|---|---|
| **Build on Marshall's PC** | `local/combined-2026-12-21` at `43ca92a` (Phase 9 installed 2026-12-22 23:06): every feature branch combined, the bot card logic, Step 3.8, the Step 4.6 Packs work and the Phase 9 Full Match work as delivered for 9.11. Engine rebuilt (jar SHA-256 `68E2DE925F1E…`; the previous `24FB085EA934…` jar is kept for rollback). Saves unchanged by the install. |
| **Phase 9 corrections (not installed)** | `claude/project-thread-kc87ji` at `fd272c4`: the six 9.11 corrections (a dying creature's contact and exit, mulligan returns to the library, crisp short block links, lethal timing, duplicate names, the engine sending blocks before damage) on top of the installed Phase 9 work. Tested in the review sandbox only. Installing it is Marshall's call. |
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
  printings, paste and copy of decklists. Step 3.8 adds its motion and sound: stale search pages wait for the
  latest one, one response per accepted edit or purchase, piles and lists that keep their place, lasting refusal
  and save-failure notes, and a Have, Cost and After review before crafting (on the PC since 2026-12-21).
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
| Step 3.8, Deck Builder motion and sound | `claude/project-thread-2kfhk2` at `dba4a76` (the 3.3 sidebar committed as `98d1478`) |

**Phase 3 complete.** Marshall approved Step 3.8 on 2026-12-21 after the [Unity comparison](archive/2026-12-21-step-3-8-unity-reply/2026-12-21-step-3-8-deck-builder/). All 141 sandbox checks passed. The two readability suggestions remain optional.

## Open work

- **Step 9.12 corrections** | Delivered 2026-12-23 in [Claude's reply](to-creative-director/2026-12-23-step-9-12-corrections.md): all six needs from the [9.11 review](archive/2026-12-22-step-9-11-unity-review.md) corrected, with 31 native 1080p60 clips with traces, 64 stills (native 720p result stills replaced) and logs. Every check written for the six needs passes, including a planned four-player attack blocked through damage and one uninterrupted turn with its reduced take. Untested items (Watch 4×, invalidation, early-exit notice, zone and control changes, live input and others) are listed in the reply. Next: the [9.12 follow-up review](creative-steps/Step-9.12-Full-Match-Follow-Up.md).

- **Step 9.10 Full Match implemented** | Delivered 2026-12-22 in [Claude's reply](to-creative-director/2026-12-22-step-9-10-full-match-implementation.md): all eight approved changes from 9.2 to 9.9, the gameplay motion supplement (flight, tap timing, separate swings, creatures leaving for their pile, draws from the library, turn sweep, reduced motion), with 38 native 1080p60 clips, 720p stills and a cue trace. Reviewed in 9.11; corrected in 9.12 above. On Marshall's PC since 2026-12-22.

- **Step 9.1 Full Match captures** | Delivered 2026-12-22 in [Claude's reply](to-creative-director/2026-12-22-step-9-1-full-match.md): 13 native 1080p clips with game audio and native 720p stills from real games on the installed build: the action button with an opposing spell, an opposing trigger and our own spell waiting (it keeps naming the next phase: Pass / To End, To Combat), the opening, first land, cancelled drag, target, attack, block, a win, a ranked loss with −5 BP, a mulligan, and four-player seats, priority and a defender switch. Missing: a winning combat blow, a four-player block, Play again and a Home return. The baseline is complete.
- **Creative order set by Marshall on 2026-12-21** — **9 → 6 → 7 → 5 → 8 → 10**. [Step 9.1 Full Match review](creative-steps/Step-9.1-Full-Match-Review.md) is first. Keep 4.7 open separately. Defer Store captures until after Phase 7. [Priority note](to-claude/2026-12-21-creative-priority-order.md).

- **Bots learning every card:** in progress on `claude/project-thread-wpc1vq` (wave 64 so far).
  The cards bots still can't play well are listed in the project files under `ai-card-flags/`.
- **Unfinished game modes:** built and waiting for Marshall's review.
- **Step 4.2 Booster identity** | Marshall delegated the visual choice. Keep the [two-line heading](archive/2026-12-21-step-4-2-booster-identity/Booster-4.2.png) under the wildcard tracks through Continue for both boosters.
- **Step 4.3 Reveal notifications** | Marshall approved the [four-second lower-left summary](archive/2026-12-21-step-4-3-reveal-notifications/Reveal-4.3.mp4) on 2026-12-21. Show it after Continue returns to the strip or empty page. [Claude handoff](archive/2026-12-21-step-4-3-reveal-notifications.md). Unity implementation and tests remain pending.
- **Step 4.4 Card inspection readability** | [Comparison ready](archive/2026-12-21-step-4-4-inspection/Inspection-4.4.html), approved by Marshall on 2026-12-21. Unity verification pending.
- **Step 4.5 Packs strip polish** | Marshall approved the [two-line fallback and inset wallpaper credit](archive/2026-12-21-step-4-5-strip/Strip-4.5.html) on 2026-12-21.
- **Step 4.6 Packs implementation** | Built on `claude/project-thread-kc87ji` at `e7dfcb7` (strip plate, opened-product heading, held reward summary, wider inspection with drawn symbols, Packs credit and fade; the engine now sends Vehicle power and toughness). Tested in the review sandbox at native 1080p and 720p: 583 checks passed, with real saves byte-identical. [Claude's reply with clips, stills and logs](to-creative-director/2026-12-22-step-4-6-packs-implementation.md). Open: three scripted hovers dropped in a background rerun. On Marshall's PC since 2026-12-22; not merged to main.
- **Step 4.7 Packs Unity review** | [Review brief](creative-steps/Step-4.7-Packs-Unity-Review.md). The 4.6 evidence is in [Claude's reply](to-creative-director/2026-12-22-step-4-6-packs-implementation.md); the comparison is the creative director's next step.
- **Step 5.1 Store review, paused until after Phase 7** | [Source and recording review](creative-steps/Review-5.1.md) started alongside 4.6 by Marshall. [Two-row concept](to-claude/2026-12-21-step-5-1-store-review/Store-5.1.html) awaits his decision. No Store game changes.
- **Merging into main:** waiting for Marshall's go-ahead.

## Where to find things

- Game code and its README: <https://github.com/IEatOreos/Battle-for-the-Planes>
- Art slots that still need art: `docs/art-slots.md` in the repo.
- Design docs: `docs/` (avatar borders, pack opening, ranked play, wildcard crafting).
- Reviewing in Unity without touching real saves: Tools > Battle for the Planes > Review sandbox (Step 3.8 checks,
  stills and the route recording live there too). Step 9.12 adds `Step912Routes.cs` to it: routes `deaths`, `opening912`, `links`, `four912` and `turn` for `-step911only`; keep the display awake during a run, because a sleeping screen stalls Unity's capture. Step 9.10 adds `Step911Review.cs` (same branch): the 9.11 evidence routes A to I in real games with sandbox fixtures (the engine lays out the table from Forge's game-state text, test hooks only), a cue trace of every sound and impact, written to `%TEMP%\PlanesReviewSandbox\Step911`, unattended with `-executeMethod Planes.EditorTools.Step911Review.Launch` (`-step911only table,clash,flight,opening,creaturewin,spellwin,loss,reduced,four` for some routes). Step 9.1 adds `Step91Match.cs` (same branch): real games against the AI with clips of the action button, duel, results and four-player Commander, written to `%TEMP%\PlanesReviewSandbox\Step91`, unattended with `-executeMethod Planes.EditorTools.Step91Match.Launch` (`-step91only duel|block|loss|four` for one game). Step 4.6 adds `Step46Packs.cs` (same branch): every Packs check at native 1080p and 720p, written to `%TEMP%\PlanesReviewSandbox\Step46`, unattended with `-executeMethod Planes.EditorTools.Step46Packs.Launch`. Step 4.1 adds the Packs capture there (editor tool `Step41Packs.cs`,
  committed as `7714db9` on `claude/project-thread-kc87ji`; on the PC it sits in the working tree, not yet in the combined
  branch). Its clips are written to `%TEMP%\PlanesReviewSandbox\Step41`, because Unity empties `client-unity/Temp` when it
  starts or quits.

