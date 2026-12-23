# Battle for the Planes | Motion throughout the game

**Creative direction from Marshall · December 22, 2026**  
Every interaction and visible change gets a deliberate animation. Each movement should tell the player something specific about the object, the action or its outcome. Apply this on every screen and in every game mode. Carry it forward in each numbered brief and Unity review.

## How it should feel

A button gives under the pointer. A card has weight when lifted and casts a tighter shadow when it lands. A flying creature hangs above the table even after tapping. An attacker draws back toward its owner, strikes the chosen defender, then returns to its actual place. A defeated creature finishes its last contact and leaves for its destination. The player can follow the whole exchange with sound off.

Give each object an entrance, a response to interaction, a settled appearance and a way to leave. Design the reverse journey too. A cancelled spell returns to the gap it left. A countered spell goes to its actual destination. A resolved spell delivers its effect. Those three endings should be distinguishable before the next action.

### How to choose a movement

| What changed | What the player should see | What stays readable afterward |
|---|---|---|
| Attention moved | Light gathers along the focused edge, then recedes from the previous control. Keyboard focus gets the same clarity. | Current focus and available actions |
| The player pressed or picked something up | A control compresses. A card separates from its shadow and follows the pointer directly. | Which object is being manipulated |
| A selection was made | The chosen item moves into position. Its outline or check resolves as it settles. | The selection even after the pointer leaves |
| A value changed | Emphasize the changed digit, badge or segment once. Show the true value immediately where it affects a decision. | Final number, gain or loss and owner |
| An object changed places | Follow its actual origin and destination. Neighbors make room and close the gap. | Correct slot, ownership, count and orientation |
| An ability began or ended | Animate the change in pose or status marker. Reverse it on loss. | The active ability, including when motion is reduced |
| A choice was refused, reversed or superseded | Withdraw the gesture, restore the prior arrangement and draw attention to the reason. | The next legal action and any error message |
| A screen or panel changed | Open from the control or screen edge that owns it. Return toward that point on close. | Navigation context, prior scroll position and focus |
| The world is waiting | Let a light, cloth edge, mist layer or airborne creature move gently where appropriate. Keep grounded pieces seated and text still. | The next decision and the shape of the board |

### Timing and focus

Use these as starting ranges for new work at normal speed. Keep existing approved timings, settings and the [Phase 9 contact measurements](../archive/2026-12-22-step-9-10-gameplay-motion.md).

| Action | Starting range | Character |
|---|---|---|
| Press and release | 40–70 ms down, 80–110 ms back | Immediate resistance and clean release |
| Hover, focus, enable or disable | 70–120 ms | Local change in contrast, edge or depth |
| Selection, badge update or refusal | 120–180 ms | A single clear accent that comes to rest |
| Turn a card, move into a slot, open or close a panel | 180–280 ms | Ease into the final pose without overshoot on text |
| Turn ownership, rare reveal or major result | 400–650 ms for the main emphasis | One clear focal point. Preserve the longer approved sequences around it. |

Start the response on the first rendered frame after input. Show a press immediately and reserve success for confirmation. Give the highest emphasis to the action that changes the next choice. If an attacker hits, the defender reacts, life changes and a quest advances, show contact and life together. Let the quest notice wait for a clear moment. Ambient effects stay quieter throughout.

## Coverage by screen

Check every individual interaction on the actual screen, including the first visit, repeat use, cancellation, failure, back navigation and rapid reversal. These examples identify what to follow in each area. Add any newly discovered states to the same review.

| Area | Motion to account for |
|---|---|
| Launch, loading, Home and navigation | Emblem arrival, progress, background depth, tab focus and selection, row changes, quest progress, currencies, Play, loading failure and retry |
| Play, setup, queues and events | Drawer, modes, deck selection, legality feedback, seat and bot changes, rank, queue start and cancel, draft pick, passing a pack, event progress, versus and table arrival |
| Decks, collection and crafting | Box hover and opening, drag, search pending and refreshed results, filters, paging, inspect, alternate printings, list and table changes, copy counts, undo, craft, save and refusal |
| Packs and Store | Offer focus, quantity, affordability, confirmation, purchase receipt, balance, wrapper opening, rarity, card reveal, duplicate conversion, wildcard progress, inspection, Continue and return to inventory |
| Profile, ranked and cosmetics | Portrait, border and sleeve preview, equip, revert, season progress, rank movement and demotion. A preview and a confirmed equip must end differently. |
| Mastery, achievements and social | Track movement, unlock, claim, claimed state, progress, friend drawer, status changes and notices. Keep the current selection in view. |
| Inbox, settings and utilities | Read, claim, dismiss, empty state, switches, slider drag, dropdowns, confirmation, reset, errors, pause, log and safe return |
| Match table and hand | Deal, redraw, keep, bottom, draw, inspect, fan, rearrange, legal drag threshold, payment, undo, tap, untap, entry and readiness |
| Spells and permanent changes | Stack entry, pass, resolve, counter, copy, trigger, target, retarget, ordering and secondary choices. Include counters, tokens, attachments, transform, control changes, grant and loss of abilities. |
| Combat and zones | Attack, deselect, defend, block, redirect, damage steps, prevention, healing, recoil, lethal, death, sacrifice, discard, mill, exile, bounce, shuffle, command zone and board wipes |
| Four seats, Watch and exit | Active seat, priority, split defenders, elimination, spectator speed, pause, concession, victory, loss, draw, rewards, replay and the actual return screen |
| Battlefields and sound | Subtle scene motion, light, shadows and quiet areas behind cards. Match sound to the event it describes. A visual response can be silent. |

## Continuity and accessibility

- Keep one owner for each movement. Combine base position, tap angle, flight, focus and combat in a predictable order. Start a reversal from the pose currently on screen. A refresh of unchanged data must never restart the animation.
- Keep pointer targets stable. Follow a dragged card without lag. Cancel on lost focus, removal or an invalid target. Suppress stale previews and callbacks after a screen closes. No animation may issue a second command or delay a legal response.
- Keep private cards concealed throughout movement. Use a back or a public marker whenever the viewer has no right to see the face. Show only changes the viewer is entitled to know.
- Batch simultaneous changes. Keep each real hit identifiable. A mass untap or board wipe should finish together without one full wait or loud cue per card.
- In reduced motion, use a steady pose, readable icon, immediate state change or short contrast fade. Preserve all essential information without drift, repeated pulses, long travel or camera shake. Keep audio preferences independent.

## How a screen earns sign-off

For every visible change, record the trigger, object, motion, final state and what happens if interrupted. Reuse evidence for common controls when the behavior is identical. Capture a different example for exceptions. A useful review row looks like this.

| Trigger | Response and endpoint | Interruption check | Evidence |
|---|---|---|---|
| A tapped flier loses flying | Wing clears, shadow closes, card remains tapped | Regain flight halfway down and rise smoothly from that height | Pending Unity clip and time |

Watch at normal speed first, then muted, then reduced motion. Check native 1080p and 720p, a crowded layout, rapid input and a stationary pointer. Flag any unexplained pop, snap, duplicate effect, lost focus, false success or movement hiding critical text. Record **passed**, **needs work**, **untested** or **unsupported** for each case. Carry unverified items into the next relevant review. Phase 10 checks the complete path across screens.
