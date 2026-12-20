// Battle for the Planes - the game's progression data, read from Resources/Meta/catalog.json: coin and XP
// amounts, quests, the 80-level Mastery track, sleeves, titles, Store offers, achievements and the Home
// page's features and events. Change the numbers or add items there; the code reads whatever is listed.
//
// A reward anywhere in the catalog is one object: {"kind":"coins","n":500}, {"kind":"xp","n":250},
// {"kind":"pack","n":1} (a pack of the newest set, or "set":"MOM"), {"kind":"sleeve","id":"ember"},
// {"kind":"avatar","id":"9"} (a Forge portrait number), {"kind":"title","id":"duelist"} or
// {"kind":"border","id":"moonleaf"} (an avatar border, Borders.cs) or {"kind":"wildcard","rarity":"R","n":1}
// (wildcards to craft cards with, ProfileCrafting.cs).
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Planes
{
    public static class Catalog
    {
        static JObject data;

        public static JObject Data
        {
            get
            {
                if (data != null) return data;
                var asset = Resources.Load<TextAsset>("Meta/catalog");
                try { data = asset != null ? JObject.Parse(asset.text) : new JObject(); }
                catch (System.Exception e)
                {
                    Debug.LogWarning("Meta/catalog.json could not be read: " + e.Message);
                    data = new JObject();
                }
                return data;
            }
        }

        static JObject Economy { get { return Data["economy"] as JObject ?? new JObject(); } }
        public static int Eco(string key, int fallback) { return Economy.Value<int?>(key) ?? fallback; }
        public static float EcoF(string key, float fallback) { return Economy.Value<float?>(key) ?? fallback; }
        public static JArray EcoRewards(string key) { return Economy[key] as JArray ?? new JArray(); }

        public static int XpPerLevel { get { return Mathf.Max(1, Eco("xpPerLevel", 1000)); } }
        public static int MaxLevel { get { return Mathf.Max(1, Eco("maxLevel", 80)); } }

        public static IEnumerable<JObject> List(string path)
        {
            var t = Data.SelectToken(path) as JArray;
            return t == null ? Enumerable.Empty<JObject>() : t.OfType<JObject>();
        }

        static JObject ById(string path, string id) { return List(path).FirstOrDefault(o => o.Value<string>("id") == id); }

        public static IEnumerable<JObject> Sleeves { get { return List("sleeves"); } }
        public static IEnumerable<JObject> Titles { get { return List("titles"); } }
        public static IEnumerable<JObject> Quests { get { return List("quests"); } }
        public static JObject Sleeve(string id) { return ById("sleeves", id); }
        public static JObject Title(string id) { return ById("titles", id); }
        public static JObject Quest(string id) { return ById("quests", id); }

        public static string SleeveName(string id) { var s = Sleeve(id); return s != null ? s.Value<string>("name") : id; }
        public static string TitleName(string id) { var t = Title(id); return t != null ? t.Value<string>("name") : id; }
        public static Color SleeveTint(string id) { var s = Sleeve(id); return ArtSlots.Hex(s != null ? s.Value<string>("tint") : null, Color.white); }

        /// <summary>The rewards for reaching a Mastery level (empty for levels with none), with any avatar border
        /// whose unlock is that Mastery level (listed under "borders", so its level is changed in one place).</summary>
        public static JArray MasteryRewards(int level)
        {
            var l = List("mastery.levels").FirstOrDefault(o => o.Value<int>("level") == level);
            var items = l != null ? new JArray(((JArray)l["items"]).Select(t => t.DeepClone())) : new JArray();
            foreach (var b in Borders.All)
                if (b.Value<string>("unlock") == "mastery" && (b.Value<int?>("amount") ?? 0) == level)
                    items.Add(new JObject { ["kind"] = "border", ["id"] = b.Value<string>("id") });
            return items;
        }

        public static string MasteryName { get { return Data.SelectToken("mastery.name")?.ToString() ?? "Mastery"; } }

        /// <summary>The Mastery level that grants a cosmetic, or 0.</summary>
        public static int MasteryLevelFor(string kind, string id)
        {
            foreach (var l in List("mastery.levels"))
                foreach (var r in ((JArray)l["items"]).OfType<JObject>())
                    if (r.Value<string>("kind") == kind && r.Value<string>("id") == id) return l.Value<int>("level");
            return 0;
        }

        /// <summary>Where a cosmetic comes from, for the lock text on pickers.</summary>
        public static string HowToUnlock(string kind, string id)
        {
            if (kind == "border") return Borders.HowToUnlock(id);
            int lv = MasteryLevelFor(kind, id);
            if (lv > 0) return "Mastery level " + lv;
            if (kind == "avatar") return Eco("avatarPrice", 1000).ToString("N0") + " coins in the Store";
            var item = kind == "sleeve" ? Sleeve(id) : kind == "title" ? Title(id) : null;
            string unlock = item != null ? item.Value<string>("unlock") : null;
            if (unlock == "store") return (item.Value<int?>("price") ?? 0).ToString("N0") + " coins in the Store";
            if (unlock == "achievement") return "An achievement reward";
            if (unlock == "bundle") return "A Store bundle";
            if (unlock == "event") return "An event reward";
            return "Earned in game";
        }

        // ------------------------------------------------------------------ rewards

        public static string Describe(JObject r)
        {
            if (r == null) return "";
            int n = r.Value<int?>("n") ?? 1;
            switch (r.Value<string>("kind"))
            {
                case "coins": return n.ToString("N0") + " coins";
                case "xp": return n.ToString("N0") + " Mastery XP";
                case "pack":
                    string set = r.Value<string>("set");
                    return n + (n == 1 ? " pack" : " packs") + (string.IsNullOrEmpty(set) ? "" : " (" + PackProducts.Label(set, set) + ")");
                case "sleeve": return "Sleeve: " + SleeveName(r.Value<string>("id"));
                case "title": return "Title: " + TitleName(r.Value<string>("id"));
                case "avatar": return "Avatar: portrait " + ((r.Value<int?>("id") ?? 0) + 1);
                case "border": return "Border: " + Borders.Name(r.Value<string>("id"));
                case "wildcard":
                    return n + " " + Profile.RarityName(Profile.CraftRarity(r.Value<string>("rarity"))).ToLowerInvariant() + (n == 1 ? " wildcard" : " wildcards");
                case "style": return n + (n == 1 ? " card style" : " card styles");
                default: return r.Value<string>("kind");
            }
        }

        public static string Describe(JArray rs)
        {
            return rs == null ? "" : string.Join("  +  ", rs.OfType<JObject>().Select(Describe));
        }

        /// <summary>The art slot key for a reward's icon.</summary>
        public static string IconKey(JObject r)
        {
            switch (r != null ? r.Value<string>("kind") : null)
            {
                case "coins": return "coin";
                case "xp": return "xp";
                case "pack": return "pack";
                case "sleeve": return "sleeve";
                case "title": return "title";
                case "avatar": return "avatar";
                case "border": return "border";
                case "wildcard":
                    {
                        // the rarity's own icon once it has art (icon/wildcard/rare), else the tinted stand-in
                        string k = "wildcard/" + Profile.RarityName(Profile.CraftRarity(r.Value<string>("rarity"))).ToLowerInvariant();
                        return ArtSlots.Own("icon/" + k) ? k : "wildcard";
                    }
                case "style": return "style";
                default: return "gift";
            }
        }
    }
}

