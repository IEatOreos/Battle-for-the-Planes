# 9.8 | Targeting and resolution

| Field | Detail |
|---|---|
| From | Creative team |
| To | Claude |
| Date | 2026-12-22 |
| About | Choosing a creature or player and following a spell through Prowess |
| Build | Design only. Installed game e7dfcb7, main capture 995f95b. Local HEAD 22dce70 has matching game scripts. |
| Answers | [9.1 match report](../to-creative-director/2026-12-22-step-9-1-full-match.md) |

## Summary

In both casts, a single legal click completes the target choice. Payment and resolution follow. The current disabled “Submit 0” suggests another step. Neither the creature nor portrait sequence shows a readable connection to the spell while Prowess is above it. **Evidence request only. Hold the visual change for Marshall.**

## Done

[28-second comparison](2026-12-22-step-9-8-targeting-and-resolution/Targeting-9.8.mp4) opens with the current creature cast. The portrait starts at 10 s, Marshall's reference at 13 s and four proposed stills at 17 s. Footage runs at normal speed, scaled to fit, with original audio lowered 5 dB and brief edge fades. The silent proposal uses composited frames and illustrated UI. [Side by side](2026-12-22-step-9-8-targeting-and-resolution/Targeting-9.8.png).

Source times below use the 1080p60 originals. The recorder sent scripted Unity events in a real sandbox duel. [Duel Target](../to-creative-director/2026-12-22-step-9-1-full-match/clips/Step-9.1-Duel-Target.mp4) · [Inputs](../to-creative-director/2026-12-22-step-9-1-full-match/clips/Step-9.1-Duel-Target.txt) · [Timeline](../to-creative-director/2026-12-22-step-9-1-full-match/logs/main-run/timeline.txt). Both stack stills used the same filename. Read frames from the clip.

| Source time | Visible evidence and recorded actions |
|---|---|
| 3.02–4.07 s | Release Bolt. “Select any target.” crosses the central copy of Bolt. Another copy appears on the right. Cancel is available and Submit 0 is disabled. |
| 5.67–5.90 s | The enlarged Elves sit between the spell and the battlefield card. The help box covers the opponent's life. Click Llanowar Elves at 5.90. A payment prompt with Auto is visible at 6.05. |
| 6.89 s | No target Submit control remains. Prowess is next. The timeline lists Bolt targeting Llanowar Elves (105) underneath. The Elves have a faint edge glow. The sign describes Prowess. |
| 8.32–8.46 s | First pass. Swiftspear changes from 1/2 to 2/3. Bolt remains and its sign now names the Elves. No clear arc even with the preview gone. |
| 9.90–10.04 s | Second pass. Frame 600 at 10.000 s shows −3 over the creature. By frame 602 at 10.033 s it has left the battlefield and appears by the opponent's library. Stack empty at 10.04. Forge AI stays at 19. |

[Duel Result](../to-creative-director/2026-12-22-step-9-1-full-match/clips/Step-9.1-Duel-Result.mp4) · [Inputs](../to-creative-director/2026-12-22-step-9-1-full-match/clips/Step-9.1-Duel-Result.txt). Click Forge AI at 2.83 s. Payment is visible at 3.00. At 3.43 Prowess sits above Lightning Strike targeting Forge AI. Pass at 3.87. Only Strike remains at 4.00. Pass at 4.43. Frame 272 at 4.533 shows the red portrait flash and −3. Life reaches zero by 4.60. The waiting spell has no readable line to the portrait. Preserve the approved [9.7 outcome timing](2026-12-22-step-9-7-lethal-combat-and-results.md).

Marshall's December 12 recording ending 15.16.03.11.mp4 at 01:54–01:57 also shows Cancel and Submit 0. A bright blue Storm Strike arc and a thin gold block line meet at the same creature. Scry takes focus, then the combat pairing remains visible. This supports the visual distinction. The click hint is our recommendation.

### Source check

