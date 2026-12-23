# Game-wide motion direction | Phase 9 follow-up

| Field | Detail |
|---|---|
| From | Creative team |
| To | Claude |
| Date | 2026-12-22 |
| About | Every interaction, transition and visible state change |
| Build | Design only. Source checked at 6ca78e1 on claude/project-thread-kc87ji. |
| Answers | Marshall’s direction after the [9.10 gameplay audit](../archive/2026-12-22-step-9-10-gameplay-motion.md) |

## Summary

Use the [game-wide motion standard](../creative-steps/Motion-Standard.md) throughout Battle for the Planes. Apply it to the current Phase 9 work now and carry it into each screen’s own review. Keep the agreed phase order and the eight previous approvals.

## Done

The earlier reel shows the older e7dfcb7 build. The 6ca78e1 source includes public flying state, airborne pose and wing, draw origins, turn emphasis and departures. The Unity appearance still needs evidence. Reuse working patterns from [MenuMotion](../../client-unity/Assets/Scripts/MenuMotion.cs) and [DeckBuilderMotion](../../client-unity/Assets/Scripts/DeckBuilderMotion.cs) for immediate press feedback, smooth reversal and one response per accepted change.

## Decided

Every visible change needs a purposeful response, including hover exit, cancellation, refusal, reversal and return. Keep fast play responsive. Give each object a stable final state. Retain reduced motion and the approved timing of existing sequences.

## Needs from you

Add these focused checks to the existing A–I evidence. Correct confirmed gaps where they remain on your latest branch. Reuse existing takes where they show the behavior.

| Route | Source finding at 6ca78e1 | What to verify |
|---|---|---|
| A · Opening | [OpeningHand](../../client-unity/Assets/Scripts/OpeningHand.cs) fades the row in but directly assigns the selected offset and deactivates the root on hide. | Choose and deselect a return quickly. Give the selected card a visible lift and reversal. Follow the confirmed return toward the library and the kept cards into the hand without duplicates or a second click. |
| H · Flying tokens | [Pieces.StackKey](../../client-unity/Assets/Scripts/Pieces.cs) omits flying. [Board](../../client-unity/Assets/Scripts/Board.cs) then separates tapped and untapped groups. | Grant only flying to one of two otherwise equal tokens. Use no attachment, counter or stat change. Verify they separate at rest after the choice clears, remain individually readable and regroup on loss if otherwise identical. Include current flight in the grouping criteria if still absent. |
| D / H · Attack | [CardWidget.FlightLift](../../client-unity/Assets/Scripts/CardWidget.cs) halves the flight contribution whenever lunge rise is positive and restores it at zero. This can cause a step at either boundary. | Inspect the first windup and final recovery frames of a flying attack. Blend the contribution continuously if height or shadow jumps. Compare with a grounded attacker, a vigilant flier and a flier that loses flight mid-action. |
| C / I · Interruptions | Match actions and menu controls can receive another input while the first response is still moving. | Reverse a drag, cancel targeting, close an inspection, pass through a stack refresh, change motion settings and exit during recovery. Confirm clean restoration, one action per input and no delayed effects on the next screen. |

In 9.11 include a normal-speed uncut sequence from a turn change through draw, play, response, attack and recovery. Pair it with the existing focused clips and a reduced-motion comparison. Report remaining gaps by interaction. Keep non-match follow-ups with their respective phases and the final Phase 10 review.

## Open questions

No decision needed before continuing. Marshall will review the visual result in Unity.

## Files

[Motion-Standard.md](../creative-steps/Motion-Standard.md) · [9.11 review](../creative-steps/Step-9.11-Full-Match-Unity-Review.md)
