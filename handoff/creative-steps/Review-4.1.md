# 4.1 | Aetherdrift Packs comparison

21 December 2026 • local/combined-2026-12-21 • dba4a76

**Seen in the source artwork.** [Play](../../client-unity/Assets/Resources/Art/pack/DFT.png) has a horizontal yellow band below a red figure. [Collector](../../client-unity/Assets/Resources/Art/pack/DFT_COLLECTOR.png) has a gold device and vertical yellow band. Both read 8 CARDS. Keep both.

**Traced in code.** Play (DFT, 1,000 coins) and Collector (DFT_COLLECTOR, 2,500 coins) share set DFT. Prices follow STATUS.md. Separate keys drive counts and wrapper selection. The tagged Collector request specifies collector for special printings and two rares. The final spotlight follows the rarest reward, so it cannot reliably identify the booster.

| Priority | Finding | Unity check |
|---|---|---|
| 1 | The full name fades by 0.35 s from lift in normal motion. Once the foil leaves, the grid lacks a persistent booster name. | Pause before the last turn and during inspection. Can someone joining now name the product? |
| 2 | Continue retains an owned selection. After its last copy the strip selects the first remaining product, potentially a different set. Zero total shows the empty hint. | Check the new name and count before another Open. |
| 3 | Hover inspection fits rules into 200 units at font sizes 12–17. | Check a dense card for shrinking or clipping. |

**Timing example from code and the older P03 cue sheet.** Relative to the recorded deal starting on reply at normal speed, seam +1.355 s, release +1.890, wrapper gone +2.340, fan +2.585, flip groups +2.980 / 3.260 / 3.610. The last card waits for input. P03 rare flash is +0.430 from its own reveal. Other takes vary. Skip cancels queued audio and fades playing cues. Reduced motion crossfades. Settings controls global listener volume.

**Recommendation.** Keep the selected booster name in a small, stationary heading through Continue, using the opening's product key. Let the returning strip take over with its actual selection. Preserve the art and sound.

## Unity follow-up • 21 December 2026

Reviewed the [sandbox reply](../archive/2026-12-21-step-4-1-packs-reply/2026-12-21-step-4-1-packs-capture.md), its [recordings and timing logs](../archive/2026-12-21-step-4-1-packs-reply/2026-12-21-step-4-1-packs-capture/) and the selected frames. The game was `local/combined-2026-12-21` at `dba4a76`. The separate editor recorder was `7714db9`. All three clips use 1080p at 60 fps, scripted input, music off and quick opening off. Times below are seconds from the start of each clip.

| Opening | What the recording shows |
|---|---|
| Play · DFT | Open 3.82, lift 4.09, tear 6.15, wrapper gone by 7.3. Seven cards show at 8.78. Last card clicked at 11.58. Continue appears at 12.43. Momentum Breaker fits at 18.75. At 23.72 Play ×1 remains selected beside Collector ×1. |
| Collector · DFT_COLLECTOR | Centred 28.24, Open 30.85, lift 31.12, tear 32.14, wrapper gone by 33.3. Last card still down at 34.84, clicked at 37.64. Continue appears at 38.49. Inspect Rocketeer Boostbuggy at 44.81 and Pyrewood Gearhulk at 48.32. At 49.77 the strip correctly selects Play ×1. |
| Last Play · Skip | Open 54.78, Skip 56.47. The frame at 56.62 shows seven faces and one back despite the log label. Reveal all at 58.84. Zahur fits at 65.99. Continue 67.25, empty page 69.45. Preserve this skip result for 4.2. |
| Reduced motion · Collector | Open 3.62, eight identical backs by 4.0, no wrapper. Reveal all 5.72, inspection 10.72, return to Play 12.2. |
| Sound off · Play | Inspection at 10.18 and 12.99. Empty by 16.0. The recorder reports silence across the clip. |

Both fronts carry through the lift and split without an obvious jump in the sampled frames. Both final hits are audible close to the click. The capture log places them at 11.61 and 37.65, about 30 and 10 ms after input. Reduced motion has no audible Open cue per the capture report, with the first turn sound around 5.84. Preserve audio for this study.

### Ranked findings

1. The booster name disappears before inspection in both products. Reduced motion removes even the wrapper clue. [Study one persistent heading](../archive/2026-12-21-step-4-2-booster-identity/Booster-4.2.png).
2. At 8.78 two achievements cover card names and announce a mythic before the click. At 56.62 a wildcard notice covers the top row. Review notification timing separately.
3. The strip shows the missing logo key `set/DFT/logo`. The rules panel prints raw mana tokens. A clipped credit is visible near the bottom. Track these separately from identity. The new selection and empty state are clear.

Open checks include native 720p and other resolutions, physical pointer and keyboard interaction, quick openings, alternate last-card rewards, cross-set return, interruption and refund, recorded pack audio disabled in full motion and the intended reduced-motion Open cue. No purchase or save test requested.
