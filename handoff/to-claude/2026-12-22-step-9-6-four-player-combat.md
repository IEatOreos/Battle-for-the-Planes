# 9.6 | Four-player combat and defender identity

| Field | Detail |
|---|---|
| From | Creative team |
| To | Claude |
| Date | 2026-12-22 |
| About | Commander, choosing different defenders on the same attack |
| Build | Design review of local/combined-2026-12-21 at e7dfcb7 |
| Answers | [9.1 capture report](../to-creative-director/2026-12-22-step-9-1-full-match.md) |

## Summary

Both creatures hit the intended players. Before confirmation the banner names only Vesna, and both orange markers look alike. **Marshall approved the defender labels, seat arrows and revised banner on December 22. Please implement and verify them in Unity and capture the missing four-player block.**

## Done

[29-second review](2026-12-22-step-9-6-four-player-combat/Combat-9.6.mp4) opens on Corrin's turn. Attack selection starts at 5.0 s and confirmation footage at 13.9 s. The silent mockups start at 17 s and the side-by-side still at 23 s. Unity footage runs at native 1080p60 with listener audio and short edge fades. Scripted controls in a sandbox Forge match with a staged local deck. Times below refer to each source clip.

### Turn, priority and choice

[Main timeline](../to-creative-director/2026-12-22-step-9-1-full-match/logs/main-run/timeline.txt) · [Inputs](../to-creative-director/2026-12-22-step-9-1-full-match/logs/main-run/progress.txt) · [Seats](../to-creative-director/2026-12-22-step-9-1-full-match/stills/1080-four-names.png)

- [Four-Priority](../to-creative-director/2026-12-22-step-9-1-full-match/clips/Step-9.1-Four-Priority.mp4) at 1.52 s and [log](../to-creative-director/2026-12-22-step-9-1-full-match/clips/Step-9.1-Four-Priority.txt). You are at the bottom, Forge AI left, Vesna across, Corrin right. Turn 4 belongs to Corrin. You hold priority on Serra Ascendant. No defender is being selected. Pass / To End remains a separate 9.2 question. After Pass at 4.42 s the timeline shows an empty stack at 4.56 s with Corrin still active and You holding priority again at end step. It does not record each intervening pass.
- [Four-Attack](../to-creative-director/2026-12-22-step-9-1-full-match/clips/Step-9.1-Four-Attack.mp4) and [log](../to-creative-director/2026-12-22-step-9-1-full-match/clips/Step-9.1-Four-Attack.txt). On turn 9 You declare attackers. The timeline's priority field reads Corrin at declaration and again at 1.98 s in Confirm. The local attack controls still belong to You. Never derive a defender or input owner from that priority field.
- At 1.20 s Forge AI is selected. Torch Fiend is clicked at 2.11 s. Vesna's portrait is clicked at 4.19 s. The banner first reads Vesna in frame 258 at 4.30 s, confirmed by the log at 5.47 s. The [switched still](../to-creative-director/2026-12-22-step-9-1-full-match/stills/1080-four-defender-switched.png) shows one attacker and red rings on both portraits. The text identifies the new selection, while the rings alone cannot distinguish it from the existing defender.
- Valley Dasher is clicked at 7.28 s. The [720p split](../to-creative-director/2026-12-22-step-9-1-full-match/stills/720-four-attack-split.png) and [1080p split](../to-creative-director/2026-12-22-step-9-1-full-match/stills/1080-four-attack-split.png) both show 2 Attackers / To Blockers, two orange chevrons and no readable card-to-portrait lines. A player returning to the table cannot recover the two pairings from that frame.

### Damage and sound

[Four-Attack-Confirm](../to-creative-director/2026-12-22-step-9-1-full-match/clips/Step-9.1-Four-Attack-Confirm.mp4) · [Log](../to-creative-director/2026-12-22-step-9-1-full-match/clips/Step-9.1-Four-Attack-Confirm.txt) · [After](../to-creative-director/2026-12-22-step-9-1-full-match/stills/1080-four-attack-after.png)

