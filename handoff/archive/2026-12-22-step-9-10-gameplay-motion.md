# Phase 9 | Gameplay motion review

| Field | Detail |
|---|---|
| From | Creative team |
| To | Claude |
| Date | 2026-12-22 |
| About | 9.10 supplement for the full match, from dealing to leaving the table |
| Build | Design only. Game code e7dfcb7, capture tools through 22dce70 |
| Answers | Marshall’s request to review all gameplay movement, especially flying, turning and attacking. Read with [9.10](2026-12-22-step-9-10-full-match-implementation.md). |

## Summary

**The current build does not yet meet one consistent standard.** The single attacker has a convincing windup, contact and return. Flying lacks a live presentation state, the selection banner can obscure a creature, and a defeated blocker can disappear without a readable exit. Keep the good attack timing. Bring the quieter actions up to the same standard.

[Watch the 32-second motion review](2026-12-22-step-9-10-gameplay-motion/Gameplay-Motion-9.10.mp4) · [Original Unity clips with audio and logs](../to-creative-director/2026-12-22-step-9-1-full-match/clips/) · [9.11 review](../creative-steps/Step-9.11-Full-Match-Unity-Review.md)

## Done

Compared the supplied recording, native Unity footage, event traces and current presentation code. The first shot uses Marshall’s December 12 recording ending in `15.16.03.11.mp4`. All other shots show the 9.1 Unity baseline. The reel uses crops, captions and slow motion, with sound removed. Use the originals for measurements and sound. No new Unity build was tested.

| Reel | What to look for | Finding at source speed |
|---|---|---|
| 00:00 | Two flying creatures beside grounded cards | Reference 02:15–02:21. The upper cards move subtly above separated shadows. The grounded row stays seated. A small wing mark remains readable. |
| 00:06 | Corrin’s Serra Ascendant | Four-Priority at 4.42–9.25 s. At 40 life the 1/1 resolves as a 6/6. It should also have flying. There is no clear airborne pose or marker. |
| 00:11 | Choosing Monastery Swiftspear | Duel-Attack at 2.12–3.00 s. The lift and warm selection edge work. “Choose attackers” crosses the name even after the preview closes. |
| 00:14.2 | Tap, strike and recovery | Duel-Attack at 5.12–6.20 s. The portrait flashes and −1 appears at 5.533 s. Life reads 19 at 5.550 s. The card returns at an angle with a tap mark. Keep that contact. |
| 00:19.2 | Block and casualty | Duel-Block at 7.80–9.00 s. The two hit onsets measured in 9.5 are 171 ms apart. The Goblin is still on the field at 8.833 s and gone by 8.945 s. The graveyard already shows it during recovery. |
| 00:24 | Two attackers, separate defenders | Four-Attack-Confirm at 2.317 and 2.500 s. Two different portraits take damage. Keep both contacts and both sounds. |
| 00:29.2 | End Turn | Duel-Attack at 7.00 s. By 7.20 s the opposing play is under way. The phase strip animates, but attention has little time to move from controls to the new player. |

## Decided

Marshall approved **9.2–9.9**. Preserve all eight decisions and their acceptance tests. His follow-up adds a review of movement throughout play. The measurements below for **new** effects are creative starting points to demonstrate in the sandbox. They have not received a separate visual sign-off.

A player should be able to tell **what moved, why it moved, and what changed** with sound off. At rest they should still be able to read flight, readiness, controller, target and damage. Motion must never change a legal choice, invent a combat outcome or add a wait before input.

## Needs from you

### 1. Make flight visible throughout the creature’s life

