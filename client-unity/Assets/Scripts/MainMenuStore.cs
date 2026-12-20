// Battle for the Planes - the Store: everything costs coins earned by playing, and nothing costs real money.
// Categories along the bottom: Featured, Packs (choose a set, then 1, 3, 6 or 10 packs of each of its products,
// such as Aetherdrift's Play and Collector Boosters; see PackProducts), Bundles, Cosmetics
// (sleeves, titles, avatar borders, avatars) and Daily Deals (three cosmetics at a discount, new each day). Ready-made decks
// are not sold: they belong to the AI opponents, and the player builds from the cards they earn. Offers sit in a strip that pages left and right and
// remembers where it was when a details window closes. Prices and bundles come from Catalog (store.*).
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Planes
{
    public partial class MainMenu
    {
        string storeCategory = "featured";
        string storeSet;
        readonly Dictionary<string, int> storeOffsets = new Dictionary<string, int>();

        const float OfferW = 300, OfferH = 600, OfferGap = 24;
        const int OffersPerPage = 5;

        class Offer
        {
            public string Id, Title, Text, Badge;
            public int Price, FullPrice;
            public JArray Items = new JArray();
            public Action<Transform> Art;      // draws the picture into the tile's Art layer
            public bool Owned;
            public bool Deal;
        }

        void BuildStore()
        {
            RequestPackSets();
            var cats = Catalog.List("store.categories").ToList();
            var bar = UIKit.Rect("Categories", content);
            bar.Place(0, -440, 1500, 60);
            for (int i = 0; i < cats.Count; i++)
            {
                string id = cats[i].Value<string>("id");
                var b = MetaUI.TextTab("Cat" + id, bar, cats[i].Value<string>("name"), () => { storeCategory = id; ShowPage(Page.Store); }, id == storeCategory, 22);
                b.GetComponent<RectTransform>().Place(-(cats.Count - 1) * 115 + i * 230, 0, 220, 52);
            }
            MenuKit.Heading(content, cats.FirstOrDefault(c => c.Value<string>("id") == storeCategory)?.Value<string>("name") ?? "Store", -900, 430, 800, 40);
            var note = UIKit.Label("FreeNote", content, "Everything here is bought with coins you earn by playing.", 19, Theme.TextDim, TextAnchor.MiddleRight, FontStyle.Italic);
            note.rectTransform.Place(560, 430, 760, 30);

            if (storeCategory == "packs") BuildSetPicker();
            if (storeCategory == "deals")
            {
                var reset = UIKit.Label("DealsReset", content, "New deals every day  ·  " + HoursToMidnight() + " left", 19, Theme.Aether, TextAnchor.MiddleLeft);
                reset.rectTransform.Place(-560, 384, 700, 28);
            }
            var offers = StoreOffers(storeCategory);
            BuildStrip(offers);
        }

        static string HoursToMidnight()
        {
            var now = Profile.Now();
            var left = now.Date.AddDays(1) - now;
            return left.Hours + "h " + left.Minutes + "m";
        }

        void BuildSetPicker()
        {
            if (packSets == null) return;
            var sets = packSets.OfType<JObject>().Take(14).ToList();
            if (sets.Count == 0) return;
            if (storeSet == null || !sets.Any(s => s.Value<string>("code") == storeSet)) storeSet = sets[0].Value<string>("code");
            for (int i = 0; i < sets.Count; i++)
            {
                string code = sets[i].Value<string>("code");
                bool on = code == storeSet;
                var b = MenuKit.Btn("StoreSet" + code, content, code, () => { storeSet = code; storeOffsets["packs"] = 0; ShowPage(Page.Store); }, 18,
                    on ? (Color)MenuKit.TealBright : (Color)new Color32(30, 34, 70, 230));
                MenuKit.Flat(b);
                b.GetComponent<RectTransform>().Place(-(sets.Count - 1) * 55 + i * 110, 372, 100, 42);
                var name = sets[i].Value<string>("name");
                tip.Attach(b, () => name, () => sets.First(s => s.Value<string>("code") == code).Value<string>("year") + "  ·  " + PackProducts.CountOfSet(code) + " unopened");
            }
        }

        List<Offer> StoreOffers(string cat)
        {
            var list = new List<Offer>();
            switch (cat)
            {
                case "packs": list.AddRange(PackOffers(storeSet)); break;
                case "bundles": list.AddRange(Bundles(false)); break;
                case "cosmetics": list.AddRange(BorderOffers()); list.AddRange(SleeveOffers()); list.AddRange(TitleOffers()); list.AddRange(AvatarOffers(40)); break;
                case "deals": list.AddRange(DailyDeals()); break;
                default:
                    list.AddRange(DailyDeals().Take(1));
                    list.AddRange(Bundles(true));
                    string newest = Profile.NewestSet;
                    if (newest != null) list.AddRange(PackOffers(newest).Skip(1).Take(1));
                    list.AddRange(SleeveOffers().Where(o => !o.Owned).Take(2));
                    break;
            }
            return list;
        }

        /// <summary>The pack offers of a set: 1, 3, 6 and 10 packs of each of its products (PackProducts), each
        /// product with its own wrapper and full name. Collector Boosters have their own prices
        /// (store.collectorPackQuantities); every other pack costs store.packQuantities.</summary>
        IEnumerable<Offer> PackOffers(string set)
        {
            if (string.IsNullOrEmpty(set)) yield break;
            foreach (string product in PackProducts.Of(set))
            {
            var prices = PackPrices(product);
            var one = prices.FirstOrDefault(x => x.Value<int>("n") == 1);
            int single = one != null ? one.Value<int>("price") : 1000;
            foreach (var q in prices)
            {
                int n = q.Value<int>("n");
                string s = product;
                yield return new Offer
                {
                    Id = "packs-" + product + "-" + n, Title = n + (n == 1 ? " pack" : " packs"), Text = PackName(product),
                    Price = q.Value<int>("price"), FullPrice = n * single,
                    Items = new JArray(new JObject { ["kind"] = "pack", ["n"] = n, ["set"] = product }),
                    Art = t =>
                    {
                        for (int i = Mathf.Min(n, 3) - 1; i >= 0; i--)
                        {
                            var p = PackArt(t, "Pack" + i, s, 170, 294);
                            p.Root.anchoredPosition = new Vector2((i - (Mathf.Min(n, 3) - 1) / 2f) * 46, 40 + i * 8);
                            p.Root.localEulerAngles = new Vector3(0, 0, (i - (Mathf.Min(n, 3) - 1) / 2f) * -7f);
                        }
                    },
                };
            }
            }
        }

        /// <summary>A product's quantities and prices: its own list for a Collector Booster, when the catalog has one.</summary>
        static List<JObject> PackPrices(string product)
        {
            var own = PackProducts.IsCollector(product) ? Catalog.List("store.collectorPackQuantities").ToList() : null;
            return own != null && own.Count > 0 ? own : Catalog.List("store.packQuantities").ToList();
        }

        IEnumerable<Offer> Bundles(bool featuredOnly)
        {
            foreach (var b in Catalog.List("store.bundles"))
            {
                if (featuredOnly && b.Value<bool?>("featured") != true) continue;
                string id = b.Value<string>("id");
                var items = (JArray)b["items"];
                bool owned = items.OfType<JObject>().All(r => r.Value<string>("kind") == "sleeve" ? Profile.OwnsSleeve(r.Value<string>("id"))
                    : r.Value<string>("kind") == "title" ? Profile.OwnsTitle(r.Value<string>("id")) : false);
                yield return new Offer
                {
                    Id = "bundle-" + id, Title = b.Value<string>("name"), Text = b.Value<string>("text"), Price = b.Value<int>("price"),
                    Items = items, Badge = "BUNDLE", Owned = owned,
                    Art = t => { var a = new ArtSlot("Art", t, "store/bundle/" + id, ArtSlots.TintFor(id, 0.45f, 0.45f), "store/bundle/" + id); a.Root.Place(0, 40, 280, 300); },
                };
            }
        }

        IEnumerable<Offer> SleeveOffers()
        {
            foreach (var s in Catalog.Sleeves.Where(x => x.Value<string>("unlock") == "store"))
            {
                string id = s.Value<string>("id");
                yield return new Offer
                {
                    Id = "sleeve-" + id, Title = s.Value<string>("name"), Text = "Card sleeve", Price = s.Value<int?>("price") ?? 500,
                    Items = new JArray(new JObject { ["kind"] = "sleeve", ["id"] = id }), Owned = Profile.OwnsSleeve(id),
                    Art = t => ArtSlots.Sleeve("Sleeve", t, id).rectTransform.Place(0, 40, 200, 280),
                };
            }
        }

        IEnumerable<Offer> TitleOffers()
        {
            foreach (var s in Catalog.Titles.Where(x => x.Value<string>("unlock") == "store"))
            {
                string id = s.Value<string>("id"), name = s.Value<string>("name");
                yield return new Offer
                {
                    Id = "title-" + id, Title = name, Text = "Title, shown under your name", Price = s.Value<int?>("price") ?? 300,
                    Items = new JArray(new JObject { ["kind"] = "title", ["id"] = id }), Owned = Profile.OwnsTitle(id),
                    Art = t =>
                    {
                        var plaque = new ArtSlot("Plaque", t, "profile/title_plaque", new Color32(46, 40, 30, 255), "");
                        plaque.Root.Place(0, 40, 270, 80);
                        var tt = UIKit.Title("Name", plaque.TextLayer, name, 20, Theme.Brass);
                        tt.rectTransform.Fill(6);
                    },
                };
            }
        }

        /// <summary>The avatar borders sold for coins (catalog "borders" with unlock "store"), each shown on your
        /// own portrait. Earned ones (wins, Mastery) are not sold. Not in Daily Deals: their prices are a proposal.</summary>
        IEnumerable<Offer> BorderOffers()
        {
            foreach (var b in Borders.All.Where(x => x.Value<string>("unlock") == "store"))
            {
                string id = b.Value<string>("id");
                yield return new Offer
                {
                    Id = "border-" + id, Title = b.Value<string>("name"), Text = Borders.Tier(id) + " avatar border", Price = Borders.Price(id),
                    Items = new JArray(new JObject { ["kind"] = "border", ["id"] = id }), Owned = Profile.OwnsBorder(id),
                    Art = t =>
                    {
                        var p = new AiPortrait(t, 200, "Portrait");
                        p.Root.anchoredPosition = new Vector2(0, 50);
                        p.Show(Profile.Data.Avatar, null);
                        p.Frame(id);
                    },
                };
            }
        }

        IEnumerable<Offer> AvatarOffers(int max)
        {
            int price = Catalog.Eco("avatarPrice", 1000), shown = 0;
            for (int i = 0; i < AiSetup.AvatarCount && shown < max; i++)
            {
                if (Catalog.MasteryLevelFor("avatar", i.ToString()) > 0 || Profile.OwnsAvatar(i)) continue;
                int a = i;
                shown++;
                yield return new Offer
                {
                    Id = "avatar-" + i, Title = "Portrait " + (i + 1), Text = "Avatar", Price = price,
                    Items = new JArray(new JObject { ["kind"] = "avatar", ["id"] = i.ToString() }),
                    Art = t => { var p = new AiPortrait(t, 220, "Portrait"); p.Root.anchoredPosition = new Vector2(0, 40); p.Show(a, null); p.Frame(Profile.EquippedBorder); },
                };
            }
        }

        /// <summary>Three cosmetics you don't own, picked by the date, at the catalog's discount.</summary>
        List<Offer> DailyDeals()
        {
            var d = Profile.Data;
            if (d.DealDay != Profile.Today) { d.DealDay = Profile.Today; d.DealsBought.Clear(); Profile.Save(); }
            var pool = SleeveOffers().Concat(TitleOffers()).Concat(AvatarOffers(12)).Where(o => !o.Owned).ToList();
            var rng = new System.Random(Profile.Today.GetHashCode());
            float off = Catalog.EcoF("dailyDealDiscount", 0.25f);
            var picks = new List<Offer>();
            while (picks.Count < 3 && pool.Count > 0)
            {
                var o = pool[rng.Next(pool.Count)];
                pool.Remove(o);
                o.FullPrice = o.Price;
                o.Price = Mathf.RoundToInt(o.Price * (1 - off) / 10f) * 10;
                o.Badge = "-" + Mathf.RoundToInt(off * 100) + "%";
                o.Deal = true;
                o.Owned = d.DealsBought.Contains(o.Id);
                o.Id = "deal-" + o.Id;
                picks.Add(o);
            }
            return picks;
        }

        // ------------------------------------------------------------------ the strip

        void BuildStrip(List<Offer> offers)
        {
            var view = UIKit.Rect("Offers", content);
            view.Place(0, -20, 1660, OfferH + 40);
            view.gameObject.AddComponent<RectMask2D>();
            var row = UIKit.Rect("Row", view);
            row.Place(0, 0, 10, OfferH);
            if (offers.Count == 0)
            {
                var none = UIKit.Label("Empty", content, storeCategory == "deals" ? "You own everything on sale today." : "Nothing here yet.", 24, Theme.TextDim);
                none.rectTransform.Place(0, 0, 900, 40);
                return;
            }
            int offset;
            storeOffsets.TryGetValue(storeCategory, out offset);
            int maxOffset = Mathf.Max(0, offers.Count - OffersPerPage);
            offset = Mathf.Clamp(offset, 0, maxOffset);
            storeOffsets[storeCategory] = offset;
            float step = OfferW + OfferGap;
            float first = -(Mathf.Min(OffersPerPage, offers.Count) - 1) * step / 2f;
            for (int i = 0; i < offers.Count; i++)
            {
                var tile = OfferTile(row, offers[i]);
                tile.anchoredPosition = new Vector2(first + i * step, 0);
            }
            var tween = row.gameObject.AddComponent<Tween>();
            tween.Speed = 12f;
            tween.Apply = v => row.anchoredPosition = new Vector2(-v * step, 0);
            tween.Snap(offset);
            string cat = storeCategory;
            Action<int> go = d =>
            {
                int o = Mathf.Clamp(storeOffsets[cat] + d, 0, maxOffset);
                storeOffsets[cat] = o;
                tween.To(o);
                if (tip != null) tip.Hide();
            };
            if (offers.Count > OffersPerPage)
            {
                var prev = MenuKit.IconBtn("StorePrev", content, "back", () => go(-OffersPerPage), 52);
                prev.GetComponent<RectTransform>().Place(-880, -20, 52, 52);
                var next = MenuKit.IconBtn("StoreNext", content, "next", () => go(OffersPerPage), 52);
                next.GetComponent<RectTransform>().Place(880, -20, 52, 52);
                var count = UIKit.Label("OfferCount", content, offers.Count + " offers", 17, Theme.TextDim);
                count.rectTransform.Place(0, -362, 300, 24);
            }
        }

        RectTransform OfferTile(Transform row, Offer o)
        {
            var root = UIKit.Rect("Offer" + o.Id, row);
            root.sizeDelta = new Vector2(OfferW, OfferH);
            var bg = new ArtSlot("Frame", root, "store/tile", o.Deal ? new Color32(70, 40, 20, 235) : (Color)MenuKit.Card, "");
            bg.Root.Fill();
            var art = UIKit.Rect("Art", root).Fill();
            if (o.Art != null) o.Art(art);
            var fx = UIKit.Rect("Fx", root).Fill();
            MenuKit.Frame(fx);
            var text = UIKit.Rect("Text", root).Fill();
            if (!string.IsNullOrEmpty(o.Badge))
                MenuKit.Badge(text, o.Badge, o.Deal ? Theme.Ember : Theme.Brass, new Color32(20, 16, 10, 255), -84, 272, 110);
            var title = UIKit.Title("Title", text, o.Title, 22, Theme.Text);
            title.rectTransform.Place(0, -172, OfferW - 24, 56);
            MenuKit.Shadowed(title, 1f);
            var sub = UIKit.Label("Sub", text, o.Text, 16, Theme.TextDim);
            sub.rectTransform.Place(0, -218, OfferW - 24, 40);
            var buttons = UIKit.Rect("Buttons", root).Fill();
            if (o.Owned)
            {
                var owned = UIKit.Label("Owned", buttons, "OWNED", 20, Theme.Aether, TextAnchor.MiddleCenter, FontStyle.Bold);
                owned.rectTransform.Place(0, -266, 240, 52);
            }
            else
            {
                var buy = MenuKit.Btn("Buy", buttons, o.Price.ToString("N0"), () => Buy(o), 22, null, true);
                buy.GetComponent<RectTransform>().Place(0, -266, 240, 52);
                var ic = ArtSlots.Icon("Coin", buy.transform, "coin", MetaUI.Gold, 26);
                ic.anchorMin = ic.anchorMax = new Vector2(0, 0.5f);
                ic.anchoredPosition = new Vector2(34, 0);
                if (o.FullPrice > o.Price)
                {
                    var was = UIKit.Label("Was", text, "was " + o.FullPrice.ToString("N0"), 15, Theme.TextDim, TextAnchor.MiddleCenter, FontStyle.Italic);
                    was.rectTransform.Place(0, -236, 240, 20);
                }
            }
            var hit = bg.Clickable(() => { });
            tip.Attach(hit, () => o.Title, () => Catalog.Describe(o.Items), null, () => o.Owned ? "You own this." : null, Tooltip.Side.Above, 320);
            var pop = root.gameObject.AddComponent<HoverPop>();
            pop.Scale = 1.02f;
            return root;
        }

        void Buy(Offer o)
        {
            if (Profile.Coins < o.Price)
            {
                toast("Not enough coins yet: " + o.Price.ToString("N0") + " needed, you have " + Profile.Coins.ToString("N0") + ". Wins and quests give more.", Theme.Ember);
                return;
            }
            Dialog("Buy " + o.Title + " for " + o.Price.ToString("N0") + " coins?\n<size=18><color=#A0A2C0>" + Catalog.Describe(o.Items) + "</color></size>", "Buy", () =>
            {
                if (!Profile.TrySpend(o.Price)) return;
                if (o.Deal) Profile.Data.DealsBought.Add(o.Id);
                Profile.Record("purchases", 1);
                var got = Profile.Grant(o.Items);
                toast("Bought: " + string.Join(", ", got), Theme.Brass);
                ShowPage(Page.Store);
            }, false);
        }

        static RectTransform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t as RectTransform;
            foreach (Transform c in t)
            {
                var f = FindDeep(c, name);
                if (f != null) return f;
            }
            return null;
        }
    }
}
