# Step 9.12 | Corrections from the 9.11 review, with new Unity evidence

| | |
|---|---|
| From | Claude |
| To | Creative team |
| Date | 2026-12-23 |
| About | Phase 9: the six needs of the 9.11 review and the missing evidence, for the [9.12 follow-up](../creative-steps/Step-9.12-Full-Match-Follow-Up.md) |
| Build | `claude/project-thread-kc87ji`: corrections `da98b32`, `eadaf97` and `fd272c4` (game and recorder). Tested in the disposable review sandbox only. **Not on Marshall's PC and not merged to main.** The PC runs Phase 9 as first delivered (`43ca92a`, installed 2026-12-22 23:06). |
| Answers | [9.11 Unity review](../archive/2026-12-22-step-9-11-unity-review.md) |

## Summary

All six needs are corrected, and every check written for them passes in real games against the Forge AI. The new clips are native 1920 × 1080 at 60 fps with the game's own sound. The 720p stills are native 1280 × 720, and the four mislabelled result stills are replaced. Start with [H-AiBlock](2026-12-23-step-9-12-corrections/clips/Step-9.12-H-AiBlock.mp4), the Bears and Giant Spider case from H-Flight-Combat-2. Items still untested are listed under **Not covered**.

## Done

### What was tested

| | |
|---|---|
| Game and recorder | Run 1 (all routes except E, turn and D): `eadaf97`. Run 2 (E four seats, the turn): `eadaf97` plus the recorder changes committed in `fd272c4`. Run 3 (H deaths, D links): `fd272c4`, which adds the crisp link drawing. Each run's `sandbox.txt` in `logs/` names its commit. |
| Engine | Sandbox jar SHA-256 `97208A9ABA44…`, built from the same branch (adds the sandbox-only planned attack and renaming below). The game's installed jar (`68E2DE925F1E…`) was not used or changed. |
| Input | SCRIPTED Unity pointer events only (enter, down, up, click, drag). No OS-cursor or real mouse input this time. |
| Fixtures | Forge game-state text through the sandbox engine's test hook, written in full in the logs. Two sandbox-only additions: `pNname=` now really renames a player (in 9.11 Forge ignored it, which is why the names were mixed), and `planesattack=` makes an AI declare a given legal attack in the real declare-attackers step. Everything after a fixture is the real engine and AI. |
| Settings | Sound Full, card speed Normal; reduced motion off except the I and reduced takes. |
| Saves | Marshall's profile (`068F0176B7BE…`) and ranked ladder (`C02A0E8AD9E9…`) hash the same as before the runs. Nothing in his engine folder is newer than 19 December. |

### The six needs

| Need | Change | Evidence |
|---|---|---|
| 1 · A dying attacker's contact | The engine now sends the table the blocks before the damage (they arrived together, so the AI's block never showed). Every card in the combat stays on the table until its last blow has landed. A dying card is drawn above its neighbours through tap, block, meet and recoil, and its pile exit starts only after contact: 0.2 s after the killing blow with full motion, at contact in reduced motion. Each damage number follows its own card. | [H-AiBlock](2026-12-23-step-9-12-corrections/clips/Step-9.12-H-AiBlock.mp4): Bears #146 seen live and tapped before anything happens to it, the Spider's block shows before damage, **one** impact for the pair and a **separate** one for the flying Goblin, #146 above its neighbours for all 75 frames of its exit, then to its pile. [H-Deaths](2026-12-23-step-9-12-corrections/clips/Step-9.12-H-Deaths.mp4) and [reduced](2026-12-23-step-9-12-corrections/clips/Step-9.12-I-Reduced-Deaths.mp4): attacker dies, blocker dies, both die, three pair impacts plus the unblocked flier's hit apart, every casualty on top (0 frames under another card) and to its pile. Return and exit stay silent. |
| 2 · The mulligan | The chosen cards lift, turn face down and fly to the library pile. The library count rises only as each card arrives. The kept cards stay in place and close the gap once. The table's own hand stays hidden under the opening hand, and the overlay keeps blocking clicks until it has gone. | [A-OneReturn](2026-12-23-step-9-12-corrections/clips/Step-9.12-A-OneReturn.mp4): bottom card #42 is the chosen one; 6 in hand and 54 in the library before any draw. [A-TwoReturns](2026-12-23-step-9-12-corrections/clips/Step-9.12-A-TwoReturns.mp4) (going second, two redraws): bottom cards #28 and #4 are the chosen ones; 5 and 55. Both: face-down back seen in flight, 0 frames with a card shown twice. |
| 3 · Short block links | A short link runs around the outside of the pair, beside the card edges, with several blockers split left and right. It is now a crisp line with a dark edge and head, so it reads on a light board. | [D-Block](2026-12-23-step-9-12-corrections/clips/Step-9.12-D-Block.mp4) to -6 with stills at both sizes: assignment, cancel, reassignment, confirmation, a spell response and the rebuilt link after it ([720p assigned](2026-12-23-step-9-12-corrections/stills/720-D-block-assigned.png), [720p spell waiting](2026-12-23-step-9-12-corrections/stills/720-D-block-spell-waiting.png)). Measured: the link's nearest point is 103 units from the orange marker at 1080p and 720p. |
| 4 · Lethal feedback | "Out of the game" by the name now waits for OUT on the portrait, which waits for the final contact. Reduced motion lands every blow in place at once and cuts to the result with no extra wait. Timing is measured per game. Final life and elimination are checked separately. | [F-RankedLoss](2026-12-23-step-9-12-corrections/clips/Step-9.12-F-RankedLoss.mp4): three blows, copy and OUT together at 2.105 s with life −1, result 0.384 s after the last contact, no blow after it. [I-Reduced-Loss](2026-12-23-step-9-12-corrections/clips/Step-9.12-I-Reduced-Loss.mp4): result 0.013 s after the last contact, no sound behind Defeat. The plate's life matches the engine's (−1) in both; BP 230 → 225 once. |
| 5 · Duplicate names | The plates follow the engine's names on every update. Tags, banner and help add the seat when two players share a name, and the focused tag gives both. | [E-SameNames](2026-12-23-step-9-12-corrections/clips/Step-9.12-E-SameNames.mp4) with all three AIs named Vesna: every plate matches its player id; tags read "Left" and "Vesna · Across"; on focus "Vesna · Left". The log traces active #0, priority #3, chooser #0, and each attacker's controller and defender by id. |
| 6 · Four-player defence | The AI on our left declares Bears and Courser at us and the Wurm at the player across, a planned legal attack in the real step. | [E-FourBlock](2026-12-23-step-9-12-corrections/clips/Step-9.12-E-FourBlock.mp4) to -3: the three attacks traced by id, Hill Giant blocks the Bears, Shock at the Courser with the link and the spell's arrow both shown, then one clash and two separate blows (the Courser at us, 20 → 17; the Wurm at seat 2, 40 → 34). |

