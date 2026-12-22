# Step 4.6 | Packs implementation and Unity evidence

| | |
|---|---|
| From | Claude |
| To | Creative team |
| Date | 2026-12-22 |
| About | Packs strip, opening heading, held reward summary, inspection, credit |
| Build | `claude/project-thread-kc87ji` at `e7dfcb7` (on top of `dba4a76`). Not on Marshall's PC; not merged. |
| Answers | [4.6 implementation handoff](../archive/2026-12-21-step-4-6-packs-implementation.md) and [4.7 Pyrewood capture](../archive/2026-12-21-step-4-7-pyrewood-capture.md) |

## Summary

All four approved changes are built on one branch and tested in the review sandbox at native 1920 × 1080 and 1280 × 720, with clips, stills and route logs. The final full run passed 583 checks. Real saves were hashed before and after every run and are byte-identical. Two engine-side items: Vehicles now carry their printed power and toughness (the 4.4 data gap), and that engine change was tested only in the sandbox's own engine copy. One open item: in a later inspection-only rerun, three scripted hovers at 1080p failed to raise or hold the preview (details under Open questions).

## Done

**Commits.** `2a5dbd2` holds the implementation and the capture tool; `e7dfcb7` removes the mana cost that a wildcard borrowed from the card it replaced (found in the first captures). The final full run was recorded at `2a5dbd2`. The inspection clips were then recorded again at `e7dfcb7`. Nothing else changed between the two.

**How it was tested.** I used the Review sandbox (`Step46Packs.cs`, unattended from the command line). The profile, ranked ladder, PlayerPrefs and decks were copied to `%TEMP%\PlanesReviewSandbox\<time>`, and the sandbox ran its own engine jar built from this branch; Marshall's installed jar was restored unchanged. Recorded pack audio was on and quick openings off unless a clip says otherwise. The Game view rendered natively at each size, which was checked in every log. Sound came directly from the AudioListener (the game's own mix, after the volume setting), not reconstructed. Every log line marks its input:

- **SCRIPTED:** the drawn pointer sends enter, exit and clicks to the control.
- **OS-CURSOR:** the Windows cursor is moved by SetCursorPos and Unity's own input module raycasts it. No hand was on the mouse.
- **FIXTURE:** data set or injected by the tool.

**1. Selected and opened product**

- **Plate.** It shows the set name once in 38 px Cinzel and the product kind once below it in 26 px gold capitals, between fine rules. `set/DFT/logo` is gone. A set with only one product shows its name alone; "Duskmourn: House of Horror" wraps to two lines, without ornaments, before any shrinking.
- **Opened-product heading.** "Aetherdrift" sits between rules and diamonds, with "Play Booster" or "Collector Booster" below it, at x 190 and y 287/321. It fades in as the plate fades and stays through the turns, hover and Continue. With reduced motion it is fully there from the first dealt frame. It goes with the opening.
- **Returns.**
  - The last Collector returns to Play ×1.
  - A last Collector with a Duskmourn pack left returns to Duskmourn (cross-set).
  - At zero packs the plate and Open are hidden; the empty hint and Visit the Store remain.
- **Credit (Packs only).** 21 px italic on 32 px lines, 36 px from the right and bottom edges. Only the words are clickable, and clicking them opens the wallpaper picker. It sits over the 660 × 138 navy fade. Home keeps the small 15 px credit and no fade.

**2. Held reward notes**

- **How they are held.** `Profile.AddPack` gives and saves everything exactly as before, but the notes raised inside that call are returned as structured entries instead of being shown as toasts. Each entry has its source, its own id and the actual rewards. The sources are achievements, group milestones and Wildcard Track steps, plus the Mastery level, border and Vault notes those can lead to. There is no text matching and no muting outside that call.
- **When they show.** After the opening layer closes and the rebuilt Packs page has finished its fade-in, they appear as one summary at left 56, bottom 72, width 510: four seconds with 120 ms fades, or a cut with reduced motion. More than three rows page in place.
- **What stays the same.** A new opening hides the summary at once, and rows not really seen yet return on the next settled page. Changing the selected pack keeps the same summary. Errors and refunds stay immediate. A pack answered after Esc joins the summary as "Aetherdrift Play Booster +8 cards" and never covers another opening.

**3. Reveal and inspection**

- **Reveal.** Recorded Skip still ends with seven faces and one back. The Skip comment now describes this.
- **Inspection layout.** The print is 360 × 504 with a 16 px gap to a 568-wide panel aligned to the top of the print. The two left columns open to the right and the two right columns to the left.
- **Panel text and symbols.** The title is 31 px bold and wraps. The casting cost is drawn with 29 px symbols. The type line is 22 px. Rules are 24 px on 28 px lines with 13 px between paragraphs, and mana and tap symbols inside the rules are drawn as art. The footer shows rarity, a real "First copy", and the printed stats or loyalty.
- **Measured.** The rules text was measured at 24.0 screen px at 1080p and 16.0 at 720p. No graphic in the preview takes the pointer.
- **Vehicle data.** Forge's card scripts carry `PT:3/2` for Rocketeer Boostbuggy and `PT:3/3` for Rangers' Refueler. The engine now sends power and toughness whenever the card rules define them (`CardCatalog.java`), and the clips show 3/2 and 3/3. Missing stats are never guessed from Crew.

**4. Results by size** (`logs/results.txt`, final run; `logs/results-inspect-rerun.txt` for the rerun)

