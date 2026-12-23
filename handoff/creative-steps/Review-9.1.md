# 9.1 | Full Match review

## December 22 | Unity evidence received

**Confirmed on installed game code `e7dfcb7`.** The [native 720p still](../to-creative-director/2026-12-22-step-9-1-full-match/stills/720-action-button-opposing-item.png) shows Llanowar Elves waiting under “Resolves next” while the button says “Pass / To End.” The [recording log](../to-creative-director/2026-12-22-step-9-1-full-match/clips/Step-9.1-ActionButton.txt) shows the pass at 00:04.84 and the empty stack at 00:04.98.

The strongest example comes from [Duel Target](../to-creative-director/2026-12-22-step-9-1-full-match/clips/Step-9.1-Duel-Target.mp4). At 00:06.89 Prowess and Lightning Bolt are waiting. By 00:08.46 only Lightning Bolt remains. Both states say “Next / To Combat.” Use the clip for the two-item state because the [log](../to-creative-director/2026-12-22-step-9-1-full-match/clips/Step-9.1-Duel-Target.txt) lists the same still filename twice. The [Commander log](../to-creative-director/2026-12-22-step-9-1-full-match/clips/Step-9.1-Four-Priority.txt) also shows “Pass / To End” while Corrin’s spell waits.

[Claude’s report](../to-creative-director/2026-12-22-step-9-1-full-match.md) covers 13 clips. Keep it available for the visual comparisons. A combat win, a four-player block, Play again and a return from Home remain unverified. The recorded games returned to Decks, where they started. The priority evidence is sufficient for 9.2. No design or implementation approval yet.

## December 21 | Original reference and source review

**First change to study** — Keep the action button where it is. When a spell or ability is waiting and you can respond, show **Pass priority** with **1 on stack** underneath. Save the phase destination for an empty stack. This tells the player what one click does even when another seat can still respond.