- **Read the current ability.** [StateSerializer](../../server/src/main/java/planes/server/StateSerializer.java) sends tapped, sick, attacking and blocking states. The visible battlefield payload lacks a live flying flag. [CardView](../../forge/forge-game/src/main/java/forge/game/card/CardView.java) exposes `CardStateView.hasKeyword(Keyword)`. Verify the current state against Forge, including continuous effects. Send only the public result for a battlefield creature. Never infer flight from name, art or printed rules. A spell granting flight and a creature with reach remain grounded. Preserve hidden information, including alternate faces.
- **Enter and idle.** Ease into a raised pose over roughly 200 ms. At 1080p on a normal duel piece, start with 6–9 px of visible separation from a soft table shadow and a slow ±2 px vertical drift over 2.6–3.4 s. Scale to the seat and card. Offset cycles by stable object identity. Use a small original wing indicator away from the name, power, counters and tap mark. Give grounded cards a close contact shadow. Avoid a looping sound or constant particle spray.
- **Gain, lose and transform.** Lift on a confirmed gain. Lower smoothly to the existing position in about 180 ms on loss. Reverse from the current height when the status changes mid-motion. Refresh the wing mark immediately. A redraw of the same state must never restart the cycle. Split different flight states in [Pieces.StackKey](../../client-unity/Assets/Scripts/Pieces.cs) before grouping identical tokens.
- **Hover and tap.** Leave the selection area fixed. Only the visible card moves at idle. Keep the wing and tap marks independently legible. A tapped flier stays aloft. Dampen the drift during inspection and targeting. Hold the pointer still at the edge for two cycles and check for repeated focus, preview flicker or moving arrow endpoints.
- **Attack and block.** Start the attack from the current elevation. Pause the idle cycle, tip toward the actual defender, sweep down into contact, then climb back to the correct tapped or untapped pose. A grounded blocker with reach can intercept without acquiring a flight state. Avoid adding idle lift, pointer lift and lunge height at full strength together. Respect ability loss, removal and changes of control during recovery.
- **Prove it.** Reuse [Serra Ascendant](../../forge/forge-gui/res/cardsfolder/s/serra_ascendant.txt) at 29 → 30 → 29 life. Expect 1/1 grounded → 6/6 flying → 1/1 grounded absent other effects. Also show two identical tokens with flight granted to only one, a printed flier losing abilities, an opponent’s flier and a concealed card. Compare normal and reduced motion.

### 2. Give turning, tapping and untapping distinct meanings

| Action | Existing behavior | Target for review |
|---|---|---|
| Select, deselect, cancel | [Board](../../client-unity/Assets/Scripts/Board.cs) advances combatants and raises them. [CardWidget](../../client-unity/Assets/Scripts/CardWidget.cs) springs into a forward tilt. | Keep the immediate lift. Clear the entire moving card, including its name, with the same safe prompt placement used for blocks. Preserve 9.6 defender names. Cancel returns to the previous legal pose with no false tap or hit. |
| Tap a land, creature or artifact | The usual piece leans −13°, dims to 52% brightness and shows a tap mark. A full card in the piece row uses −20°. The full-card row uses −90°. | Preserve each layout. Rotate around the card center relative to its seat, settle the shadow and shade together, keep stats upright enough to read. For Normal speed aim for a clear change in the first 100 ms and settlement around 250 ms. A cost paid outside combat gets no attack lunge. |
| Attack without tapping | Untapped attackers can lean −6° independently of the tap state. | Vigilance gets the same commitment and impact. Finish ready, without the tap mark. A tapped creature that gains vigilance remains tapped until a real untap. |
| Untap and refresh | Target rotation and shading interpolate when state changes. | Reverse from the actual angle. Let the whole ready group settle together in roughly 200–260 ms. Exclude permanents that remain tapped. Do not create a long cascade or a sound for every land. Include untap during an opponent’s turn and undo of a mana payment. |
| Change active player | Turn text updates, [phase emblems](../../client-unity/Assets/Scripts/PhaseTrack.cs) pulse and turn audio exists. Board requests the active portrait glow only in multiplayer. | Guide the eye with one short rim sweep on the incoming portrait and a matching name/turn emphasis for about 450–650 ms, including duels. Keep phase and priority distinct. Let untap, draw and play proceed immediately. No full-screen interruption. Test an extra turn for the same player and a priority pass with no turn change. |

### 3. Keep the attack readable from commitment through cleanup

1. **Load and contact.** Preserve the current 160 ms windup, contact at 300 ms and return by 640 ms from lunge start. Keep the existing 170 ms spacing for independent attackers when possible. Confirm the leading edge reaches the intended creature or portrait rim in every seat. Match impact light, number and life plate within one rendered frame of contact at 60 fps. Use the original mix to check sound timing.
2. **Block.** Keep the shield link through priority. Give the pair one shared contact point with a short recoil for each participant. Preserve both damage numbers and the 9.5 single impact per reciprocal pair per damage step. A non-damaging block can brace without a manufactured hit. Preserve separate first strike, regular damage, multiple blockers and different victims. Test prevention, protection, removal before damage and a spell during combat.
3. **Check split hits.** The current `Lunge` can append callbacks to a swing already in flight while retaining its first destination. Check trample through a blocker, two blockers and a second damage step. Each real recipient needs a visible contact or follow-through at its own location. Use the underlying damage events. Never infer combat solely from two cards being in combat.
4. **Recover or leave.** Survivors return to the correct slot and orientation. After a lethal contact, let the defeated card lose height and fade toward its destination over about 180–250 ms. Do not let it swing home as a healthy creature and vanish. Keep actual zone counts accurate. A departing visual is noninteractive and must never duplicate an accessible card or expose hidden art.
5. **Preserve the finish.** The existing 9.7 combat loss fade begins 350 ms after the last damaging local contact. Keep win timing, OUT and settled life, delayed notices, earned line and the existing bypass cases. Do not stack another exit delay on top.

