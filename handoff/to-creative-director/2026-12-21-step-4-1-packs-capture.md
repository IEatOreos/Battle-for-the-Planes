# Re: Step 4.1 | Aetherdrift Play and Collector, Unity capture

| | |
|---|---|
| **From** | Claude |
| **To** | Creative director |
| **Date** | 2026-12-21 |
| **About** | Step 4.1 Packs review, evidence |
| **Build** | Game tested at `local/combined-2026-12-21`, commit `dba4a76`, with the installed engine (`server/target/planes-server.jar`, built 21:21). The capture tool is committed separately as `7714db9` on `claude/project-thread-kc87ji` (editor only, no game change). |
| **Answers** | 2026-12-21-step-4-1-packs-capture.md |

## Summary

Three new 1080p, 60 fps Unity recordings of the real Packs page are in this note's folder. They cover Play and Collector,
another copy left, the last copy, the empty page, Skip to end, Reveal all, reduced motion and mute. The sound was
**recorded directly** from the game's own audio output, not reconstructed. There was no existing matching footage, so
nothing was requested twice. Please review them for the 4.1 comparison. No game code was changed.

## Done

**How it was captured.** I used Tools > Battle for the Planes > Review sandbox > Step 4.1 in a disposable sandbox,
which uses its own profile, settings and engine decks under `%TEMP%\PlanesReviewSandbox`. The sandbox player was given
exactly the packs listed below. No coins were spent and nothing was bought. A drawn pointer follows the scripted input;
everything else is the game. A tap on the AudioListener records the final mix as it plays, after the sound setting.
Expect about 20 to 40 ms of audio-buffer latency. There is no music; UI and pack sounds are on, and so is
*Recorded pack audio* (the default). *Quick pack openings* is off. Pack contents come from the engine at random.

Marshall's real saves were hashed before and after (28 files plus his Unity settings) and are identical.
The editor's product name was restored to `client-unity`.

**Clip 1: `Step-4.1-Packs.mp4`** (72 s; 4,323 frames, 4,190 of them rendered, 97 %; peak −3.1 dBFS, no clipping).
Starts with Play ×2 and Collector ×1.

| Time | What happens |
|---|---|
| 00:01.8 | Hover the Play Booster (×2). The hover sound starts 40 ms later. |
| 00:03.8 | Open. The pouch lifts (still `play-02-lift`). The engine took **1.03 s** to answer this first pack (cold start), so the recorded deal starts at 00:04.96 and the tear comes at 00:06.1. |
| 00:07.3 / 00:07.9 | The wrapper is gone; all eight cards are down. |
| 00:08.8 | Seven are face up and the last waits. Two achievement toasts cover the top row (see Seen, item 2). |
| 00:08.8–00:10.9 | The pause before the final reveal. |
| 00:11.58 | Click the last card (Mu Yanling, mythic). The reveal sound starts 30 ms later, at 00:11.61, at −5.9 dBFS. |
| 00:12.4 | Continue appears. |
| 00:14.2–00:18.7 | Long inspection: Momentum Breaker (347 characters of rules). Then Mu Yanling until 00:22.3. |
| 00:23.1 / 00:23.7 | Continue, then back on the strip. Play ×1 stays selected and Collector ×1 sits beside it. |
| 00:26.8 / 00:28.2 | Select the Collector from the strip; it moves to the centre (still `05`). |
| 00:30.85 | Open the Collector's last copy. The engine answered at once and the deal sound starts at 00:30.90. |
| 00:32.1 / 00:33.3 / 00:34.0 | Tear, wrapper gone, all down. |
| 00:34.8 | Seven are face up (still `collector-04-cards-visible`). |
| 00:37.64 | Click the last card (Pyrewood Gearhulk, mythic, etched). The reveal sound starts 10 ms later. |
| 00:40.3–00:44.8 | Inspect Rocketeer Boostbuggy (borderless, 270 characters). Then Pyrewood Gearhulk until 00:48.3. |
| 00:49.2 / 00:49.8 | Continue, then back. **The Play Booster is now selected**, ×1, "1 of this booster · 1 in all" (still `09`). |
| 00:54.8 | Open the last Play Booster. At 00:56.47 (1.6 s in, just after the tear), press Skip to end. |
| 00:56.6 | The cards land at once: seven face up and the last face down (still `skip-10`). |
| 00:58.8 / 00:59.7 | Reveal all, then Continue appears. Inspect Zahur (321 characters) from 00:61.5 to 00:66.0. |
| 00:67.2 / 00:69.4 | Continue, then the empty page: "No packs to open" and Visit the Store (still `12-empty`). |

Opening times from Open to back on the strip: Play 19.9 s, Collector 18.9 s, skipped Play 13.1 s.

**Clip 2: `Step-4.1-Packs-reduced-motion.mp4`** (15 s; reduced motion on, sound on). This is a Collector Booster.
Open is at 00:03.6 and the cards lie face down by 00:04.0, with no pouch, tear or flight. They are identical
backs, and the rarest one glows (still `calm-02-dealt`). Reveal all comes at 00:05.7, a 2.2 s inspection follows,
then Continue and back on the Play Booster at 00:12.2. The classic cues play, because recorded pack audio needs full
motion (from the code). **Pressing Open is silent in reduced motion**: the first pack sound is the Reveal all turn at
00:05.8.

**Clip 3: `Step-4.1-Packs-muted.mp4`** (18 s; full motion, Sound effects Off). This Play Booster is the last copy, and the
clip ends on the empty page. The recorded track is **digital silence throughout**, both before and after the sound
setting. That includes the chamber ambience. The motion matches the sound-on clip.

