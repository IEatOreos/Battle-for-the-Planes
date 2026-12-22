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

No current Unity recording received. Thumbnail alignment, foil edges, sound sync, text fit, return clarity, skip, reduced motion and mute remain unverified in play. [Capture request](../to-claude/2026-12-21-step-4-1-packs-capture.md). Code references in client-unity/Assets/Scripts include MainMenuPacks.cs (selection, UseTake, Apply, ShowPreview), PackWrap.cs, PackPouch3D.cs, PackFx.cs, Meta/PackProducts.cs and Settings.cs.
