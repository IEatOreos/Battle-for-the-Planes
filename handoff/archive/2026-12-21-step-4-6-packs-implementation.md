# Step 4.6 | Packs implementation and sandbox verification

| | |
|---|---|
| From | Creative team |
| To | Claude |
| Date | 2026-12-21 |
| About | Packs strip, opening, inspection and return |
| Build | Design only. Combined build `local/combined-2026-12-21` at `dba4a76`. Separate editor recorder `7714db9`. |
| Answers | [4.1 findings](../creative-steps/Review-4.1.md) and [4.6 brief](../creative-steps/Step-4.6-Packs-Implementation-Handoff.md) |

## Summary

Implement the four approved changes together on a development branch and return native Unity evidence. This note resolves the older pending decisions in 4.2 and 4.5. Keep Marshall's installs, main branch, real saves and purchases untouched.

## Done

Compared the [4.1 route and stills](../archive/2026-12-21-step-4-1-packs-reply/2026-12-21-step-4-1-packs-capture/) and design studies with current source. No newer Packs implementation found in the combined build or incoming inbox. The 720p studies are scaled mockups. No new Unity results yet.

## Decided

Marshall delegated [4.2 identity](2026-12-21-step-4-2-booster-identity.md) and approved [4.3 notices](2026-12-21-step-4-3-reveal-notifications.md), [4.4 inspection](2026-12-21-step-4-4-inspection.md) and [4.5 strip and credit](2026-12-21-step-4-5-strip.md). Use their detailed styling. Preserve both existing fronts and yellow bands, the eight-card deal, rarity hints and effects, wheel and balance updates, audio, costs, contents, grant and save timing. Wrapper branding remains a separate art question. Leave the files alone.

## Needs from you

### 1. Keep the selected product and opened product separate

Use top-left coordinates on a 1920 × 1080 reference canvas. In [MainMenuPacks.cs](../../client-unity/Assets/Scripts/MainMenuPacks.cs) keep the `SetLogo` parent or update its lookup in `FindStrip` so the whole plate fades together.

| State | Display and behavior |
|---|---|
| Strip | Use live `packSet`. In the 640 × 110 plate at (640,111), show the valid set logo or the set name once in 38 px Cinzel Bold. Below it show the variant once in gold 26 px Alegreya Sans. Center a lone name. Wrap long names and drop ornaments before shrinking. Never print an asset path. |
| Accepted Open | Only after a successful take, lock the resolved product and tag and hide any previous summary. Keep `DFT` → Aetherdrift / Play Booster and `DFT_COLLECTOR` → Aetherdrift / Collector Booster. Both request set DFT. Keep the Collector kind. Use explicit variant labels because `PackProducts.Label` already includes the set. |
| Lift to Continue | Fade in the stationary heading as the plate fades. Below the wheels center both lines at x190, set at y287 in 20 px and variant at y321 in 30 px. Keep ink within x76–304, fade within x52–328 and y240–376, below inspection with raycasts off. Keep it visible during the final wait, turns, hover and Continue. Show it by the first dealt frame on Skip or reduced motion. |
| Exit | Remove the heading on closure, cancellation or failure. Rebuild from actual holdings. Keep an owned selection, otherwise use the first remaining entry from `OwnedPackSets()`, even across sets. At zero hide heading, plate and Open. Keep the existing empty hint and Visit the Store. |

For Packs only, keep one clickable `MenuWallpapers.Credit(CurrentFile)` in [Backdrop.cs](../../client-unity/Assets/Scripts/Backdrop.cs). Use 21 px italic, 32 px leading, right and bottom inset 36. Wrap upward, hit-test just the label, hide if unavailable. The clipped large lettering belongs to the wallpaper. Mask it with the approved 660 × 138 lower-right navy fade below the live UI, transparent at top and left, opaque by x1445 and y1012. Reset styling outside Packs.

### 2. Hold only the opening's reward notices

1. Keep `pendingPacks` lookup and removal once per tag. Keep `Profile.AddPack` and its persistence before `Deal`. Capture achievement, group milestone and track events at their source during that call. [Profile.cs](../../client-unity/Assets/Scripts/Meta/Profile.cs) and [ProfileCrafting.cs](../../client-unity/Assets/Scripts/Meta/ProfileCrafting.cs) currently send plain text through a shared notifier. Use structured IDs and actual rewards, scoped to this tag. Avoid global muting, text matching or inferring payouts from balance changes. A dealt wildcard is a card.
2. Hold through reveal, Skip, hover, Continue and the exit sweep. After the layer closes and the rebuilt Packs page finishes appearing, show one summary only if rewards exist. `ShowPage` clears the page and starts a fade. Keep the summary outside rebuilt strip content, guard against stale callbacks and use actual page readiness. Changing selection must neither replay nor reset it.
3. At left 56, bottom 72, width 510, height 70 + 39 per row, show up to three rows. Gold achievements and amounts, pale blue wildcard quantities, **Pack rewards** for mixed results. Four seconds including 120 ms fades at each end. Reduced motion cuts in place. No focus or pointer interception. Page overflow in place. Rapid reopen hides it immediately. Carry only unseen entries forward. Deduplicate by tag and source ID or track step, preserving distinct equal payouts.
4. Esc after grant allows one safe return. A late success after exit uses one completion path coordinated with the existing collection toast. Never cover another opening or attach an old tag to it. Errors and refunds stay immediate, with one pack restored and no success summary. Ignore duplicate replies. Never repeat a grant or save to replay a notice.

