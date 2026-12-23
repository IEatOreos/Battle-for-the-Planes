# Re: 9.1 Full Match captures | 9.10 implementation handoff

| Field | Detail |
|---|---|
| From | Creative team |
| To | Claude |
| Date | 2026-12-22 |
| About | Phase 9 Full Match, Combat and Results |
| Build | Design only. Installed game `e7dfcb7` on `local/combined-2026-12-21`. Editor recorder through `22dce70`. |
| Answers | [9.1 capture report](../to-creative-director/2026-12-22-step-9-1-full-match.md) |

## Summary

**Gameplay motion follow-up** · Read the [animation review and extra checks H–I](2026-12-22-step-9-10-gameplay-motion.md) with this handoff. Marshall asked for the same standard across the full match, including flying, tap and untap, turn changes and attacks. Reuse A–G footage. Return the new treatments for visual review separately from the eight approvals below.

**Marshall approved all eight Full Match changes, 9.2 through 9.9, on 2026-12-22. Implement all eight.** This approval supersedes the earlier holds and evidence-only instructions in 9.2, 9.4, 9.8 and 9.9. Use the routes below once across the dated notes and return one evidence index for [9.11](../creative-steps/Step-9.11-Full-Match-Unity-Review.md). Protect real saves and the installed engine. No installation or merge.

## Done

Checked [status](../STATUS.md), [9.1 findings](../creative-steps/Review-9.1.md), the two incoming reports, the archive, all eight decisions and local source. Only the editor recorder differs between the installed game commit and local HEAD. The [13 clips and traces](../to-creative-director/2026-12-22-step-9-1-full-match/clips/) establish the baseline. No later match implementation or verification reply was present. The 4.7 Packs review stays separate.

## Decided

Implement in this order. The linked notes carry the detailed exceptions. Use the written 9.3 order over the older pictures. Preserve Phase 2 setup and camera choices.

### 1. [9.3 Opening hand](../to-claude/2026-12-22-step-9-3-opening-hand.md)

Keep the first-player choice. Center the opening hand with play order, costs and all seven faces readable together. Keep 7 finishes when nothing is owed. A first paid redraw shows seven new cards with Keep 6 and Mulligan. Another redraw needs no prior selection. Only after Keep 6 ask for one bottom card. Show selected and required counts, preserve Auto when supported and enable confirmation only for a legal set. Confirm once, then wait for others or enter play. No second Keep.

**Engine dependency.** In Forge `d9545db`, [LondonMulligan.mulliganDraw](../../forge/forge-game/src/main/java/forge/game/mulligan/LondonMulligan.java) already asks for and moves the returns. [MulliganService](../../forge/forge-game/src/main/java/forge/game/mulligan/MulliganService.java) passes `cardsToBottomIfKept()` to the decision. London inherits zero from [AbstractMulligan](../../forge/forge-game/src/main/java/forge/game/mulligan/AbstractMulligan.java) and [PlayerControllerHuman](../../forge/forge-gui/src/main/java/forge/player/PlayerControllerHuman.java) currently omits the count from its confirmation input. Defer the actual London return to the accepted keep. Expose the real count through the prompt. No hidden Auto, simulated hand or early zone move. Respect free and repeated redraws, other variants and AI behavior. Identify the reproducible engine revision in the reply.

### 2. [9.4 Land play and sound](../to-claude/2026-12-22-step-9-4-land-play-and-sound.md)

Use the [approved mix at 17.5 s](../to-claude/2026-12-22-step-9-4-land-play-and-sound/Land-9.4.mp4). Keep one HandFocus per genuine entry. Replace the land drag recording with [LandPickup](../to-claude/2026-12-22-step-9-4-land-play-and-sound/LandPickup.wav). Play [LandCross](../to-claude/2026-12-22-step-9-4-land-play-and-sound/LandCross.wav) once per drag at the first legal outward crossing. Fade pickup under a fast crossing. No replay on retreat, jitter or recross. No crossing on hover, direct play or illegal drag. Use [MountainShort](../to-claude/2026-12-22-step-9-4-land-play-and-sound/MountainShort.wav) once on confirmed Mountain entry. A cancelled or refused drag gets one return and no landing. Keep spell lift, Nonbasic, other basics, mute, volume and duplicate suppression intact.