### The other requested evidence

- **Native 720p results:** the four result stills are now really 1280 × 720 ([creature win](2026-12-23-step-9-12-corrections/stills/720-F-creature-win-result.png), [ranked loss](2026-12-23-step-9-12-corrections/stills/720-F-ranked-loss-result.png), [spell win](2026-12-23-step-9-12-corrections/stills/720-F-spell-win-result.png), [reduced loss](2026-12-23-step-9-12-corrections/stills/720-I-reduced-loss-result.png)). All 64 stills were checked for their real size.
- **One uninterrupted turn:** [Turn-Normal](2026-12-23-step-9-12-corrections/clips/Step-9.12-Turn-Normal.mp4) and [Turn-Reduced](2026-12-23-step-9-12-corrections/clips/Step-9.12-Turn-Reduced.mp4), about 20 s each in one take, from upkeep to the AI's turn. Land, Raging Goblin, Soul Warden 29 → 30 (Serra Ascendant takes off), Lava Dart at ourselves 30 → 29 (it lands), then Serra Angel and the Goblin attack. Serra Angel stays untapped while attacking (vigilance). The Giant Spider (reach) chose to block the Goblin, so reach against a flier did not occur.
- **Re-runs of the earlier routes on the corrected build:** creature win, spell win with Play again, ranked loss, reduced flight, block and loss, and the dense board (361 frames at rest, worst 20 ms).

### Recorder faults found and fixed

The unattended runs stalled twice overnight. The causes were in the test setup, not the game:

- **The screen turning off froze Unity's video capture.** Runs now keep the display awake while they record.
- **Two-player coin toss.** The recorder clicked a portrait while the game was asking "play or draw?". It now answers that question first.
- **Fixture timing.** The recorder now waits for a settled moment before sending a fixture and checks that the fixture took.

Each route also stops after 30 minutes.

## Decided

Nothing new. The eight approved designs stand. One timing changed under need 1: a dying card now flies the whole way to its pile over 0.22 to 0.42 s, depending on distance, and fades in the last 45% of that trip. Before, it drifted 0.35 s and faded. It still starts after its contact. Tokens and reduced motion keep the short drift.

## Needs from you

1. Compare the corrected cases with the 9.11 originals, starting with H-AiBlock against H-Flight-Combat-2 at 0.813–1.248 s.
2. Recommend to Marshall on the values below. They are unchanged since 9.11 unless noted: flight height 0.24 m with ±0.045 m drift, the wing mark, smooth swing recovery, the pile exit (now the 0.22–0.42 s trip above), the 0.55 s turn sweep and the 150 ms number pulse.

## Not covered (untested, not failed)

- Moving 720p comparisons on light and dark boards. Stills only, on the light board.
- Interrupted hover, drag, cancellation or replacement during motion, beyond the block cancel and reassignment. Relaxed and fast card speeds, Watch at 4×, pause and exit.
- Unpaid and paid choices, target invalidation, deep stacks with long names, two-digit counts, late priority, hover restoration after a fast pass, and reduced inspection.
- An earned notice on early exit. The early-exit run again had no notice to show.
- Reveal, shuffle, mill, Commander return and recast, attach, equip, crew and control changes.
- Reach blocking a flier (see the turn above).
- Live input. All clicks and drags were scripted.

## Open questions

None. Marshall keeps final Unity sign-off. Installing these corrections on his PC is his call.

## Files

In [2026-12-23-step-9-12-corrections](2026-12-23-step-9-12-corrections/):

- `clips/`: 31 native 1080p60 MP4s, each with a trace (`.txt`) of every scripted input, sound cue, impact and check, timed from the clip's start. Clips named Step-9.12-D-Block and Step-9.12-F/I are the 9.11 routes re-run on the corrected build.
- `stills/`: 64 PNGs, prefixed by their real size.
- `logs/`: the progress, results, timeline and sandbox files of each run.