### 4. Check the rest of the match against the same standard

**Seen** means the 9.1 material shows the action. **Source** means the code provides a path, with live behavior still to verify. **Test** means evidence is missing. These are coverage labels, not pass marks. Reuse the [9.10 evidence routes A–G](2026-12-22-step-9-10-full-match-implementation.md) for all overlapping cases.

| Moment | Evidence | Acceptance check |
|---|---|---|
| Setup, versus, loading | Seen · A | A single handoff to the table. No duplicate start, flash of hidden art or obsolete overlay with art loading on or off. |
| Deal, mulligan, Keep, bottom | Seen · A | Deal into stable slots. Keep 6 follows a seven-card redraw after one paid mulligan. Then choose and confirm one return. Let the chosen card travel toward the library, with no apparent extra draw. |
| Draw, reveal, shuffle, mill | Source / test · H | New widgets can grow directly at destination. Show the correct origin and destination for actual moves. Draw toward hand, reflow once, keep opposing backs private. Group rapid draws and mills. Shuffle only when confirmed. A reveal expires cleanly. |
| Inspect, reorder, drag, cancel | Seen / test · B | One focused card rises above its neighbors. Keep a clear insertion gap. A rejected drop returns to its slot without crossing another control, duplicating a preview or playing a success sound. |
| Land and mana | Seen / test · B | Keep 9.4 focus, lift, first legal crossing, commit or cancel. Confirm that auto-pay and manual mana taps point to the correct cost. Distinguish a paid cost from an illegal attempt or undo. Check basic, nonbasic, multicolor and colorless. |
| Cast, activate, trigger, copy | Seen / test · C | Track hand or source to stack once. Keep the source in play for abilities. Separate repeated triggers by identity. A copy may resolve independently. A rejected or countered item never plays a successful arrival. |
| Priority, phase, stops and auto-pass | Seen / test · C | Use the approved count and phase restoration. The active phase stays legible without pulses. When available, test stop, fast-pass, cancel and manual response. No attack, turn cue or double command on a stack refresh. |
| Target, retarget, resolve | Seen / test · C | Preserve the 9.8 hint, legal hover and blue link. Follow moving cards and actual seats. Cover optional, multiple, changed and invalid targets. Remove stale paths. A missed target cannot receive phantom damage. |
| Stack inspection and intervening choices | Seen / test · C | Preserve 9.9 gold top and blue lower inspection. Open scry, order, mode, number, color, payment, confirmation and damage division where supported. Restore the same prompt and links. No clicks through a closing panel. |
| Summon and readiness | Source / test · H | Transfer the resolved permanent to its slot and settle once. Readiness, summoning sickness, haste and an enters-tapped condition must agree with legal actions. Avoid a brief ready flash on an unavailable creature. |
| Create tokens, copy, transform, turn face up | Test · H | Settle the first token, group the rest with a count. Preserve identity on face or art change. Use a short turn about the card’s own axis for a public face change. Never expose the reverse of hidden information. |
| Equip, attach, detach, crew, change control | Source / test · H | Attach to the correct host and keep the exposed edge inspectable. Show detachment and new control clearly. Retain the host’s tap and flight states where legal. Follow the seat change, including four-player side seats. |
| Counters, buffs, debuffs, marked damage | Source / test · H | Emphasize the changed value once for about 150 ms. Give positive, negative and damage changes readable numbers or symbols. Verify multiple counter types, end-of-turn cleanup, loyalty and temporary effects. No repeated animation on unchanged snapshots. |
| Other abilities | Test · D / H | Show persistent public state or inspection text for reach, vigilance, ward, protection, indestructible and menace. Use an event cue when first strike, double strike, deathtouch, trample, lifelink or prevention matters. Reserve continuous motion for effects with an ongoing spatial meaning such as flying. |
| Attack, defend and assign damage | Seen / test · D / E | Apply sections 1–3. Test all-attack, cancel, illegal block, two blockers, one blocker removed, unblocked, planeswalker or other legal defender, local four-player blocks and a player leaving during combat. |
| Spell hit, healing, life payment and poison | Source / test · C / H | Distinguish a directed spell hit, a positive heal and a paid cost. A payment should not look like a creature attack. Check drain, simultaneous lethal and healing, poison and commander damage. Anchor the number to the correct recipient. |
| Death, sacrifice, discard, exile, bounce | Seen / test · D / H | Show the actual destination. Death settles and fades, sacrifice withdraws, discard leaves the hand, exile separates from the graveyard and bounce returns to hand. Tokens dissipate on leaving. Handle a board wipe as a batch, not a sequence of individual waits. |
| Graveyard, exile, library and command zone | Source / test · H | Keep pile counts, visible top card and open inspection consistent. Check commander returning to command zone, recasting and visible cost change. Show only public faces. Close back to the same choice. |
| Pause, log, settings, concession and recovery | Source / test · G / I | Restore focus after viewing history or changing settings. Dismiss stale previews and drag ghosts. Cancel concession safely. On confirmed exit or engine failure, cancel remaining effects, delayed callbacks and sounds. |
| Watch and fast play | Source / test · I | Pause, 1×, 2×, 4×, stop and next game. Compress cosmetic travel under load. Never replay queued impacts over a later match, expose private hands or show local action prompts while watching. |
| Victory, defeat, draw, ranked, rewards, replay, Home | Seen / test · F / G | Verify the 9.7 ending without obscuring the last hit. Include creature win, spell win, loss, concession and a draw where available. Check rank and grants once, Play again, cancel, Home and Decks returns. |

