// Battle for the Planes - wildcards and crafting, the way the big online client does them. A wildcard is
// spent to craft any card of its rarity: common, uncommon, rare or mythic. They come from:
//   - packs: a card in a pack may turn into a wildcard of its slot's rarity (on average one common wildcard
//     in 3 packs, an uncommon in 5, a rare in 30 and a mythic in 30; every pack without one makes the next
//     a little likelier, and getting one sets it back);
//   - the Wildcard Track: every pack opened moves two tracks on by one. Six packs on the uncommon track give
//     an uncommon wildcard (everyone starts 3 packs in); six on the rare track give a rare wildcard, and every
//     fifth one is a mythic instead;
//   - the Vault: a fifth or later copy of a common adds 1 point (an uncommon 3) and at 1,000 points the Vault
//     opens: 1 mythic, 2 rare and 3 uncommon wildcards arrive in the inbox. A fifth rare or mythic is turned
//     into coins (the engine already swaps them for cards you have fewer of while it can);
//   - rewards: {"kind":"wildcard","rarity":"R","n":1} anywhere in the catalog.
// All the numbers are under "wildcards" in Resources/Meta/catalog.json.
//
// Crafting adds the printing the player chose to the collection (under its set, like a pack card) and tells
// the engine, which then lets the deck editor use it. Basic lands are free and never crafted.
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Planes
{
    public static partial class Profile
    {
        public static readonly string[] WildcardRarities = { "C", "U", "R", "M" };
        /// <summary>The most copies of one card crafting makes (a playset).</summary>
        public const int CraftLimit = 4;
        static readonly System.Random wildRng = new System.Random();
        /// <summary>Tests replace the dice: given the chance (0-1), true when the roll succeeds.</summary>
        public static Func<double, bool> Roll = p => wildRng.NextDouble() < p;

        static JObject WildConfig { get { return Catalog.Data["wildcards"] as JObject ?? new JObject(); } }
        static int WildNum(string key, int fallback) { return WildConfig.Value<int?>(key) ?? fallback; }
        static int WildNum(string group, string r, int fallback) { var g = WildConfig[group] as JObject; return g != null ? (g.Value<int?>(r) ?? fallback) : fallback; }

        public static string RarityName(string r)
        {
            switch (r)
            {
                case "C": return "Common";
                case "U": return "Uncommon";
                case "R": return "Rare";
                case "M": return "Mythic";
                default: return "";
            }
        }

        /// <summary>The color of a rarity's wildcards and gems: slate, silver, gold, orange.</summary>
        public static Color RarityColor(string r)
        {
            switch (r)
            {
                case "U": return new Color32(196, 214, 236, 255);
                case "R": return new Color32(255, 204, 92, 255);
                case "M": return new Color32(255, 132, 52, 255);
                default: return new Color32(156, 162, 180, 255);
            }
        }

        public static int Wildcards(string r) { int n; return r != null && Data.Wildcards.TryGetValue(r, out n) ? n : 0; }
        public static int TotalWildcards { get { return Data.Wildcards.Values.Sum(); } }

        static void AddWildcards(string r, int n)
        {
            r = CraftRarity(r);
            if (r == null || n == 0) return;
            Data.Wildcards[r] = Math.Max(0, Wildcards(r) + n);
        }

        /// <summary>The wildcard a card of this rarity needs: C U R M (special cards count as rare), or null for
        /// basic lands and anything without a rarity.</summary>
        public static string CraftRarity(string rarity)
        {
            string r = RarityLetter(rarity);
            return r == "" ? null : r;
        }

        /// <summary>Copies of a card owned, every printing together.</summary>
        public static int CopiesOf(string name)
        {
            if (string.IsNullOrEmpty(name)) return 0;
            int n = 0;
            string tail = "|" + name;
            foreach (var kv in Data.Collection)
                if (kv.Key.EndsWith(tail, StringComparison.Ordinal) && kv.Key.IndexOf('|') == kv.Key.Length - tail.Length) n += kv.Value;
            return n;
        }

        public static bool IsBasicLand(string name) { return BasicLands.Contains(name ?? ""); }

        /// <summary>How many more copies of a card crafting can make (up to four owned).</summary>
        public static int CraftRoom(string name) { return Math.Max(0, CraftLimit - CopiesOf(name)); }

        /// <summary>Why n copies of a card can't be crafted now, or null when they can. A card of the deck
        /// editor's list: name, set, rarity.</summary>
        public static string CraftBlocker(JObject card, int n = 1)
        {
            if (card == null) return "No card";
            string name = card.Value<string>("name");
            if (card.Value<bool?>("basic") == true || IsBasicLand(name)) return "Basic lands are free: there is nothing to craft.";
            string r = CraftRarity(card.Value<string>("rarity"));
            if (r == null) return "This card can't be crafted.";
            int room = CraftRoom(name);
            if (room <= 0) return "You have " + CraftLimit + " copies, as many as crafting makes.";
            if (n > room) return "Crafting makes at most " + CraftLimit + " copies: you can make " + room + " more.";
            int have = Wildcards(r);
            if (have < n)
                return "Not enough " + RarityName(r).ToLowerInvariant() + " wildcards: this needs " + n + ", you have " + have + ".";
            return null;
        }

        /// <summary>Spends n wildcards of the card's rarity for n copies of this printing, and saves. False (and
        /// nothing changes) when CraftBlocker says no.</summary>
        public static bool Craft(JObject card, int n = 1)
        {
            if (n <= 0 || CraftBlocker(card, n) != null) return false;
            string name = card.Value<string>("name"), set = (card.Value<string>("set") ?? "").ToUpperInvariant();
            string r = CraftRarity(card.Value<string>("rarity"));
            var d = Data;
            d.Wildcards[r] = Wildcards(r) - n;
            string key = set + "|" + name;
            int had;
            d.Collection.TryGetValue(key, out had);
            d.Collection[key] = had + n;
            d.Rarity[key] = r;
            Got(name, set, card, false);    // crafting makes the set's regular version: special ones only come from packs
            Bump("cardsCrafted", n);
            Evaluate();
            Changes();
            if (CollectionChanged != null) CollectionChanged();
            return true;
        }

        /// <summary>Crafts a list of cards in one go, each entry n copies: all of them or, when the wildcards
        /// don't stretch that far, none. Returns how many were crafted.</summary>
        public static int CraftAll(List<KeyValuePair<JObject, int>> list)
        {
            var need = new Dictionary<string, int>();
            foreach (var e in list)
            {
                string r = CraftRarity(e.Key.Value<string>("rarity"));
                if (r == null) continue;
                need[r] = (need.TryGetValue(r, out var n) ? n : 0) + e.Value;
            }
            if (need.Any(kv => Wildcards(kv.Key) < kv.Value)) return 0;
            int made = 0;
            var d = Data;
            foreach (var e in list)
            {
                string r = CraftRarity(e.Key.Value<string>("rarity"));
                if (r == null || e.Value <= 0) continue;
                string name = e.Key.Value<string>("name"), set = (e.Key.Value<string>("set") ?? "").ToUpperInvariant();
                string key = set + "|" + name;
                int had;
                d.Collection.TryGetValue(key, out had);
                d.Collection[key] = had + e.Value;
                d.Rarity[key] = r;
                Got(name, set, e.Key, false);
                d.Wildcards[r] = Wildcards(r) - e.Value;
                made += e.Value;
            }
            if (made == 0) return 0;
            Bump("cardsCrafted", made);
            Evaluate();
            Changes();
            if (CollectionChanged != null) CollectionChanged();
            return made;
        }

        // ------------------------------------------------------------------ wildcards from packs

        /// <summary>The chance this pack brings a wildcard of a rarity, after so many packs without one: rises
        /// steadily so the average wait is the catalog's "1 in N".</summary>
        public static double WildcardChance(string r, int packsWithout)
        {
            int every = WildNum("packOdds", r, r == "C" ? 3 : r == "U" ? 5 : 30);
            if (every <= 0) return 0;
            double step = Math.PI / (2 * (every + 0.3) * (every + 0.3));
            return Math.Min(1.0, step * (packsWithout + 1));
        }

        static bool RollFor(string r)
        {
            int misses;
            Data.WildcardMisses.TryGetValue(r, out misses);
            bool hit = Roll(WildcardChance(r, misses));
            Data.WildcardMisses[r] = hit ? 0 : misses + 1;
            return hit;
        }

        /// <summary>Turns some of a pack's cards into wildcards: at most one common, one uncommon, and one in the
        /// rare slot (rare or mythic). A common or uncommon turned is, when there is one, a card the player
        /// already has, so a new card is not lost to it.</summary>
        static void PackWildcards(JArray cards)
        {
            var list = cards.OfType<JObject>().ToList();
            int rareSlot = list.FindIndex(c => { var r = RarityLetter(c.Value<string>("rarity")); return r == "R" || r == "M"; });
            if (rareSlot >= 0)
            {
                if (RollFor("R")) list[rareSlot]["wildcard"] = "R";
                else if (RollFor("M")) list[rareSlot]["wildcard"] = "M";
            }
            foreach (var r in new[] { "U", "C" })
            {
                var slot = list.Where(c => RarityLetter(c.Value<string>("rarity")) == r && c["wildcard"] == null).ToList();
                if (slot.Count == 0 || !RollFor(r)) continue;
                var pick = slot.FirstOrDefault(c => CopiesOf(c.Value<string>("name")) > 0) ?? slot[slot.Count - 1];
                pick["wildcard"] = r;
            }
        }

        /// <summary>One pack's step on both Wildcard Tracks.</summary>
        static void WildcardTrack()
        {
            var d = Data;
            int every = Math.Max(1, WildNum("trackEvery", 6));
            d.TrackUncommon++;
            if (d.TrackUncommon >= every)
            {
                d.TrackUncommon = 0;
                AddWildcards("U", 1);
                Say("Wildcard Track: an uncommon wildcard!", RarityColor("U"));
            }
            d.TrackRare++;
            if (d.TrackRare >= every)
            {
                d.TrackRare = 0;
                if (d.TrackRares >= WildNum("trackRaresPerMythic", 4))
                {
                    d.TrackRares = 0;
                    AddWildcards("M", 1);
                    Say("Wildcard Track: a mythic wildcard!", RarityColor("M"));
                }
                else
                {
                    d.TrackRares++;
                    AddWildcards("R", 1);
                    Say("Wildcard Track: a rare wildcard!", RarityColor("R"));
                }
            }
        }

        /// <summary>Packs still to open for the track's next wildcard, and which rarity that is.</summary>
        public static int TrackLeft(bool rare) { return Math.Max(1, WildNum("trackEvery", 6) - (rare ? Data.TrackRare : Data.TrackUncommon)); }
        public static string NextTrackRare { get { return Data.TrackRares >= WildNum("trackRaresPerMythic", 4) ? "M" : "R"; } }
        public static int TrackEvery { get { return Math.Max(1, WildNum("trackEvery", 6)); } }

        // ------------------------------------------------------------------ the Vault and extra copies

        public static int VaultSize { get { return Math.Max(1, WildNum("vaultSize", 1000)); } }

        /// <summary>A card beyond the fourth copy: commons and uncommons fill the Vault, rares and mythics become coins.</summary>
        static void Extra(string rarity, int copiesBefore)
        {
            if (copiesBefore < CraftLimit) return;
            var d = Data;
            if (rarity == "C" || rarity == "U")
            {
                d.Vault += WildNum("vaultPoints", rarity, rarity == "U" ? 3 : 1);
                while (d.Vault >= VaultSize)
                {
                    d.Vault -= VaultSize;
                    Bump("vaultsOpened", 1);
                    var reward = WildConfig["vaultReward"] as JArray ?? new JArray(
                        new JObject { ["kind"] = "wildcard", ["rarity"] = "M", ["n"] = 1 },
                        new JObject { ["kind"] = "wildcard", ["rarity"] = "R", ["n"] = 2 },
                        new JObject { ["kind"] = "wildcard", ["rarity"] = "U", ["n"] = 3 });
                    AddMessage("The Vault opened", "Extra copies of commons and uncommons filled your Vault. Here are the wildcards it held.", reward);
                    Say("The Vault is full: claim its wildcards in your inbox.", RarityColor("M"));
                }
            }
            else if (rarity == "R" || rarity == "M")
            {
                int coins = WildNum("extraCopyCoins", rarity, rarity == "M" ? 40 : 20);
                d.Coins += coins;
                Bump("extraCopyCoins", coins);
            }
        }

        // ------------------------------------------------------------------ the gift that came with crafting

        /// <summary>Once per profile: a message with a few wildcards to try crafting with (the catalog's
        /// "wildcards.gift"; none when it is empty).</summary>
        static void GiveCraftingGift()
        {
            var d = Data;
            if (d.CraftingGift) return;
            d.CraftingGift = true;
            var gift = WildConfig["gift"] as JObject;
            var rewards = gift != null ? gift["rewards"] as JArray : null;
            if (rewards != null && rewards.Count > 0)
                AddMessage(gift.Value<string>("title") ?? "Crafting", gift.Value<string>("body") ?? "", rewards);
            Save();
        }
    }
}
