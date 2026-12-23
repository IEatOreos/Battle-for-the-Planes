# Battle for the Planes | 9.9 Stack inspection and trigger readability

Astra High recommended for the frame, pointer and source comparison. Start after Marshall's 9.8 decision or direct request. Read [CURRENT.md](CURRENT.md), [STATUS.md](../STATUS.md), [incoming notes](../to-creative-director/), [9.1 match report](../to-creative-director/2026-12-22-step-9-1-full-match.md), [9.2 priority](../to-claude/2026-12-22-step-9-2-priority-and-stack.md) and [9.8 targeting](../to-claude/2026-12-22-step-9-8-targeting-and-resolution.md). Check archive if moved.

## Question

While a trigger waits, can the player read what will happen, see the affected card and inspect the spell underneath without losing track of what resolves first?

1. Begin with the installed e7dfcb7 [opposing trigger](../to-creative-director/2026-12-22-step-9-1-full-match/clips/Step-9.1-ActionButton-Trigger.mp4) and [input log](../to-creative-director/2026-12-22-step-9-1-full-match/clips/Step-9.1-ActionButton-Trigger.txt). Compare Man-o'-War's 1.20 s sign, 1.82 s scripted hover, 3.42 s still and 4.82 s pass with Goblin Piker returning to hand. Check the [native 720p trigger](../to-creative-director/2026-12-22-step-9-1-full-match/stills/block-game/720-action-button-trigger-opposing-item.png). Record which words and targets survive at each size.
2. Compare [Llanowar Elves](../to-creative-director/2026-12-22-step-9-1-full-match/clips/Step-9.1-ActionButton.mp4) at 1.21, 1.83 and 3.43 s with [Duel Target](../to-creative-director/2026-12-22-step-9-1-full-match/clips/Step-9.1-Duel-Target.mp4) at 6.89 and 8.46 s. The two-item and one-item Bolt stills share a filename. Use the video. Check Marshall's December 12 Full Match recording ending 15.16.03.11.mp4 near 02:12–02:18 for the separate creature and draw trigger. Keep priority wording in 9.2 and spell links in 9.8.
3. Read BuildStack, OnCardHovered, WriteStackSign, ShowPreview, CardWidget and the recorder in the Unity source. Distinguish clipping, shortening and missing enlargement. Check for foreground pointer evidence before requesting a missing case. Do not infer live failure from scripted hover.
4. Show current frames first, then one focused proposal only if needed. Ask Marshall for the visual decision. Keep 9.3, 9.5, 9.6, 9.7 and any later approvals intact. Track 9.2, 9.4, the four-player block, combat win, Play again and Home return separately. Keep 4.7 independent.

Claude owns game code and Unity tests. No game edits, Unity runs, profile access, installs or merges. Follow [AFTER-EACH-TASK.md](../AFTER-EACH-TASK.md). Leave one dated note for Claude, prepare the next numbered brief from remaining Phase 9 work and update CURRENT.md. Check for duplicates before launching a cleared step with its full brief. Preserve order 9 → 6 → 7 → 5 → 8 → 10.