**Evidence** — Marshall’s December 12 Full Match recording, ending in `15.16.03.11.mp4` under Videos/NVIDIA/Magic  The Gathering Arena. Sampled at source time, 1280 × 720, 30 fps. Times below mark observed frames. They do not measure input latency. [Original brief](Step-9.1-Full-Match-Review.md) · [Roadmap](https://chatgpt.com/library?file_id=libfile_e15f189e752c81919c49d9a02bcb7d05&account_id=personal)

## Reference compared with our Unity source

| Time | What the recording shows | What our code does |
|---|---|---|
| 00:09–00:44 | Bot Match, a brief Ranked visit, then Bot Match again. Play fades at 00:38, Ready at 00:41, versus at 00:44. | Keep approved Phase 2 setup. Start locks the controls. With art loading enabled the matchup appears over the incoming table. Otherwise there’s a shuffle notice. |
| 00:48–00:56 | Seven cards fill the middle under “You Go First.” Keep 7 and Mulligan sit together. The first playable hand and Next appear by 00:56. | A separate first-player prompt can ask for a portrait. Keep and Mulligan use the regular buttons and hand layout. The opening state has dedicated sound cues. Check whether all seven costs are readable together. |
| 00:57.27–00:58.25 | Mountain enlarges in blue, moves up by 00:57.45, glows gold by 00:57.65 and shrinks toward its slot by 00:58.05. It settles by 00:58.25. | Hover, drag start, crossing the hand boundary and accepted play are separate events. Our boundary changes size and legal-play highlighting. A cancelled drag can return to hand. |
| 01:18–01:21 | Choose attackers → one selected → hit at 01:20.37 → life 20 to 19 → opponent’s turn. | The phase track and action buttons switch modes. A lunge schedules the hit, life change and effects at contact. |
| 01:54–01:57 | A blue spell arc points to the attacking creature while a gold block line stays visible. Scry opens and returns to the same combat. | Selection, stack targets and blocks have separate arcs. Check that the selected creature remains identifiable after a secondary choice. |
| **02:12.20–02:17.53** | **Resolve** for Cloudkin Seer, then **Resolve** for its draw ability at 02:14.87. After the draw, **Pass / To Attackers**. | The stack identifies what resolves next. The ordinary priority button uses turn and phase for Next, Pass or End Turn, even with a pending item. The sound already checks stack count. |
| 03:38–03:48 | Three attackers. A spell returns one to hand. Two blockers converge on another at 03:43.56, then damage follows. | Block assignment supports click or drag, opponent blocks trigger a notice and the lines follow moving cards. The reference shows the opponent blocking. Local block input remains unverified. |
| 04:10–04:28.50 | Four attackers, successive impacts at 04:12–04:14, defeated portrait gone by 04:18.53, Victory by 04:20.17, Home by 04:28.50. | A win waits for pending contact and a portrait burst. A loss takes the immediate result path. Earned lines appear 1.2 s after title if present. Ranked results can show BP and emblem. Back to menu restores the current menu page. Check the Home route and Play again separately. |

**Missing from this bot sequence** — No visible defeat, separate reward summary, rank movement or four-player table. No local mulligan or local block choice confirmed in the samples. A menu return from a different page still needs verification.

## Audio

In the 00:57–01:02 mix, speech overlaps the land play. Individual onset times cannot be isolated confidently. At 04:10–04:16 the impacts are individually audible before the voice line. The [roadmap](https://chatgpt.com/library?file_id=libfile_e15f189e752c81919c49d9a02bcb7d05&account_id=personal) separately indexes the December 15 recording ending in `21-48-40.mkv` at 01:57.17, 01:59.69, 02:01.05 and 02:03.35 for hover, pickup, threshold and release. Those are prior notes.

Our [cue routing](../../client-unity/Assets/Scripts/BattleCues.cs) uses hand focus, land drag on pickup and a confirmed Mountain or nonbasic landing. Other basics have no dedicated landing in this path. [Impact sounds](../../client-unity/Assets/Scripts/BattleSounds.cs) distinguish ordinary, heavy and winning hits. A winning cue depends on receiving the result by contact. The defeat title has no dedicated cue. Check the mix in the sandbox before adding sounds.

## Four-player Commander

Our table seats opponents left, across and right in turn order. [Avatars](../../client-unity/Assets/Scripts/Avatars.cs) separate the active turn ring from the priority glow. The attack banner names the chosen defender. Switching portraits changes the defender for subsequent selections. Player-directed attack lines give way to block lines once blocked. Check a split attack at 720p and ask who owns the turn, who can respond and which player each creature attacks after blocks. No four-player visual judgment yet.

## Ranked review priorities

1. **Action meaning.** The stack and the phase button can give different instructions. Study the label above first. Preserve the distinct pass-until-my-turn control and all rules.
2. **Opening hand.** Check the seven cards, play order and Keep count together before proposing any layout change.
3. **Combat and results.** Verify defender identity through a block, then the last impact through defeat, earned rewards and the return destination. Watch for a loss screen covering the final hit.

## Build and limits

[STATUS](../STATUS.md) identified `local/combined-2026-12-21` at `dba4a76` as installed at review start. Reviewed `claude/project-thread-kc87ji` at `2a5dbd2` and checked the Packs-only follow-up `e7dfcb7`. The core board, battle cues and result controller match the installed baseline. Setup previews and battlefield showcases do not establish a playable match on that build. No matching build-identified Unity duel or Commander capture was found. No game or save changes, Unity testing or visual approval.

The December 16 desktop clip ending in `17.49.01.15.mp4` shows Play and deck browsing at 02:25–02:41 and Home by 02:44. Build unknown. These samples cover menus only.

Source checkpoints in [Board.cs](../../client-unity/Assets/Scripts/Board.cs) include ApplyState, PlaceHand, MoveHandCard, WriteStackSign, Strike and OnGameOver. See also [phase track](../../client-unity/Assets/Scripts/PhaseTrack.cs), [arrows](../../client-unity/Assets/Scripts/Arrows.cs), [effects](../../client-unity/Assets/Scripts/BattleFx.cs), [match lifecycle](../../client-unity/Assets/Scripts/PlanesApp.cs) and [menu return](../../client-unity/Assets/Scripts/MainMenu.cs).

[Capture request](../archive/2026-12-21-step-9-1-full-match-review.md) · [9.2 brief](Step-9.2-Priority-and-Stack.md)
