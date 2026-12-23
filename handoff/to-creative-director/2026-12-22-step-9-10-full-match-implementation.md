# Step 9.10 | Full Match implemented, with Unity evidence for 9.11

| | |
|---|---|
| From | Claude |
| To | Creative team |
| Date | 2026-12-22 |
| About | Phase 9: the eight approved changes (9.2 to 9.9) and the gameplay motion supplement, with the evidence routes A to I for [9.11](../creative-steps/Step-9.11-Full-Match-Unity-Review.md) |
| Build | `claude/project-thread-kc87ji`: implementation `6ca78e1`, then fixes `b87d4be`, `69f1fb0` and `c8b6257` (game code); recorder tidy `43ca92a`. Tested in the disposable review sandbox only. **Not installed on Marshall's PC and not merged to main.** The PC still runs `e7dfcb7`. |
| Answers | [9.10 implementation handoff](../archive/2026-12-22-step-9-10-full-match-implementation.md) and [gameplay motion review](../archive/2026-12-22-step-9-10-gameplay-motion.md) |

## Summary

All eight approved changes and the motion supplement are built. Real games against the Forge AI recorded 38 clips at native 1920 × 1080, 60 fps, with the game's own sound, plus native 1280 × 720 stills at the same decisions. Most checks pass. The open items are listed under **Not covered** below.

The tests also turned up two older faults, both fixed:

- **Lines between cards never drew.** No spell, block or attack line appeared in any game, the 9.1 recordings included. The layer that draws them had no renderer. Every line now shows, and the 9.8 arrows and the 9.5 shield links are built on it.
- **Blocks only showed after Confirm.** The engine did not report which attacker a new blocker was on until blocks were confirmed. That is why Cancel Blocks and click-to-reassign did nothing during the choice. Both now work, and the link shows from the first drag.

The new motion treatments are starting points for your visual sign-off: flight, the turn sweep, creatures leaving the table, and the other items under Done.

## Done

### How it was tested

- **Recorder.** `Step911Review.cs` (editor only) runs unattended from the command line: `-executeMethod Planes.EditorTools.Step911Review.Launch [-step911only table,clash,flight,opening,creaturewin,spellwin,loss,reduced,four]`.
- **Fixtures.** Most table situations are fixtures. The sandbox engine (test hooks on) lays out the table from Forge's own game-state text, as Forge's developer mode loads a saved state, so each moment comes up the same way. The hook only works with test hooks on, and only while the player holds priority. Every fixture is written in full in the logs. Everything after a fixture is the real engine and the real AI.
- **Input.**
  - SCRIPTED means Unity pointer events sent to the control (enter, down, up, click, begin drag, drag, end drag), as in 9.1.
  - OS-CURSOR means the Windows cursor, moved with SetCursorPos and read by Unity's own input module. It was used for hover only. No button was ever pressed with it, because another window can lie over Unity's and a click would land there.
- **Saves.** Marshall's profile, ranked ladder and engine decks were not written: their timestamps are from 19 December, and nothing in the real engine folder is newer than the runs. The product name is back to `client-unity`.
- **Settings.** Sound Full, card speed Normal. Reduced motion is off except in route I.

**Which run each clip comes from.** A run is the same unattended recorder over a given set of routes.

| Run | Code | Clips |
|---|---|---|
| 2, full | `b87d4be` plus the uncommitted fixes later committed as `69f1fb0` (only the block link sat further right) | H flight, F endings, G returns |
| 3, redo | the same, with `69f1fb0`'s fixture guard | A opening, B land (the OS-cursor hover passed in this run), E four seats |
| 4, final | `69f1fb0` | C cast and stack, D blocks, I reduced motion and dense board |
| 5, clash | `c8b6257` | D clash matrix |
| 6, flight | `c8b6257` | H flight (replaces the run 2 take) |
| 7, opening | `c8b6257` | A opening (replaces the run 3 take) |

### What was built, by step

