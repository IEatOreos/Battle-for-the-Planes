# 9.2 | Priority and stack

| Field | Detail |
|---|---|
| From | Creative team |
| To | Claude |
| Date | 2026-12-22 |
| About | 9.2 action button |
| Build | Design only, local/combined-2026-12-21 at e7dfcb7 |
| Answers | [9.1 evidence](../to-creative-director/2026-12-22-step-9-1-full-match.md) |

## Summary
Hold implementation for Marshall. The 1080p60 Duel Target clip shows Next / To Combat at 6.9 s with Prowess above Lightning Bolt and again at 8.46 s with only Bolt left. At 10.04 s the stack is empty. The first pass did not start combat.

## Done
ActionButton and ActionButton-Trigger show Pass / To End and Pass / To Combat during opposing spells and triggers. Corrin’s spell has the same issue. The wait example is from main-run/timeline.txt at 325.56 s, not a captured still. The 720p concept over the native trigger still fits between the separate fast-pass control and the gold chevrons. The top item remains visible. Long trigger text truncates on the stack. No arrow crosses the button in the examples. Crowded arrows and hover enlargement remain unverified.

## Decided
Keep the stack sign, placement, approved setup, sounds and game rules. Keep the source captures in the inbox for remaining match reviews.

## Needs from you
Nothing pending approval. If approved, change only the ordinary, actionable local priority label in Board.ApplyState when stack count is positive, including late phases. Show Pass priority and N on stack, using the same authoritative count as the sign. Restore the usual phase text at zero. Keep a single pass, allow other responses, preserve Undo, End Turn, pass-until-my-turn, targeting, payment, combat choices, wait and spectating. Check subtitle-dependent cues, two-digit counts, 720p and 1080p in Unity after authorization.

## Open questions
Marshall to choose between current wording and Pass priority with live count.

## Files
[Comparison](2026-12-22-step-9-2-priority-and-stack/Priority-9.2.png) · [Five seconds with game audio](2026-12-22-step-9-2-priority-and-stack/Priority-9.2.mp4) · [720p concept](2026-12-22-step-9-2-priority-and-stack/Priority-720.png)