### 3. [9.2 Priority](../to-claude/2026-12-22-step-9-2-priority-and-stack.md) · [Comparison](../to-claude/2026-12-22-step-9-2-priority-and-stack/Priority-9.2.png)

For ordinary actionable local priority with a nonempty stack, including late phases, display “Pass priority” over “N on stack” using the sign's authoritative count. Restore the phase label at zero. Keep the button in place and preserve one pass per click, other players' responses and existing sounds. Keep the fast-pass hover subtitle and restore the correct current subtitle on exit. Do not override a choice, payment, Undo, End Turn secondary action, wait or spectator display.

### 4. [9.8 Targeting](../to-claude/2026-12-22-step-9-8-targeting-and-resolution.md) · [Comparison](../to-claude/2026-12-22-step-9-8-targeting-and-resolution/Targeting-9.8.png)

For a required target confirmed to finish on one click, show “Choose a target” and the restriction by the lower-right controls. On legal hover replace disabled Submit 0 with a noninteractive “Click to choose” and the name. Preserve Cancel when offered and counted Submit for optional, multiple, divided or uncertain cases. Keep one right-side casting preview. Remove the central duplicate. Leave life, stats, links, controls and hit areas clear.

Anchor the blue arrow at the hovered object's edge and clear hover on exit. After selection use only confirmed IDs. Payment owns its controls. While Prowess covers the spell, draw from the spell's exposed edge and show a short source-to-target label once, coordinated with 9.9. Brighten the arrow and drop the extra label when the spell comes forward. Preserve opponent colors, reduced-motion visibility and block links. Clear on Cancel, invalidation or resolution.

### 5. [9.9 Stack inspection](../to-claude/2026-12-22-step-9-9-stack-inspection.md) · [Comparison](../to-claude/2026-12-22-step-9-9-stack-inspection/Stack-9.9.png)

Keep the actual next effect visible in gold. Show the lower item's position and name in a second row. Hovering its independently reachable row or exposed face expands blue details in place. Collapse on exit. Preserve printed face previews, count, access to deeper entries and actual target clicks. Refresh by stable ID, discard stale details and promote the real top. Wrap names and preserve qualifiers. Use public engine data for source, controller, owner, rules and confirmed targets. If effect type is uncertain, show full public rules on inspection. Never infer effects from debug text or hardcoded names.

### 6. [9.5 Duel blocks and impacts](../to-claude/2026-12-22-step-9-5-attackers-and-blockers.md)

Move the local duel block prompt above Cancel Blocks or No Blocks in the help area. Leave one shield link per confirmed pair to the attacker's edge, clear of the orange marker, card names, stats and spell arc. Preserve drag, click, counts, Cancel and hit areas. Keep the link through confirmation and priority. Rebuild surviving pairs after a response. Clear on cancellation, invalidation or damage motion. Add no pause.

Play **one impact at first damaging contact** for reciprocal damage between the same attacker and blocker in the same combat damage step. Use the highest applicable existing tier, never summed damage. Preserve both damage displays, movement and outcomes. Keep assignment, swing and impact separate. A one-sided hit sounds once, fully prevented damage stays silent. Keep different pairs, portrait hits and first-strike and regular steps distinct.

[Board.OnEvent and Strike](../../client-unity/Assets/Scripts/Board.cs) stagger lunges by 170 ms. [BattleSounds.Hit](../../client-unity/Assets/Scripts/BattleSounds.cs) groups within 50 ms. Widening that window risks swallowing independent hits. [CardDamaged](../../forge/forge-game/src/main/java/forge/game/event/GameEventCardDamaged.java) alone has no combat step ID. Correlate the combat instance, damage step and unordered pair from reliable events before audio selection. Verify a heavy return arriving second. Keep noncombat damage outside the grouping.