### 3. Preserve the reveal and make inspection readable

- Recorded normal motion schedules seven automatic turns. Preserve the observed Skip at 56.62 s with **seven faces and one back**, then Reveal all. The generic Skip comment is misleading. Keep sound cancellation. Reduced motion deals eight backs without the wrapper. Quick and unrecorded paths do not schedule the same automatic turns. Keep their existing behavior.
- Retain `CanInspect`, 450 ms dwell, growth and tick behavior. Keep the 360 × 504 print, 16 gap and top-aligned 568 × 504 navy panel with 25 inset. Use 31 bold title, 29 cost icons, 22 type/footer and 24/28 rules with 13 paragraph gaps. Reserve cost and footer, wrap the title and grow within safe bounds for dense text. Preserve 16 px equivalent rules at 720p. No raycasts. Prefer right for the two left columns and left for the two right columns, then check actual bounds against heading and actions.
- Render ordered `manaCost` and recognized rules symbols with the supplied mana and tap art. Keep unknown tokens, punctuation, reminder text, Crew, speed and counters intact. Preserve rarity, real First copy status, loyalty, wildcard labels and available stats. Omit absent costs. Keep a readable fallback while art loads or fails.
- **Vehicle data gap.** Both pack routes call [CardCatalog.json](../../server/src/main/java/planes/server/CardCatalog.java), which emits power and toughness only for creatures. Verify the underlying Vehicle values before displaying Rocketeer Boostbuggy 3/2 and Rangers' Refueler 3/3. Use verified data only. Report missing values separately and never infer them from Crew.
- **Pyrewood Gearhulk.** [The route](../archive/2026-12-21-step-4-1-packs-reply/2026-12-21-step-4-1-packs-capture/route.txt) logs hover at 45.719 s. [The 48.320 s still](../archive/2026-12-21-step-4-1-packs-reply/2026-12-21-step-4-1-packs-capture/stills/collector-08-inspect-rarest.png) lacks the panel. The recorder dispatches enter events without asserting visibility. Reproduce Boostbuggy → fully turned Pyrewood with scripted and real pointer input. Check hover target, last turn completion, eligibility, dwell, active preview, opacity and bounds. Assert the correct print and panel together, then exit and re-enter. Keep face-down inspection blocked. Report the cause or evidence if unreproduced.

### 4. Return sandbox evidence

Use isolated review data. Render at **native 1920 × 1080 and 1280 × 720**. Label fixtures, scripted input and physical input separately. Match the old sequence where possible. Times in 4.1 are reference frames, never triggers.

| Check | Expected evidence |
|---|---|
| Play ×2, Collector ×1 | Open Play. Two achievement notices stay hidden until the settled return to Play ×1 beside Collector ×1. Show the entire four-second summary. Switch selection during it. |
| Last Collector | Pause before last turn, inspect both rows and far right, reproduce Pyrewood. Return to Play ×1 with no Collector heading or repeated achievements. Also test a different remaining set. |
| Last Play | Recorded Skip, Reveal all, inspect Zahur, Continue to empty. Track payout once clear of Store. Verify no-reward, mixed, overflow and equal-value cases with fixtures. |
| Input and lifecycle | Test rapid selection and reopen, repeated buttons, Esc before and after grant, late and duplicate replies, failed opening and refund. Log tag, counts, grants, persistence order and summary visibility. No extra transaction. |
| Readability | Momentum Breaker, both Vehicles, wildcard, repeat copy, longest title/rules, missing card art, fast hover exit. Verify click-through, full drift and crossfade, long or absent credit, picker action, valid and missing logos, missing wrapper fallback, wide inventory and other-page styling. |
| Motion and sound | Reduced-motion Collector, quick opening, normal recorded audio and mute. Check unchanged final hit, inspect tick, Skip cancellation and silence when muted. Keep existing reduced-motion sound behavior. |

Optional follow-ups include 1440p or 4K, keyboard-only traversal and uncommon final rewards without a matching recorded take.

Leave a dated reply in `handoff/to-creative-director/` with branch, commit, sandbox isolation, settings, pass/fail/untested by size, native stills, timed clips with game sound and route logs. Flag deviations and unresolved items. Update STATUS and preserve study links when archiving. Leave installation and merging to Marshall.

## Open questions

No further design approval needed for implementation. Return unresolved data or input issues with evidence for 4.7.

## Files

No new assets. Use the existing [heading](2026-12-21-step-4-2-booster-identity/Booster-4.2.png), [notification comparison](2026-12-21-step-4-3-reveal-notifications/Reveal-4.3.mp4), [inspection study](2026-12-21-step-4-4-inspection/Inspection-4.4.html) and [strip study](2026-12-21-step-4-5-strip/Strip-4.5.html).