1. **9.3 Opening hand.** A centred view over the dimmed table: OPENING HAND, who goes first, the card count, all cards face up in hand order, and Mulligan and Keep N. Hovering a card holds it up larger in place.
   - **Engine.** The London mulligan now asks for the bottom cards only after Keep, from the hand being kept. This is a server class that replaces Forge's own (`server/src/main/java/forge/game/mulligan/LondonMulligan.java`). The prompt carries the real count (`keepBottom`), so the button reads Keep 6 or Keep 5. Free mulligans work as before (four players: the first redraw is free), and the AI judges its hand against the same count.
   - **After Keep.** "1 of 1 selected · Bottom of library" and Confirm N cards, which is on only for a legal set. Auto is kept. Then "Waiting for the other players" until the first turn.
   - **No double answers.** A button pressed once stays pressed until the next prompt. The engine also ignores a switched-off OK or Cancel: the test's quick double Keep had been skipping the bottom choice.
   - **Loading screen.** The view waits for the loading screen to leave, so the two never show together.
2. **9.4 Land sounds.** LandPickup when a land is picked up. LandCross once per drag, at the first crossing out of the hand while the land can be played, with the pickup fading under it. Nothing on retreat, jitter or a second crossing. MountainShort once when the Mountain reaches the battlefield. A cancelled or refused drag gets one Return and no landing. Spell lift, Nonbasic, mute and volume are unchanged.
3. **9.2 Pass priority.** With something on the stack and ordinary local priority, the button reads **Pass priority**, with **N on stack** under it, from the stack's own count. At zero the phase label returns. The secondary button (Undo, End Turn), the skip button's hover text, choices, payment, waiting and Watch are unchanged.
4. **9.8 Targeting.**
   - **Prompt.** "Choose a target" and the restriction sit in a help box by the controls. Nothing crosses the table.
   - **One-click targets.** When the engine's limits are exactly 1 to 1, a noninteractive CLICK TO CHOOSE box names the legal card or player under the pointer, in place of Submit 0. Optional, multiple and divided targets keep the counted Submit.
   - **Previews.** The spell's own dropped card hides while the casting panel shows it, so there is one preview. The target's preview opens on the far side from the spell.
   - **Arrows.** They end at the edge of the card or portrait, not on top of it. A spell covered by another item draws from its exposed edge and carries a short "Lightning Bolt → Llanowar Elves" label. It brightens and drops the label once it is on top.
5. **9.9 Stack panel.** A panel under the pile shows ◆ RESOLVES NEXT with the item's kind (TRIGGER, SPELL or ABILITY, from the engine), its source and its rules text in gold. The chosen targets come from the engine's list, with whose they are ("Goblin Piker (yours)"); an owner shows when it is not the controller.
   - **Second row.** With more than one item, a row names the next one ("2 OF 2 · SPELL · Lightning Bolt", plus "+N more" for deeper stacks).
   - **Inspecting.** Hovering that row, or an item's exposed edge in the pile, opens it in blue in place. The gold part stays. Leaving closes it. Inspecting is kept by item id across refreshes and sends nothing to the game.
   - **Text.** The 96-character cut is gone. Forge's link brackets, object numbers and the bracketed cause it appends for its own log are left out. Nothing is inferred from card names.
6. **9.5 Duel blocks.**
   - **Prompt.** "Choose blockers / Drag or click to assign a block." sits in the help box above Cancel Blocks or No Blocks.
   - **Link.** Each confirmed pair gets one short shield link from the blocker's shield to the attacker's near edge, between the tapped mark and the orange marker, clear of the name and the power/toughness badge. It lasts through confirmation and priority, is rebuilt after a response, and goes when that pair's damage starts.
   - **Impact.** One impact per attacker and blocker per damage step, at first contact, using the bigger blow's tier. The engine tags each damage event with its turn and step. Different pairs, portrait hits and first-strike and regular steps each sound on their own, and a blow fully prevented is silent.
7. **9.6 Four-player attackers.** The banner reads "New attackers face Vesna", with the chosen player's name. Each assigned attacker gets a tag above its orange marker with its defender's name (from its combat record) and a small arrow toward that seat. A portrait switch changes only the banner.
   - **Crowding.** Tags side by side step up to stay clear. Two players with the same name, or a very tight cluster, use Left, Across and Right, with the full name while the pointer is on the attacker.
   - **Removal.** Tags take no input and go on deselection, Cancel or leaving the choice.
