// Battle for the Planes - the main menu: Home, Decks and About pages, the Play button and the
// game-mode picker. PlanesApp creates it once the rules engine is connected and passes it the
// engine's deck messages. Everything here is built from code; no scenes or prefabs needed.
//
// Layout: a navigation rail on the left, the page in the middle, and a wide Play button at the
// bottom center that opens the game-mode picker.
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
        enum Page { Home, Decks, About }
        enum Opponent { Random, Mirror, Chosen }

        // ----- saved between sessions (Unity PlayerPrefs)
        const string PrefPlayDeck = "planes.playDeck", PrefOppMode = "planes.oppMode", PrefOppDeck = "planes.oppDeck",
                     PrefWins = "planes.wins", PrefLosses = "planes.losses", PrefLast = "planes.lastGame";

        readonly RectTransform layer;
        readonly Action<object> send;
        readonly Action<string, Color> toast;

        JArray decks;
        Page page = Page.Home;
        RectTransform content, overlay;
        readonly Dictionary<Page, Button> navButtons = new Dictionary<Page, Button>();
        Text playSub;
        RawImage backdropArt;

        // Decks page state
        string selectedId;
        string search = "";
        string sourceFilter = "all"; // all | custom | precon
        readonly HashSet<char> colorFilter = new HashSet<char>();
        readonly Dictionary<char, Image> filterGems = new Dictionary<char, Image>();
        RectTransform grid;
        Text countLabel, selectedLabel;
        readonly List<Button> actionButtons = new List<Button>();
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

        // game-mode picker
        int modeIndex;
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
            if (first || content == null) Show();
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

        /// <summary>The engine reported a game is starting or failed to start.</summary>
        public void SetStartStatus(string text)
        {
            if (startStatus != null) startStatus.text = text;
        }

        // ================================================================== deck data helpers

        string PlayDeckId => PlayerPrefs.GetString(PrefPlayDeck, "");

        JObject Find(string id)
        {
            if (decks == null || string.IsNullOrEmpty(id)) return null;
            return decks.OfType<JObject>().FirstOrDefault(d => d.Value<string>("id") == id);
        }

        static bool IsMine(JObject d) => d != null && d.Value<string>("source") == "custom";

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

        static string Commanders(JObject d) =>
            d?["commanders"] is JArray a && a.Count > 0 ? string.Join(" & ", a.Select(c => (string)c)) : "No commander";

        // ================================================================== frame: backdrop, rail, Play

        void BuildFrame()
        {
            // Backdrop: the play deck's art, very dim, behind everything.
            backdropArt = MenuKit.Art("BackdropArt", layer);
            backdropArt.rectTransform.Fill();
            var shade = UIKit.Panel("BackdropShade", layer, new Color(0.03f, 0.04f, 0.10f, 0.86f));
            shade.rectTransform.Fill();
            shade.raycastTarget = false;
            var play = Find(PlayDeckId);
            if (play != null) MenuKit.LoadArt(backdropArt, play.Value<string>("artCard"), play.Value<string>("artSet"), "art_crop", 1f, 0.6f);

            // Navigation rail (left).
            var rail = UIKit.Panel("Rail", layer, MenuKit.Rail);
            // Full screen height even when the window is taller than 16:9.
            var railRt = rail.rectTransform;
            railRt.anchorMin = new Vector2(0.5f, 0);
            railRt.anchorMax = new Vector2(0.5f, 1);
            railRt.pivot = new Vector2(0.5f, 0.5f);
            railRt.anchoredPosition = new Vector2(-860, 0);
            railRt.sizeDelta = new Vector2(200, 0);
            var edge = UIKit.Panel("RailEdge", rail.transform, new Color(Theme.Brass.r, Theme.Brass.g, Theme.Brass.b, 0.5f));
            edge.rectTransform.anchorMin = new Vector2(1, 0);
            edge.rectTransform.anchorMax = new Vector2(1, 1);
            edge.rectTransform.anchoredPosition = new Vector2(-1, 0);
            edge.rectTransform.sizeDelta = new Vector2(2, 0);

            var mark1 = UIKit.Label("Wordmark1", rail.transform, "BATTLE", 30, Theme.Brass, TextAnchor.MiddleCenter, FontStyle.Bold);
            mark1.rectTransform.Place(0, 470, 190, 36);
            var mark2 = UIKit.Label("Wordmark2", rail.transform, "for the", 18, Theme.Aether, TextAnchor.MiddleCenter, FontStyle.Italic);
            mark2.rectTransform.Place(0, 440, 190, 24);
            var mark3 = UIKit.Label("Wordmark3", rail.transform, "PLANES", 30, Theme.Brass, TextAnchor.MiddleCenter, FontStyle.Bold);
            mark3.rectTransform.Place(0, 410, 190, 36);

            NavItem(rail.transform, Page.Home, "Home", 300);
            NavItem(rail.transform, Page.Decks, "Decks", 220);
            NavItem(rail.transform, Page.About, "About", 140);

            var free = UIKit.Label("Free", rail.transform, "Free forever\nFan-made", 15, Theme.TextDim);
            free.rectTransform.Place(0, -480, 180, 50);

            // Page area and the overlay for pop-ups (picker, deck viewer, dialogs).
            content = UIKit.Rect("Page", layer);
            content.Place(100, 0, 1720, 1080);

            // Play button: wide, bottom center of the page area.
            var playBtn = MenuKit.Btn("Play", layer, "", OpenModePicker, 46, MenuKit.Teal, true);
            playBtn.GetComponent<RectTransform>().Place(100, -476, 560, 100);
            var label = playBtn.GetComponentInChildren<Text>();
            label.text = "PLAY";
            label.rectTransform.Place(0, 14, 540, 56);
            label.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.6f);
            playSub = UIKit.Label("PlaySub", playBtn.transform, "", 18, new Color(0.85f, 1f, 0.96f, 0.9f));
            playSub.rectTransform.Place(0, -28, 540, 26);
            UpdatePlaySub();

            overlay = UIKit.Rect("MenuOverlay", layer).Fill();
        }

        void NavItem(Transform rail, Page p, string text, float y)
        {
            var b = MenuKit.Btn("Nav" + text, rail, text, () => ShowPage(p), 26, new Color(0, 0, 0, 0));
            b.GetComponent<RectTransform>().Place(0, y, 184, 64);
            var t = b.GetComponentInChildren<Text>();
            t.alignment = TextAnchor.MiddleLeft;
            t.rectTransform.Fill(0);
            t.rectTransform.offsetMin = new Vector2(30, 0);
            var mark = UIKit.Panel("Marker", b.transform, Theme.Aether);
            mark.rectTransform.Place(-84, 0, 6, 40);
            mark.raycastTarget = false;
            navButtons[p] = b;
        }

        void UpdateNav()
        {
            foreach (var kv in navButtons)
            {
                bool on = kv.Key == page;
                kv.Value.GetComponent<Image>().color = on ? new Color32(36, 42, 82, 255) : new Color(0, 0, 0, 0);
                kv.Value.transform.Find("Marker").gameObject.SetActive(on);
                var t = kv.Value.GetComponentInChildren<Text>();
                t.color = on ? Theme.Brass : Theme.Text;
                t.fontStyle = on ? FontStyle.Bold : FontStyle.Normal;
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
            if (content == null) return;
            UIKit.Clear(content);
            UIKit.Clear(overlay);
            editor = null;
            grid = null;
            UpdateNav();
            switch (p)
            {
                case Page.Home: BuildHome(); break;
                case Page.Decks: BuildDecks(); break;
                case Page.About: BuildAbout(); break;
            }
        }

        // ================================================================== Home

        void BuildHome()
        {
            var head = UIKit.Label("Heading", content, "Ready for battle?", 44, Theme.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            head.rectTransform.Place(-360, 470, 960, 60);
            var sub = UIKit.Label("SubHeading", content, "Pick a deck, press Play, and take on the AI in a game of Commander.", 22, Theme.TextDim, TextAnchor.MiddleLeft);
            sub.rectTransform.Place(-360, 425, 960, 30);

            if (decks == null)
            {
                var wait = UIKit.Label("Loading", content, "Loading decks...", 28, Theme.TextDim);
                wait.rectTransform.Place(0, 0, 800, 60);
                return;
            }

            // Featured deck: the one Play will use.
            var d = Find(PlayDeckId);
            var hero = MenuKit.RoundPanel("Hero", content, MenuKit.Card);
            hero.rectTransform.Place(-260, 30, 1140, 700);
            hero.gameObject.AddComponent<RectMask2D>();
            var art = MenuKit.Art("Art", hero.transform);
            art.rectTransform.Fill(6);
            var scrim = UIKit.Panel("Scrim", hero.transform, new Color(0.02f, 0.02f, 0.06f, 0.92f), MenuKit.FadeUp);
            scrim.rectTransform.Place(0, -200, 1128, 300);
            scrim.raycastTarget = false;

            var tag = MenuKit.RoundPanel("Tag", hero.transform, new Color(Theme.Brass.r, Theme.Brass.g, Theme.Brass.b, 0.95f));
            tag.rectTransform.Place(-470, 310, 170, 40);
            var tagText = UIKit.Label("Text", tag.transform, "YOUR DECK", 18, new Color32(30, 22, 10, 255), TextAnchor.MiddleCenter, FontStyle.Bold);
            tagText.rectTransform.Fill();

            string title = d != null ? DisplayName(d.Value<string>("name")) : "Random deck";
            string line2 = d != null ? Commanders(d) : "A random precon each game. Choose a deck on the Decks page.";
            var name = UIKit.Label("DeckName", hero.transform, title, 46, Theme.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            name.rectTransform.Place(-120, -180, 840, 60);
            name.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.9f);
            var cmd = UIKit.Label("Commander", hero.transform, line2, 24, Theme.Aether, TextAnchor.MiddleLeft);
            cmd.rectTransform.Place(-120, -230, 840, 34);
            if (d != null)
            {
                MenuKit.LoadArt(art, d.Value<string>("artCard"), d.Value<string>("artSet"), "art_crop", 1f, 0.65f, true);
                var gems = MenuKit.Gems(hero.transform, d.Value<string>("colors"), 0, -280, 30);
                gems.anchoredPosition = new Vector2(-540 + gems.sizeDelta.x / 2, -280); // left-aligned with the name
                var info = UIKit.Label("Info", hero.transform, d.Value<int>("cards") + " cards" +
                    (IsMine(d) ? "  ·  your deck" : "  ·  " + NameTags(d.Value<string>("name"))), 18, Theme.TextDim, TextAnchor.MiddleLeft);
                info.rectTransform.Place(-70, -280, 560, 28);
            }
            var change = MenuKit.Btn("ChangeDeck", hero.transform, "Change deck", () => ShowPage(Page.Decks), 22);
            change.GetComponent<RectTransform>().Place(440, -262, 200, 56);
            if (d != null)
            {
                var view = MenuKit.Btn("ViewDeck", hero.transform, "View list", () => OpenEditor(d.Value<string>("id"), false), 22);
                view.GetComponent<RectTransform>().Place(440, -196, 200, 56);
            }

            // Right column: record and tips.
            var rec = MenuKit.RoundPanel("Record", content, MenuKit.Card);
            rec.rectTransform.Place(600, 250, 480, 260);
            var recTitle = UIKit.Label("Title", rec.transform, "Your record vs the AI", 24, Theme.Brass, TextAnchor.MiddleLeft, FontStyle.Bold);
            recTitle.rectTransform.Place(0, 95, 430, 34);
            int wins = PlayerPrefs.GetInt(PrefWins), losses = PlayerPrefs.GetInt(PrefLosses);
            Stat(rec.transform, -120, wins.ToString(), "wins", Theme.Aether);
            Stat(rec.transform, 0, losses.ToString(), "losses", Theme.Danger);
            int total = wins + losses;
            Stat(rec.transform, 120, total == 0 ? "-" : Mathf.RoundToInt(100f * wins / total) + "%", "win rate", Theme.Text);
            var last = UIKit.Label("Last", rec.transform, "Last game: " + PlayerPrefs.GetString(PrefLast, "none yet"), 18, Theme.TextDim, TextAnchor.MiddleLeft);
            last.rectTransform.Place(0, -95, 430, 28);

            var tips = MenuKit.RoundPanel("Tips", content, MenuKit.Card);
            tips.rectTransform.Place(600, -150, 480, 500);
            var tipsTitle = UIKit.Label("Title", tips.transform, "Getting started", 24, Theme.Brass, TextAnchor.MiddleLeft, FontStyle.Bold);
            tipsTitle.rectTransform.Place(0, 210, 430, 34);
            int mine = decks.OfType<JObject>().Count(IsMine);
            string[] lines =
            {
                "• " + (decks.Count - mine) + " ready-made Commander decks are waiting on the Decks page.",
                "• Have a list from another site? Use Import on the Decks page and paste it in.",
                "• Clone any deck to make your own version, then edit its list.",
                "• In a game, hover a card to see it large. Glowing cards can be played.",
            };
            var tipText = UIKit.Label("Text", tips.transform, string.Join("\n\n", lines), 20, Theme.Text, TextAnchor.UpperLeft);
            tipText.rectTransform.Place(0, -30, 430, 400);
        }

        static void Stat(Transform parent, float x, string value, string label, Color color)
        {
            var v = UIKit.Label("Value", parent, value, 54, color, TextAnchor.MiddleCenter, FontStyle.Bold);
            v.rectTransform.Place(x, 15, 120, 70);
            var l = UIKit.Label("Label", parent, label, 17, Theme.TextDim);
            l.rectTransform.Place(x, -35, 120, 26);
        }

        // ================================================================== Decks

        void BuildDecks()
        {
            var title = UIKit.Label("Title", content, "Decks", 46, Theme.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            title.rectTransform.Place(-720, 470, 240, 60);

            var searchBox = MenuKit.Input("Search", content, "Search name or commander", 20);
            searchBox.GetComponent<RectTransform>().Place(-390, 470, 380, 52);
            searchBox.text = search;
            searchBox.onValueChanged.AddListener(v => { search = v ?? ""; RebuildGrid(); });

            SourceButton("All", "all", -120);
            SourceButton("Mine", "custom", 10);
            SourceButton("Precons", "precon", 140);

            string colors = "WUBRGC";
            filterGems.Clear();
            for (int i = 0; i < colors.Length; i++)
            {
                char c = colors[i];
                var g = UIKit.Panel("Filter" + c, content, MenuKit.GemColor(c), MenuKit.Gem);
                g.rectTransform.Place(260 + i * 54, 470, 44, 44);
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

            countLabel = UIKit.Label("Count", content, "", 20, Theme.TextDim, TextAnchor.MiddleRight);
            countLabel.rectTransform.Place(720, 470, 240, 40);

            grid = MenuKit.ScrollGrid("Grid", content, new Vector2(312, 236), new Vector2(20, 20), out var scroll);
            ((RectTransform)scroll.transform).Place(0, 50, 1700, 780);

            // Action bar for the selected deck.
            var bar = MenuKit.RoundPanel("Actions", content, new Color32(14, 16, 36, 235));
            bar.rectTransform.Place(0, -378, 1700, 72);
            selectedLabel = UIKit.Label("Selected", bar.transform, "", 22, Theme.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            selectedLabel.rectTransform.Place(-560, 0, 540, 60);
            actionButtons.Clear();
            Button Action(string text, Action a, float x, float w, bool primary = false)
            {
                var b = MenuKit.Btn(text, bar.transform, text, a, 20, null, primary);
                b.GetComponent<RectTransform>().Place(x, 0, w, 52);
                actionButtons.Add(b);
                return b;
            }
            Action("Import", () => OpenEditor(null, true), -150, 130);
            exportBtn = Action("Export", ExportSelected, -10, 130);
            cloneBtn = Action("Clone", CloneSelected, 130, 130);
            deleteBtn = Action("Delete", ConfirmDelete, 270, 130);
            viewBtn = Action("View / Edit", () => OpenEditor(selectedId, false), 430, 170);
            useBtn = Action("Use this deck", UseSelected, 650, 240, true);

            RebuildGrid();
            UpdateActions();
        }

        void SourceButton(string text, string value, float x)
        {
            bool on = sourceFilter == value;
            var b = MenuKit.Btn("Source" + text, content, text, () => { sourceFilter = value; ShowPage(Page.Decks); }, 20,
                on ? MenuKit.Teal : new Color32(30, 34, 66, 255));
            b.GetComponent<RectTransform>().Place(x, 470, 120, 48);
        }

        void UpdateColorFilter()
        {
            foreach (char c in "WUBRGC")
            {
                if (!filterGems.TryGetValue(c, out var img) || img == null) continue;
                var t = img.transform;
                bool on = colorFilter.Contains(c);
                var col = MenuKit.GemColor(c);
                img.color = colorFilter.Count == 0 || on ? col : new Color(col.r, col.g, col.b, 0.3f);
                t.localScale = on ? Vector3.one * 1.15f : Vector3.one;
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
            var add = MenuKit.RoundPanel("NewDeck", grid, new Color32(18, 22, 46, 230));
            var addBtn = add.gameObject.AddComponent<Button>();
            addBtn.onClick.AddListener(() => OpenEditor(null, true));
            var plus = UIKit.Label("Plus", add.transform, "+", 110, Theme.Aether, TextAnchor.MiddleCenter, FontStyle.Bold);
            plus.rectTransform.Place(0, 30, 200, 140);
            var addText = UIKit.Label("Text", add.transform, "New deck\n<size=16><color=#A0A0BE>paste or import a list</color></size>", 22, Theme.Text);
            addText.supportRichText = true;
            addText.rectTransform.Place(0, -78, 290, 60);
            MenuKit.OnHover(add, () => add.color = MenuKit.CardHover, () => add.color = new Color32(18, 22, 46, 230));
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
            Color baseColor = selected ? new Color32(70, 60, 34, 255) : MenuKit.Card;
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
            if (selected)
            {
                var o = tile.gameObject.AddComponent<Outline>();
                o.effectColor = Theme.Brass;
                o.effectDistance = new Vector2(3, -3);
            }
            MenuKit.OnHover(tile, () => { if (tile != null) tile.color = selected ? baseColor : MenuKit.CardHover; },
                                  () => { if (tile != null) tile.color = baseColor; });
            MenuKit.PassScroll(tile, scroll);

            var frame = UIKit.Rect("ArtFrame", tile.transform);
            frame.Place(0, 30, 300, 164);
            frame.gameObject.AddComponent<RectMask2D>();
            var artBg = UIKit.Panel("ArtBg", frame, new Color32(10, 12, 26, 255));
            artBg.rectTransform.Fill();
            artBg.raycastTarget = false;
            var art = MenuKit.Art("Art", frame);
            art.rectTransform.Fill();
            MenuKit.LoadArt(art, d.Value<string>("artCard"), d.Value<string>("artSet"));

            var gems = MenuKit.Gems(tile.transform, d.Value<string>("colors"), 0, 98, 26);
            gems.anchoredPosition = new Vector2(150 - 8 - gems.sizeDelta.x / 2, 98); // top-right corner of the art

            if (IsMine(d)) Badge(tile.transform, "MINE", Theme.Aether, new Color32(8, 30, 30, 255), -108, 96);
            if (inPlay) Badge(tile.transform, "PLAYING", Theme.Brass, new Color32(30, 22, 10, 255), IsMine(d) ? -20 : -98, 96, 96);
            if (!string.IsNullOrEmpty(d.Value<string>("problem"))) Badge(tile.transform, "!", Theme.Danger, Color.white, -130, -36, 26);

            var name = UIKit.Label("Name", tile.transform, DisplayName(d.Value<string>("name")), 20, Theme.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            name.rectTransform.Place(0, -71, 296, 30);
            var cmd = UIKit.Label("Commander", tile.transform, Commanders(d), 15, Theme.TextDim);
            cmd.rectTransform.Place(0, -99, 296, 22);
        }

        static void Badge(Transform parent, string text, Color bg, Color fg, float x, float y, float w = 76)
        {
            var b = MenuKit.RoundPanel("Badge" + text, parent, bg);
            b.rectTransform.Place(x, y, w, 26);
            b.raycastTarget = false;
            var t = UIKit.Label("Text", b.transform, text, 14, fg, TextAnchor.MiddleCenter, FontStyle.Bold);
            t.rectTransform.Fill();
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
            MenuKit.LoadArt(backdropArt, d.Value<string>("artCard"), d.Value<string>("artSet"), "art_crop", 1f, 0.6f);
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
            });
        }

        // ================================================================== deck viewer / editor

        /// <summary>Opens a deck's list (id), or an empty editor for a new/imported deck (id null).</summary>
        void OpenEditor(string id, bool edit)
        {
            UIKit.Clear(overlay);
            editorId = id;
            editing = edit || id == null;
            editorDeck = null;
            var shade = UIKit.Panel("Shade", overlay, MenuKit.Shade);
            shade.rectTransform.Fill();
            var panel = MenuKit.RoundPanel("DeckEditor", overlay, new Color32(16, 19, 42, 252));
            panel.rectTransform.Place(100, 30, 1700, 1000);
            editor = panel.rectTransform;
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
            artFrame.rectTransform.Place(-560, 150, 440, 614);
            editorArt = MenuKit.Art("Art", artFrame.transform);
            editorArt.rectTransform.Fill(8);
            if (known != null) MenuKit.LoadArt(editorArt, known.Value<string>("artCard"), known.Value<string>("artSet"), "normal", 1f, 0.5f, true);

            nameInput = MenuKit.Input("Name", editor, "Deck name", 26);
            nameInput.GetComponent<RectTransform>().Place(-560, -200, 440, 56);
            nameInput.text = editorDeck?.Value<string>("name") ?? known?.Value<string>("name") ?? "Imported deck";
            nameInput.interactable = editing;

            editorStatus = UIKit.Label("Status", editor, "", 18, Theme.TextDim, TextAnchor.UpperLeft);
            editorStatus.rectTransform.Place(-560, -330, 440, 190);

            // Right column: the list (view) or a text box (edit).
            if (editing)
            {
                var hint = UIKit.Label("Hint", editor,
                    "Paste a decklist (Ctrl+V). One card per line, like \"1 Sol Ring\". Put your commander under a line that says \"Commander\".\n" +
                    "Lists exported from most deck websites work as they are. Unknown cards are skipped and listed on the left.",
                    18, Theme.TextDim, TextAnchor.UpperLeft);
                hint.rectTransform.Place(260, 445, 1080, 60);
                textInput = MenuKit.Input("List", editor, "Commander\n1 Your Commander\n\nDeck\n1 Sol Ring\n1 Command Tower\n...", 19, true);
                textInput.GetComponent<RectTransform>().Place(260, 30, 1080, 750);
                textInput.text = editorDeck?.Value<string>("text") ?? "";
                if (editorId == null) textInput.Select();
            }
            else
            {
                cardList = UIKit.ScrollList("Cards", editor, out _);
                ((RectTransform)cardList.parent.parent).Place(260, 30, 1080, 830);
                cardList.GetComponent<VerticalLayoutGroup>().spacing = 2;
                if (editorDeck != null) FillCardList(cardList);
            }

            // Bottom buttons.
            float x = 620;
            Button Bottom(string text, Action a, float w, bool primary = false)
            {
                var b = MenuKit.Btn(text, editor, text, a, 21, null, primary);
                b.GetComponent<RectTransform>().Place(x - w / 2, -445, w, 60);
                x -= w + 16;
                return b;
            }
            saveBtn = null;
            if (editing)
            {
                saveBtn = Bottom("Save deck", SaveEditor, 220, true);
                Bottom("Paste from clipboard", () => { textInput.text = GUIUtility.systemCopyBuffer; }, 260);
                Bottom("Cancel", () =>
                {
                    if (editorId == null) CloseEditor();
                    else { editing = false; BuildEditorBody(); if (editorDeck != null) FillEditor(editorDeck); }
                }, 160);
            }
            else
            {
                Bottom("Close", CloseEditor, 160);
                Bottom("Use for Play", () => { selectedId = editorId; UseSelected(); }, 200, true);
                if (mine) Bottom("Edit list", () => { editing = true; BuildEditorBody(); if (editorDeck != null) FillEditor(editorDeck); }, 170);
                else Bottom("Make an editable copy", () => { selectedId = editorId; CloneSelected(); CloseEditor(); }, 270);
                Bottom("Copy list", () =>
                {
                    if (editorDeck == null) return;
                    GUIUtility.systemCopyBuffer = editorDeck.Value<string>("text");
                    toast("Decklist copied.", Theme.Aether);
                }, 160);
            }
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
            editorGems = MenuKit.Gems(editor, d.Value<string>("colors"), -560, -248, 28);
        }

        /// <summary>Shows the deck's list grouped by type; hovering a card shows it on the left.</summary>
        void FillCardList(RectTransform list)
        {
            UIKit.Clear(list);
            var scroll = list.GetComponentInParent<ScrollRect>();
            string text = editorDeck?.Value<string>("text") ?? "";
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

        // ================================================================== About

        void BuildAbout()
        {
            var title = UIKit.Label("Title", content, "About Battle for the Planes", 44, Theme.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            title.rectTransform.Place(-200, 460, 1240, 60);

            var panel = MenuKit.RoundPanel("AboutPanel", content, MenuKit.Card);
            panel.rectTransform.Place(0, 20, 1440, 760);
            string body =
                "A free, open-source, fan-made Commander game. You play against a computer opponent on an animated playmat.\n\n" +
                "<b>Free forever.</b> No purchases, no ads, no paid extras of any kind.\n\n" +
                "<b>Rules engine:</b> Forge (github.com/Card-Forge/forge), licensed GPL-3.0. It knows the rules of 30,000+ cards and brings the AI opponent.\n" +
                "<b>Card images:</b> downloaded while you play from Scryfall (scryfall.com). Not included with the game.\n" +
                "<b>Ready-made decks:</b> the Commander precon lists that come with Forge.\n\n" +
                "<color=#D6B062><b>Fan Content notice</b></color>\n" + PlanesApp.Disclaimer;
            var t = UIKit.Label("Body", panel.transform, body, 24, Theme.Text, TextAnchor.UpperLeft);
            t.supportRichText = true;
            t.rectTransform.Fill(40);
        }

        // ================================================================== game-mode picker

        struct Mode
        {
            public string Title, Detail;
            public bool Ready;
        }

        static readonly Mode[] Modes =
        {
            new Mode { Title = "Commander Duel", Detail = "You against one AI opponent. 40 life, 100-card decks.", Ready = true },
            new Mode { Title = "Commander Free-for-All", Detail = "You against three AI opponents at one table.", Ready = false },
            new Mode { Title = "Team Battle", Detail = "Two teams of two share a life total.", Ready = false },
            new Mode { Title = "Play with Friends", Detail = "Invite friends to a game online.", Ready = false },
            new Mode { Title = "Practice", Detail = "Play your deck alone to test draws and combos.", Ready = false },
        };

        void OpenModePicker()
        {
            if (decks == null || StartingGame) return;
            UIKit.Clear(overlay);
            editor = null;
            var shade = UIKit.Panel("Shade", overlay, MenuKit.Shade);
            shade.rectTransform.Fill();
            shade.gameObject.AddComponent<Button>().onClick.AddListener(CloseOverlay);
            var panel = MenuKit.RoundPanel("ModePicker", overlay, new Color32(16, 19, 42, 252));
            panel.rectTransform.Place(100, 40, 1240, 820);
            var o = panel.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(Theme.Aether.r, Theme.Aether.g, Theme.Aether.b, 0.5f);
            o.effectDistance = new Vector2(2, -2);

            var title = UIKit.Label("Title", panel.transform, "Choose a game mode", 38, Theme.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            title.rectTransform.Place(-200, 355, 760, 56);

            for (int i = 0; i < Modes.Length; i++)
            {
                int index = i;
                var m = Modes[i];
                bool sel = i == modeIndex;
                var row = MenuKit.RoundPanel("Mode" + i, panel.transform,
                    sel ? new Color32(30, 70, 76, 255) : (m.Ready ? new Color32(30, 34, 66, 255) : new Color32(22, 24, 44, 255)));
                row.rectTransform.Place(-320, 240 - i * 122, 540, 108);
                var b = row.gameObject.AddComponent<Button>();
                b.onClick.AddListener(() =>
                {
                    if (!Modes[index].Ready) { toast(Modes[index].Title + " is coming soon.", Theme.TextDim); return; }
                    modeIndex = index;
                    OpenModePicker();
                });
                if (sel)
                {
                    var stripe = UIKit.Panel("Stripe", row.transform, Theme.Aether);
                    stripe.rectTransform.Place(-264, 0, 6, 80);
                }
                var t = UIKit.Label("Title", row.transform, m.Title, 26, m.Ready ? Theme.Text : Theme.TextDim, TextAnchor.MiddleLeft, FontStyle.Bold);
                t.rectTransform.Place(-20, 18, 450, 36);
                var dsc = UIKit.Label("Detail", row.transform, m.Detail, 17, Theme.TextDim, TextAnchor.MiddleLeft);
                dsc.rectTransform.Place(-20, -22, 450, 40);
                if (!m.Ready) Badge(row.transform, "SOON", new Color32(60, 60, 90, 255), Theme.TextDim, 220, 30, 70);
            }

            // Right side: setup for the chosen mode.
            var setup = MenuKit.RoundPanel("Setup", panel.transform, new Color32(10, 12, 28, 255));
            setup.rectTransform.Place(310, -10, 580, 700);
            var st = UIKit.Label("SetupTitle", setup.transform, Modes[modeIndex].Title, 30, Theme.Brass, TextAnchor.MiddleLeft, FontStyle.Bold);
            st.rectTransform.Place(0, 310, 520, 44);

            var yours = Find(PlayDeckId);
            var yl = UIKit.Label("YourDeckLabel", setup.transform, "YOUR DECK", 16, Theme.TextDim, TextAnchor.MiddleLeft, FontStyle.Bold);
            yl.rectTransform.Place(0, 262, 520, 24);
            var deckBox = MenuKit.RoundPanel("YourDeck", setup.transform, MenuKit.Card);
            deckBox.rectTransform.Place(0, 160, 520, 170);
            deckBox.gameObject.AddComponent<RectMask2D>();
            var art = MenuKit.Art("Art", deckBox.transform);
            art.rectTransform.Fill(4);
            if (yours != null) MenuKit.LoadArt(art, yours.Value<string>("artCard"), yours.Value<string>("artSet"), "art_crop", 0.55f, 0.6f, true);
            var yn = UIKit.Label("Name", deckBox.transform, yours != null ? DisplayName(yours.Value<string>("name")) : "Random precon", 26, Theme.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            yn.rectTransform.Place(-10, 30, 480, 40);
            yn.gameObject.AddComponent<Shadow>().effectColor = Color.black;
            var yc = UIKit.Label("Cmd", deckBox.transform, yours != null ? Commanders(yours) : "A different deck each game", 18, Theme.Aether, TextAnchor.MiddleLeft);
            yc.rectTransform.Place(-10, -8, 480, 28);
            yc.gameObject.AddComponent<Shadow>().effectColor = Color.black;
            var change = MenuKit.Btn("Change", deckBox.transform, "Change", () => { CloseOverlay(); ShowPage(Page.Decks); }, 18);
            change.GetComponent<RectTransform>().Place(180, -52, 130, 44);

            var ol = UIKit.Label("OppLabel", setup.transform, "OPPONENT (FORGE AI)", 16, Theme.TextDim, TextAnchor.MiddleLeft, FontStyle.Bold);
            ol.rectTransform.Place(0, 52, 520, 24);
            var mode = (Opponent)PlayerPrefs.GetInt(PrefOppMode, 0);
            OppChoice(setup.transform, "Random precon", Opponent.Random, mode, -180, 10);
            OppChoice(setup.transform, "Mirror match", Opponent.Mirror, mode, 0, 10);
            OppChoice(setup.transform, "Pick a deck", Opponent.Chosen, mode, 180, 10);
            var opp = Find(PlayerPrefs.GetString(PrefOppDeck, ""));
            string oppText = mode == Opponent.Random ? "The AI gets a random ready-made deck."
                : mode == Opponent.Mirror ? "The AI plays a copy of your deck."
                : opp != null ? "The AI plays " + DisplayName(opp.Value<string>("name")) + " (" + Commanders(opp) + ")."
                : "Click \"Pick a deck\" to choose the AI's deck.";
            var oppInfo = UIKit.Label("OppInfo", setup.transform, oppText, 18, Theme.Text, TextAnchor.UpperLeft);
            oppInfo.rectTransform.Place(0, -60, 520, 50);

            var pl = UIKit.Label("PlaymatLabel", setup.transform, "PLAYMAT", 16, Theme.TextDim, TextAnchor.MiddleLeft, FontStyle.Bold);
            pl.rectTransform.Place(0, -108, 520, 24);
            Button matBtn = null;
            matBtn = MenuKit.Btn("Playmat", setup.transform, Playmats.Current.Name + "   (click to change)", () =>
            {
                Playmats.Next();
                UIKit.SetButtonText(matBtn, Playmats.Current.Name + "   (click to change)");
            }, 19);
            matBtn.GetComponent<RectTransform>().Place(0, -148, 520, 46);

            startStatus = UIKit.Label("StartStatus", setup.transform, "", 18, Theme.Aether);
            startStatus.rectTransform.Place(0, -195, 520, 28);
            startBtn = MenuKit.Btn("Start", setup.transform, "START GAME", StartGame, 34, MenuKit.Teal, true);
            startBtn.GetComponent<RectTransform>().Place(0, -275, 520, 90);

            var close = MenuKit.Btn("Close", panel.transform, "Close", CloseOverlay, 20);
            close.GetComponent<RectTransform>().Place(520, 355, 140, 48);
        }

        void OppChoice(Transform parent, string text, Opponent value, Opponent current, float x, float y)
        {
            var b = MenuKit.Btn("Opp" + value, parent, text, () =>
            {
                PlayerPrefs.SetInt(PrefOppMode, (int)value);
                PlayerPrefs.Save();
                if (value == Opponent.Chosen) OpenOpponentList();
                else OpenModePicker();
            }, 18, value == current ? MenuKit.Teal : new Color32(30, 34, 66, 255));
            b.GetComponent<RectTransform>().Place(x, y, 166, 50);
        }

        void OpenOpponentList()
        {
            var shade = UIKit.Panel("Shade2", overlay, MenuKit.Shade);
            shade.rectTransform.Fill();
            var panel = MenuKit.RoundPanel("OpponentList", overlay, new Color32(16, 19, 42, 255));
            panel.rectTransform.Place(100, 40, 760, 860);
            var title = UIKit.Label("Title", panel.transform, "Pick the AI's deck", 30, Theme.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            title.rectTransform.Place(-90, 385, 540, 44);
            var close = MenuKit.Btn("Back", panel.transform, "Back", OpenModePicker, 18);
            close.GetComponent<RectTransform>().Place(290, 385, 120, 44);
            var box = MenuKit.Input("Search", panel.transform, "Search", 20);
            box.GetComponent<RectTransform>().Place(0, 325, 700, 50);
            var list = UIKit.ScrollList("Decks", panel.transform, out _);
            ((RectTransform)list.parent.parent).Place(0, -60, 700, 700);
            void Fill(string q)
            {
                UIKit.Clear(list);
                q = (q ?? "").Trim().ToLowerInvariant();
                foreach (var d in decks.OfType<JObject>())
                {
                    string hay = (d.Value<string>("name") + " " + Commanders(d)).ToLowerInvariant();
                    if (q.Length > 0 && !hay.Contains(q)) continue;
                    string id = d.Value<string>("id");
                    var b = MenuKit.Btn("Deck", list, DisplayName(d.Value<string>("name")) +
                        "\n<size=15><color=#A0A0BE>" + Commanders(d) + (IsMine(d) ? "  ·  mine" : "") + "</color></size>", () =>
                    {
                        PlayerPrefs.SetString(PrefOppDeck, id);
                        PlayerPrefs.SetInt(PrefOppMode, (int)Opponent.Chosen);
                        PlayerPrefs.Save();
                        OpenModePicker();
                    }, 20);
                    b.GetComponentInChildren<Text>().supportRichText = true;
                    UIKit.Height(b, 62);
                }
            }
            box.onValueChanged.AddListener(Fill);
            Fill("");
        }

        void CloseOverlay()
        {
            UIKit.Clear(overlay);
            editor = null;
            startBtn = null;
            startStatus = null;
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

        // ================================================================== small dialog

        void Dialog(string text, string confirm, Action onConfirm)
        {
            var shade = UIKit.Panel("DialogShade", overlay, MenuKit.Shade);
            shade.rectTransform.Fill();
            var panel = MenuKit.RoundPanel("Dialog", overlay, new Color32(20, 24, 50, 255));
            panel.rectTransform.Place(100, 0, 640, 300);
            var t = UIKit.Label("Text", panel.transform, text, 26, Theme.Text);
            t.rectTransform.Place(0, 50, 580, 140);
            void Close()
            {
                UnityEngine.Object.Destroy(shade.gameObject);
                UnityEngine.Object.Destroy(panel.gameObject);
            }
            var yes = MenuKit.Btn("Yes", panel.transform, confirm, () => { Close(); onConfirm(); }, 22, new Color32(150, 50, 60, 255));
            yes.GetComponent<RectTransform>().Place(-130, -90, 220, 60);
            var no = MenuKit.Btn("No", panel.transform, "Cancel", Close, 22);
            no.GetComponent<RectTransform>().Place(130, -90, 220, 60);
        }
    }
}