### 5. Check clarity, accessibility and audio

- **Reduced motion.** The current battle widgets, attack, avatar effects and phase strip have no direct reduced-motion branch in the reviewed paths. Offer a steady wing indicator and raised shadow, static tap angle, a short opacity change for selection, and a target-local hit and number. Suppress continuous drift, rocking, camera shake and long travel. Keep the same result, action availability and one-shot events. Test changing the setting mid-attack.
- **Legibility.** Check both card layouts, all seats, bright and dark playmats, dense token rows, overlapping attachments and long names. Keep the hand, phase strip, portrait, stack, arrows, combat prompt and numeric badges readable together. Verify 1080p and native 720p. Check Relaxed, Normal and Fast. At low frame rates an event crossing its contact time must still fire exactly once.
- **Audio.** Preserve 9.4, 9.5 and 9.7. [BattleCues](../../client-unity/Assets/Scripts/BattleCues.cs) explicitly leaves several sounds unbound, including tap, untap, draw, death and some colors. List intentional silence separately from missing routing. Do not fill every movement with a generic click. No idle flight loop. If adding new sounds later, demonstrate one soft grouped untap and one draw in isolation first. Verify muted play, normal volume and distinct heavy and winning hits.
- **Event order.** A refresh, late art load, resize, hover or view switch must not replay a one-time event. Preserve player input while cosmetic motion finishes. Trace contact even if a card leaves before its animation completes. Capture a crowded turn and check for dropped frames, lingering effects and duplicate sounds.

### Return evidence with 9.11

| Extra route | Minimum proof to add to A–G |
|---|---|
| H · Battlefield states | Record a stationary pointer over grounded and flying neighbors for two idle cycles, gain/loss at the 30-life boundary, tap, untap, vigilance, flying attack and reach block. Include an ordinary draw and turn transition. Add short samples for the other state and zone changes above using existing captures wherever possible. |
| I · Stress and reduced motion | Repeat flight, turn, block, lethal and a dense board in reduced motion. Check fast Watch, pause and exit. Show the same outcome, no stale visuals and no duplicated sound. |

Return the game and engine revisions, input method, settings, native frames, original listener mix and timestamps. For the flight test include object ID, seat, public flying state, tapped state, current life and combat assignments. For each row indicate **passed**, **failed**, **untested** or **unsupported**, with a clip time or concise reason. Separate presentation defects from missing rules or unavailable fixtures. Keep new experiments in the sandbox and preserve saves. No install or merge.

## Open questions

No further approval is needed for the original eight decisions. Show the flight, turn emphasis and casualty treatment together before final visual sign-off. Report unavailable cases explicitly. Do not hold the approved work while gathering rare fixtures.

## Files

- [Gameplay-Motion-9.10.mp4](2026-12-22-step-9-10-gameplay-motion/Gameplay-Motion-9.10.mp4) · 32.23 s, 1280 × 868, silent comparison. Chapters 4–6 play at quarter speed.
- [Original block sound comparison](../to-claude/2026-12-22-step-9-5-attackers-and-blockers/Block-Hit-9.5.wav) · [Source review and capture index](../creative-steps/Review-9.1.md)