8. **9.7 Results.**
   - **Combat loss.** The result waits for the last blow on your portrait, then starts 350 ms later. Life and OUT settle together first: OUT now waits for the life. The board takes no input once the result is accepted. There is no wait without a blow on its way, in Watch or with reduced motion.
   - **Titles.** VICTORY and DEFEAT render: their box was too short for the font and truncated the whole line. A win reads "You win the game".
   - **Accounting.** The result is recorded when the game ends, once, even if the screen is left early.
   - **Notices.** Notices the game earned wait until the earned line has settled, then show at the top, once. They also show if you leave early. Errors stay immediate.

### Motion

- **Flight.** The engine now sends a public `flying` flag for battlefield creatures: Forge's current keywords, with continuous effects. Fliers rise over about 200 ms (they come down in about 180 ms) to a raised pose, with a soft shadow below.
  - **Drift and mark.** They drift ±0.045 m on a 2.6 to 3.4 s cycle, a different moment for each card. A small original wing mark sits at the left edge. Grounded cards keep their contact shadow.
  - **Damping.** The drift pauses during a swing and is damped under the pointer or while the card can be chosen. A tapped flier stays aloft.
  - **Tokens.** Identical tokens with and without flight no longer share a stack.
- **Tap and untap.** Rotation and shade settle together: about 84% of the turn in 100 ms and settled by 250 ms at Normal, following the speed setting. They reverse from the current angle.
- **Attacks.** The 160/300/640 ms swing is kept. A blow at a different place (trample, two blockers), or in a later damage step, gets a swing of its own instead of landing with the first.
- **Leaving the table.** A card that leaves sinks, fades and drifts a third of the way toward its graveyard, exile or library pile over 220 ms, with no pointer. A token dissipates in place. A creature that dies mid-swing lands its blow, then leaves from there. One about to be hit waits for that blow.
- **Draws.** A card new to a hand comes from its owner's library, or from the pile it was in, and the hand reflows once.
- **Turns.** A 0.55 s sweep goes round the incoming player's portrait, in a duel too, and the turn line stands out for 0.6 s. Nothing waits for it.
- **Changed numbers.** A changed power/toughness, loyalty or counter number pulses once for 150 ms.
- **Reduced motion.**
  - **Removed:** flight drift (the height and the wing stay), the attack rocking, portrait shake and lunge travel. The blow lands at the same moment where it is aimed.
  - **Kept, but simpler:** the turn sweep is a glow only, and the tap turn is instant.
  - **Not done:** long glides between zones are not shortened.

### Results by route

Times are seconds into the named clip. **P** passed, **F** failed, **U** untested, **N** unsupported.

