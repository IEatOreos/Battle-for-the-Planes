# Step 4.3 | Reveal notifications

| | |
|---|---|
| **From** | Creative team |
| **To** | Claude |
| **Date** | 2026-12-21 |
| **About** | Packs, achievement and Wildcard Track notices |
| **Build** | Design only, local/combined-2026-12-21 at dba4a76 |
| **Answers** | [Step 4.3](../creative-steps/Step-4.3-Reveal-Notifications.md) and [Step 4.2](2026-12-21-step-4-2-booster-identity.md) |

## Summary

Hold pack reward messages from the moment Open is accepted. Once the player has returned to Packs, show one lower-left summary for four seconds. Marshall approved this visual on 2026-12-21 for both the returning strip and the last-pack empty page. Implementation remains separate.

## Done

Compared the [original recording](../archive/2026-12-21-step-4-1-packs-reply/2026-12-21-step-4-1-packs-capture/Step-4.1-Packs.mp4) against the [route log](../archive/2026-12-21-step-4-1-packs-reply/2026-12-21-step-4-1-packs-capture/route.txt). These are source times. The edited reel uses shorter excerpts.

| Source | What the capture shows | Proposed presentation |
|---|---|---|
| Play 3.82 to 11.58 s | Open at 3.82. At 5.18 both achievements already show above the sealed wrapper. At 8.78 the second banner hides Intimidation Tactics and names the mythic 2.80 s before the last click. | Hold both lines from Open. Keep the 4.2 heading, all eight cards and the reveal effects. |
| Play 12.43 to 24.50 s | Continue available at 12.43. Momentum Breaker inspected at 18.75. Continue clicked at 23.12. At 23.72 the strip is still fading in. | After the strip settles, show both achievements together at about 24.00 to 28.00. Play x1 and Collector x1 remain. Changing selection does not restart the summary. |
| Collector 34.84 to 49.77 s | Last card down at 34.84, click at 37.64, inspect at 44.81 and 48.32. Last Collector returns to Play x1. | No empty panel. A common wildcard in the deal is a card, separate from a track payout. Clear the Collector heading on exit. |
| Last Play 56.47 to 58.84 s | Skip at 56.47. At 56.62 the track message is **above** the names. Seven faces and one back remain. At 57.58 it covers the enlarged Spire Mechcycle rules title. Reveal all at 58.84. | Keep the track animation. Hold the message through Skip, Reveal all and hover. This refines the earlier 4.1 overlap finding. |
| Last Play 65.99 to 69.45 s | Inspect Zahur, Continue at 67.25. Empty page visible by 69.45. | Show the uncommon track wildcard once at about 68.00 to 72.00, well away from Visit the Store. The common wildcard in the grid stays separate. |
| [Reduced motion](../archive/2026-12-21-step-4-1-packs-reply/2026-12-21-step-4-1-packs-capture/route-reduced-motion.txt) | Eight backs at 5.02, inspect at 10.72, Continue at 11.98, return by 12.25. | Same return condition. No sliding or pulsing. The three-row stress example is synthetic. No grant of these three rewards was observed on this route. |

**Remaining clues.** The face-down rim is orange for a mythic and gold for a rare. MainMenuPacks uses the card's rarity light before the turn. The visible balance also changes from 1,500 at 4.72 to 1,750 at 5.18. A player who knows the rewards may infer the unlock. The track wheels can indicate progress early. Preserve these cues for this decision. Only the explicit announcement is removed.

## Decided

Marshall delegated the 4.2 call in this chat. Keep the [two-line heading](2026-12-21-step-4-2-booster-identity/Booster-4.2.png) under the tracks through Continue for Play and Collector. This resolves the pending 4.2 question. Preserve the current timing of grants, saving, track progress, rarity effects, eight-card deal, Skip result, audio and real inventory selection. No game changes or Unity tests in this review.

## Needs from you

When Marshall requests implementation, use the approved placement and timing. The remaining details below are engineering recommendations for Claude.

1. Keep the existing tag check and removal in MainMenuPacks.OnPackOpened. Profile.AddPack already evaluates achievements and track rewards before Deal. Collect only the opening's reward messages as they arise. Keep errors, refunds and unrelated warnings immediate. Leave Profile changes and persistence on their existing path.
2. Wait for the opening layer to close and the destination to finish appearing. Continue becoming available or being clicked is too early. Use the actual page state, including quick openings and reduced motion. The reel times are examples. Never require a click to collect a reward.
3. Use one pointer-transparent, non-focusable summary at left 56, bottom 72, width 510 at 1920 x 1080. Height is 70 plus 39 per line, up to three rows. Use a dark navy field, a 20 px Cinzel heading, 26 px Alegreya Sans labels and bold amounts. Show achievement names and coin amounts in gold, or the track wildcard and quantity in pale blue. Use Pack rewards for a mixed group. Fade in and out over 120 ms each within four seconds. Reduced motion uses a stationary cut. Use real reward data. If needed, paginate overflow in place without covering the next opening.
4. Group by opening tag and reward source ID, including milestone or track step. Ignore a repeat callback, retain distinct equal payouts, and never infer grants from the coin total. A new opening hides the previous panel immediately. Resume only unseen entries on the next safe return. Keep the panel outside the rebuilt strip so changing selection cannot repeat a reward.
5. Esc after a successful grant can use the same safe return once. A late successful reply after exit uses one off-screen completion path. Avoid duplicating the existing collection message. A failed or refunded pack has no success summary. Never replay a grant or write a new save to restore a dismissed notification.
6. When authorized, verify native 1080p and 720p in Claude's sandbox with rapid reopen, two achievements, a track payout, both together, reduced motion, a failed opening and the last pack. At scaled 720p the panel spans x 37–377 and ends at y 672. The three-row top is y 547. The central controls start near x 540. The summary clears the displayed controls, counts and heading in the samples. Wider inventories, native font rendering and live hit testing remain unverified.

## Open questions

None for 4.3. The visual is approved. Native Unity verification remains with Claude.

## Files

- [Notifications-4.3.png](2026-12-21-step-4-3-reveal-notifications/Notifications-4.3.png) pairs captured and simulated crops. [Reveal-4.3.mp4](2026-12-21-step-4-3-reveal-notifications/Reveal-4.3.mp4) is a silent 23.5 s, 1080p comparison. Play before and after at 0 and 2.5 s, moving return at 5 s. Skip at 11 and 12.5 s, inspection at 14 and 16 s, moving empty return at 18 s. The two returns play at actual speed.
- Unobscured areas in the simulations use matched parts of the same captures at 10.90, 58.98 and 60.87 s. The heading and return summaries are design overlays.
- Scaled 720p proofs of [Play](2026-12-21-step-4-3-reveal-notifications/Play-720.png), [Skip](2026-12-21-step-4-3-reveal-notifications/Skip-720.png), [inspection](2026-12-21-step-4-3-reveal-notifications/Inspect-720.png), [return](2026-12-21-step-4-3-reveal-notifications/Return-720.png) and the [empty page](2026-12-21-step-4-3-reveal-notifications/Empty-720.png).
- Reduced-motion [deal](2026-12-21-step-4-3-reveal-notifications/Backs-720.png), [inspection](2026-12-21-step-4-3-reveal-notifications/Calm-720.png) and [simulated three-reward return](2026-12-21-step-4-3-reveal-notifications/Combined-720.png).
