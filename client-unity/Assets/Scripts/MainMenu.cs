// Battle for the Planes - the main menu: Home, Decks, Settings and About pages, the Play button and
// the battle setup window. PlanesApp creates it once the rules engine is connected and passes it the
// engine's deck messages. Everything here is built from code; no scenes or prefabs needed.
//
// Layout: a navigation rail on the left and the page beside it, over a full-screen picture of one of
// the game's battlefields (a different one for each page).
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Planes
{
    public class MainMenu
    {
        enum Page { Home, Decks, Settings, About }
        enum Opponent { Random, Mirror, Chosen }

        // ----- saved between sessions (Unity PlayerPrefs)
        const string PrefPlayDeck = "planes.playDeck", PrefOppMode = "planes.oppMode", PrefOppDeck = "planes.oppDeck",
                     PrefWins = "planes.wins", PrefLosses = "planes.losses", PrefLast = "planes.lastGame";

        readonly RectTransform layer;
        readonly Action<object> send;
        readonly Action<string, Color> toast;

        JArray decks;
        Page page = Page.Home;
        RectTransform pageHolder, content, overlay;
        Backdrop backdrop;
        readonly Dictionary<Page, Button> navButtons = new Dictionary<Page, Button>();
        Text playSub;
        int tipIndex;

        // Decks page state
        string selectedId;
        string search = "";
        string sourceFilter = "all"; // all | custom | precon
        readonly HashSet<char> colorFilter = new HashSet<char>();
        readonly Dictionary<char, Image> filterGems = new Dictionary<char, Image>();
        RectTransform grid;
        Text countLabel, selectedLabel;
        Button useBtn, viewBtn, cloneBtn, deleteBtn, exportBtn;

        // deck viewer / editor
        RectTransform editor;
        string editorId;           // deck being shown (null = new deck)
        bool editing;
        JObject editorDeck;
        InputField nameInput, textInput;
        Text editorStatus;
        RawImage editorArt;
        RectTransform cardList, editorGems;
        Button saveBtn;
        string pendingClipboardDeck; // export: copy once the list arrives

        // battle setup
        Button startBtn;
        Text startStatus;

        public bool StartingGame { get; private set; }

        public MainMenu(RectTransform layer, Action<object> send, Action<string, Color> toast)
        {
            this.layer = layer;
            this.send = send;
            this.toast = toast;
        }

        // ================================================================== public entry points

        public void SetDecks(JArray list)
        {
            bool first = decks == null;
            decks = list;
            if (!string.IsNullOrEmpty(PlayDeckId) && Find(PlayDeckId) == null) PlayerPrefs.DeleteKey(PrefPlayDeck);
            if (selectedId != null && Find(selectedId) == null) selectedId = null;
            if (first || pageHolder == null) Show();
            else if (page == Page.Decks) { RebuildGrid(); UpdateActions(); }
            else if (page == Page.Home && editor == null) ShowPage(Page.Home);
            UpdatePlaySub();
        }

        /// <summary>Builds the whole menu again, on the current page (after a game, for example).</summary>
        public void Show()
        {
            StartingGame = false;
            layer.gameObject.SetActive(true);
            UIKit.Clear(layer);
            navButtons.Clear();
            editor = null;
            MenuWallpapers.BeginVisit(); // Random mode: a new picture each time the menu opens
            BuildFrame();
            ShowPage(page);
        }

        /// <summary>Messages from the engine about decks.</summary>
        public void OnMessage(JObject msg)
        {
            switch (msg.Value<string>("type"))
            {
                case "deck":
                {
                    var d = (JObject)msg["deck"];
                    if (pendingClipboardDeck != null && d.Value<string>("id") == pendingClipboardDeck)
                    {
                        GUIUtility.systemCopyBuffer = d.Value<string>("text");
                        toast("Decklist copied. Paste it anywhere with Ctrl+V.", Theme.Aether);
                        pendingClipboardDeck = null;
                    }
                    if (editor != null && d.Value<string>("id") == editorId) FillEditor(d);
                    break;
                }
                case "deck_saved":
                {
                    var d = (JObject)msg["deck"];
                    string id = d.Value<string>("id");
                    selectedId = id;
                    var warnings = msg["warnings"] as JArray;
                    string extra = warnings != null && warnings.Count > 0 ? " (" + warnings.Count + " note" + (warnings.Count > 1 ? "s" : "") + ")" : "";
                    toast("Saved \"" + d.Value<string>("name") + "\"" + extra, Theme.Aether);
                    if (editor != null)
                    {
                        editorId = id;
                        editing = false;
                        BuildEditorBody();
                        FillEditor(d);
                        if (warnings != null && warnings.Count > 0)
                            SetEditorStatus(string.Join("\n", warnings.Select(w => (string)w)), Theme.Ember);
                    }
                    break;
                }
                case "deck_deleted":
                    toast("Deck deleted.", Theme.TextDim);
                    break;
                case "deck_error":
                {
                    string text = msg.Value<string>("message");
                    var warnings = msg["warnings"] as JArray;
                    if (warnings != null && warnings.Count > 0) text += "\n" + string.Join("\n", warnings.Select(w => (string)w));
                    if (editor != null) SetEditorStatus(text, Theme.Danger);
                    else toast(text, Theme.Danger);
                    if (saveBtn != null) saveBtn.interactable = true;
                    break;
                }
            }
        }

        public void RecordResult(bool won, string deckName)
        {
            PlayerPrefs.SetInt(won ? PrefWins : PrefLosses, PlayerPrefs.GetInt(won ? PrefWins : PrefLosses) + 1);
            PlayerPrefs.SetString(PrefLast, (won ? "Victory" : "Defeat") + (string.IsNullOrEmpty(deckName) ? "" : " with " + DisplayName(deckName)));
            PlayerPrefs.Save();
        }

        /// <summary>Opens the battle setup window (used by "Play again" after a game).</summary>
        public void OpenPlay()
        {
            if (pageHolder != null) OpenBattleSetup();
        }

        /// <summary>The engine reported a game is starting or failed to start.</summary>
        public void SetStartStatus(string text)
        {
            if (startStatus != null) startStatus.text = text;
        }

        // ================================================================== deck data helpers

        string PlayDeckId { get { return PlayerPrefs.GetString(PrefPlayDeck, ""); } }

        JObject Find(string id)
        {
            if (decks == null || string.IsNullOrEmpty(id)) return null;
            return decks.OfType<JObject>().FirstOrDefault(d => d.Value<string>("id") == id);
        }

        static bool IsMine(JObject d) { return d != null && d.Value<string>("source") == "custom"; }

        /// <summary>"Abzan Armor [TDC] [2025]" becomes "Abzan Armor".</summary>
        public static string DisplayName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            int i = name.IndexOf(" [", StringComparison.Ordinal);
            return i > 0 && name.EndsWith("]") ? name.Substring(0, i) : name;
        }

        /// <summary>"Abzan Armor [TDC] [2025]" gives "TDC  ·  2025".</summary>
        static string NameTags(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            int i = name.IndexOf(" [", StringComparison.Ordinal);
            if (i < 0 || !name.EndsWith("]")) return "";
            return name.Substring(i + 1).Replace("] [", "  ·  ").Trim('[', ']');
        }

        static string Commanders(JObject d)
        {
            var a = d != null ? d["commanders"] as JArray : null;
            return a != null && a.Count > 0 ? string.Join(" & ", a.Select(c => (string)c)) : "No commander";
        }

        // ================================================================== frame: backdrop, rail, pages

        static string BackdropFor(Page p)
        {
            switch (p)
            {
                case Page.Decks: return "decks";
                case Page.Settings: return "settings";
                case Page.About: return "about";
                default: return "home";
            }
        }

        void BuildFrame()
        {
            backdrop = Backdrop.Create(layer, BackdropFor(page), 0.42f, true);
            backdrop.OnCreditClick(OpenWallpapers);

            // Navigation rail (left): full screen height even when the window is taller than 16:9.
            var rail = UIKit.Panel("Rail", layer, MenuKit.Rail);
            var railRt = rail.rectTransform;
            railRt.anchorMin = new Vector2(0.5f, 0);
            railRt.anchorMax = new Vector2(0.5f, 1);
            railRt.pivot = new Vector2(0.5f, 0.5f);
            railRt.anchoredPosition = new Vector2(-830, 0);
            railRt.sizeDelta = new Vector2(260, 0);
            var edge = UIKit.Panel("RailEdge", rail.transform, new Color(Theme.Brass.r, Theme.Brass.g, Theme.Brass.b, 0.55f));
            edge.raycastTarget = false;
            edge.rectTransform.anchorMin = new Vector2(1, 0);
            edge.rectTransform.anchorMax = new Vector2(1, 1);
            edge.rectTransform.anchoredPosition = new Vector2(-1, 0);
            edge.rectTransform.sizeDelta = new Vector2(2, 0);

            var glow = UIKit.Panel("EmblemGlow", rail.transform, new Color(Theme.Aether.r, Theme.Aether.g, Theme.Aether.b, 0.20f), Skin.Sprite("glow"));
            glow.raycastTarget = false;
            glow.rectTransform.Place(0, 410, 300, 300);
            var emblem = UIKit.Panel("Emblem", rail.transform, Color.white, Skin.Sprite("emblem"));
            emblem.raycastTarget = false;
            emblem.preserveAspect = true;
            emblem.rectTransform.Place(0, 410, 170, 170);
            var mark1 = UIKit.Title("Wordmark1", rail.transform, "BATTLE", 32, Theme.Brass);
            mark1.rectTransform.Place(0, 296, 250, 40);
            var mark2 = UIKit.Label("Wordmark2", rail.transform, "for the", 18, Theme.Aether, TextAnchor.MiddleCenter, FontStyle.Italic);
            mark2.rectTransform.Place(0, 266, 250, 24);
            var mark3 = UIKit.Title("Wordmark3", rail.transform, "PLANES", 32, Theme.Brass);
            mark3.rectTransform.Place(0, 236, 250, 40);
            MenuKit.Divider(rail.transform, 0, 200, 220);

            NavItem(rail.transform, Page.Home, "Home", "home", 140);
            NavItem(rail.transform, Page.Decks, "Decks", "decks", 68);
            NavItem(rail.transform, Page.Settings, "Settings", "settings", -4);
            NavItem(rail.transform, Page.About, "About", "about", -76);

            var quit = RailButton(rail.transform, "Quit", "quit", ConfirmQuit);
            quit.GetComponent<RectTransform>().Place(0, -410, 236, 58);
            var free = UIKit.Label("Free", rail.transform, "Free forever  ·  Fan-made", 15, Theme.TextDim);
            free.rectTransform.Place(0, -486, 250, 30);

            // The page, and the layer for pop-ups (battle setup, deck viewer, dialogs).
            pageHolder = UIKit.Rect("Pages", layer);
            pageHolder.Place(130, 0, 1660, 1080);
            overlay = UIKit.Rect("MenuOverlay", layer).Fill();
        }

        Button RailButton(Transform rail, string text, string icon, Action onClick)
        {
            var b = MenuKit.Btn("Nav" + text, rail, text, onClick, 24, new Color(0, 0, 0, 0));
            var t = b.GetComponentInChildren<Text>();
            t.alignment = TextAnchor.MiddleLeft;
            t.rectTransform.Fill(0);
            t.rectTransform.offsetMin = new Vector2(78, 0);
            var ic = UIKit.Icon("Icon", b.transform, icon, Theme.TextDim, 30);
            ic.rectTransform.Place(-80, 0, 30, 30);
            // a faint highlight under the mouse (the selected page keeps its own, stronger one)
            var img = b.GetComponent<Image>();
            MenuKit.OnHover(b, () => { if (img != null && img.color.a < 0.5f) img.color = new Color32(40, 46, 92, 130); },
                               () => { if (img != null && img.color.a < 0.9f) img.color = new Color(0, 0, 0, 0); });
            return b;
        }

        void NavItem(Transform rail, Page p, string text, string icon, float y)
        {
            var b = RailButton(rail, text, icon, () => ShowPage(p));
            b.GetComponent<RectTransform>().Place(0, y, 236, 62);
            var mark = UIKit.Panel("Marker", b.transform, Theme.Brass);
            mark.rectTransform.Place(-114, 0, 5, 38);
            mark.raycastTarget = false;
            navButtons[p] = b;
        }

        void UpdateNav()
        {
            foreach (var kv in navButtons)
            {
                bool on = kv.Key == page;
                kv.Value.GetComponent<Image>().color = on ? (Color)new Color32(40, 46, 92, 235) : new Color(0, 0, 0, 0);
                kv.Value.transform.Find("Marker").gameObject.SetActive(on);
                kv.Value.transform.Find("Icon").GetComponent<Image>().color = on ? Theme.Brass : Theme.TextDim;
                kv.Value.GetComponentInChildren<Text>().color = on ? Theme.Brass : Theme.Text;
            }
        }

        void UpdatePlaySub()
        {
            if (playSub == null) return;
            var d = Find(PlayDeckId);
            playSub.text = "Commander Duel  ·  " + (d != null ? DisplayName(d.Value<string>("name")) : "random deck");
        }

        void ShowPage(Page p)
        {
            page = p;
            if (pageHolder == null) return;
            UIKit.Clear(pageHolder);
            UIKit.Clear(overlay);
            editor = null;
            grid = null;
            playSub = null;
            useBtn = null;
            startBtn = null;
            startStatus = null;
            content = UIKit.Rect(p.ToString(), pageHolder).Fill();
            UpdateNav();
            if (backdrop != null) backdrop.ShowMenu(BackdropFor(p), p == Page.Home ? 0.34f : 0.50f);
            switch (p)
            {
                case Page.Home: BuildHome(); break;
                case Page.Decks: BuildDecks(); break;
                case Page.Settings: BuildSettings(); break;
                case Page.About: BuildAbout(); break;
            }
            MenuKit.FadeIn(content, 0.20f, 12f);
        }

        /// <summary>A small all-caps caption above a block ("YOUR DECK").</summary>
        static Text Caption(Transform parent, string text, float x, float y, float width)
        {
            var t = UIKit.Label("Caption", parent, text, 16, Theme.Brass, TextAnchor.MiddleLeft, FontStyle.Bold);
            t.rectTransform.Place(x + width / 2, y, width, 24);
            return t;
        }

        // ================================================================== Home

        static readonly string[] Tips =
        {
            "In a game, hover a card to see it large. Glowing cards can be played.",
            "Have a list from another site? Use Import on the Decks page and paste it in.",
            "Clone any ready-made deck to make your own version, then edit its list.",
            "Press Esc during a game for the pause menu: settings, battlefield and concede.",
            "Each battlefield lights the cards its own way. Try a few and keep your favorite.",
            "Card pictures download once and are kept on your PC, so later games start faster.",
        };

        void BuildHome()
        {
            MenuKit.Heading(content, "Ready for battle?", -790, 468, 1000, 44);
            var sub = UIKit.Label("SubHeading", content, "Pick a deck, choose a battlefield, and take on the AI in a game of Commander.", 22, Theme.Text, TextAnchor.MiddleLeft);
            sub.rectTransform.Place(-290, 422, 1000, 30);
            MenuKit.Shadowed(sub);

            if (decks == null)
            {
                var wait = UIKit.Label("Loading", content, "Loading decks...", 28, Theme.Text);
                wait.rectTransform.Place(0, 0, 800, 60);
                return;
            }

            // ---- featured deck: the one Play will use
            var d = Find(PlayDeckId);
            var hero = MenuKit.Window("Hero", content);
            hero.Place(-250, 80, 1080, 620);
            var mask = UIKit.Rect("ArtMask", hero).Fill(14);
            mask.gameObject.AddComponent<RectMask2D>();
            var art = MenuKit.Art("Art", mask);
            art.rectTransform.Fill();
            var scrim = UIKit.Panel("Scrim", mask, new Color(0.02f, 0.02f, 0.07f, 0.94f), MenuKit.FadeUp);
            scrim.rectTransform.anchorMin = new Vector2(0, 0);
            scrim.rectTransform.anchorMax = new Vector2(1, 0);
            scrim.rectTransform.pivot = new Vector2(0.5f, 0);
            scrim.rectTransform.anchoredPosition = Vector2.zero;
            scrim.rectTransform.sizeDelta = new Vector2(0, 340);
            scrim.raycastTarget = false;
            MenuKit.Badge(hero, "YOUR DECK", new Color(Theme.Brass.r, Theme.Brass.g, Theme.Brass.b, 0.96f), new Color32(30, 22, 10, 255), -430, 272, 150)
                .rectTransform.sizeDelta = new Vector2(150, 34);

            string title = d != null ? DisplayName(d.Value<string>("name")) : "Random deck";
            string line2 = d != null ? Commanders(d) : "A different ready-made deck each game. Choose one on the Decks page.";
            var name = UIKit.Title("DeckName", hero, title, 46, Theme.Text, TextAnchor.MiddleLeft);
            name.rectTransform.Place(-110, -150, 800, 62);
            name.horizontalOverflow = HorizontalWrapMode.Overflow;
            MenuKit.Shadowed(name, 0.95f);
            var cmd = UIKit.Label("Commander", hero, line2, 24, Theme.Aether, TextAnchor.MiddleLeft);
            cmd.rectTransform.Place(-110, -202, 800, 34);
            MenuKit.Shadowed(cmd);
            if (d != null)
            {
                MenuKit.LoadArt(art, d.Value<string>("artCard"), d.Value<string>("artSet"), "art_crop", 1f, 0.65f, true);
                var gems = MenuKit.Gems(hero, d.Value<string>("colors"), 0, -252, 30);
                gems.anchoredPosition = new Vector2(-510 + gems.sizeDelta.x / 2, -252); // left-aligned with the name
                var info = UIKit.Label("Info", hero, d.Value<int>("cards") + " cards" +
                    (IsMine(d) ? "  ·  your deck" : "  ·  " + NameTags(d.Value<string>("name"))), 18, Theme.TextDim, TextAnchor.MiddleLeft);
                info.rectTransform.Place(-510 + gems.sizeDelta.x + 16 + 280, -252, 560, 28);
            }
            else
            {
                // no deck chosen: the game's emblem stands in for the art
                var em = UIKit.Panel("Emblem", mask, new Color(1, 1, 1, 0.5f), Skin.Sprite("emblem"));
                em.raycastTarget = false;
                em.preserveAspect = true;
                em.rectTransform.Place(0, 60, 360, 360);
            }
            var change = MenuKit.Btn("ChangeDeck", hero, "Change deck", () => ShowPage(Page.Decks), 22);
            change.GetComponent<RectTransform>().Place(400, -238, 210, 56);
            if (d != null)
            {
                var view = MenuKit.Btn("ViewDeck", hero, "View list", () => OpenEditor(d.Value<string>("id"), false), 22);
                view.GetComponent<RectTransform>().Place(400, -172, 210, 56);
            }

            // ---- Play
            var playBtn = MenuKit.Btn("Play", content, "", OpenBattleSetup, 46, null, true);
            playBtn.GetComponent<RectTransform>().Place(-250, -330, 640, 120);
            var label = playBtn.GetComponentInChildren<Text>();
            label.font = Theme.FontTitle;
            label.text = "PLAY";
            label.rectTransform.Place(0, 16, 600, 60);
            var playIcon = UIKit.Icon("Icon", playBtn.transform, "swords", new Color(1, 1, 1, 0.9f), 54);
            playIcon.rectTransform.Place(-230, 0, 54, 54);
            playSub = UIKit.Label("PlaySub", playBtn.transform, "", 19, new Color(0.88f, 1f, 0.97f, 0.95f));
            playSub.rectTransform.Place(0, -30, 600, 26);
            UpdatePlaySub();

            // ---- a tip that changes when clicked
            var tip = MenuKit.RoundPanel("Tip", content, new Color32(10, 12, 28, 200));
            tip.rectTransform.Place(-250, -452, 1080, 56);
            var tipText = UIKit.Label("Text", tip.transform, "", 19, Theme.Text, TextAnchor.MiddleLeft);
            tipText.supportRichText = true;
            tipText.rectTransform.Place(-20, 0, 960, 40);
            tipIndex = UnityEngine.Random.Range(0, Tips.Length);
            Action showTip = () => tipText.text = "<color=#DEB868><b>TIP</b></color>    " + Tips[tipIndex % Tips.Length];
            showTip();
            var next = MenuKit.IconBtn("NextTip", tip.transform, "play", () => { tipIndex++; showTip(); }, 40);
            next.GetComponent<RectTransform>().Place(506, 0, 40, 40);

            // ---- right column: battlefield and record
            var field = MenuKit.Window("Battlefield", content);
            field.Place(555, 222, 470, 336);
            Caption(field, "BATTLEFIELD", -205, 136, 300);
            var cur = Playmats.Current;
            var pic = UIKit.Panel("Picture", field, new Color32(8, 10, 24, 255));
            pic.rectTransform.Place(0, 4, 416, 234);
            var picBtn = pic.gameObject.AddComponent<Button>();
            picBtn.transition = Selectable.Transition.None;
            picBtn.onClick.AddListener(OpenBattlefields);
            var thumb = MenuKit.Art("Art", pic.transform);
            thumb.rectTransform.Fill();
            MenuKit.Cover(thumb, Playmats.Thumbnail(cur));
            MenuKit.Frame(pic.transform);
            var fieldName = UIKit.Title("Name", field, cur.Name, 21, Theme.Text, TextAnchor.MiddleLeft);
            fieldName.rectTransform.Place(-58, -138, 300, 30);
            var fieldBtn = MenuKit.Btn("Change", field, "Change", OpenBattlefields, 18);
            fieldBtn.GetComponent<RectTransform>().Place(148, -138, 120, 40);

            var rec = MenuKit.Window("Record", content);
            rec.Place(555, -178, 470, 424);
            Caption(rec, "YOUR RECORD AGAINST THE AI", -205, 178, 400);
            int wins = PlayerPrefs.GetInt(PrefWins), losses = PlayerPrefs.GetInt(PrefLosses);
            int total = wins + losses;
            Stat(rec, -138, 88, wins.ToString(), "wins", Theme.Aether);
            Stat(rec, 0, 88, losses.ToString(), "losses", Theme.Danger);
            Stat(rec, 138, 88, total == 0 ? "-" : Mathf.RoundToInt(100f * wins / total) + "%", "win rate", Theme.Brass);
            var track = MenuKit.RoundPanel("Track", rec, new Color32(46, 50, 84, 255));
            track.rectTransform.Place(0, -2, 410, 10);
            track.raycastTarget = false;
            if (total > 0 && wins > 0)
            {
                var fill = MenuKit.RoundPanel("Fill", track.transform, Theme.Aether);
                fill.raycastTarget = false;
                fill.rectTransform.anchorMin = new Vector2(0, 0);
                fill.rectTransform.anchorMax = new Vector2(Mathf.Max(0.04f, (float)wins / total), 1);
                fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero;
            }
            var last = UIKit.Label("Last", rec, "Last game:  " + PlayerPrefs.GetString(PrefLast, "none yet"), 18, Theme.Text, TextAnchor.MiddleLeft);
            last.rectTransform.Place(0, -42, 410, 28);
            MenuKit.Divider(rec, 0, -74, 410);
            int mine = decks.OfType<JObject>().Count(IsMine);
            var lib = UIKit.Label("Library", rec, (decks.Count - mine) + " ready-made Commander decks\n" +
                (mine == 0 ? "None of your own yet" : mine + (mine == 1 ? " deck of your own" : " decks of your own")), 18, Theme.TextDim, TextAnchor.MiddleLeft);
            lib.rectTransform.Place(0, -112, 410, 50);
            var browse = MenuKit.Btn("Browse", rec, "Browse decks", () => ShowPage(Page.Decks), 18);
            browse.GetComponent<RectTransform>().Place(0, -166, 230, 42);
        }

        static void Stat(Transform parent, float x, float y, string value, string label, Color color)
        {
            var v = UIKit.Title("Value", parent, value, 52, color);
            v.rectTransform.Place(x, y, 136, 66);
            var l = UIKit.Label("Label", parent, label, 17, Theme.TextDim);
            l.rectTransform.Place(x, y - 46, 136, 26);
        }

        // ================================================================== Decks

        void BuildDecks()
        {
            MenuKit.Heading(content, "Decks", -790, 468, 240, 44);

            var searchBox = MenuKit.Input("Search", content, "Search name or commander", 20);
            searchBox.GetComponent<RectTransform>().Place(-380, 468, 400, 52);
            searchBox.text = search;
            searchBox.onValueChanged.AddListener(v => { search = v ?? ""; RebuildGrid(); });
            var glass = UIKit.Icon("SearchIcon", searchBox.transform, "search", Theme.TextDim, 24);
            glass.rectTransform.Place(176, 0, 24, 24);

            string[] sources = { "all", "custom", "precon" };
            var seg = MenuKit.Segmented("Source", content, new[] { "All", "Mine", "Ready-made" }, Mathf.Max(0, Array.IndexOf(sources, sourceFilter)),
                i => { sourceFilter = sources[i]; RebuildGrid(); }, 400, 48, 19);
            seg.anchoredPosition = new Vector2(50, 468);

            string colors = "WUBRGC";
            filterGems.Clear();
            for (int i = 0; i < colors.Length; i++)
            {
                char c = colors[i];
                var g = UIKit.Panel("Filter" + c, content, MenuKit.GemColor(c), MenuKit.Gem);
                g.rectTransform.Place(310 + i * 52, 468, 44, 44);
                filterGems[c] = g;
                var b = g.gameObject.AddComponent<Button>();
                b.transition = Selectable.Transition.None;
                b.onClick.AddListener(() =>
                {
                    if (!colorFilter.Remove(c)) colorFilter.Add(c);
                    UpdateColorFilter();
                    RebuildGrid();
                });
            }
            UpdateColorFilter();

            countLabel = UIKit.Label("Count", content, "", 20, Theme.Text, TextAnchor.MiddleRight);
            countLabel.rectTransform.Place(700, 468, 180, 40);
            MenuKit.Shadowed(countLabel);

            ScrollRect scroll;
            grid = MenuKit.ScrollGrid("Grid", content, new Vector2(312, 236), new Vector2(18, 18), out scroll);
            ((RectTransform)scroll.transform).Place(0, 40, 1660, 770);

            // Action bar for the selected deck.
            var bar = MenuKit.Window("Actions", content);
            bar.Place(0, -428, 1660, 96);
            selectedLabel = UIKit.Label("Selected", bar, "", 22, Theme.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            selectedLabel.rectTransform.Place(-540, 0, 520, 60);
            ActionButton(bar, "Import", () => OpenEditor(null, true), -130, 130, false);
            exportBtn = ActionButton(bar, "Export", ExportSelected, 15, 130, false);
            cloneBtn = ActionButton(bar, "Clone", CloneSelected, 160, 130, false);
            deleteBtn = ActionButton(bar, "Delete", ConfirmDelete, 305, 130, false);
            viewBtn = ActionButton(bar, "View / Edit", () => OpenEditor(selectedId, false), 470, 170, false);
            useBtn = ActionButton(bar, "Use this deck", UseSelected, 690, 230, true);

            RebuildGrid();
            UpdateActions();
        }

        static Button ActionButton(Transform bar, string text, Action a, float x, float w, bool primary)
        {
            var b = MenuKit.Btn(text, bar, text, a, 20, null, primary);
            b.GetComponent<RectTransform>().Place(x, 0, w, 52);
            return b;
        }

        void UpdateColorFilter()
        {
            foreach (char c in "WUBRGC")
            {
                Image img;
                if (!filterGems.TryGetValue(c, out img) || img == null) continue;
                bool on = colorFilter.Contains(c);
                var col = MenuKit.GemColor(c);
                img.color = colorFilter.Count == 0 || on ? col : new Color(col.r, col.g, col.b, 0.3f);
                img.transform.localScale = on ? Vector3.one * 1.18f : Vector3.one;
            }
        }

        IEnumerable<JObject> FilteredDecks()
        {
            if (decks == null) yield break;
            string q = search.Trim().ToLowerInvariant();
            foreach (var d in decks.OfType<JObject>())
            {
                if (sourceFilter != "all" && d.Value<string>("source") != sourceFilter) continue;
                string colors = d.Value<string>("colors") ?? "";
                if (colorFilter.Count > 0)
                {
                    bool ok = colorFilter.All(c => c == 'C' ? colors.Length == 0 : colors.IndexOf(c) >= 0);
                    if (!ok) continue;
                }
                if (q.Length > 0)
                {
                    string hay = (d.Value<string>("name") + " " + Commanders(d)).ToLowerInvariant();
                    if (!hay.Contains(q)) continue;
                }
                yield return d;
            }
        }

        void RebuildGrid()
        {
            if (grid == null) return;
            UIKit.Clear(grid);
            var scroll = grid.GetComponentInParent<ScrollRect>();

            // First tile: make a new deck.
            var idle = new Color32(14, 17, 38, 225);
            var add = MenuKit.RoundPanel("NewDeck", grid, idle);
            var addBtn = add.gameObject.AddComponent<Button>();
            addBtn.transition = Selectable.Transition.None;
            addBtn.onClick.AddListener(() => OpenEditor(null, true));
            var plus = UIKit.Title("Plus", add.transform, "+", 110, Theme.Aether);
            plus.rectTransform.Place(0, 34, 200, 130);
            var addText = UIKit.Label("Text", add.transform, "New deck\n<size=16><color=#A0A2C0>paste or import a list</color></size>", 22, Theme.Text);
            addText.supportRichText = true;
            addText.rectTransform.Place(0, -76, 290, 60);
            MenuKit.OnHover(add, () => { if (add != null) add.color = MenuKit.CardHover; }, () => { if (add != null) add.color = idle; });
            MenuKit.PassScroll(add, scroll);

            int n = 0;
            foreach (var d in FilteredDecks())
            {
                n++;
                Tile(d, scroll);
            }
            if (countLabel != null) countLabel.text = n + (n == 1 ? " deck" : " decks");
        }

        void Tile(JObject d, ScrollRect scroll)
        {
            string id = d.Value<string>("id");
            bool selected = id == selectedId;
            bool inPlay = id == PlayDeckId;
            Color baseColor = selected ? (Color)new Color32(74, 62, 32, 255) : MenuKit.Card;
            var tile = MenuKit.RoundPanel("Deck", grid, baseColor);
            var btn = tile.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() =>
            {
                if (selectedId == id) { OpenEditor(id, false); return; } // second click opens the list
                selectedId = id;
                RebuildGrid();
                UpdateActions();
            });
            MenuKit.OnHover(tile, () => { if (tile != null) tile.color = selected ? baseColor : MenuKit.CardHover; },
                                  () => { if (tile != null) tile.color = baseColor; });
            MenuKit.PassScroll(tile, scroll);

            var frame = UIKit.Rect("ArtFrame", tile.transform);
            frame.Place(0, 30, 296, 162);
            frame.gameObject.AddComponent<RectMask2D>();
            var artBg = UIKit.Panel("ArtBg", frame, new Color32(10, 12, 26, 255));
            artBg.rectTransform.Fill();
            artBg.raycastTarget = false;
            var art = MenuKit.Art("Art", frame);
            art.rectTransform.Fill();
            MenuKit.LoadArt(art, d.Value<string>("artCard"), d.Value<string>("artSet"));
            if (selected)
            {
                var f = MenuKit.Frame(tile.transform, 1f);
                f.color = Theme.Brass;
            }

            var gems = MenuKit.Gems(tile.transform, d.Value<string>("colors"), 0, 96, 26);
            gems.anchoredPosition = new Vector2(148 - 8 - gems.sizeDelta.x / 2, 96); // top-right corner of the art

            if (IsMine(d)) MenuKit.Badge(tile.transform, "MINE", Theme.Aether, new Color32(8, 30, 30, 255), -104, 94);
            if (inPlay) MenuKit.Badge(tile.transform, "PLAYING", Theme.Brass, new Color32(30, 22, 10, 255), IsMine(d) ? -16 : -94, 94, 96);
            if (!string.IsNullOrEmpty(d.Value<string>("problem"))) MenuKit.Badge(tile.transform, "!", Theme.Danger, Color.white, -128, -36, 26);

            var name = UIKit.Label("Name", tile.transform, DisplayName(d.Value<string>("name")), 20, Theme.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            name.rectTransform.Place(0, -71, 296, 30);
            var cmd = UIKit.Label("Commander", tile.transform, Commanders(d), 15, Theme.TextDim);
            cmd.rectTransform.Place(0, -99, 296, 22);
        }

        void UpdateActions()
        {
            var d = Find(selectedId);
            if (selectedLabel != null)
                selectedLabel.text = d == null ? "Select a deck (click it again to see its list)" : DisplayName(d.Value<string>("name"));
            if (useBtn == null) return;
            useBtn.interactable = d != null;
            viewBtn.interactable = d != null;
            cloneBtn.interactable = d != null;
            exportBtn.interactable = d != null;
            deleteBtn.interactable = IsMine(d);
            UIKit.SetButtonText(useBtn, d != null && d.Value<string>("id") == PlayDeckId ? "In use for Play" : "Use this deck");
        }

        void UseSelected()
        {
            var d = Find(selectedId);
            if (d == null) return;
            PlayerPrefs.SetString(PrefPlayDeck, d.Value<string>("id"));
            PlayerPrefs.Save();
            toast("Play will use \"" + DisplayName(d.Value<string>("name")) + "\"", Theme.Aether);
            UpdatePlaySub();
            RebuildGrid();
            UpdateActions();
        }

        void CloneSelected()
        {
            var d = Find(selectedId);
            if (d == null) return;
            send(new { type = "clone_deck", id = d.Value<string>("id"), name = DisplayName(d.Value<string>("name")) + " (my copy)" });
        }

        void ExportSelected()
        {
            var d = Find(selectedId);
            if (d == null) return;
            pendingClipboardDeck = d.Value<string>("id");
            send(new { type = "get_deck", id = pendingClipboardDeck });
        }

        void ConfirmDelete()
        {
            var d = Find(selectedId);
            if (!IsMine(d)) return;
            string id = d.Value<string>("id");
            Dialog("Delete \"" + d.Value<string>("name") + "\"?\nThis can't be undone.", "Delete", () =>
            {
                if (id == PlayDeckId) { PlayerPrefs.DeleteKey(PrefPlayDeck); UpdatePlaySub(); }
                selectedId = null;
                send(new { type = "delete_deck", id });
            }, true);
        }

        // ================================================================== deck viewer / editor

        /// <summary>Opens a deck's list (id), or an empty editor for a new/imported deck (id null).</summary>
        void OpenEditor(string id, bool edit)
        {
            UIKit.Clear(overlay);
            editorId = id;
            editing = edit || id == null;
            editorDeck = null;
            MenuKit.Veil(overlay);
            var win = MenuKit.Window("DeckEditor", overlay);
            win.Place(0, 0, 1760, 1000);
            editor = UIKit.Rect("Body", win).Fill();
            MenuKit.FadeIn(win, 0.18f, 10f);
            BuildEditorBody();
            if (id != null)
            {
                SetEditorStatus("Loading the list...", Theme.TextDim);
                send(new { type = "get_deck", id });
            }
        }

        void CloseEditor()
        {
            UIKit.Clear(overlay);
            editor = null;
            editorDeck = null;
            if (page == Page.Home) ShowPage(Page.Home);
            else if (page == Page.Decks) { RebuildGrid(); UpdateActions(); }
        }

        void BuildEditorBody()
        {
            UIKit.Clear(editor);
            cardList = null;
            editorGems = null;
            var known = Find(editorId);
            bool mine = editorId == null || IsMine(known) || (editorDeck != null && editorDeck.Value<string>("source") == "custom");

            // Left column: art, name, facts.
            var artFrame = MenuKit.RoundPanel("ArtFrame", editor, new Color32(8, 10, 24, 255));
            artFrame.rectTransform.Place(-600, 150, 440, 614);
            editorArt = MenuKit.Art("Art", artFrame.transform);
            editorArt.rectTransform.Fill(8);
            if (known != null) MenuKit.LoadArt(editorArt, known.Value<string>("artCard"), known.Value<string>("artSet"), "normal", 1f, 0.5f, true);

            nameInput = MenuKit.Input("Name", editor, "Deck name", 26);
            nameInput.GetComponent<RectTransform>().Place(-600, -200, 440, 56);
            string deckName = editorDeck != null ? editorDeck.Value<string>("name") : null;
            if (deckName == null && known != null) deckName = known.Value<string>("name");
            nameInput.text = deckName ?? "Imported deck";
            nameInput.interactable = editing;

            editorStatus = UIKit.Label("Status", editor, "", 18, Theme.TextDim, TextAnchor.UpperLeft);
            editorStatus.rectTransform.Place(-600, -330, 440, 150);

            // Right column: the list (view) or a text box (edit).
            if (editing)
            {
                var hint = UIKit.Label("Hint", editor,
                    "Paste a decklist (Ctrl+V). One card per line, like \"1 Sol Ring\". Put your commander under a line that says \"Commander\".\n" +
                    "Lists exported from most deck websites work as they are. Unknown cards are skipped and listed on the left.",
                    18, Theme.TextDim, TextAnchor.UpperLeft);
                hint.rectTransform.Place(250, 438, 1140, 60);
                textInput = MenuKit.Input("List", editor, "Commander\n1 Your Commander\n\nDeck\n1 Sol Ring\n1 Command Tower\n...", 19, true);
                textInput.GetComponent<RectTransform>().Place(250, 30, 1140, 740);
                textInput.text = editorDeck != null ? (editorDeck.Value<string>("text") ?? "") : "";
                if (editorId == null) textInput.Select();
            }
            else
            {
                ScrollRect unused;
                cardList = UIKit.ScrollList("Cards", editor, out unused);
                ((RectTransform)cardList.parent.parent).Place(250, 44, 1140, 830);
                cardList.GetComponent<VerticalLayoutGroup>().spacing = 2;
                if (editorDeck != null) FillCardList(cardList);
            }

            // Bottom buttons, laid out from the right.
            float x = 820;
            saveBtn = null;
            if (editing)
            {
                saveBtn = Bottom(ref x, "Save deck", SaveEditor, 220, true);
                Bottom(ref x, "Paste from clipboard", () => { textInput.text = GUIUtility.systemCopyBuffer; }, 260, false);
                Bottom(ref x, "Cancel", () =>
                {
                    if (editorId == null) CloseEditor();
                    else { editing = false; BuildEditorBody(); if (editorDeck != null) FillEditor(editorDeck); }
                }, 160, false);
            }
            else
            {
                Bottom(ref x, "Close", CloseEditor, 160, false);
                Bottom(ref x, "Use for Play", () => { selectedId = editorId; UseSelected(); }, 200, true);
                if (mine) Bottom(ref x, "Edit list", () => { editing = true; BuildEditorBody(); if (editorDeck != null) FillEditor(editorDeck); }, 170, false);
                else Bottom(ref x, "Make an editable copy", () => { selectedId = editorId; CloneSelected(); CloseEditor(); }, 270, false);
                Bottom(ref x, "Copy list", () =>
                {
                    if (editorDeck == null) return;
                    GUIUtility.systemCopyBuffer = editorDeck.Value<string>("text");
                    toast("Decklist copied.", Theme.Aether);
                }, 160, false);
            }
        }

        Button Bottom(ref float x, string text, Action a, float w, bool primary)
        {
            var b = MenuKit.Btn(text, editor, text, a, 21, null, primary);
            b.GetComponent<RectTransform>().Place(x - w / 2, -432, w, 60);
            x -= w + 16;
            return b;
        }

        void FillEditor(JObject d)
        {
            editorDeck = d;
            if (editor == null) return;
            if (nameInput != null) nameInput.text = d.Value<string>("name");
            if (editing && textInput != null) textInput.text = d.Value<string>("text");
            if (editorArt != null && editorArt.texture == null)
                MenuKit.LoadArt(editorArt, d.Value<string>("artCard"), d.Value<string>("artSet"), "normal", 1f, 0.5f, true);
            if (!editing)
            {
                if (cardList != null) FillCardList(cardList);
            }
            string facts = d.Value<int>("cards") + " cards  ·  " + Commanders(d);
            string problem = d.Value<string>("problem");
            SetEditorStatus(facts + (string.IsNullOrEmpty(problem) ? "\nReady to play." : "\nNot legal for Commander yet: " + problem),
                string.IsNullOrEmpty(problem) ? Theme.TextDim : Theme.Ember);
            if (editorGems != null) UnityEngine.Object.Destroy(editorGems.gameObject);
            editorGems = MenuKit.Gems(editor, d.Value<string>("colors"), -600, -248, 28);
        }

        /// <summary>Shows the deck's list grouped by type; hovering a card shows it on the left.</summary>
        void FillCardList(RectTransform list)
        {
            UIKit.Clear(list);
            var scroll = list.GetComponentInParent<ScrollRect>();
            string text = editorDeck != null ? (editorDeck.Value<string>("text") ?? "") : "";
            foreach (var raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;
                if (line == "Commander" || line == "Deck" || line.StartsWith("//"))
                {
                    string header = line.StartsWith("//") ? line.Substring(2).Trim() : line;
                    var h = UIKit.Label("Header", list, header, 22, Theme.Brass, TextAnchor.MiddleLeft, FontStyle.Bold);
                    UIKit.Height(h, line == "Deck" ? 8 : 40);
                    if (line == "Deck") h.text = "";
                    continue;
                }
                // "3 Card Name (SET)"
                int sp = line.IndexOf(' ');
                string count = sp > 0 ? line.Substring(0, sp) : "1";
                string rest = sp > 0 ? line.Substring(sp + 1) : line;
                string set = null;
                if (rest.EndsWith(")") && rest.LastIndexOf(" (", StringComparison.Ordinal) > 0)
                {
                    int p = rest.LastIndexOf(" (", StringComparison.Ordinal);
                    set = rest.Substring(p + 2, rest.Length - p - 3);
                    rest = rest.Substring(0, p);
                }
                string cardName = rest, cardSet = set;
                var row = UIKit.Panel("Row", list, new Color(1, 1, 1, 0.03f));
                UIKit.Height(row, 34);
                var t = UIKit.Label("Text", row.transform, count + "   " + cardName, 20, Theme.Text, TextAnchor.MiddleLeft);
                t.rectTransform.Fill(0);
                t.rectTransform.offsetMin = new Vector2(16, 0);
                MenuKit.OnHover(row, () =>
                {
                    if (row != null) row.color = new Color(Theme.Aether.r, Theme.Aether.g, Theme.Aether.b, 0.15f);
                    MenuKit.LoadArt(editorArt, cardName, cardSet, "normal", 1f, 0.5f, true);
                }, () => { if (row != null) row.color = new Color(1, 1, 1, 0.03f); });
                MenuKit.PassScroll(row, scroll);
            }
        }

        void SetEditorStatus(string text, Color color)
        {
            if (editorStatus == null) return;
            editorStatus.text = text;
            editorStatus.color = color;
        }

        void SaveEditor()
        {
            if (textInput == null) return;
            if (string.IsNullOrWhiteSpace(textInput.text))
            {
                SetEditorStatus("Paste a decklist first.", Theme.Danger);
                return;
            }
            SetEditorStatus("Saving...", Theme.TextDim);
            if (saveBtn != null) saveBtn.interactable = false;
            send(new { type = "save_deck", id = editorId, name = nameInput.text, text = textInput.text });
        }

        // ================================================================== Settings

        void BuildSettings()
        {
            MenuKit.Heading(content, "Settings", -790, 468, 600, 44);
            var body = UIKit.Rect("Body", content);
            body.Place(0, -40, 1660, 800);
            SettingsView.Build(body, toast, () => { if (page == Page.Settings) ShowPage(Page.Settings); }, OpenBattlefields, false);
            var wall = MenuKit.Btn("MenuBackground", content, "Menu background", OpenWallpapers, 20);
            wall.GetComponent<RectTransform>().Place(680, 468, 260, 52);
        }

        /// <summary>The menu's wallpaper: Random, Rotating or Static, and the folder it comes from.</summary>
        void OpenWallpapers()
        {
            UIKit.Clear(overlay);
            editor = null;
            WallpaperPicker.Open(overlay, () => { if (page == Page.Settings) ShowPage(page); });
        }

        // ================================================================== About

        void BuildAbout()
        {
            MenuKit.Heading(content, "About Battle for the Planes", -790, 468, 1300, 44);

            var panel = MenuKit.Window("AboutPanel", content, 0.97f);
            panel.Place(0, -20, 1500, 840);
            string body =
                "A free, open-source, fan-made Commander game. You play against a computer opponent on a 3D battlefield.\n\n" +
                "<b>Free forever.</b> No purchases, no ads, no paid extras of any kind.\n\n" +
                "<b>Rules engine:</b> Forge, licensed GPL-3.0. It knows the rules of 30,000+ cards and brings the AI opponent. It runs as its own program beside the game.\n" +
                "<b>Card images:</b> downloaded while you play from Scryfall. They are not included with the game.\n" +
                "<b>Ready-made decks:</b> the Commander precon lists that come with Forge.\n" +
                "<b>Battlefields, menus and interface art:</b> original work made for this game.\n" +
                "<b>Fonts:</b> Cinzel and Alegreya Sans, both under the SIL Open Font License.\n\n" +
                "<color=#DEB868><b>Fan Content notice</b></color>\n" + PlanesApp.Disclaimer;
            var t = UIKit.Label("Body", panel, body, 23, Theme.Text, TextAnchor.UpperLeft);
            t.supportRichText = true;
            t.lineSpacing = 1.08f;
            t.rectTransform.Place(0, 40, 1400, 680);

            MenuKit.Divider(panel, 0, -300, 1400);
            Caption(panel, "OPEN IN YOUR BROWSER", -700, -330, 400);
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

        // ================================================================== battle setup

        void OpenBattleSetup()
        {
            if (decks == null || StartingGame) return;
            UIKit.Clear(overlay);
            editor = null;
            if (backdrop != null) backdrop.ShowMenu("battle", 0.30f);
            MenuKit.Veil(overlay, CloseOverlay, 0.62f);
            var win = MenuKit.Window("BattleSetup", overlay);
            win.Place(0, 0, 1560, 920);
            MenuKit.FadeIn(win, 0.18f, 10f);

            MenuKit.Heading(win, "Battle setup", -720, 396, 700, 40);
            var facts = UIKit.Label("Facts", win, "Commander Duel   ·   you against one AI opponent   ·   40 life, 100-card decks", 20, Theme.TextDim, TextAnchor.MiddleLeft);
            facts.rectTransform.Place(-220, 352, 1000, 28);
            var close = MenuKit.IconBtn("Close", win, "close", CloseOverlay, 48);
            close.GetComponent<RectTransform>().Place(716, 396, 48, 48);
            MenuKit.Divider(win, 0, 322, 1460);

            // ---- left: your deck, the opponent, Start
            Caption(win, "YOUR DECK", -720, 290, 300);
            var yours = Find(PlayDeckId);
            var deckBox = MenuKit.RoundPanel("YourDeck", win, MenuKit.Card);
            deckBox.rectTransform.Place(-400, 180, 640, 180);
            var mask = UIKit.Rect("ArtMask", deckBox.transform).Fill(4);
            mask.gameObject.AddComponent<RectMask2D>();
            var art = MenuKit.Art("Art", mask);
            art.rectTransform.Fill();
            if (yours != null) MenuKit.LoadArt(art, yours.Value<string>("artCard"), yours.Value<string>("artSet"), "art_crop", 0.55f, 0.6f, true);
            var yn = UIKit.Title("Name", deckBox.transform, yours != null ? DisplayName(yours.Value<string>("name")) : "Random ready-made deck", 26, Theme.Text, TextAnchor.MiddleLeft);
            yn.rectTransform.Place(-10, 34, 580, 40);
            MenuKit.Shadowed(yn, 1f);
            var yc = UIKit.Label("Cmd", deckBox.transform, yours != null ? Commanders(yours) : "A different deck each game", 19, Theme.Aether, TextAnchor.MiddleLeft);
            yc.rectTransform.Place(-10, -4, 580, 28);
            MenuKit.Shadowed(yc, 1f);
            if (yours != null)
            {
                var gems = MenuKit.Gems(deckBox.transform, yours.Value<string>("colors"), 0, -50, 26);
                gems.anchoredPosition = new Vector2(-300 + gems.sizeDelta.x / 2, -50);
            }
            var change = MenuKit.Btn("Change", deckBox.transform, "Change", () => { CloseOverlay(); ShowPage(Page.Decks); }, 18);
            change.GetComponent<RectTransform>().Place(236, -54, 136, 44);

            Caption(win, "OPPONENT  (FORGE AI)", -720, 52, 400);
            var mode = (Opponent)Mathf.Clamp(PlayerPrefs.GetInt(PrefOppMode, 0), 0, 2);
            var seg = MenuKit.Segmented("Opponent", win, new[] { "Random deck", "Mirror match", "Pick a deck" }, (int)mode, i =>
            {
                PlayerPrefs.SetInt(PrefOppMode, i);
                PlayerPrefs.Save();
                if ((Opponent)i == Opponent.Chosen && Find(PlayerPrefs.GetString(PrefOppDeck, "")) == null) OpenOpponentList();
                else OpenBattleSetup();
            }, 640, 50, 19);
            seg.anchoredPosition = new Vector2(-400, 4);
            var opp = Find(PlayerPrefs.GetString(PrefOppDeck, ""));
            string oppText = mode == Opponent.Random ? "The AI gets a random ready-made deck."
                : mode == Opponent.Mirror ? (yours != null ? "The AI plays a copy of your deck." : "The AI plays the same random deck as you.")
                : opp != null ? "The AI plays " + DisplayName(opp.Value<string>("name")) + " (" + Commanders(opp) + ")."
                : "No deck picked for the AI yet.";
            var oppInfo = UIKit.Label("OppInfo", win, oppText, 19, Theme.Text, TextAnchor.UpperLeft);
            oppInfo.rectTransform.Place(-400, -72, 640, 56);
            if (mode == Opponent.Chosen)
            {
                var pick = MenuKit.Btn("PickOpp", win, opp != null ? "Pick another deck" : "Pick the AI's deck", OpenOpponentList, 19);
                pick.GetComponent<RectTransform>().Place(-590, -134, 260, 46);
            }

            startStatus = UIKit.Label("StartStatus", win, "", 19, Theme.Aether);
            startStatus.rectTransform.Place(-400, -238, 640, 28);
            startBtn = MenuKit.Btn("Start", win, "START GAME", StartGame, 36, null, true);
            startBtn.GetComponent<RectTransform>().Place(-400, -326, 640, 112);
            startBtn.GetComponentInChildren<Text>().font = Theme.FontTitle;
            bool canStart = mode != Opponent.Chosen || opp != null;
            startBtn.interactable = canStart;
            if (!canStart) startStatus.text = "Pick a deck for the AI to start.";

            // ---- right: the battlefield
            Caption(win, "BATTLEFIELD", -40, 290, 300);
            var big = UIKit.Panel("Preview", win, new Color32(8, 10, 24, 255));
            big.raycastTarget = false;
            big.rectTransform.Place(170, -252, 420, 236);
            var bigArt = MenuKit.Art("Art", big.transform);
            bigArt.rectTransform.Fill();
            MenuKit.Frame(big.transform);
            var bigName = UIKit.Title("FieldName", win, "", 24, Theme.Brass, TextAnchor.UpperLeft);
            bigName.rectTransform.Place(570, -170, 340, 70);
            var bigBlurb = UIKit.Label("FieldBlurb", win, "", 19, Theme.Text, TextAnchor.UpperLeft);
            bigBlurb.rectTransform.Place(570, -270, 340, 120);
            Action showField = () =>
            {
                var cur = Playmats.Current;
                MenuKit.Cover(bigArt, Playmats.Thumbnail(cur));
                bigName.text = cur.Name;
                bigBlurb.text = cur.Blurb + (cur.Kind == Playmats.Kind.Board3D ? "\n\n3D board with its own lighting." : "\n\nPainted board.");
            };
            var gallery = SettingsView.Gallery(win, 4, 178, showField);
            gallery.anchoredPosition = new Vector2(350, 112);
            showField();
        }

        void OpenBattlefields()
        {
            UIKit.Clear(overlay);
            editor = null;
            MenuKit.Veil(overlay, CloseBattlefields, 0.72f);
            var win = MenuKit.Window("Battlefields", overlay);
            win.Place(0, 0, 1500, 900);
            MenuKit.FadeIn(win, 0.18f, 10f);
            MenuKit.Heading(win, "Choose a battlefield", -690, 386, 900, 40);
            var close = MenuKit.IconBtn("Close", win, "close", CloseBattlefields, 48);
            close.GetComponent<RectTransform>().Place(686, 386, 48, 48);
            MenuKit.Divider(win, 0, 340, 1400);
            var blurb = UIKit.Label("Blurb", win, "", 22, Theme.Text);
            blurb.rectTransform.Place(0, -262, 1300, 60);
            Action show = () => blurb.text = "<b>" + Playmats.Current.Name + "</b>\n" + Playmats.Current.Blurb;
            blurb.supportRichText = true;
            var gallery = SettingsView.Gallery(win, 4, 320, show);
            gallery.anchoredPosition = new Vector2(0, 70);
            show();
            var done = MenuKit.Btn("Done", win, "Done", CloseBattlefields, 26, null, true);
            done.GetComponent<RectTransform>().Place(0, -364, 320, 76);
        }

        void CloseBattlefields()
        {
            UIKit.Clear(overlay);
            ShowPage(page); // the page shows the battlefield's picture: draw it again
        }

        void OpenOpponentList()
        {
            UIKit.Clear(overlay);
            MenuKit.Veil(overlay, null, 0.72f);
            var win = MenuKit.Window("OpponentList", overlay);
            win.Place(0, 0, 800, 920);
            MenuKit.FadeIn(win, 0.18f, 10f);
            MenuKit.Heading(win, "Pick the AI's deck", -350, 404, 560, 34);
            var close = MenuKit.Btn("Back", win, "Back", OpenBattleSetup, 18);
            close.GetComponent<RectTransform>().Place(300, 404, 120, 44);
            var box = MenuKit.Input("Search", win, "Search name or commander", 20);
            box.GetComponent<RectTransform>().Place(0, 340, 720, 50);
            ScrollRect unused;
            var list = UIKit.ScrollList("Decks", win, out unused);
            ((RectTransform)list.parent.parent).Place(0, -56, 720, 720);
            Action<string> fill = q =>
            {
                UIKit.Clear(list);
                q = (q ?? "").Trim().ToLowerInvariant();
                foreach (var d in decks.OfType<JObject>())
                {
                    string hay = (d.Value<string>("name") + " " + Commanders(d)).ToLowerInvariant();
                    if (q.Length > 0 && !hay.Contains(q)) continue;
                    string id = d.Value<string>("id");
                    var b = MenuKit.Btn("Deck", list, DisplayName(d.Value<string>("name")) +
                        "\n<size=15><color=#A0A2C0>" + Commanders(d) + (IsMine(d) ? "  ·  mine" : "") + "</color></size>", () =>
                    {
                        PlayerPrefs.SetString(PrefOppDeck, id);
                        PlayerPrefs.SetInt(PrefOppMode, (int)Opponent.Chosen);
                        PlayerPrefs.Save();
                        OpenBattleSetup();
                    }, 20);
                    UnityEngine.Object.Destroy(b.GetComponent<HoverPop>());
                    UIKit.Height(b, 62);
                }
            };
            box.onValueChanged.AddListener(v => fill(v));
            fill("");
        }

        void CloseOverlay()
        {
            UIKit.Clear(overlay);
            editor = null;
            startBtn = null;
            startStatus = null;
            if (backdrop != null) backdrop.ShowMenu(BackdropFor(page), page == Page.Home ? 0.34f : 0.50f);
        }

        void StartGame()
        {
            string deck = string.IsNullOrEmpty(PlayDeckId) ? null : PlayDeckId;
            var mode = (Opponent)PlayerPrefs.GetInt(PrefOppMode, 0);
            string opp = mode == Opponent.Mirror ? deck
                : mode == Opponent.Chosen ? PlayerPrefs.GetString(PrefOppDeck, null) : null;
            if (string.IsNullOrEmpty(opp)) opp = null;
            StartingGame = true;
            if (startBtn != null) startBtn.interactable = false;
            SetStartStatus("Shuffling up...");
            send(new { type = "start_game", deck, opponentDeck = opp });
        }

        /// <summary>The engine couldn't start the game: let the player try again.</summary>
        public void StartFailed()
        {
            StartingGame = false;
            if (startBtn != null) startBtn.interactable = true;
            SetStartStatus("");
        }

        // ================================================================== small dialogs

        void ConfirmQuit()
        {
            Dialog("Quit Battle for the Planes?", "Quit", () =>
            {
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }, false);
        }

        void Dialog(string text, string confirm, Action onConfirm, bool danger)
        {
            var veil = MenuKit.Veil(overlay);
            var win = MenuKit.Window("Dialog", overlay);
            win.Place(0, 0, 660, 320);
            MenuKit.FadeIn(win, 0.14f, 8f);
            var t = UIKit.Label("Text", win, text, 26, Theme.Text);
            t.rectTransform.Place(0, 50, 580, 140);
            Action close = () =>
            {
                UnityEngine.Object.Destroy(veil.gameObject);
                UnityEngine.Object.Destroy(win.gameObject);
            };
            Color? yesColor = null;
            if (danger) yesColor = new Color32(168, 52, 64, 255);
            var yes = MenuKit.Btn("Yes", win, confirm, () => { close(); onConfirm(); }, 22, yesColor, !danger);
            yes.GetComponent<RectTransform>().Place(-130, -90, 220, 60);
            var no = MenuKit.Btn("No", win, "Cancel", close, 22);
            no.GetComponent<RectTransform>().Place(130, -90, 220, 60);
        }
    }
}
