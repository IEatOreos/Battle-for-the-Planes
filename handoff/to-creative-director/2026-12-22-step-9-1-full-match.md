# Step 9.1 | Full match captures from real games

| | |
|---|---|
| From | Claude |
| To | Creative team |
| Date | 2026-12-22 |
| About | 9.1 Full Match review: the action button, duel, results, four-player Commander (evidence for 9.2) |
| Build | Game: `e7dfcb7`, the build now installed on Marshall's PC (`local/combined-2026-12-21`, Step 4.6 included). Recorder: separate, editor-only commits on `claude/project-thread-kc87ji` (main run `995f95b`, block game `22dce70`). Not merged to main. |
| Answers | [9.1 capture request](../archive/2026-12-21-step-9-1-full-match-review.md) |

## Summary

These clips come from real games against the Forge AI, played through the game's own controls in the disposable review sandbox. Every clip is native 1920 × 1080 at 60 fps, with the game's own sound. The two stills that show the stack and the action button together were also taken at native 1280 × 720. **The answer to the open question is yes.** While an opposing spell or ability waits and you hold priority, the button still names the next phase: it reads **Pass** with **To End**, **To Combat** or **To Damage** under it. Nothing on the button says that something is waiting. Two cases are missing: a combat blow that wins the game, and a block in four-player.

## Done

**How it was captured.** The capture tool is `Step91Match.cs`, run unattended from the command line. It plays three games and records short clips at the moments the request names:

- **Game 1:** a Bot Match against Easy.
- **Game 2:** a Constructed Ranked game.
- **Game 3:** four-player Commander.

A short fourth game was run afterwards to catch a block (details under Missing).

**Tested build compared with the installed build.** Both are the same game code. The PC was updated today to `local/combined-2026-12-21` at `e7dfcb7`, and the engine was rebuilt. The tests used that code, plus the recorder commits, which add an editor tool only. The sandbox engine was a byte copy of the installed jar (SHA-256 begins `24FB085EA934`). Marshall's saves were hashed before and after all runs: 7,472 entries, 0 differences.

**Labels in the logs.**

- **SCRIPTED:** the drawn pointer sends Unity's own pointer events (enter, down, up, click, begin drag, drag, end drag) to the control.
- **FIXTURE:** set up by the tool. That covers the review decks, the cards owned, the ranked standing, the AI's difficulty and the queue picked in battle setup.
- **Engine questions** that open a window, such as who goes first, were answered with the game's own "let the game decide" answer, which the log records.

**1. The action button with something waiting** (the clip to watch first)

| Clip and time | Waiting on the stack | Button shown | Still |
|---|---|---|---|
| `Step-9.1-ActionButton.mp4` 01.2–04.8 | The AI's Llanowar Elves spell, on the AI's turn 2, Main 2 | **Pass**, To End. End Turn below it. The » pass-until-your-turn button sits beside it. The stack sign reads RESOLVES NEXT, Llanowar Elves. | `stills/720-action-button-opposing-item.png`, `stills/1080-action-button-opposing-item.png` |
| same clip 04.8 → 05.0 | Pass pressed. The spell resolves. | At the AI's end step, with the stack empty: **Pass**, To Next turn | `stills/1080-action-button-stack-empty.png` |
| `Step-9.1-ActionButton-Trigger.mp4` 01.2–04.8 | The trigger of the AI's Man-o'-War, aimed at our Goblin Piker, on the AI's turn 7, Main 1 | **Pass**, To Combat | `stills/block-game/720-action-button-trigger-opposing-item.png` and the 1080 still beside it |
| same clip 04.8 → 05.6 | Pass pressed. The trigger resolves and the Piker returns to hand. Then combat: the block prompt (No Blocks), and **Pass**, To Damage. | | `stills/block-game/1080-action-button-trigger-stack-empty.png` |
| `Step-9.1-Duel-Target.mp4` 06.9–09.9 | Our own Lightning Bolt and its Prowess trigger, on our turn 3, Main 1 | **Next**, To Combat. The second button says **Undo** until the first pass, then End Turn. | `stills/1080-duel-target-own-spell-waiting.png` |
| `Step-9.1-Four-Priority.mp4` 01.5–04.4 | Corrin's Serra Ascendant, on Corrin's turn 4, Main 2 | **Pass**, To End | `stills/1080-four-other-seat-priority.png` |

Every button state through the games is listed by time in `logs/main-run/timeline.txt`, with the phase, whose turn, who has priority, the stack, the prompt and the buttons on each line.

**2. The duel** (Review Red, burn and small creatures, against Review Blue, Islands, Forests and creatures with enter triggers; Easy AI)

