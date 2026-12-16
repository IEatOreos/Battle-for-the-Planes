// Battle for the Planes - the ranked bots: the other players on the ladders. Each one is an AI that looks like a
// player (a name, a portrait, an avatar border and a title) and keeps a record of its own. Underneath it has a
// hidden skill level (the engine's AiSkill: novice ... master), a play style and, for each kind of game, a deck
// tier that suits its skill (the engine's DeckPower: novice and apprentice 1-2, adept 2-3, veteran 3-4, expert
// 3-5, master 4-5). The engine picks the actual deck from that tier with the bot's seed, so a bot brings the same
// deck game after game (in a 60-card game, the same one for your deck's format).
//
// Skill is never tied to rank. Every bot starts each season Unranked, like you, and plays by the same ranked
// rules (Ranked.Apply). Bots play each other while you're away: the game works out the games that would have
// been played since it last looked, hour by hour (more in the evening), pairing bots near each other's rank.
// Who wins comes from their skill and deck tier (an Elo-like rating), with plenty of luck. So over a season the
// stronger and busier bots climb, and the top ranks fill with the best of them, but a strong bot that rarely
// plays can sit in Bronze, and a new season puts everyone back at Unranked.
//
// Ranked matchmaking (FindOpponents) pairs you with bots near your rank. Their real games against you count on
// their records too (RecordMatch). Standings gives what a leaderboard needs, for this season and past ones.
//
// The bots are kept in their own file beside the profile (ranked_bots.json), so resetting your account keeps
// the rest of the ladder. How many there are and how much they play is in the catalog ("ranked.bots").
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Planes
{
    /// <summary>One ranked bot. Its skill, style and deck tiers are hidden: nothing on screen shows them.</summary>
    public class RankedBot
    {
        public string Id, Name, Title, Border;
        /// <summary>A number picked once; the portrait is this modulo the number of Forge avatars.</summary>
        public int Avatar;
        /// <summary>The engine's skill level: novice, apprentice, adept, veteran, expert or master.</summary>
        public string Skill;
        /// <summary>auto, aggressive, balanced or defensive.</summary>
        public string Style;
        /// <summary>Picks the bot's deck in the engine, so it brings the same one each game.</summary>
        public int Seed;
        /// <summary>Ranked games a day it plays, all ladders together, on average.</summary>
        public float Activity;
        /// <summary>Ladder -> the share of its games played there (0: never plays that ladder).</summary>
        public Dictionary<string, float> Share = new Dictionary<string, float>();
        /// <summary>"commander" / "constructed" -> the deck tier it brings (1 Casual ... 5 Elite).</summary>
        public Dictionary<string, int> DeckTier = new Dictionary<string, int>();
        /// <summary>Ladder -> the name of the deck it brought to its last game against you.</summary>
        public Dictionary<string, string> Decks = new Dictionary<string, string>();
        /// <summary>Ladder -> this season's rank and record.</summary>
        public Dictionary<string, RankState> Ladders = new Dictionary<string, RankState>();
        /// <summary>Every ranked game it ever played (all seasons, all ladders).</summary>
        public int CareerGames, CareerWins, CareerLosses;
        /// <summary>Its games against you, and how many of them it won.</summary>
        public int GamesVsYou, WinsVsYou;
        /// <summary>Where each ladder ended past seasons.</summary>
        public List<SeasonFinish> Seasons = new List<SeasonFinish>();

        public float WinRate { get { return CareerGames > 0 ? (float)CareerWins / CareerGames : 0f; } }
    }

    /// <summary>Everyone on the ladders, saved as ranked_bots.json.</summary>
    public class BotWorld
    {
        public int Version = 1;
        /// <summary>The season the bots' ladders are in ("2026-12").</summary>
        public string Season;
        /// <summary>The bots' games are worked out up to this time.</summary>
        public DateTime SimulatedTo;
        public List<RankedBot> Bots = new List<RankedBot>();
        /// <summary>Ladder -> the ids of your last few ranked opponents (not matched again straight away).</summary>
        public Dictionary<string, List<string>> Recent = new Dictionary<string, List<string>>();
    }

    /// <summary>A ranked game being played against bots.</summary>
    public class RankedMatch
    {
        public string Ladder;
        public List<RankedBot> Bots = new List<RankedBot>();
        public bool Recorded;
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
        // the engine's ratings for its levels (AiSkill.java), and how the population spreads over them
        static readonly int[] SkillRating = { 1000, 1150, 1300, 1450, 1600, 1750 };
        static readonly float[] SkillMix = { 0.15f, 0.20f, 0.22f, 0.20f, 0.14f, 0.09f };
        // the deck tiers each level brings (DeckPower.tiersFor)
        static readonly int[][] SkillTiers = { new[] { 1, 2 }, new[] { 1, 2 }, new[] { 2, 3 }, new[] { 3, 4 }, new[] { 3, 4, 5 }, new[] { 4, 5 } };
        static readonly string[] Styles = { "auto", "auto", "auto", "aggressive", "balanced", "defensive" };
        /// <summary>Rating points a deck tier is worth either side of tier 3.</summary>
        const int DeckTierRating = 40;
        /// <summary>The Elo scale: a 150-point gap (one skill level) is about 60 / 40.</summary>
        const double EloScale = 900.0;
        /// <summary>Away longer than this, the bots' missed season is not played out game by game.</summary>
        const double MaxCatchUpDays = 40;

        static BotWorld world;

        static string FilePath { get { return PathOverride ?? Path.Combine(Application.persistentDataPath, "ranked_bots.json"); } }

        static JObject Cfg
        {
            get
            {
                var r = Catalog.Data["ranked"] as JObject;
                return (r != null ? r["bots"] as JObject : null) ?? new JObject();
            }
        }
        static int Count { get { return Mathf.Clamp(Cfg.Value<int?>("count") ?? 400, 16, 5000); } }
        static float GamesPerDay { get { return Mathf.Clamp(Cfg.Value<float?>("gamesPerDay") ?? 4f, 0.1f, 50f); } }

        public static BotWorld World
        {
            get
            {
                if (world == null) Load();
                return world;
            }
        }

        public static void Load()
        {
            world = null;
            try
            {
                if (File.Exists(FilePath)) world = JsonConvert.DeserializeObject<BotWorld>(File.ReadAllText(FilePath));
            }
            catch (Exception e)
            {
                Debug.LogWarning("The ranked bots could not be read, making new ones: " + e.Message);
                try { File.Copy(FilePath, FilePath + ".bad", true); } catch { }
            }
            if (world == null || world.Bots == null || world.Bots.Count == 0) world = NewWorld(new System.Random());
            if (world.Recent == null) world.Recent = new Dictionary<string, List<string>>();
            CatchUp();      // the games played while the game was closed (on a new ladder: this season's so far)
        }

        public static void Save()
        {
            if (world == null) return;
            try
            {
                string dir = Path.GetDirectoryName(FilePath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, JsonConvert.SerializeObject(world, Formatting.None));
                if (File.Exists(FilePath)) File.Delete(FilePath);
                File.Move(tmp, FilePath);
            }
            catch (Exception e)
            {
                Debug.LogWarning("The ranked bots could not be saved: " + e.Message);
            }
        }

        /// <summary>Starts the ladder over with new bots (the debug menu). The current season is played out to now.</summary>
        public static void Reset()
        {
            world = NewWorld(new System.Random());
            Match = null;
            CatchUp();
        }

        static DateTime MonthStart(DateTime t) { return new DateTime(t.Year, t.Month, 1); }
        static string SeasonOf(DateTime t) { return t.ToString("yyyy-MM", CultureInfo.InvariantCulture); }

        // ------------------------------------------------------------------ making the bots

        /// <summary>A new ladder: the bots, all Unranked, with this season's games still to be worked out from its
        /// first day (CatchUp plays them).</summary>
        static BotWorld NewWorld(System.Random rnd)
        {
            var now = Profile.Now();
            var w = new BotWorld { Season = SeasonOf(now), SimulatedTo = MonthStart(now) };
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < Count; i++) w.Bots.Add(NewBot(rnd, i, names));
            return w;
        }

        static RankedBot NewBot(System.Random rnd, int index, HashSet<string> names)
        {
            int skill = Pick(rnd, SkillMix);
            var b = new RankedBot
            {
                Id = "b" + index.ToString("D4"),
                Skill = Skills[skill],
                Style = Styles[rnd.Next(Styles.Length)],
                Seed = rnd.Next(1, int.MaxValue),
                Avatar = rnd.Next(0, 100000),
            };
            // games a day: most play a few, some grind; better players play a little more
            double typical = GamesPerDay * (0.75 + 0.1 * skill);
            b.Activity = (float)Math.Min(typical * 12, Math.Exp(Math.Log(typical) + Gauss(rnd) * 0.7));
            // which ladders: one favorite, some time on the others (a few never touch a ladder)
            var w = new float[Ranked.Ladders.Length];
            for (int i = 0; i < w.Length; i++) w[i] = rnd.NextDouble() < 0.15 ? 0f : (float)Math.Pow(rnd.NextDouble(), 2);
            w[rnd.Next(w.Length)] += 1f;
            float sum = w.Sum();
            for (int i = 0; i < w.Length; i++) b.Share[Ranked.Ladders[i]] = w[i] / sum;
            var tiers = SkillTiers[skill];
            b.DeckTier[Ranked.Commander] = tiers[rnd.Next(tiers.Length)];
            b.DeckTier[Ranked.Constructed] = tiers[rnd.Next(tiers.Length)];
            b.Name = BotNames.Make(rnd, names);
            names.Add(b.Name);
            b.Title = PickTitle(rnd);
            b.Border = PickBorder(rnd, skill, (float)(b.Activity / typical));
            return b;
        }

        static string PickTitle(System.Random rnd)
        {
            var ids = Catalog.Titles.Select(t => t.Value<string>("id")).Where(id => !string.IsNullOrEmpty(id) && id != "none").ToList();
            return ids.Count == 0 || rnd.NextDouble() < 0.4 ? "none" : ids[rnd.Next(ids.Count)];
        }

        static readonly string[] BorderTiers = { "Common", "Uncommon", "Rare", "Epic", "Legendary", "Mythic" };

        /// <summary>Mostly the free border; the rarer ones more often for keen and skilled players.</summary>
        static string PickBorder(System.Random rnd, int skill, float keenness)
        {
            var all = Borders.All.Select(x => x.Value<string>("id")).Where(id => !string.IsNullOrEmpty(id)).ToList();
            if (all.Count == 0) return Borders.Default;
            var weights = all.Select(id =>
            {
                int t = Math.Max(0, Array.IndexOf(BorderTiers, Borders.Tier(id)));
                double baseW = 6.0 / (1 + t * 1.2);
                return (float)(baseW * (1 + t * 0.15 * (skill + Math.Min(3f, keenness))));
            }).ToArray();
            return all[Pick(rnd, weights)];
        }

        static int Pick(System.Random rnd, float[] weights)
        {
            double r = rnd.NextDouble() * weights.Sum();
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

        static int Poisson(System.Random rnd, double lambda)
        {
            if (lambda <= 0) return 0;
            double l = Math.Exp(-lambda), p = 1.0;
            int k = 0;
            do { k++; p *= rnd.NextDouble(); } while (p > l && k < 12);
            return k - 1;
        }

        // ------------------------------------------------------------------ ranks and strength

        public static RankState State(RankedBot b, string ladder)
        {
            RankState s;
            if (!b.Ladders.TryGetValue(ladder, out s) || s == null) { s = new RankState { Season = World.Season }; b.Ladders[ladder] = s; }
            return s;
        }

        /// <summary>-1 while Unranked.</summary>
        public static int Step(RankedBot b, string ladder) { var s = State(b, ladder); return s.Placed ? Ranked.StepOf(s.Bp) : -1; }

        public static string Title(RankedBot b, string ladder) { return Ranked.StepTitle(Step(b, ladder)); }

        static int SkillIndex(RankedBot b) { return Math.Max(0, Array.IndexOf(Skills, b.Skill)); }

        /// <summary>The bot's deck tier for a ladder's kind of game.</summary>
        public static int DeckTierOf(RankedBot b, string ladder)
        {
            int t;
            return b.DeckTier.TryGetValue(Ranked.DeckKind(ladder), out t) ? Mathf.Clamp(t, 1, 5) : 3;
        }

        /// <summary>How strong the bot plays on a ladder: its skill's rating and its deck.</summary>
        static double Rating(RankedBot b, string ladder)
        {
            return SkillRating[SkillIndex(b)] + DeckTierRating * (DeckTierOf(b, ladder) - 3);
        }

        // ------------------------------------------------------------------ the games the bots play

        /// <summary>Works out the bots' games from where the ladder left off until now, an hour at a time, and
        /// starts a new season for them when a month ends. Cheap when little time has passed.</summary>
        public static void CatchUp()
        {
            var w = World;
            var now = Profile.Now();
            if (w.SimulatedTo > now) w.SimulatedTo = now;   // the clock went back
            var rnd = new System.Random();
            bool changed = false;
            if ((now - w.SimulatedTo).TotalDays > MaxCatchUpDays)
            {
                // away for a long while: the seasons missed end where they stood, and this one is played from its start
                w.SimulatedTo = MonthStart(now);
                changed = true;
            }
            while (w.SimulatedTo.AddHours(1) <= now)
            {
                var t = w.SimulatedTo;
                if (SeasonOf(t) != w.Season) { NewSeason(SeasonOf(t)); changed = true; }
                PlayHour(t, rnd);
                w.SimulatedTo = t.AddHours(1);
                changed = true;
            }
            if (SeasonOf(now) != w.Season) { NewSeason(SeasonOf(now)); changed = true; }
            if (changed) Save();
        }

        /// <summary>Every bot's ladders end the season: where they stood goes into its history, and all start
        /// again Unranked.</summary>
        static void NewSeason(string season)
        {
            var w = World;
            foreach (var b in w.Bots)
            {
                foreach (var ladder in Ranked.Ladders)
                {
                    RankState s;
                    if (b.Ladders.TryGetValue(ladder, out s) && s != null && s.Placed) b.Seasons.Add(Ranked.Finish(s, ladder));
                    b.Ladders[ladder] = new RankState { Season = season };
                }
                if (b.Seasons.Count > 36) b.Seasons.RemoveRange(0, b.Seasons.Count - 36);
            }
            w.Season = season;
            w.Recent.Clear();
        }

        /// <summary>One hour of bot games on every ladder: who plays (busier in the evening), paired with bots
        /// near their rank, and the results.</summary>
        static void PlayHour(DateTime t, System.Random rnd)
        {
            double busy = 1.0 + 0.6 * Math.Sin((t.Hour - 14) / 24.0 * 2.0 * Math.PI);
            var w = World;
            foreach (var ladder in Ranked.Ladders)
            {
                int seats = Ranked.SeatsOf(ladder);
                var queue = new List<KeyValuePair<double, RankedBot>>();
                foreach (var b in w.Bots)
                {
                    float share;
                    if (!b.Share.TryGetValue(ladder, out share) || share <= 0f) continue;
                    int games = Poisson(rnd, b.Activity * share / 24.0 * busy);
                    if (games == 0) continue;
                    int step = Step(b, ladder);
                    for (int g = 0; g < games; g++) queue.Add(new KeyValuePair<double, RankedBot>(step + rnd.NextDouble() * 1.5, b));
                }
                queue.Sort((a, c) => a.Key.CompareTo(c.Key));
                for (int i = 0; i + seats <= queue.Count; i += seats)
                {
                    var table = new List<RankedBot>();
                    for (int k = 0; k < seats; k++) table.Add(queue[i + k].Value);
                    if (table.Distinct().Count() < seats) continue;     // a bot can't play itself
                    var order = Finish(table, ladder, rnd);
                    for (int p = 0; p < order.Count; p++) Record(order[p], ladder, p + 1, seats, t, false);
                }
            }
        }

        /// <summary>The order a table finishes in, first place first: each place goes to one of those left, more
        /// likely the stronger they are (one-on-one, this is the Elo chance of a win).</summary>
        static List<RankedBot> Finish(List<RankedBot> table, string ladder, System.Random rnd)
        {
            var left = new List<RankedBot>(table);
            var order = new List<RankedBot>();
            while (left.Count > 1)
            {
                var weights = left.Select(b => (float)Math.Pow(10.0, (Rating(b, ladder) - 1375.0) / EloScale)).ToArray();
                int i = Pick(rnd, weights);
                order.Add(left[i]);
                left.RemoveAt(i);
            }
            order.Add(left[0]);
            return order;
        }

        static void Record(RankedBot b, string ladder, int place, int seats, DateTime when, bool vsYou)
        {
            var s = State(b, ladder);
            if (s.Season != World.Season) { s = new RankState { Season = World.Season }; b.Ladders[ladder] = s; }
            Ranked.Apply(s, ladder, place, seats, when);
            b.CareerGames++;
            if (place == 1) b.CareerWins++;
            else b.CareerLosses++;
            if (vsYou)
            {
                b.GamesVsYou++;
                if (place == 1) b.WinsVsYou++;
            }
        }

        // ------------------------------------------------------------------ matchmaking

        /// <summary>Bots for your next ranked game on a ladder (1 for one-on-one, 3 for four-player): ones that
        /// play that ladder and stand near your rank (Unranked is next to Bronze Tier 4). The search widens until
        /// there are enough to choose from; busier bots are found more often; your last few opponents are left
        /// out when there's a choice.</summary>
        public static List<RankedBot> FindOpponents(string ladder, int count, System.Random rnd = null)
        {
            CatchUp();
            rnd = rnd ?? new System.Random();
            int me = Ranked.Step(ladder);
            string myName = (Profile.Data.Name ?? "").Trim();
            List<string> recent;
            if (!World.Recent.TryGetValue(ladder, out recent)) recent = new List<string>();
            var plays = World.Bots.Where(b =>
            {
                float share;
                return b.Share.TryGetValue(ladder, out share) && share > 0f && !string.Equals(b.Name, myName, StringComparison.OrdinalIgnoreCase)
                       && !string.Equals(b.Name, "You", StringComparison.OrdinalIgnoreCase);
            }).ToList();
            if (plays.Count < count) plays = World.Bots.ToList();
            var fresh = plays.Where(b => !recent.Contains(b.Id)).ToList();
            if (fresh.Count >= count * 3) plays = fresh;
            List<RankedBot> pool = plays;
            foreach (int reach in new[] { 0, 1, 2, 3, 5, 8, 12 })
            {
                var near = plays.Where(b => Math.Abs(Step(b, ladder) - me) <= reach).ToList();
                if (near.Count >= Math.Max(count * 4, 6)) { pool = near; break; }
            }
            var picked = new List<RankedBot>();
            var left = new List<RankedBot>(pool);
            while (picked.Count < count && left.Count > 0)
            {
                var weights = left.Select(b => 0.5f + b.Activity * b.Share[ladder]).ToArray();
                int i = Pick(rnd, weights);
                picked.Add(left[i]);
                left.RemoveAt(i);
            }
            return picked;
        }

        /// <summary>The game against these bots is starting: remembered for its result, the table's borders and
        /// the loading screen.</summary>
        public static void Begin(string ladder, List<RankedBot> bots)
        {
            Match = new RankedMatch { Ladder = ladder, Bots = bots.ToList() };
            List<string> recent;
            if (!World.Recent.TryGetValue(ladder, out recent)) World.Recent[ladder] = recent = new List<string>();
            foreach (var b in bots) { recent.Remove(b.Id); recent.Add(b.Id); }
            while (recent.Count > 6) recent.RemoveAt(0);
        }

        /// <summary>The bot's seat for "start_game": its name, hidden skill and style, portrait, and the deck tier
        /// and seed the engine picks its deck with (see protocol/README.md).</summary>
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
        /// likely in order of life and skill. Each bot's ladder moves by the same rules as yours.</summary>
        public static void RecordMatch(int yourPlace, IList<string> knockedOut = null, IDictionary<string, int> life = null)
        {
            var m = Match;
            if (m == null || m.Recorded) return;
            m.Recorded = true;
            CatchUp();
            int seats = m.Bots.Count + 1;
            var places = PlacesFor(m, yourPlace, seats, knockedOut, life, new System.Random());
            var now = Profile.Now();
            foreach (var b in m.Bots) Record(b, m.Ladder, places[b], seats, now, true);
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

        /// <summary>This season's standings on a ladder: every placed player, bots and you, best first (BP, then
        /// wins, then who got there first). Unranked players aren't on the board.</summary>
        public static List<Standing> Standings(string ladder)
        {
            CatchUp();
            var list = new List<Standing>();
            foreach (var b in World.Bots)
            {
                var s = State(b, ladder);
                if (!s.Placed) continue;
                list.Add(new Standing
                {
                    Name = b.Name, Title = b.Title, Border = b.Border, Avatar = AvatarOf(b), Season = World.Season,
                    Step = Ranked.StepOf(s.Bp), Bp = s.Bp, Wins = s.Wins, Losses = s.Losses, PeakStep = s.PeakStep,
                    Places = s.Places, LastGame = s.LastGame,
                });
            }
            var me = Ranked.State(ladder);
            if (me.Placed)
            {
                var d = Profile.Data;
                list.Add(new Standing
                {
                    Name = d.Name, Title = d.Title, Border = Profile.EquippedBorder, Avatar = d.Avatar, Season = me.Season, IsYou = true,
                    Step = Ranked.StepOf(me.Bp), Bp = me.Bp, Wins = me.Wins, Losses = me.Losses, PeakStep = me.PeakStep,
                    Places = me.Places, LastGame = me.LastGame,
                });
            }
            return Order(list);
        }

        /// <summary>Where everyone finished a past season ("2026-11") on a ladder, best first.</summary>
        public static List<Standing> PastStandings(string ladder, string season)
        {
            var list = new List<Standing>();
            foreach (var b in World.Bots)
                foreach (var f in b.Seasons.Where(x => x.Ladder == ladder && x.Season == season))
                    list.Add(FromFinish(f, b.Name, b.Title, b.Border, AvatarOf(b), false));
            var d = Profile.Data;
            if (d.RankHistory != null)
                foreach (var f in d.RankHistory.Where(x => x.Ladder == ladder && x.Season == season))
                    list.Add(FromFinish(f, d.Name, d.Title, Profile.EquippedBorder, d.Avatar, true));
            return Order(list);
        }

        static Standing FromFinish(SeasonFinish f, string name, string title, string border, int avatar, bool you)
        {
            return new Standing
            {
                Name = name, Title = title, Border = border, Avatar = avatar, Season = f.Season, IsYou = you,
                Step = f.Step, Bp = f.Bp, Wins = f.Wins, Losses = f.Losses, PeakStep = f.PeakStep, Places = f.Places,
            };
        }

        static List<Standing> Order(List<Standing> list)
        {
            var sorted = list.OrderByDescending(x => x.Bp).ThenByDescending(x => x.Wins).ThenBy(x => x.LastGame ?? "").ToList();
            for (int i = 0; i < sorted.Count; i++) sorted[i].Position = i + 1;
            return sorted;
        }

        /// <summary>Your place on this season's board for a ladder (0: not on it yet).</summary>
        public static int YourPosition(string ladder)
        {
            var you = Standings(ladder).FirstOrDefault(x => x.IsYou);
            return you != null ? you.Position : 0;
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
