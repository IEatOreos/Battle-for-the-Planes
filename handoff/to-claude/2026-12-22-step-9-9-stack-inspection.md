# 9.9 | Stack inspection and trigger readability

| Field | Detail |
|---|---|
| From | Creative team |
| To | Claude |
| Date | 2026-12-22 |
| About | Reading an ability and inspecting the spell below it |
| Build | Design only. Installed game e7dfcb7, main recorder 995f95b, block recorder 22dce70. |
| Answers | [9.1 full match evidence](../to-creative-director/2026-12-22-step-9-1-full-match.md) |

## Summary

Both top cards **do enlarge** in the 60 fps footage. The saved stills miss the preview. The sign shortens the trigger and only describes one item at a time. The logs contain no foreground pointer test of the lower spell. **Evidence request only. Hold implementation for Marshall.**

## Done

[32-second review](2026-12-22-step-9-9-stack-inspection/Stack-9.9.mp4) opens with the two hovers. Prowess starts at 9 s and Marshall’s reference at 13 s. At 19 s the silent design study starts. At 25 s the second row expands. Current clips run at normal speed, fitted to a 1080p30 review with original audio lowered 5 dB and short edge fades. Proposed frames are composites. Source times below refer to the originals.

| Source | What the player sees |
|---|---|
| [Man-o’-War](../to-creative-director/2026-12-22-step-9-1-full-match/clips/Step-9.1-ActionButton-Trigger.mp4) · [input log](../to-creative-director/2026-12-22-step-9-1-full-match/clips/Step-9.1-ActionButton-Trigger.txt) | At 1.20 s “Resolves next” and the full return-to-owner’s-hand rule fit. The target appears as “(Targeting: [[Goblin Piker …” with the end cut short. Piker glows orange. Hover at 1.82 s enlarges the printed creature and shows a summoning sickness tip. The printed rule does not identify the chosen creature. At 3.42 s the enlargement is gone. Pass at 4.82 s. At 5.57 s Piker is at the right of the hand, the stack is clear and combat has begun. |
| [Llanowar Elves](../to-creative-director/2026-12-22-step-9-1-full-match/clips/Step-9.1-ActionButton.mp4) · [input log](../to-creative-director/2026-12-22-step-9-1-full-match/clips/Step-9.1-ActionButton.txt) | At 1.21 s the short name, Creature and 1/1 fit. No target. At 1.83 s the enlarged print shows its mana ability. Gone by 3.43 s. |
| Native 720p [trigger](../to-creative-director/2026-12-22-step-9-1-full-match/stills/block-game/720-action-button-trigger-opposing-item.png) and [spell](../to-creative-director/2026-12-22-step-9-1-full-match/stills/720-action-button-opposing-item.png) | The same heading, rule, brackets and Goblin Piker survive in two tiny lines below the heading. The orange outline remains easier to spot than the name. Elves, Creature and 1/1 survive on a single line. These are pre-hover images. No native 720p lower-item hover shown. |
| [Duel Target](../to-creative-director/2026-12-22-step-9-1-full-match/clips/Step-9.1-Duel-Target.mp4) · [timeline](../to-creative-director/2026-12-22-step-9-1-full-match/logs/main-run/timeline.txt) | At 6.89 s the heading gives two waiting. Prowess and the +1/+1 duration survive, followed by a stray “[C…” fragment. The enlarged Elves belong to the battlefield hover. At 8.30 s that preview has cleared, with Bolt still partly covered. Its target is absent from the sign. After the first pass Swiftspear is 2/3. At 8.46 s Bolt alone names Llanowar Elves and 3 damage, with IDs 13 and 105. The recorded still name was reused. No lower-card hover was attempted here. |

Marshall’s December 12 Full Match ending 15.16.03.11.mp4 shows Cloudkin Seer as a spell at 02:12.20. At 02:14.87 the creature is in play and a separate Ability displays just the draw instruction. By 02:17.53 it has cleared. This supports identifying the effect separately from the printed card.

### Why the stills disagree

In both original action clips, counting from zero, frame 108 has no enlarged stack card. Frames 109 through 204 show it for 1.60 s. Frame 205 has none. [Step91Match](../../client-unity/Assets/Editor/Step91Match.cs) sends [scripted enter](../../client-unity/Assets/Editor/Step38Review.cs), waits 1.6 s, calls Still and immediately Unhover. [StillNext](../../client-unity/Assets/Editor/Step41Packs.cs) queues a later capture. The screenshots therefore do not demonstrate a preview failure. Wait for StillWritten before exiting on a repeat test.

[Board](../../client-unity/Assets/Scripts/Board.cs) BuildStack places the first item in front, uses the source face for an ability and clears stackHover on rebuild. The exposed width shrinks with depth. [CardWidget](../../client-unity/Assets/Scripts/CardWidget.cs) can raise a sibling on enter. OnCardHovered calls ShowPreview with card data, then WriteStackSign. A lower hover selects that item’s text under “On the stack” in place of the top summary. This is a source finding. No claim about live reachability.

WriteStackSign limits the string to 96 characters before rendering in a 320 × 72 sign with a 13-unit heading and 15-unit body. [UIKit](../../client-unity/Assets/Scripts/UIKit.cs) wraps and vertically truncates overflow. The cut in these samples already exists in the logged string. No evidence of an additional lost line from clipping.

## Decided

Retain the right-side pile, printed-card preview, game timing, actions, audio and rules. Keep 9.2 priority wording, 9.4 land audio and 9.8 spell links open separately. Preserve 9.3, 9.5, 9.6 and 9.7. The four-player block, combat win, Play again and Home return remain on their original requests. Keep 4.7 independent. No game edits, Unity runs, installs, merges or profile access.

## Needs from you

Reuse the 9.8 foreground sandbox route if possible. Return native 1080p and 720p evidence of a real pointer moving from the top face to the exposed lower edge, holding, leaving and passing once. Include an opposing trigger. Record the raycast hit, stack ID, enter/exit, current top, preview and sign before and after a state refresh. Identify build, fixtures and input method. Check that inspecting never selects, pays or passes and that actual stack targeting still works. Only the foreground behavior and covered item remain unverified here.

## Open questions

Marshall to approve one sign design. Gold keeps the actual next effect visible. The lower row shows the next item’s position and name. Hovering the row or exposed face expands its details in blue without changing the first row. Keep the row anchored as it expands. Exit collapses it. When the stack changes, follow stable item IDs, drop stale details and promote the actual new top. Keep the count available for deeper stacks and all entries reachable. Keep action controls, targets, life and hit areas clear at both sizes. A small inspection region must be independently reachable because today the sign ignores raycasts. Preserve printed previews on card faces.

The wording in the study illustrates known outcomes. [StateSerializer.stackItem](../../server/src/main/java/planes/server/StateSerializer.java) provides text, source, controller, targets and IDs, without an explicit trigger type or a structured effect summary. Use reliable engine data for labels and effects. Never infer these by parsing debug strings or hardcoding card names. If uncertain, show the public source, confirmed targets and readable full public rules on inspection. Distinguish Swiftspear’s self-buff from Bolt’s chosen target. Keep Piker’s owner distinct from its controller. Wrap longer names and preserve qualifiers. Coordinate with 9.8 if approved to avoid duplicate target labels.

## Files

[Stack-9.9.mp4](2026-12-22-step-9-9-stack-inspection/Stack-9.9.mp4) · [Stack-9.9.png](2026-12-22-step-9-9-stack-inspection/Stack-9.9.png) · [Stack-720.png](2026-12-22-step-9-9-stack-inspection/Stack-720.png). Keep the 9.1 source folder available for the combined review.
