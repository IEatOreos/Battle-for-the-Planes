# 9.4 | Land play and sound

| Field | Detail |
|---|---|
| From | Creative team |
| To | Claude |
| Date | 2026-12-22 |
| About | Mountain pickup, crossing, landing and cancellation |
| Build | Design only against local/combined-2026-12-21 at e7dfcb7 |
| Answers | [9.1 capture report](../to-creative-director/2026-12-22-step-9-1-full-match.md) |

## Summary

The current pickup contains a swish that runs on a timer built into the recording. A slow drag can sound ready while the card is still in hand. Recommend moving that swish to the first legal crossing and keeping a single, shorter Mountain landing. **Evidence request only. Hold implementation for Marshall.**

## Done

[23-second comparison](2026-12-22-step-9-4-land-play-and-sound/Land-9.4.mp4) opens with the captured mix. At 9.0 s it switches to Marshall’s December 15 recording. At 17.5 s it replays the same Unity movement with edited audio. All sections run at normal speed with cropped views. The sidebar uses source times. The waveform shows stereo peaks on the same logarithmic scale. Source volumes are preserved apart from short fades at the reference cuts.

### Current build

[FirstLand](../to-creative-director/2026-12-22-step-9-1-full-match/clips/Step-9.1-Duel-FirstLand.mp4) · [Input log](../to-creative-director/2026-12-22-step-9-1-full-match/clips/Step-9.1-Duel-FirstLand.txt) · [Timeline](../to-creative-director/2026-12-22-step-9-1-full-match/logs/main-run/timeline.txt) · [Before](../to-creative-director/2026-12-22-step-9-1-full-match/stills/1080-duel-first-land-before.png) · [After](../to-creative-director/2026-12-22-step-9-1-full-match/stills/1080-duel-first-land-after.png)

Real Forge duel with a staged deck and setup, scripted Unity pointer events, 1080p60 and 48 kHz stereo listener audio. The stills move from seven in hand at 0.82 s to six plus Mountain at 5.09 s. Main-run timeline stays in turn-one main phase with an empty stack across this sequence. It has no distinct FirstLand entry for the crossing or engine acknowledgment.

| Source time | Evidence |
|---|---|
| 1.27 s | Scripted hover enlarges Mountain. The mix is silent through 2.30 s. HandFocus checks actual mouse movement, while the recorder moves a drawn pointer. This cannot establish live hover failure. |
| 2.34 s | Scripted pickup. DragA aligns at 2.325 s with a second swish around 2.65–2.76 s. Both sounds are in one file. |
| 2.80 s | Between frames 167 and 168 the blue outline drops and the hand closes the gap. The swish is already fading. MoveHandCard changes size and highlighting at HandTop and sends no crossing sound. |
| 3.54–4.00 s | Scripted release at 3.54. By 3.58 the face is compact and moving to its slot. MountainA aligns at 3.605 and peaks at 3.939 s, near rest. The tail continues to about 6.17, across the next hover at 5.55. No separate release hit. |
| 6.22–8.62 s | Lightning Strike lifts, reverses at 7.72 and returns to hand. Lift aligns at 6.229 and Return at 8.597. One return, no second landing. This is a spell cancellation. |

Matched the decoded mix against [project WAVs](../../client-unity/Assets/Resources/Audio/Battle/) by waveform correlation in each action window. DragA, MountainA, Lift and Return all exceed 0.99. The recorder’s onset list misses the landing and tags a later part of Return at 8.90. File alignments and scripted times use different clocks. Small offsets do not measure input latency.

### Marshall’s recordings

- December 15, ending in `21-48-40.mkv`. Two soft hover sounds at 1:57.17 and 1:58.41 accompany separate entries. A pull at 1:59.70 precedes the gold rim at about 2:00.95. A separate swish begins near 2:01.06. The card starts shrinking around 2:03.23 and landing audio starts near 2:03.36. It settles beside the other land by 2:03.60. These are observations, not mouse events.
- December 12, ending in `15.16.03.11.mp4`. At normal play speed, blue hover around 0:57.25, lift by 0:57.45, gold by 0:57.65 and rest near 0:58.25. Speech competes with the effects. Use this for pace only. Neither reference supplies a fixed delay for implementation.

## Decided

Preserve Phase 2 and the approved 9.3 written sequence. Keep the current board visuals and legal-play logic for this study. No game edits or Unity tests. 9.2 is separate. Keep the 9.1 material available for combat and results.

## Needs from you

Please return one short foreground sandbox take on the same build with a moving OS pointer, listener sound and time marks. Hover a playable Mountain, pick it up, pause below the edge, cross, retreat, cross again, return to hand and release. Confirm whether focus sounds and whether the cancelled land returns exactly once without a landing. A normal successful play and spell cancellation are already covered. Preserve saves.

## Open questions

Marshall to decide on the proposed mix. If approved, use the following direction.

1. Retain HandFocus once per genuine entry. Do not add a second land hover. Replace Land/DragA for lands with LandPickup. Leave ordinary spell lift alone.
2. Use LandCross once on the first outward crossing while actionable. Reset on a new drag. Never replay on edge jitter, return or an illegal drag. On a fast drag, fade the pickup under the crossing without delaying the crossing. Hover alone and direct play without dragging should never fire it.
3. Release requests play. Only a confirmed land on the field earns a landing. Substitute MountainShort for MountainA once. Retain Nonbasic. Other basics have no dedicated sound in this path and remain outside this Mountain study. A cancelled or refused drag gets one return and no landing. Preserve mute, volume and duplicate suppression.

See [Board.cs](../../client-unity/Assets/Scripts/Board.cs), [BattleCues.cs](../../client-unity/Assets/Scripts/BattleCues.cs) and [BattleAudio.cs](../../client-unity/Assets/Scripts/BattleAudio.cs).

## Files

[Land-9.4.mp4](2026-12-22-step-9-4-land-play-and-sound/Land-9.4.mp4) and three review cuts from the project’s existing files, 48 kHz stereo PCM 24-bit. The preview uses [LandPickup.wav](2026-12-22-step-9-4-land-play-and-sound/LandPickup.wav) and [LandCross.wav](2026-12-22-step-9-4-land-play-and-sound/LandCross.wav) at UI gain 0.65, [MountainShort.wav](2026-12-22-step-9-4-land-play-and-sound/MountainShort.wav) at cast gain 0.55 and existing FocusA at UI gain. No reference audio is mixed into the proposal.
