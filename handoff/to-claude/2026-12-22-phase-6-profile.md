# Phase 6 | Profile, ranks, collection and customization

| Field | Detail |
|---|---|
| From | Creative team |
| To | Claude |
| Date | 2026-12-22 |
| About | 6.1–6.6 approved design and 6.7 implementation handoff |
| Build | Design only. Profile source reviewed on claude/project-thread-kc87ji at 69f1fb0. |
| Answers | Marshall requested Phase 6 in the current conversation alongside Phase 9. |

## Summary

**Approved for implementation by Marshall on December 22, 2026.** Build the Phase 6 design as shown, including animation and sound. Keep the existing Profile routes, account data, cosmetics, ranking rules and economy. Use live data in Unity. Treat the preview values as examples.

[Motion with menu cues](2026-12-22-phase-6-profile/Profile-6.mp4) · [Interactive review of 19 states](2026-12-22-phase-6-profile/Profile-6.html) · [Overview](2026-12-22-phase-6-profile/Overview-6.png) · [Border comparison](2026-12-22-phase-6-profile/Borders-6.png)

## Done

### 6.1 · Reference and current game

Reviewed Marshall’s December 12 Profile Page recording ending in `15.01.19.04.mp4`. At 00:16 identity and rank read on the left with the portrait on the right. At 00:32 the reward list and current ranks share the page. At 01:52 set symbols lead to a detail column. At 02:08 cosmetics surround the avatar. At 02:24 and 02:40 titles and portraits have separate pickers with a larger preview. The intervening Mastery footage belongs to Phase 7.

[MainMenuProfile.cs](../../client-unity/Assets/Scripts/MainMenuProfile.cs) already supports Overview, Customization, Set Collection, rename, record, mastery, four pickers, trying a border on another owned portrait and confirmed purchases. [MainMenuRanked.cs](../../client-unity/Assets/Scripts/MainMenuRanked.cs) has three ladders, rewards, All Ranks and Play ranked. Preserve these paths. The reference’s two ladders and unrelated cosmetics do not change our game.

The motion study and stills are design renders using existing project art. Aurelia, statistics, dates, ownership, pack balances and rarity counts are demonstration data. Set and cosmetic grids show excerpts. The HTML changes only its displayed samples. Use the dropdown, arrows or Show controls. No game commands, writes or purchases are connected. The existing global navigation remains authoritative.

### 6.2 · Overview

Show the editable name and title once, with three equal-sized ladder positions in the left column. Place progression immediately below. Keep the framed avatar and Customize on the right, followed by games, wins and win rate. Collect all eight statistics under View full record, including ranked games, quests, packs, achievements and cosmetics. Return focus to the link on dismissal. Show a dash for an undefined win rate. Preserve rename validation, long-name truncation with full inspection and the no-title state.

The reference canvas is 1920 × 1080. Keep navigation and bottom tabs fixed. Ladder centers sit near x 238, 520 and 802. The overview portrait centers near (1452,447). Preserve the existing wallpaper setting. The study uses the project’s Mastery feature art under a dark local gradient. Test a bright and a dark wallpaper before sign-off.

### 6.3 · Ranks and season rewards

Opening a rank should keep the selected ladder obvious. Align the current emblem, seasonal record and next tier on the left. Put the six reward rows on the right with today’s rank highlighted. All Ranks shows tiers 4 through 1, with the current tier ringed. Keep every emblem in the same size box. Provide a clear return to Overview.

- Read live `Ranked` state and [catalog](../../client-unity/Assets/Resources/Meta/catalog.json). Current normal tier width is 50 BP. Use unranked placement guidance before a first game and the existing Mythic and placing text above the final tier. Never draw a fictitious next tier.
- Keep the source’s total season BP, standings when available, rank floor, season end, Four-Player placing breakdown and rules accessible in detail, including text beyond the sample. Keep the correct ranked queue, actual three ladder records and current season’s Inbox delivery.
- Never issue rewards, reset season data or start a match from hovering, switching tabs or reopening this page. Keep the source’s live calculations for all gains and losses.

### 6.4 · Set Collection

A selected set gets a gold ring with its code, percentage and full name. Others keep a quieter progress arc. The right column shows the selected set’s name, year, counts for common, uncommon, rare and mythic, and the total. Use the available product image or existing symbol fallback. The small sample grid can scroll through the engine list. Avoid clipping long names at 720p.

- Distinguish loading, an empty list, missing counts, zero owned and a complete collection. A negative pending percentage stays hidden. Keep an explicit empty state before indexing the first set. Use one consistent ownership definition across the ring and detail. Avoid showing 100% from rounding while cards are missing.
- `OnMetaMessage` can rebuild the page on a selected set reply. Retain selection, scroll and focus by set code. A late reply for A after selecting B can fill A’s cell only. Animate changed bars together once, with final numerals available immediately.
- Carry the selected set into Packs or Store. Preserve the existing Aetherdrift Play and Collector priority. When neither has stock, keep Buy packs available. Opening the Store never spends coins.