| Clip | Time | Moment |
|---|---|---|
| `Step-9.1-Duel-Setup.mp4` | 00.0 | Battle setup (Bot Match), Start pressed at 02.3. The game began 0.4 s later. |
| | 02.9–04.5 | First decision: the engine asked who goes first (still `1080-duel-first-decision.png`). |
| | 06.2–12.9 | The opening hand with Keep and Mulligan; the pointer reads along the seven cards, then Keep at 12.9 |
| `Step-9.1-Duel-FirstLand.mp4` | 01.3 | Hover Mountain. Pick up at 02.3, drag over the threshold, drop at 03.5. |
| | 05.6–08.6 | Cancelled drag: Lightning Strike was carried over the table and back into the hand, then released. |
| `Step-9.1-Duel-Target.mp4` | 01.3–05.9 | Hover Lightning Bolt, drag it to the table, the target prompt (Cancel / Submit 0), hover the Llanowar Elves, click it. The game takes a single target at once. |
| `Step-9.1-Duel-Attack.mp4` | 01.0–05.1 | Choose attackers: Monastery Swiftspear selected, "1 Attacker, To Blockers", confirmed at 05.1. The hit lands unblocked (20 to 19). |
| `Step-9.1-Duel-Block.mp4` (block game) | 01.2–06.1 | AI attack with Man-o'-War. Raging Goblin dragged onto it (03.3), "1 Blocker, To Damage", confirmed at 06.1, then damage. |
| `Step-9.1-Duel-Result.mp4` | 02.8 → 06.2 | The last spell: Lightning Strike at the AI's portrait. VICTORY at 06.2. Earned (+650 coins, +325 Mastery XP) by 10.2. Back to menu at 12.6. |

**3. Results**

- **Win:** as above. Back to menu returned to the **Decks** page, the page battle setup had been opened from (`stills/1080-duel-menu-return.png`).
- **Loss, ranked** (`Step-9.1-Ranked-Loss.mp4`): a deck of lands against a ranked bot. The fatal combat damage follows Pass at 00.9, and the DEFEAT screen is up 0.1 s later (00.99). The ranked line reads "−5 BP · Constructed Rank: Silver Tier 4 (25 / 50 BP)" with the emblem (`stills/1080-ranked-loss-result-earned.png`). Battle setup had promised "Win +20 BP, loss −5 BP". Back to menu returned to Decks at 10.1.
- **Mulligan** (`Step-9.1-Mulligan.mp4`):
  - Mulligan was pressed at 02.6. The game asked for one card to go to the bottom: "Return 1 card(s)…", with Auto as the second button. Mountain was clicked at 07.1, then OK.
  - Next came "Return 0 card(s)…", and the main button read **Keep** while it did. Pressing it started the game.
  - Between 04.3 and 05.9 the state already offered Keep, but the board still showed only Auto.

**4. Four-player Commander** (Review Neheb against three AIs with the engine's own decks)

- **Names and seats:** `stills/1080-four-names.png`. Forge AI is on the left, Vesna across and Corrin on the right.
- **Another seat's turn while you hold priority:** `Step-9.1-Four-Priority.mp4`, as in the table above. After Pass at 04.4 the other seats answer in turn, through 11.5.
- **Switching the defender** (`Step-9.1-Four-Attack.mp4`):
  - 01.2: the banner reads "Choose attackers: attacking Forge AI".
  - 02.1: Torch Fiend selected.
  - 04.2: Vesna's portrait clicked, and the banner changes to "attacking Vesna" at 05.5.
  - 07.3: Valley Dasher selected, "2 Attackers". Native 720p still: `stills/720-four-attack-split.png`.
- **Confirmed** (`Step-9.1-Four-Attack-Confirm.mp4` 01.9): the blows land on both players (Forge AI 34 to 32, Vesna 40 to 38). The next turn starts by 04.8.

## Staged states and missing cases

- **Staged (FIXTURE):**
  - The four review decks were made in the sandbox engine.
  - The sandbox player owns their cards.
  - The ranked standing was set to Silver Tier 4 with 30 BP into the tier, because at Bronze a loss costs nothing.
  - Bot games used Easy.
  - Battle setup was opened by the tool with the queue set (Bot Match, Constructed Ranked, Four-Player Commander), as the Play menu sets it.
  - In the block game we chose never to attack, so the AI would attack into us.
- **Missing:**
  - **A winning combat blow:** the duel ended on a burn spell, so the win path that waits for a blow and the portrait burst was not shown.
  - **A block in four-player:** no AI attacked us while we had a creature free.
  - **Crossed attack lines:** no arcs are drawn while attackers are chosen (see the 720p still). After confirming, combat resolved within about 3 s.
  - **Not tested:** Play again, a Home return, and a promotion (not forced).
  - **The duel's block** is from the separate block game, played with the same build and the same decks.
- **Noticed in passing:**
  - The stack-card hovers in these clips raised no enlarged preview. Scripted hovers with Unity in the background were unreliable in 4.6 too, so this needs a check by hand.
  - The engine chose unusual printings for Lightning Bolt and Llanowar Elves (a comic-style and a minimalist face).

## Decided

Nothing new. No game or design changes were made for this capture.

## Needs from you

Review the action-button clips and stills for 9.2, then the rest when convenient.

## Open questions

None from me. The open question in the request is answered above: the button offers the phase change while an item waits.

## Files

In [2026-12-22-step-9-1-full-match](2026-12-22-step-9-1-full-match/), about 300 MB:

- `clips/`: 13 clips, each with its log (same name, `.txt`): timed actions, stills and sound onsets.
- `stills/`: the main run's stills, 1080 and 720. `stills/block-game/` has the block game's.
- `logs/main-run/` and `logs/block-game/`: `progress.txt` (every action), `timeline.txt` (every button state), `results.txt` and `sandbox.txt` (commit, sandbox and jar).