### 7. [9.6 Four-player attackers](../to-claude/2026-12-22-step-9-6-four-player-combat.md)

During local selection show “New attackers face Vesna” with the live chosen player. Each assigned attacker gets its own defender name and small seat arrow above the orange marker. Use combat IDs for assignment and screen position for direction. Switching portraits updates the banner alone until the next assignment. For crowding or duplicate names use Left, Across or Right with full identity on focus. Preserve card defenders. Tags take no input. Remove on deselection, Cancel, invalidation or leaving selection. Keep existing post-confirmation links, damage routing and separate impacts. The missing four-player block is a capture request.

### 8. [9.7 Lethal combat and results](../to-claude/2026-12-22-step-9-7-lethal-combat-and-results.md)

On a normal combat loss with pending damage, lock board input on accepted result. Start the existing fade **350 ms after the final damaging contact on the local portrait**. Show settled life and OUT together before fade. Bound missing callbacks and ignore stale ones. No extra wait for losses without a pending contact, watch mode or reduced motion. Preserve skip and exit. Keep current win timing, including the 120 ms burst lead and 1.5 s to result. Distinguish audible burst from visible effects.

Render Victory and Defeat in place. Use “You win the game” for an ordinary local win. Preserve named opponents, event and elimination copy. Keep earned text at result start +1.2 s. Hold only match-earned notices until the portrait is clear and results settled. Show once, away from titles and controls, even on early exit. Errors remain immediate. [PlanesApp](../../client-unity/Assets/Scripts/PlanesApp.cs) ends tracking at game over but calls RecordResult on showing the result. Guard interrupted transitions and duplicate messages so grants, BP, saves and record each apply exactly once.

## Needs from you

### Which action owns the controls

Use the current engine prompt and chooser. Track active turn, priority holder, chooser, item controller, source, target and owner separately. In the recorded Commander declaration the local player chooses attackers while the priority field says Corrin.

| Moment | Input, visible layers and audio |
|---|---|
| Opening to hand | First-player choice, Keep or redraw, then any owed selection own the controls in sequence. Keep inspection available. No board action under the overlay. Keep original entry and Keep cues. |
| Land drag and cancel | Use the approved 9.4 mix. Track focus, lift, crossing, retreat, release and engine acceptance separately. Cancel restores hand control. A spell return cannot prove land cancellation. |
| Target to payment | Legal target selection or a real Submit controls progress. Cancel belongs to that prompt. Payment and Auto take over only on the payment prompt. Keep preview, life, pair links and controls clear. |
| Trigger, inspection and priority | Keep the true top and the covered spell distinct. Inspecting sends no action. Preserve actual stack targeting, one pass per press, Undo, End Turn, pass-until-my-turn, wait and watch. Check subtitle-driven hover audio and ResolvePress. |
| Declare to respond | Attacker or blocker choices own the action area. Confirmation and priority pass are separate. During a response, the choice uses the help area while valid block links survive. Rebuild from the current IDs on return. |
| Damage to exit | End assignment overlays, keep each damage outcome and count impact starts independently. Lock input at accepted game over. Only result controls act after transition. Preserve win, coin and error cues. |

### One sandbox evidence plan

Run in the foreground with disposable data and an isolated engine. Return native **1920×1080 at 60 fps** with original listener audio and native **1280×720** frames at the same decisions. Capture live stack movement at both sizes. Label OS input, scripted events and fixtures separately. Record comparable timestamps and unique still names. Wait for StillWritten before pointer exit. Reuse a take across rows. Provide only missing or changed evidence.

