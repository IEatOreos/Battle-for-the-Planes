// Battle for the Planes - the menu's frame: the tab bar across the top (Home, Profile, Decks, Packs, Store,
// Mastery, Achievements) with coins, packs, Mastery level, inbox and options on the right; the footer that
// depends on the page (Play bottom right, the AI opponent bottom left); and the overlays that open on top of
// each other (Inbox, Options, Settings, About) and close one at a time with Back or Esc.
//
// Draw order, bottom to top: backdrop, page, footer, top bar, pop-up windows (battle setup, dialogs), the
// overlay stack, the tooltip.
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
        // the reference layout: 1920 x 1080; the tab bar takes the top 72
        const float BarH = 72f, PageY = -36f, PageH = 1008f;
        static readonly Page[] Tabs = { Page.Home, Page.Profile, Page.Decks, Page.Packs, Page.Store, Page.Mastery, Page.Achievements };

        static MainMenu current;
        RectTransform footer, topBar, stackRoot, tipLayer;
        LayerStack layers;
        Tooltip tip;
        Text coinText, packText, levelText;
        Image inboxCount;
        readonly Dictionary<Page, Image> navMarks = new Dictionary<Page, Image>();
        Action pageTick;      // per-frame work of the page on show (the Home carousel, the pack opening...)

        static string BackdropFor(Page p)
        {
            switch (p)
            {
                case Page.Decks: case Page.Store: return "decks";
                case Page.Opponent: case Page.Achievements: return "battle";
                case Page.Profile: case Page.Mastery: return "about";
                case Page.Packs: return "settings";
                default: return "home";
            }
        }

        static string TabLabel(Page p) { return p.ToString(); }

        void BuildFrame()
        {
            current = this;
            MenuWallpapers.BeginVisit(); // Random mode: a new picture each time the menu opens
            backdrop = Backdrop.Create(layer, BackdropFor(page), 0.42f, true);
            backdrop.OnCreditClick(OpenWallpapers);

            pageHolder = UIKit.Rect("Pages", layer).Fill();
            footer = UIKit.Rect("Footer", layer).Fill();
            tipLayer = UIKit.Rect("Tips", layer).Fill();
            tip = new Tooltip(tipLayer);
            BuildTopBar();
            overlay = UIKit.Rect("MenuOverlay", layer).Fill();
            stackRoot = UIKit.Rect("Layers", layer).Fill();
            layers = new LayerStack(stackRoot);
            tipLayer.SetAsLastSibling();   // the tooltip draws over everything

            var ticker = layer.gameObject.GetComponent<Ticker>() ?? layer.gameObject.AddComponent<Ticker>();
            ticker.Tick = OnTick;
            Profile.Changed -= ProfileChanged;
            Profile.Changed += ProfileChanged;
            Profile.Tick();
            RefreshBar();
        }

        static void ProfileChanged() { if (current != null) current.RefreshBar(); }

        void OnTick()
        {
            if (pageHolder == null || !layer.gameObject.activeInHierarchy) return;
            if (Input.GetKeyDown(KeyCode.Escape) && !BuilderOpen) Back();
            // the page's own motion (Home's carousel) rests while battle setup hides the page, and while the Play menu
            // covers Home: it carries on from where it was, never restarted
            if (pageTick != null && pageHolder.gameObject.activeSelf && !(bladeAtRest && bladeOpen)) pageTick();
            if (page == Page.Decks) LibraryTick();
            BladeTick(Time.unscaledDeltaTime);
            SetupTick(Time.unscaledDeltaTime);
        }

        /// <summary>Esc: closes the tooltip, then the top overlay, then a pop-up window, one per press.</summary>
        void Back()
        {
            if (tip != null && tip.Visible) { tip.Hide(); return; }
            if (layers != null && layers.Count > 0) { layers.Pop(); return; }
            if (pickerBack != null) { pickerBack(); return; }       // a picker over battle setup: only it closes
            if ((setupOpen || watchOpen) && StartingGame) return;   // the start is on its way: setup stays
            if (bladeClosing && bladeRoot != null && overlay.childCount == 1) return;   // already on its way out
            if (overlay != null && overlay.childCount > 0) { CloseOverlay(); return; }
            if (page != Page.Home) ShowPage(Page.Home);
        }

        // ================================================================== the top bar

        // the compact bar (Step 1.2, Option B): the cells' edges along the 1920-wide row, from the left
        static readonly float[] NavEdges = { 12, 122, 232, 342, 452, 562, 692, 868 };
        static readonly string[] NavGlyphs = { "emblem", "nav/profile", "nav/decks", "nav/packs", "nav/store", "nav/mastery", "nav/achievements" };
        readonly Dictionary<Page, NavTabFx> navFx = new Dictionary<Page, NavTabFx>();

        void BuildTopBar()
        {
            navButtons.Clear();
            navMarks.Clear();
            navFx.Clear();
            topBar = UIKit.Rect("TopBar", layer);
            topBar.anchorMin = new Vector2(0, 1);
            topBar.anchorMax = new Vector2(1, 1);
            topBar.pivot = new Vector2(0.5f, 1);
            topBar.anchoredPosition = Vector2.zero;
            topBar.sizeDelta = new Vector2(0, BarH);
            bool compact = ArtSlots.Has("nav/backing") && ArtSlots.Has("nav/glow");
            if (compact)
            {
                // one continuous translucent strip with its fine lower edge, across the whole width
                var backing = UIKit.Panel("Backing", topBar, Color.white, ArtSlots.Sprite("nav/backing"));
                backing.raycastTarget = false;
                backing.rectTransform.Fill();
            }
            else
            {
                var art = new ArtSlot("Art", topBar, "frame/topbar", MetaUI.Bar, "", false);
                art.Root.Fill();
                var edge = UIKit.Panel("Edge", art.Fx, new Color(Theme.Brass.r, Theme.Brass.g, Theme.Brass.b, 0.5f));
                edge.raycastTarget = false;
                edge.rectTransform.anchorMin = new Vector2(0, 0);
                edge.rectTransform.anchorMax = new Vector2(1, 0);
                edge.rectTransform.pivot = new Vector2(0.5f, 0);
                edge.rectTransform.anchoredPosition = Vector2.zero;
                edge.rectTransform.sizeDelta = new Vector2(0, 2);
            }

            // everything else is laid out from the middle of the 1920-wide reference; the lights are clipped to the
            // bar (hit areas stay inside it and the tooltips live on their own layer)
            var row = UIKit.Rect("Row", topBar);
            row.anchorMin = row.anchorMax = new Vector2(0.5f, 0.5f);
            row.sizeDelta = new Vector2(1920, BarH);
            if (compact) { row.gameObject.AddComponent<RectMask2D>(); BuildCompactTabs(row); }
            else BuildPaintedTabs(row);
            BuildUtilities(row, compact);
        }

        /// <summary>The seven tabs of the compact bar: compass for Home, silver glyphs, small caps, one amber rule.</summary>
        void BuildCompactTabs(RectTransform row)
        {
            var divider = ArtSlots.Sprite("nav/divider");
            for (int i = 1; i < NavEdges.Length - 1; i++)
            {
                if (divider == null) break;
                var d = UIKit.Panel("Divider", row, new Color32(0xAB, 0x96, 0x7D, 0x69), divider);
                d.raycastTarget = false;
                d.rectTransform.Place(NavEdges[i] - 960, 0, 1, 56);
            }
            for (int i = 0; i < Tabs.Length; i++)
            {
                var p = Tabs[i];
                float left = NavEdges[i], w = NavEdges[i + 1] - left, cx = left + w / 2;
                NavTabFx fx = null;
                var b = MenuKit.Btn("Nav" + TabLabel(p), row, "", () => { if (fx == null || fx.Allow()) ShowPage(p); }, 17, new Color(0, 0, 0, 0));
                MenuKit.Flat(b);
                b.transition = Selectable.Transition.None;
                b.GetComponent<Image>().color = new Color(0, 0, 0, 0.001f);
                b.GetComponent<RectTransform>().Place(cx - 960, 0, w - 4, 66);
                fx = b.gameObject.AddComponent<NavTabFx>();
                fx.Home = p == Page.Home;
                // bottom to top: warm light, cool light, press shade, rule, glyph, label, news (36 = the bar's middle)
                fx.Warm = MenuEase.Art("Warm", b.transform, "nav/glow", MenuEase.Hex("FF8926", 0), 0, 36 - 66, w, 104);
                fx.Cool = MenuEase.Art("Cool", b.transform, "nav/glow", MenuEase.Hex("BADBFF", 0), 0, 36 - 29, w - 4, 84);
                fx.Shade = UIKit.Panel("PressShade", b.transform, new Color(0, 0, 0, 0));
                fx.Shade.raycastTarget = false;
                fx.Shade.rectTransform.Place(0, 36 - 33, w - 4, 60);
                fx.Rule = MenuEase.Art("Rule", b.transform, "nav/rule", Color.white, 0, 36 - 66, w - 24, 10);
                float glyph = p == Page.Home ? 40 : 48;
                fx.Glyph = MenuEase.Art("Glyph", b.transform, NavGlyphs[i], Color.white, 0, 36 - 24, glyph, glyph)
                           ?? MenuEase.Art("Glyph", b.transform, "icon/" + p.ToString().ToLowerInvariant(), Color.white, 0, 36 - 24, 36, 36);
                if (fx.Glyph != null) fx.Glyph.preserveAspect = true;
                var t = b.GetComponentInChildren<Text>();
                t.text = TabLabel(p);
                t.font = Theme.FontTitle;
                t.fontSize = 17;
                t.alignment = TextAnchor.MiddleCenter;
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                t.verticalOverflow = VerticalWrapMode.Overflow;
                t.raycastTarget = false;
                t.rectTransform.Place(0, 36 - 52, w - 12, 22);
                t.transform.SetAsLastSibling();
                fx.Label = t;
                var news = MenuEase.Art("NewMark", b.transform, "nav/news", Color.white, 0, 36 - 66, 16, 16);
                navMarks[p] = news ?? MetaUI.NewMark(b.transform, 0, 36 - 66, 12);
                navButtons[p] = b;
                navFx[p] = fx;
                TabSound(b, p);
            }
        }

        /// <summary>The earlier bar (painted top bar, emblem and wide tabs): used while the compact art is missing.</summary>
        void BuildPaintedTabs(RectTransform row)
        {
            var emblem = UIKit.Panel("Emblem", row, Color.white, ArtSlots.Sprite("emblem") ?? Skin.Sprite("emblem"));
            emblem.preserveAspect = true;
            emblem.raycastTarget = false;
            emblem.rectTransform.Place(-912, 0, 50, 50);

            for (int i = 0; i < Tabs.Length; i++)
            {
                var p = Tabs[i];
                var b = MenuKit.Btn("Nav" + TabLabel(p), row, "", () => ShowPage(p), 20, new Color(0, 0, 0, 0));
                MenuKit.Flat(b);
                b.GetComponent<RectTransform>().Place(-806 + i * 152, 0, 148, BarH - 6);
                var fx = UIKit.Rect("Fx", b.transform).Fill();
                var glow = UIKit.Panel("Glow", fx, new Color(Theme.Ember.r, Theme.Ember.g, Theme.Ember.b, 0.35f), Skin.Sprite("glow"));
                glow.raycastTarget = false;
                glow.rectTransform.Place(0, -24, 150, 44);
                var line = UIKit.Panel("Line", fx, Theme.Ember);
                line.raycastTarget = false;
                line.rectTransform.Place(0, -30, 110, 3);
                var t = b.GetComponentInChildren<Text>();
                t.text = TabLabel(p).ToUpperInvariant();
                t.font = Theme.FontTitle;
                t.fontSize = 17;
                t.resizeTextForBestFit = true;
                t.resizeTextMinSize = 14;
                t.resizeTextMaxSize = 17;
                t.transform.SetAsLastSibling();
                navMarks[p] = MetaUI.NewMark(b.transform, 62, 18, 14);
                navButtons[p] = b;
                TabSound(b, p);
            }
        }

        /// <summary>The utilities on the right (hit areas x 1216 to 1877): the wildcards (a lotus: hover for the
        /// balances), coins, packs, Mastery level, inbox, options. Compact: no plates, fine dividers and a soft light.</summary>
        void BuildUtilities(RectTransform row, bool compact)
        {
            var lotus = MenuKit.Btn("Wildcards", row, "", () => ShowPage(Page.Decks), 12, compact ? new Color(0, 0, 0, 0) : new Color(1, 1, 1, 0.07f));
            MenuKit.Flat(lotus);
            lotus.GetComponent<RectTransform>().Place(282, 0, 52, 44);
            UtilityLight(lotus, compact, 52);
            var li = ArtSlots.Icon("Icon", lotus.transform, "lotus", MetaUI.Gold, 32);
            li.anchoredPosition = Vector2.zero;
            tip.Attach(lotus, () => "Wildcards", WildcardTip, null, VaultTip, Tooltip.Side.Below, 230);
            HeaderGlintSound(lotus);
            coinText = Utility(row, "Coins", "coin", compact ? MenuEase.Hex("FFCC66") : MetaUI.Gold, 404, 180, () => ShowPage(Page.Store),
                () => "Coins", () => "Earned from wins, quests, Mastery levels and achievements. Spend them in the Store on packs, sleeves, avatars and titles. Nothing costs real money.", compact);
            packText = Utility(row, "PackCount", "pack", compact ? MenuEase.Hex("FFB181") : (Color)new Color32(255, 150, 90, 255), 572, 128, () => ShowPage(Page.Packs),
                () => "Packs", () => PackTip(), compact);
            levelText = Utility(row, "Level", "xp", compact ? MenuEase.Hex("9DE6FF") : Theme.Aether, 704, 108, () => ShowPage(Page.Mastery),
                () => Catalog.MasteryName + "  ·  level " + Profile.Level, () => Profile.XpIntoLevel.ToString("N0") + " / " + Profile.XpForLevel.ToString("N0") +
                " XP to the next level. Every game gives XP; wins and quests give more.\nClick to see the reward track.", compact);

            var inbox = MenuKit.Btn("Inbox", row, "", OpenInbox, 12, new Color(0, 0, 0, 0));
            MenuKit.Flat(inbox);
            inbox.GetComponent<RectTransform>().Place(818, 0, 54, 54);
            UtilityLight(inbox, compact, 54);
            var ii = ArtSlots.Icon("Icon", inbox.transform, "inbox", Theme.Text, 34);
            ii.anchoredPosition = Vector2.zero;
            inboxCount = MetaUI.CountBadge(inbox.transform, 0, 18, 16);
            var badge = compact ? ArtSlots.Sprite("home/rewards/inbox_badge") : null;
            if (badge != null)
            {
                inboxCount.sprite = badge;
                inboxCount.color = Color.white;
                inboxCount.rectTransform.sizeDelta = new Vector2(26, 26);
            }
            tip.Attach(inbox, () => "Inbox", () => Profile.Unread > 0 ? Profile.Unread + " new" : "No new messages.");

            var gear = MenuKit.IconBtn("NavSettings", row, "settings", OpenOptions, 50, new Color(0, 0, 0, 0));
            MenuKit.Flat(gear);
            gear.GetComponent<RectTransform>().Place(890, 0, 54, 54);
            UtilityLight(gear, compact, 54);
            tip.Attach(gear, () => "Options", () => "Settings, battlefields, the AI opponent, About and Quit.");

            if (!compact) return;
            // fine dividers between the utilities (Step 1.5)
            foreach (float x in new float[] { 1271, 1461, 1603, 1735, 1814 })
                MenuEase.Art("UtilityDivider", row, "home/rewards/divider", Color.white, x + 0.5f - 960, 0, 1, 44);
        }

        /// <summary>The soft light under a header utility, clipped to the bar, and its hover owner.</summary>
        static void UtilityLight(Button b, bool compact, float w)
        {
            if (!compact) return;
            var light = MenuEase.Art("Light", b.transform, "home/rewards/utility_light", new Color(1, 1, 1, 0), 0, 0, w * 1.4f, 84);
            if (light == null) return;
            light.transform.SetAsFirstSibling();
            light.enabled = false;
            b.transition = Selectable.Transition.None;
            b.gameObject.AddComponent<UtilityFx>().Light = light;
        }

        Text Utility(Transform row, string name, string icon, Color color, float x, float w, Action click, Func<string> title, Func<string> body, bool compact = false)
        {
            var b = MenuKit.Btn(name, row, "", click, 20, compact ? new Color(0, 0, 0, 0) : new Color(1, 1, 1, 0.07f));
            MenuKit.Flat(b);
            b.GetComponent<RectTransform>().Place(x, 0, w, 44);
            UtilityLight(b, compact, w);
            if (compact && icon == "coin")
            {
                // the coin's own warm light behind its icon
                var gold = MenuEase.Art("Gold", b.transform, "home/rewards/gold", Color.white, 0, -1, 56, 40);
                if (gold != null)
                {
                    gold.rectTransform.anchorMin = gold.rectTransform.anchorMax = new Vector2(0, 0.5f);
                    gold.rectTransform.anchoredPosition = new Vector2(24, 1);
                }
            }
            var ic = ArtSlots.Icon("Icon", b.transform, icon, color, compact ? (icon == "coin" ? 34 : 32) : 30);
            ic.anchorMin = ic.anchorMax = new Vector2(0, 0.5f);
            ic.anchoredPosition = new Vector2(24, 0);
            if (compact) { var img = ic.GetComponent<Image>(); if (img != null) img.color = color; }
            var t = b.GetComponentInChildren<Text>();
            t.alignment = TextAnchor.MiddleRight;
            t.font = Theme.FontBold;
            t.fontSize = compact ? 22 : 21;
            t.color = Theme.Text;
            t.rectTransform.Fill();
            if (compact)
            {
                // live text boxes from Step 1.5, right aligned; long balances shrink to fit
                t.rectTransform.offsetMax = new Vector2(-12, -5);
                t.rectTransform.offsetMin = new Vector2(43, 5);
                t.resizeTextForBestFit = true;
                t.resizeTextMinSize = 14;
                t.resizeTextMaxSize = 22;
                t.color = MenuEase.Hex("F3F5FF");
            }
            else
            {
                t.rectTransform.offsetMax = new Vector2(-14, 0);
                t.rectTransform.offsetMin = new Vector2(44, 0);
            }
            tip.Attach(b, title, body);
            return t;
        }

        /// <summary>The wildcard balances, as the lotus shows them on hover: one line a rarity, then the Vault.</summary>
        static string WildcardTip()
        {
            return string.Join("\n", Profile.WildcardRarities.Select(r => Profile.Wildcards(r).ToString("N0") + " " + Profile.RarityName(r)));
        }

        static string VaultTip()
        {
            return "Vault: " + (100f * Profile.Data.Vault / Mathf.Max(1, Profile.VaultSize)).ToString("0.0") + "%";
        }

        string PackTip()
        {
            if (Profile.TotalPacks == 0) return "No unopened packs. Packs come from Mastery levels, achievements and the Store.";
            var sets = Profile.Data.Packs.Where(kv => kv.Value > 0).Select(kv => (kv.Key == "" ? "Newest set" : PackProducts.Label(kv.Key, kv.Key)) + ": " + kv.Value);
            return string.Join("\n", sets) + "\nClick to open them.";
        }

        void RefreshBar()
        {
            if (coinText == null) return;
            coinText.text = Profile.Coins.ToString("N0");
            packText.text = Profile.TotalPacks.ToString("N0");
            levelText.text = "Lv " + Profile.Level;
            int unread = Profile.Unread;
            inboxCount.gameObject.SetActive(unread > 0);
            inboxCount.GetComponentInChildren<Text>().text = unread > 99 ? "99" : unread.ToString();
            foreach (var kv in navMarks) kv.Value.gameObject.SetActive(kv.Key != page && HasNews(kv.Key));
        }

        /// <summary>Whether a tab has something the player hasn't looked at (its orange diamond).</summary>
        static bool HasNews(Page p)
        {
            switch (p)
            {
                case Page.Packs: return Profile.TotalPacks > 0;
                case Page.Mastery: return Profile.Level > Profile.SeenValue("Mastery");
                case Page.Achievements: return Profile.Data.Achieved.Count > Profile.SeenValue("Achievements");
                case Page.Profile: return CosmeticsOwned > Profile.SeenValue("Profile");
                case Page.Store: return DealStamp > Profile.SeenValue("Store");
                default: return false;
            }
        }

        static int CosmeticsOwned { get { var d = Profile.Data; return d.Sleeves.Count + d.Titles.Count + d.Avatars.Count + Borders.All.Count(b => Profile.OwnsBorder(b.Value<string>("id"))); } }
        static int DealStamp { get { return int.Parse(Profile.Today.Replace("-", "")); } }

        static void MarkSeen(Page p)
        {
            switch (p)
            {
                case Page.Mastery: Profile.MarkSeen("Mastery", Profile.Level); break;
                case Page.Achievements: Profile.MarkSeen("Achievements", Profile.Data.Achieved.Count); break;
                case Page.Profile: Profile.MarkSeen("Profile", CosmeticsOwned); break;
                case Page.Store: Profile.MarkSeen("Store", DealStamp); break;
            }
        }

        void UpdateNav()
        {
            foreach (var kv in navButtons)
            {
                bool on = kv.Key == page;
                NavTabFx fx;
                if (navFx.TryGetValue(kv.Key, out fx)) { fx.SetSelected(on); continue; }
                kv.Value.transform.Find("Fx").gameObject.SetActive(on);
                kv.Value.GetComponentInChildren<Text>().color = on ? Color.white : Theme.TextDim;
            }
            RefreshBar();
        }

        // ================================================================== pages and the footer

        void ShowPage(Page p)
        {
            bool changed = page != p;
            page = p;
            if (pageHolder == null) return;
            if (changed) PageSound(p);      // once per real change, never for a refresh or an engine answer
            if (tip != null) tip.Hide();
            pageTick = null;
            UIKit.Clear(pageHolder);
            // the Play menu stays mounted over a Home that is built again (its shade never lifts); anything else goes
            bool keepBlade = bladeOpen && p == Page.Home && bladeRoot != null;
            if (keepBlade) { ClearOverlayButBlade(); }
            else ClearOverlay();
            AiSetup.TrimPortraits();
            builder = null;
            grid = null;
            tiles.Clear();
            tileOrder.Clear();
            pendingPlace = null;
            setGrid = null;
            useBtn = null;
            startBtn = null;
            startStatus = null;
            content = UIKit.Rect(p.ToString(), pageHolder);
            if (p == Page.Decks || p == Page.Opponent)
            {
                // these two pages were drawn for the full 1660 x 1080 area: shrink them to fit under the tab bar
                content.Place(0, PageY, 1660, 1080);
                content.localScale = Vector3.one * (PageH / 1080f);
            }
            else content.Place(0, PageY, 1920, PageH);
            MarkSeen(p);
            UpdateNav();
            BuildFooter();
            if (backdrop != null) backdrop.ShowMenu(BackdropFor(p), p == Page.Home ? 0.34f : 0.50f);
            switch (p)
            {
                case Page.Home: BuildHome(); break;
                case Page.Profile: BuildProfile(); break;
                case Page.Decks: BuildDecks(); break;
                case Page.Packs: BuildPacks(); break;
                case Page.Store: BuildStore(); break;
                case Page.Mastery: BuildMastery(); break;
                case Page.Achievements: BuildAchievements(); break;
                case Page.Opponent: BuildOpponent(); break;
            }
            MenuKit.FadeIn(content, 0.20f, 12f);
            if (bladeOpen && p == Page.Home) BuildPlayBlade();   // the Play menu stays open while Home is built again
            else bladeOpen = false;
        }

        /// <summary>Play (bottom right) and the AI opponent (bottom left), on the pages that leave those corners free.</summary>
        void BuildFooter()
        {
            UIKit.Clear(footer);
            homePlay = null;
            homePlayGroup = null;
            bool show = page == Page.Home || (page == Page.Profile && profileView != 2) || page == Page.Mastery || page == Page.Achievements;
            if (!show || decks == null) return;

            // Home's illuminated face (Step 1.6, B); the other pages keep their plate, as does Home without the art
            var playBtn = page == Page.Home ? PlayFace(footer, "Play", OpenPlayBlade, () => !bladeOpen) : null;
            if (playBtn == null)
            {
                var playArt = page == Page.Home ? ArtSlots.Sprite("home/play") : null;
                playBtn = MenuKit.Btn("Play", footer, "", OpenPlayBlade, 40, playArt != null ? Color.white : (Color?)null, true);
                if (playArt != null) SetFooterArt(playBtn, playArt);
                playBtn.GetComponent<RectTransform>().Place(752, -444, 360, 112);
                // one big white word in the middle of the plate and nothing else. Overflow, so Cinzel's tall line
                // can't make Unity drop the word when it is a little taller than its box (Truncate hides it)
                var label = playBtn.GetComponentInChildren<Text>();
                label.font = Theme.FontTitle;
                label.text = "PLAY";
                label.fontSize = 56;
                label.color = Color.white;
                label.alignment = TextAnchor.MiddleCenter;
                label.horizontalOverflow = HorizontalWrapMode.Overflow;
                label.verticalOverflow = VerticalWrapMode.Overflow;
                label.rectTransform.Fill();
                var shadow = label.GetComponent<Shadow>() ?? label.gameObject.AddComponent<Shadow>();
                shadow.effectColor = new Color(0.06f, 0.02f, 0f, 0.9f);
                shadow.effectDistance = new Vector2(2f, -2.5f);
            }
            PlayButtonSound(playBtn);
            homePlay = playBtn;
            homePlayGroup = playBtn.gameObject.AddComponent<CanvasGroup>();
            homePlayGroup.alpha = bladeRoot != null ? 1f - Mathf.Clamp01(bladeTravelP * 340f / 80f) : 1f;

            var chip = MenuKit.Btn("NavAI Opponent", footer, "", () => ShowPage(Page.Opponent), 18, new Color32(10, 12, 28, 220));
            MenuKit.Flat(chip);
            if (page == Page.Home) SetFooterArt(chip, ArtSlots.Sprite("home/opponent"));
            chip.GetComponent<RectTransform>().Place(-770, -470, 340, 80);
            var portrait = new AiPortrait(chip.transform, 62, "ChipPortrait",
                page == Page.Home ? ArtSlots.Sprite("emblem") : null);
            portrait.Root.anchoredPosition = new Vector2(-128, 0);
            portrait.Show(AiSetup.Avatar, null);
            portrait.Frame(AiSetup.Border);
            var who = UIKit.Label("Who", chip.transform, "vs  " + AiSetup.Name + "\n<size=15><color=#A0A2C0>" + AiSetup.Label(AiSetup.Profile) +
                " difficulty  ·  change</color></size>", 20, Theme.Text, TextAnchor.MiddleLeft);
            who.supportRichText = true;
            who.rectTransform.Place(40, 0, 240, 64);
        }

        static void SetFooterArt(Button button, Sprite art)
        {
            if (art == null) return;
            var image = button.GetComponent<Image>();
            image.type = Image.Type.Simple;
            image.sprite = art;
            image.color = Color.white;
        }

        /// <summary>The Home page's event tiles: pick the kind of game, then open battle setup.</summary>
        void PlayMode(string mode)
        {
            if (decks == null) return;
            ForgetSetup();              // Home's duels are never ranked, and always two players
            setupQueueName = mode == "random" ? "Random Duel" : null;
            if (mode == "random")
            {
                var ready = decks.OfType<JObject>().Where(d => IsMine(d) && Missing(d) == 0).ToList();
                if (ready.Count == 0)
                {
                    toast("Pick your starter deck first.", Theme.Ember);
                    ShowPage(Page.Decks);
                    return;
                }
                PlayerPrefs.SetString(PrefPlayDeck, ready[UnityEngine.Random.Range(0, ready.Count)].Value<string>("id"));
            }
            else
            {
                bool sixty = mode == "sixty";
                var cur = Find(PlayDeckId);
                if (cur == null || IsConstructed(cur) != sixty)
                {
                    var pick = Profile.Data.RecentDecks.Select(Find).FirstOrDefault(d => IsMine(d) && Missing(d) == 0 && IsConstructed(d) == sixty)
                               ?? decks.OfType<JObject>().FirstOrDefault(d => IsMine(d) && Missing(d) == 0 && IsConstructed(d) == sixty);
                    if (pick == null)
                    {
                        toast(sixty ? "You have no 60-card deck ready yet. Build one on the Decks page." : "You have no Commander deck ready yet. Pick a starter on the Decks page.", Theme.Ember);
                        ShowPage(Page.Decks);
                        return;
                    }
                    PlayerPrefs.SetString(PrefPlayDeck, pick.Value<string>("id"));
                }
            }
            PlayerPrefs.Save();
            OpenBattleSetup();
        }

        /// <summary>Runs an action from the catalog: "route:Packs", "play:commander", "url:https://...".</summary>
        void RunAction(string action)
        {
            if (string.IsNullOrEmpty(action)) return;
            int i = action.IndexOf(':');
            string kind = i < 0 ? action : action.Substring(0, i), arg = i < 0 ? "" : action.Substring(i + 1);
            if (kind == "route")
            {
                Page p;
                if (Enum.TryParse(arg, out p)) ShowPage(p);
            }
            else if (kind == "play") PlayMode(arg);
            else if (kind == "inbox") OpenInbox();
        }

        // ================================================================== overlays: options, settings, about

        RectTransform LayerWindow(RectTransform l, string name, float w, float h, string heading)
        {
            var win = MenuKit.Window(name, l);
            win.Place(0, 0, w, h);
            MenuKit.FadeIn(win, 0.14f, 8f);
            var back = MenuKit.IconBtn("Back", win, "back", () => layers.Pop(), 46);
            back.GetComponent<RectTransform>().Place(-w / 2 + 50, h / 2 - 46, 46, 46);
            MenuKit.Heading(win, heading, -w / 2 + 90, h / 2 - 46, w - 200, 36);
            return win;
        }

        void OpenOptions()
        {
            if (tip != null) tip.Hide();
            OptionsOpenSound();
            var l = layers.Push("Options");
            var win = LayerWindow(l, "OptionsWindow", 560, 700, "Options");
            string[] names = { "Settings", "Battlefield", "Menu background", "AI Opponent", "About", "Quit" };
            Action[] acts =
            {
                OpenSettings,
                () => { layers.Clear(); OpenBattlefields(); },
                () => { layers.Clear(); OpenWallpapers(); },
                () => { layers.Clear(); ShowPage(Page.Opponent); },
                OpenAbout,
                ConfirmQuit,
            };
            for (int i = 0; i < names.Length; i++)
            {
                var b = MenuKit.Btn("Option" + names[i].Replace(" ", ""), win, names[i], acts[i], 24, null, i == 0);
                b.GetComponent<RectTransform>().Place(0, 190 - i * 84, 400, 66);
                OptionSound(b, i, names[i] == "Quit");
            }
            var free = UIKit.Label("Free", win, "Free forever  ·  Fan-made  ·  No purchases", 16, Theme.TextDim);
            free.rectTransform.Place(0, -320, 500, 26);
        }

        void OpenSettings()
        {
            var l = layers.Push("SettingsLayer", 0.75f);
            var win = LayerWindow(l, "Settings", 1780, 980, "Settings");
            var body = UIKit.Rect("Body", win);
            body.Place(0, -30, 1660, 800);
            SettingsView.Build(body, toast, () => { layers.Pop(); OpenSettings(); }, () => { layers.Clear(); OpenBattlefields(); }, false);
            var wall = MenuKit.Btn("MenuBackground", win, "Menu background", () => { layers.Clear(); OpenWallpapers(); }, 20);
            wall.GetComponent<RectTransform>().Place(560, 444, 260, 52);
            // resets live under Debug (MainMenuDebug.cs), each behind an "are you sure?"
            var debug = MenuKit.Btn("OpenDebug", win, "Debug", OpenDebug, 18);
            debug.GetComponent<RectTransform>().Place(340, 444, 160, 52);
        }

        void OpenAbout()
        {
            var l = layers.Push("AboutLayer", 0.75f);
            var panel = LayerWindow(l, "AboutPanel", 1500, 860, "About Battle for the Planes");
            string body =
                "A free, open-source, fan-made Commander game. You play against a computer opponent on a 3D battlefield.\n\n" +
                "<b>Free forever.</b> No purchases, no ads, no paid extras of any kind. Coins are earned by playing and buy everything in the Store.\n\n" +
                "<b>Rules engine:</b> Forge, licensed GPL-3.0. It knows the rules of 30,000+ cards and brings the AI opponent. It runs as its own program beside the game.\n" +
                "<b>Card images:</b> downloaded while you play from Scryfall. They are not included with the game.\n" +
                "<b>Ready-made decks:</b> the Commander precon lists that come with Forge, played by the AI opponents.\n" +
                "<b>Battlefields, menus and interface art:</b> original work made for this game.\n" +
                "<b>Fonts:</b> Cinzel and Alegreya Sans, both under the SIL Open Font License.\n\n" +
                "<color=#DEB868><b>Fan Content notice</b></color>\n" + PlanesApp.Disclaimer;
            var t = UIKit.Label("Body", panel, body, 23, Theme.Text, TextAnchor.UpperLeft);
            t.supportRichText = true;
            t.lineSpacing = 1.08f;
            t.rectTransform.Place(0, 20, 1400, 640);
            MenuKit.Divider(panel, 0, -300, 1400);
            LinkButton(panel, "Forge on GitHub", "https://github.com/Card-Forge/forge", -560, 280);
            LinkButton(panel, "Scryfall", "https://scryfall.com", -280, 240);
            LinkButton(panel, "Fan Content Policy", "https://company.wizards.com/en/legal/fancontentpolicy", 10, 300);
            LinkButton(panel, "Font license (OFL)", "https://openfontlicense.org", 330, 300);
            var ver = UIKit.Label("Version", panel, "Version " + Application.version + "  ·  Unity " + Application.unityVersion, 16, Theme.TextDim, TextAnchor.MiddleRight);
            ver.rectTransform.Place(500, -330, 400, 24);
        }

        void LinkButton(Transform parent, string text, string url, float x, float w)
        {
            var b = MenuKit.Btn("Link" + text, parent, text, () =>
            {
                Application.OpenURL(url);
                toast("Opening " + url, Theme.TextDim);
            }, 20);
            b.GetComponent<RectTransform>().Place(x, -376, w, 52);
        }

        /// <summary>The menu's wallpaper: Random, Rotating or Static, and the folder it comes from.</summary>
        void OpenWallpapers()
        {
            ClearOverlay();
            WallpaperPicker.Open(overlay, () => ShowPage(page));
        }

        // ================================================================== inbox

        int openMessage = -1;

        void OpenInbox()
        {
            if (tip != null) tip.Hide();
            if (layers.IsOpen("Inbox")) return;
            var l = layers.Push("Inbox", 0.45f);
            FillInbox(l, 1f);
        }

        void FillInbox(RectTransform l, float scrollPos)
        {
            var drawer = UIKit.Rect("Drawer", l);
            drawer.anchorMin = new Vector2(1, 0);
            drawer.anchorMax = new Vector2(1, 1);
            drawer.pivot = new Vector2(1, 0.5f);
            drawer.anchoredPosition = Vector2.zero;
            drawer.sizeDelta = new Vector2(540, 0);
            var art = new ArtSlot("Art", drawer, "frame/drawer", new Color32(10, 12, 28, 248), "", false);
            art.Root.Fill();
            var shield = art.Root.gameObject.AddComponent<Image>(); // clicks on the drawer don't reach the veil
            shield.color = new Color(0, 0, 0, 0.001f);
            var text = UIKit.Rect("Text", drawer).Fill();
            var close = MenuKit.IconBtn("CloseInbox", drawer, "close", () => layers.Pop(), 46);
            var crt = close.GetComponent<RectTransform>();
            crt.anchorMin = crt.anchorMax = new Vector2(0, 1);
            crt.anchoredPosition = new Vector2(-34, -40);
            var head = UIKit.Title("Heading", text, "Inbox", 30, Theme.Brass, TextAnchor.MiddleLeft);
            head.rectTransform.anchorMin = head.rectTransform.anchorMax = new Vector2(0.5f, 1);
            head.rectTransform.anchoredPosition = new Vector2(0, -44);
            head.rectTransform.sizeDelta = new Vector2(480, 44);

            ScrollRect scroll;
            var list = UIKit.ScrollList("Messages", drawer, out scroll);
            var lrt = (RectTransform)list.parent.parent;
            lrt.anchorMin = new Vector2(0, 0);
            lrt.anchorMax = new Vector2(1, 1);
            lrt.offsetMin = new Vector2(16, 16);
            lrt.offsetMax = new Vector2(-16, -84);
            var msgs = Profile.Data.Inbox;
            if (msgs.Count == 0)
            {
                var none = UIKit.Label("Empty", list, "No messages.", 20, Theme.TextDim);
                UIKit.Height(none, 60);
            }
            foreach (var m in msgs)
            {
                var msg = m;
                bool open = m.Id == openMessage;
                bool unclaimed = m.HasRewards && !m.Claimed;
                var row = MenuKit.RoundPanel("Message" + m.Id, list, open ? MenuKit.CardHover : MenuKit.Card);
                float h = open ? 120 + Mathf.Ceil((m.Body ?? "").Length / 52f) * 24 + (m.HasRewards ? m.Rewards.Count * 38 + 70 : 0) : 74;
                UIKit.Height(row, h);
                var b = row.gameObject.AddComponent<Button>();
                b.transition = Selectable.Transition.None;
                b.onClick.AddListener(() =>
                {
                    openMessage = open ? -1 : msg.Id;
                    Profile.MarkRead(msg);
                    float pos = scroll.verticalNormalizedPosition;
                    var top = layers.Replace("Inbox", 0.45f);
                    FillInbox(top, pos);
                });
                MenuKit.PassScroll(row, scroll);
                var dot = UIKit.Panel("Unread", row.transform, unclaimed ? Theme.Ember : Theme.Aether, Theme.Round);
                dot.raycastTarget = false;
                dot.rectTransform.anchorMin = dot.rectTransform.anchorMax = new Vector2(0, 1);
                dot.rectTransform.anchoredPosition = new Vector2(18, -26);
                dot.rectTransform.sizeDelta = new Vector2(12, 12);
                dot.gameObject.SetActive(!m.Read || unclaimed);
                var title = UIKit.Label("Title", row.transform, m.Title, 20, m.Read && !unclaimed ? Theme.TextDim : Theme.Text, TextAnchor.UpperLeft, FontStyle.Bold);
                title.rectTransform.anchorMin = new Vector2(0, 1); title.rectTransform.anchorMax = new Vector2(1, 1);
                title.rectTransform.pivot = new Vector2(0.5f, 1);
                title.rectTransform.offsetMin = new Vector2(36, 0); title.rectTransform.offsetMax = new Vector2(-16, 0);
                title.rectTransform.anchoredPosition = new Vector2(10, -12);
                title.rectTransform.sizeDelta = new Vector2(-52, 28);
                var date = UIKit.Label("Date", row.transform, m.Date + (m.HasRewards ? (m.Claimed ? "  ·  claimed" : "  ·  gift inside") : ""), 15, Theme.TextDim, TextAnchor.UpperLeft);
                date.rectTransform.anchorMin = new Vector2(0, 1); date.rectTransform.anchorMax = new Vector2(1, 1);
                date.rectTransform.pivot = new Vector2(0.5f, 1);
                date.rectTransform.anchoredPosition = new Vector2(10, -40);
                date.rectTransform.sizeDelta = new Vector2(-52, 22);
                if (!open) continue;
                var body = UIKit.Label("Body", row.transform, m.Body, 18, Theme.Text, TextAnchor.UpperLeft);
                body.rectTransform.anchorMin = new Vector2(0, 1); body.rectTransform.anchorMax = new Vector2(1, 1);
                body.rectTransform.pivot = new Vector2(0.5f, 1);
                body.rectTransform.anchoredPosition = new Vector2(10, -70);
                body.rectTransform.sizeDelta = new Vector2(-52, Mathf.Ceil((m.Body ?? "").Length / 52f) * 24 + 10);
                if (!m.HasRewards) continue;
                float y = -h + 60 + m.Rewards.Count * 38;
                foreach (var r in m.Rewards.OfType<JObject>())
                {
                    var chip = MetaUI.RewardChip(row.transform, r, 440);
                    chip.anchorMin = chip.anchorMax = new Vector2(0.5f, 1);
                    chip.anchoredPosition = new Vector2(0, y);
                    y -= 38;
                }
                if (!m.Claimed)
                {
                    var claim = MenuKit.Btn("Claim", row.transform, "Claim", () =>
                    {
                        var got = Profile.Claim(msg);
                        toast("Claimed: " + string.Join(", ", got), Theme.Brass);
                        var top = layers.Replace("Inbox", 0.45f);
                        FillInbox(top, scroll.verticalNormalizedPosition);
                    }, 20, null, true);
                    var crt2 = claim.GetComponent<RectTransform>();
                    crt2.anchorMin = crt2.anchorMax = new Vector2(0.5f, 0);
                    crt2.anchoredPosition = new Vector2(0, 34);
                    crt2.sizeDelta = new Vector2(200, 48);
                }
            }
            scroll.verticalNormalizedPosition = scrollPos;
        }
    }
}
