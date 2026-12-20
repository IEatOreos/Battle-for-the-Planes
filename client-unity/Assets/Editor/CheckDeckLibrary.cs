using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Planes.EditorTools
{
    // Checks for the Decks page and the deck editor (Phase 3.2 of the handoff).
    //
    // Tools > Battle for the Planes > Check deck library rules: the rules alone, no scene needed. Also runs with
    //   Unity -batchmode -quit -projectPath client-unity -executeMethod Planes.EditorTools.CheckDeckLibrary.RunRules
    // Tools > Battle for the Planes > Check deck library in Play: press Play, wait for the main menu, then run it.
    //   It swaps the deck list for 28 made-up decks (24 "Fixture" decks and 4 others), catches every message the
    //   menu would send to the engine instead of sending it, and puts the real list, the search, the filters, the
    //   page and the deck Play uses back when it ends. Nothing is saved or deleted.
    public static class CheckDeckLibrary
    {
        static readonly List<string> failures = new List<string>();
        static int passed;

        static void Check(string what, bool ok, object detail = null)
        {
            if (ok) { passed++; return; }
            failures.Add(what + (detail != null ? "   (" + detail + ")" : ""));
        }

        static bool Report(string name)
        {
            if (failures.Count == 0) { Debug.Log(name + ": all " + passed + " checks passed."); return true; }
            foreach (var f in failures) Debug.LogError(name + ": FAIL " + f);
            Debug.LogError(name + ": " + failures.Count + " of " + (passed + failures.Count) + " checks failed.");
            return false;
        }

        // ================================================================== the rules (no scene)

        [MenuItem("Tools/Battle for the Planes/Check deck library rules")]
        public static void RunRules()
        {
            failures.Clear();
            passed = 0;
            RulesActionTarget();
            RulesPlace();
            RulesStuds();
            RulesEmptyStates();
            RulesCrown();
            RulesCraftQuote();
            RulesSaveAnswers();
            bool ok = Report("CheckDeckLibrary rules");
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        static void RulesActionTarget()
        {
            var shown = new[] { "a", "b", "c" };
            Check("1. a selected deck on show is the target", DeckLibraryRules.ActionTarget("b", shown) == "b");
            Check("1. a deck the search hides is no target", DeckLibraryRules.ActionTarget("z", shown) == null);
            Check("1. zero results: no target", DeckLibraryRules.ActionTarget("b", new string[0]) == null);
            Check("1. nothing selected: no target", DeckLibraryRules.ActionTarget(null, shown) == null);
        }

        static void RulesPlace()
        {
            // five tiles a row, 332 high with 18 between, 14 of padding
            var tops = new List<float>();
            var heights = new List<float>();
            for (int row = 0; row < 5; row++) for (int col = 0; col < 5; col++) { tops.Add(14 + row * 350); heights.Add(332); }
            float offset;
            int i = DeckLibraryRules.TopAnchor(tops, heights, 0, out offset);
            Check("2. at the top the first tile is the anchor, the padding above it", i == 0 && offset == -14, i + " " + offset);
            i = DeckLibraryRules.TopAnchor(tops, heights, 900, out offset);
            Check("2. 900 px down: row three is at the top, 186 px into it", i == 10 && Mathf.Approximately(offset, 186), i + " " + offset);
            Check("2. scrolled back to the same place", Mathf.Approximately(DeckLibraryRules.ScrollFor(tops[10], offset, 1760, 770), 900));
            Check("2. never past the end", Mathf.Approximately(DeckLibraryRules.ScrollFor(1414, 300, 1760, 770), 990));
            Check("2. never above the top", DeckLibraryRules.ScrollFor(14, -40, 1760, 770) == 0);
            Check("2. nearest tile when one went away", DeckLibraryRules.Nearest(24, 20) == 19 && DeckLibraryRules.Nearest(3, 20) == 3 && DeckLibraryRules.Nearest(0, 0) == -1);
            Check("2. a tile below the view scrolls in", Mathf.Approximately(DeckLibraryRules.ScrollToShow(0, 1064, 332, 1760, 770), 1064 + 332 + 12 - 770));
            Check("2. a tile above the view scrolls in", Mathf.Approximately(DeckLibraryRules.ScrollToShow(900, 364, 332, 1760, 770), 352));
            Check("2. a tile in view stays put", DeckLibraryRules.ScrollToShow(900, 1064, 332, 1760, 770) == 900);
        }

        static JObject Card(string json) { return JObject.Parse(json); }

        static void RulesStuds()
        {
            // the engine's replies (tools/deck_editor_test.py checks the same cards on the engine's side)
            var none = Card("{name:'Counterspell', max:0, limit:4, owned:0}");
            var once = Card("{name:'Lightning Bolt', max:1, limit:4, owned:1}");
            var onceIn = Card("{name:'Lightning Bolt', max:1, limit:4, owned:1, inMain:1}");
            var twice = Card("{name:'Lightning Bolt', max:2, limit:4, owned:2}");
            var seated = Card("{name:'Ghalta, Primal Hunger', max:1, limit:1, owned:1, isCommander:true}");
            var basic = Card("{name:'Forest', max:99, limit:99, inMain:30}");
            var free = Card("{name:'Sol Ring', max:4, limit:4}");

            Check("3. craft mode: a card owned once shows its owned diamond", DeckBuilder.Studs(once, true) == DeckBuilder.StudKind.Owned);
            Check("3. craft mode: owned once and in the deck still shows owned", DeckBuilder.Studs(onceIn, true) == DeckBuilder.StudKind.Owned);
            Check("3. craft mode: owned zero shows its empty diamonds", DeckBuilder.Studs(none, true) == DeckBuilder.StudKind.Owned);
            Check("3. craft mode: owned twice", DeckBuilder.Studs(twice, true) == DeckBuilder.StudKind.Owned);
            Check("3. craft mode: a seated commander shows its owned diamond", DeckBuilder.Studs(seated, true) == DeckBuilder.StudKind.Owned);
            Check("3. craft mode: a basic land is unlimited, so deck studs", DeckBuilder.Studs(basic, true) == DeckBuilder.StudKind.Deck);
            Check("3. craft mode off: a singleton with one in needs no studs", DeckBuilder.Studs(onceIn, false) == DeckBuilder.StudKind.None);
            Check("3. craft mode off: owned twice shows deck studs", DeckBuilder.Studs(twice, false) == DeckBuilder.StudKind.Deck);
            Check("3. craft mode off: nothing limited shows deck studs", DeckBuilder.Studs(free, true) == DeckBuilder.StudKind.Deck);

            // crafting: the editor raises owned and max on the same card before the engine answers
            var crafted = (JObject)once.DeepClone();
            crafted["owned"] = 2;
            crafted["max"] = Math.Min(crafted.Value<int>("limit"), 2);
            Check("3. after crafting a second copy: two owned, max two", crafted.Value<int>("owned") == 2 && crafted.Value<int>("max") == 2
                  && DeckBuilder.Studs(crafted, false) == DeckBuilder.StudKind.Deck);

            Check("3. the seated commander counts once", DeckBuilder.InDeck(seated) == 1);
            Check("3. main and sideboard both count", DeckBuilder.InDeck(Card("{inMain:2, inSide:1}")) == 3);
            Check("3. a basic land counts every copy", DeckBuilder.InDeck(basic) == 30);
        }

        static void RulesEmptyStates()
        {
            // "No cards match" (title 40, line 30, button 50 high) and the table's empty message (title 40, button 52)
            Func<float, float, float, float> topOf = (cy, dy, h) => cy + dy + h / 2;
            Func<float, float, float, float> botOf = (cy, dy, h) => cy + dy - h / 2;
            foreach (bool table in new[] { false, true })
            {
                float cy = DeckBuilder.CollectionEmptyY(table);
                float top = topOf(cy, DeckBuilder.EmptyTitleDy, 40), bottom = botOf(cy, DeckBuilder.EmptyButtonDy, 50);
                Check("4. the empty collection sits in its own band (" + (table ? "table" : "grid") + " view)",
                      top <= DeckBuilder.CollectionTop && bottom >= DeckBuilder.CollectionBottom(table), top + " .. " + bottom);
                Check("4. its title, line and button don't overlap (" + (table ? "table" : "grid") + " view)",
                      botOf(cy, DeckBuilder.EmptyTitleDy, 40) >= topOf(cy, DeckBuilder.EmptyWhyDy, 30)
                      && botOf(cy, DeckBuilder.EmptyWhyDy, 30) >= topOf(cy, DeckBuilder.EmptyButtonDy, 50));
            }
            float py = DeckBuilder.PileEmptyY();
            float pTop = topOf(py, DeckBuilder.PileEmptyTitleDy, 40), pBottom = botOf(py, DeckBuilder.PileEmptyButtonDy, 52);
            Check("4. the empty sideboard sits in the piles' area", pTop <= DeckBuilder.TableTop && pBottom >= DeckBuilder.TableBottom, pTop + " .. " + pBottom);
            Check("4. its title and button don't overlap", botOf(py, DeckBuilder.PileEmptyTitleDy, 40) >= topOf(py, DeckBuilder.PileEmptyButtonDy, 52));
            float cBottom = botOf(DeckBuilder.CollectionEmptyY(true), DeckBuilder.EmptyButtonDy, 50);
            Check("4. both empty messages at once: the collection's is wholly above the table's", cBottom > pTop, cBottom + " vs " + pTop);
        }

        static void RulesCrown()
        {
            var lead = Card("{name:'Thrasios, Triton Hero', canCommand:true, crown:'lead'}");
            var partner = Card("{name:'Tymna the Weaver', canCommand:true, crown:'partner', leaders:['Thrasios, Triton Hero']}");
            var replace = Card("{name:'Ghalta, Primal Hunger', canCommand:true, crown:'replace', leaders:['Thrasios, Triton Hero']}");
            var replaceTwo = Card("{name:'Ghalta, Primal Hunger', canCommand:true, crown:'replace', leaders:['Thrasios, Triton Hero','Tymna the Weaver']}");
            Check("5. empty seat: the plain commander action", DeckBuilder.CrownLabel(lead) == "Make this your commander");
            Check("5. compatible: Add partner", DeckBuilder.CrownLabel(partner) == "Add partner");
            Check("5. incompatible: Replace commander", DeckBuilder.CrownLabel(replace) == "Replace commander");
            Check("5. Add partner names the seated commander", DeckBuilder.CrownDetail(partner) == "Add partner: leads beside Thrasios, Triton Hero", DeckBuilder.CrownDetail(partner));
            Check("5. Replace names who moves out", DeckBuilder.CrownDetail(replace) == "Replace commander: Thrasios, Triton Hero moves into the deck", DeckBuilder.CrownDetail(replace));
            Check("5. Replace names both partners", DeckBuilder.CrownDetail(replaceTwo) == "Replace commander: Thrasios, Triton Hero and Tymna the Weaver move into the deck", DeckBuilder.CrownDetail(replaceTwo));
            Check("5. an older engine without the field falls back to the plain action", DeckBuilder.CrownLabel(Card("{canCommand:true}")) == "Make this your commander");
        }

        // ----- review 3.6

        static CraftQuote Quote(Dictionary<string, int> owned, params object[] demand)
        {
            // demand: name, rarity, copies the deck holds, ...
            var list = new List<KeyValuePair<JObject, int>>();
            for (int i = 0; i + 2 < demand.Length; i += 3)
                list.Add(new KeyValuePair<JObject, int>(new JObject { ["name"] = (string)demand[i], ["rarity"] = (string)demand[i + 1], ["set"] = "TST" }, (int)demand[i + 2]));
            return CraftQuote.Build(list, n => owned.TryGetValue(n, out var c) ? c : 0, r => string.IsNullOrEmpty(r) ? null : r,
                                    n => n == "Forest", 4);
        }

        static void RulesCraftQuote()
        {
            var owned = new Dictionary<string, int>();
            var one = Quote(owned, "Rare Thing", "R", 1);
            Check("2. one rare missing: a quote of one rare", one.Total == 1 && one.Cost()["R"] == 1 && one.Lines.Count == 1);
            Check("2. the quote still holds while nothing changed", one.Stale(n => owned.TryGetValue(n, out var c) ? c : 0, 4) == null);
            owned["Rare Thing"] = 1;
            Check("2. once the card is owned the same quote is stale (a replay would be refused)", one.Stale(n => owned.TryGetValue(n, out var c) ? c : 0, 4) != null);
            owned.Clear();

            var split = Quote(owned, "Split Rare", "R", 2);
            Check("3. a card split over deck and sideboard is one line of two copies", split.Lines.Count == 1 && split.Total == 2);
            var eleven = new List<object>();
            for (int i = 0; i < 11; i++) { eleven.Add("Card " + i); eleven.Add("U"); eleven.Add(1); }
            var big = Quote(owned, eleven.ToArray());
            Check("2. eleven different cards: all eleven are in the quote it charges for", big.Lines.Count == 11 && big.Total == 11);
            owned["Rats"] = 4;
            var odd = Quote(owned, "Rats", "C", 6, "Promo Thing", "", 1, "Forest", "", 20);
            Check("3. copies crafting can't make are listed apart (a fifth+ copy, a card without a rarity), basics never",
                  odd.Total == 0 && odd.UncraftableTotal == 3 && odd.Uncraftable.Any(kv => kv.Key == "Rats" && kv.Value == 2)
                  && odd.Uncraftable.Any(kv => kv.Key == "Promo Thing" && kv.Value == 1) && odd.Uncraftable.All(kv => kv.Key != "Forest"));
        }

        static void RulesSaveAnswers()
        {
            Check("4. Done closes on its own save's answer", DeckBuilder.ClosesOn(2, 2, false));
            Check("4. not on an earlier Save now still on its way", !DeckBuilder.ClosesOn(1, 2, false));
            Check("4. not on an answer that carries no number", !DeckBuilder.ClosesOn(null, 2, false));
            Check("4. not when nothing waits to close", !DeckBuilder.ClosesOn(2, -1, false));
            Check("4. not when the answer reports changes still unsaved", !DeckBuilder.ClosesOn(2, 2, true));
        }

        // ================================================================== the Decks page in Play

        static readonly List<KeyValuePair<Func<bool>, Action>> steps = new List<KeyValuePair<Func<bool>, Action>>();
        static int stepFrames;
        static MainMenu menu;
        static readonly List<JObject> sent = new List<JObject>();
        static object savedSend, savedDecks, savedPage, savedSearch, savedSelected;
        static HashSet<char> savedColors;
        static string savedPlayDeck;
        static bool hadPlayDeck;

        [MenuItem("Tools/Battle for the Planes/Check deck library in Play")]
        public static void RunInPlay()
        {
            if (!EditorApplication.isPlaying) { Debug.LogError("CheckDeckLibrary: press Play and wait for the main menu first."); return; }
            menu = typeof(MainMenu).GetField("current", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null) as MainMenu;
            if (menu == null || Get(menu, "decks") == null) { Debug.LogError("CheckDeckLibrary: the main menu has no decks yet."); return; }
            if (menu.BuilderOpen) { Debug.LogError("CheckDeckLibrary: close the deck editor first."); return; }
            failures.Clear();
            passed = 0;
            sent.Clear();
            steps.Clear();

            // keep what the player had, and catch what the menu sends
            savedSend = Get(menu, "send");
            savedDecks = Get(menu, "decks");
            savedPage = Get(menu, "page");
            savedSearch = Get(menu, "search");
            savedSelected = Get(menu, "selectedId");
            savedColors = new HashSet<char>((HashSet<char>)Get(menu, "colorFilter"));
            hadPlayDeck = PlayerPrefs.HasKey("planes.playDeck");
            savedPlayDeck = PlayerPrefs.GetString("planes.playDeck", "");
            Set(menu, "send", (Action<object>)(m => sent.Add(m as JObject ?? JObject.FromObject(m))));

            Do(() =>
            {
                Set(menu, "search", "");
                ((HashSet<char>)Get(menu, "colorFilter")).Clear();
                Set(menu, "selectedId", null);
                Call(menu, "ShowPage", PageValue("Decks"));
                menu.SetDecks(Fixture());
            });
            HiddenSelection();
            MissingCardsDeck();
            EditAndReturn("save", true, false);
            EditAndReturn("discard", false, false);
            EditAndReturn("cancel", false, false);
            EditAndReturn("save, renamed out of the filter", true, true);
            Do(CraftTwice);
            SavedCopyFocus("Stompy 2", true);
            SavedCopyFocus("Elsewhere copy", false);
            Do(PlayDeckRename);
            Do(Finish);
            stepFrames = 0;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying) { EditorApplication.update -= Tick; return; }
            if (steps.Count == 0) { EditorApplication.update -= Tick; return; }
            var step = steps[0];
            stepFrames++;
            if (step.Key != null && !step.Key() && stepFrames < 120) return;
            steps.RemoveAt(0);
            stepFrames = 0;
            try { step.Value(); }
            catch (Exception e) { failures.Add("exception: " + e); steps.Clear(); Finish(); }
        }

        static void Do(Action a) { steps.Add(new KeyValuePair<Func<bool>, Action>(null, a)); }

        /// <summary>Waits until the grid has been laid out and the place put back, then a frame more.</summary>
        static void Settle()
        {
            int frame = 0;
            steps.Add(new KeyValuePair<Func<bool>, Action>(() => Get(menu, "pendingPlace") == null && ++frame > 3, () => { }));
        }

        static JArray Fixture(string renamedId = null)
        {
            var a = new JArray();
            string[] colors = { "W", "U", "B", "R", "G", "WU" };
            for (int i = 1; i <= 28; i++)
            {
                string id = "fixture:" + i.ToString("00");
                bool other = i > 24;
                string name = other ? "Other deck " + i : i == 3 ? "Fixture deck with a sixty character name that fills the plate" : "Fixture deck " + i.ToString("00");
                if (id == renamedId) name = "Other: renamed out of the search";
                a.Add(new JObject
                {
                    ["id"] = id, ["source"] = "custom", ["name"] = name, ["kind"] = i % 2 == 0 ? "constructed" : "commander",
                    ["format"] = "Modern", ["colors"] = colors[i % colors.Length], ["commanders"] = new JArray("Nobody " + i),
                    ["missing"] = i == 7 ? 3 : 0,
                });
            }
            return a;
        }

        static Button Btn(string field) { return Get(menu, field) as Button; }

        static bool NoActionWorks()
        {
            foreach (var f in new[] { "useBtn", "viewBtn", "cloneBtn", "exportBtn", "deleteBtn" })
                if (Btn(f) != null && Btn(f).interactable) return false;
            return true;
        }

        static RectTransform TileOf(string id)
        {
            var order = (List<KeyValuePair<string, RectTransform>>)Get(menu, "tileOrder");
            foreach (var kv in order) if (kv.Key == id) return kv.Value;
            return null;
        }

        static void HiddenSelection()
        {
            int sentBefore = 0;
            Settle();
            Do(() =>
            {
                Call(menu, "Select", "fixture:05");
                Check("1. a selected deck on show can be edited", Btn("viewBtn").interactable && Btn("deleteBtn").interactable);
                ((InputField)Get(menu, "deckSearchBox")).text = "nothing matches this";
            });
            Settle();
            Do(() =>
            {
                var grid = (RectTransform)Get(menu, "grid");
                Check("1. zero results: only the New deck tile is left", grid.Cast<Transform>().Count(t => t.gameObject.activeSelf) == 1);
                Check("1. zero results: the hidden selection is cleared", Get(menu, "selectedId") == null);
                Check("1. zero results: no action works", NoActionWorks());
                sentBefore = sent.Count;
                var overlay = (RectTransform)Get(menu, "overlay");
                int overlays = overlay.childCount;
                foreach (var a in new[] { "EditSelected", "UseSelected", "CloneSelected", "ExportSelected", "ConfirmDelete" }) Call(menu, a);
                Check("1. zero results: pressing the actions anyway does nothing", sent.Count == sentBefore && overlay.childCount == overlays && !menu.BuilderOpen,
                      sent.Count - sentBefore + " sent, " + (overlay.childCount - overlays) + " windows");
                Check("1. the deck Play uses is left alone", PlayerPrefs.GetString("planes.playDeck", "") == savedPlayDeck || !hadPlayDeck);
                ((InputField)Get(menu, "deckSearchBox")).text = "";
            });
            Settle();
            Do(() =>
            {
                Call(menu, "Select", "fixture:05");     // colors "B" (5 % 6)
                var colorFilter = (HashSet<char>)Get(menu, "colorFilter");
                colorFilter.Add('U');
                Call(menu, "UpdateColorFilter");
                Call(menu, "RebuildGrid", false);
                Check("1. color exclusion: the hidden selection is cleared", Get(menu, "selectedId") == null);
                Check("1. color exclusion: no action works", NoActionWorks());
                int before = sent.Count;
                Call(menu, "EditSelected");
                Call(menu, "ConfirmDelete");
                Check("1. color exclusion: Edit and Delete do nothing", sent.Count == before && !menu.BuilderOpen);
                colorFilter.Clear();
                Call(menu, "UpdateColorFilter");
                Call(menu, "RebuildGrid", false);
            });
            Settle();
        }

        static void MissingCardsDeck()
        {
            GameObject first = null;
            Do(() =>
            {
                var tile = TileOf("fixture:07");
                first = tile.gameObject;
                EventSystem.current.SetSelectedGameObject(first);
                tile.GetComponent<Button>().onClick.Invoke();          // first press: select
                Check("1. a deck with missing cards: Edit deck works on the first selection", Btn("viewBtn").interactable && !Btn("useBtn").interactable);
                Check("1. selecting keeps the same tile (no rebuild), so the focus stays", TileOf("fixture:07") != null && TileOf("fixture:07").gameObject == first
                      && EventSystem.current.currentSelectedGameObject == first);
                int before = sent.Count;
                first.GetComponent<Button>().onClick.Invoke();          // second press: open
                var open = sent.Skip(before).FirstOrDefault(m => m.Value<string>("type") == "editor_open");
                Check("1. the second press opens it in the editor", menu.BuilderOpen && open != null && open.Value<string>("id") == "fixture:07", open);
                CloseEditor(null);
            });
            Settle();
        }

        static void CloseEditor(string savedId)
        {
            var b = Get(menu, "builder");
            if (b == null) return;
            if (savedId != null) Set(b, "savedId", savedId);
            Call(b, "Close");
        }

        static void EditAndReturn(string how, bool save, bool rename)
        {
            const string id = "fixture:20";
            float scrollBefore = 0;
            string topBefore = null;
            Do(() =>
            {
                ((InputField)Get(menu, "deckSearchBox")).text = "fixture";      // a filter that leaves 24 of the 28
                menu.SetDecks(Fixture());
            });
            Settle();
            Do(() =>
            {
                var grid = (RectTransform)Get(menu, "grid");
                grid.anchoredPosition = new Vector2(grid.anchoredPosition.x, 900);  // below the fold
                var tile = TileOf(id);
                EventSystem.current.SetSelectedGameObject(tile.gameObject);
                Call(menu, "Select", id);
                var place = (LibraryPlace)Call(menu, "CapturePlace");
                scrollBefore = grid.anchoredPosition.y;
                topBefore = place.TopId;
                Check("2 (" + how + "). the view is below the fold", scrollBefore > 300 && topBefore != null && topBefore != DeckLibraryRules.NewTile, scrollBefore + " " + topBefore);
                Call(menu, "EditSelected");
                Check("2 (" + how + "). Edit deck opens the editor", menu.BuilderOpen);
                CloseEditor(save ? id : null);
                if (rename) menu.SetDecks(Fixture(id));     // the engine's list after the save: the deck is renamed
                else if (save) menu.SetDecks(Fixture());
            });
            Settle();
            Do(() =>
            {
                var grid = (RectTransform)Get(menu, "grid");
                var focused = EventSystem.current.currentSelectedGameObject;
                Check("2 (" + how + "). the search is kept", ((InputField)Get(menu, "deckSearchBox")).text == "fixture");
                Check("2 (" + how + "). the scroll is back where it was", Mathf.Abs(grid.anchoredPosition.y - scrollBefore) < 1f, grid.anchoredPosition.y + " vs " + scrollBefore);
                if (!rename)
                {
                    Check("2 (" + how + "). the same deck is selected", (string)Get(menu, "selectedId") == id && Btn("viewBtn").interactable);
                    Check("2 (" + how + "). the focus is back on its tile", TileOf(id) != null && focused == TileOf(id).gameObject, focused);
                }
                else
                {
                    Check("2 (" + how + "). the renamed deck is filtered out and no longer the target", Get(menu, "selectedId") == null && NoActionWorks());
                    var order = (List<KeyValuePair<string, RectTransform>>)Get(menu, "tileOrder");
                    int at = order.FindIndex(kv => kv.Value != null && kv.Value.gameObject == focused);
                    Check("2 (" + how + "). the focus moved to the nearest deck on show", at >= 18 && at <= 21 && order[at].Key != id, at >= 0 ? order[at].Key : "none");
                }
                // keyboard: arrows move on from the focus, and a tile the keys reach below the view scrolls in
                var sel = focused != null ? focused.GetComponent<Selectable>() : null;
                var down = sel != null ? (sel.FindSelectableOnDown() ?? sel.FindSelectableOnRight() ?? sel.FindSelectableOnLeft()) : null;
                Check("2 (" + how + "). the arrow keys reach another tile from the focus", down != null && down.transform.parent == grid, down);
                if (down != null && down.transform.parent == grid)
                {
                    grid.anchoredPosition = new Vector2(grid.anchoredPosition.x, 0);
                    EventSystem.current.SetSelectedGameObject(down.gameObject, new BaseEventData(EventSystem.current));
                    var r = (RectTransform)down.transform;
                    var scroll = grid.GetComponentInParent<ScrollRect>();
                    float top = DeckLibraryRules.TopOf(r), y = grid.anchoredPosition.y;
                    Check("2 (" + how + "). a tile focused by the keyboard scrolls into view",
                          top >= y - 1 && top + r.rect.height <= y + scroll.viewport.rect.height + 1, top + " in " + y);
                }
            });
        }

        /// <summary>Review 3.6, 2: one rare missing, three rare wildcards, the same confirmed quote passed twice.
        /// Runs on a scratch profile in memory (written to a temporary file) and puts the real one back.</summary>
        static void CraftTwice()
        {
            var bf = BindingFlags.NonPublic | BindingFlags.Static;
            var dataField = typeof(Profile).GetField("data", bf);
            var collectionEvent = typeof(Profile).GetField("CollectionChanged", bf);
            var changedEvent = typeof(Profile).GetField("Changed", bf);
            var realData = dataField.GetValue(null);
            var realPath = Profile.PathOverride;
            var realCollection = collectionEvent != null ? collectionEvent.GetValue(null) : null;
            var realChanged = changedEvent != null ? changedEvent.GetValue(null) : null;
            var realNotify = Profile.Notify;
            string scratch = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "planes-check-profile.json");
            int collectionSends = 0;
            try
            {
                Profile.PathOverride = scratch;
                Profile.Notify = null;
                var d = new ProfileData();
                d.Wildcards["R"] = 3;
                dataField.SetValue(null, d);
                if (collectionEvent != null) collectionEvent.SetValue(null, (Action)(() => collectionSends++));   // instead of telling the engine
                if (changedEvent != null) changedEvent.SetValue(null, null);
                var demand = new List<KeyValuePair<JObject, int>>
                    { new KeyValuePair<JObject, int>(new JObject { ["name"] = "Check Rare", ["rarity"] = "rare", ["set"] = "TST" }, 1) };
                var quote = Profile.QuoteCrafts(demand);
                string why1, why2;
                int first = Profile.CraftAll(quote, out why1);
                int second = Profile.CraftAll(quote, out why2);
                Check("2. CraftAll twice with one confirmed quote: one craft", first == 1 && second == 0, first + " then " + second + " (" + why2 + ")");
                Check("2. ...one debit: 3 rare wildcards become 2", Profile.Wildcards("R") == 2, Profile.Wildcards("R"));
                Check("2. ...one grant: one copy owned", Profile.CopiesOf("Check Rare") == 1, Profile.CopiesOf("Check Rare"));
                Check("2. ...the engine is told once", collectionSends == 1, collectionSends);
                var replay = Profile.QuoteCrafts(demand);
                Check("2. a fresh quote after crafting asks for nothing more", replay.Total == 0);
            }
            finally
            {
                dataField.SetValue(null, realData);
                Profile.PathOverride = realPath;
                Profile.Notify = realNotify;
                if (collectionEvent != null) collectionEvent.SetValue(null, realCollection);
                if (changedEvent != null) changedEvent.SetValue(null, realChanged);
                try { System.IO.File.Delete(scratch); } catch (Exception) { }
            }
        }

        /// <summary>Review 3.6, 4: a filtered library, a deck focused, a copy saved under another name, the
        /// editor closed. inFilter: the copy's name matches the search (focus moves to it) or not (a note, and no
        /// hidden selection). The deck Play uses never changes.</summary>
        static void SavedCopyFocus(string copyName, bool inFilter)
        {
            const string id = "fixture:09";
            string copyId = "fixture:copy";
            string play = null;
            Do(() =>
            {
                PlayerPrefs.SetString("planes.playDeck", "fixture:02");
                play = PlayerPrefs.GetString("planes.playDeck", "");
                ((InputField)Get(menu, "deckSearchBox")).text = inFilter ? "Stomp" : "Fixture";
                var list = Fixture();
                ((JObject)list[8])["name"] = inFilter ? "Stompy" : "Fixture deck 09";
                menu.SetDecks(list);
            });
            Settle();
            Do(() =>
            {
                EventSystem.current.SetSelectedGameObject(TileOf(id).gameObject);
                Call(menu, "Select", id);
                Call(menu, "EditSelected");
                CloseEditor(copyId);                     // the editor saved a copy and closed
                var list = Fixture();
                ((JObject)list[8])["name"] = inFilter ? "Stompy" : "Fixture deck 09";
                list.Add(new JObject { ["id"] = copyId, ["source"] = "custom", ["name"] = copyName, ["kind"] = "constructed", ["format"] = "Modern", ["colors"] = "G", ["missing"] = 0 });
                menu.SetDecks(list);                     // the engine's list after the save
            });
            Settle();
            Do(() =>
            {
                var focused = EventSystem.current.currentSelectedGameObject;
                var copy = TileOf(copyId);
                string search = ((InputField)Get(menu, "deckSearchBox")).text;
                if (inFilter)
                {
                    Check("4. Save As in the filter: the focus is on the copy", copy != null && focused == copy.gameObject, focused);
                    Check("4. ...the copy is selected", (string)Get(menu, "selectedId") == copyId);
                }
                else
                {
                    Check("4. Save As outside the filter: no tile for the copy and nothing hidden selected", copy == null && Get(menu, "selectedId") == null);
                    Check("4. ...the focus stays on a deck on show", focused != null && focused.transform.parent == (RectTransform)Get(menu, "grid"));
                }
                Check("4. ...the search is kept", search == (inFilter ? "Stomp" : "Fixture"));
                Check("4. ...the deck Play uses is unchanged", PlayerPrefs.GetString("planes.playDeck", "") == play);
            });
        }

        /// <summary>Review 3.6, 4: renaming the deck Play uses moves Play along; a copy does not.</summary>
        static void PlayDeckRename()
        {
            PlayerPrefs.SetString("planes.playDeck", "con:Riverlight");
            Call(menu, "RemapDeckId", "con:Something else", "con:Other");
            Check("4. another deck's rename leaves Play alone", PlayerPrefs.GetString("planes.playDeck", "") == "con:Riverlight");
            Call(menu, "RemapDeckId", "con:Riverlight", "con:Riverlight 2");
            Check("4. renaming the Play deck moves Play to its new id", PlayerPrefs.GetString("planes.playDeck", "") == "con:Riverlight 2");
        }

        static void Finish()
        {
            try
            {
                if (menu != null)
                {
                    if (menu.BuilderOpen) CloseEditor(null);
                    Set(menu, "send", savedSend);
                    Set(menu, "search", savedSearch ?? "");
                    var colors = (HashSet<char>)Get(menu, "colorFilter");
                    colors.Clear();
                    foreach (char c in savedColors) colors.Add(c);
                    Set(menu, "selectedId", savedSelected);
                    menu.SetDecks((JArray)savedDecks);
                    Call(menu, "ShowPage", savedPage);
                }
                if (hadPlayDeck) PlayerPrefs.SetString("planes.playDeck", savedPlayDeck);
                else PlayerPrefs.DeleteKey("planes.playDeck");
                PlayerPrefs.Save();
            }
            catch (Exception e) { failures.Add("putting things back: " + e.Message); }
            Report("CheckDeckLibrary in Play");
        }

        // ------------------------------------------------------------------ reflection

        const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static object PageValue(string name)
        {
            var t = typeof(MainMenu).GetNestedType("Page", BindingFlags.NonPublic);
            return Enum.Parse(t, name);
        }

        static object Get(object o, string name)
        {
            var f = o.GetType().GetField(name, All);
            if (f == null) throw new MissingFieldException(o.GetType().Name, name);
            return f.GetValue(o);
        }

        static void Set(object o, string name, object value)
        {
            var f = o.GetType().GetField(name, All);
            if (f == null) throw new MissingFieldException(o.GetType().Name, name);
            f.SetValue(o, value);
        }

        static object Call(object o, string name, params object[] args)
        {
            var m = o.GetType().GetMethods(All).FirstOrDefault(x => x.Name == name && x.GetParameters().Length == args.Length);
            if (m == null) throw new MissingMethodException(o.GetType().Name, name);
            return m.Invoke(o, args);
        }
    }
}
