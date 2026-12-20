// Battle for the Planes - the main menu: Home, Decks, AI Opponent, Settings and About pages, the Play button
// and the battle setup window (the AI Opponent page is in MainMenuOpponent.cs, the battle setup window's
// layout in MainMenuMatchSetup.cs). PlanesApp creates it once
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
using UnityEngine.EventSystems;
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
        int tipIndex;

        // Decks page state
        string selectedId;
        string search = "";
        readonly HashSet<char> colorFilter = new HashSet<char>();
        readonly Dictionary<char, Image> filterGems = new Dictionary<char, Image>();
        RectTransform grid;
        Text countLabel, selectedLabel;
        Button useBtn, viewBtn, cloneBtn, deleteBtn, exportBtn;
        InputField deckSearchBox;
        // the tiles on show, in order (the New deck tile first), so a change of selection can restyle two tiles
        // instead of building the grid again (which would throw away the keyboard focus)
        readonly List<KeyValuePair<string, RectTransform>> tileOrder = new List<KeyValuePair<string, RectTransform>>();
        readonly Dictionary<string, DeckTile> tiles = new Dictionary<string, DeckTile>();
        LibraryPlace pendingPlace;      // where to put the scroll and the focus once the grid has been laid out
        LibraryPlace editorReturn;      // where the player was when the deck editor opened from this page
        int gridBuiltFrame;

        sealed class DeckTile
        {
            public Image Panel, Frame;
            public DeckBoxView Box;
            public Color Base;
            public bool Selected;
        }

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
            else if (page == Page.Decks) RebuildGrid(true);      // the same place, by id: a rename or a new deck can move tiles
            else if (page == Page.Home && !BuilderOpen) ShowPage(Page.Home);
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
            setupOpen = false;          // the menu is built again: no battle setup window is open
            watchOpen = false;
            eventOpen = false;
            ForgetEventViews();
            setupFromBlade = false;
            pickerBack = null;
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
            if (OnEventMessage(msg)) return;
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
            if (pageHolder == null) return;
            setupFromBlade = false;     // Play again: Cancel goes Home, as after any game
            OpenBattleSetup();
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

        /// <summary>What breaks the deck's format rules, as the engine says (wrong size, too many copies, cards outside
        /// its commander's colors or its format), or null for a legal deck. Ranked games need a legal deck; the other
        /// games warn and let it play.</summary>
        static string Problem(JObject d)
        {
            string p = d != null ? d.Value<string>("problem") : null;
            return string.IsNullOrWhiteSpace(p) ? null : p.Trim();
        }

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
            deckSearchBox = searchBox;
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
                var g = UIKit.Panel("Filter" + c, content, Color.white, MenuKit.Mana(c));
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
            grid = MenuKit.ScrollGrid("Grid", content, new Vector2(312, 332), new Vector2(18, 18), out scroll);
            ((RectTransform)scroll.transform).Place(0, 40, 1660, 770);

            // Action bar for the selected deck.
            var bar = MenuKit.Window("Actions", content);
            bar.Place(0, -428, 1660, 96);
            selectedLabel = UIKit.Label("Selected", bar, "", 22, Theme.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            selectedLabel.rectTransform.Place(-540, 0, 520, 60);
            ActionButton(bar, "Import", () => { RememberLibraryPlace(); NewDeckDialog(); }, -130, 130, false);
            exportBtn = ActionButton(bar, "Export", ExportSelected, 15, 130, false);
            cloneBtn = ActionButton(bar, "Clone", CloneSelected, 160, 130, false);
            deleteBtn = ActionButton(bar, "Delete", ConfirmDelete, 305, 130, false);
            viewBtn = ActionButton(bar, "Edit deck", EditSelected, 470, 170, false);
            useBtn = ActionButton(bar, "Use this deck", UseSelected, 690, 230, true);

            RebuildGrid();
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
                var col = Color.white;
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

        /// <summary>The ids of the decks on show, as the search and the color filter leave them.</summary>
        List<string> VisibleIds() { return FilteredDecks().Select(d => d.Value<string>("id")).ToList(); }

        /// <summary>The deck the action bar works on: the selection, while it is on show. Asked again on every press,
        /// so a deck the filters hide can't be used, edited, cloned, exported or deleted.</summary>
        JObject Target()
        {
            return Find(DeckLibraryRules.ActionTarget(selectedId, VisibleIds()));
        }

        /// <summary>Builds the tiles again. keepPlace: come back to the same tile at the top of the view (after the
        /// engine sends the list again, say); the keyboard focus always stays on the same deck.</summary>
        void RebuildGrid(bool keepPlace = false)
        {
            if (grid == null) return;
            var scroll = grid.GetComponentInParent<ScrollRect>();
            if (pendingPlace == null && tileOrder.Count > 0)
            {
                var here = CapturePlace();
                if (!keepPlace) { here.TopId = null; here.TopIndex = -1; }
                if (here.TopId != null || here.FocusId != null) pendingPlace = here;
            }

            var shown = FilteredDecks().ToList();
            // a deck the filters hide is no longer the action bar's target (the deck Play uses is kept)
            if (DeckLibraryRules.ActionTarget(selectedId, shown.Select(d => d.Value<string>("id"))) == null) selectedId = null;

            // out of the layout at once (Destroy waits for the end of the frame), so the new tiles lay out alone
            for (int i = grid.childCount - 1; i >= 0; i--)
            {
                var old = grid.GetChild(i).gameObject;
                old.SetActive(false);
                UnityEngine.Object.Destroy(old);
            }
            tiles.Clear();
            tileOrder.Clear();

            // First tile: make a new deck.
            var idle = new Color32(14, 17, 38, 225);
            var add = MenuKit.RoundPanel("NewDeck", grid, idle);
            var addBtn = add.gameObject.AddComponent<Button>();
            addBtn.transition = Selectable.Transition.None;
            addBtn.onClick.AddListener(() => { RememberLibraryPlace(); NewDeckDialog(); });
            var plus = UIKit.Title("Plus", add.transform, "+", 110, Theme.Aether);
            plus.rectTransform.Place(0, 34, 200, 130);
            var addText = UIKit.Label("Text", add.transform, "New deck\n<size=16><color=#A0A2C0>build one or paste a list</color></size>", 22, Theme.Text);
            addText.supportRichText = true;
            addText.rectTransform.Place(0, -76, 290, 60);
            MenuKit.OnHover(add, () => { if (add != null) add.color = MenuKit.CardHover; }, () => { if (add != null) add.color = idle; });
            MenuKit.PassScroll(add, scroll);
            LidSound(add, 0, "deck:new");
            add.gameObject.AddComponent<ScrollFollow>().Scroll = scroll;
            tileOrder.Add(new KeyValuePair<string, RectTransform>(DeckLibraryRules.NewTile, add.rectTransform));

            int n = 0;
            foreach (var d in shown)
            {
                n++;
                Tile(d, scroll, n);
            }
            if (countLabel != null) countLabel.text = n + (n == 1 ? " deck" : " decks");
            gridBuiltFrame = Time.frameCount;
            UpdateActions();
        }

        void Tile(JObject d, ScrollRect scroll, int index)
        {
            string id = d.Value<string>("id");
            bool inPlay = id == PlayDeckId;
            var t = new DeckTile();
            var tile = MenuKit.RoundPanel("Deck", grid, MenuKit.Card);
            t.Panel = tile;
            tiles[id] = t;
            tileOrder.Add(new KeyValuePair<string, RectTransform>(id, tile.rectTransform));
            var btn = tile.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() =>
            {
                if (selectedId == id && Target() != null) { OpenBuilder(id); return; } // second click opens the deck editor
                Select(id);
            });
            MenuKit.OnHover(tile, () => { if (tile != null) tile.color = t.Selected ? t.Base : MenuKit.CardHover; },
                                  () => { if (tile != null) tile.color = t.Base; });
            LidSound(tile, index, "deck:" + id);
            MenuKit.PassScroll(tile, scroll);
            tile.gameObject.AddComponent<ScrollFollow>().Scroll = scroll;

            DeckBoxView.Attach(tile, tile.transform, 0, 32, 267,
                d.Value<string>("artCard"), d.Value<string>("artSet"), false, Missing(d) > 0);
            t.Box = tile.GetComponent<DeckBoxView>();
            MenuKit.Gems(tile.transform, d.Value<string>("colors"), 0, -78, 26);
            var plate = MenuKit.RoundPanel("NamePlate", tile.transform, new Color32(8, 9, 18, 240));
            plate.rectTransform.Place(0, -126, 300, 68);
            plate.raycastTarget = false;
            t.Frame = MenuKit.Frame(plate.transform, 1f);
            t.Frame.color = Theme.Brass;

            if (inPlay) MenuKit.Badge(tile.transform, "PLAYING", Theme.Brass, new Color32(30, 22, 10, 255), -94, 143, 96);
            if (Missing(d) > 0) MenuKit.Badge(tile.transform, "MISSING " + Missing(d), Theme.Danger, Color.white, 0, 143, 150);
            if (!string.IsNullOrEmpty(d.Value<string>("problem"))) MenuKit.Badge(tile.transform, "!", Theme.Danger, Color.white, -128, -78, 26);

            var name = UIKit.Label("Name", tile.transform, DisplayName(d.Value<string>("name")), 20, Theme.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            name.rectTransform.Place(0, -111, 284, 30);
            name.resizeTextForBestFit = true;
            name.resizeTextMinSize = 13;
            name.resizeTextMaxSize = 20;
            var cmd = UIKit.Label("Commander", tile.transform, Subtitle(d), 15, Theme.TextDim);
            cmd.rectTransform.Place(0, -140, 284, 22);
            StyleTile(t, id == selectedId);
        }

        /// <summary>Selected or not: the tile's color, the brass frame on its name plate and its open lid.</summary>
        static void StyleTile(DeckTile t, bool selected)
        {
            if (t == null || t.Panel == null) return;
            t.Selected = selected;
            t.Base = selected ? (Color)new Color32(74, 62, 32, 255) : MenuKit.Card;
            t.Panel.color = t.Base;
            if (t.Frame != null) t.Frame.gameObject.SetActive(selected);
            if (t.Box != null) t.Box.Selected = selected;
        }

        /// <summary>Selects a deck on show. The tiles stay where they are (only two change their look), so the
        /// keyboard focus stays on the tile and a second press opens the deck.</summary>
        void Select(string id)
        {
            DeckTile t;
            if (selectedId != null && tiles.TryGetValue(selectedId, out t)) StyleTile(t, false);
            selectedId = id;
            if (id != null && tiles.TryGetValue(id, out t)) StyleTile(t, true);
            UpdateActions();
        }

        // ------------------------------------------------------------------ keeping the player's place

        /// <summary>Where the player is now: the tile at the top of the view, the focus and the selection, by id.</summary>
        LibraryPlace CapturePlace()
        {
            var place = new LibraryPlace { SelectedId = selectedId };
            if (grid == null || tileOrder.Count == 0) return place;
            var tops = new List<float>();
            var heights = new List<float>();
            foreach (var kv in tileOrder)
            {
                tops.Add(kv.Value != null ? DeckLibraryRules.TopOf(kv.Value) : 0);
                heights.Add(kv.Value != null ? kv.Value.rect.height : 0);
            }
            float offset;
            int top = DeckLibraryRules.TopAnchor(tops, heights, grid.anchoredPosition.y, out offset);
            if (top >= 0) { place.TopId = tileOrder[top].Key; place.TopIndex = top; place.TopOffset = offset; }
            place.SelectedIndex = tileOrder.FindIndex(kv => kv.Key == selectedId);

            var focused = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            if (focused != null)
            {
                int i = tileOrder.FindIndex(kv => kv.Value != null && kv.Value.gameObject == focused);
                if (i >= 0) { place.FocusId = tileOrder[i].Key; place.FocusIndex = i; }
                else place.FocusControl = ControlKey(focused);
            }
            return place;
        }

        string ControlKey(GameObject go)
        {
            if (useBtn != null && go == useBtn.gameObject) return "use";
            if (viewBtn != null && go == viewBtn.gameObject) return "edit";
            if (cloneBtn != null && go == cloneBtn.gameObject) return "clone";
            if (deleteBtn != null && go == deleteBtn.gameObject) return "delete";
            if (exportBtn != null && go == exportBtn.gameObject) return "export";
            if (deckSearchBox != null && go == deckSearchBox.gameObject) return "search";
            return null;
        }

        Selectable Control(string key)
        {
            switch (key)
            {
                case "use": return useBtn;
                case "edit": return viewBtn;
                case "clone": return cloneBtn;
                case "delete": return deleteBtn;
                case "export": return exportBtn;
                case "search": return deckSearchBox;
            }
            return null;
        }

        RectTransform TileRect(string id)
        {
            foreach (var kv in tileOrder) if (kv.Key == id) return kv.Value;
            return null;
        }

        /// <summary>Per frame on the Decks page: once the grid built last frame has been laid out, put the scroll
        /// and the focus back where the player left them (once).</summary>
        void LibraryTick()
        {
            if (pendingPlace == null || grid == null || BuilderOpen || Time.frameCount <= gridBuiltFrame) return;
            // a deck just saved under a new id comes in the engine's next deck list: wait for it (a moment at most)
            if (pendingPlace.SavedId != null && Find(pendingPlace.SavedId) == null && Time.unscaledTime - pendingPlace.Since < 3f) return;
            var place = pendingPlace;
            pendingPlace = null;
            RestorePlace(place);
        }

        void RestorePlace(LibraryPlace place)
        {
            Canvas.ForceUpdateCanvases();
            var scroll = grid.GetComponentInParent<ScrollRect>();
            if (scroll == null || tileOrder.Count == 0) return;

            // the same tile at the top of the view, as far down it as before; a tile that went away gives way to
            // the one now in its place
            if (place.TopId != null)
            {
                var anchor = TileRect(place.TopId);
                float offset = place.TopOffset;
                if (anchor == null)
                {
                    int i = DeckLibraryRules.Nearest(place.TopIndex, tileOrder.Count);
                    anchor = i >= 0 ? tileOrder[i].Value : null;
                }
                if (anchor != null)
                {
                    float y = DeckLibraryRules.ScrollFor(DeckLibraryRules.TopOf(anchor), offset, grid.rect.height, scroll.viewport.rect.height);
                    grid.anchoredPosition = new Vector2(grid.anchoredPosition.x, y);
                    scroll.StopMovement();
                }
            }

            // the focus: a deck saved under a new id if it is on show; else the same deck; else the same control if
            // it still works; else the nearest deck on show
            if (EventSystem.current == null) return;
            GameObject target = null;
            if (place.SavedId != null)
            {
                var saved = TileRect(place.SavedId);
                if (saved != null) target = saved.gameObject;
                else if (Find(place.SavedId) != null)
                    toast("Saved \"" + DisplayName(Find(place.SavedId).Value<string>("name")) + "\". Your search or filters hide it.", Theme.Aether);
            }
            if (target == null && place.FocusId != null)
            {
                var r = TileRect(place.FocusId);
                if (r == null)
                {
                    int i = DeckLibraryRules.Nearest(place.FocusIndex, tileOrder.Count);
                    r = i >= 0 ? tileOrder[i].Value : null;
                }
                if (r != null) target = r.gameObject;
            }
            else if (target == null && place.FocusControl != null)
            {
                var c = Control(place.FocusControl);
                if (c != null && c.IsInteractable()) target = c.gameObject;
                else
                {
                    // the control has nothing to act on (the deck it was for is filtered out): the nearest tile
                    var r = TileRect(place.SelectedId);
                    if (r == null)
                    {
                        int i = DeckLibraryRules.Nearest(place.SelectedIndex, tileOrder.Count);
                        r = i >= 0 ? tileOrder[i].Value : null;
                    }
                    if (r != null) target = r.gameObject;
                }
            }
            if (target == null) return;
            EventSystem.current.SetSelectedGameObject(target);
            if (target.transform.parent == grid) DeckLibraryRules.Reveal(scroll, (RectTransform)target.transform);
        }

        void UpdateActions()
        {
            var d = Target();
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
            var d = Target();
            if (d == null || Missing(d) > 0) return;
            PlayerPrefs.SetString(PrefPlayDeck, d.Value<string>("id"));
            PlayerPrefs.Save();
            toast("Play will use \"" + DisplayName(d.Value<string>("name")) + "\"", Theme.Aether);
            RebuildGrid(true);      // the PLAYING badge moves; the view stays put
        }

        void EditSelected()
        {
            var d = Target();
            if (d != null) OpenBuilder(d.Value<string>("id"));
        }

        void CloneSelected()
        {
            var d = Target();
            if (d == null) return;
            send(new { type = "clone_deck", id = d.Value<string>("id"), name = DisplayName(d.Value<string>("name")) + " (my copy)" });
        }

        void ExportSelected()
        {
            var d = Target();
            if (d == null) return;
            pendingClipboardDeck = d.Value<string>("id");
            send(new { type = "get_deck", id = pendingClipboardDeck });
        }

        void ConfirmDelete()
        {
            var d = Target();
            if (!IsMine(d)) return;
            string id = d.Value<string>("id");
            Dialog("Delete \"" + d.Value<string>("name") + "\"?\nThis can't be undone.", "Delete", () =>
            {
                if (DeckLibraryRules.ActionTarget(id, VisibleIds()) == null) return;     // filtered out meanwhile
                if (id == PlayDeckId) PlayerPrefs.DeleteKey(PrefPlayDeck);
                selectedId = null;
                send(new { type = "delete_deck", id });
            }, true);
        }

        // ================================================================== the deck editor
        // The editor itself is DeckBuilder.cs; the menu opens it over everything and hears when it closes.

        DeckBuilder NewBuilder()
        {
            ClearOverlay();
            builder = new DeckBuilder(overlay, send, toast, OnBuilderClosed);
            builder.SetFormats(formats);
            builder.Renamed = RemapDeckId;
            return builder;
        }

        /// <summary>A save renamed a deck, so its id changed: the deck Play uses, the AI's chosen deck, the recent
        /// decks and Recently Played follow it. Only that same deck's old id is moved; a copy saved under another
        /// name changes nothing.</summary>
        void RemapDeckId(string oldId, string newId)
        {
            if (string.IsNullOrEmpty(oldId) || string.IsNullOrEmpty(newId) || oldId == newId) return;
            foreach (var key in new[] { PrefPlayDeck, PrefOppDeck })
                if (PlayerPrefs.GetString(key, "") == oldId) PlayerPrefs.SetString(key, newId);
            var recent = Profile.Data.RecentDecks;
            for (int i = 0; i < recent.Count; i++) if (recent[i] == oldId) recent[i] = newId;
            try
            {
                var plays = JArray.Parse(PlayerPrefs.GetString(PrefRecentPlay, "[]"));
                foreach (var r in plays.OfType<JObject>()) if (r.Value<string>("deck") == oldId) r["deck"] = newId;
                PlayerPrefs.SetString(PrefRecentPlay, plays.ToString(Newtonsoft.Json.Formatting.None));
            }
            catch (Exception) { }
            if (selectedId == oldId) selectedId = newId;
            PlayerPrefs.Save();
            Profile.Save();
        }

        /// <summary>Opens a deck in the editor. One of your decks is edited in place; a ready-made deck opens as your own copy.</summary>
        void OpenBuilder(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            RememberLibraryPlace();
            NewBuilder().Open(id);
        }

        /// <summary>Notes where the player is on the Decks page before the editor covers it, to come back there.</summary>
        void RememberLibraryPlace()
        {
            editorReturn = page == Page.Decks && grid != null ? CapturePlace() : null;
        }

        void OnBuilderClosed(string savedId)
        {
            builder = null;
            if (!string.IsNullOrEmpty(savedId)) selectedId = savedId;
            var place = editorReturn;
            editorReturn = null;
            ShowPage(page == Page.Opponent ? Page.Opponent : Page.Decks);   // back where the editor was opened from
            // saved, discarded or cancelled: the same tiles in view and the focus where it was, once the page is laid
            // out (and again by id if the engine's new deck list rebuilds it). A deck saved under a new id (a copy,
            // a rename, a new deck) takes the focus if the filters show it; if they hide it, a note says it was saved.
            if (page == Page.Decks && place != null)
            {
                if (!string.IsNullOrEmpty(savedId) && savedId != place.SelectedId) { place.SavedId = savedId; place.Since = Time.unscaledTime; }
                pendingPlace = place;
            }
        }

        /// <summary>Asks what kind of deck to start: Commander or a 60-card deck (and its format), then opens the editor.</summary>
        void NewDeckDialog(string name = null, int kind = 0, string format = null)
        {
            ClearOverlay();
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

        // The battle setup window itself (OpenBattleSetup) is in MainMenuMatchSetup.cs.

        void OpenBattlefields()
        {
            ClearOverlay();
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
            ClearOverlay();
            ShowPage(page); // the page shows the battlefield's picture: draw it again
        }

        /// <summary>The list of decks the AI can play; picking one (or Back) runs <paramref name="back"/>.</summary>
        /// <para>For a four-player seat, <paramref name="seatName"/> names the AI and <paramref name="pick"/> takes the
        /// chosen deck id (null: a deck that suits the seat's difficulty, a different one each game); only Commander decks are listed.</para>
        void OpenOpponentList(Action back, string seatName = null, Action<string> pick = null)
        {
            ClearOverlay();
            MenuKit.Veil(overlay, null, 0.72f);
            var win = MenuKit.Window("OpponentList", overlay);
            win.Place(0, 0, 800, 920);
            MenuKit.FadeIn(win, 0.18f, 10f);
            MenuKit.Heading(win, pick != null ? "Pick " + seatName + "'s deck" : "Pick the AI's deck", -350, 404, 560, 34);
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
                bool sixty = pick == null && IsConstructed(Find(PlayDeckId));
                if (pick != null && q.Length == 0)
                {
                    var r = MenuKit.Btn("Random", list, "A deck that suits its difficulty\n<size=15><color=#A0A2C0>A different Commander precon each game, stronger on Hard</color></size>",
                                        () => pick(null), 20);
                    UnityEngine.Object.Destroy(r.GetComponent<HoverPop>());
                    UIKit.Height(r, 62);
                }
                foreach (var d in decks.OfType<JObject>())
                {
                    if (IsConstructed(d) != sixty) continue;          // only decks for the same kind of game
                    string hay = (d.Value<string>("name") + " " + Subtitle(d)).ToLowerInvariant();
                    if (q.Length > 0 && !hay.Contains(q)) continue;
                    string id = d.Value<string>("id");
                    var b = MenuKit.Btn("Deck", list, DisplayName(d.Value<string>("name")) +
                        "\n<size=15><color=#A0A2C0>" + Subtitle(d) + (IsMine(d) ? "  ·  mine" : "") + "</color></size>", () =>
                    {
                        if (pick != null) { pick(id); return; }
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
            // a start on its way: battle setup stays until the engine answers (no second launch, nothing stranded)
            if ((setupOpen || watchOpen || eventOpen) && StartingGame) return;
            bool backToBlade = (setupOpen || watchOpen || eventOpen) && setupFromBlade;
            eventOpen = false;
            eventRetireArmed = false;
            setupFromBlade = false;
            pickerBack = null;
            setupQueueName = null;
            MenuAudio.CancelPending();          // a hover's late sound never plays over the next screen
            // the Play menu reverses from where it is, and goes once its shade has lifted (BladeTick); a second
            // close while it does so changes nothing
            if (bladeRoot != null && (bladeOpen || bladeClosing) && !Settings.ReducedMotion)
            {
                bladeOpen = false;
                bladeClosing = true;
                if (tip != null) tip.Hide();
                ClearOverlayButBlade();
            }
            else
            {
                bladeOpen = false;
                ClearOverlay();
            }
            builder = null;
            startBtn = null;
            startStatus = null;
            // battle setup closed without starting: what it was set up for (a ranked ladder, a four-player table) is
            // dropped, so a later game from Home or the AI Opponent page is never ranked or four-player by mistake
            if (setupOpen && !StartingGame) ForgetSetup();
            setupOpen = false;
            watchOpen = false;
            MenuUnderSetup(true);
            if (backdrop != null) backdrop.ShowMenu(BackdropFor(page), page == Page.Home ? 0.34f : 0.50f);
            // opened from the Play menu: the Play menu again, as it was left, in the same frame (Home never shows)
            if (backToBlade) ReturnToBlade();
        }

        void StartGame()
        {
            if (StartingGame || !setupOpen) return;     // one start per press, until the engine answers
            string deck = PlayDeckId;
            if (string.IsNullOrEmpty(deck)) return;     // no deck of your own yet: Start is off
            var yours = Find(deck);
            // the same checks that turn Start off, again at the press (the decks may have changed since the window opened)
            string blocker = StartBlocker(yours, IsConstructed(yours));
            if (blocker != null) { SetStartStatus(blocker); if (startBtn != null) startBtn.interactable = false; StartRefusedSound(); return; }
            // ranked: the opponents are ranked bots near your rank (Meta/RankedBots.cs), and the result moves that
            // ladder for you and for them (PlanesApp, MatchTracker)
            Ranked.Current = RankedLadderFor(yours);
            RankedBots.Match = null;
            startingPlay = null;
            List<RankedBot> bots = null;
            if (Ranked.Current != null)
            {
                bots = RankedBots.FindOpponents(Ranked.Current, fourPlayer ? AiSetup.FourSeats : 1);
                if (bots.Count < (fourPlayer ? AiSetup.FourSeats : 1)) { Ranked.Current = null; bots = null; StartRefusedSound(); toast("No ranked opponents were found. Try again.", Theme.Ember); return; }
                RankedBots.Begin(Ranked.Current, bots);      // their recent-opponent mark waits for the game to start
            }
            // Recently Played and the deck's place among your recent decks follow the game once the engine has really
            // started it (OnGameStarted): a start that fails, or a window closed before Start, leaves no history
            startingPlay = new[] { Ranked.Current == null && !fourPlayer && playFormatQueue != null ? playFormatQueue : PlayedQueue(Ranked.Current, IsConstructed(yours)), deck };
            if (fourPlayer)
            {
                // four-player Commander: three AIs, each with its own difficulty and deck (ranked: three bots)
                StartingGame = true;
                if (startBtn != null) startBtn.interactable = false;
                SetStartStatus(bots != null ? "Found " + string.Join(", ", bots.Select(b => b.Name).ToArray()) + ". Shuffling up..." : "Shuffling up...");
                StartAccepted();
                var seats = bots != null ? bots.Select(b => RankedBots.ForStart(b, Ranked.Current, true)).ToArray() : AiSetup.ForFourPlayer();
                send(new { type = "start_game", deck, opponents = seats });
                return;
            }
            var mode = OppMode;
            // a format queue (Standard Play...): the opponent is one of the player-like bots near your level, who
            // brings a deck of the format; shown like a ranked player, counted on no ladder
            if (bots == null && playFormat != null)
            {
                string shownOn = IsConstructed(yours) ? Ranked.Constructed : Ranked.Commander;
                var found = RankedBots.FindOpponents(shownOn, 1);
                if (found.Count > 0)
                {
                    RankedBots.BeginCasual(shownOn, found);
                    StartingGame = true;
                    if (startBtn != null) startBtn.interactable = false;
                    SetStartStatus("Found " + found[0].Name + ". Shuffling up...");
                    StartAccepted();
                    AiSetup.GameAvatar = RankedBots.AvatarOf(found[0]);
                    send(new { type = "start_game", deck, opponentDeck = (string)null, opponent = RankedBots.ForStart(found[0], shownOn), format = playFormat });
                    return;
                }
            }
            if (bots != null)
            {
                // a ranked bot: it brings its own deck (the engine picks it from the bot's deck tier and seed)
                StartingGame = true;
                if (startBtn != null) startBtn.interactable = false;
                SetStartStatus("Found " + bots[0].Name + ". Shuffling up...");
                StartAccepted();
                AiSetup.GameAvatar = RankedBots.AvatarOf(bots[0]);
                send(new { type = "start_game", deck, opponentDeck = (string)null, opponent = RankedBots.ForStart(bots[0], Ranked.Current) });
                return;
            }
            string opp = mode == Opponent.Mirror ? deck
                : mode == Opponent.Chosen ? PlayerPrefs.GetString(PrefOppDeck, null) : null;
            if (string.IsNullOrEmpty(opp)) opp = null;
            var oppDeck = Find(opp);
            if (mode == Opponent.Chosen && oppDeck != null && IsConstructed(oppDeck) != IsConstructed(yours)) opp = null;
            StartingGame = true;
            if (startBtn != null) startBtn.interactable = false;
            SetStartStatus("Shuffling up...");
            StartAccepted();            // the start is committed: on to the match
            if (playFormat != null)
                send(new { type = "start_game", deck, opponentDeck = opp, opponent = AiSetup.ForStart(), format = playFormat });
            else
                send(new { type = "start_game", deck, opponentDeck = opp, opponent = AiSetup.ForStart() });
        }

        /// <summary>The Play menu queue a game counts as in Recently Played: its ranked ladder's queue, Four-Player
        /// Commander, or the Bot Match of the deck's kind (Home's duels and the AI Opponent page's Play included).</summary>
        static string PlayedQueue(string ladder, bool sixty)
        {
            if (ladder == Ranked.Constructed) return "constructed-ranked";
            if (ladder == Ranked.Commander) return "commander-ranked";
            if (ladder == Ranked.FourPlayer) return "fourplayer-ranked";
            return fourPlayer ? "commander-four" : sixty ? "bot-match" : "commander-bot";
        }

        /// <summary>The queue and deck of the game being started (StartGame), until the engine starts it.</summary>
        string[] startingPlay;

        /// <summary>The engine started the game asked for: it goes into Recently Played, and its deck to the front of
        /// your recent decks. (PlanesApp, on "game_started"; an AI vs AI game has nothing to note.)</summary>
        public void OnGameStarted()
        {
            var p = startingPlay;
            startingPlay = null;
            if (p == null) return;
            Profile.NotePlayed(p[1]);
            NoteRecentPlay(p[0], p[1]);
            RankedBots.Started();       // a ranked game: its bots count as recent opponents only now
        }

        /// <summary>Start accepted for the engine: the queue cue, the veil over the window (190 ms) that freezes every
        /// control under it until the engine answers.</summary>
        void StartAccepted()
        {
            StartAcceptedSound();
            BattleAudio.Play("Entry/QueueStart", BattleAudio.Ui);
            retryAt = -1f;
            if (startVeil != null)
            {
                startVeil.gameObject.SetActive(true);
                startVeil.transform.SetAsLastSibling();
                startVeilT = 0f;
            }
        }

        /// <summary>Each frame: the start veil easing in, and a refused start's Start coming back 170 ms later.</summary>
        void SetupTick(float dt)
        {
            if (startVeil != null && startVeilT >= 0f)
            {
                startVeilT = Settings.ReducedMotion ? 0.19f : Mathf.Min(0.19f, startVeilT + dt);
                var c = startVeil.color;
                c.a = 0.38f * MenuEase.QuadOut(startVeilT / 0.19f);
                startVeil.color = c;
                if (startVeilT >= 0.19f) startVeilT = -1f;
            }
            if (retryAt >= 0f && Time.unscaledTime >= retryAt)
            {
                retryAt = -1f;
                if (startBtn != null && watchOpen && !StartingGame) startBtn.interactable = true;
                else if (startBtn != null && setupOpen && !StartingGame)
                {
                    startBtn.interactable = StartBlocker(Find(PlayDeckId), IsConstructed(Find(PlayDeckId))) == null;
                    if (startBtn.interactable) RetrySound();
                }
            }
        }

        /// <summary>The engine couldn't start the game: let the player try again. Nothing of it stays behind: no
        /// ranked game in waiting, no history.</summary>
        public void StartFailed()
        {
            StartingGame = false;
            startingPlay = null;
            Ranked.Current = null;
            if (RankedBots.Match != null && !RankedBots.Match.Recorded) RankedBots.Match = null;
            StartRefusedSound();
            if (startVeil != null) { startVeil.gameObject.SetActive(false); startVeilT = -1f; }
            // Start comes back once the refusal has been heard (170 ms), checked again (MainMenu.SetupTick)
            if (startBtn != null) startBtn.interactable = false;
            retryAt = Time.unscaledTime + 0.17f;
            SetStartStatus("");
            EventStartFailed();
        }

        // ================================================================== small dialogs

        void ConfirmQuit()
        {
            ExitDialogSound();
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
