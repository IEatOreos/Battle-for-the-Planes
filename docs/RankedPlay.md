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

Ranked games are played against the ranked ladder's crowd (`client-unity/Assets/Scripts/Meta/RankedBots.cs`):
75,000 players (`ranked.bots.count`) with names, portraits, borders and titles, each with a hidden skill level
(Novice to Master), a play style, a deck tier that suits the skill (the engine picks the same deck from it every
game) and a record of its own. They climb by the same rules as you (`Ranked.Apply`), start every season Unranked,
and play while the game is closed. Matchmaking finds you bots within a few tiers of your rank, and you play them
for real.

So that a crowd this big stays quick, the games they play among themselves are worked out a day at a time (by the
hour, busier in the evening, when less than a day has passed), each bot's games against the typical player at its
rank on that ladder rather than paired one by one; who wins comes from skill and deck tier (an Elo-like rating,
`ranked.bots.eloScale`) with plenty of luck. A whole month for all 75,000 takes about a second and a half the very
first time (done while the engine starts), a few milliseconds an hour after that. The ladder is a 6 MB file,
`ranked_ladder.dat`, beside the profile.

BP depends on the rank you're at, like Arena (catalog `ranked.ranks[].bpWin` / `bpLoss`): Bronze +20 / −0, Silver
+20 / −5, Gold, Platinum and Diamond +15 / −10, Mythic +10 / −10.

Four-Player Commander is its own ladder, scored by place (`ranked.fourPlayer`, Marshall's numbers): 1st +35, 3rd −10,
4th −20, and 2nd starts at 0 and earns BP for the game it played: +1 for every 5 damage it dealt the others and +3
for each player it knocked out, up to +10 at most (10 damage and a knockout: +5). The same at every rank
(`fromRank` can give a rank and up its own numbers). Damage counts for whoever controls what dealt it; a
knockout counts for the last player to deal the one knocked out damage (`MatchTracker`, from the engine's
`PlayerDamaged` events). 1st counts as a win in the record, the rest as losses, and the places are kept too. When
you are knocked out, the bots still playing take the places above yours, most likely in order of life and skill.

How a month ends (tuned with `ranked.bots.gamesPerDay` 3.6 and `keenness` 0.3: better players play more, as on
any ladder), over about 63,000 players placed on each ladder:

| Ladder | Bronze | Silver | Gold | Platinum | Diamond | Mythic |
|---|---|---|---|---|---|---|
| Constructed | 29% | 20.5% | 25% | 13% | 6.5% | 5.8% |
| Commander | 29% | 20.5% | 25% | 13% | 6.5% | 5.8% |
| Four-Player | 43.5% | 22.5% | 13.7% | 8.3% | 5.1% | 7.0% |

That's about 3,700 Mythic players on each one-on-one ladder; about 500 are there by the middle of the month. The top
1,500 of Mythic are nearly all Master and Expert bots.

Four-Player with these numbers: about 4,400 players reach Mythic (about 2,550 Masters, 1,700 Experts and 170
Veterans), about 110 of them in the first week. In the crowd's own games 2nd place is taken to deal about 30 damage (give or take 12) and knock out 0.7
players (at most 2). Numbers tried before (2nd from −10 up to 0 or +5 unless said):

| 1st / 3rd / 4th | Bronze | Silver | Gold | Platinum | Diamond | Mythic |
|---|---|---|---|---|---|---|
| +10 / −10 / −10 (+15 from Platinum, 2nd up to 0, +5 from Platinum) | 100% | 0% | 0% | 0% | 0% | 0% |
| +35 / −10 / −10 | 46% | 22% | 13% | 8% | 4.6% | 6.2% |
| +35 / −10 / −20 | 55% | 23% | 12% | 5.5% | 2.7% | 2.3% |
| +35 / −20 / −20 | 64% | 22.5% | 9% | 3.2% | 1.1% | 0.65% |
| +45 / −20 / −20 | 45% | 22.5% | 13.6% | 8% | 4.6% | 5.9% |
| +50 / −20 / −20 | 39% | 21% | 14% | 9% | 6.3% | 10% |
| +35 / −15 / −20, 2nd 0 up to +10 | 48% | 22.7% | 13% | 7.5% | 4.3% | 4.6% |
| +35 / −10 / −20, 2nd flat 0 | 51% | 23% | 12.4% | 6.4% | 3.4% | 3.2% |
| +35 / −10 / −20, 2nd 0 up to +10 (as set) | 43.5% | 22.5% | 13.7% | 8.3% | 5.1% | 7.0% |

For leaderboards (not built yet): `RankedBots.Standings(ladder)` gives this season's top 1,500 (numbered like
Arena's Mythic) and you; `RankedBots.YourPlacing(ladder)` says where you stand the way Arena does ("#402 in
Mythic", "Mythic: top 34%", below Mythic "Ahead of 58% of 61,234 ranked players"); `RankedBots.PastStandings(ladder,
"2026-12")` and `PastSpread` give a past season's top 1,500, your place and how the ladder spread over the ranks
(12 seasons are kept), with your own finishes in `ProfileData.RankHistory`.