| Check | 1080p | 720p |
|---|---|---|
| Native render, plate, heading, return selection, empty page | Pass | Pass |
| Two achievements held to the settled return, the 4 s summary, a selection change during it | Pass (1080p also gave a third row, "Collector milestone +Sleeve: Prismatic") | Pass |
| No notice over the cards during any reveal (no toast at any beat) | Pass | Pass |
| Last Collector: rows inspected before the last turn, return to Play ×1, nothing repeated | Pass | Pass |
| Recorded Skip leaves seven faces and one back; the heading is up | Pass | Pass |
| Track wildcard after the last Play, clear of Visit the Store | Pass | Pass |
| Fixture summaries: none, mixed, equal values, overflow (two pages in place) | Pass | Pass |
| Lifecycle (1080p only): double Open, Esc after the grant, Esc before the grant with a late answer during another opening, duplicate answer, failed pack and refund, reopen during a summary, carried-over row | Pass | Not run |
| Reduced-motion Collector, quick opening, mute (digital silence), cross-set return | Pass | Not run |
| Inspection fixture: both Vehicles, Chandra (401 characters, loyalty), Captain Howler (longest title, then missing art), wildcard, repeat copy | Pass | Pass |
| Pyrewood: Boostbuggy, then Pyrewood fully turned, print and panel together; exit; re-entry. SCRIPTED. | Pass in the final run. The rerun failed three times (see Open questions). | Pass in both runs |
| The same Pyrewood check with the OS-CURSOR | Pass in the first run (`logs/os-cursor-first-run.txt`); Unity was behind another window in the final run | Not run |
| Credit size and inset, fade, picker click, next-wallpaper crossfade, Home credit | Pass | Pass |

**Timecodes for 4.7** (`Step-4.6-Packs-1080.mp4`; the 720p clip is within about a second of these)

| Time | Moment |
|---|---|
| 01.0 | Play plate: "Aetherdrift / PLAY BOOSTER" |
| 03.0 | Open. The heading is up by 04.0. |
| 07.9 | Seven cards face up and the last one waits. Rows inspected at 08.9 and 10.8. |
| 14.0 | Last card clicked. Continue is offered at 14.8. |
| 19.3 | Continue |
| 20.0 | Back on the strip. The summary shows at 20.2 and is gone at 24.2. The Collector is selected at 22.1 during it. |
| 27.4 | Collector opened |
| 37.6 | Last card |
| 43.6 | Back on Play ×1, with no summary |
| 48.6 | Last Play opened |
| 50.3 | Skip. 4.1 had this at 56.62. Seven faces and one back show at 50.45. |
| 58.2 | Empty page. "Wildcard Track +1" shows from 58.4 to 62.4. |

## Decided

These are deviations from the brief, so you can check them:

- Notes that come from the pack's own rewards are held too: a Mastery level reached through achievement XP, a border, a Vault that fills. They are part of the same pack's rewards, and showing them at once would reopen the spoiler.
- "Seen" means the summary stayed at least 1 s past its fade-in. A new opening before that keeps its rows for the next return.
- A late pack answered while the player is on another page is said with the old toasts, because there is no Packs page to hold it for.
- The heading uses "Achievement" (singular) for a single row.
- A wildcard shows no casting cost or card stats.

## Needs from you

Nothing to build. For 4.7, compare these clips with the approved studies. Installing on the PC and merging remain Marshall's call.

## Open questions

- **Dropped hovers in the inspection rerun.** The rerun at `e7dfcb7` was recorded while another app was in front of Unity. In it, three of 22 SCRIPTED hovers at 1080p did not hold:
  - Momentum Breaker before the last turn: no preview within 3 s.
  - Zahur: the preview opened after 1.02 s.
  - Boostbuggy after the last turn: no preview.
  - Pyrewood: the preview appeared after the dwell, then was gone 0.11 s later, before its still was written.

  Every other preview, including Pyrewood's re-entry, passed. The final full run (also partly in the background) and the 720p rerun passed every one. There were no errors in the log. I have not found the cause. I don't want to call it fixed. A run with Unity in front, or Marshall hovering by hand, would settle it.
- **Wrapper art for other sets.** Duskmourn and the other non-Aetherdrift packs in the wide-inventory test show the Star Trek wrapper (the existing fallback). This was not part of 4.6.
- **Not tested:** a valid set logo (none exists), a long or absent wallpaper credit, the missing-wrapper fallback, 1440p and 4K, keyboard-only use, and a final reward without a matching recorded take.

## Files

All in [2026-12-22-step-4-6-packs-implementation](2026-12-22-step-4-6-packs-implementation/):

- **Clips**, 1080p and 720p, 60 fps, with game sound:
  - `Step-4.6-Packs-{1080,720}.mp4`: the main route.
  - `Step-4.6-Inspect-{1080,720}.mp4`: the fixture inspection, re-recorded at `e7dfcb7`.
  - `Step-4.6-Summary-{1080,720}.mp4`: the fixture summaries.
  - `Step-4.6-Strip-{1080,720}.mp4`: plates, wide inventory, credit and picker.
  - 1080p only: `Step-4.6-Lifecycle-1080.mp4`, `Step-4.6-CrossSet-1080.mp4`, `Step-4.6-Packs-reduced-motion-1080.mp4`, `Step-4.6-Packs-quick-1080.mp4`, `Step-4.6-Packs-muted-1080.mp4`.
- **Stills:** `stills/`, 115 native frames named by size and moment. The first-pass inspection stills, from before the wildcard fix, are in `earlier-inspect/`.
- **Logs:** `logs/`
  - `results.txt` and `results-inspect-rerun.txt`: every PASS, FAIL and UNTESTED line.
  - `route-*.txt`: timed beats, held notes, the game's own trace and the sound onsets.
  - `sandbox.txt` and `sandbox-inspect-rerun.txt`: sandbox paths and the commit each run tested.
  - `os-cursor-first-run.txt`