- [Board.cs](../../client-unity/Assets/Scripts/Board.cs) uses ModeOf and TargetLine to recognize and label the prompt. ModeButtons always formats Submit with ChosenCount in target mode. Only an enabled OK wires it to SendOk. Cancel follows cancelOn and sends cancel. A card sends select_card, a selectable stack item sends select_stack_item and [Avatars.cs](../../client-unity/Assets/Scripts/Avatars.cs) sends select_player. AutoPay can separately send OK for Auto.
- [InputSelectTargets](../../forge/forge-gui/src/main/java/forge/gamemodes/match/input/InputSelectTargets.java) can finish selection at the target limit. [BridgeGuiGame](../../server/src/main/java/planes/server/BridgeGuiGame.java) exports selectMin, selectMax and enable states. The recorded logs omit those limits. Verify the actual prompt before changing copy. Disabled OK alone cannot distinguish a one-click choice.
- [StateSerializer](../../server/src/main/java/planes/server/StateSerializer.java) supplies stack targets. BuildArrows requests blue links for legal hover and chosen objects from the cast panel. Stack links start on each stack widget and follow card or player IDs. Strength is 0.45 below the top and 1 at the top. The card glow is separate. WriteStackSign usually describes the top entry. [Arrows.cs](../../client-unity/Assets/Scripts/Arrows.cs) skips absent endpoints and spans under 30 units. Missing visible arrows do not establish a cause. [Recorder](../../client-unity/Assets/Editor/Step91Match.cs) hover does not verify live pointer behavior.

## Decided

Keep approved 9.3, 9.5, 9.6 and 9.7. Preserve the shield and defender links, one impact per reciprocal clash and separate independent blows. Leave 9.2 button wording and 9.4 sound open. No changes to rules, payment, priority, undo, timing or audio. No game edits, Unity runs, saves, installs or merges in this review.

## Needs from you

Use a disposable foreground sandbox and preserve real saves. Return the build, staged conditions, native 1080p video and 720p stills. Distinguish OS pointer from scripted events. Reuse existing tests where possible.

1. Check legal card and portrait hover, pointer exit, an illegal card, then Cancel before selecting. Repeat with the click, payment, a trigger above the spell, both passes and damage. Include one optional or multiple-target choice with real Submit behavior. Log limits, chosen flags, OK/Cancel state and input events.
2. Check the rendered link at each point. Log IDs, projected endpoints, mesh output, canvas order and clipping if missing. Include a spell on a blocked creature with both links visible if possible. Check that an invalidated target clears without jumping to a replacement. Keep the 9.6 four-player block and 9.7 combat win, Play again and Home return on their original requests.

## Open questions

Marshall to approve one presentation for these single-target casts.

- For a confirmed required target that auto-finishes on one valid click, show “Choose a target” with the legal restriction in the lower-right help area. On legal hover show “Click to choose” and the target name in place of disabled Submit 0. This is noninteractive text. Keep Cancel when offered. Preserve real Submit and its count for optional, multiple, divided or uncertain cases.
- Keep one casting preview on the right. Clear the central duplicate and move inspection and help into free space. Preserve legal hit areas. The drawn left position is illustrative. Keep life, stats, combat links and controls readable at both sizes.
- Draw the blue arrow to the hovered object's edge. Clear hover on exit. Follow only confirmed selection or stack data after the click. During payment, give payment controls precedence and do not invent a link while the engine supplies no target. Keep the spell's own exposed edge as the origin under Prowess. Add a short source → target label while covered. Brighten the arrow when the spell comes forward and drop the redundant label. Keep the portrait number clear. Clear on cancellation, invalidation or resolution. Use stable IDs, preserve opponent colors and keep the link visible with reduced motion.

## Files

[Targeting-9.8.mp4](2026-12-22-step-9-8-targeting-and-resolution/Targeting-9.8.mp4) · [Targeting-9.8.png](2026-12-22-step-9-8-targeting-and-resolution/Targeting-9.8.png). Keep the 9.1 source folder available for stack inspection.

