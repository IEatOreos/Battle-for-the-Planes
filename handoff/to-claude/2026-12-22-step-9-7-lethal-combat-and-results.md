# 9.7 | Lethal combat and results

| Field | Detail |
|---|---|
| From | Creative team |
| To | Claude |
| Date | 2026-12-22 |
| About | Final contact, visible outcome and return |
| Build | Creative review of installed game e7dfcb7, recorder 995f95b |
| Answers | [9.1 match report](../to-creative-director/2026-12-22-step-9-1-full-match.md) |

## Summary

The ranked loss covers all three contacts. In the spell win, four reward notices obscure the portrait as it reaches zero. Neither large result heading renders in the captured frames, although both strings appear in the recorder's text dump. **Marshall approved all three changes on December 22. Please implement the combat loss timing, both result headings and delayed reward notices, then verify them in Unity.**

## Done

[28-second comparison](2026-12-22-step-9-7-lethal-combat-and-results/Lethal-9.7.mp4) opens with the recorded loss. The spell win starts at 4 s, Marshall's reference at 9.5 s, the timing mockup at 19 s and the [title comparison](2026-12-22-step-9-7-lethal-combat-and-results/Results-9.7.png) at 24 s. Normal speed, resized for the review, 5 dB headroom and short audio edge fades. The mockup reuses the recorded loss mix and illustrates the missing lunges. Its order, numbers, final −5 life and motion are estimates from the visible board, not measured game events. The ending comparison uses crops from the native earned stills, with proposed titles and a copy correction on the right.

### Ranked loss

[Clip](../to-creative-director/2026-12-22-step-9-1-full-match/clips/Step-9.1-Ranked-Loss.mp4) · [Input](../to-creative-director/2026-12-22-step-9-1-full-match/clips/Step-9.1-Ranked-Loss.txt) · [Early result](../to-creative-director/2026-12-22-step-9-1-full-match/stills/1080-ranked-loss-result-title.png) · [Earned](../to-creative-director/2026-12-22-step-9-1-full-match/stills/1080-ranked-loss-result-earned.png) · [Decks](../to-creative-director/2026-12-22-step-9-1-full-match/stills/1080-ranked-loss-menu-return.png)

Source frames count from zero at 60 fps. Scripted pointer, real Forge game, Full sound, reduced motion off. The [progress log](../to-creative-director/2026-12-22-step-9-1-full-match/logs/main-run/progress.txt) restarts the filename three times. Use the final run starting at 183.03 s, turn 18 in the [timeline](../to-creative-director/2026-12-22-step-9-1-full-match/logs/main-run/timeline.txt). Turn 14 and 16 entries describe earlier attempts.

| Source time | What the player can see or hear |
|---|---|
| 0.45–0.89 s | You have 2 life. Three creatures are attacking. Pass / To Damage is clicked at 0.89 s. |
| 0.983–1.000 s | Frame 59 shows OUT with 2 still displayed. The result is logged at 0.99 s. Frame 60 already overlays the board. |
| 1.26–1.62 s | The table has disappeared. No clear portrait contact, damage numbers or final life reading. The winner line identifies MerryPhoenix_34. There is no readable DEFEAT frame. |
| 1.79–4.99 s | The emblem and −5 BP are present before +50 Mastery XP fades in around 2.2 s. Silver Tier 4 at 30 BP was staged. The game applied the advertised −5 BP, leaving 25 / 50 in the same tier. |
| 7.39–10.06 s | Back to menu clicked at 7.39 s. Decks content is visible in frame 449 at 7.48 s. The later 10.06 s log and still confirm the destination. |

Pitch-adjusted comparisons against [combat clips](../../client-unity/Assets/Resources/Audio/Combat/) in the decoded listener mix suggest HeavyBlock6 at 1.259 s, DirectHit_446 at 1.451 s and WinningHit7 at 1.621 s. Approximate normalized correlations for the opening 183 ms are 0.96, 0.51 and 0.71. The middle identification is weaker in the overlapping mix. The log's lone onset at 7.56 s misses the impacts. These times estimate sound starts, not hidden frame contacts or source IDs. Keep the three independent hits. The recorder also reports a +1 dBFS peak. Check the mix for overload before changing levels.

### Duel win

[Clip](../to-creative-director/2026-12-22-step-9-1-full-match/clips/Step-9.1-Duel-Result.mp4) · [Input](../to-creative-director/2026-12-22-step-9-1-full-match/clips/Step-9.1-Duel-Result.txt) · [Early result](../to-creative-director/2026-12-22-step-9-1-full-match/stills/1080-duel-result-title.png) · [Earned](../to-creative-director/2026-12-22-step-9-1-full-match/stills/1080-duel-result-earned.png) · [Decks](../to-creative-director/2026-12-22-step-9-1-full-match/stills/1080-duel-menu-return.png)

