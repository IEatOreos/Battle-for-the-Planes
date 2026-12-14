// Battle for the Planes - the main menu: Home, Decks, AI Opponent, Settings and About pages, the Play button
// and the battle setup window (the AI Opponent page is in MainMenuOpponent.cs). PlanesApp creates it once
// the rules engine is connected and passes it the engine's deck messages. Everything here is built from
// code; no scenes or prefabs needed.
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
    public partial class MainMenu
    {
        enum Page { Home, Profile, Decks, Packs, Store, Mastery, Achievements, Opponent }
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
        readonly HashSet<char> colorFilter = new HashSet<char>();
        readonly Dictionary<char, Image> filterGems = new Dictionary<char, Image>();
        RectTransform grid;
        Text countLabel, selectedLabel;
        Button useBtn, viewBtn, cloneBtn, deleteBtn, exportBtn;

        // the deck editor (DeckBuilder.cs), opened over the whole menu
        DeckBuilder builder;
        string[] formats = { "Freeform", "Standard", "Pioneer", "Modern", "Legacy", "Vintage", "Pauper" };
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
            if (first) RequestPackSets();
            if (!string.IsNullOrEmpty(PlayDeckId) && !IsMine(Find(PlayDeckId))) PlayerPrefs.DeleteKey(PrefPlayDeck);
            if (selectedId != null && Find(selectedId) == null) selectedId = null;
            if (first || pageHolder == null) Show();
            else if (page == Page.Decks && grid == null) ShowPage(Page.Decks);    // the starter picker gives way to the grid
            else if (page == Page.Decks) { RebuildGrid(); UpdateActions(); }
            else if (page == Page.Home && !BuilderOpen) ShowPage(Page.Home);
            UpdatePlaySub();
        }

        /// <summary>The 60-card formats the engine offers (from its welcome message).</summary>
        public void SetFormats(IEnumerable<string> list)
        {
            var f = list != null ? list.ToArray() : null;
            if (f != null && f.Length > 0) formats = f;
        }

        /// <summary>True while the deck editor covers the menu.</summary>
        public bool BuilderOpen { get { return builder != null && builder.IsOpen; } }

        /// <summary>Builds the whole menu again, on the current page (after a game, for example).</summary>
        public void Show()
        {
            StartingGame = false;
            layer.gameObject.SetActive(true);
            UIKit.Clear(layer);
            navButtons.Clear();
            builder = null;
            BuildFrame();
            ShowPage(page);
        }

        /// <summary>Messages from the engine about decks.</summary>
        public void OnMessage(JObject msg)
        {
            if (OnMetaMessage(msg)) return;
            if (BuilderOpen && builder.OnMessage(msg)) return;
            switch (msg.Value<string>("type"))
            {
                case "deck":
                {
                    var d = (JObject)msg["deck"];
                    FillDeckContents(d);
                    if (pendingClipboardDeck != null && d.Value<string>("id") == pendingClipboardDeck)
                    {
                        GUIUtility.systemCopyBuffer = d.Value<string>("text");
                        toast("Decklist copied. Paste it anywhere with Ctrl+V.", Theme.Aether);
                        pendingClipboardDeck = null;
                    }
                    break;
                }
                case "deck_saved":
                {
                    var d = (JObject)msg["deck"];
                    string id = d.Value<string>("id");
                    selectedId = id;
                    if (StarterSaved(d)) break;
                    Profile.NoteDeckSaved();
                    var warnings = msg["warnings"] as JArray;
                    string extra = warnings != null && warnings.Count > 0 ? " (" + warnings.Count + " note" + (warnings.Count > 1 ? "s" : "") + ")" : "";
                    toast("Saved \"" + d.Value<string>("name") + "\"" + extra, Theme.Aether);
                    break;
                }
                case "deck_deleted":
                    toast("Deck deleted.", Theme.TextDim);
                    break;
                case "deck_error":
                {
                    StarterFailed();
                    string text = msg.Value<string>("message");
                    var warnings = msg["warnings"] as JArray;
                    if (warnings != null && warnings.Count > 0) text += "\n" + string.Join("\n", warnings.Select(w => (string)w));
                    toast(text, Theme.Danger);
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

        /// <summary>The deck Play uses: the one chosen on the Decks page, or else one of the player's decks that is
        /// ready to play. Empty when the player has no deck yet (before picking a starter).</summary>
        string PlayDeckId
        {
            get
            {
                string id = PlayerPrefs.GetString(PrefPlayDeck, "");
                if (IsMine(Find(id))) return id;
                var d = Profile.Data.RecentDecks.Select(Find).FirstOrDefault(x => IsMine(x) && Missing(x) == 0)
                        ?? (decks != null ? decks.OfType<JObject>().FirstOrDefault(x => IsMine(x) && Missing(x) == 0) : null);
                return d != null ? d.Value<string>("id") : "";
            }
        }

        JObject Find(string id)
        {
            if (decks == null || string.IsNullOrEmpty(id)) return null;
            return decks.OfType<JObject>().FirstOrDefault(d => d.Value<string>("id") == id);
        }

        static bool IsMine(JObject d) { return d != null && d.Value<string>("source") == "custom"; }

        /// <summary>Cards in one of the player's decks that they haven't earned yet (0: ready to play).</summary>
        static int Missing(JObject d) { return d != null ? d.Value<int?>("missing") ?? 0 : 0; }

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

        /// <summary>A 60-card deck (the rest are Commander decks).</summary>
        static bool IsConstructed(JObject d) { return d != null && d.Value<string>("kind") == "constructed"; }

        /// <summary>The line under a deck's name: who leads it, or which 60-card format it is built for.</summary>
        static string Subtitle(JObject d)
        {
            if (!IsConstructed(d)) return Commanders(d);
            string f = d.Value<string>("format");
            return (string.IsNullOrEmpty(f) || f == "Freeform" ? "60-card deck" : f + "  ·  60-card deck");
        }

        static string GameLine(JObject d) { return IsConstructed(d) ? "60-card Duel" : "Commander Duel"; }

        /// <summary>A small all-caps caption above a block ("YOUR DECK").</summary>
        static Text Caption(Transform parent, string text, float x, float y, float width)
        {
            var t = UIKit.Label("Caption", parent, text, 16, Theme.Brass, TextAnchor.MiddleLeft, FontStyle.Bold);
            t.rectTransform.Place(x + width / 2, y, width, 24);
            return t;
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
            if (NeedsStarter) { BuildStarterPicker(); return; }
            MenuKit.Heading(content, "Decks", -790, 468, 240, 44);

            var searchBox = MenuKit.Input("Search", content, "Search name, commander or format", 20);
            searchBox.GetComponent<RectTransform>().Place(-380, 468, 400, 52);
            searchBox.text = search;
            searchBox.onValueChanged.AddListener(v => { search = v ?? ""; RebuildGrid(); });
            var glass = UIKit.Icon("SearchIcon", searchBox.transform, "search", Theme.TextDim, 24);
            glass.rectTransform.Place(176, 0, 24, 24);

            var owned = UIKit.Label("Collection", content, Profile.CollectionByName().Count.ToString("N0") + " different cards earned",
                19, Theme.TextDim, TextAnchor.MiddleLeft);
            owned.rectTransform.Place(50, 468, 400, 40);
            tip.Attach(owned.gameObject.AddComponent<Button>(), () => "Your collection",
                () => "Decks use the cards you've earned from packs, rewards and your starter decks. Basic lands are always free. " +
                      "The ready-made decks belong to the AI opponents.", null, null, Tooltip.Side.Below, 360);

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
            ActionButton(bar, "Import", () => NewDeckDialog(), -130, 130, false);
            exportBtn = ActionButton(bar, "Export", ExportSelected, 15, 130, false);
            cloneBtn = ActionButton(bar, "Clone", CloneSelected, 160, 130, false);
            deleteBtn = ActionButton(bar, "Delete", ConfirmDelete, 305, 130, false);
            viewBtn = ActionButton(bar, "Edit deck", () => OpenBuilder(selectedId), 470, 170, false);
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
                if (!IsMine(d)) continue;      // the ready-made decks belong to the AI opponents
                string colors = d.Value<string>("colors") ?? "";
                if (colorFilter.Count > 0)
                {
                    bool ok = colorFilter.All(c => c == 'C' ? colors.Length == 0 : colors.IndexOf(c) >= 0);
                    if (!ok) continue;
                }
                if (q.Length > 0)
                {
                    string hay = (d.Value<string>("name") + " " + Subtitle(d)).ToLowerInvariant();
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
            addBtn.onClick.AddListener(() => NewDeckDialog());
            var plus = UIKit.Title("Plus", add.transform, "+", 110, Theme.Aether);
            plus.rectTransform.Place(0, 34, 200, 130);
            var addText = UIKit.Label("Text", add.transform, "New deck\n<size=16><color=#A0A2C0>build one or paste a list</color></size>", 22, Theme.Text);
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
                if (selectedId == id) { OpenBuilder(id); return; } // second click opens the deck editor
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

            if (inPlay) MenuKit.Badge(tile.transform, "PLAYING", Theme.Brass, new Color32(30, 22, 10, 255), -94, 94, 96);
            if (Missing(d) > 0) MenuKit.Badge(tile.transform, "MISSING " + Missing(d), Theme.Danger, Color.white, 0, -36, 150);
            if (!string.IsNullOrEmpty(d.Value<string>("problem"))) MenuKit.Badge(tile.transform, "!", Theme.Danger, Color.white, -128, -36, 26);

            var name = UIKit.Label("Name", tile.transform, DisplayName(d.Value<string>("name")), 20, Theme.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            name.rectTransform.Place(0, -71, 296, 30);
            var cmd = UIKit.Label("Commander", tile.transform, Subtitle(d), 15, Theme.TextDim);
            cmd.rectTransform.Place(0, -99, 296, 22);
        }

        void UpdateActions()
        {
            var d = Find(selectedId);
            if (selectedLabel != null)
                selectedLabel.text = d == null ? "Select a deck (click it again to open it)" : DisplayName(d.Value<string>("name"));
            if (useBtn == null) return;
            useBtn.interactable = d != null && Missing(d) == 0;
            viewBtn.interactable = d != null;
            cloneBtn.interactable = d != null;
            exportBtn.interactable = d != null;
            deleteBtn.interactable = IsMine(d);
            UIKit.SetButtonText(useBtn, Missing(d) > 0 ? Missing(d) + " cards missing" : d != null && d.Value<string>("id") == PlayDeckId ? "In use for Play" : "Use this deck");
            UIKit.SetButtonText(viewBtn, "Edit deck");
            if (d != null && Missing(d) > 0 && selectedLabel != null)
                selectedLabel.text = DisplayName(d.Value<string>("name")) + "  <size=17><color=#E07060>" + Missing(d) + " cards you haven't earned yet</color></size>";
        }

        void UseSelected()
        {
            var d = Find(selectedId);
            if (d == null || Missing(d) > 0) return;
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

        // ================================================================== the deck editor
        // The editor itself is DeckBuilder.cs; the menu opens it over everything and hears when it closes.

        DeckBuilder NewBuilder()
        {
            UIKit.Clear(overlay);
            builder = new DeckBuilder(overlay, send, toast, OnBuilderClosed);
            builder.SetFormats(formats);
            return builder;
        }

        /// <summary>Opens a deck in the editor. One of your decks is edited in place; a ready-made deck opens as your own copy.</summary>
        void OpenBuilder(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            NewBuilder().Open(id);
        }

        void OnBuilderClosed(string savedId)
        {
            builder = null;
            if (!string.IsNullOrEmpty(savedId)) selectedId = savedId;
            ShowPage(page == Page.Opponent ? Page.Opponent : Page.Decks);   // back where the editor was opened from
        }

        /// <summary>Asks what kind of deck to start: Commander or a 60-card deck (and its format), then opens the editor.</summary>
        void NewDeckDialog(string name = null, int kind = 0, string format = null)
        {
            UIKit.Clear(overlay);
            MenuKit.Veil(overlay, CloseOverlay, 0.72f);
            var win = MenuKit.Window("NewDeck", overlay);
            win.Place(0, 0, 980, 640);
            MenuKit.FadeIn(win, 0.16f, 8f);
            MenuKit.Heading(win, "New deck", -430, 256, 600, 40);
            var close = MenuKit.IconBtn("Close", win, "close", CloseOverlay, 46);
            close.GetComponent<RectTransform>().Place(432, 256, 46, 46);
            MenuKit.Divider(win, 0, 208, 880);

            Caption(win, "NAME", -430, 170, 300);
            var box = MenuKit.Input("Name", win, "Deck name", 24);
            box.GetComponent<RectTransform>().Place(0, 122, 860, 56);
            box.text = name ?? "New deck";
            box.characterLimit = 60;

            Caption(win, "KIND OF DECK", -430, 62, 300);
            var seg = MenuKit.Segmented("Kind", win, new[] { "Commander  ·  100 cards", "60-card deck" }, kind,
                i => NewDeckDialog(box.text, i, format), 860, 52, 20);
            seg.anchoredPosition = new Vector2(0, 18);
            string chosen = format ?? formats[0];
            string about;
            if (kind == 0)
            {
                about = "One legendary commander and 99 other cards, one copy of each (any number of basic lands), all inside your " +
                        "commander's colors. You start at 40 life.";
            }
            else
            {
                Caption(win, "FORMAT", -430, -42, 300);
                int index = Mathf.Max(0, Array.IndexOf(formats, chosen));
                var fseg = MenuKit.Segmented("Format", win, formats, index, i => NewDeckDialog(box.text, 1, formats[i]), 860, 46, formats.Length > 7 ? 15 : 17);
                fseg.anchoredPosition = new Vector2(0, -82);
                about = "At least 60 cards, up to four copies of each, with a sideboard of up to 15. You start at 20 life. " +
                        (chosen == "Freeform" ? "Freeform allows every card." : chosen + " decides which cards are allowed.");
            }
            var info = UIKit.Label("About", win, about, 19, Theme.TextDim, TextAnchor.UpperLeft);
            info.rectTransform.Place(0, kind == 0 ? -70 : -158, 860, 70);

            Action<bool> start = paste =>
            {
                string deckName = string.IsNullOrWhiteSpace(box.text) ? "New deck" : box.text.Trim();
                var b = NewBuilder();
                b.OpenNew(kind == 0 ? "commander" : "constructed", kind == 0 ? null : chosen, deckName, null, paste);
            };
            var go = MenuKit.Btn("Start", win, "Start building", () => start(false), 24, null, true);
            go.GetComponent<RectTransform>().Place(280, -256, 300, 66);
            var pasteBtn = MenuKit.Btn("Paste", win, "Paste a decklist", () => start(true), 21);
            pasteBtn.GetComponent<RectTransform>().Place(-10, -256, 250, 60);
            var cancel = MenuKit.Btn("Cancel", win, "Cancel", CloseOverlay, 21);
            cancel.GetComponent<RectTransform>().Place(-330, -256, 200, 60);
        }

        // ================================================================== battle setup

        void OpenBattleSetup()
        {
            if (decks == null || StartingGame) return;
            UIKit.Clear(overlay);
            if (backdrop != null) backdrop.Show("battle", 0.30f);
            MenuKit.Veil(overlay, CloseOverlay, 0.62f);
            var win = MenuKit.Window("BattleSetup", overlay);
            win.Place(0, 0, 1560, 920);
            MenuKit.FadeIn(win, 0.18f, 10f);

            MenuKit.Heading(win, "Battle setup", -720, 396, 700, 40);
            var yours = Find(PlayDeckId);
            bool sixty = IsConstructed(yours);
            var facts = UIKit.Label("Facts", win, sixty ? "60-card Duel   ·   you against one AI opponent   ·   20 life, 60-card decks"
                : "Commander Duel   ·   you against one AI opponent   ·   40 life, 100-card decks", 20, Theme.TextDim, TextAnchor.MiddleLeft);
            facts.rectTransform.Place(-220, 352, 1000, 28);
            var close = MenuKit.IconBtn("Close", win, "close", CloseOverlay, 48);
            close.GetComponent<RectTransform>().Place(716, 396, 48, 48);
            MenuKit.Divider(win, 0, 322, 1460);

            // ---- left: your deck, the opponent, Start
            Caption(win, "YOUR DECK", -720, 290, 300);
            var deckBox = MenuKit.RoundPanel("YourDeck", win, MenuKit.Card);
            deckBox.rectTransform.Place(-400, 180, 640, 180);
            var mask = UIKit.Rect("ArtMask", deckBox.transform).Fill(4);
            mask.gameObject.AddComponent<RectMask2D>();
            var art = MenuKit.Art("Art", mask);
            art.rectTransform.Fill();
            if (yours != null) MenuKit.LoadArt(art, yours.Value<string>("artCard"), yours.Value<string>("artSet"), "art_crop", 0.55f, 0.6f, true);
            var yn = UIKit.Title("Name", deckBox.transform, yours != null ? DisplayName(yours.Value<string>("name")) : "No deck yet", 26, Theme.Text, TextAnchor.MiddleLeft);
            yn.rectTransform.Place(-10, 34, 580, 40);
            MenuKit.Shadowed(yn, 1f);
            var yc = UIKit.Label("Cmd", deckBox.transform, yours != null ? Subtitle(yours) : "Pick your starter deck on the Decks page", 19, Theme.Aether, TextAnchor.MiddleLeft);
            yc.rectTransform.Place(-10, -4, 580, 28);
            MenuKit.Shadowed(yc, 1f);
            if (yours != null)
            {
                var gems = MenuKit.Gems(deckBox.transform, yours.Value<string>("colors"), 0, -50, 26);
                gems.anchoredPosition = new Vector2(-300 + gems.sizeDelta.x / 2, -50);
            }
            var change = MenuKit.Btn("Change", deckBox.transform, "Change", () => { CloseOverlay(); ShowPage(Page.Decks); }, 18);
            change.GetComponent<RectTransform>().Place(236, -54, 136, 44);

            // the opponent, as set up on the AI Opponent page; Edit goes there
            var mode = OppMode;
            var opp = OppDeck(sixty);
            OpponentSummary(win, yours, sixty);
            startStatus = UIKit.Label("StartStatus", win, "", 19, Theme.Aether);
            startStatus.rectTransform.Place(-400, -238, 640, 28);
            startBtn = MenuKit.Btn("Start", win, "START GAME", StartGame, 36, null, true);
            startBtn.GetComponent<RectTransform>().Place(-400, -326, 640, 112);
            startBtn.GetComponentInChildren<Text>().font = Theme.FontTitle;
            bool canStart = yours != null && Missing(yours) == 0 && (mode != Opponent.Chosen || opp != null);
            startBtn.interactable = canStart;
            if (yours == null) startStatus.text = "Pick your starter deck on the Decks page first.";
            else if (Missing(yours) > 0) startStatus.text = "Your deck has " + Missing(yours) + " cards you haven't earned yet.";
            else if (!canStart) startStatus.text = "Pick a deck for the AI to start.";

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

        /// <summary>The list of decks the AI can play; picking one (or Back) runs <paramref name="back"/>.</summary>
        void OpenOpponentList(Action back)
        {
            UIKit.Clear(overlay);
            MenuKit.Veil(overlay, null, 0.72f);
            var win = MenuKit.Window("OpponentList", overlay);
            win.Place(0, 0, 800, 920);
            MenuKit.FadeIn(win, 0.18f, 10f);
            MenuKit.Heading(win, "Pick the AI's deck", -350, 404, 560, 34);
            var close = MenuKit.Btn("Back", win, "Back", back, 18);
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
                bool sixty = IsConstructed(Find(PlayDeckId));
                foreach (var d in decks.OfType<JObject>())
                {
                    if (IsConstructed(d) != sixty) continue;          // only decks for the same kind of game
                    string hay = (d.Value<string>("name") + " " + Subtitle(d)).ToLowerInvariant();
                    if (q.Length > 0 && !hay.Contains(q)) continue;
                    string id = d.Value<string>("id");
                    var b = MenuKit.Btn("Deck", list, DisplayName(d.Value<string>("name")) +
                        "\n<size=15><color=#A0A2C0>" + Subtitle(d) + (IsMine(d) ? "  ·  mine" : "") + "</color></size>", () =>
                    {
                        PlayerPrefs.SetString(PrefOppDeck, id);
                        PlayerPrefs.SetInt(PrefOppMode, (int)Opponent.Chosen);
                        PlayerPrefs.Save();
                        back();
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
            builder = null;
            startBtn = null;
            startStatus = null;
            if (backdrop != null) backdrop.ShowMenu(BackdropFor(page), page == Page.Home ? 0.34f : 0.50f);
        }

        void StartGame()
        {
            string deck = PlayDeckId;
            if (string.IsNullOrEmpty(deck)) return;     // no deck of your own yet: Start is off
            var mode = (Opponent)PlayerPrefs.GetInt(PrefOppMode, 0);
            string opp = mode == Opponent.Mirror ? deck
                : mode == Opponent.Chosen ? PlayerPrefs.GetString(PrefOppDeck, null) : null;
            if (string.IsNullOrEmpty(opp)) opp = null;
            var oppDeck = Find(opp);
            if (mode == Opponent.Chosen && oppDeck != null && IsConstructed(oppDeck) != IsConstructed(Find(deck))) opp = null;
            StartingGame = true;
            if (startBtn != null) startBtn.interactable = false;
            SetStartStatus("Shuffling up...");
            Profile.NotePlayed(deck);
            send(new { type = "start_game", deck, opponentDeck = opp, opponent = AiSetup.ForStart() });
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
