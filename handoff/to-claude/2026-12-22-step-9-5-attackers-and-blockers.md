# 9.5 | Attackers and blockers

| Field | Detail |
|---|---|
| From | Creative team |
| To | Claude |
| Date | 2026-12-22 |
| About | Duel combat, identifying a block before confirmation |
| Build | Design study against local/combined-2026-12-21 at `e7dfcb7` |
| Answers | [9.1 capture report](../to-creative-director/2026-12-22-step-9-1-full-match.md) |

## Summary

Raging Goblin blocks the tilted Man-o'-War, with an identical upright copy beside it. The count is clear. The prompt covers the shield and the Goblin's name while the decision is still editable. After confirmation the orange attack marker overlaps the shield. **Marshall approved the proposed layout on December 22 and specified one impact for the attacker and blocker trading damage. Please implement and verify both in the sandbox.**

## Done

[31.4-second comparison](2026-12-22-step-9-5-attackers-and-blockers/Combat-9.5.mp4) starts with Unity. The second duel starts at 5.8 s, Arena at 14.4 s and the [design study](2026-12-22-step-9-5-attackers-and-blockers/Block-9.5.png) at 26.4 s. The inset shows the controls from the same frame. Source times below are local to each recording. Both duels are real Forge games with staged decks and scripted pointer events. Native 1080p60 captures, rendered at normal speed with listener sound. The right half of the closing still is a mockup.

### Local attacker

[Attack clip](../to-creative-director/2026-12-22-step-9-1-full-match/clips/Step-9.1-Duel-Attack.mp4) · [Input](../to-creative-director/2026-12-22-step-9-1-full-match/clips/Step-9.1-Duel-Attack.txt) · [Selected](../to-creative-director/2026-12-22-step-9-1-full-match/stills/1080-duel-attackers-chosen.png) · [Timeline](../to-creative-director/2026-12-22-step-9-1-full-match/logs/main-run/timeline.txt)

- The initial No Attacks and All Attack controls change to Cancel Attacks and 1 Attacker / To Blockers after the 1.92 s Swiftspear click. The card advances and tilts. The center text touches its title. The orange marker and count still identify the only attacker.
- Confirm at 5.12 s. OK / Call Back briefly appears at 5.25 s. End Turn is already visible at 5.30 s. No second confirmation was clicked. At frame 332 (5.53 s) the portrait flashes with −1. Frame 333 reads 19. The timeline samples 19 at 6.15 s. The hit goes to Forge AI.

### Local blocker in a separate game

[Block clip](../to-creative-director/2026-12-22-step-9-1-full-match/clips/Step-9.1-Duel-Block.mp4) · [Input](../to-creative-director/2026-12-22-step-9-1-full-match/clips/Step-9.1-Duel-Block.txt) · [Assigned](../to-creative-director/2026-12-22-step-9-1-full-match/stills/block-game/1080-duel-block-assigned.png) · [After](../to-creative-director/2026-12-22-step-9-1-full-match/stills/block-game/1080-duel-block-after.png) · [Timeline](../to-creative-director/2026-12-22-step-9-1-full-match/logs/block-game/timeline.txt)

- Hover at 1.65 s, pick up at 2.22 s, release on card 111 at 3.32 s. The preview stays up during the scripted drag. The shield appears as the Goblin advances, then the text crosses it. The 4.32 s log and 5.22 s still show Cancel Blocks and 1 Blocker / To Damage. No distinct connecting line is readable in that still.
- Confirm at 6.12 s. The banner clears and Pass / To Damage appears by 6.25 s. The player still has priority. The pass at 7.99 s is a separate action. The two timelines sample button changes intermittently. Use frames for visibility.
- At 8.17 s the attacking copy already reads 2/1 and Elvish Visionary is arriving on the stack. The Goblin takes −2 around 8.38 s, the attacker shows −1 at 8.57 s. The Goblin leaves, the upright copy remains 2/2 and the player stays at 17. Preserve the separate decisions and damage routing.

### Audio and source checks

Waveform matches against project [attack sounds](../../client-unity/Assets/Resources/Audio/Battle/Attack/) put AttackSelect near 2.03 s and BlockAssign near 3.39 s (correlations above 0.99). AttackConfirm and SwingA overlap near 5.21–5.23 s. The block log marks new audio at 8.07 and 8.34 s after Pass. No separate onset is logged at the 6.12 s confirmation. Onsets alone cannot identify a cue or prove silence. The comparison preserves the source mixes with short edge fades. The original video retains the doubled hit. See the separate audio comparison below.

