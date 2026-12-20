// Battle for the Planes - the ranked ladder: everyone else on it. The ladder is a crowd of players (75,000 by
// default, the catalog's ranked.bots.count), each an AI that looks like a player (a name, a portrait, an avatar
// border and a title) and keeps a record of its own. Underneath each has a hidden skill level (the engine's
// AiSkill: novice ... master), a play style and, for each kind of game, a deck tier that suits its skill (the
// engine's DeckPower: novice and apprentice 1-2, adept 2-3, veteran 3-4, expert 3-5, master 4-5). The engine picks
// the actual deck from that tier with the player's seed, so a bot brings the same deck game after game (in a
// 60-card game, the same one for your deck's format).
//
// Skill is never tied to rank. Every bot starts each season Unranked, like you, and climbs by the same ranked
// rules (Ranked.Apply). Bots play while you're away: the game works out the games that would have been played
// since it last looked, a day at a time (more in the evening when it's less than a day). So that a crowd this big
// stays quick, each bot's games are played against the typical player at its rank on that ladder (what pairing
// near your rank comes to) rather than paired one by one: who wins comes from the two sides' strength (skill and
// deck tier, an Elo-like rating) with plenty of luck. So over a season the stronger and busier bots climb, the top
// ranks fill with the best of them (about 6% of each ladder ends a month in Mythic), a strong bot that rarely
// plays can sit in Bronze, and a new season puts everyone back at Unranked.
//
// Ranked matchmaking (FindOpponents) finds you bots near your rank; you play them for real, and the game counts
// on their records too (RecordMatch). Standings gives what a leaderboard needs: this season's top (numbered like
// Arena's top 1,500 Mythic), where you stand (a number in the top 1,500 of Mythic, a percentage after that) and
// past seasons' boards.
//
// The crowd is kept in its own compact file beside the profile (ranked_ladder.dat), so resetting your account
// keeps the rest of the ladder. Its size and how much it plays are in the catalog ("ranked.bots").
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Planes
{
    /// <summary>One player on the ladder, as the menus and the table see it. The crowd keeps its data in arrays;
    /// this is a window onto one of them. Its skill, style and deck tiers are hidden: nothing on screen shows them.</summary>
    public sealed class RankedBot
    {
        readonly BotWorld w;
        /// <summary>Its place in the crowd.</summary>
        public readonly int Index;

        internal RankedBot(BotWorld world, int index) { w = world; Index = index; }

        public string Id { get { return "b" + Index.ToString("D5", CultureInfo.InvariantCulture); } }
        public string Name { get { return w.Names[Index]; } }
        public string Title { get { return w.TitleIds[w.Title[Index]]; } }
        public string Border { get { return w.BorderIds[w.Border[Index]]; } }
        /// <summary>A number picked once; the portrait is this modulo the number of Forge avatars.</summary>
        public int Avatar { get { return w.Avatar[Index]; } }
        /// <summary>The engine's skill level: novice, apprentice, adept, veteran, expert or master.</summary>
        public string Skill { get { return RankedBots.Skills[w.Skill[Index]]; } }
        /// <summary>0 novice ... 5 master.</summary>
        public int SkillLevel { get { return w.Skill[Index]; } }
        /// <summary>auto, aggressive, balanced or defensive.</summary>
        public string Style { get { return RankedBots.Styles[w.Style[Index]]; } }
        /// <summary>Picks the bot's deck in the engine, so it brings the same one each game.</summary>
        public int Seed { get { return w.Seed[Index]; } }
        /// <summary>Ranked games a day it plays, all ladders together, on average.</summary>
        public float Activity { get { return w.Activity[Index]; } }
        /// <summary>The share of its games played on a ladder (0: never plays it).</summary>
        public float ShareOf(string ladder) { int l = RankedBots.LadderIndex(ladder); return l < 0 ? 0f : w.Share[l][Index]; }
        /// <summary>The deck tier (1 Casual ... 5 Elite) it brings to "commander" or "constructed" games.</summary>
        public int DeckTierFor(string kind) { return kind == Ranked.Constructed ? w.TierConstructed[Index] : w.TierCommander[Index]; }
        /// <summary>Every ranked game it ever played (all seasons, all ladders).</summary>
        public int CareerGames { get { return w.CareerGames[Index]; } }
        public int CareerWins { get { return w.CareerWins[Index]; } }
        public int CareerLosses { get { return w.CareerGames[Index] - w.CareerWins[Index]; } }
        public float WinRate { get { return CareerGames > 0 ? (float)CareerWins / CareerGames : 0f; } }
        /// <summary>Its games against you, and how many of them it won.</summary>
        public int GamesVsYou { get { int[] v; return w.VsYou.TryGetValue(Index, out v) ? v[0] : 0; } }
        public int WinsVsYou { get { int[] v; return w.VsYou.TryGetValue(Index, out v) ? v[1] : 0; } }
        /// <summary>Ladder -> the name of the deck it brought to its last game against you.</summary>
        public Dictionary<string, string> Decks
        {
            get
            {
                Dictionary<string, string> d;
                if (!w.Decks.TryGetValue(Index, out d)) w.Decks[Index] = d = new Dictionary<string, string>();
                return d;
            }
        }

        public override bool Equals(object o) { var b = o as RankedBot; return b != null && b.w == w && b.Index == Index; }
        public override int GetHashCode() { return Index; }
        public override string ToString() { return Name; }
    }

    /// <summary>Where one ladder's crowd finished a season: how many were on it, how many ended on each BP (for
    /// anyone's position) and the top of the board, best first.</summary>
    public class SeasonBoard
    {
        public string Season, Ladder;
        public int Placed;
        /// <summary>BP -> how many finished on it (the last entry holds everyone past the end).</summary>
        public int[] BpCounts = new int[0];
        public int[] Top = new int[0], TopBp = new int[0], TopWins = new int[0], TopLosses = new int[0], TopPeak = new int[0];
        /// <summary>Four-Player: each top player's 1st to 4th places, four numbers apiece (null otherwise).</summary>
        public int[] TopPlaces;
    }

    /// <summary>Everyone on the ladders, saved as ranked_ladder.dat: one array per detail, one entry per player.</summary>
    public class BotWorld
    {
        public const int FileVersion = 3;
        /// <summary>The season the bots' ladders are in ("2026-12").</summary>
        public string Season;
        /// <summary>The bots' games are worked out up to this time.</summary>
        public DateTime SimulatedTo;
        public int Count;

        // who they are (never changes)
        public string[] Names;
        public string[] TitleIds = { "none" }, BorderIds = { "" };
        public ushort[] Title, Border;
        public byte[] Skill, Style, TierCommander, TierConstructed;
        public int[] Avatar, Seed;
        public float[] Activity;
        /// <summary>[ladder][player]: the share of its games on that ladder (ladders in Ranked.Ladders' order).</summary>
        public float[][] Share;

        // this season, [ladder][player]
        /// <summary>-1: Unranked.</summary>
        public int[][] Bp, Wins, Losses, Peak;
        /// <summary>Hours since 2020-01-01 of the last game (0: none).</summary>
        public int[][] LastGame;
        /// <summary>Four-Player: [place 0..3][player].</summary>
        public int[][] Places;

        // always
        public int[] CareerGames, CareerWins;
        /// <summary>Player -> its games against you and its wins in them.</summary>
        public Dictionary<int, int[]> VsYou = new Dictionary<int, int[]>();
        /// <summary>Player -> ladder -> the deck it brought against you last.</summary>
        public Dictionary<int, Dictionary<string, string>> Decks = new Dictionary<int, Dictionary<string, string>>();
        /// <summary>Ladder -> your last few ranked opponents (not matched again straight away).</summary>
        public Dictionary<string, List<int>> Recent = new Dictionary<string, List<int>>();
        /// <summary>Past seasons' boards, oldest first.</summary>
        public List<SeasonBoard> Boards = new List<SeasonBoard>();
    }

    /// <summary>A ranked game being played against bots.</summary>
    public class RankedMatch
    {
        public string Ladder;
        public List<RankedBot> Bots = new List<RankedBot>();
        public bool Recorded;
        /// <summary>Its bots were marked as recent opponents (the engine started the game).</summary>
        public bool Noted;
        /// <summary>Not a ranked game: a format queue (Standard Play...) or a draft event, where the opponents are
        /// these player-like bots too. Shown like ranked players (name, rank, border); no ladder moves.</summary>
        public bool Casual;
        public RankedBot ByName(string name) { return Bots.FirstOrDefault(b => string.Equals(b.Name, name, StringComparison.OrdinalIgnoreCase)); }
    }

    /// <summary>One line of a leaderboard.</summary>
    public class Standing
    {
        public int Position;
        public string Name, Title, Border, Season;
        /// <summary>A Forge avatar index (-1: none).</summary>
        public int Avatar;
        public int Step, Bp, Wins, Losses, PeakStep;
        public int[] Places;
        public bool IsYou;
        public string LastGame;
    }

    public static class RankedBots
    {
        /// <summary>Tests point this at a scratch file.</summary>
        public static string PathOverride;
        /// <summary>The ranked game being played (set by FindOpponents' caller through Begin), or null.</summary>
        public static RankedMatch Match;

        public static readonly string[] Skills = { "novice", "apprentice", "adept", "veteran", "expert", "master" };
        public static readonly string[] Styles = { "auto", "aggressive", "balanced", "defensive" };
        // the engine's ratings for its levels (AiSkill.java), and how the crowd spreads over them
        static readonly int[] SkillRating = { 1000, 1150, 1300, 1450, 1600, 1750 };
        static readonly float[] SkillMix = { 0.15f, 0.20f, 0.22f, 0.20f, 0.14f, 0.09f };
        // the deck tiers each level brings (DeckPower.tiersFor)
        static readonly int[][] SkillTiers = { new[] { 1, 2 }, new[] { 1, 2 }, new[] { 2, 3 }, new[] { 3, 4 }, new[] { 3, 4, 5 }, new[] { 4, 5 } };
        // half the bots play the way their deck wants ("auto"), the rest pick a style
        static readonly float[] StyleMix = { 0.5f, 0.1667f, 0.1667f, 0.1666f };
        /// <summary>Rating points a deck tier is worth either side of tier 3.</summary>
        const int DeckTierRating = 40;
        /// <summary>Away longer than this, the bots' missed season is not played out game by game.</summary>
        const double MaxCatchUpDays = 40;
        /// <summary>The crowd's own four-player games: what 2nd place dealt (damage: about 30, give or take 12) and
        /// how many players it knocked out (0.7 on average), for the BP it earns back.</summary>
        const double SecondDamage = 30, SecondDamageSpread = 12, SecondKills = 0.7;
        /// <summary>How many of a board's best are kept by name (Arena numbers its top 1,500 Mythic players).</summary>
        public const int TopCount = 1500;
        /// <summary>Past seasons kept (per ladder).</summary>
        const int SeasonsKept = 12;
        static readonly DateTime Epoch = new DateTime(2020, 1, 1);

        /// <summary>The Elo scale (catalog bots.eloScale): at 900 a 150-point gap (one skill level) is about 60 / 40.</summary>
        static double eloScale = 900.0;
        static BotWorld world;
        /// <summary>Played on since the last save; when that was (real time).</summary>
        static bool dirty;
        static DateTime lastSaved;

        static string FilePath { get { return PathOverride ?? Path.Combine(Application.persistentDataPath, "ranked_ladder.dat"); } }

        static JObject Cfg
        {
            get
            {
                var r = Catalog.Data["ranked"] as JObject;
                return (r != null ? r["bots"] as JObject : null) ?? new JObject();
            }
        }
        static int CountWanted { get { return Mathf.Clamp(Cfg.Value<int?>("count") ?? 75000, 16, 250000); } }
        static float GamesPerDay { get { return Mathf.Clamp(Cfg.Value<float?>("gamesPerDay") ?? 4f, 0.1f, 50f); } }
        /// <summary>How much more a bot plays for each skill level above novice, as a share of gamesPerDay.</summary>
        static float Keenness { get { return Mathf.Clamp(Cfg.Value<float?>("keenness") ?? 0.3f, 0f, 2f); } }
        /// <summary>How widely the bots' activity spreads around the typical (a lognormal's sigma).</summary>
        static float ActivitySpread { get { return Mathf.Clamp(Cfg.Value<float?>("activitySpread") ?? 0.7f, 0f, 2f); } }

        public static BotWorld World
        {
            get
            {
                if (world == null) Load();
                return world;
            }
        }

        /// <summary>How many players the crowd has.</summary>
        public static int Count { get { return World.Count; } }
        /// <summary>One player of the crowd.</summary>
        public static RankedBot Bot(int index) { return new RankedBot(World, index); }
        /// <summary>Everyone, one at a time.</summary>
        public static IEnumerable<RankedBot> All { get { var w = World; for (int i = 0; i < w.Count; i++) yield return new RankedBot(w, i); } }

        public static int LadderIndex(string ladder) { return Array.IndexOf(Ranked.Ladders, ladder); }

        public static void Load()
        {
            world = null;
            try
            {
                if (File.Exists(FilePath)) world = Read(FilePath);
            }
            catch (Exception e)
            {
                Debug.LogWarning("The ranked ladder could not be read, making a new one: " + e.Message);
                try { File.Copy(FilePath, FilePath + ".bad", true); } catch { }
                world = null;
            }
            if (world == null || world.Count == 0) world = NewWorld(new System.Random());
            if (PathOverride == null)
            {
                // the first ranked bots (ranked_bots.json, 400 of them) gave way to this crowd
                try { string old = Path.Combine(Application.persistentDataPath, "ranked_bots.json"); if (File.Exists(old)) File.Delete(old); } catch { }
            }
            CatchUp();      // the games played while the game was closed (on a new ladder: this season's so far)
        }

        /// <summary>Saves when anything changed since the last save (the game closing).</summary>
        public static void SaveIfChanged() { if (dirty) Save(); }

        public static void Save()
        {
            if (world == null) return;
            dirty = false;
            lastSaved = DateTime.UtcNow;
            try
            {
                string dir = Path.GetDirectoryName(FilePath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                string tmp = FilePath + ".tmp";
                Write(world, tmp);
                if (File.Exists(FilePath)) File.Delete(FilePath);
                File.Move(tmp, FilePath);
            }
            catch (Exception e)
            {
                Debug.LogWarning("The ranked ladder could not be saved: " + e.Message);
            }
        }

        /// <summary>Starts the ladder over with a new crowd (the debug menu). The current season is played out to now.</summary>
        public static void Reset()
        {
            world = NewWorld(new System.Random());
            Match = null;
            CatchUp();
        }

        static DateTime MonthStart(DateTime t) { return new DateTime(t.Year, t.Month, 1); }
        static string SeasonOf(DateTime t) { return t.ToString("yyyy-MM", CultureInfo.InvariantCulture); }
        static int HourOf(DateTime t) { return (int)Math.Max(1, (t - Epoch).TotalHours); }
        static string TimeOf(int hour) { return hour <= 0 ? null : Epoch.AddHours(hour).ToString("s", CultureInfo.InvariantCulture); }

        // ------------------------------------------------------------------ making the crowd

        /// <summary>A new ladder: the crowd, all Unranked, with this season's games still to be worked out from its
        /// first day (CatchUp plays them).</summary>
        static BotWorld NewWorld(System.Random rnd)
        {
            var now = Profile.Now();
            int n = CountWanted, L = Ranked.Ladders.Length;
            var w = new BotWorld { Season = SeasonOf(now), SimulatedTo = MonthStart(now), Count = n };
            w.Names = new string[n];
            w.Title = new ushort[n]; w.Border = new ushort[n];
            w.Skill = new byte[n]; w.Style = new byte[n]; w.TierCommander = new byte[n]; w.TierConstructed = new byte[n];
            w.Avatar = new int[n]; w.Seed = new int[n]; w.Activity = new float[n];
            w.Share = new float[L][];
            for (int l = 0; l < L; l++) w.Share[l] = new float[n];
            w.CareerGames = new int[n]; w.CareerWins = new int[n];
            ClearSeason(w);

            var titles = new List<string> { "none" };
            titles.AddRange(Catalog.Titles.Select(t => t.Value<string>("id")).Where(id => !string.IsNullOrEmpty(id) && id != "none"));
            w.TitleIds = titles.ToArray();
            var borders = Borders.All.Select(x => x.Value<string>("id")).Where(id => !string.IsNullOrEmpty(id)).ToList();
            if (borders.Count == 0) borders.Add(Borders.Default ?? "");
            w.BorderIds = borders.ToArray();
            var borderTier = borders.Select(id => Math.Max(0, Array.IndexOf(BorderTiers, Borders.Tier(id)))).ToArray();
            var borderWeights = new float[borders.Count];

            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var share = new float[L];
            for (int i = 0; i < n; i++)
            {
                int skill = Pick(rnd, SkillMix);
                w.Skill[i] = (byte)skill;
                w.Style[i] = (byte)Pick(rnd, StyleMix);
                w.Seed[i] = rnd.Next(1, int.MaxValue);
                w.Avatar[i] = rnd.Next(0, 100000);
                // games a day: most play a few, some grind; better players play more
                double typical = GamesPerDay * (0.75 + Keenness * skill);
                w.Activity[i] = (float)Math.Min(Math.Min(typical * 6, 40.0), Math.Exp(Math.Log(typical) + Gauss(rnd) * ActivitySpread));
                // which ladders: one favorite, some time on the others (a few never touch a ladder)
                float sum = 0f;
                for (int l = 0; l < L; l++) { share[l] = rnd.NextDouble() < 0.15 ? 0f : (float)Math.Pow(rnd.NextDouble(), 2); }
                share[rnd.Next(L)] += 1f;
                for (int l = 0; l < L; l++) sum += share[l];
                for (int l = 0; l < L; l++) w.Share[l][i] = share[l] / sum;
                var tiers = SkillTiers[skill];
                w.TierCommander[i] = (byte)tiers[rnd.Next(tiers.Length)];
                w.TierConstructed[i] = (byte)tiers[rnd.Next(tiers.Length)];
                string name = BotNames.Make(rnd, names);
                names.Add(name);
                w.Names[i] = name;
                w.Title[i] = (ushort)(titles.Count <= 1 || rnd.NextDouble() < 0.4 ? 0 : rnd.Next(1, titles.Count));
                // mostly the free border; the rarer ones more often for keen and skilled players
                float keen = (float)Math.Min(3.0, w.Activity[i] / typical);
                for (int k = 0; k < borderWeights.Length; k++)
                {
                    int t = borderTier[k];
                    borderWeights[k] = (float)(6.0 / (1 + t * 1.2) * (1 + t * 0.15 * (skill + keen)));
                }
                w.Border[i] = (ushort)Pick(rnd, borderWeights);
            }
            return w;
        }

        static readonly string[] BorderTiers = { "Common", "Uncommon", "Rare", "Epic", "Legendary", "Mythic" };

        /// <summary>Everyone back to Unranked with an empty record for the season.</summary>
        static void ClearSeason(BotWorld w)
        {
            int n = w.Count, L = Ranked.Ladders.Length;
            w.Bp = new int[L][]; w.Wins = new int[L][]; w.Losses = new int[L][]; w.Peak = new int[L][]; w.LastGame = new int[L][];
            for (int l = 0; l < L; l++)
            {
                w.Bp[l] = new int[n]; w.Wins[l] = new int[n]; w.Losses[l] = new int[n]; w.Peak[l] = new int[n]; w.LastGame[l] = new int[n];
                for (int i = 0; i < n; i++) { w.Bp[l][i] = -1; w.Peak[l][i] = -1; }
            }
            w.Places = new int[4][];
            for (int p = 0; p < 4; p++) w.Places[p] = new int[n];
        }

        static int Pick(System.Random rnd, float[] weights)
        {
            double total = 0;
            for (int i = 0; i < weights.Length; i++) total += weights[i];
            double r = rnd.NextDouble() * total;
            for (int i = 0; i < weights.Length; i++)
            {
                r -= weights[i];
                if (r < 0) return i;
            }
            return weights.Length - 1;
        }

        static double Gauss(System.Random rnd)
        {
            double u = 1.0 - rnd.NextDouble(), v = rnd.NextDouble();
            return Math.Sqrt(-2.0 * Math.Log(u)) * Math.Cos(2.0 * Math.PI * v);
        }

        /// <summary>A small fast random number source for the season's millions of games.</summary>
        sealed class Rng
        {
            ulong s;
            public Rng(ulong seed) { s = seed == 0 ? 0x9E3779B97F4A7C15UL : seed; }
            public double Next()
            {
                s ^= s >> 12; s ^= s << 25; s ^= s >> 27;
                return ((s * 0x2545F4914F6CDD1DUL) >> 11) * (1.0 / 9007199254740992.0);
            }
            public double Gauss()
            {
                double u = 1.0 - Next(), v = Next();
                return Math.Sqrt(-2.0 * Math.Log(u)) * Math.Cos(2.0 * Math.PI * v);
            }
            public int Poisson(double lambda)
            {
                if (lambda <= 0) return 0;
                if (lambda > 30) { int g = (int)Math.Round(lambda + Math.Sqrt(lambda) * Gauss()); return g < 0 ? 0 : g; }
                double l = Math.Exp(-lambda), p = 1.0;
                int k = 0;
                do { k++; p *= Next(); } while (p > l);
                return k - 1;
            }
        }

        // ------------------------------------------------------------------ ranks and strength

        /// <summary>A bot's season on a ladder, as a RankState (a copy: changing it changes nothing).</summary>
        public static RankState State(RankedBot b, string ladder)
        {
            var w = World;
            int l = LadderIndex(ladder), i = b.Index;
            var s = new RankState { Season = w.Season };
            if (l < 0) return s;
            s.Placed = w.Bp[l][i] >= 0;
            s.Bp = Math.Max(0, w.Bp[l][i]);
            s.Wins = w.Wins[l][i];
            s.Losses = w.Losses[l][i];
            s.PeakStep = w.Peak[l][i];
            s.LastGame = TimeOf(w.LastGame[l][i]);
            if (Ranked.SeatsOf(ladder) > 2) s.Places = new[] { w.Places[0][i], w.Places[1][i], w.Places[2][i], w.Places[3][i] };
            return s;
        }

        /// <summary>-1 while Unranked.</summary>
        public static int Step(RankedBot b, string ladder)
        {
            int l = LadderIndex(ladder);
            int bp = l < 0 ? -1 : World.Bp[l][b.Index];
            return bp < 0 ? -1 : Ranked.StepOf(bp);
        }

        public static string Title(RankedBot b, string ladder) { return Ranked.StepTitle(Step(b, ladder)); }

        /// <summary>The bot's deck tier for a ladder's kind of game.</summary>
        public static int DeckTierOf(RankedBot b, string ladder) { return Mathf.Clamp(b.DeckTierFor(Ranked.DeckKind(ladder)), 1, 5); }

        static double RatingOf(BotWorld w, int i, string kind)
        {
            int tier = kind == Ranked.Constructed ? w.TierConstructed[i] : w.TierCommander[i];
            return SkillRating[Mathf.Clamp(w.Skill[i], 0, SkillRating.Length - 1)] + DeckTierRating * (Mathf.Clamp(tier, 1, 5) - 3);
        }

        /// <summary>How strong the bot plays on a ladder: its skill's rating and its deck.</summary>
        static double Rating(RankedBot b, string ladder) { return RatingOf(World, b.Index, Ranked.DeckKind(ladder)); }

        // ------------------------------------------------------------------ the games the crowd plays

        /// <summary>Works out the crowd's games from where the ladder left off until now, a day at a time, and starts
        /// a new season for everyone when a month ends. Cheap when little time has passed.</summary>
        public static void CatchUp()
        {
            var w = World;
            var now = Profile.Now();
            var nowHour = new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0);
            if (w.SimulatedTo > nowHour) w.SimulatedTo = nowHour;   // the clock went back
            eloScale = Mathf.Clamp(Cfg.Value<float?>("eloScale") ?? 900f, 100f, 5000f);
            bool changed = false;
            var start = w.SimulatedTo;
            if ((now - w.SimulatedTo).TotalDays > MaxCatchUpDays)
            {
                // away for a long while: the seasons missed end where they stood, and this one is played from its start
                w.SimulatedTo = MonthStart(now);
                changed = true;
            }
            var rnd = new Rng((ulong)DateTime.Now.Ticks ^ ((ulong)w.SimulatedTo.Ticks << 7));
            while (true)
            {
                var t = w.SimulatedTo;
                if (SeasonOf(t) != w.Season) { NewSeason(SeasonOf(t)); changed = true; }
                var end = nowHour;
                var midnight = t.Date.AddDays(1);
                if (midnight < end) end = midnight;
                var nextMonth = MonthStart(t).AddMonths(1);
                if (nextMonth < end) end = nextMonth;
                if (end <= t) break;
                PlayHours(t, end, rnd);
                w.SimulatedTo = end;
                changed = true;
            }
            if (SeasonOf(now) != w.Season) { NewSeason(SeasonOf(now)); changed = true; }
            if (!changed) return;
            // a few hours of games are saved now and then (and when the game closes); a day or a new season straight away
            dirty = true;
            if ((w.SimulatedTo - start).TotalHours >= 6 || w.Season != SeasonOf(start) || (DateTime.UtcNow - lastSaved).TotalMinutes >= 10) Save();
        }

        /// <summary>Every ladder ends the season: its board is kept for past leaderboards, and everyone starts
        /// again Unranked.</summary>
        static void NewSeason(string season)
        {
            var w = World;
            foreach (var ladder in Ranked.Ladders)
                if (w.Bp[LadderIndex(ladder)].Any(bp => bp >= 0)) w.Boards.Add(BoardOf(w, ladder));
            foreach (var ladder in Ranked.Ladders)
            {
                var mine = w.Boards.Where(b => b.Ladder == ladder).ToList();
                for (int k = 0; k < mine.Count - SeasonsKept; k++) w.Boards.Remove(mine[k]);
            }
            ClearSeason(w);
            w.Season = season;
            w.Recent.Clear();
        }

        static SeasonBoard BoardOf(BotWorld w, string ladder)
        {
            int l = LadderIndex(ladder);
            var bp = w.Bp[l];
            int max = 0, placed = 0;
            for (int i = 0; i < w.Count; i++) if (bp[i] >= 0) { placed++; if (bp[i] > max) max = bp[i]; }
            var counts = new int[max + 1];
            for (int i = 0; i < w.Count; i++) if (bp[i] >= 0) counts[bp[i]]++;
            var top = TopOf(w, l, TopCount);
            var board = new SeasonBoard
            {
                Season = w.Season, Ladder = ladder, Placed = placed, BpCounts = counts, Top = top,
                TopBp = top.Select(i => bp[i]).ToArray(), TopWins = top.Select(i => w.Wins[l][i]).ToArray(),
                TopLosses = top.Select(i => w.Losses[l][i]).ToArray(), TopPeak = top.Select(i => w.Peak[l][i]).ToArray(),
            };
            if (Ranked.SeatsOf(ladder) > 2) board.TopPlaces = top.SelectMany(i => new[] { w.Places[0][i], w.Places[1][i], w.Places[2][i], w.Places[3][i] }).ToArray();
            return board;
        }

        // ladder order: BP, then wins, then who got there first
        static int Compare(BotWorld w, int l, int a, int b)
        {
            int c = w.Bp[l][b].CompareTo(w.Bp[l][a]);
            if (c != 0) return c;
            c = w.Wins[l][b].CompareTo(w.Wins[l][a]);
            if (c != 0) return c;
            c = w.LastGame[l][a].CompareTo(w.LastGame[l][b]);
            return c != 0 ? c : a.CompareTo(b);
        }

        /// <summary>The best <paramref name="n"/> placed players of a ladder, best first.</summary>
        static int[] TopOf(BotWorld w, int l, int n)
        {
            var bp = w.Bp[l];
            int max = -1;
            for (int i = 0; i < w.Count; i++) if (bp[i] > max) max = bp[i];
            if (max < 0) return new int[0];
            var counts = new int[max + 1];
            for (int i = 0; i < w.Count; i++) if (bp[i] >= 0) counts[bp[i]]++;
            int cut = max, have = 0;
            while (cut > 0 && have + counts[cut] < n) { have += counts[cut]; cut--; }
            var list = new List<int>();
            for (int i = 0; i < w.Count; i++) if (bp[i] >= cut) list.Add(i);
            list.Sort((a, b) => Compare(w, l, a, b));
            if (list.Count > n) list.RemoveRange(n, list.Count - n);
            return list.ToArray();
        }

        /// <summary>The crowd's games from <paramref name="from"/> to <paramref name="to"/> (at most a day, within
        /// one season), on every ladder. Each bot plays its usual number of games for that stretch (more in the
        /// evening), each against the typical player at its rank on that ladder: who wins comes from the two sides'
        /// strength, with luck. The result moves its ladder by the same rules as yours.</summary>
        static void PlayHours(DateTime from, DateTime to, Rng rnd)
        {
            var w = World;
            double share = 0;   // of a day's games
            for (var h = from; h < to; h = h.AddHours(1)) share += (1.0 + 0.6 * Math.Sin((h.Hour - 14) / 24.0 * 2.0 * Math.PI)) / 24.0;
            int when = HourOf(to);
            int steps = Ranked.Steps, bpt = Ranked.BpPerTier;
            var floor = new int[steps + 2];
            for (int s = -1; s <= steps; s++) floor[s + 1] = Ranked.FloorBp(Math.Max(0, s));
            for (int l = 0; l < Ranked.Ladders.Length; l++)
            {
                string ladder = Ranked.Ladders[l], kind = Ranked.DeckKind(ladder);
                int seats = Ranked.SeatsOf(ladder);
                var delta = new int[steps + 2, seats];
                for (int s = -1; s <= steps; s++) for (int p = 1; p <= seats; p++) delta[s + 1, p - 1] = Ranked.BpFor(s, p, seats);
                // four-player: 2nd earns BP back for the damage it dealt and the players it knocked out
                int perDamage = Ranked.DamagePerBp, perKill = Ranked.BpPerKill;
                var upTo = new int[steps + 2];
                for (int s = -1; s <= steps; s++) upTo[s + 1] = Ranked.SecondUpTo(s);
                var bp = w.Bp[l]; var wins = w.Wins[l]; var losses = w.Losses[l]; var peak = w.Peak[l]; var last = w.LastGame[l];
                var sh = w.Share[l];
                // the typical opponent at each step: the busy players there and a step either side, by strength
                var weight = new double[steps + 2];
                var rating = new double[steps + 2];
                for (int i = 0; i < w.Count; i++)
                {
                    if (sh[i] <= 0f) continue;
                    int s = bp[i] < 0 ? 0 : Math.Min(bp[i] / bpt, steps) + 1;
                    double a = w.Activity[i] * sh[i];
                    weight[s] += a;
                    rating[s] += a * RatingOf(w, i, kind);
                }
                var opp = new double[steps + 2];
                for (int s = 0; s < steps + 2; s++)
                {
                    double ws = 0, rs = 0;
                    for (int reach = 1; reach <= steps + 2 && ws <= 0; reach++)
                        for (int k = Math.Max(0, s - reach); k <= Math.Min(steps + 1, s + reach); k++) { ws += weight[k]; rs += rating[k]; }
                    opp[s] = Math.Pow(10.0, ((ws > 0 ? rs / ws : 1375.0) - 1375.0) / eloScale);
                }
                for (int i = 0; i < w.Count; i++)
                {
                    if (sh[i] <= 0f) continue;
                    int games = rnd.Poisson(w.Activity[i] * sh[i] * share);
                    if (games == 0) continue;
                    double me = Math.Pow(10.0, (RatingOf(w, i, kind) - 1375.0) / eloScale);
                    int b = bp[i], won = 0;
                    for (int g = 0; g < games; g++)
                    {
                        int before = b < 0 ? -1 : Math.Min(b / bpt, steps);
                        double o = opp[before + 1];
                        int place = 1;
                        for (int others = seats - 1; others > 0; others--)
                        {
                            if (rnd.Next() < me / (me + others * o)) break;
                            place++;
                        }
                        if (b < 0) b = 0;
                        int d = delta[before + 1, place - 1];
                        if (seats > 2 && place == 2)
                        {
                            int dealt = (int)Math.Max(0, SecondDamage + SecondDamageSpread * rnd.Gauss()), kills = Math.Min(seats - 2, rnd.Poisson(SecondKills));   // 2nd can only have knocked out the ones below it
                            d = Math.Max(d, Math.Min(upTo[before + 1], d + dealt / perDamage + kills * perKill));
                        }
                        if (d >= 0) b += d;
                        else b = Math.Max(Math.Min(b, floor[before + 1]), b + d);
                        if (place == 1) { wins[i]++; won++; }
                        else losses[i]++;
                        if (seats > 2) w.Places[place - 1][i]++;
                        int after = Math.Min(b / bpt, steps);
                        if (after > peak[i]) peak[i] = after;
                    }
                    bp[i] = b;
                    last[i] = when;
                    w.CareerGames[i] += games;
                    w.CareerWins[i] += won;
                }
            }
        }

        /// <summary>One real game's result for a bot (against you): exactly Ranked.Apply, as for you.</summary>
        static void Record(RankedBot b, string ladder, int place, int seats, DateTime when, int damage, int kills)
        {
            var w = World;
            int l = LadderIndex(ladder), i = b.Index;
            if (l < 0) return;
            var s = State(b, ladder);
            Ranked.Apply(s, ladder, place, seats, when, damage, kills);
            w.Bp[l][i] = s.Bp;
            w.Wins[l][i] = s.Wins;
            w.Losses[l][i] = s.Losses;
            w.Peak[l][i] = s.PeakStep;
            w.LastGame[l][i] = HourOf(when);
            if (seats > 2 && s.Places != null) for (int p = 0; p < 4 && p < s.Places.Length; p++) w.Places[p][i] = s.Places[p];
            w.CareerGames[i]++;
            if (place == 1) w.CareerWins[i]++;
            int[] v;
            if (!w.VsYou.TryGetValue(i, out v)) w.VsYou[i] = v = new int[2];
            v[0]++;
            if (place == 1) v[1]++;
        }

        // ------------------------------------------------------------------ matchmaking

        /// <summary>Bots for your next ranked game on a ladder (1 for one-on-one, 3 for four-player): ones that
        /// play that ladder and stand near your rank (Unranked is next to Bronze Tier 4). The search widens until
        /// there are enough to choose from; busier bots are found more often; your last few opponents are left
        /// out.</summary>
        public static List<RankedBot> FindOpponents(string ladder, int count, System.Random rnd = null)
        {
            CatchUp();
            rnd = rnd ?? new System.Random();
            var w = World;
            int l = LadderIndex(ladder);
            int me = Ranked.Step(ladder);
            string myName = (Profile.Data.Name ?? "").Trim();
            List<int> recent;
            if (!w.Recent.TryGetValue(ladder, out recent)) recent = new List<int>();
            var bySteps = new List<int>[Ranked.Steps + 2];
            for (int s = 0; s < bySteps.Length; s++) bySteps[s] = new List<int>();
            for (int i = 0; i < w.Count; i++)
            {
                if (l >= 0 && w.Share[l][i] <= 0f) continue;
                if (recent.Contains(i) || string.Equals(w.Names[i], myName, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(w.Names[i], "You", StringComparison.OrdinalIgnoreCase)) continue;
                int bp = l >= 0 ? w.Bp[l][i] : -1;
                bySteps[bp < 0 ? 0 : Ranked.StepOf(bp) + 1].Add(i);
            }
            var pool = new List<int>();
            foreach (int reach in new[] { 0, 1, 2, 3, 5, 8, 12, 25 })
            {
                pool.Clear();
                for (int s = Math.Max(0, me + 1 - reach); s <= Math.Min(bySteps.Length - 1, me + 1 + reach); s++) pool.AddRange(bySteps[s]);
                if (pool.Count >= Math.Max(count * 4, 6)) break;
            }
            var picked = new List<RankedBot>();
            while (picked.Count < count && pool.Count > 0)
            {
                var weights = pool.Select(i => 0.5f + w.Activity[i] * (l >= 0 ? w.Share[l][i] : 1f)).ToArray();
                int k = Pick(rnd, weights);
                picked.Add(new RankedBot(w, pool[k]));
                pool.RemoveAt(k);
            }
            return picked;
        }

        /// <summary>A bot by its name (null if there is none).</summary>
        public static RankedBot ByName(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            var w = World;
            for (int i = 0; i < w.Count; i++)
                if (string.Equals(w.Names[i], name, StringComparison.OrdinalIgnoreCase)) return new RankedBot(w, i);
            return null;
        }

        /// <summary>A casual game against bots (a format queue or a draft event) is starting: shown like a ranked
        /// game's players, counted on no ladder. <paramref name="ladder"/> picks their rank to show and their deck.</summary>
        public static void BeginCasual(string ladder, List<RankedBot> bots)
        {
            Match = new RankedMatch { Ladder = ladder, Bots = bots.ToList(), Casual = true };
        }

        /// <summary>The game against these bots is starting: remembered for its result, the table's borders and
        /// the loading screen.</summary>
        public static void Begin(string ladder, List<RankedBot> bots)
        {
            Match = new RankedMatch { Ladder = ladder, Bots = bots.ToList() };
        }

        /// <summary>The engine started the ranked game Begin set up: its bots become recent opponents (a refused or
        /// abandoned start leaves the list as it was). Once per match.</summary>
        public static void Started()
        {
            var m = Match;
            if (m == null || m.Noted) return;
            m.Noted = true;
            string ladder = m.Ladder;
            var bots = m.Bots;
            List<int> recent;
            if (!World.Recent.TryGetValue(ladder, out recent)) World.Recent[ladder] = recent = new List<int>();
            foreach (var b in bots) { recent.Remove(b.Index); recent.Add(b.Index); }
            while (recent.Count > 6) recent.RemoveAt(0);
        }

        /// <summary>A bot as start_game's "opponent" (or one of "opponents" with <paramref name="withDeckField"/>):
        /// its name, hidden skill and style, portrait, and the deck tier and seed that pick its own deck.</summary>
        public static object ForStart(RankedBot b, string ladder, bool withDeckField = false)
        {
            int avatar = AvatarOf(b);
            int tier = DeckTierOf(b, ladder);
            if (withDeckField) return new { name = b.Name, skill = b.Skill, style = b.Style, avatar, deckTier = tier, seed = b.Seed, deck = (string)null };
            return new { name = b.Name, skill = b.Skill, style = b.Style, avatar, deckTier = tier, seed = b.Seed };
        }

        /// <summary>The bot's portrait: a Forge avatar, or its commander's art when there are none.</summary>
        public static int AvatarOf(RankedBot b)
        {
            int n = AiSetup.AvatarCount;
            return n > 0 ? Math.Abs(b.Avatar) % n : AiSetup.CommanderArt;
        }

        /// <summary>From "game_starting": the decks the bots brought, kept for leaderboards.</summary>
        public static void NoteDecks(JObject msg)
        {
            var m = Match;
            if (m == null || msg == null) return;
            var opponents = msg["opponents"] as JArray;
            if (opponents != null && opponents.Count > 0)
            {
                foreach (var o in opponents.OfType<JObject>())
                {
                    var b = m.ByName(o.Value<string>("name"));
                    if (b != null && !string.IsNullOrEmpty(o.Value<string>("deck"))) b.Decks[m.Ladder] = o.Value<string>("deck");
                }
            }
            else if (m.Bots.Count == 1 && !string.IsNullOrEmpty(msg.Value<string>("opponentDeck")))
                m.Bots[0].Decks[m.Ladder] = msg.Value<string>("opponentDeck");
        }

        /// <summary>The border of a player at the table in the game being played, or null when it isn't a bot.</summary>
        public static string BorderOf(string name)
        {
            var b = Match != null ? Match.ByName(name) : null;
            return b != null ? b.Border : null;
        }

        /// <summary>"Ashfall Rook  ·  Gold Tier 2": a bot as the loading screen shows it.</summary>
        public static string Describe(string name)
        {
            var b = Match != null ? Match.ByName(name) : null;
            return b == null ? name : b.Name + "  ·  " + Title(b, Match.Ladder);
        }

        // ------------------------------------------------------------------ the result

        /// <summary>A ranked game against bots ended. <paramref name="yourPlace"/> is 1 for a win. In four-player,
        /// <paramref name="knockedOut"/> lists the players in the order they lost (first out first, as the table
        /// saw it) and <paramref name="life"/> their last life totals: bots knocked out take the lowest places in
        /// that order, and when you were knocked out the bots still playing take the places above yours, most
        /// likely in order of life and skill. <paramref name="damage"/> and <paramref name="kills"/> (by name) are
        /// what each dealt and knocked out, for 2nd place's BP. Each bot's ladder moves by the same rules as yours.</summary>
        public static void RecordMatch(int yourPlace, IList<string> knockedOut = null, IDictionary<string, int> life = null,
                                       IDictionary<string, int> damage = null, IDictionary<string, int> kills = null)
        {
            var m = Match;
            if (m == null || m.Recorded) return;
            m.Recorded = true;
            CatchUp();
            int seats = m.Bots.Count + 1;
            var places = PlacesFor(m, yourPlace, seats, knockedOut, life, new System.Random());
            var now = Profile.Now();
            foreach (var b in m.Bots)
            {
                int dealt = 0, out_ = 0;
                if (damage != null) damage.TryGetValue(b.Name, out dealt);
                if (kills != null) kills.TryGetValue(b.Name, out out_);
                Record(b, m.Ladder, places[b], seats, now, dealt, out_);
            }
            Save();
        }

        /// <summary>Each bot's place in a finished game (see RecordMatch).</summary>
        public static Dictionary<RankedBot, int> PlacesFor(RankedMatch m, int yourPlace, int seats, IList<string> knockedOut,
                                                          IDictionary<string, int> life, System.Random rnd)
        {
            var places = new Dictionary<RankedBot, int>();
            yourPlace = Mathf.Clamp(yourPlace, 1, seats);
            if (seats <= 2)
            {
                foreach (var b in m.Bots) places[b] = yourPlace == 1 ? 2 : 1;
                return places;
            }
            var free = Enumerable.Range(1, seats).Where(p => p != yourPlace).ToList();    // places still to give out
            // knocked out before the end: the lowest places, in the order they went
            foreach (var name in knockedOut ?? new List<string>())
            {
                var b = m.ByName(name);
                if (b == null || places.ContainsKey(b) || free.Count <= 1) continue;   // the last one in won
                int p = free.Max();
                places[b] = p;
                free.Remove(p);
            }
            // the rest, best first: more life and more skill make a higher place likelier
            var rest = m.Bots.Where(b => !places.ContainsKey(b)).ToList();
            var ranked = rest.OrderByDescending(b =>
            {
                int hp;
                double l = life != null && life.TryGetValue(b.Name, out hp) ? hp : 20;
                return l + (Rating(b, m.Ladder) - 1375.0) / 40.0 + rnd.NextDouble() * 8.0;
            }).ToList();
            free.Sort();
            for (int i = 0; i < ranked.Count; i++) places[ranked[i]] = i < free.Count ? free[i] : seats;
            return places;
        }

        // ------------------------------------------------------------------ leaderboards

        /// <summary>This season's board on a ladder, best first (BP, then wins, then who got there first): the top
        /// <paramref name="top"/> bots and you, in your place among them or after them with your real position when
        /// you're further down. Unranked players aren't on the board.</summary>
        public static List<Standing> Standings(string ladder, int top = TopCount)
        {
            CatchUp();
            var w = World;
            int l = LadderIndex(ladder);
            var list = new List<Standing>();
            if (l < 0) return list;
            var me = Ranked.State(ladder);
            Standing you = null;
            if (me.Placed)
            {
                var d = Profile.Data;
                you = new Standing
                {
                    Name = d.Name, Title = d.Title, Border = Profile.EquippedBorder, Avatar = d.Avatar, Season = me.Season, IsYou = true,
                    Step = Ranked.StepOf(me.Bp), Bp = me.Bp, Wins = me.Wins, Losses = me.Losses, PeakStep = me.PeakStep,
                    Places = me.Places, LastGame = me.LastGame, Position = YourPosition(ladder),
                };
            }
            int pos = 1;
            foreach (int i in TopOf(w, l, top))
            {
                if (you != null && you.Position == pos) { list.Add(you); pos++; }
                var b = new RankedBot(w, i);
                var s = State(b, ladder);
                list.Add(new Standing
                {
                    Position = pos++, Name = b.Name, Title = b.Title, Border = b.Border, Avatar = AvatarOf(b), Season = w.Season,
                    Step = Ranked.StepOf(s.Bp), Bp = s.Bp, Wins = s.Wins, Losses = s.Losses, PeakStep = s.PeakStep, Places = s.Places, LastGame = s.LastGame,
                });
            }
            if (you != null && !list.Contains(you)) list.Add(you);
            return list;
        }

        /// <summary>Your position on this season's board for a ladder (0: not on it yet).</summary>
        public static int YourPosition(string ladder)
        {
            var me = Ranked.State(ladder);
            if (!me.Placed) return 0;
            CatchUp();
            var w = World;
            int l = LadderIndex(ladder);
            if (l < 0) return 0;
            int myLast = 0;
            DateTime t;
            if (!string.IsNullOrEmpty(me.LastGame) && DateTime.TryParse(me.LastGame, CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) myLast = HourOf(t);
            int ahead = 0;
            var bp = w.Bp[l]; var wins = w.Wins[l]; var last = w.LastGame[l];
            for (int i = 0; i < w.Count; i++)
            {
                if (bp[i] > me.Bp || (bp[i] == me.Bp && (wins[i] > me.Wins || (wins[i] == me.Wins && last[i] < myLast)))) ahead++;
            }
            return ahead + 1;
        }

        /// <summary>How many players are on this season's board for a ladder (you included), and how many of
        /// them are in Mythic.</summary>
        public static int Placed(string ladder, bool mythicOnly = false)
        {
            CatchUp();
            var w = World;
            int l = LadderIndex(ladder);
            if (l < 0) return 0;
            int from = mythicOnly ? Ranked.MythicBp : 0, n = 0;
            var bp = w.Bp[l];
            for (int i = 0; i < w.Count; i++) if (bp[i] >= from) n++;
            var me = Ranked.State(ladder);
            if (me.Placed && me.Bp >= from) n++;
            return n;
        }

        /// <summary>Where you stand, the way Arena says it: "#123 in Mythic" for the top 1,500, "Mythic: top 34%"
        /// after that, and below Mythic "ahead of 58% of 61,234 ranked players". Empty while Unranked.</summary>
        public static string YourPlacing(string ladder)
        {
            int pos = YourPosition(ladder);
            if (pos <= 0) return "";
            if (Ranked.Step(ladder) >= Ranked.Steps)
            {
                if (pos <= TopCount) return "#" + pos.ToString("N0", CultureInfo.InvariantCulture) + " in Mythic";
                int mythic = Math.Max(1, Placed(ladder, true));
                return "Mythic: top " + Mathf.Clamp((int)Math.Ceiling(100.0 * pos / mythic), 1, 100) + "%";
            }
            int all = Placed(ladder);
            int behind = Mathf.Clamp((int)Math.Floor(100.0 * (all - pos) / Math.Max(1, all)), 0, 99);
            return "Ahead of " + behind + "% of " + all.ToString("N0", CultureInfo.InvariantCulture) + " ranked players";
        }

        /// <summary>The seasons with a past board for a ladder, latest first.</summary>
        public static List<string> PastSeasons(string ladder)
        {
            return World.Boards.Where(b => b.Ladder == ladder).Select(b => b.Season).Reverse().ToList();
        }

        /// <summary>A past season's board ("2026-11") on a ladder: its top 1,500 by name, and you with your
        /// position wherever you finished.</summary>
        public static List<Standing> PastStandings(string ladder, string season)
        {
            var w = World;
            var list = new List<Standing>();
            var board = w.Boards.LastOrDefault(b => b.Ladder == ladder && b.Season == season);
            SeasonFinish mine = null;
            var d = Profile.Data;
            if (d.RankHistory != null) mine = d.RankHistory.LastOrDefault(x => x.Ladder == ladder && x.Season == season);
            Standing you = null;
            if (mine != null)
            {
                int ahead = 0;
                if (board != null) for (int bp = mine.Bp + 1; bp < board.BpCounts.Length; bp++) ahead += board.BpCounts[bp];
                you = FromFinish(mine, d.Name, d.Title, Profile.EquippedBorder, d.Avatar, true);
                you.Position = ahead + 1;
            }
            int pos = 1;
            if (board != null)
            {
                for (int k = 0; k < board.Top.Length; k++)
                {
                    if (you != null && you.Position == pos) { list.Add(you); pos++; }
                    int i = board.Top[k];
                    if (i < 0 || i >= w.Count) continue;
                    var b = new RankedBot(w, i);
                    list.Add(new Standing
                    {
                        Position = pos++, Name = b.Name, Title = b.Title, Border = b.Border, Avatar = AvatarOf(b), Season = season,
                        Step = Ranked.StepOf(board.TopBp[k]), Bp = board.TopBp[k], Wins = board.TopWins[k], Losses = board.TopLosses[k],
                        PeakStep = board.TopPeak[k],
                        Places = board.TopPlaces != null ? board.TopPlaces.Skip(k * 4).Take(4).ToArray() : null,
                    });
                }
            }
            if (you != null && !list.Contains(you)) list.Add(you);
            return list;
        }

        /// <summary>How many were on a past season's board for a ladder, and how many ended on each rank (Bronze
        /// ... Mythic), for "top x%" and the spread of the ladder.</summary>
        public static int[] PastSpread(string ladder, string season, out int placed)
        {
            var spread = new int[Ranked.MythicRank + 1];
            placed = 0;
            var board = World.Boards.LastOrDefault(b => b.Ladder == ladder && b.Season == season);
            if (board == null) return spread;
            placed = board.Placed;
            for (int bp = 0; bp < board.BpCounts.Length; bp++) spread[Ranked.RankOf(Ranked.StepOf(bp))] += board.BpCounts[bp];
            return spread;
        }

        static Standing FromFinish(SeasonFinish f, string name, string title, string border, int avatar, bool you)
        {
            return new Standing
            {
                Name = name, Title = title, Border = border, Avatar = avatar, Season = f.Season, IsYou = you,
                Step = f.Step, Bp = f.Bp, Wins = f.Wins, Losses = f.Losses, PeakStep = f.PeakStep, Places = f.Places,
            };
        }

        // ------------------------------------------------------------------ the file

        static void Write(BotWorld w, string path)
        {
            // laid out in memory first (whole arrays at a time), then written in one go: quick even for 75,000
            var raw = new MemoryStream(1 << 22);
            using (var o = new BinaryWriter(raw, System.Text.Encoding.UTF8, true))
            {
                o.Write("BFPL");
                o.Write(BotWorld.FileVersion);
                o.Write(w.Season ?? "");
                o.Write(w.SimulatedTo.Ticks);
                o.Write(w.Count);
                o.Write(Ranked.Ladders.Length);
                foreach (var l in Ranked.Ladders) o.Write(l);
                WriteStrings(o, w.TitleIds);
                WriteStrings(o, w.BorderIds);
                for (int i = 0; i < w.Count; i++) o.Write(w.Names[i] ?? "");
                WriteBlock(o, w.Title, w.Count * 2);
                WriteBlock(o, w.Border, w.Count * 2);
                o.Write(w.Skill); o.Write(w.Style); o.Write(w.TierCommander); o.Write(w.TierConstructed);
                WriteInts(o, w.Avatar); WriteInts(o, w.Seed);
                WriteBlock(o, w.Activity, w.Count * 4);
                foreach (var col in w.Share) WriteBlock(o, col, w.Count * 4);
                foreach (var set in new[] { w.Bp, w.Wins, w.Losses, w.Peak, w.LastGame, w.Places }) foreach (var col in set) WriteInts(o, col);
                WriteInts(o, w.CareerGames); WriteInts(o, w.CareerWins);
                o.Write(w.VsYou.Count);
                foreach (var kv in w.VsYou) { o.Write(kv.Key); o.Write(kv.Value[0]); o.Write(kv.Value[1]); }
                o.Write(w.Decks.Count);
                foreach (var kv in w.Decks)
                {
                    o.Write(kv.Key); o.Write(kv.Value.Count);
                    foreach (var d in kv.Value) { o.Write(d.Key ?? ""); o.Write(d.Value ?? ""); }
                }
                o.Write(w.Recent.Count);
                foreach (var kv in w.Recent) { o.Write(kv.Key ?? ""); WriteInts(o, kv.Value.ToArray()); }
                o.Write(w.Boards.Count);
                foreach (var b in w.Boards)
                {
                    o.Write(b.Season ?? ""); o.Write(b.Ladder ?? ""); o.Write(b.Placed);
                    WriteInts(o, b.BpCounts); WriteInts(o, b.Top); WriteInts(o, b.TopBp); WriteInts(o, b.TopWins);
                    WriteInts(o, b.TopLosses); WriteInts(o, b.TopPeak);
                    o.Write(b.TopPlaces != null);
                    if (b.TopPlaces != null) WriteInts(o, b.TopPlaces);
                }
            }
            using (var fs = File.Create(path))
                fs.Write(raw.GetBuffer(), 0, (int)raw.Length);
        }

        static BotWorld Read(string path)
        {
            var raw = new MemoryStream(File.ReadAllBytes(path), false);
            using (var r = new BinaryReader(raw))
            {
                if (r.ReadString() != "BFPL" || r.ReadInt32() != BotWorld.FileVersion) return null;
                var w = new BotWorld { Season = r.ReadString(), SimulatedTo = new DateTime(r.ReadInt64()) };
                int n = w.Count = r.ReadInt32();
                int L = r.ReadInt32();
                var ladders = new string[L];
                for (int l = 0; l < L; l++) ladders[l] = r.ReadString();
                if (!ladders.SequenceEqual(Ranked.Ladders)) return null;     // made for other ladders: start again
                w.TitleIds = ReadStrings(r);
                w.BorderIds = ReadStrings(r);
                w.Names = new string[n];
                for (int i = 0; i < n; i++) w.Names[i] = r.ReadString();
                w.Title = new ushort[n]; ReadBlock(r, w.Title, n * 2);
                w.Border = new ushort[n]; ReadBlock(r, w.Border, n * 2);
                w.Skill = r.ReadBytes(n); w.Style = r.ReadBytes(n); w.TierCommander = r.ReadBytes(n); w.TierConstructed = r.ReadBytes(n);
                w.Avatar = ReadInts(r); w.Seed = ReadInts(r);
                w.Activity = new float[n]; ReadBlock(r, w.Activity, n * 4);
                w.Share = new float[L][];
                for (int l = 0; l < L; l++) { w.Share[l] = new float[n]; ReadBlock(r, w.Share[l], n * 4); }
                Func<int, int[][]> cols = k => { var c = new int[k][]; for (int j = 0; j < k; j++) c[j] = ReadInts(r); return c; };
                w.Bp = cols(L); w.Wins = cols(L); w.Losses = cols(L); w.Peak = cols(L); w.LastGame = cols(L); w.Places = cols(4);
                w.CareerGames = ReadInts(r); w.CareerWins = ReadInts(r);
                for (int k = r.ReadInt32(); k > 0; k--) { int i = r.ReadInt32(); w.VsYou[i] = new[] { r.ReadInt32(), r.ReadInt32() }; }
                for (int k = r.ReadInt32(); k > 0; k--)
                {
                    int i = r.ReadInt32();
                    var d = new Dictionary<string, string>();
                    for (int m = r.ReadInt32(); m > 0; m--) d[r.ReadString()] = r.ReadString();
                    w.Decks[i] = d;
                }
                for (int k = r.ReadInt32(); k > 0; k--) { string key = r.ReadString(); w.Recent[key] = ReadInts(r).ToList(); }
                for (int k = r.ReadInt32(); k > 0; k--)
                {
                    var b = new SeasonBoard { Season = r.ReadString(), Ladder = r.ReadString(), Placed = r.ReadInt32() };
                    b.BpCounts = ReadInts(r); b.Top = ReadInts(r); b.TopBp = ReadInts(r); b.TopWins = ReadInts(r);
                    b.TopLosses = ReadInts(r); b.TopPeak = ReadInts(r);
                    if (r.ReadBoolean()) b.TopPlaces = ReadInts(r);
                    w.Boards.Add(b);
                }
                bool sane = w.Names.Length == n && w.Avatar.Length == n && w.Bp.All(c => c.Length == n) && w.Places.All(c => c.Length == n)
                            && w.TitleIds.Length > 0 && w.BorderIds.Length > 0
                            && w.Title.All(t => t < w.TitleIds.Length) && w.Border.All(t => t < w.BorderIds.Length);
                return sane ? w : null;
            }
        }

        // whole numbers from -1 to 65,534 (most of them) take two bytes, others four
        static void WriteInts(BinaryWriter o, int[] a)
        {
            o.Write(a.Length);
            bool small = true;
            foreach (var x in a) if (x < -1 || x > 65534) { small = false; break; }
            o.Write(small);
            if (!small) { WriteBlock(o, a, a.Length * 4); return; }
            var u = new ushort[a.Length];
            for (int i = 0; i < a.Length; i++) u[i] = (ushort)(a[i] + 1);
            WriteBlock(o, u, u.Length * 2);
        }

        static int[] ReadInts(BinaryReader r)
        {
            var a = new int[r.ReadInt32()];
            if (!r.ReadBoolean()) { ReadBlock(r, a, a.Length * 4); return a; }
            var u = new ushort[a.Length];
            ReadBlock(r, u, u.Length * 2);
            for (int i = 0; i < a.Length; i++) a[i] = u[i] - 1;
            return a;
        }

        static void WriteBlock(BinaryWriter o, Array a, int bytes)
        {
            var buf = new byte[bytes];
            Buffer.BlockCopy(a, 0, buf, 0, bytes);
            if (!BitConverter.IsLittleEndian) Flip(buf, Buffer.ByteLength(a) / a.Length);
            o.Write(buf);
        }

        static void ReadBlock(BinaryReader r, Array a, int bytes)
        {
            var buf = r.ReadBytes(bytes);
            if (buf.Length != bytes) throw new EndOfStreamException();
            if (!BitConverter.IsLittleEndian) Flip(buf, Buffer.ByteLength(a) / Math.Max(1, a.Length));
            Buffer.BlockCopy(buf, 0, a, 0, bytes);
        }

        static void Flip(byte[] buf, int size)
        {
            for (int i = 0; i + size <= buf.Length; i += size) Array.Reverse(buf, i, size);
        }

        static void WriteStrings(BinaryWriter o, string[] a)
        {
            o.Write(a.Length);
            foreach (var s in a) o.Write(s ?? "");
        }

        static string[] ReadStrings(BinaryReader r)
        {
            var a = new string[r.ReadInt32()];
            for (int i = 0; i < a.Length; i++) a[i] = r.ReadString();
            return a;
        }
    }

    /// <summary>Player-like names for the ranked bots: handles made of a word or two and sometimes a number,
    /// in the styles people pick (CamelCase, lower case, an underscore).</summary>
    public static class BotNames
    {
        static readonly string[] First =
        {
            "Ash", "Ember", "Frost", "Grim", "Wild", "Silent", "Iron", "Hollow", "Lucky", "Rapid", "Crimson", "Azure", "Verdant",
            "Golden", "Shadow", "Storm", "Arcane", "Feral", "Rune", "Stone", "Sly", "Brave", "Dusk", "Dawn", "Mossy", "Salty",
            "Tidal", "Cinder", "Gloom", "Bright", "Velvet", "Thorn", "Night", "Sun", "Moon", "Star", "Void", "Coral", "Copper",
            "Silver", "Rusty", "Quiet", "Swift", "Bold", "Wicked", "Merry", "Lone", "Pale", "Deep", "High", "Wary", "Echo",
            "Mist", "Rift", "Glass", "Bramble", "Hex", "Flint", "Sable", "Umber", "Briar", "Fable", "Cobalt", "Onyx", "Jade",
        };
        static readonly string[] Second =
        {
            "Fox", "Drake", "Owl", "Wolf", "Tide", "Mage", "Rook", "Lich", "Golem", "Sprite", "Knight", "Raven", "Bear", "Hydra",
            "Wisp", "Comet", "Thorn", "Moth", "Shark", "Badger", "Wyrm", "Sage", "Druid", "Ranger", "Rogue", "Bard", "Monk",
            "Viper", "Kraken", "Phoenix", "Gargoyle", "Imp", "Oracle", "Warden", "Herald", "Pilgrim", "Smith", "Caller", "Walker",
            "Weaver", "Binder", "Seeker", "Hunter", "Keeper", "Breaker", "Singer", "Shaper", "Strider", "Spark", "Blade", "Shield",
            "Crown", "Fang", "Claw", "Heart", "Mind", "Song", "Spell", "Brew", "Forge", "Gale", "Grove", "Vale", "Peak",
        };
        static readonly string[] Solo =
        {
            "Korvath", "Ilsandra", "Tobrin", "Maeve", "Quillon", "Rennick", "Sefa", "Daxter", "Oriel", "Pell", "Vashti", "Brannoc",
            "Ysolde", "Kestrel", "Lumen", "Zephyra", "Halden", "Corvin", "Mirela", "Thane", "Odessa", "Rhoswen", "Fenwick", "Isolde",
            "Tamsin", "Calder", "Elowen", "Brisk", "Nyx", "Wren", "Juniper", "Marlowe", "Soren", "Cassius", "Linnea", "Ferro",
        };

        public static string Make(System.Random rnd, HashSet<string> taken)
        {
            for (int tries = 0; tries < 200; tries++)
            {
                string n = Candidate(rnd);
                if (n.Length > 16) continue;
                if (!taken.Contains(n) && !string.Equals(n, "You", StringComparison.OrdinalIgnoreCase)) return n;
            }
            string fallback;
            do fallback = "Player" + rnd.Next(1000, 99999); while (taken.Contains(fallback));
            return fallback;
        }

        static string Candidate(System.Random rnd)
        {
            string a = First[rnd.Next(First.Length)], b = Second[rnd.Next(Second.Length)];
            string num = rnd.NextDouble() < 0.5 ? "" : rnd.NextDouble() < 0.5 ? rnd.Next(1, 100).ToString() : rnd.Next(1980, 2011).ToString();
            switch (rnd.Next(10))
            {
                case 0: case 1: case 2: return a + b + num;                                     // AshFox, EmberWolf92
                case 3: case 4: return (a + b).ToLowerInvariant() + num;                        // ashfox1997
                case 5: return a.ToLowerInvariant() + "_" + b.ToLowerInvariant() + num;          // ash_fox
                case 6: return "The" + a + b;                                                    // TheAshFox
                case 7: return Solo[rnd.Next(Solo.Length)] + (num.Length > 0 ? num : rnd.Next(1, 100).ToString());   // Kestrel7
                case 8: return Solo[rnd.Next(Solo.Length)] + b;                                  // TobrinWolf
                default: return a + b + "_" + rnd.Next(1, 1000);                                 // GrimRook_311
            }
        }
    }
}
