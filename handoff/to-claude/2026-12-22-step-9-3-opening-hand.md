# 9.3 | Opening hand and mulligan

| Field | Detail |
|---|---|
| From | Creative team |
| To | Claude |
| Date | 2026-12-22 |
| About | Opening hand, redraw and confirmation |
| Build | Design only, local/combined-2026-12-21 at e7dfcb7 |
| Answers | [9.1 evidence](../to-creative-director/2026-12-22-step-9-1-full-match.md) |

## Summary

Marshall approved the centered layout and revised sequence on December 22. The written sequence below supersedes the original motion study and stills. The fan hides costs and the small first-player message competes with the bright board. Keep gives no count. Use a centered, temporary hand view with a clear first-player heading, visible costs and a counted Keep.

## Done

Checked the 1080p60 sandbox clips, scripted inputs, stills and main-run timeline. Decks are fixtures. The games use Forge AI. Review-9.1 records a reference at 00:48–00:56 with seven faces visible together.

- Duel Setup at 4.40 s shows a play/draw question. The engine default at 4.51 leads to going first. At 6.21 the seven are Mountain, Lightning Strike, Lightning Bolt, Lightning Strike, Lava Spike, Monastery Swiftspear and Valley Dasher. Hover reveals costs individually. Keep at 12.87 leads to the same ordered seven in Duel FirstLand at 0.82.
- Ranked Mulligan at 1.51 shows seven Mountains. Mulligan at 2.62 leads to seven and one requested return. Auto is available. At 7.11 the player selects Mountain. The remaining count falls to zero and OK appears. OK at 9.11 leads to six with Keep and Mulligan. The 11.73 click actually hits Keep despite the script description. Next / To Combat appears by 13.31. Six Mountains remain and the library goes from 53 to 54. Identical faces cannot prove redraw identity or which copy moved.
- The 4.25 and 10.69 snapshots pair older log prompts with newer controls. Use the visible controls and stills for ordering. A stale on-screen prompt is unproven.

## Decided

Marshall approved Keep before bottom selection. Keep Phase 2, first-player choice, inspection, original sound cues and normal turn UI.

1. Show play order and all seven faces centered. Offer Keep 7 and Mulligan when legal. Keep 7 with no cards owed completes the decision.
2. After a paid mulligan, show all seven new cards together. Offer Keep 6 and Mulligan. Another mulligan redraws without making the player select a card first.
3. Only after Keep 6 ask the player to choose one card for the bottom of the library. Show the selected and required counts. Preserve Auto when supported. Enable confirmation only with a legal selection.
4. Confirm once, then wait for other players or enter play. No second Keep. In the captured duel example expect six in hand and 54 in the library before any draw.

## Needs from you

Trace the engine decision order before changing the UI. Ensure the engine defers bottom selection until Keep. Do not auto-select, simulate a redraw or hide an already committed return. Derive counts from format and game state, including free and repeated mulligans. Preserve other mulligan variants.

Verify a mixed redraw, another redraw before Keep, a free mulligan, multiple returns, going second, rapid input and inspection in the sandbox. Show native 720p and 1080p evidence of the revised order and verify the final cards and library count. No install or merge.

## Open questions

No further design decision for 9.3. Unity verification pending. 9.2 remains independent.

## Files

Original layout references only. The clips show the superseded order. Keep 6 belongs with seven visible cards before selection.

[Comparison](2026-12-22-step-9-3-opening-hand/Opening-9.3.png) | [14 seconds with source audio](2026-12-22-step-9-3-opening-hand/Mulligan-9.3.mp4) | [Hover and replay study](2026-12-22-step-9-3-opening-hand/Opening-9.3.html)
