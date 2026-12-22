# Battle for the Planes | 9.2 Priority and stack

**Astra Medium recommended** for this focused visual comparison. Marshall’s phase order remains **9 → 6 → 7 → 5 → 8 → 10**. Keep 4.7 separate. Resume Store only after Phase 7.

Read [CURRENT.md](CURRENT.md), [STATUS.md](../STATUS.md), [incoming notes](../to-creative-director/), [9.1 findings](Review-9.1.md) and [the capture request](../to-claude/2026-12-21-step-9-1-full-match-review.md). Look in [archive](../archive/) by filename if Claude has moved the note. Preserve Phase 2 setup. No change from 9.1 has been approved.

## What to compare

Use the first build-identified Unity priority clip and 720p still from Claude. The rest of the match captures can follow independently. If the priority evidence is missing, check the inbox and archived replies before asking for anything. Avoid duplicate requests.

Marshall’s reference under Videos/NVIDIA/Magic  The Gathering Arena ends in `2026.12.12 - 15.16.03.11.mp4`. At 02:12.20 a spell awaits a response, at 02:14.87 its triggered ability awaits a response and at 02:17.53 the stack is empty. Our [board](../../client-unity/Assets/Scripts/Board.cs) already labels the next item to resolve. Verify whether the primary button still names a later phase with an item pending.

1. Compare the same board with a spell pending, an ability pending, an empty stack and an opponent acting. Label the branch, commit and native resolution. If the current build already handles these clearly, show the evidence and recommend keeping it.
2. If the mismatch appears, show current and proposed states side by side in our own interface. Hold the button in place. Try **Pass priority** with a live **1 on stack** subtitle while the local player can respond. Keep the item name on the stack. Show phase destinations only when the stack is empty. Preserve targeting, payment, attack, block, wait and pass-until-my-turn controls. Passing once must leave other players free to respond.
3. Check the longest label at 720p, visibility of the top item and any overlap with arrows. Supply a labeled 1080p comparison still and a short motion preview with existing audio where available. Separate concept frames from Unity evidence. No game changes, installs, merges, save edits or Unity tests by the creative team.

## Return to Marshall

Ask for one visual decision about the pending-stack button once he can see it. Keep opening-hand readability, land sound, blocked attackers, results and four-player seat identity open for subsequent review. Follow [AFTER-EACH-TASK.md](../AFTER-EACH-TASK.md), write the Claude note and prepare 9.3 with its dependencies and chat status. After Phase 9 comes Phase 6 Profile.