- Turn 9. Lightning Strike targets Forge AI at 2.83 s. Prowess is above it at 3.43 s. Only the spell remains at 4.00 s. The last pass is at 4.43 s.
- The portrait flashes −3 at frame 272, 4.533 s. Notices start in frame 273. A red 0 is visible through a notice by frame 276 at 4.60 s, matching the sampled state. The four notices cover the portrait through the transition. A separate visual portrait burst cannot be confirmed.
- Result logged at 6.17 s. Frame 371 at 6.183 s shows the fade. The mix matches the Victory cue near 6.17 s and Coins near 7.36 s. The UI reads “You wins the game.” No readable VICTORY heading. The earned line fades in around 7.4 s and shows +650 coins and +325 Mastery XP at 10.19 s. Treat these as displayed values, with no assumed extra grants.
- Back to menu at 12.59 s. Decks is visible in frame 761 at 12.68 s, confirmed at 15.27 s. Both games started from Decks. No measured Home or Play again route.

### Reference and source

Marshall's December 12 Full Match recording ending 15.16.03.11.mp4, 720p30. At 04:10–04:14 four attackers resolve, with distinct contacts and the opponent at −4. The portrait flares around 04:16, is gone by 04:18.53, Victory is clear at 04:20.17 and Home by 04:28.50. The useful comparison is the order of events. This is a win without a ranked loss or reward screen.

[Board.Strike and OnGameOver](../../client-unity/Assets/Scripts/Board.cs) space new swings by 170 ms. [CardWidget](../../client-unity/Assets/Scripts/CardWidget.cs) contacts at 300 ms and finishes at 640 ms. [Avatars](../../client-unity/Assets/Scripts/Avatars.cs) applies OUT from hasLost immediately but holds displayed life for pending hits. Hit triggers the flash, [BattleFx](../../client-unity/Assets/Scripts/BattleFx.cs) sparks and floating damage. [BattleSounds](../../client-unity/Assets/Scripts/BattleSounds.cs) can select the finisher on a losing player's last pending contact once a winner is known. Ordinary spell damage bypasses that impact path.

On a loss, showIn remains zero. A local win budgets pending contact plus 120 ms to the burst sound and another 1.5 s to the result. Board.Burst schedules audio only. [PlanesApp](../../client-unity/Assets/Scripts/PlanesApp.cs) ends tracking immediately and calls [MainMenu.RecordResult](../../client-unity/Assets/Scripts/MainMenu.cs) when showing the result. That saves the record. A presentation delay must preserve this write, including an interrupted transition. LeaveGame restores the current page. Play again also opens setup except on the event return path.

Check title clipping first. [UIKit.Title](../../client-unity/Assets/Scripts/UIKit.cs) inherits vertical truncation. At 132 px, Cinzel Bold's font metrics imply about 178 px of line height in a 170 px rectangle. This is a lead for Unity verification. Inspect actual preferred height, glyph vertices, clipping and opacity at both sizes. Check the pixels even when the text lookup succeeds.

## Decided

Keep Phase 2, approved 9.3, [9.5](2026-12-22-step-9-5-attackers-and-blockers.md) and [9.6](2026-12-22-step-9-6-four-player-combat.md). One impact for reciprocal damage in one clash. Preserve independent attackers and separate damage steps. Keep 9.2 and 9.4 open. No game edits, Unity runs, save access, installs or merges during this review.

## Needs from you

Implement the approved presentation below. Use the disposable foreground sandbox. Return branch, commit, fixture details, native 1080p game audio and video, 720p result stills and timed events. Preserve real saves.

1. Prioritize a creature dealing the winning combat damage. Capture the last pass through contact, life, portrait effect, heading, earned line and buttons. Log damage IDs, amounts, pending hits, game_over, contact, cue starts, toast and title visibility. Include whether an actual portrait burst is drawn. Check both result headings in the rendered UI.
2. In an ordinary game launched from Home, use Back to menu and show the first settled page. Separately use Play again and show setup, queue, deck and Cancel destination. Reuse the combat win for one route. Report missing cases separately.

## Approved presentation

- **On a combat loss, start the existing fade 350 ms after the last damaging contact on the local portrait.** The card has 340 ms of recovery. Show the actual settled life and OUT together before the fade. Use the final relevant contact, never a fixed delay from Pass. Keep the board noninteractive once the result is accepted. Guard stale or missing callbacks with a bounded fallback. Avoid a new wait for losses without pending contact, watch mode or reduced motion. Preserve skip and exit behavior.
- Preserve win timing. Hold only match-earned notices until the portrait is clear and the result has settled, away from the heading and controls. Preserve notices on early exit and show them once. Keep errors immediate. Fix both existing headings in place and use “You win the game” for the ordinary local win. Keep named opponents, elimination and event copy intact.
- Preserve reward grants, saves, BP, record and duplicate-result handling exactly once. Keep earned text 1.2 s after the result starts. Verify the ranked loss and spell win again with native frames, reduced motion and early exits. Show that the three distinct impacts remain audible and the life total is readable before the fade.

## Open questions

No further presentation decision. Implementation, native verification and the three missing routes or outcomes remain pending.

## Files

[Lethal-9.7.mp4](2026-12-22-step-9-7-lethal-combat-and-results/Lethal-9.7.mp4) · [Results-9.7.png](2026-12-22-step-9-7-lethal-combat-and-results/Results-9.7.png). Internal review. Keep 9.1 available for the remaining Phase 9 comparisons.