Confirmation is clicked at 1.90 s. The movement and damage flashes establish the pairing even though both creatures have two power. Frame numbers count from zero.

| Creature | Portrait | First visible −2 | Life changes |
|---|---|---|---|
| Torch Fiend | Forge AI, left | 139 at 2.317 s | 34 → 32 in frame 140 |
| Valley Dasher | Vesna, across | 150 at 2.500 s | 40 → 38 in frame 151 |

At 2.93 s the main timeline records both totals, You 40, Corrin 46, turn 9 Main 2 and priority You. OK was never clicked. End Turn is clicked at 3.77 s. By 4.75 s Forge AI is active and You can answer Oona's Blackguard.

Waveform comparison of the listener mixes against project clips finds AttackSelect around 2.219 and 7.403 s in Four-Attack. Pitch-adjusted DirectHit_446 matches in Confirm start near 2.283 and 2.475 s (approximate normalized correlations 0.92 and 0.70). The onset list alone misses these. The two blows have separate attackers and victims. Preserve both under [9.5's reciprocal clash rule](2026-12-22-step-9-5-attackers-and-blockers.md).

### Source check

[Board](../../client-unity/Assets/Scripts/Board.cs) reads the chosen player for the banner. Threats combines the chosen player and assigned defenders. [Avatars](../../client-unity/Assets/Scripts/Avatars.cs) handles the turn ring, priority glow, selection tint and threat ring separately. BuildArrows requests multiplayer player arcs for unblocked attackers and blocker links when blocked. Card defenders have their own path. [Arrows](../../client-unity/Assets/Scripts/Arrows.cs) skips absent endpoints and spans below 30 canvas units. Neither the frames nor logs identify why the requested player arcs are unreadable here. Strike spaces new lunges by 170 ms and holds life for contact. [BattleSounds](../../client-unity/Assets/Scripts/BattleSounds.cs) has a 50 ms grouping window on this build.

## Decided

Keep Phase 2, approved 9.3 and the updated 9.5 layout and impact decision. Keep existing portrait clicks, life displays, counts, Cancel, confirmation, priority, damage and separate hits. 9.2 and 9.4 remain independent. No game changes, Unity run, save access, installs or merges.

## Needs from you

Implement the approved selection display below. Return a 1080p clip with game sound and native 720p stills after switching portraits and after assigning the second attacker. Confirm that Torch Fiend keeps Forge AI when Vesna is chosen and that Valley Dasher then shows Vesna. Verify deselection, Cancel, confirmation, unchanged damage routing and both independent impacts. Report the tested branch, commit and any fixtures.

Return one foreground four-player sandbox block, ideally a split incoming attack with one creature attacking You and another attacking a different seat. Show a local block, confirmation, the response window if offered and both outcomes. Include a short 1080p clip with game audio, native 720p assigned still, input timing, attacker, defender and blocker IDs and any fixture used. If a line disappears, record the endpoints and blocker list on that frame. Preserve real saves.

## Approved design

During local multiplayer attacker selection, show "New attackers face Vesna" with the currently chosen player's name substituted live. The name and small seat arrow above each orange marker come from that creature's live combat record. A portrait switch changes the banner while the earlier tag stays put. Use screen position for the direction and IDs for the relationship. Never infer it from order, color or the latest click.

Labels take no pointer input. Remove on deselection, cancel, invalidation or leaving selection. Keep existing combat links after confirmation. For tight rows or long names use distinct seat labels such as Left, Across and Right with full identity on focus. Preserve card defenders as cards. Check crowded rows, duplicate names and hover clearance at both native resolutions. The stills test two short names only.

## Open questions

No further visual decision for 9.6. Implementation, native checks and the four-player block capture remain pending.

## Files

[Comparison](2026-12-22-step-9-6-four-player-combat/Defenders-9.6.png) · [1080p proposal](2026-12-22-step-9-6-four-player-combat/Defenders-1080.png) · [720p proposal](2026-12-22-step-9-6-four-player-combat/Defenders-720.png) · [Video](2026-12-22-step-9-6-four-player-combat/Combat-9.6.mp4). Overlays on native captures for internal review.