### 6.5 · Customization and pickers

Keep the sleeve, central player portrait, title and border as four independent choices. A gold focus ring means **preview**. A cyan check means **equipped**. A lock remains visible at small sizes, with the actual unlock condition in detail. Show the equipped item’s name throughout preview. Use words and symbols as well as color.

| Case | Expected result |
|---|---|
| Copper Oath in use | Equipped check stays on it while browsing. No redundant equip action. |
| Sun Laureate owned | Use this border is the only commit. In the sample it is available after 25 lifetime wins. |
| Phoenix Ascendant locked | Explain the Mastery level 80 requirement. No purchase action. |
| Tideglass in Store | Show the live price, currently 1,250 coins. Insufficient funds gets an explanation. Confirm explicitly. Cancel spends nothing. Purchase grants ownership once and leaves equipping separate. |
| Try Sun Laureate on Portrait 11 | Preview the different wearer, then apply the border to the player’s actual Portrait 9. Keep the equipped avatar unchanged. Back without applying discards the draft. |
| Avatar, sleeve or title | Preserve commander art, loading and fallback avatar, no title, equipped/owned/locked states and accessible unlock details. Restore the same item after refresh. |

Use the appropriate large and small portrait sources. Follow [Borders.Opening](../../client-unity/Assets/Scripts/Meta/Borders.cs) per ID. Test 620 and 640 openings, top ornaments and the guild borders. The large sleeve is 300 × 420 and the smaller study uses 180 × 252. Preserve the 5:7 ratio. At narrow sizes wrap labels or reduce columns. Retain all entries from the live catalog. The study’s sample order is illustrative.

### 6.6 · Motion and audio

Apply the [project motion standard](../creative-steps/Motion-Standard.md). Carry the selected object across the transition. Keep the navigation steady. Use a short local focus light for hover and keyboard focus. A click should compress immediately, then the selected panel should respond. Avoid restarting the whole screen on a data refresh. Reserve confirmation sound for accepted changes.

| Reel time | What to compare in Unity |
|---|---|
| 0.0–2.6 s | Overview entry. Let the portrait settle, highlight the active Profile tab and keep the three rank emblems still. |
| 2.6–8.9 s | Constructed → Commander → Four-Player. Move the underline and change the reward highlight together. Ease the BP fill over about 300 ms. Clear the previous value on Unranked. |
| 8.9–13.6 s | Aetherdrift → Lorwyn Eclipsed. Retain the grid and animate only the outgoing selection, incoming focus and corresponding detail values. |
| 13.6–18.55 s | Customize → sleeves → back. Keep the viewed sleeve proportional and return focus to its region. |
| 18.55–25.4 s | Equipped → Mastery lock → Store item. Change the preview in about 180 ms. Preserve the equipped check while the action changes. |
| 25.4–30.0 s | Owned border → another wearer. Keep the border centered while only the portrait changes. |
| 30.0–35.5 s | Apply → Customization → Overview. Move the border onto the actual portrait over about 300 ms. Show one confirmation. Keep the selected border when returning. |

The study uses existing menu cue files 20, 70, 71, 73, 63, 58, 16, 74 and 79. They illustrate timing. Reuse production bindings where present. No duplicate sounds on rebuild or same-item click. Reduced motion retains labels, checks, selected positions and immediate values with short contrast changes. Mute suppresses all cues independently.

## Decided

The three ladders, equal emblem footprints, live save data, coins-only buying, individual unlock rules, separate preview and equip, and the global motion direction are established. Marshall approved the compact record, three-ladder rank and rewards layout, set collection, all four cosmetic pickers, preview and equip behavior, animation and sound. Keep Phase 9 and Phase 6 evidence separate.

## Needs from you

Implement the approved changes and run the [6.8 Unity review route](../creative-steps/Step-6.8-Profile-Unity-Review.md) on disposable profiles. Return native clips, stills, event traces, branch, revision and save comparison in one dated reply. Identify any differences from the concept. Leave installation and merges to Marshall.

## Open questions

No design decisions remain before implementation. Return the sandbox build evidence for Step 6.8 in this conversation. Final Unity sign-off, installation and merge remain separate.

## Files

The folder beside this note contains the self-contained HTML review, 35.5-second 1080p motion study with sound, two 1080p PNGs and two [720p overview](2026-12-22-phase-6-profile/Overview-720.png) and [border](2026-12-22-phase-6-profile/Borders-720.png) checks. All work stays in this project and conversation.