namespace Planes
{
    /// <summary>The achievements in the catalog: categories hold groups, a group holds goals and a milestone
    /// track (rewards for completing so many of its goals). A goal is done when its stat reaches its number.</summary>
    public static class Achievements
    {
        public static IEnumerable<JObject> Categories { get { return Catalog.List("achievements.categories"); } }

        public static IEnumerable<JObject> Groups(JObject category = null)
        {
            var cats = category != null ? new[] { category } : Categories;
            foreach (var c in cats)
                foreach (var g in (c["groups"] as JArray ?? new JArray()).OfType<JObject>()) yield return g;
        }

        public static IEnumerable<JObject> Goals(JObject group) { return (group["goals"] as JArray ?? new JArray()).OfType<JObject>(); }
        public static IEnumerable<JObject> Track(JObject group) { return (group["track"] as JArray ?? new JArray()).OfType<JObject>(); }

        public static int Progress(JObject goal) { return Mathf.Min(goal.Value<int?>("goal") ?? 1, Profile.Stat(goal.Value<string>("stat"))); }
        public static bool Done(JObject goal) { return Profile.Data.Achieved.Contains(goal.Value<string>("id")); }
        public static int Completed(JObject group) { return Goals(group).Count(Done); }

        /// <summary>Unfinished goals closest to done (the Recommended list).</summary>
        public static List<JObject> Recommended(int count)
        {
            return Groups().SelectMany(Goals).Where(g => !Done(g))
                .OrderByDescending(g => (float)Progress(g) / Mathf.Max(1, g.Value<int?>("goal") ?? 1))
                .ThenBy(g => g.Value<int?>("goal") ?? 1).Take(count).ToList();
        }
    }
}
