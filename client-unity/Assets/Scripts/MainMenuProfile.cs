// Battle for the Planes - the Profile page, with three views along the bottom:
//   Overview        your name and title, the season rank (Constructed, Commander and Four-Player tiles, MainMenuRanked.cs),
//                   Progression (Mastery and Set Collection), your record, and your portrait
//   Customization   avatar, avatar border, sleeve and title, each opening a picker; locked items say how to earn them
//   Set Collection  every set with packs, how much of it you own, by rarity
// Pickers keep a draft (the item you clicked) apart from what is equipped: nothing changes until "Use this".
// The border picker shows each border on your portrait, and can try it on any other portrait you own.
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
        int profileView;            // 0 overview, 1 customization, 2 set collection
        string picker;              // "avatar", "border", "sleeve", "title" while a picker is open
        string pickDraft;
        int tryOnAvatar = int.MinValue;   // the portrait the border picker shows (MinValue: your own)
        string collectionSet;
        JArray packSets;            // from the engine: sets that make packs, newest first
        readonly Dictionary<string, JObject> setInfos = new Dictionary<string, JObject>();

        void BuildProfile()
        {
            string[] views = { "Overview", "Customization", "Set Collection" };
            for (int i = 0; i < views.Length; i++)
            {
                int k = i;
                var t = MetaUI.TextTab("View" + views[i].Replace(" ", ""), content, views[i], () => { profileView = k; picker = null; ShowPage(Page.Profile); }, i == profileView, 22);
                t.GetComponent<RectTransform>().Place(-230 + i * 230, -462, 220, 52);
            }
            if (profileView == 1 && picker != null) BuildPicker();
            else if (profileView == 1) BuildCustomization();
            else if (profileView == 2) BuildSetCollection();
            else BuildOverview();
        }

        // ------------------------------------------------------------------ overview

        void BuildOverview()
        {
            var d = Profile.Data;
            var name = UIKit.Title("PlayerName", content, d.Name, 46, Theme.Text, TextAnchor.MiddleLeft);
            name.rectTransform.Place(-480, 412, 900, 60);
            MenuKit.Shadowed(name, 0.9f);
            var rename = MenuKit.IconBtn("Rename", content, "pencil", RenameDialog, 40);
            rename.GetComponent<RectTransform>().Place(-56, 412, 40, 40);
            var title = UIKit.Label("PlayerTitle", content, d.Title == "none" ? "No title" : Catalog.TitleName(d.Title), 24, Theme.Brass, TextAnchor.MiddleLeft, FontStyle.Italic);
            title.rectTransform.Place(-480, 364, 900, 32);
            MenuKit.Shadowed(title);

            // the season's ranks, as on Arena's profile: "<season> - Season Rank", then a tile for each ladder
            var season = UIKit.Label("SeasonRank", content, Ranked.SeasonName + " - Season Rank", 24, Theme.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            season.rectTransform.Place(-480, 318, 900, 32);
            MenuKit.Shadowed(season, 0.9f);
            var ends = UIKit.Label("SeasonEnds", content, "(Season ends in " + Ranked.DaysLeft + (Ranked.DaysLeft == 1 ? " day)" : " days)"), 20, RankArt.UnrankedOrange, TextAnchor.MiddleLeft);
            ends.rectTransform.Place(-480, 290, 900, 28);
            MenuKit.Shadowed(ends, 0.9f);
            // three ladders side by side across the left column (where two 210 tiles stood)
            RankTile(content, Ranked.Constructed, -846, 110, 142);
            RankTile(content, Ranked.Commander, -695, 110, 142);
            RankTile(content, Ranked.FourPlayer, -544, 110, 142);

            // Progression: Mastery and Set Collection
            var prog = UIKit.Label("Progression", content, "Progression", 24, Theme.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            prog.rectTransform.Place(-480, -52, 900, 32);
            MenuKit.Shadowed(prog, 0.9f);
            var progLine = UIKit.Panel("ProgressionRule", content, new Color(1, 1, 1, 0.18f));
            progLine.raycastTarget = false;
            progLine.rectTransform.Place(-695, -72, 450, 2);

            var mTile = RankArt.Tile("MasteryTile", content, 210);
            mTile.Root.anchoredPosition = new Vector2(-812, -190);
            var crest = new ArtSlot("Crest", mTile.Fx, "profile/crest", new Color32(40, 46, 92, 255), "");
            crest.Root.Place(0, 6, 160, 160);
            var lv = UIKit.Title("Level", crest.TextLayer, Profile.Level.ToString(), 56, Theme.Brass);
            lv.rectTransform.Fill();
            MenuKit.Shadowed(lv, 1f);
            var xp = MetaUI.Progress(mTile.TextLayer, "Xp", Profile.XpIntoLevel, Profile.XpForLevel, Theme.Aether, false, 10);
            xp.Place(0, -88, 160, 10);
            mTile.Clickable(() => ShowPage(Page.Mastery)).name = "ViewMastery";
            mTile.Root.gameObject.AddComponent<HoverPop>().Scale = 1.04f;
            var mName = UIKit.Label("MasteryName", content, Catalog.MasteryName, 22, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            mName.rectTransform.Place(-812, -317, 270, 30);
            MenuKit.Shadowed(mName, 0.9f);
            var mLine = UIKit.Label("LevelLine", content, "Level " + Profile.Level + " of " + Catalog.MaxLevel, 18, Theme.TextDim);
            mLine.rectTransform.Place(-812, -343, 270, 26);

            var cTile = RankArt.Tile("CollectionTile", content, 210);
            cTile.Root.anchoredPosition = new Vector2(-578, -190);
            var ring = new ArtSlot("Ring", cTile.Fx, "profile/collection", new Color32(30, 70, 86, 255), "");
            ring.Root.Place(0, 6, 160, 160);
            var cards = UIKit.Title("Cards", ring.TextLayer, Profile.UniqueCards.ToString("N0"), 40, Theme.Aether);
            cards.rectTransform.Fill();
            MenuKit.Shadowed(cards, 1f);
            cTile.Clickable(() => { profileView = 2; ShowPage(Page.Profile); }).name = "OpenCollection";
            cTile.Root.gameObject.AddComponent<HoverPop>().Scale = 1.04f;
            var cName = UIKit.Label("CollectionName", content, "Set Collection", 22, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            cName.rectTransform.Place(-578, -317, 270, 30);
            MenuKit.Shadowed(cName, 0.9f);
            var cLine = UIKit.Label("CollectionLine", content, "cards collected", 18, Theme.TextDim);
            cLine.rectTransform.Place(-578, -343, 270, 26);

            // numbers
            var s = MenuKit.Window("StatsPanel", content);
            s.Place(-190, -40, 380, 600);
            Caption(s, "YOUR RECORD", -170, 274, 340);
            int games = Profile.Stat("games"), wins = Profile.Stat("wins");
            int total = Achievements.Groups().SelectMany(Achievements.Goals).Count();
            var stats = new[]
            {
                new[] { games.ToString("N0"), "games" }, new[] { wins.ToString("N0"), "wins" },
                new[] { games == 0 ? "-" : Mathf.RoundToInt(100f * wins / games) + "%", "win rate" }, new[] { Profile.Stat("rankedGames").ToString("N0"), "ranked games" },
                new[] { Profile.Stat("questsDone").ToString("N0"), "quests done" }, new[] { Profile.Stat("packsOpened").ToString("N0"), "packs opened" },
                new[] { d.Achieved.Count + " / " + total, "achievements" }, new[] { (d.Sleeves.Count + d.Titles.Count + d.Avatars.Count + Borders.All.Count(b => Profile.OwnsBorder(b.Value<string>("id")))).ToString(), "cosmetics" },
            };
            for (int i = 0; i < stats.Length; i++)
            {
                float x = -88 + (i % 2) * 176, y = 186 - (i / 2) * 128;
                var v = UIKit.Title("Value", s, stats[i][0], 36, i % 2 == 0 ? Theme.Aether : Theme.Brass);
                v.rectTransform.Place(x, y, 170, 50);
                var lbl = UIKit.Label("Label", s, stats[i][1], 17, Theme.TextDim);
                lbl.rectTransform.Place(x, y - 38, 170, 24);
            }

            // portrait
            var p = new AiPortrait(content, 430, "PlayerPortrait");
            p.Root.anchoredPosition = new Vector2(450, 120);
            p.Show(d.Avatar, Find(PlayDeckId));
            p.Frame(Profile.EquippedBorder);
            var plate = MenuKit.RoundPanel("NamePlate", content, new Color32(10, 12, 30, 220));
            plate.rectTransform.Place(450, -170, 520, 96);
            var pn = UIKit.Title("Name", plate.transform, d.Name, 30, Theme.Text);
            pn.rectTransform.Place(0, 16, 500, 40);
            var pt = UIKit.Label("Title", plate.transform, d.Title == "none" ? "" : Catalog.TitleName(d.Title), 19, Theme.Brass, TextAnchor.MiddleCenter, FontStyle.Italic);
            pt.rectTransform.Place(0, -22, 500, 28);
            var custom = MenuKit.Btn("Customize", content, "Customize", () => { profileView = 1; ShowPage(Page.Profile); }, 20, null, true);
            custom.GetComponent<RectTransform>().Place(330, -280, 220, 54);
            var coll = MenuKit.Btn("CollectionButton", content, "Set Collection", () => { profileView = 2; ShowPage(Page.Profile); }, 20);
            coll.GetComponent<RectTransform>().Place(570, -280, 220, 54);
        }

        void RenameDialog()
        {
            var l = layers.Push("Rename");
            var win = LayerWindow(l, "RenameWindow", 640, 300, "Your name");
            var box = MenuKit.Input("NameBox", win, "Your name", 24);
            box.GetComponent<RectTransform>().Place(0, 10, 540, 56);
            box.text = Profile.Data.Name;
            box.characterLimit = 24;
            var ok = MenuKit.Btn("SaveName", win, "Save", () => { Profile.SetName(box.text); layers.Pop(); ShowPage(Page.Profile); }, 22, null, true);
            ok.GetComponent<RectTransform>().Place(0, -90, 220, 56);
        }

        // ------------------------------------------------------------------ customization

        void BuildCustomization()
        {
            var d = Profile.Data;
            MenuKit.Heading(content, "Customization", -900, 430, 800, 40);

            var sleeveBtn = Region("SleeveRegion", -560, 40, 300, 520, "SLEEVE", Catalog.SleeveName(d.Sleeve), () => OpenPicker("sleeve", d.Sleeve));
            var sl = ArtSlots.Sleeve("Sleeve", sleeveBtn.transform, d.Sleeve);
            sl.rectTransform.Place(0, 20, 220, 308);

            var avBtn = Region("AvatarRegion", 0, 40, 520, 600, "AVATAR", d.Avatar < 0 ? "Your commander's art" : "Portrait " + (d.Avatar + 1), () => OpenPicker("avatar", d.Avatar.ToString()));
            var p = new AiPortrait(avBtn.transform, 380, "Portrait");
            p.Root.anchoredPosition = new Vector2(0, 14);
            p.Show(d.Avatar, Find(PlayDeckId));
            p.Frame(Profile.EquippedBorder);

            var tBtn = Region("TitleRegion", 560, 205, 380, 270, "TITLE", "", () => OpenPicker("title", d.Title));
            var plaque = new ArtSlot("Plaque", tBtn.transform, "profile/title_plaque", new Color32(46, 40, 30, 255), "");
            plaque.Root.Place(0, 4, 320, 80);
            var tt = UIKit.Title("Title", plaque.TextLayer, d.Title == "none" ? "No title" : Catalog.TitleName(d.Title), 22, Theme.Brass);
            tt.rectTransform.Fill(8);

            string border = Profile.EquippedBorder;
            var bBtn = Region("BorderRegion", 560, -125, 380, 270, "AVATAR BORDER", Borders.Name(border) + "  ·  " + Borders.Tier(border), () => OpenPicker("border", border));
            var bp = new AiPortrait(bBtn.transform, 112, "Portrait");
            bp.Root.anchoredPosition = new Vector2(0, 4);
            bp.Show(d.Avatar, Find(PlayDeckId));
            bp.Frame(border);
        }

        Button Region(string name, float x, float y, float w, float h, string caption, string value, Action click)
        {
            var win = MenuKit.Window(name, content);
            win.Place(x, y, w, h);
            var b = win.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() => click());
            var cap = UIKit.Label("Caption", win, caption, 16, Theme.Brass, TextAnchor.MiddleCenter, FontStyle.Bold);
            cap.rectTransform.Place(0, h / 2 - 28, w - 40, 24);
            var v = UIKit.Label("Value", win, value, 19, Theme.Text);
            v.rectTransform.Place(0, -h / 2 + 52, w - 30, 26);
            var hint = UIKit.Label("Hint", win, "Click to change", 15, Theme.TextDim, TextAnchor.MiddleCenter, FontStyle.Italic);
            hint.rectTransform.Place(0, -h / 2 + 24, w - 30, 22);
            var pop = win.gameObject.AddComponent<HoverPop>();
            pop.Scale = 1.02f;
            return b;
        }

        void OpenPicker(string kind, string equipped)
        {
            picker = kind;
            pickDraft = equipped;
            tryOnAvatar = int.MinValue;
            ShowPage(Page.Profile);
        }

        /// <summary>Every item of one kind: id, name, owned.</summary>
        List<string[]> PickerItems(string kind)
        {
            var list = new List<string[]>();
            if (kind == "sleeve")
                foreach (var s in Catalog.Sleeves) list.Add(new[] { s.Value<string>("id"), s.Value<string>("name") });
            else if (kind == "title")
                foreach (var t in Catalog.Titles) list.Add(new[] { t.Value<string>("id"), t.Value<string>("name") });
            else if (kind == "border")
                foreach (var b in Borders.All) list.Add(new[] { b.Value<string>("id"), b.Value<string>("name") });
            else
            {
                list.Add(new[] { "-1", "Your commander's art" });
                for (int i = 0; i < AiSetup.AvatarCount; i++) list.Add(new[] { i.ToString(), "Portrait " + (i + 1) });
            }
            return list;
        }

        static bool Owns(string kind, string id)
        {
            if (kind == "sleeve") return Profile.OwnsSleeve(id);
            if (kind == "title") return Profile.OwnsTitle(id);
            if (kind == "border") return Profile.OwnsBorder(id);
            int a;
            return int.TryParse(id, out a) && Profile.OwnsAvatar(a);
        }

        static string Equipped(string kind)
        {
            var d = Profile.Data;
            return kind == "sleeve" ? d.Sleeve : kind == "title" ? d.Title : kind == "border" ? Profile.EquippedBorder : d.Avatar.ToString();
        }

        /// <summary>Coins to buy a cosmetic in the Store, or 0 when it can't be bought.</summary>
        static int PriceOf(string kind, string id)
        {
            if (kind == "avatar") return Catalog.MasteryLevelFor("avatar", id) > 0 || id == "-1" ? 0 : Catalog.Eco("avatarPrice", 1000);
            if (kind == "border") return Borders.Price(id);
            var item = kind == "sleeve" ? Catalog.Sleeve(id) : Catalog.Title(id);
            return item != null && item.Value<string>("unlock") == "store" ? item.Value<int?>("price") ?? 0 : 0;
        }

        void BuildPicker()
        {
            string kind = picker;
            string label = kind == "sleeve" ? "sleeve" : kind == "title" ? "title" : kind == "border" ? "avatar border" : "avatar";
            var back = MenuKit.IconBtn("PickerBack", content, "back", () => { picker = null; ShowPage(Page.Profile); }, 46);
            back.GetComponent<RectTransform>().Place(-910, 432, 46, 46);
            MenuKit.Heading(content, "Choose " + (label.StartsWith("a") ? "an " : "a ") + label, -870, 432, 800, 40);

            var items = PickerItems(kind);
            if (kind == "avatar" && AiSetup.AvatarCount == 0)
            {
                var none = UIKit.Label("NoPortraits", content, "Forge's portraits load once the engine has started.", 22, Theme.TextDim);
                none.rectTransform.Place(-300, 0, 900, 40);
            }
            Vector2 cell = kind == "title" ? new Vector2(370, 90) : kind == "sleeve" ? new Vector2(160, 240) : new Vector2(140, 160);
            // borders are shown on your portrait, or on another of yours to try it on
            int wearer = kind == "border" && tryOnAvatar != int.MinValue && Profile.OwnsAvatar(tryOnAvatar) ? tryOnAvatar : Profile.Data.Avatar;
            ScrollRect scroll;
            var grid = MenuKit.ScrollGrid("PickerGrid", content, cell, new Vector2(16, 16), out scroll);
            ((RectTransform)scroll.transform).Place(-290, -20, 1240, 800);
            string equipped = Equipped(kind);

            // the preview on the right: big view, name, status, actions
            var right = MenuKit.Window("PickerPreview", content);
            right.Place(650, -20, 520, 800);
            var previewArt = UIKit.Rect("PreviewArt", right);
            previewArt.Place(0, 130, 460, 460);
            var pname = UIKit.Title("PreviewName", right, "", 28, Theme.Text);
            pname.rectTransform.Place(0, -150, 480, 40);
            var pstate = UIKit.Label("PreviewState", right, "", 19, Theme.TextDim);
            pstate.rectTransform.Place(0, -196, 480, 52);
            var actions = UIKit.Rect("Actions", right);
            actions.Place(0, -300, 480, 120);

            Action paintPreview = null;
            paintPreview = () =>
            {
                UIKit.Clear(previewArt);
                UIKit.Clear(actions);
                string id = pickDraft;
                var it = items.FirstOrDefault(x => x[0] == id);
                pname.text = it != null ? it[1] : "";
                bool own = Owns(kind, id);
                if (kind == "sleeve") ArtSlots.Sleeve("Sleeve", previewArt, id).rectTransform.Place(0, 0, 300, 420);
                else if (kind == "title")
                {
                    var plaque = new ArtSlot("Plaque", previewArt, "profile/title_plaque", new Color32(46, 40, 30, 255), "");
                    plaque.Root.Place(0, 0, 420, 100);
                    var tt = UIKit.Title("Title", plaque.TextLayer, it != null ? it[1] : "", 26, Theme.Brass);
                    tt.rectTransform.Fill(8);
                    var nm = UIKit.Label("WithName", previewArt, Profile.Data.Name, 22, Theme.Text);
                    nm.rectTransform.Place(0, 80, 420, 30);
                }
                else if (kind == "border")
                {
                    var p = new AiPortrait(previewArt, 360, "Portrait");
                    p.Root.anchoredPosition = new Vector2(0, -16);
                    p.Show(wearer, Find(PlayDeckId));
                    p.Frame(id);
                    TryOnRow(previewArt, wearer);
                }
                else
                {
                    int a; int.TryParse(id, out a);
                    var p = new AiPortrait(previewArt, 360, "Portrait");
                    p.Show(a, Find(PlayDeckId));
                    p.Frame(Profile.EquippedBorder);
                }
                if (kind == "border") pname.text = (it != null ? it[1] : "") + "  ·  " + Borders.Tier(id);
                if (id == equipped) pstate.text = "In use";
                else if (own) pstate.text = "Yours";
                else pstate.text = "Locked  ·  " + Catalog.HowToUnlock(kind, id);
                if (own && id != equipped)
                {
                    var use = MenuKit.Btn("UseThis", actions, "Use this", () =>
                    {
                        Profile.Equip(kind, id);
                        toast((it != null ? it[1] : pname.text) + " is now your " + label + ".", Theme.Aether);
                        picker = null;
                        ShowPage(Page.Profile);
                    }, 22, null, true);
                    use.GetComponent<RectTransform>().Place(0, 20, 260, 60);
                }
                int price = own ? 0 : PriceOf(kind, id);
                if (price > 0)
                {
                    var buy = MenuKit.Btn("Buy", actions, "Buy for " + price.ToString("N0") + " coins", () => BuyCosmetic(kind, id, it != null ? it[1] : pname.text, price, () => ShowPage(Page.Profile)), 20, null, true);
                    buy.GetComponent<RectTransform>().Place(0, 20, 300, 60);
                    buy.interactable = Profile.Coins >= price;
                }
            };

            foreach (var it in items)
            {
                string id = it[0];
                bool own = Owns(kind, id);
                var cellRoot = UIKit.Rect("Pick" + id, grid);
                var img = cellRoot.gameObject.AddComponent<Image>();
                img.color = id == pickDraft ? (Color)MenuKit.CardHover : (Color)MenuKit.Card;
                img.sprite = MenuKit.Rounded;
                img.type = Image.Type.Sliced;
                var b = cellRoot.gameObject.AddComponent<Button>();
                b.transition = Selectable.Transition.None;
                MenuKit.PassScroll(b, scroll);
                var art = UIKit.Rect("Art", cellRoot).Fill(6);
                if (kind == "sleeve") ArtSlots.Sleeve("Sleeve", art, id).rectTransform.Fill(4);
                else if (kind == "title")
                {
                    var t = UIKit.Title("Name", art, it[1], 20, own ? Theme.Brass : Theme.TextDim);
                    t.rectTransform.Fill(6);
                }
                else if (kind == "border")
                {
                    var p = new AiPortrait(art, 110, "Portrait");
                    p.Root.anchoredPosition = new Vector2(0, 4);
                    p.Show(wearer, Find(PlayDeckId));
                    p.Frame(id);
                }
                else
                {
                    int a; int.TryParse(id, out a);
                    var p = new AiPortrait(art, 110, "Portrait");
                    p.Root.anchoredPosition = new Vector2(0, 8);
                    p.Show(a, Find(PlayDeckId));
                    p.Frame(Profile.EquippedBorder);
                }
                var fx = UIKit.Rect("Fx", cellRoot).Fill();
                if (!own)
                {
                    var dim = UIKit.Panel("Dim", fx, new Color(0, 0, 0, 0.55f));
                    dim.raycastTarget = false;
                    dim.rectTransform.Fill();
                    var lk = ArtSlots.Icon("Lock", fx, "lock", Theme.Aether, 30);
                    lk.anchorMin = lk.anchorMax = new Vector2(1, 1);
                    lk.anchoredPosition = new Vector2(-22, -22);
                }
                if (id == equipped)
                {
                    var ck = UIKit.Icon("Equipped", fx, "check", Theme.Aether, 30);
                    ck.rectTransform.anchorMin = ck.rectTransform.anchorMax = new Vector2(0, 1);
                    ck.rectTransform.anchoredPosition = new Vector2(22, -22);
                }
                b.onClick.AddListener(() =>
                {
                    pickDraft = id;
                    foreach (Transform c in grid) c.GetComponent<Image>().color = c.name == "Pick" + id ? (Color)MenuKit.CardHover : (Color)MenuKit.Card;
                    paintPreview();
                });
            }
            paintPreview();
        }

        /// <summary>Under the border preview: step through the portraits you own to try the border on each.
        /// Only the preview changes; your portrait stays as it is.</summary>
        void TryOnRow(RectTransform parent, int wearer)
        {
            var owned = new List<int> { -1 };
            owned.AddRange(Profile.Data.Avatars.Where(a => a >= 0 && a < Math.Max(AiSetup.AvatarCount, 1000)).Distinct().OrderBy(a => a));
            int at = Math.Max(0, owned.IndexOf(wearer));
            Action<int> step = dir =>
            {
                tryOnAvatar = owned[(at + dir + owned.Count) % owned.Count];
                ShowPage(Page.Profile);
            };
            var prev = MenuKit.IconBtn("TryOnPrev", parent, "back", () => step(-1), 40);
            prev.GetComponent<RectTransform>().Place(-200, -214, 40, 40);
            var next = MenuKit.IconBtn("TryOnNext", parent, "next", () => step(1), 40);
            next.GetComponent<RectTransform>().Place(200, -214, 40, 40);
            var who = UIKit.Label("TryOn", parent, "Try on: " + (wearer < 0 ? "your commander's art" : "portrait " + (wearer + 1)), 17, Theme.TextDim, TextAnchor.MiddleCenter, FontStyle.Italic);
            who.rectTransform.Place(0, -214, 340, 26);
        }

        /// <summary>Asks, then spends the coins and gives the item.</summary>
        void BuyCosmetic(string kind, string id, string name, int price, Action after)
        {
            if (Profile.Coins < price) { toast("Not enough coins yet. Win games and finish quests to earn more.", Theme.Ember); return; }
            Dialog("Buy " + name + " for " + price.ToString("N0") + " coins?", "Buy", () =>
            {
                if (!Profile.TrySpend(price)) return;
                Profile.Record("purchases", 1);
                Profile.Grant(new JObject { ["kind"] = kind, ["id"] = id });
                toast(name + " is yours.", Theme.Brass);
                if (after != null) after();
            }, false);
        }

        // ------------------------------------------------------------------ set collection

        void BuildSetCollection()
        {
            MenuKit.Heading(content, "Set Collection", -900, 430, 800, 40);
            if (packSets == null || packSets.Count == 0)
            {
                RequestPackSets();
                var wait = UIKit.Label("Loading", content, "Asking the engine for its sets...", 24, Theme.TextDim);
                wait.rectTransform.Place(0, 0, 900, 40);
                return;
            }
            var sets = packSets.OfType<JObject>().ToList();
            if (collectionSet == null || !sets.Any(s => s.Value<string>("code") == collectionSet)) collectionSet = sets[0].Value<string>("code");

            ScrollRect scroll;
            var grid = MenuKit.ScrollGrid("SetGrid", content, new Vector2(180, 190), new Vector2(18, 18), out scroll);
            setGrid = grid;
            ((RectTransform)scroll.transform).Place(-330, -20, 1120, 800);
            foreach (var s in sets)
            {
                string code = s.Value<string>("code");
                if (!setInfos.ContainsKey(code) && setInfoAsked.Add(code)) send(new { type = "set_info", set = code });
                var cell = UIKit.Rect("Set" + code, grid);
                var bg = cell.gameObject.AddComponent<Image>();
                bg.color = new Color(0, 0, 0, 0.001f);
                var b = cell.gameObject.AddComponent<Button>();
                b.transition = Selectable.Transition.None;
                MenuKit.PassScroll(b, scroll);
                var halo = UIKit.Panel("Halo", cell, new Color(Theme.Aether.r, Theme.Aether.g, Theme.Aether.b, code == collectionSet ? 0.55f : 0f), Skin.Sprite("glow"));
                halo.raycastTarget = false;
                halo.rectTransform.Place(0, 24, 190, 190);
                var symbol = new ArtSlot("Symbol", cell, "set/" + code, ArtSlots.TintFor(code, 0.4f, 0.5f), "");
                symbol.Root.Place(0, 24, 120, 120);
                var cd = UIKit.Title("Code", symbol.TextLayer, code, 28, Color.white);
                cd.rectTransform.Fill();
                MenuKit.Shadowed(cd, 1f);
                int pct = SetPercent(code);
                var pc = UIKit.Label("Percent", cell, pct < 0 ? Profile.OwnedIn(code, null) + " cards" : pct + "%", 17, pct > 0 ? Theme.Aether : Theme.TextDim, TextAnchor.MiddleCenter, FontStyle.Bold);
                pc.rectTransform.Place(0, -60, 170, 24);
                var nm = UIKit.Label("Name", cell, s.Value<string>("name"), 14, Theme.TextDim);
                nm.rectTransform.Place(0, -82, 176, 22);
                b.onClick.AddListener(() => { collectionSet = code; ShowPage(Page.Profile); });
            }

            // the selected set
            var sel = sets.First(x => x.Value<string>("code") == collectionSet);
            var panel = MenuKit.Window("SetDetail", content);
            panel.Place(630, -20, 560, 800);
            var logo = new ArtSlot("Logo", panel, "set/" + collectionSet + "/logo", ArtSlots.TintFor(collectionSet, 0.35f, 0.35f), "set/" + collectionSet + "/logo");
            logo.Root.Place(0, 300, 480, 130);
            var lt = UIKit.Title("SetName", logo.TextLayer, sel.Value<string>("name"), 28, Theme.Text);
            lt.rectTransform.Fill(10);
            var year = UIKit.Label("Year", panel, collectionSet + "  ·  " + sel.Value<string>("year"), 18, Theme.TextDim);
            year.rectTransform.Place(0, 214, 480, 26);
            JObject info;
            setInfos.TryGetValue(collectionSet, out info);
            if (info == null)
            {
                if (setInfoAsked.Add(collectionSet)) send(new { type = "set_info", set = collectionSet });
                var counting = UIKit.Label("Counting", panel, "Counting the set's cards...", 20, Theme.TextDim);
                counting.rectTransform.Place(0, 60, 480, 30);
            }
            else
            {
                var counts = info["counts"] as JObject ?? new JObject();
                string[] r = { "C", "U", "R", "M" };
                string[] names = { "Common", "Uncommon", "Rare", "Mythic" };
                int ownAll = 0, totAll = 0;
                for (int i = 0; i < 4; i++)
                {
                    int tot = counts.Value<int?>(r[i]) ?? 0, own = Math.Min(tot, Profile.OwnedIn(collectionSet, r[i]));
                    ownAll += own; totAll += tot;
                    var l = UIKit.Label("Rarity" + r[i], panel, names[i], 19, Theme.Text, TextAnchor.MiddleLeft);
                    l.rectTransform.Place(-140, 150 - i * 70, 200, 28);
                    var bar = MetaUI.Progress(panel, "Bar" + r[i], own, tot, Theme.Aether, true, 18);
                    bar.Place(90, 150 - i * 70, 260, 18);
                }
                var tl = UIKit.Label("Total", panel, "Total", 21, Theme.Brass, TextAnchor.MiddleLeft, FontStyle.Bold);
                tl.rectTransform.Place(-140, -140, 200, 30);
                var tb = MetaUI.Progress(panel, "BarTotal", ownAll, totAll, Theme.Brass, true, 22);
                tb.Place(90, -140, 260, 22);
            }
            string set = collectionSet;
            int packs = PackProducts.CountOfSet(set);
            // the set's first product you have packs of (Aetherdrift: Play, then Collector)
            string product = PackProducts.Of(set).FirstOrDefault(k => Profile.PackCount(k) > 0) ?? set;
            var open = MenuKit.Btn("OpenSetPacks", panel, packs > 0 ? "Open packs (" + packs + ")" : "No packs", () => { packSet = product; ShowPage(Page.Packs); }, 20, null, packs > 0);
            open.GetComponent<RectTransform>().Place(-130, -320, 230, 56);
            open.interactable = packs > 0;
            var buy = MenuKit.Btn("BuySetPacks", panel, "Buy packs", () => { storeCategory = "packs"; storeSet = set; ShowPage(Page.Store); }, 20);
            buy.GetComponent<RectTransform>().Place(130, -320, 230, 56);
        }

        /// <summary>Percent of a set's different cards you own, or -1 while its size is unknown.</summary>
        int SetPercent(string code)
        {
            JObject info;
            if (!setInfos.TryGetValue(code, out info)) return -1;
            var c = info["counts"] as JObject;
            int tot = c == null ? 0 : c.Properties().Sum(p => (int)p.Value);
            return tot <= 0 ? 0 : Mathf.Min(100, Mathf.RoundToInt(100f * Profile.OwnedIn(code, null) / tot));
        }

        bool packSetsAsked;
        RectTransform setGrid;
        readonly HashSet<string> setInfoAsked = new HashSet<string>();

        void RequestPackSets()
        {
            if (packSetsAsked) return;
            packSetsAsked = true;
            send(new { type = "pack_sets", limit = 40 });
        }

        /// <summary>The engine's answers for packs and sets.</summary>
        bool OnMetaMessage(JObject msg)
        {
            switch (msg.Value<string>("type"))
            {
                case "pack_sets":
                    packSets = msg["sets"] as JArray ?? new JArray();
                    Profile.SetKnownSets(packSets.OfType<JObject>().Select(s => s.Value<string>("code")));
                    if (page == Page.Packs || page == Page.Store || (page == Page.Profile && profileView == 2)) ShowPage(page);
                    return true;
                case "set_info":
                {
                    var info = msg["info"] as JObject;
                    string set = msg.Value<string>("set");
                    if (set != null) setInfos[set] = info ?? new JObject { ["counts"] = new JObject() };
                    if (page == Page.Profile && profileView == 2 && set == collectionSet) ShowPage(page);
                    else if (setGrid != null && set != null)
                    {
                        var cell = setGrid.Find("Set" + set);
                        var label = cell != null ? cell.Find("Percent") : null;
                        int pct = SetPercent(set);
                        if (label != null) { var t = label.GetComponent<Text>(); t.text = pct + "%"; t.color = pct > 0 ? Theme.Aether : Theme.TextDim; }
                    }
                    return true;
                }
                case "pack":
                    OnPackOpened(msg);
                    return true;
            }
            return false;
        }
    }
}
