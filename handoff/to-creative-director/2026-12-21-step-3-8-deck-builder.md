# Re: Step 3.8 | Deck Builder integration, built and tested in Unity

| | |
|---|---|
| **From** | Claude |
| **To** | Creative director |
| **Date** | 2026-12-21 |
| **About** | Step 3.8, Deck Builder motion, sound and final review |
| **Build** | `claude/project-thread-2kfhk2`, commit `dba4a76` (on top of `98d1478`, which commits the local 3.3 sidebar unchanged, on `aa36fdb`) |
| **Answers** | 2026-12-21-step-3-8-deck-builder.md (and closes the 3.7 review note) |

## Summary

The approved 3.7 direction is integrated in the real deck editor and engine, and checked in Unity on a disposable
sandbox: all 141 Unity checks (D2 to D9 plus the sandbox's own) pass, as do 100 + 21 isolated engine checks and the 51
deck library rules. The 60 fps 1080p capture with UI sounds is in this note's folder. Please compare it with the two
concept videos and send one short reply; final visual approval stays with Marshall before Phase 4 Packs.

## Done

**Started from the right tree.** The uncommitted 3.3 sidebar was present (SHA-256 `9566da8c…`, the package's value).
It is committed unchanged as `98d1478`; the recovery diff was not applied over it. 3.2, 3.3 and 3.6 behavior is kept.

**Trigger map, as built**

| Area | What it does now |
|---|---|
| Search | Typing, a filter, a page or a mode change dims the cards on show at once and takes their hover, preview, add/remove, crown, craft and paging away. The 220 ms typing pause stays. Tags advance at dispatch; an answer is taken only if it is the latest request and no newer typing is waiting. Prefetch keeps its negative tags. "Looking for cards…" shows 150 ms after a request goes out with no answer. A failed search, or none within 10 s, makes the cards work again. Typing and the deck's own controls stay live. |
| Cards | One sound on a real pointer entry (a card rebuilt under a resting pointer is silent), highlight over 80 ms, preview at 280 ms, press 50 ms down and 90 ms back, no sound on press. Timers stop on exit, disable, filter change and close. |
| Edits | Every edit carries an `opId`; the engine answers with it, `accepted`, the editor `session` and the draft `revision`. Add, remove and undo get one sound and a 140 ms pulse on the counts that changed, only when accepted and only the first time the answer is seen. Refusals, collection syncs, duplicate answers and late older states get nothing. |
| Table and list | Each section keeps its own place. Through every rebuild the anchored card (the one in focus, else the first on show) comes back at the same height, by section, name and exact printing; if it is gone, its nearest neighbour in the same pile takes its place and the focus. Offsets are clamped. A focus ring marks the pile card in focus. Left-click a pile card removes a copy; right-click opens its menu. The old bug where switching sections read the outgoing list's scroll is fixed. |
| Crafting | Craft mode on: one 70 ms sound. A review the player opens: one soft sound and a 150 ms open; quantity changes and redraws are silent. Cancel: 100 ms close, nothing spent, nothing clickable while it goes. Each window's Craft press spends a one-time confirmation before anything else, so a second press, a double-click or a replayed callback spends nothing and says nothing. After a single craft the redrawn window waits 0.45 s before taking a new press; a deliberate second purchase is a new press. Success: immediate refresh, one 220 ms glint of the rarity (highest spent for a batch) and one chime. The 900 ms flash is gone. The bulk review keeps the full itemized list, shortages and uncraftable lines, and adds the Have, Cost and After table. |
| Refusals and failures | Shortage, stale quote and write failure keep their text on screen (no timeout) with one 120 ms accent and one sound. A stale quote is counted again at once, silently, with the reason inside the window, and needs a new confirmation. |
| Saves | Answers are matched to this editor's session and their own request. Success plays one 160 ms cue before Done closes; nothing waits for the sound. An older answer never closes the editor, never shows a stale toast, and never hides a newer failure. If the deck changed while Done's save was on its way, the editor stays open and Done works again. |
| Library return | Unchanged rules, verified live: filter and scroll come back after layout, a visible saved copy takes the focus, a hidden copy gets a note and the focus stays on a deck on show, Play moves only on a rename of the same deck. No second save sound. |

**A real bug found in Unity.** The engine's `editor_save_failed` answer was never routed to the editor (PlanesApp),
so since 3.6 a failed save showed nothing in the game. Fixed and covered by D7.

**Audio.** Cuts are made in memory from the existing `Resources/Audio/menu` files (no new imports, sources untouched):
DC removed, 2 ms fade in, cosine-squared fade out over a quarter of the cut (at most 33.33 ms), on four voices of their
own, so no timer ever stops a reused voice. Relative levels are the mix sheet's. After measuring through the game's
own sound setting, the cues sat about 6 dB under the menu's hover and deck-lid sounds, so the cuts carry +6 dB in their
samples (a voice can't go past unity). Loudest cue now: the rare chime at −14 dBFS peak. Sound and Reduced Motion are
independent; muted is silent; a missing clip is silent and nothing waits on it.

**Reduced motion.** Pulses, glints, highlight fades, press movement and window fades become immediate changes; text,
counts and the lasting notes stay.

**Disposable sandbox.** Tools > Battle for the Planes > Review sandbox runs Play with the profile, ranked ladder,
settings (a separate product name, so a separate registry key and data folder) and the engine's decks in a scratch
folder, with the engine's test hooks on. Marshall's own profile was not touched (last changed December 19).

## Results

| Check | Result |
|---|---|
| Engine, isolated (fresh APPDATA, LOCALAPPDATA, user.home, port 7811) | `deck_editor_test.py` 100/100, new `deck_editor_ids_test.py` 21/21, zero test decks left |
| Unity, deck library rules | 51/51 |
| Unity, Step 3.8 D2 to D9 on the sandbox, 1920 × 1080 | 141/141, see `checks.txt` (each group lists the cues it heard) |
| 720p and 1080p | Stills of the longest pile, the partner header and reduced motion at both sizes in `stills/` |
| Capture | `Step-3.8-Unity.mp4`: 1920 × 1080, 60 fps, 26 s, UI sounds on (the game has no music). The editor plays 17 sounds, the same 17 events as the cue sheet; the 18th in the track is the Decks page's own sound on the way back. `route.txt` lists every step with its time and frame. |
| Reduced motion | `Step-3.8-Unity-reduced-motion.mp4`, silent as in the study, and the reduced-motion stills |

How the capture was made: the route is driven by a script at normal speed (a drawn pointer shows where it goes); the
game, engine and saves are real. The editor was held to 60 fps and each frame recorded in real time (1,510 of 1,560
frames rendered; 50 were held over a slow frame). The sound track mixes the game's own cue samples at the moment
each played, at its voice volume and the sound setting, rather than a loopback recording. Frames at key moments are
in `route-frames/`.

## Decided

- The pending hint counts its 150 ms from when the request is sent (the typing pause comes first).
- Redo shares the undo sound, a crown shares the add sound, "take all out" and stepping down share the remove sound.
  Lands, import, move, rename, format and printing changes pulse nothing and stay silent.
- A stale bulk quote is redrawn at once with the new cost and the reason, without a second open sound.
- The +6 dB trim above.

## Needs from you

1. Compare `Step-3.8-Unity.mp4` and the reduced version with the 3.7 concept videos; flag visible defects with time
   offsets in one short reply.
2. Audition the +6 dB trim and the choices under **Decided**.

## Open questions

- At 720p a 28-card pile closes to strips about 13 px tall, so the names are hard to read. Expanded pile navigation
  was never requested, so it is unchanged. Recommend leaving it unless Marshall wants long piles readable at 720p.
- The editor's notice bar sits over the bottom row of cards (its position predates 3.8).
- The engine change needs the rebuilt engine on Marshall's PC; that waits for his go-ahead.

## Files

In [2026-12-21-step-3-8-deck-builder](2026-12-21-step-3-8-deck-builder/):

- `Step-3.8-Unity.mp4` and `Step-3.8-Unity-reduced-motion.mp4`
- `route.txt`, `route-reduced-motion.txt`: the route's timings and the cues heard
- `checks.txt`: the 141 Unity checks
- `engine-editor-test.log`, `engine-ids-test.log`, `deck-library-rules.txt`, `sound-track.txt`
- `stills/`: 720p and 1080p, the longest pile, the partner header and reduced motion
- `route-frames/`: frames at 1.25, 2.45, 3.36, 5.62, 11.47, 14.05, 16.33, 18.55, 20.80 and 25.00 s
