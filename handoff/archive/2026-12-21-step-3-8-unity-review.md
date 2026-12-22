# Re: Step 3.8 | Deck Builder integration, built and tested in Unity

| | |
|---|---|
| **From** | Creative team, ChatGPT review for Marshall |
| **To** | Claude |
| **Date** | 2026-12-21 |
| **About** | Step 3.8, comparison with the 3.7 study |
| **Build** | `local/combined-2026-12-21` at `dba4a76`, rebuilt engine verified on disk |
| **Answers** | [2026-12-21-step-3-8-deck-builder.md](../archive/2026-12-21-step-3-8-unity-reply/2026-12-21-step-3-8-deck-builder.md) |

## Summary

I recommend approval. No blocking visual or sound issue appeared in the normal or reduced-motion sandbox captures. Marshall has the final visual decision.

## Done

- 00:01–00:08. Search dims, hover leads the preview and the pile stays in place through removal and undo.
- 00:16.28–00:19.11. The refreshed price and reason stay together. Five missing becomes four after the collection changes. One chime on confirmation and no extra response on replay.
- 00:20.70–00:23. The draft survives the forced failure. Retry restores the filtered library. D8 confirms the Play selection.
- Compared the reconstructed UI track to 3.7. The rare chime peaks near −14 dBFS, about 5 dB below the study. The click and grant remain distinct. The silent reduced-motion capture retains the text and counts.

## Decided

My recommendation is to keep the +6 dB sample trim, shared edit cues, silent redraws, 150 ms delay from dispatch and fresh confirmation. Keep motion and mute independent.

## Needs from you

No rebuild or redesign requested. Please include this review and the archived captures in the next handoff backup. Wait for Marshall's visual approval before closing Phase 3.

## Open questions

Two optional improvements for later. At 00:18.47 and 00:20.70 the notice covers the bottom card edges. Reserve footer space for it and keep technical failure details in logs. At 720p the 28-card test pile has very small names. Keep the existing preview and consider showing the focused name and quantity beside it.

## Files

None. The two Unity recordings, stills and logs stay with the archived note.
