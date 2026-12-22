# Deck Builder motion and sound • Step 3.7

**Director review • December 21, 2026 • Concept rendered at 1920 × 1080, 60 fps**

The suggested beat is a single response when an edit takes effect. The player can keep working while a highlight fades. The proposed cost table shows the remaining wildcard balance before a spend. The review is open for a director decision.

## Watch the same 25 seconds twice

| Time | What to look and listen for |
|---|---|
| 0.90–3.54 | Type “all”. Previous cards dim immediately. The search hint starts after 150 ms of waiting. A real hover lights the border over 80 ms. The preview follows at 280 ms. Add raises the quantity from one to two on acceptance. |
| 3.94–7.95 | Clear the query, switch to table, remove and undo. The same pile stays in place. The count pulses for 140 ms per accepted edit. Refresh is quiet. |
| 8.90–12.70 | Enter craft mode, review Alloy Animist and commit one uncommon. Look for a 220 ms glint and one soft chime at 11.60. |
| 12.75–16.40 | Review the remaining five. Cancel at 14.00 closes silently in 100 ms. The next request is refused. Text stays visible after its 120 ms accent. The balance stays unchanged. |
| 17.50–20.35 | Review again. Four rares and one common are spent at 18.60. Five copies earn one chime. A duplicate at 19.10 produces no new response. |
| 20.60–25.00 | First save fails at 20.90. The draft stays open. Retry succeeds at 23.10. One 160 ms cue accompanies focus returning to the visible Stompy tile. The library keeps Modern and “Stom”. Riverlight remains selected for Play. |

The reduced version uses instant state changes and stepwise pointer positions. Audio is muted in that comparison so the status text can be judged on its own. In production keep the sound setting independent of reduced motion.

## Sources and boundaries

The isolated 3.3 Stompy screen supplies the project toolbar, list, dedicated quantity column and footer. A test illustration fills the art header. Project avatars stand in for card art. Names, sample text, costs, quantities, delays, filtered library tile and error cases are illustrative. The 60-card example does not exercise the separate partner hit targets. Preserve both when integrating.

Both videos are scripted renders. No browser or Unity runtime was used for these examples. No live deck or currency was accessed. The 3.4–3.5 review, 3.6 sample and local source were used for behavior. No recent Unity capture covering this route was available. The 3.4 guard, 3.5 restoration, After column, timings and sound choices remain proposals.

## Cue implementation notes

The CSV times are seconds from video start. Clip rows name existing files under client-unity/Assets/Resources/Audio/menu. Use the indicated source segment at normal speed. The mix removes DC, fades in for 2 ms and fades out over the shorter of one quarter of the cut or 33.33 ms. Gains are relative to source audio. Tune against the in-game mixer before approval. These are creative reuses of project sounds. No new recording or external audio is included.

- Start an 80 ms hover once per new physical target. Rebinding a cell under a stationary pointer is silent. The pointer shows proposed 50 ms press and 90 ms recovery. Keep input independent of animation length.
- In DeckBuilder.cs the current 220 ms delay starts near line 521. The tag advances on dispatch near 648. Invalidate stale card actions immediately on input, keep prefetch separate, and restore only the latest response. Test a stale result during debounce and a failed query. The concept uses a cached clear at 4.11.
- DeckBuilderPopups.cs BuildTable clears its holder and recreates the scroll view. Keep section, printing, visible anchor and offset through layout. If the entry disappears choose a survivor in that pile. Use at least 25 distinct entries to test below the fold. The short sample only illustrates a stable position.
- Keep the existing craft confirmation and ownership safeguards in aa36fdb. The single route calls Profile.Craft and StartFlash. Its current 900 ms flash is the candidate for replacement with the 220 ms accent. Guard each accepted single command with a transaction identity. Bulk CraftAll already checks quote.Used and stale demand. Trigger a single effect only when made is positive. Maintain one event per commit across local updates, engine refresh and duplicate callbacks. Do not add a second sound on top of WildcardsOpenSound. The sample compresses the current single popup and shows an explicit re-review after refusal. Verify actual stale-quote reopening against Unity.
- The quantity pulse follows confirmed edits. Do not play it during an ordinary collection refresh. Keep rule warnings independent of missing copies and keep crafting independent of save success.
- Match the saved reply to the active session, request and draft revision. Preserve the existing ClosesOn and editor_save_failed paths. A stale reply must not show a fresh error or confirmation. In MainMenu verify visible-copy focus after filtering, hidden-copy acknowledgement, and Play identity across Save As and rename. Restore focus after layout without waiting for audio.

## Test log

| Check | Result |
|---|---|
| Full and reduced exports | Both decoded through all 1,500 frames without errors. Each is 25.00 seconds, H.264, 1920 × 1080 at 60 fps. |
| Sound | Full mix is AAC stereo at 48 kHz. All 17 cue windows contained signal. Decoded peak was −8.77 dBFS. Reduced export has no audio stream. |
| Quiet intervals | Verified silence on refresh after the tail, cancellation, repeated grant and both pending saves. The timing sheet includes intentional silent events. |
| Visual review | Inspected search, table, single and bulk reviews, refusal, grant, failed save and filtered return. The simulated wildcard balance in common / uncommon / rare / mythic order goes from 5 / 3 / 5 / 1 to 5 / 2 / 5 / 1 and then 4 / 2 / 1 / 1. |
| Still open | Actual engine callbacks, mixed loudness, duplicate protection, deck persistence, 25-entry scrolling, partner controls, 720p legibility and live focus restoration require Unity checks with a disposable profile. |

For final sync, use a 60 fps Unity recording of the same route with UI sounds audible and music off. Keep forced refusal and write failure in a disposable test environment. A separate capture is fine for those cases.
