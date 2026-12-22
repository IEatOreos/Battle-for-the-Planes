# Step 4.4 | Card inspection readability

| | |
|---|---|
| From | Creative team |
| To | Claude |
| Date | 2026-12-21 |
| About | Packs hover preview |
| Build | Design only, local/combined-2026-12-21 at dba4a76 |
| Answers | [4.4 brief](../creative-steps/Step-4.4-Card-Inspection-Readability.md) |

## Summary

Recommend a wider panel with 24 px rules and casting costs. Visual approved by Marshall on 2026-12-21. Await implementation direction.

## Done

The four visible panels show full rules without obvious clipping. Titles, types, rarity and First copy agree with the cards and route. The current 340 × 340 panel fits a 200 px body at 12–17 px, equivalent to 8–11.3 px at 720p. Casting costs are only on the print. Both Vehicle panels omit printed stats. Preserve the full supplied reminders even when absent on the print.

| Frame | Raw tokens visible in rules | Printed casting cost | Proposed footer, all first copies |
|---|---|---|---|
| Momentum Breaker 18.75 | {2} | {1}{B} | Uncommon |
| Rocketeer Boostbuggy 44.81 | {T} in Treasure reminder, {3} for exhaust | {R}{G} | Uncommon 3/2 |
| Pyrewood Gearhulk 48.32 | No panel despite inspect log | {2}{R}{R}{G}{G} | Mythic rare 7/7 |
| Zahur, Glory's Past 65.99 | None | {W}{B} | Rare 3/2 |
| Rangers' Refueler 10.72 reduced motion | {4} | {1}{U} | Uncommon 3/3 |

Pyrewood is a panel-only simulation from route.txt. The other four retain the enlarged print. All five simulations fit at scaled 720p and clear the pointer, heading and Continue. The wider panel temporarily covers more adjacent cards.

## Decided

Keep 4.2 heading and 4.3 deferred notices, eight rewards, wildcard art, rarity effects, timing, Skip, return selection, grants, saves and audio.

## Needs from you

After approval and implementation direction, review MainMenuPacks.ShowPreview and CanInspect.

1. Keep 360 × 504 print and 16 gap. Top-align a 568 × 504 navy panel with 25 px inset and brass trim. Alegreya Sans 31 bold title, 29 px cost icons, 22 type and footer, 24/28 rules with 13 px paragraph gaps. Reserve footer and cost first. Wrap long titles and expand within safe bounds for extra rules. Check unusually long cards separately.
2. Render actual manaCost in order using MenuKit mana_flat WUBRG, round generic numerals and UI/icon_tap for tap. Keep punctuation and unknown tokens intact. Never convert Crew, speed, counters or P/T to mana. Preserve supplied wording, loyalty and real stats. Verify vehicle data before showing stats. Keep wildcard labels and omit missing costs.
3. Choose the side with room and clamp clear of controls and heading. Keep raycasts off, inspection delay and tick unchanged. Investigate the missing Pyrewood preview without assuming cause.
4. Verify native 720p and 1080p in sandbox across both rows, far-right hover, rapid exit, non-first copies, Skip, reduced motion, longest rules and wildcard.

## Open questions

None for the visual. Native tests remain pending.

## Files

[Comparison](2026-12-21-step-4-4-inspection/Inspection-4.4.html) uses five matched 1080p pairs and five scaled simulations. [Study](2026-12-21-step-4-4-inspection/Study.html) references project fonts and symbols.
