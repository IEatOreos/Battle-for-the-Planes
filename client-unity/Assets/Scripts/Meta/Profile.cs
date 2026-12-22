// Battle for the Planes - the player's local profile: coins, Mastery XP, quests, daily and weekly wins, packs,
// the card collection, wildcards (ProfileCrafting.cs), cosmetics (sleeves, titles, portraits and avatar borders), the inbox and achievement progress. Saved as JSON beside Unity's other
// files (Application.persistentDataPath/profile.json). Nothing is ever bought with real money: coins come
// from wins, quests, Mastery and achievements, and buy everything in the Store.
//
// The amounts and lists come from Catalog (Resources/Meta/catalog.json). Games report what happened through
// MatchTracker, which calls Record and RecordGame here.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Planes
{
    public class QuestState
    {
        public string Id;
        public int Progress;
    }

    public class InboxMessage
    {
        public int Id;
        public string Title, Body, Date;
        public bool Read, Claimed;
        public JArray Rewards = new JArray();
        public bool HasRewards { get { return Rewards != null && Rewards.Count > 0; } }
    }

    public class ProfileData
    {
        public int Version = 1;
        public string Name = "Planeswalker";
        public int Coins;
        public int Xp;
        public int MasteryClaimed;      // the highest Mastery level whose rewards were given
        public int InfinityClaimed;     // repeat rewards given past the last level
        public Dictionary<string, int> Packs = new Dictionary<string, int>();      // pack product key (PackProducts: the set code, or e.g. DFT_COLLECTOR) -> unopened ("" = newest set)
        public Dictionary<string, int> Stats = new Dictionary<string, int>();
        public Dictionary<string, int> Collection = new Dictionary<string, int>(); // "SET|Card name" -> copies
        public Dictionary<string, string> Rarity = new Dictionary<string, string>();  // "SET|Card name" -> C U R M
        public Dictionary<string, string> Shown = new Dictionary<string, string>();   // card name -> "SET#number": the version the collection shows
        public List<string> Sleeves = new List<string>();
        public List<string> Titles = new List<string>();
        public List<int> Avatars = new List<int>();
        public string Sleeve = "default";
        public string Title = "none";
        public int Avatar = -1;         // -1: your commander's art, as before
        public List<string> Borders = new List<string>();   // avatar borders owned (Borders.cs), apart from portraits
        public string Border = "";      // the equipped border ("": the default one)
        public List<QuestState> Quests = new List<QuestState>();
        public string QuestDay = "";
        public int RerollsUsed;
        public string WinDay = "";
        public int DailyWins;
        public string WinWeek = "";
        public int WeeklyWins;
        public List<InboxMessage> Inbox = new List<InboxMessage>();
        public int NextMessageId = 1;
        public List<string> Achieved = new List<string>();
        public List<string> TrackClaimed = new List<string>();     // "group@count"
        public Dictionary<string, int> Seen = new Dictionary<string, int>(); // what each tab showed last visit
        public List<string> RecentDecks = new List<string>();
        public List<string> RecordedGames = new List<string>();
        public List<string> DealsBought = new List<string>();
        public string DealDay = "";
        public List<string> KnownSets = new List<string>();        // newest first, from the engine
        public string StarterDeck = "";     // the Commander starter the player picked ("" = not picked yet)
        public bool StandardStarter;        // the 60-card Standard starter was given
        // the deck ids the engine returned for the two starters: a starter is known by its copy's id, never by its name
        // (a renamed copy keeps its starter tag; a deleted one is never given again). "" = not known (older profiles).
        public string StarterDeckId = "";
        public string StandardStarterId = "";
        // crafting (ProfileCrafting.cs)
        public Dictionary<string, int> Wildcards = new Dictionary<string, int>();       // C U R M -> wildcards to craft with
        public Dictionary<string, int> WildcardMisses = new Dictionary<string, int>();  // packs opened since one of that rarity came in a pack
        public int TrackUncommon = 3;       // the Wildcard Track: packs toward an uncommon wildcard (everyone starts at 3 of 6)
        public int TrackRare;               // packs toward a rare or mythic wildcard
        public int TrackRares;              // rare wildcards from the track since its last mythic one
        public int Vault;                   // vault progress, 1000 opens it
        public bool CraftingGift;           // the one-time wildcards that came with crafting were given
        // ranked (Ranked.cs): "constructed", "commander" and "fourplayer" -> this season's BP and record
        public Dictionary<string, RankState> Ranked = new Dictionary<string, RankState>();
        // where each ladder ended past seasons (Ranked.RollSeason), for leaderboards
        public List<SeasonFinish> RankHistory = new List<SeasonFinish>();
        public int CardStyles;              // card styles from season rewards, kept until card styles arrive
        // events (ProfileEvents.cs): the limited runs whose cards joined the collection and whose prizes were paid,
        // the entry paid for a run the engine hasn't made yet (refunded if it never comes), and the Gauntlet run
        public List<string> EventCardsGiven = new List<string>();
        public List<string> EventPrizesPaid = new List<string>();
        public int EventEntryPending;
        public GauntletRun Gauntlet;
        public int GauntletBest;            // the most Gauntlet stages ever won in one run
        public int GauntletWins;            // Gauntlet runs completed (all six stages)
    }

    /// <summary>A Planeswalker Gauntlet run: the deck it is played with and how far it has come.</summary>
    public class GauntletRun
    {
        public string Deck = "";
        public int Stage;           // the next stage to play (0 = Novice); the stage count when the run is won
        public bool Lost;           // a loss ended it
        public bool Paid;           // its end (prizes, best) was taken into account
    }

    /// <summary>What one finished game added (shown on the result screen).</summary>
    public class GameRewards
    {
        public bool Counted;
        public int Coins, Xp, LevelsGained;
        public List<string> Lines = new List<string>();
        /// <summary>A ranked game: what it did to the ladder (null otherwise).</summary>
        public RankChange Rank;
    }

    public static partial class Profile
    {
        static ProfileData data;
        /// <summary>Tests point this at a scratch file.</summary>
        public static string PathOverride;
        /// <summary>The clock (tests move it on to see a new day).</summary>
        public static Func<DateTime> Now = () => DateTime.Now;
        /// <summary>Runs after every change (the top bar's coins, badges...).</summary>
        public static event Action Changed;
        /// <summary>Raised when cards are added to the collection (the engine limits the deck editor to it).</summary>
        public static event Action CollectionChanged;
        /// <summary>Short notes for the player ("Quest complete: ..."), shown as toasts.</summary>
        public static Action<string, Color> Notify;

        static string FilePath { get { return PathOverride ?? ReviewPath("profile.json") ?? Path.Combine(Application.persistentDataPath, "profile.json"); } }

        /// <summary>In the editor's disposable review sandbox (Tools > Battle for the Planes > Review sandbox) the file
        /// lives in the sandbox's folder, whatever else happened to the editor's state; null in normal play.</summary>
        static string ReviewPath(string file)
        {
            string box = System.Environment.GetEnvironmentVariable("PLANES_REVIEW_SANDBOX");
            return string.IsNullOrEmpty(box) ? null : Path.Combine(box, file);
        }

        public static ProfileData Data
        {
            get
            {
                if (data == null) Load();
                return data;
            }
        }

        public static void Load()
        {
            data = null;
            try
            {
                if (File.Exists(FilePath)) data = JsonConvert.DeserializeObject<ProfileData>(File.ReadAllText(FilePath));
            }
            catch (Exception e)
            {
                Debug.LogWarning("The profile could not be read, starting a new one: " + e.Message);
                try { File.Copy(FilePath, FilePath + ".bad", true); } catch { }
            }
            if (data == null) data = NewProfile();
            Tick();
            if (UnlockBorders(false)) Save();   // borders earned before they existed (wins, Mastery)
            GiveCraftingGift();
        }

        public static void Reset()
        {
            // the engine's list of sets is not progress: it survives a reset, so the new account's packs (from level
            // 1's rewards) go to the newest set instead of waiting for a list that was already sent
            var known = data != null ? new List<string>(data.KnownSets) : new List<string>();
            data = NewProfile();
            if (known.Count > 0) SetKnownSets(known);
            Tick();
            GiveCraftingGift();
            Save();
            if (CollectionChanged != null) CollectionChanged();
        }

        static ProfileData NewProfile()
        {
            var d = new ProfileData();
            d.Coins = Catalog.Eco("startCoins", 1500);
            foreach (var s in Catalog.Sleeves.Where(s => s.Value<string>("unlock") == "free")) d.Sleeves.Add(s.Value<string>("id"));
            foreach (var t in Catalog.Titles.Where(t => t.Value<string>("unlock") == "free")) d.Titles.Add(t.Value<string>("id"));
            for (int i = 0; i < Catalog.Eco("freeAvatars", 8); i++) d.Avatars.Add(i);
            d.Border = Planes.Borders.Default;
            data = d;
            // level 1's rewards come with the profile
            d.MasteryClaimed = 1;
            foreach (var r in Catalog.MasteryRewards(1).OfType<JObject>()) Apply(r, false);
            var w = Catalog.Data["welcome"] as JObject;
            if (w != null)
                AddMessage(w.Value<string>("title"), w.Value<string>("body"), w["rewards"] as JArray);
            return d;
        }

        public static void Save()
        {
            if (data == null) return;
            try
            {
                string dir = Path.GetDirectoryName(FilePath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, JsonConvert.SerializeObject(data, Formatting.Indented));
                if (File.Exists(FilePath)) File.Delete(FilePath);
                File.Move(tmp, FilePath);
            }
            catch (Exception e)
            {
                Debug.LogWarning("The profile could not be saved: " + e.Message);
            }
        }

        static void Changes()
        {
            Save();
            if (Changed != null) Changed();
        }

        static void Say(string text, Color color) { if (Notify != null) Notify(text, color); }

        /// <summary>One reward note, as raised at its source: what gave it ("achievement", "milestone", "track",
        /// "mastery", "border", "vault"), that source's own id (an achievement's id, "group@at", a track step), the
        /// line to show and what it actually gave. Text and Color are the plain toast the note is otherwise.</summary>
        public sealed class RewardNotice
        {
            public string Source, Id, Label, Text;
            public JArray Rewards = new JArray();
            public Color Color;
        }

        // the notes raised inside AddPack(product, cards, out notices): held for that one opening, never said
        static List<RewardNotice> capture;

        /// <summary>A reward note: kept for the pack being added while one is (AddPack with notices), else said at once.</summary>
        static void Notice(string source, string id, string label, JArray rewards, string text, Color color)
        {
            if (capture == null) { Say(text, color); return; }
            capture.Add(new RewardNotice { Source = source, Id = id, Label = label, Text = text, Color = color,
                Rewards = rewards != null ? (JArray)rewards.DeepClone() : new JArray() });
        }

        static JArray One(JObject r) { return r != null ? new JArray(r.DeepClone()) : new JArray(); }

        // ------------------------------------------------------------------ days and weeks

        public static string Today { get { return Now().ToString("yyyy-MM-dd"); } }

        public static string ThisWeek
        {
            get
            {
                var d = Now().Date;
                return d.AddDays(-(((int)d.DayOfWeek + 6) % 7)).ToString("yyyy-MM-dd"); // the week's Monday
            }
        }

        /// <summary>Starts a new day or week when the clock has moved on: daily wins reset, a new quest arrives.</summary>
        public static void Tick()
        {
            var d = Data;
            bool changed = false;
            if (d.WinDay != Today) { d.WinDay = Today; d.DailyWins = 0; changed = true; }
            if (d.WinWeek != ThisWeek) { d.WinWeek = ThisWeek; d.WeeklyWins = 0; changed = true; }
            if (d.QuestDay != Today)
            {
                bool first = string.IsNullOrEmpty(d.QuestDay);
                d.QuestDay = Today;
                d.RerollsUsed = 0;
                int slots = Catalog.Eco("questSlots", 3);
                int add = first ? slots : 1; // one new quest a day, up to the number of slots
                for (int i = 0; i < add && d.Quests.Count < slots; i++)
                {
                    var q = PickQuest(null);
                    if (q != null) d.Quests.Add(new QuestState { Id = q });
                }
                changed = true;
            }
            if (Ranked.RollSeason()) changed = true;   // a new month: last season's rank rewards, back to Unranked
            if (changed) Save();
        }

        static string PickQuest(string not)
        {
            var have = new HashSet<string>(Data.Quests.Select(q => q.Id));
            var pool = Catalog.Quests.Select(q => q.Value<string>("id")).Where(id => id != not && !have.Contains(id)).ToList();
            if (pool.Count == 0) return null;
            var rng = new System.Random(Today.GetHashCode() ^ Data.Quests.Count * 7919 ^ (not ?? "").GetHashCode());
            return pool[rng.Next(pool.Count)];
        }

        public static int RerollsLeft { get { return Math.Max(0, Catalog.Eco("questRerollsPerDay", 1) - Data.RerollsUsed); } }

        /// <summary>Swaps a quest for a different one (once a day).</summary>
        public static bool Reroll(int index)
        {
            var d = Data;
            if (index < 0 || index >= d.Quests.Count || RerollsLeft <= 0) return false;
            var next = PickQuest(d.Quests[index].Id);
            if (next == null) return false;
            d.Quests[index] = new QuestState { Id = next };
            d.RerollsUsed++;
            Changes();
            return true;
        }

        // ------------------------------------------------------------------ coins, XP and Mastery

        public static int Coins { get { return Data.Coins; } }
        public static int Level { get { return Math.Min(Catalog.MaxLevel, 1 + Data.Xp / Catalog.XpPerLevel); } }
        public static int XpIntoLevel { get { return Level >= Catalog.MaxLevel ? (Data.Xp - (Catalog.MaxLevel - 1) * Catalog.XpPerLevel) % Math.Max(1, Catalog.Eco("infinityEvery", 1000)) : Data.Xp % Catalog.XpPerLevel; } }
        public static int XpForLevel { get { return Level >= Catalog.MaxLevel ? Catalog.Eco("infinityEvery", 1000) : Catalog.XpPerLevel; } }

        public static bool TrySpend(int coins)
        {
            if (coins < 0 || Data.Coins < coins) return false;
            Data.Coins -= coins;
            Bump("coinsSpent", coins);
            Changes();
            return true;
        }

        /// <summary>Gives rewards (coins, XP, packs, cosmetics) and saves. Returns what was given, in words.</summary>
        public static List<string> Grant(JArray rewards, bool announce = true)
        {
            var lines = new List<string>();
            if (rewards == null) return lines;
            foreach (var r in rewards.OfType<JObject>())
            {
                Apply(r, announce);
                lines.Add(Catalog.Describe(r));
            }
            Evaluate();
            Changes();
            return lines;
        }

        public static void Grant(JObject reward, bool announce = true) { Grant(new JArray(reward), announce); }

        static void Apply(JObject r, bool announce)
        {
            var d = Data;
            int n = r.Value<int?>("n") ?? 1;
            switch (r.Value<string>("kind"))
            {
                case "coins": d.Coins += n; break;
                case "xp": AddXp(n, announce); break;
                case "pack":
                    string set = r.Value<string>("set") ?? NewestSet ?? "";
                    d.Packs[set] = PackCount(set) + n;
                    break;
                case "sleeve": { string id = r.Value<string>("id"); if (!d.Sleeves.Contains(id)) d.Sleeves.Add(id); break; }
                case "title": { string id = r.Value<string>("id"); if (!d.Titles.Contains(id)) d.Titles.Add(id); break; }
                case "avatar": { int id = r.Value<int?>("id") ?? 0; if (!d.Avatars.Contains(id)) d.Avatars.Add(id); break; }
                case "border": { string id = r.Value<string>("id"); if (!string.IsNullOrEmpty(id) && !d.Borders.Contains(id)) d.Borders.Add(id); break; }
                case "wildcard": AddWildcards(r.Value<string>("rarity"), n); break;
                case "style": d.CardStyles += n; break;
            }
        }

        /// <summary>Adds Mastery XP and gives each level's rewards as it is reached. Returns the levels gained.</summary>
        static int AddXp(int xp, bool announce)
        {
            var d = Data;
            int before = Level;
            d.Xp += Math.Max(0, xp);
            int after = Level;
            for (int lv = d.MasteryClaimed + 1; lv <= after; lv++)
            {
                d.MasteryClaimed = lv;
                foreach (var r in Catalog.MasteryRewards(lv).OfType<JObject>()) Apply(r, announce);
                if (announce) Notice("mastery", "level:" + lv, "Mastery level " + lv, Catalog.MasteryRewards(lv), "Mastery level " + lv + "!  " + Catalog.Describe(Catalog.MasteryRewards(lv)), Theme.Brass);
            }
            if (after >= Catalog.MaxLevel)
            {
                int every = Math.Max(1, Catalog.Eco("infinityEvery", 1000));
                int earned = Math.Max(0, (d.Xp - (Catalog.MaxLevel - 1) * Catalog.XpPerLevel) / every);
                while (d.InfinityClaimed < earned)
                {
                    d.InfinityClaimed++;
                    foreach (var r in Catalog.EcoRewards("infinityReward").OfType<JObject>()) Apply(r, false);
                    if (announce) Notice("mastery", "beyond:" + d.InfinityClaimed, "Beyond level " + Catalog.MaxLevel, Catalog.EcoRewards("infinityReward"), "Beyond level " + Catalog.MaxLevel + ": " + Catalog.Describe(Catalog.EcoRewards("infinityReward")), Theme.Brass);
                }
            }
            return after - before;
        }

        // ------------------------------------------------------------------ cosmetics

        public static bool OwnsSleeve(string id) { return id == "default" || Data.Sleeves.Contains(id); }
        public static bool OwnsTitle(string id) { return id == "none" || Data.Titles.Contains(id); }
        public static bool OwnsAvatar(int id) { return id < 0 || Data.Avatars.Contains(id); }
        public static bool OwnsBorder(string id) { return !string.IsNullOrEmpty(id) && (Planes.Borders.Free(id) || Data.Borders.Contains(id)); }

        /// <summary>The border on your portrait everywhere: the one you equipped, or the default while it is not
        /// set or no longer yours.</summary>
        public static string EquippedBorder
        {
            get
            {
                string b = Data.Border;
                return !string.IsNullOrEmpty(b) && OwnsBorder(b) ? b : Planes.Borders.Default;
            }
        }

        /// <summary>Gives every border whose goal is reached: lifetime match wins, wins casting its colors or a
        /// Mastery level. Free ones need nothing. True when one was added.</summary>
        static bool UnlockBorders(bool announce)
        {
            var d = Data;
            bool added = false;
            foreach (var b in Planes.Borders.All)
            {
                string id = b.Value<string>("id");
                if (string.IsNullOrEmpty(id) || d.Borders.Contains(id)) continue;
                int n = b.Value<int?>("amount") ?? 0;
                string unlock = b.Value<string>("unlock");
                bool earned = (unlock == "wins" && Stat("wins") >= n) || (unlock == "mastery" && Level >= n)
                    || (unlock == "colors" && Stat(Planes.Borders.WinsKey(Planes.Borders.Colors(id))) >= n);
                if (!earned) continue;
                d.Borders.Add(id);
                added = true;
                if (announce) Notice("border", id, "New avatar border: " + b.Value<string>("name"), null, "New avatar border: " + b.Value<string>("name") + ". Equip it on your Profile.", Theme.Brass);
            }
            return added;
        }

        public static void Equip(string kind, string id)
        {
            var d = Data;
            if (kind == "sleeve" && OwnsSleeve(id)) d.Sleeve = id;
            else if (kind == "title" && OwnsTitle(id)) d.Title = id;
            else if (kind == "avatar") { int a; if (int.TryParse(id, out a) && OwnsAvatar(a)) d.Avatar = a; }
            else if (kind == "border" && OwnsBorder(id)) d.Border = id;
            else return;
            Changes();
        }

        public static void SetName(string name)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0 || name.Length > 24) return;
            Data.Name = name;
            Changes();
        }

        /// <summary>The sleeve on your own card backs in games.</summary>
        public static string SleeveKey { get { return "sleeve/" + (string.IsNullOrEmpty(Data.Sleeve) ? "default" : Data.Sleeve); } }

        // ------------------------------------------------------------------ packs and the collection

        public static string NewestSet { get { return Data.KnownSets.Count > 0 ? Data.KnownSets[0] : null; } }

        /// <summary>The engine's list of sets with packs (newest first). Packs given before it was known go to the newest.</summary>
        public static void SetKnownSets(IEnumerable<string> codes)
        {
            var d = Data;
            d.KnownSets = codes.Where(c => !string.IsNullOrEmpty(c)).ToList();
            int any;
            if (NewestSet != null && d.Packs.TryGetValue("", out any) && any > 0)
            {
                d.Packs.Remove("");
                d.Packs[NewestSet] = PackCount(NewestSet) + any;
            }
            Changes();
        }

        public static int PackCount(string set) { int n; return Data.Packs.TryGetValue(set ?? "", out n) ? n : 0; }
        public static int TotalPacks { get { return Data.Packs.Values.Sum(); } }

        /// <summary>Takes one pack of a set for opening (false if there is none).</summary>
        public static bool TakePack(string set)
        {
            int n = PackCount(set);
            if (n <= 0) return false;
            if (n == 1) Data.Packs.Remove(set); else Data.Packs[set] = n - 1;
            Changes();
            return true;
        }

        /// <summary>Gives back a pack that could not be opened (the engine refused).</summary>
        public static void ReturnPack(string set)
        {
            Data.Packs[set] = PackCount(set) + 1;
            Changes();
        }

        public static int Copies(string set, string name) { int n; return Data.Collection.TryGetValue(set + "|" + name, out n) ? n : 0; }
        public static int UniqueCards { get { return Data.Collection.Count; } }

        /// <summary>Adds an opened pack's cards. Some may turn into wildcards first (they are marked "wildcard" in
        /// the list, for the opening to show). Returns, for each card, whether it is the first copy. product is the
        /// pack's product key (PackProducts): the cards count under its card set.</summary>
        public static List<bool> AddPack(string product, JArray cards)
        {
            List<RewardNotice> ignored;
            return AddPack(product, cards, out ignored);
        }

        /// <summary>AddPack, keeping the reward notes this pack raises (achievements, milestones, Wildcard Track steps
        /// and what they lead to) for the caller to show when it chooses, instead of saying them now. Everything is
        /// given and saved exactly as before.</summary>
        public static List<bool> AddPack(string product, JArray cards, out List<RewardNotice> notices)
        {
            var outer = capture;
            capture = new List<RewardNotice>();
            try { return AddPackNow(product, cards); }
            finally { notices = capture; capture = outer; }
        }

        static List<bool> AddPackNow(string product, JArray cards)
        {
            string set = PackProducts.SetOf(product);
            var first = new List<bool>();
            var d = Data;
            PackWildcards(cards);
            foreach (var c in cards.OfType<JObject>())
            {
                string wild = c.Value<string>("wildcard");
                if (!string.IsNullOrEmpty(wild))
                {
                    AddWildcards(wild, 1);
                    Bump("wildcardsOpened", 1);
                    first.Add(false);
                    continue;
                }
                string cs = set;    // counted under the set the pack came from, like the set's size
                string name = c.Value<string>("name");
                string key = cs + "|" + name;
                int before = CopiesOf(name);
                int had;
                d.Collection.TryGetValue(key, out had);
                d.Collection[key] = had + 1;
                Got(name, c.Value<string>("set") ?? cs, c, true);
                string rarity = RarityLetter(c.Value<string>("rarity"));
                if (!string.IsNullOrEmpty(rarity)) d.Rarity[key] = rarity;
                first.Add(had == 0);
                if (rarity == "M") Bump("mythicsOpened", 1);
                Extra(rarity, before);
            }
            WildcardTrack();
            Bump("packsOpened", 1);
            Evaluate();
            Changes();
            if (CollectionChanged != null) CollectionChanged();
            return first;
        }

        /// <summary>Adds the cards of a deck the player was given (a starter): "N Card name (SET)" lines, as the
        /// engine writes deck lists. Basic lands are skipped: they are always free.</summary>
        public static int AddDeckCards(string deckText)
        {
            int added = 0;
            var d = Data;
            foreach (var raw in (deckText ?? "").Split('\n'))
            {
                var m = System.Text.RegularExpressions.Regex.Match(raw.Trim(), @"^(\d+)\s+(.+?)\s+\(([^)]+)\)");
                if (!m.Success) continue;
                string name = m.Groups[2].Value;
                if (BasicLands.Contains(name)) continue;
                int n = int.Parse(m.Groups[1].Value);
                string key = m.Groups[3].Value.ToUpperInvariant() + "|" + name;
                int had;
                d.Collection.TryGetValue(key, out had);
                d.Collection[key] = had + n;
                Got(name, m.Groups[3].Value.ToUpperInvariant(), null, false);
                added += n;
            }
            Evaluate();
            Changes();
            if (CollectionChanged != null) CollectionChanged();
            return added;
        }

        static readonly HashSet<string> BasicLands = new HashSet<string> {
            "Plains", "Island", "Swamp", "Mountain", "Forest", "Wastes",
            "Snow-Covered Plains", "Snow-Covered Island", "Snow-Covered Swamp", "Snow-Covered Mountain", "Snow-Covered Forest",
            "Snow-Covered Wastes" };

        /// <summary>
        /// Remembers which version of a card the collection shows: the exact printing ("SET#number") of the first
        /// copy, until a special version (full art, borderless, showcase...) comes out of a pack, which then shows.
        /// Special versions only come from packs: a crafted card or a starter deck's card is the set's regular one
        /// ("SET" alone, or its own number when it is the regular card).
        /// </summary>
        public static void Got(string name, string set, JObject card, bool fromPack)
        {
            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(set)) return;
            var shown = Data.Shown;
            string num = card == null ? null : card.Value<string>("num");
            bool special = card != null && !string.IsNullOrEmpty(card.Value<string>("style"));
            string exact = set.ToUpperInvariant() + (string.IsNullOrEmpty(num) || (special && !fromPack) ? "" : "#" + num);
            if (special && fromPack) shown[name] = exact;
            else if (!shown.ContainsKey(name)) shown[name] = exact;
        }

        /// <summary>Card name to the version the collection shows it in, for the engine. Cards earned before
        /// versions were kept show in the set they came from.</summary>
        public static Dictionary<string, string> ShownPrintings()
        {
            var all = new Dictionary<string, string>(Data.Shown);
            foreach (var key in Data.Collection.Keys)
            {
                int bar = key.IndexOf('|');
                if (bar <= 0) continue;
                string name = key.Substring(bar + 1);
                if (!all.ContainsKey(name)) all[name] = key.Substring(0, bar);
            }
            return all;
        }

        /// <summary>Copies owned of each card, all sets together: what the engine needs to limit the deck editor.</summary>
        public static Dictionary<string, int> CollectionByName()
        {
            var byName = new Dictionary<string, int>();
            foreach (var kv in Data.Collection)
            {
                int bar = kv.Key.IndexOf('|');
                string name = bar >= 0 ? kv.Key.Substring(bar + 1) : kv.Key;
                int had;
                byName.TryGetValue(name, out had);
                byName[name] = had + kv.Value;
            }
            return byName;
        }

        public static string RarityLetter(string r)
        {
            if (string.IsNullOrEmpty(r)) return "";
            char c = char.ToUpperInvariant(r[0]);
            return c == 'C' || c == 'U' || c == 'R' || c == 'M' ? c.ToString() : c == 'S' ? "R" : "";
        }

        /// <summary>Owned different cards of one set and rarity.</summary>
        public static int OwnedIn(string set, string rarity)
        {
            string prefix = set + "|";
            return Data.Collection.Keys.Count(k => k.StartsWith(prefix, StringComparison.Ordinal)
                && (rarity == null || (Data.Rarity.TryGetValue(k, out var r) && r == rarity)));
        }

        // ------------------------------------------------------------------ stats, quests, achievements

        public static int Stat(string key) { int n; return Data.Stats.TryGetValue(key, out n) ? n : 0; }

        static void Bump(string key, int n)
        {
            Data.Stats[key] = Stat(key) + n;
        }

        /// <summary>Something happened in a game: "spells" with the spell's colors, "lands", "attacks"...
        /// Adds to the lifetime count (and per color), moves matching quests on and checks achievements.</summary>
        public static void Record(string stat, int n = 1, string colors = null, bool save = true)
        {
            if (n <= 0) return;
            Bump(stat, n);
            if (!string.IsNullOrEmpty(colors))
                foreach (char c in colors.ToUpperInvariant().Distinct()) if ("WUBRG".IndexOf(c) >= 0) Bump(stat + ":" + c, n);
            AdvanceQuests(stat, n, colors);
            Evaluate();
            if (save) Changes();
        }

        static void AdvanceQuests(string stat, int n, string colors)
        {
            var d = Data;
            for (int i = d.Quests.Count - 1; i >= 0; i--)
            {
                var q = d.Quests[i];
                var def = Catalog.Quest(q.Id);
                if (def == null) { d.Quests.RemoveAt(i); continue; }
                if (def.Value<string>("stat") != stat) continue;
                string want = def.Value<string>("colors");
                if (!string.IsNullOrEmpty(want) && (string.IsNullOrEmpty(colors) || !colors.ToUpperInvariant().Any(c => want.IndexOf(c) >= 0))) continue;
                int goal = def.Value<int?>("goal") ?? 1;
                q.Progress = Math.Min(goal, q.Progress + n);
                if (q.Progress >= goal)
                {
                    d.Quests.RemoveAt(i);
                    Bump("questsDone", 1);
                    var rewards = Catalog.EcoRewards("questRewards");
                    foreach (var r in rewards.OfType<JObject>()) Apply(r, true);
                    Say("Quest complete: " + def.Value<string>("text") + "   " + Catalog.Describe(rewards), Theme.Aether);
                }
            }
        }

        public static JObject QuestDef(QuestState q) { return Catalog.Quest(q.Id); }

        /// <summary>Gives the rewards of every achievement and group milestone newly reached.</summary>
        public static void Evaluate()
        {
            var d = Data;
            Data.Stats["cardsCollected"] = d.Collection.Count;
            Data.Stats["level"] = Level;
            bool again = true;
            int guard = 0;
            while (again && guard++ < 5) // a reward can complete another goal (XP to a level, for example)
            {
                again = false;
                foreach (var g in Achievements.Groups())
                {
                    foreach (var goal in Achievements.Goals(g))
                    {
                        string id = goal.Value<string>("id");
                        if (d.Achieved.Contains(id) || Achievements.Progress(goal) < (goal.Value<int?>("goal") ?? 1)) continue;
                        d.Achieved.Add(id);
                        var r = goal["reward"] as JObject;
                        if (r != null) Apply(r, true);
                        Notice("achievement", id, goal.Value<string>("text"), One(r), "Achievement: " + goal.Value<string>("text") + (r != null ? "   " + Catalog.Describe(r) : ""), Theme.Brass);
                        again = true;
                    }
                    int done = Achievements.Completed(g);
                    foreach (var t in Achievements.Track(g))
                    {
                        string key = g.Value<string>("id") + "@" + t.Value<int>("at");
                        if (done < t.Value<int>("at") || d.TrackClaimed.Contains(key)) continue;
                        d.TrackClaimed.Add(key);
                        var r = t["reward"] as JObject;
                        if (r != null) Apply(r, true);
                        Notice("milestone", key, g.Value<string>("name") + " milestone", One(r), g.Value<string>("name") + " milestone: " + Catalog.Describe(r), Theme.Brass);
                        again = true;
                    }
                }
                d.Stats["level"] = Level;
            }
            UnlockBorders(true);
        }

        /// <summary>A finished game: counts it once (by its token), gives game XP and the daily and weekly win
        /// rewards. Returns what it added for the result screen.</summary>
        public static GameRewards RecordGame(string token, bool won, bool commander, string deckColors)
        {
            var g = new GameRewards();
            var d = Data;
            Tick();
            if (string.IsNullOrEmpty(token) || d.RecordedGames.Contains(token)) return g;
            d.RecordedGames.Add(token);
            if (d.RecordedGames.Count > 50) d.RecordedGames.RemoveRange(0, d.RecordedGames.Count - 50);
            g.Counted = true;
            int coins0 = d.Coins, xp0 = d.Xp, level0 = Level;

            var rewards = new JArray();
            rewards.Add(new JObject { ["kind"] = "xp", ["n"] = Catalog.Eco("xpPerGame", 50) });
            Bump("games", 1);
            AdvanceQuests("games", 1, null);
            if (won)
            {
                Bump("wins", 1);
                Bump(commander ? "winsCommander" : "winsSixty", 1);
                foreach (char c in (deckColors ?? "").ToUpperInvariant().Distinct()) if ("WUBRG".IndexOf(c) >= 0) Bump("winsWith:" + c, 1);
                BumpColorPairs(deckColors);
                AdvanceQuests("wins", 1, deckColors);
                if (d.DailyWins < Catalog.Eco("dailyWinCount", 15))
                {
                    foreach (var r in Catalog.EcoRewards(d.DailyWins == 0 ? "dailyWinFirst" : "dailyWinRest")) rewards.Add(r);
                    d.DailyWins++;
                }
                if (d.WeeklyWins < Catalog.Eco("weeklyWinCount", 15))
                {
                    foreach (var r in Catalog.EcoRewards("weeklyWin")) rewards.Add(r);
                    d.WeeklyWins++;
                }
            }
            else Bump("losses", 1);
            foreach (var r in rewards.OfType<JObject>()) Apply(r, true);
            Evaluate();
            g.Coins = d.Coins - coins0;
            g.Xp = d.Xp - xp0;
            g.LevelsGained = Level - level0;
            if (g.Coins > 0) g.Lines.Add("+" + g.Coins.ToString("N0") + " coins");
            if (g.Xp > 0) g.Lines.Add("+" + g.Xp.ToString("N0") + " Mastery XP");
            if (g.LevelsGained > 0) g.Lines.Add("Mastery level " + Level + "!");
            Changes();
            return g;
        }

        /// <summary>A win casting spells of two or more colors: counts it for the whole set (winsWith:WUB) and for each
        /// pair in it (winsWith:WU, winsWith:WB, winsWith:UB), for the guild borders (Borders.cs, unlock "colors").</summary>
        static void BumpColorPairs(string deckColors)
        {
            string c = Planes.Borders.Ordered(deckColors);
            if (c.Length < 2) return;
            Bump(Planes.Borders.WinsKey(c), 1);
            if (c.Length == 2) return;
            for (int i = 0; i < c.Length; i++)
                for (int j = i + 1; j < c.Length; j++) Bump(Planes.Borders.WinsKey(c[i].ToString() + c[j]), 1);
        }

        public static void NoteDeckSaved() { Record("decksSaved", 1); }

        /// <summary>Saves after a batch of Record(..., save: false) calls.</summary>
        public static void Flush() { Changes(); }

        public static void NotePlayed(string deckId)
        {
            if (string.IsNullOrEmpty(deckId)) return;
            var r = Data.RecentDecks;
            r.Remove(deckId);
            r.Insert(0, deckId);
            if (r.Count > 6) r.RemoveRange(6, r.Count - 6);
            Save();
        }

        // ------------------------------------------------------------------ inbox

        public static InboxMessage AddMessage(string title, string body, JArray rewards)
        {
            var d = Data;
            var m = new InboxMessage { Id = d.NextMessageId++, Title = title, Body = body, Date = Today, Rewards = rewards != null ? (JArray)rewards.DeepClone() : new JArray() };
            d.Inbox.Insert(0, m);
            if (d.Inbox.Count > 60) d.Inbox.RemoveRange(60, d.Inbox.Count - 60);
            if (data != null) Save();
            return m;
        }

        public static int Unread { get { return Data.Inbox.Count(m => !m.Read || (m.HasRewards && !m.Claimed)); } }

        public static void MarkRead(InboxMessage m)
        {
            if (m == null || m.Read) return;
            m.Read = true;
            Changes();
        }

        public static List<string> Claim(InboxMessage m)
        {
            if (m == null || m.Claimed || !m.HasRewards) return new List<string>();
            m.Claimed = true;
            m.Read = true;
            return Grant(m.Rewards);
        }

        // ------------------------------------------------------------------ tab badges

        /// <summary>Remembers what a tab showed, so its badge goes out until something new arrives.</summary>
        public static void MarkSeen(string tab, int value)
        {
            int had;
            if (Data.Seen.TryGetValue(tab, out had) && had == value) return;
            Data.Seen[tab] = value;
            Save();
        }

        public static int SeenValue(string tab) { int n; return Data.Seen.TryGetValue(tab, out n) ? n : 0; }
    }
}