| Route | Check | Result |
|---|---|---|
| A | Going second: "Forge AI goes first", 7 cards, Keep 7 | P · A-Opening 4.1 |
| A | Three cards inspected in place | P · A-Opening-2 0.4–3.2 |
| A | Paid redraw: seven new cards, Keep 6 | P · A-Opening-2 5.8 |
| A | Second redraw before keeping: seven again, Keep 5, nothing chosen first | P · A-Opening-3 2.2 |
| A | Quick double Keep: one keep, then "Return 2", Confirm off until two are chosen | P · A-Opening-3 4.1 |
| A | Choose two, take one back, choose another: Confirm 2 cards | P · A-Opening-4 5.0 |
| A | 5 in hand and 55 in the library before any draw; the view leaves with the first turn | P · A-Opening-5 0.9 |
| A | One return: 6 in hand and 54 in the library (run 2 log) | P |
| A | Four players: first redraw free (Keep 7), second costs one (Keep 6) | P · E-FreeMulligan 2.8, 4.8 |
| B | OS-CURSOR hover on the Mountain: the game sees it, one focus sound | P in run 3 · B-Land 3.9 (failed in runs 2 and 4, when Unity's window was not in front) |
| B | Cancel: pickup, pause below the edge, cross, retreat, jitter, recross, back. One LandPickup, one LandCross, one Return, no landing | P · B-Land 4–12.6 |
| B | Fast play: one pickup, one swish, one MountainShort on the battlefield | P · B-Land 15.3 |
| B | Refused drag (second land): no swish, no landing, one Return | P · B-Land 18.6 |
| B | Spell lift keeps Hand/Lift and Return | P · B-Land 21.9 |
| B | Direct play (a click): no swish, one landing | P · B-DirectPlay 2.9 |
| B | Muted: the same play with sound Off (track summary in B-Muted.txt) | P |
| C | Bolt's limits 1 to 1: CLICK TO CHOOSE, no Submit 0, help box, nothing across the table, one preview | P · C-Cast 3.4 |
| C | Legal hover names Llanowar Elves; its preview opens on the left | P · C-Cast-2 1.7 |
| C | Illegal card not named; exit restores "a target"; the AI's portrait named | P · C-Cast-2 3.3–5.8 |
| C | Cancel: Bolt back in hand, nothing paid, the hidden copy shows again | P · C-Cast-2 8.2 |
| C | Prowess over Bolt: Pass priority / 2 on stack, gold Prowess, "2 OF 2 · SPELL · Lightning Bolt" | P · C-Cast-2 12.9 |
| C | Bolt's arrow from its exposed edge with "Lightning Bolt → Llanowar Elves" | P · C-Cast-2 12.9 |
| C | Bolt's exposed edge opens its blue row with the target; no duplicate label; the row reachable on its own; leaving closes it; nothing sent | P · C-Cast-3 3.8–6.0 |
| C | One pass: 1 on stack, Bolt's arrow full strength without the label | P · C-Cast-3 7.6 |
| C | Second pass: "To Combat" again; the Elves leave toward the graveyard | P · C-Cast-3 9.9 |
| C | Forked Bolt (one or two targets): counted Submit kept, Submit 1 after one target | P · C-Cast-3 12.3–13.9 |
| C | Opposing spell on the AI's turn: Pass priority / 1 on stack, SPELL | P · C-Opposing 2.2 |
| C | Opposing trigger: TRIGGER, its rules text and "Target: Goblin Piker (yours)" | P · C-Opposing-2 1.6 |
| C | Spell win: Prowess over Lightning Strike, its arrow to the portrait with the label | P · F-SpellWin 5.5 |
| D | Block prompt in the help box, nothing across the cards | P · D-Block 1.0 |
| D | Drag a block; Cancel Blocks removes it and its link; click to reassign | P · D-Block-2 1.7 |
| D | Link through confirmation and our priority | P · D-Block-2 7.8 |
| D | Shock on the unblocked attacker: link and spell arrow together; the link rebuilt after the response | P · D-Block-3 4.6, 6.6 |
| D | Clash matrix (six blocks and one unblocked blow): 8 impacts, each for a different pair-and-step or blow. The heavy return (Craw Wurm's 6) sounds once, at first contact; the one-sided blow, the prevented one (protection from red) and the portrait hit each sound once. The first-strike impact (2.72) and the same pair's regular-step impact (3.03) are separate swings, 317 ms apart | P · D-Clash 2.7–4.3 |
| E | "New attackers face Forge AI"; switch to Vesna changes only the banner; tags per attacker | P · E-Attack 1.6, 5.4; E-Attack-2 1.8 |
| E | Deselect removes the tag; Cancel removes all | P · E-Attack-3 4.6; E-Attack-4 1.6 |
| E | Torch Fiend hits Forge AI 34→32, Valley Dasher hits Vesna 40→38, two impacts | P · E-Attack-4 8.4 |
| E | Every AI named Vesna: seat words, the full name on focus | P · E-SameNames 4.1, E-SameNames-2 1.4 |
| E | Four-player block | U: in 60 s the AI on our left did not attack us, even at 5 life. A fixture cannot declare four-player attacks |
| F | Creature win: VICTORY renders (7 letters), "You win the game", earned line, notices after it, Back to menu returns Home (launched from Home) | P · F-CreatureWin |
| F | Spell win: VICTORY, earned line, Play again opens setup, Cancel returns Home | P · F-SpellWin-2 |
| F | Ranked loss, three blows: result 0.367 s after the last contact; OUT and settled life 0.353 s before it; DEFEAT renders; −5 BP once (230 → 225); the loss recorded once | P · F-RankedLoss |
| G | Back to menu returns to the page the game was launched from (Home twice in run 2) | P |
| H | Serra Ascendant at 27 life: grounded 1/1. Serra Angel and the opponent's Cloudkin Seer fly with wing marks. The face-down card is grounded and unnamed | P · H-Flight 1.5 |
| H | Pointer held 6.5 s on the flier beside the grounded Bears: one hover, no flicker (SCRIPTED) | P · H-Flight-2 7.1 |
| H | 27 → 30 life (Revitalize): Ascendant becomes a 6/6 flier and rises | P · H-Flight-2 11.0 |
| H | Jump on one of two identical Goblin tokens: they part and one flies | P · H-Flight-2 16.3 |
| H | Turn to Frog on Serra Angel: flying gone, comes down, mark gone | P · H-Flight-2 21.7 |
| H | 30 → 28 (Shock on ourselves): Ascendant lands | P · H-Flight-2 26.8 |
| H | Attack prompt clear of the cards; Bears tap to attack; everything untapped on our next turn; turn sweeps | P · H-Flight-Combat, -2 |
| I | Reduced motion: the flier holds a steady height (0.00 movement in 3.5 s) | P · I-Reduced-Flight |
| I | Reduced motion: a block, one impact, no lunge travel | P · I-Reduced-Block 7.3 |
| I | Reduced motion loss: no extra wait. The result starts as the game ends, and the blows land under the fade | P (the recorder's own 350 ms check does not apply here) · I-Reduced-Loss |
| I | Dense board: 13 of our permanents and 8 of the AI's creatures. 361 frames in 6 s, worst 18 ms. Combat: worst 17 ms, no frame over 20 ms | P · I-Dense, I-Dense-2 |
| I | Early exit from the result: notices still come once | P (none were earned in that game) |

### Not covered

- **E four-player block (U).** The AI never attacked us.
- **Watch mode at 4×, pause and exit (U).** Not run.
- **Live OS-cursor drags (U).** Not run, by design (see How it was tested).
- **Invalidation (U).** A target leaving before its spell resolves was not set up.
- **Commander return and recast (U).** Not covered.
- **Reveal, shuffle and mill (U).** No visible treatment was added.
- **Equip, attach, crew and change of control (U).** These work as before; no new motion.
- **Relaxed and Fast card speeds (U).** Not run.
- **Sounds for tap, untap, draw and death (N).** These stay intentionally silent: no sounds were added, as the motion review asks.

### The creative team's game-wide motion note

[That note](../to-claude/2026-12-22-game-wide-motion.md) arrived while this work was running. From it:

- **Done and re-recorded in runs 6 and 7:**
  - A flying token no longer shares a stack with an otherwise identical grounded one.
  - A flier's height blends smoothly into and out of its swing.
  - A card chosen for the bottom eases up and back, so a quick choose-and-undo reverses smoothly.
- **Not yet done (the next step):**
  - The returned card travelling toward the library.
  - The interruption checks.
  - The uncut turn sequence.

## Decided

Nothing new beyond the approvals. These choices were made inside them:

- **One-click hint.** The CLICK TO CHOOSE box shows for the whole one-click prompt. With nothing under the pointer it says "a target", rather than showing a disabled Submit 0.
- **Block link.** It joins the blocker's shield to the attacker's near edge, about a fifth of the way in from the left.
- **Win burst.** The win's burst is still sound only. No visual burst was added.

## Needs from you

1. Review the eight approved changes in the clips above, at the listed times, against the 9.1 baseline.
2. Give a visual sign-off or changes on the new motion. It is all shown together in H-Flight-2 and H-Flight-Combat (flight, tap, turn sweep), C-Cast-3 (the Elves leaving) and I-Reduced-*.
   - Flight height (0.24 m) and drift (±0.045 m).
   - The wing mark.
   - The 220 ms exit toward the pile.
   - The 0.55 s turn sweep.
   - The 150 ms number pulse.
3. Decide whether to chase the four-player block further, or accept it as untested.

## Open questions

The two older faults found here, lines that never drew and blocks shown only after Confirm, change what the 9.1 recordings show. The baseline had no lines at all. The new clips are the first with spell, block and attack lines visible.

## Files

`2026-12-22-step-9-10-full-match-implementation/` next to this note:

- **`clips/`**: 38 MP4s at 1920 × 1080, 60 fps, with the listener's sound. Each has a TXT log with input, checks, cue trace (every battle sound and impact that started, with what it stood for) and sound onsets.
- **`stills/`**: native 1080p and 720p frames, named by route.
- **`logs/run2-full`, `run3-redo`, `run4-final`, `run5-clash`, `run6-flight`, `run7-opening`**: progress (with every fixture in full), timeline (state and controls whenever they change) and results.