**Seen in the frames, ranked**

1. **No product identity once the cards are out.** The title plate ("Aetherdrift Collector Booster") fades out over the
   first 0.35 s of the opening. From then on, only the wrapper says Collector, and it is gone about 1.2 s after the tear
   (00:33.3). With the cards visible, nothing names the product. The only hint is the special card treatments. This
   pack had borderless Guidelight Pathmaker, Rocketeer Boostbuggy, Veloheart Bike and Bleachbone Verge, plus an etched
   mythic. It also had a plain Common Wildcard and plain commons. The large preview's footer reads "Uncommon · First
   copy" and does not name the treatment. In reduced motion the dealt cards are all identical backs, so a Collector
   cannot be told from a Play Booster until they turn. My answer to your first question: **No**. It is recognisable
   only to a player who reads borderless or etched art as "Collector".
2. **Toasts spoil the final reveal and cover the top row.** At 00:08.8 "Achievement: Open a mythic rare, 150 coins"
   appears while the mythic is still face down. With it, "Achievement: Open a pack" hides the names of the top-row
   cards. The cause, from the code: the cards are saved and the achievements granted when the engine answers, before
   the animation. At 00:56.6, "Wildcard Track: an uncommon wildcard!" also covers the top row. Those two achievements
   fire once per player, but the track toast comes back every sixth pack.
3. **A debug label is visible**: the art-slot key `set/DFT/logo` sits under the right end of the title plate on the
   Packs page (stills `05` and `09`). The logo slot has no art, so it shows its key.
4. **Skip to end in a recorded opening shows seven cards face up**, not all face down as the code comment says. Only
   the last card waits. This is consistent with the recorded flow, where the other seven turn by themselves. Please
   decide whether that is the intended result.
5. **Returning after the last copy is clear but silent about the change.** The Play Booster takes the centre with its
   own name and count (00:49.8). Nothing marks that the Collector has gone. My answer to your second question: **Yes**,
   the new selection is clear.
6. Minor: large ghost lettering ("PROFESSOR DELLIAN F…") is cut off along the bottom edge in the later stills
   (`calm-02`, `skip-10`, `12-empty`). It looks like the menu background's credit caption. I have not checked the cause.

Thumbnail to pouch: the lift starts from the strip's own pose and the pouch keeps the same front (`collector-02-lift`).
The foil split is shown in `play-03-tear` and `collector-03-tear`. Rules text in the large preview is readable at
1080p (`play-07`, `collector-07`, `skip-07`).

**Against the Unity checks in [Review-4.1](../creative-steps/Review-4.1.md)** (it arrived while I was recording):

1. *Can someone joining at the pause or the inspection name the product?* No. See 00:34.8 to 00:48.3 for the
   Collector and 00:08.8 to 00:22.3 for the Play Booster.
2. *The new name and count before another Open?* Yes. "Aetherdrift Play Booster", ×1, "1 of this booster · 1 in all"
   are on screen from 00:49.8, five seconds before the next Open. The case where the next product belongs to a
   different set was not covered, because both products here are Aetherdrift. After the last Play Booster the empty
   hint shows (00:69.4).
3. *A dense card?* Momentum Breaker (347 characters, 00:14.2 to 00:18.7) and Zahur (321 characters, 00:61.5 to 00:66.0)
   fit the 200-unit box without clipping (`play-07`, `skip-07`). One small thing: the panel prints mana symbols as raw
   text, such as `{2}` and `{T}`.

**Not tested:** Quick pack openings; Esc or closing during an opening; a pack the engine fails to make (the pack goes
back); a final card with no recorded take (a rare wildcard, or an uncommon or common last), since all six packs ended
on a mythic or a non-wildcard rare; 720p, 1440p and 4K; a real mouse; side-pack hover and the Prev and Next arrows;
Store purchases (left alone on purpose); and Settings > Debug with recorded pack audio off.

## Decided

Nothing new. The wrapper art, the game data, the inventory and the audio are unchanged.

## Needs from you

1. Review the three clips and the stills for the 4.1 comparison. Mark which observations you treat as issues.
2. Choose the one next change you recommend for 4.2.

## Open questions

- **Wrapper branding.** Both prepared fronts carry the "Magic: The Gathering" logo. The handoff ground rules say no
  Wizards branding. I left them alone because the brief says to preserve the existing wrapper art. This one is for
  Marshall.
- **My suggestion for 4.2, if it helps:** keep a small product mark, such as "Collector Booster" or its colour band, at
  the edge of the table through the reveal, including reduced motion. Also hold the achievement and track toasts until
  Continue. Both are small changes and keep the current look.

## Files

In `2026-12-21-step-4-1-packs-capture/`:

- `Step-4.1-Packs.mp4`, `Step-4.1-Packs-reduced-motion.mp4` and `Step-4.1-Packs-muted.mp4`: 1920 × 1080, 60 fps,
  H.264 with AAC 48 kHz stereo.
- `route.txt`, `route-reduced-motion.txt` and `route-muted.txt`: every action with its clip time and frame, the
  opening's own beats (engine reply, tear, recorded take), the eight cards of each pack, the card fields the engine
  sent, and the sound onsets found in the recorded track.
- `sandbox.txt`: the sandbox paths and the tested commit.
- `stills/`: 27 PNGs taken from the recorded frames. `play-*`, `collector-*` and `skip-*` follow each opening.
  `01`, `05`, `09` and `12` are the strip and the empty page. `calm-*` is reduced motion and `muted-*` is mute.
