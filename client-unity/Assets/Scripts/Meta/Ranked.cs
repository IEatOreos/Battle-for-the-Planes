// Battle for the Planes - ranked play: two ladders, Constructed (60-card decks) and Commander, each with its own
// season rank. Everyone starts Unranked. A ranked game places you in Bronze Tier 4; after that every win adds
// Battle Points (BP) and every loss takes them away (+10 / -10 to begin with). Each tier takes bpPerTier BP:
//
//   Bronze 4, 3, 2, 1  ->  Silver 4..1  ->  Gold 4..1  ->  Platinum 4..1  ->  Diamond 4..1  ->  Mythic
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
    }

    /// <summary>What one ranked game did to a ladder (shown on the result screen).</summary>
    public class RankChange
    {
        public string Ladder;
        public int BpBefore, BpAfter, StepBefore, StepAfter;
        public bool Won, WasUnranked;
        public bool Promoted { get { return StepAfter > StepBefore; } }
        public bool Demoted { get { return StepAfter < StepBefore; } }
        public string Line;         // "+10 BP  ·  Constructed Rank: Bronze Tier 3  (10 / 50 BP)"
    }

    public static class Ranked
    {
        public const string Constructed = "constructed", Commander = "commander";
        public static readonly string[] Ladders = { Constructed, Commander };

        /// <summary>The ladder the next game counts toward (set by the Play menu's ranked queues), or null.</summary>
        public static string Pending;
        /// <summary>The ladder of the game being started (set when Start is pressed, read when the game begins).</summary>
        public static string Current;

        /// <summary>Ranks below Mythic times their four tiers: step 0 is Bronze Tier 4, step 20 is Mythic.</summary>
        public const int Steps = 20;
        public const int MythicRank = 5;

        static JObject Cfg { get { return Catalog.Data["ranked"] as JObject ?? new JObject(); } }
        public static int BpWin { get { return Math.Max(0, Cfg.Value<int?>("bpWin") ?? 10); } }
        public static int BpLoss { get { return Math.Max(0, Cfg.Value<int?>("bpLoss") ?? 10); } }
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

        public static string LadderName(string ladder) { return ladder == Commander ? "Commander" : "Constructed"; }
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
                    int rank = RankOf(StepOf(s.Bp));
                    string season = s.Season;
                    DateTime when;
                    if (DateTime.TryParseExact(s.Season + "-01", "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.None, out when)) season = SeasonNameOf(when);
                    var rewards = Rewards(rank);
                    Profile.AddMessage(RankName(rank) + " Reward: " + LadderLabel(ladder),
                        "The " + season + " season is over. You finished it at " + StepTitle(StepOf(s.Bp)) + " in " + LadderName(ladder) +
                        " (" + s.Wins + (s.Wins == 1 ? " win, " : " wins, ") + s.Losses + (s.Losses == 1 ? " loss" : " losses") +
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
        /// <summary>A ranked game ended: moves the ladder's BP (+win / -loss, never below the floor of the rank
        /// reached) and says so when a tier changes. Returns what changed for the result screen.</summary>
        public static RankChange RecordRanked(string ladder, bool won)
        {
            Tick();
            var s = Ranked.State(ladder);
            var c = new RankChange { Ladder = ladder, Won = won, WasUnranked = !s.Placed, BpBefore = s.Bp };
            c.StepBefore = s.Placed ? Ranked.StepOf(s.Bp) : -1;
            s.Placed = true;
            if (won)
            {
                s.Bp += Ranked.BpWin;
                s.Wins++;
                Bump("rankedWins", 1);
            }
            else
            {
                int floor = Ranked.FloorBp(Math.Max(0, c.StepBefore));
                s.Bp = Math.Max(Math.Min(s.Bp, floor), s.Bp - Ranked.BpLoss);
                s.Losses++;
                Bump("rankedLosses", 1);
            }
            Bump("rankedGames", 1);
            c.BpAfter = s.Bp;
            c.StepAfter = Ranked.StepOf(s.Bp);
            int delta = c.BpAfter - c.BpBefore;
            string bp = (delta > 0 ? "+" : delta < 0 ? "−" : "±") + Math.Abs(delta) + " BP";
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
