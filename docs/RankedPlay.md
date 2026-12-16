# Ranked Play handoff for Claude

## Where to look

From `E:\Battle-for-the-Planes\Video Recordings of Arena\`:

| Recording | Time | Reference |
| --- | --- | --- |
| Full Match.mp4 | 00:08–00:13 | Play → Find Match → Ranked. Ranked is visible from 00:09.03 until 00:12.33. Pause at 00:10 for the layout. |
| Profile Page.mp4 | 00:16–00:21 | Profile overview with the two current ranks. |
| Profile Page.mp4 | 00:23–00:32 | Season Rewards. Pause at 00:24 for the reward rows and both rank badges. |

Local stills are in `client-unity/Builds/RankReview/Ranked.png` and `SeasonRewards.png`. Builds is Git-ignored. The Full Match recording switches back to Play and launches a bot match. It does not demonstrate a ranked match, post-match progression or a Best of 3 selection.

## Build the selector first

Extend `client-unity/Assets/Scripts/MainMenuPlayBlade.cs`. Keep the current deck browser, navigation, background and close button. Ranked is a mode within Find Match. Selecting it should update the drawer and eligible decks in place.

1. Keep the existing 1520 / 400 split at 1920 × 1080. In `BuildBladeSide`, use a dark translucent drawer with a narrow glowing amber left edge. Keep Events, Find Match and Recently Played across the top. Find Match has a blue underline. Ranked has an amber top edge, a bronze diamond and a softly lit tile. Reuse `Art/icon/ranked.png`. The reference calls the third mode Brawl. Keep our Commander label unless the game mode changes.
2. In `BuildBladeQueues`, show **Best of 1** only in Ranked, between the mode tiles and the rows. Put the 1 inside an outlined diamond with a second offset outline. The existing layout has room near local Y 145. Keep this a fixed indicator until a second match length is supported.
3. Match the reference order below. Retain the existing 62-unit row spacing, with the first center near local Y 80. Use dark horizontal strips, fine separators and an empty outlined diamond at left. Selected rows get a glowing amber diamond. The reference shows a blue exclamation marker on Standard. Its meaning is unconfirmed. Only display it for a defined notice.

| Order | Queue | Current project |
| --- | --- | --- |
| 1 | Standard Ranked | Existing, selected by default |
| 2 | Alchemy Ranked | Existing |
| 3 | Historic Ranked | Existing |
| 4 | Pioneer Ranked | Missing. Add a disabled entry until supported. |
| 5 | Timeless Ranked | Existing |
| 6 | Competitive Brawl | Missing. Keep disabled pending rules support. Commander and Brawl need separate eligibility checks. |

4. Keep My Decks and Starter Decks collapsible on the left, five deck boxes per row, mana symbols above the name strips, Edit Deck at lower left and Play at lower right. Preserve scroll when possible. Recheck selection on queue changes and clear an invalid deck. Show a short reason when Play is disabled.

## Before enabling ranked matches

- Existing ranked queues have `Works = false`. Keep that guard. `FitsQueue` currently distinguishes only constructed and Commander decks. Add format legality and ownership checks shared by the displayed button and `BladePlay`. Validate again on the server.
- `BladePlay` currently leads to `OpenBattleSetup()`. Route enabled ranked queues through a dedicated ranked start flow. Do not send players to a bot match or award rank for ordinary Play, Watch or bot games. Decide the opponent model and ranking rules before enabling it.
- For Profile, add a Season Rewards view in `MainMenuProfile.cs`. Show the season countdown, Constructed and Limited tabs, six rows from Bronze through Mythic on the left and separate current-rank emblems on the right. Use the project's reward catalog. The recording shows example balances and ranks, not progression rules.
- Test switching Play → Ranked → Play, all six row selections, no eligible deck, an invalid saved deck, a locked queue and reopening the drawer. Confirm normal Bot Match still works. Test the eventual ranked result path for exactly one update per completed match.

## Ranked bots and the Four-Player ladder (built)

Ranked games are played against ranked bots (`client-unity/Assets/Scripts/Meta/RankedBots.cs`): 400 players with
names, portraits, borders and titles, each with a hidden skill level (Novice to Master), a play style, a deck tier
that suits the skill (the engine picks the same deck from it every game) and a record of its own. They climb by the
same rules as you (`Ranked.Apply`), start every season Unranked, and play each other while the game is closed (hour
by hour, more in the evening, paired near their rank), so the ladder fills from Bronze up with the strongest and
busiest bots at the top. Matchmaking pairs you with bots within a few tiers of your rank.

BP depends on the rank you're at, like Arena (catalog `ranked.ranks[].bpWin` / `bpLoss`): Bronze +20 / −0, Silver
+20 / −5, Gold and Platinum +15 / −10, Diamond and Mythic +10 / −10.

Four-Player Commander is its own ladder. A game scores by place (`ranked.placeShares`): 1st twice a win, 2nd half a
win, 3rd minus half a loss, 4th minus a loss. 1st counts as a win in the record, the rest as losses, and the places
are kept too. When you are knocked out, the bots still playing take the places above yours, most likely in order of
life and skill.

For leaderboards (not built yet): `RankedBots.Standings(ladder)` lists this season's board (bots and you, by BP),
`RankedBots.PastStandings(ladder, "2026-12")` a past season's, from each bot's `Seasons` and your
`ProfileData.RankHistory`.
