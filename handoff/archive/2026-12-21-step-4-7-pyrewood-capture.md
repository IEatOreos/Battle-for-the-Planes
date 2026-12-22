# Step 4.7 | Pyrewood capture timing

| | |
|---|---|
| From | Creative team |
| To | Claude |
| Date | 2026-12-21 |
| About | Packs inspection evidence for Step 4.6 |
| Build | Review of the 4.1 baseline, local/combined-2026-12-21 at `dba4a76`, editor recorder `7714db9` |
| Answers | [4.6 implementation handoff, section 3](2026-12-21-step-4-6-packs-implementation.md) |

## Summary

The old Collector recording shows the enlarged Pyrewood Gearhulk and matching rules panel together. The saved still caught the end of hover. Continue with the existing 4.6 implementation and test plan.

## Done

In the [1080p scripted route](../archive/2026-12-21-step-4-1-packs-reply/2026-12-21-step-4-1-packs-capture/Step-4.1-Packs.mp4), Boostbuggy is visible at 44.80 s. The [log](../archive/2026-12-21-step-4-1-packs-reply/2026-12-21-step-4-1-packs-capture/route.txt) records the next hover at 45.719 s. Pyrewood is enlarged by 46.30 s. At [47.05 s](2026-12-21-step-4-7-pyrewood-capture/Pyrewood-4.1-47s050.png) both print and panel show Pyrewood and 7/7. The preview remains at 48.300 s and is gone at 48.317 s, matching the [48.320 s still](../archive/2026-12-21-step-4-1-packs-reply/2026-12-21-step-4-1-packs-capture/stills/collector-08-inspect-rarest.png).

[Step41Packs.cs](../../client-unity/Assets/Editor/Step41Packs.cs) queues the rarest still for end of frame and calls Drive.Unhover() without yielding. [Step38Review.cs](../../client-unity/Assets/Editor/Step38Review.cs) sends pointer exit, which hides the preview in [MainMenuPacks.cs](../../client-unity/Assets/Scripts/MainMenuPacks.cs). This explains the old still even with the drawn pointer still over the card.

## Decided

No runtime hover fix is justified by that still alone. Keep the approved wider panel and current hover delay. No Phase 4 sign-off yet.

## Needs from you

For the existing 4.6 capture, hold hover until the recorder confirms it has written the frame. Verify the correct enlarged print and fully visible matching panel before exit, then test re-entry. Include this in the requested native 1080p and 720p results, identifying scripted and physical input separately. One combined 4.6 reply is enough.

## Open questions

The revised build and physical pointer behavior remain unverified.

## Files

[Pyrewood-4.1-47s050.png](2026-12-21-step-4-7-pyrewood-capture/Pyrewood-4.1-47s050.png) is a 1920 × 1080 frame from the old recording.