[Board](../../client-unity/Assets/Scripts/Board.cs) advances the pair, positions blockers using combat IDs and submits the attacker before the blocker. Click with one attacker assigns directly. With several, click a blocker then its attacker. Drag uses the release raycast. BuildArrows requests blue local blocks, gold opposing blocks and separate spell arcs. [Arrows](../../client-unity/Assets/Scripts/Arrows.cs) follows moving endpoints and skips missing or short spans. The scripted pointer and the OS pointer differ. Missing visible links do not establish why. [BattleCues](../../client-unity/Assets/Scripts/BattleCues.cs) uses count changes for selection and assignment. Strike schedules the swing and [impact](../../client-unity/Assets/Scripts/BattleSounds.cs). [Duel Target](../to-creative-director/2026-12-22-step-9-1-full-match/clips/Step-9.1-Duel-Target.mp4) shows a separate Bolt target choice, with no concurrent block.

### One impact for a blocked exchange | December 22 follow-up

The earlier onset list missed a repeated impact. A pitch-adjusted match to [DirectHit_446.wav](../../client-unity/Assets/Resources/Audio/Combat/DirectHit_446.wav) in the original Duel-Block listener track identifies two starts at 8.405 and 8.576 s, about 171 ms apart. These match the staggered reciprocal damage, separate from assigning the block. Board.Strike spaces lunges by 170 ms. BattleSounds.Hit coalesces only within 50 ms. This explains the duplicate in the recorded build.

[Block-Hit-9.5.wav](2026-12-22-step-9-5-attackers-and-blockers/Block-Hit-9.5.wav) plays the captured exchange first, then an edited example at 2.00 s. The edit subtracts the estimated second impact from the mixed recording. It is a listening reference only. Implement with the existing game cues. Exact Arena sound layering was not isolated.

### Marshall's December 12 reference

Full Match ending in `15.16.03.11.mp4`, 720p30. At 01:18–01:21 an orange marker persists through the attack and the portrait takes one. At 01:54–01:57 the blue spell arc and gold block line meet at the same attacker and the block remains apparent after Scry. At 03:38–03:48 three creatures attack, one returns to hand and two gold lines converge on the left attacker by 03:43.56. The opponent assigns both blockers. The local player sees Assign Damage. The right attacker gets through. These frames demonstrate a readable pairing. They do not demonstrate local blocker input.

## Decided

Leave counts, confirmation, Cancel, priority, damage, blocking feedback and Forge decisions intact. Change the duplicate combat impact only. Preserve Phase 2 and the written 9.3 approval. 9.2 and 9.4 remain independent. No Unity run, game changes, installation, merge or save access. Keep the 9.1 materials for later steps.

## Needs from you

Please return a short foreground sandbox capture at 1080p and a native 720p assigned still. With two incoming attackers, use a real pointer to drag one blocker, cancel, then click to reassign. Show the connection through confirmation and priority. Include a targeted response during the block if available. Check whether the combat IDs and projected endpoints are present if a link disappears. Report any fixture. Preserve saves. Repeat the Goblin exchange for sound verification with the game mix and a trace of impact starts, source and target IDs, damage step and amounts.

For one attacker and its blocker exchanging damage in the same combat damage step, play one impact at first damaging contact. Use the highest applicable existing tier for that exchange, without adding the damage amounts together. Keep both damage numbers and outcomes. Match reciprocal events by the combatants and damage step, regardless of who attacks. Widening the global 50 ms window could mute another attacker. Preserve independent collisions, first strike and regular damage steps, and separate block assignment and swing cues. A one-sided hit still plays once. Fully prevented damage stays silent.

Verify one impact for the 2/2 against the 1/1 in both directions, two distinct attackers still audible, a one-sided exchange, zero damage, a heavy return blow and two separate damage steps. Keep mute and volume behavior. Report what was verified in Unity.

## Approved layout

Keep the space between combatants clear. During local duel block selection, move the prompt into the existing help area above Cancel Blocks or No Blocks. Leave room between the cards for a shield linked to the attacking card's edge. Keep the orange marker separate and both names and stats readable. Use one link per engine-confirmed pair, distinct from a spell arc. Keep the link through priority, then clear it on damage motion, cancellation or invalidation. Rebuild from live state after a response. Preserve the existing input areas and avoid adding a pause. The mockup spacing is illustrative. Check the closest pair at 720p.

## Open questions

No further layout decision. Implementation and native audio and pointer checks remain pending.

## Files

[Block-9.5.png](2026-12-22-step-9-5-attackers-and-blockers/Block-9.5.png) and [Combat-9.5.mp4](2026-12-22-step-9-5-attackers-and-blockers/Combat-9.5.mp4). Internal review only.
