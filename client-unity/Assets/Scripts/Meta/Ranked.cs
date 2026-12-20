// Battle for the Planes - ranked play: three ladders, Constructed (60-card decks), Commander (one-on-one) and
// Four-Player (a Commander free-for-all), each with its own season rank. Everyone, you and every ranked bot
// (RankedBots.cs) alike, starts Unranked. A ranked game places you in Bronze Tier 4; after that every win adds
// Battle Points (BP) and every loss takes them away. Like Arena, the numbers depend on the rank you are at:
// low ranks give more for a win and take less for a loss (each rank's bpWin / bpLoss in the catalog). Each tier
// takes bpPerTier BP:
//
//   Bronze 4, 3, 2, 1  ->  Silver 4..1  ->  Gold 4..1  ->  Platinum 4..1  ->  Diamond 4..1  ->  Mythic
//
// A four-player game scores by place (the catalog's fourPlayer): 1st +35, 3rd -10, 4th -20, and 2nd starts at 0
// and earns BP for the game it played: +1 for every 5 damage it dealt to the others and +3 for each player it
// knocked out, up to +10 at most. (fromRank can give a rank and up its own numbers.) 1st place counts as a win in
// the record, the others as losses.
//
// Like Arena, once you reach a rank you keep it for the season: a loss never drops you below its Tier 4.
// A season is one calendar month. When a new one starts, each ladder you played sends its season reward to the
// inbox (by the rank you ended on) and goes back to Unranked.
//
// The numbers, the rank names and colors and the rewards come from the catalog's "ranked" section
// (Resources/Meta/catalog.json). The pictures are art slots (rank/<rank>_<tier>, rank/mythic, rank/unranked...;
// see RankArt.cs and docs/art-slots.md), so the real emblems drop in without touching this code.
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Planes
{
    /// <summary>One ladder's season: its BP and record. Saved in the profile.</summary>
    public class RankState
    {
        public string Season = "";
        public bool Placed;         // false: Unranked (no ranked game this season yet)
        public int Bp;
        public int Wins, Losses;
        /// <summary>Four-Player: how often you finished 1st, 2nd, 3rd and 4th (null on the one-on-one ladders).</summary>
        public int[] Places;
        /// <summary>The highest step reached this season (-1: none yet), for leaderboards.</summary>
        public int PeakStep = -1;
        /// <summary>When the last ranked game on this ladder ended (ISO 8601), for leaderboards' ties.</summary>
        public string LastGame;
    }

    /// <summary>Where a ladder ended a season: kept for the player (ProfileData.RankHistory) and every ranked bot,
    /// for leaderboards of past seasons.</summary>
    public class SeasonFinish
    {
        public string Season, Ladder;
        public int Step, Bp, Wins, Losses, PeakStep;
        public int[] Places;
    }

    /// <summary>What one ranked game did to a ladder (shown on the result screen).</summary>
    public class RankChange
    {
        public string Ladder;
        public int BpBefore, BpAfter, StepBefore, StepAfter;
        public bool Won, WasUnranked;
        /// <summary>Four-Player: your place (1 to 4) and the number of seats; 0 in a one-on-one game.</summary>
        public int Place, Seats;
        /// <summary>Four-Player: the damage you dealt the others and the players you knocked out (2nd place earns
        /// BP back for them).</summary>
        public int Damage, Kills;
        public bool Promoted { get { return StepAfter > StepBefore; } }
        public bool Demoted { get { return StepAfter < StepBefore; } }
        public string Line;         // "+10 BP  ·  Constructed Rank: Bronze Tier 3  (10 / 50 BP)"
    }

    public static class Ranked
    {
        public const string Constructed = "constructed", Commander = "commander", FourPlayer = "fourplayer";
        public static readonly string[] Ladders = { Constructed, Commander, FourPlayer };

        /// <summary>The ladder the next game counts toward (set by the Play menu's ranked queues), or null.</summary>
        public static string Pending;
        /// <summary>The ladder of the game being started (set when Start is pressed, read when the game begins).</summary>
        public static string Current;

        /// <summary>Ranks below Mythic times their four tiers: step 0 is Bronze Tier 4, step 20 is Mythic.</summary>
        public const int Steps = 20;
        public const int MythicRank = 5;

        static JObject Cfg { get { return Catalog.Data["ranked"] as JObject ?? new JObject(); } }
        /// <summary>The BP a win adds and a loss takes when no rank sets its own.</summary>
        public static int BpWin { get { return Math.Max(0, Cfg.Value<int?>("bpWin") ?? 10); } }
        public static int BpLoss { get { return Math.Max(0, Cfg.Value<int?>("bpLoss") ?? 10); } }

        /// <summary>The BP a win adds at a rank (0 Bronze ... 5 Mythic; Unranked plays as Bronze).</summary>
        public static int BpWinAt(int rank)
        {
            var d = RankDef(Mathf.Clamp(rank, 0, MythicRank));
            return Math.Max(0, (d != null ? d.Value<int?>("bpWin") : null) ?? BpWin);
        }

        /// <summary>The BP a loss takes at a rank (never below the rank's Tier 4; see FloorBp).</summary>
        public static int BpLossAt(int rank)
        {
            var d = RankDef(Mathf.Clamp(rank, 0, MythicRank));
            return Math.Max(0, (d != null ? d.Value<int?>("bpLoss") : null) ?? BpLoss);
        }

        /// <summary>The rank a step plays at for BP: Unranked (-1) plays as Bronze.</summary>
        static int RankForBp(int step) { return step < 0 ? 0 : RankOf(step); }

        static JObject FourCfg { get { return Cfg["fourPlayer"] as JObject ?? new JObject(); } }

        /// <summary>Four-Player's numbers at a step: the catalog's fourPlayer, with the last of its "fromRank"
        /// entries that the step's rank has reached laid over it (none at the moment).</summary>
        static JObject FourRule(int step)
        {
            var rule = FourCfg;
            var from = rule["fromRank"] as JArray;
            if (from == null) return rule;
            int rank = RankForBp(step);
            JObject best = null;
            int bestRank = -1;
            foreach (var e in from.OfType<JObject>())
            {
                int r = Array.FindIndex(Enumerable.Range(0, MythicRank + 1).ToArray(), k => RankId(k) == (e.Value<string>("rank") ?? "").ToLowerInvariant());
                if (r >= 0 && r <= rank && r >= bestRank) { best = e; bestRank = r; }
            }
            if (best == null) return rule;
            var merged = (JObject)rule.DeepClone();
            foreach (var kv in best) if (kv.Key != "rank") merged[kv.Key] = kv.Value;
            return merged;
        }

        /// <summary>Four-Player: the BP of each place at a step, before 2nd's comeback (catalog fourPlayer.places:
        /// [35, 0, -10, -20]); a three-player table uses 1st, 2nd and the last.</summary>
        public static int PlaceBp(int place, int seats, int step = -1)
        {
            var list = FourRule(step)["places"] as JArray;
            int[] d = list != null && list.Count >= 2 ? list.Select(x => (int)x).ToArray() : new[] { 10, -10, -10, -10 };
            place = Mathf.Clamp(place, 1, Math.Max(2, seats));
            return place <= 2 ? d[place - 1] : d[Math.Min(d.Length - 1, Math.Max(2, d.Length - 1 - (seats - place)))];
        }

        /// <summary>Four-Player: the most 2nd place can end on at a step (catalog fourPlayer.secondUpTo: +10).</summary>
        public static int SecondUpTo(int step = -1) { return FourRule(step).Value<int?>("secondUpTo") ?? 0; }
        /// <summary>Four-Player: damage dealt for each BP 2nd place earns back (5), and BP per player knocked out (3).</summary>
        public static int DamagePerBp { get { return Math.Max(1, FourCfg.Value<int?>("damagePerBp") ?? 5); } }
        public static int BpPerKill { get { return Math.Max(0, FourCfg.Value<int?>("bpPerKill") ?? 3); } }

        /// <summary>What 2nd place earns back for its game: +1 per 5 damage dealt, +3 per player knocked out.</summary>
        public static int Comeback(int damage, int kills) { return Math.Max(0, damage) / DamagePerBp + Math.Max(0, kills) * BpPerKill; }

        /// <summary>The BP a result moves at a step (before the floor). One-on-one: the rank's win or loss.
        /// Four-Player: the place's BP (FourRule); 2nd earns back <see cref="Comeback"/> for the
        /// <paramref name="damage"/> it dealt and the <paramref name="kills"/> it made, up to SecondUpTo.</summary>
        public static int BpFor(int step, int place, int seats, int damage = 0, int kills = 0)
        {
            if (seats <= 2)
            {
                int rank = RankForBp(step);
                return place <= 1 ? BpWinAt(rank) : -BpLossAt(rank);
            }
            int bp = PlaceBp(place, seats, step);
            if (place == 2) bp = Math.Max(bp, Math.Min(SecondUpTo(step), bp + Comeback(damage, kills)));
            return bp;
        }

        /// <summary>What a win and a loss do at a ladder's current rank: "win +20 BP, a loss costs nothing".
        /// Four-Player: "1st +35, 2nd 0 to +10, 3rd −10, 4th −20 BP".</summary>
        public static string RulesLine(string ladder)
        {
            int step = Step(ladder);
            if (ladder == FourPlayer)
            {
                int third = PlaceBp(3, 4, step), fourth = PlaceBp(4, 4, step);
                return "1st " + Signed(PlaceBp(1, 4, step)) + ", 2nd " + (PlaceBp(2, 4, step) == 0 ? "0" : Signed(PlaceBp(2, 4, step))) + " to " + (SecondUpTo(step) == 0 ? "0" : Signed(SecondUpTo(step))) + ", "
                       + (third == fourth ? "3rd and 4th " + Signed(third) : "3rd " + Signed(third) + ", 4th " + Signed(fourth)) + " BP";
            }
            int win = BpFor(step, 1, 2), loss = -BpFor(step, 2, 2);
            return "win +" + win + " BP, " + (loss == 0 ? "a loss costs nothing" : "loss −" + loss + " BP");
        }

        /// <summary>"12 damage, 1 knockout": what 2nd place earns BP back for.</summary>
        public static string GameLine(int damage, int kills)
        {
            return Math.Max(0, damage) + " damage, " + Math.Max(0, kills) + (kills == 1 ? " knockout" : " knockouts");
        }

        public static string Signed(int bp) { return bp > 0 ? "+" + bp : bp < 0 ? "−" + (-bp) : "±0"; }

        public static string Ordinal(int n)
        {
            return n + (n % 100 >= 11 && n % 100 <= 13 ? "th" : n % 10 == 1 ? "st" : n % 10 == 2 ? "nd" : n % 10 == 3 ? "rd" : "th");
        }
        public static int BpPerTier { get { return Math.Max(1, Cfg.Value<int?>("bpPerTier") ?? 50); } }
        public static int MythicBp { get { return Steps * BpPerTier; } }

        // ------------------------------------------------------------------ names

        static readonly string[] DefaultRanks = { "Bronze", "Silver", "Gold", "Platinum", "Diamond", "Mythic" };
        static readonly string[] DefaultColors = { "#D08A55", "#B9C6D8", "#F2C14E", "#58C7A4", "#A893FF", "#FF5A2A" };

        public static JObject RankDef(int rank)
        {
            var list = Cfg["ranks"] as JArray;
            return list != null && rank >= 0 && rank < list.Count ? list[rank] as JObject : null;
        }

        public static string RankId(int rank) { return RankName(rank).ToLowerInvariant(); }

        public static string RankName(int rank)
        {
            var d = RankDef(rank);
            string n = d != null ? d.Value<string>("name") : null;
            return !string.IsNullOrEmpty(n) ? n : DefaultRanks[Mathf.Clamp(rank, 0, MythicRank)];
        }

        public static Color RankColor(int rank)
        {
            var d = RankDef(rank);
            return ArtSlots.Hex(d != null ? d.Value<string>("color") : null, ArtSlots.Hex(DefaultColors[Mathf.Clamp(rank, 0, MythicRank)], Color.white));
        }

        /// <summary>The season reward for ending the season at this rank.</summary>
        public static JArray Rewards(int rank)
        {
            var d = RankDef(rank);
            return d != null ? d["rewards"] as JArray ?? new JArray() : new JArray();
        }

        public static string LadderName(string ladder) { return ladder == Commander ? "Commander" : ladder == FourPlayer ? "Four-Player" : "Constructed"; }
        /// <summary>The kind of deck a ladder plays: "commander" or "constructed".</summary>
        public static string DeckKind(string ladder) { return ladder == Constructed ? Constructed : Commander; }
        public static int SeatsOf(string ladder) { return ladder == FourPlayer ? 4 : 2; }
        public static string LadderLabel(string ladder) { return LadderName(ladder) + " Rank"; }

        // ------------------------------------------------------------------ steps, ranks and tiers

        public static int StepOf(int bp) { return Mathf.Clamp(bp / BpPerTier, 0, Steps); }
        public static int RankOf(int step) { return step >= Steps ? MythicRank : Mathf.Max(0, step) / 4; }
        /// <summary>4 (lowest) to 1 (highest); 0 for Mythic.</summary>
        public static int TierOf(int step) { return step >= Steps ? 0 : 4 - Mathf.Max(0, step) % 4; }
        public static int StepFor(int rank, int tier) { return rank >= MythicRank ? Steps : rank * 4 + (4 - Mathf.Clamp(tier, 1, 4)); }

        /// <summary>"Bronze Tier 4", "Mythic"; "Unranked" for step -1.</summary>
        public static string StepTitle(int step)
        {
            if (step < 0) return "Unranked";
            int r = RankOf(step);
            return r >= MythicRank ? RankName(r) : RankName(r) + " Tier " + TierOf(step);
        }

        /// <summary>The art slot of a step's emblem: rank/unranked, rank/bronze_4 ... rank/diamond_1, rank/mythic.</summary>
        public static string ArtKey(int step)
        {
            if (step < 0) return "rank/unranked";
            int r = RankOf(step);
            return r >= MythicRank ? "rank/" + RankId(r) : "rank/" + RankId(r) + "_" + TierOf(step);
        }

        /// <summary>The lowest BP a loss can take you to: the start of the rank you reached.</summary>
        public static int FloorBp(int step)
        {
            if (step >= Steps) return MythicBp;
            return (Mathf.Max(0, step) / 4) * 4 * BpPerTier;
        }

        // ------------------------------------------------------------------ one result, for you and the bots alike

        /// <summary>Moves a ladder by one game's result: <paramref name="place"/> 1 is a win (in four-player, 1st);
        /// anything else a loss. BP moves by the rank's numbers and never drops below the floor of the rank
        /// reached. The first game places an Unranked ladder at Bronze Tier 4. Returns the change.</summary>
        public static RankChange Apply(RankState s, string ladder, int place, int seats, DateTime when, int damage = 0, int kills = 0)
        {
            var c = new RankChange { Ladder = ladder, Won = place == 1, WasUnranked = !s.Placed, BpBefore = s.Bp };
            if (seats > 2) { c.Place = place; c.Seats = seats; c.Damage = damage; c.Kills = kills; }
            c.StepBefore = s.Placed ? StepOf(s.Bp) : -1;
            s.Placed = true;
            int delta = BpFor(c.StepBefore, place, seats, damage, kills);
            if (delta >= 0) s.Bp += delta;
            else
            {
                int floor = FloorBp(Math.Max(0, c.StepBefore));
                s.Bp = Math.Max(Math.Min(s.Bp, floor), s.Bp + delta);
            }
            if (c.Won) s.Wins++;
            else s.Losses++;
            if (seats > 2)
            {
                if (s.Places == null || s.Places.Length < seats) { var p = new int[seats]; if (s.Places != null) Array.Copy(s.Places, p, s.Places.Length); s.Places = p; }
                s.Places[Mathf.Clamp(place, 1, seats) - 1]++;
            }
            c.BpAfter = s.Bp;
            c.StepAfter = StepOf(s.Bp);
            if (c.StepAfter > s.PeakStep) s.PeakStep = c.StepAfter;
            s.LastGame = when.ToString("s", System.Globalization.CultureInfo.InvariantCulture);
            return c;
        }

        /// <summary>The record of a season that ended, for the history.</summary>
        public static SeasonFinish Finish(RankState s, string ladder)
        {
            return new SeasonFinish
            {
                Season = s.Season, Ladder = ladder, Step = s.Placed ? StepOf(s.Bp) : -1, Bp = s.Bp, Wins = s.Wins, Losses = s.Losses,
                PeakStep = s.PeakStep, Places = s.Places != null ? (int[])s.Places.Clone() : null,
            };
        }

        // ------------------------------------------------------------------ the player's ladders

        public static RankState State(string ladder)
        {
            var d = Profile.Data;
            if (d.Ranked == null) d.Ranked = new Dictionary<string, RankState>();
            RankState s;
            if (!d.Ranked.TryGetValue(ladder, out s) || s == null) { s = new RankState { Season = SeasonId }; d.Ranked[ladder] = s; }
            return s;
        }

        public static bool IsUnranked(string ladder) { return !State(ladder).Placed; }
        /// <summary>-1 while Unranked.</summary>
        public static int Step(string ladder) { var s = State(ladder); return s.Placed ? StepOf(s.Bp) : -1; }
        public static int Rank(string ladder) { int st = Step(ladder); return st < 0 ? -1 : RankOf(st); }
        public static string Title(string ladder) { return StepTitle(Step(ladder)); }
        public static string ArtKeyOf(string ladder) { return ArtKey(Step(ladder)); }

        /// <summary>BP into the current tier and BP a tier takes (Mythic: BP past the Mythic line, and 0).</summary>
        public static int BpIntoTier(string ladder)
        {
            var s = State(ladder);
            if (!s.Placed) return 0;
            return StepOf(s.Bp) >= Steps ? s.Bp - MythicBp : s.Bp % BpPerTier;
        }

        /// <summary>The line under a Mythic emblem, where Arena shows a percentage: the BP past the Mythic line.</summary>
        public static string MythicLine(string ladder)
        {
            return BpIntoTier(ladder).ToString("N0") + " BP";
        }

        // ------------------------------------------------------------------ seasons

        public static string SeasonId { get { return Profile.Now().ToString("yyyy-MM"); } }

        /// <summary>"Planes December 2026".</summary>
        public static string SeasonName { get { return SeasonNameOf(Profile.Now()); } }

        static string SeasonNameOf(DateTime t)
        {
            string prefix = Cfg.Value<string>("seasonPrefix") ?? "Planes";
            return prefix + " " + t.ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>"3 firsts, 2 seconds, 4 thirds, 1 fourth".</summary>
        public static string PlacesLine(int[] places)
        {
            string[] one = { "first", "second", "third", "fourth" };
            var parts = new List<string>();
            for (int i = 0; i < places.Length && i < one.Length; i++) parts.Add(places[i] + " " + one[i] + (places[i] == 1 ? "" : "s"));
            return string.Join(", ", parts.ToArray());
        }

        public static int DaysLeft
        {
            get
            {
                var now = Profile.Now();
                var next = new DateTime(now.Year, now.Month, 1).AddMonths(1);
                return Math.Max(1, (int)Math.Ceiling((next - now).TotalDays));
            }
        }

        /// <summary>A new month: each ladder played last season sends its reward to the inbox and goes back to
        /// Unranked. Returns true when something changed (the caller saves).</summary>
        public static bool RollSeason()
        {
            var d = Profile.Data;
            if (d.Ranked == null) d.Ranked = new Dictionary<string, RankState>();
            bool changed = false;
            string now = SeasonId;
            foreach (var ladder in Ladders)
            {
                var s = State(ladder);
                if (s.Season == now) continue;
                if (s.Placed)
                {
                    if (d.RankHistory == null) d.RankHistory = new List<SeasonFinish>();
                    d.RankHistory.Add(Finish(s, ladder));
                    int rank = RankOf(StepOf(s.Bp));
                    string season = s.Season;
                    DateTime when;
                    if (DateTime.TryParseExact(s.Season + "-01", "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.None, out when)) season = SeasonNameOf(when);
                    var rewards = Rewards(rank);
                    Profile.AddMessage(RankName(rank) + " Reward: " + LadderLabel(ladder),
                        "The " + season + " season is over. You finished it at " + StepTitle(StepOf(s.Bp)) + " in " + LadderName(ladder) +
                        " (" + s.Wins + (s.Wins == 1 ? " win, " : " wins, ") + s.Losses + (s.Losses == 1 ? " loss" : " losses") +
                        (s.Places != null ? ", " + PlacesLine(s.Places) : "") +
                        "). Here is your " + RankName(rank) + " reward. A new season has begun: everyone starts Unranked again.", rewards);
                }
                d.Ranked[ladder] = new RankState { Season = now };
                changed = true;
            }
            return changed;
        }
    }

    public static partial class Profile
    {
        /// <summary>A one-on-one ranked game ended.</summary>
        public static RankChange RecordRanked(string ladder, bool won) { return RecordRanked(ladder, won ? 1 : 2, 2); }

        /// <summary>A ranked game ended in <paramref name="place"/> (1: a win) of <paramref name="seats"/>: moves the
        /// ladder's BP by the rank's numbers (never below the floor of the rank reached; Ranked.Apply) and says so
        /// when a tier changes. Returns what changed for the result screen.</summary>
        public static RankChange RecordRanked(string ladder, int place, int seats, int damage = 0, int kills = 0)
        {
            Tick();
            var s = Ranked.State(ladder);
            var c = Ranked.Apply(s, ladder, place, seats, Now(), damage, kills);
            if (c.Won) Bump("rankedWins", 1);
            else Bump("rankedLosses", 1);
            Bump("rankedGames", 1);
            int delta = c.BpAfter - c.BpBefore;
            string bp = (delta > 0 ? "+" : delta < 0 ? "−" : "±") + Math.Abs(delta) + " BP";
            if (seats > 2) bp = Ranked.Ordinal(place) + " of " + seats + (place == 2 ? " (" + Ranked.GameLine(damage, kills) + ")" : "") + "   ·   " + bp;
            string where = Ranked.StepTitle(c.StepAfter) + (c.StepAfter >= Ranked.Steps
                ? "  (" + Ranked.MythicLine(ladder) + ")"
                : "  (" + Ranked.BpIntoTier(ladder) + " / " + Ranked.BpPerTier + " BP)");
            c.Line = bp + "   ·   " + Ranked.LadderLabel(ladder) + ": " + where;
            if (c.WasUnranked) Say(Ranked.LadderLabel(ladder) + ": you're ranked now, " + Ranked.StepTitle(c.StepAfter) + ".", Theme.Brass);
            else if (c.Promoted)
            {
                bool newRank = Ranked.RankOf(c.StepAfter) > Ranked.RankOf(c.StepBefore);
                Say((newRank ? "Rank up! " : "Tier up! ") + Ranked.LadderLabel(ladder) + ": " + Ranked.StepTitle(c.StepAfter) + ".", Theme.Brass);
            }
            else if (c.Demoted) Say(Ranked.LadderLabel(ladder) + ": down to " + Ranked.StepTitle(c.StepAfter) + ".", Theme.Ember);
            Changes();
            return c;
        }
    }
}