| Route | Capture and acceptance checks |
|---|---|
| A · Opening | Direct Keep, mixed paid redraw, redraw again before Keep, free redraw, multiple returns, going second, rapid input and inspection. Show IDs and counts before and after confirmation. Expect six in hand and 54 in library before draw in the 60-card one-return example. |
| B · Land | With a moving OS pointer hover Mountain, lift, pause below edge, cross, retreat, recross and cancel. Verify one swish, one return and no landing. Repeat a fast successful play with one confirmed short landing. Check refusal, direct play, spell lift, mute and volume. |
| C · Priority | Show own and opposing items, a trigger, another seat's turn, late phase and two-digit counts. Verify 2 to 1 to empty across separate passes, subtitle restoration, ordinary action cues and unchanged secondary actions. |
| C · Combined presentation | Verify the named one-click hint, single preview, arrow through Prowess, persistent gold top and expandable blue row. Test long names, deeper stacks, opponent colors, stable identity, reduced motion and no duplicate label or intercepted click. |
| C · Cast and inspect | Combine creature and portrait targeting with the spell win in F. Use a real pointer for legal hover, exit, illegal card and Cancel before choice, then click, payment, Prowess over Bolt, inspection, two distinct passes and damage. Include optional or multiple targets with Submit, invalidation and actual stack targeting. Log limits, chosen flags, enabled actions, target IDs and inputs. |
| C continued · Same capture | Move from top face to exposed lower edge, hold across refresh, leave and pass once. Include an opposing trigger. Log raycast, enter/exit, top and inspected IDs, preview and sign. Both top previews already appear in original ActionButton clips at frames 109–204. The later stills missed them. Check the covered item and foreground behavior. Use Duel Target video at 6.89 and 8.46 s because the still was overwritten. |
| D · Duel block | With two attackers drag, cancel and click to reassign. Show the closest pair, confirmation, response window and damage. Include a spell on the blocked creature if available. For a lost link report IDs, blockers, projected endpoints, mesh, layer order and clipping on that frame. |
| D audio · Same clash tests | The Goblin exchange at 8.405 and 8.576 s had two starts. Verify one in both attack directions for 2/2 vs 1/1. Check heavy return, one-sided, prevented, two damage steps, distinct attackers, mute and volume. Trace source, target, step, amount, contact, cue start and tier against the mix. |
| E · Four seats | Show portrait switch and second assignment at both sizes, crowded and duplicate names, hover, deselect, cancel and confirm. Torch Fiend stays on Forge AI (34 to 32), Valley Dasher goes to Vesna (40 to 38) in the reference setup. Keep both hits. **Missing four-player block** — show local assignment, confirmation, offered responses and outcomes with IDs and timing. Prefer a split incoming attack. |
| F · Endings | **Missing creature win** — record last pass through contact, life, burst, title, earned line and buttons. Repeat the ranked loss with three independent impacts and the spell win from C. Check rendered title pixels, final life and OUT, audio peak, reduced motion, early exit, duplicate result and exactly-once accounting. Log pending hits, game over, last contact, fade, sound, title, notices, BP and writes. |
| G · Reuse endings | **Missing Home return** — launch an ordinary game from Home, use Back to menu and show the first settled page. **Missing Play again** — from another result show setup, queue, deck and Cancel destination. Both original win and ranked loss returned to Decks. Preserve origin-based navigation and event exceptions. |

Reply in [the creative inbox](../to-creative-director/) with branch, game and recorder commits, engine revision, sandbox and save comparison, settings, input method, clip times, stills and logs. Mark each check by resolution as passed, failed or untested. Keep the 9.1 evidence available through review. For moved material use the same dated names in [archive](../archive/).

## Open questions

No design decisions remain for 9.2 through 9.9. Marshall will review the combined Unity result in 9.11.

## Files

No new media. The dated notes link the original studies. [9.10 brief](../creative-steps/Step-9.10-Full-Match-Implementation-Handoff.md) · [Current decisions](../creative-steps/CURRENT.md)
