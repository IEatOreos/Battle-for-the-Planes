// Battle for the Planes - the deck editor's pop-ups and its second view: the filter drawer, the menus of
// a card and of the deck, renaming, pasting a list, statistics, the printings of a card, leaving, and
// the table view that lays the deck out in piles by mana value. See DeckBuilder.cs for the screen itself.
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Planes
{
    public partial class DeckBuilder
    {
        JObject printingFor;

        // ================================================================== pop-up basics

        /// <summary>A framed window over the editor. Clicking beside it closes it.</summary>
        RectTransform Popup(string name, float x, float y, float w, float h, float veil = 0.72f, bool animate = true)
        {
            ClosePopups();
            MenuKit.Veil(popups, ClosePopups, veil);
            var win = MenuKit.Window(name, popups);
            win.Place(x, y, w, h);
            if (animate) Arrive(win, ReviewOpenTime, 8f);
            return win;
        }

        /// <summary>The marble lintel across the top of a window: it carries the title, and the close button
        /// if asked. w and h are the window's size.</summary>
        void Lintel(RectTransform win, string title, float w, float h, bool close = false)
        {
            float y = h / 2 - 14 - 30;
            var slab = Stone.Slab("Lintel", win, 0, y, w - 28, 60, 0.17f);
            var dentils = Stone.Band("Dentils", win, "ed_dentils", 0, y - 36, w - 28, 12, 8.4f);
            dentils.color = new Color(1, 1, 1, 0.92f);
            var t = UIKit.Title("Heading", slab, title, 25, Stone.GoldText, TextAnchor.MiddleLeft);
            t.rectTransform.Fill();
            t.rectTransform.offsetMin = new Vector2(26, 0);
            t.rectTransform.offsetMax = new Vector2(close ? -70 : -26, 0);
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = 15;
            t.resizeTextMaxSize = 25;
            if (close) Stone.IconButton("Close", slab, "close", (w - 28) / 2 - 34, 0, 40, ClosePopups);
        }

        void ClosePopups()
        {
            var fading = popups != null ? popups.GetComponent<PopupFade>() : null;
            if (fading != null) fading.Stop();          // a window closing softly is gone now
            UIKit.Clear(popups);
            drawer = null;
            printingFor = null;
            HidePreview();
            Tips.Hide();
            UpdateFilterMarks();
        }

        static Text Caption(Transform parent, string text, float x, float y, float w)
        {
            var t = UIKit.Label("Caption", parent, text, 14, Theme.Brass, TextAnchor.MiddleLeft, FontStyle.Bold);
            t.rectTransform.Place(x + w / 2, y, w, 22);
            return t;
        }

        Button Chip(Transform parent, string text, float x, float y, float w, bool on, Action onClick, int fontSize = 16)
        {
            var plate = Stone.Plate("Chip" + text, parent, on ? MenuKit.TealBright : Stone.ChipOff);
            plate.rectTransform.Place(x, y, w, 38);
            var t = UIKit.Label("Label", plate.transform, text, fontSize, on ? Color.white : Theme.TextDim, TextAnchor.MiddleCenter, FontStyle.Bold);
            t.rectTransform.Fill(2);
            var b = plate.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() => onClick());
            return b;
        }

        /// <summary>A short list of actions beside an element.</summary>
        void Menu(RectTransform over, string title, List<KeyValuePair<string, Action>> items)
        {
            Vector3 p = popups.InverseTransformPoint(over.position);
            float w = 320, h = 34 + items.Count * 48 + (title != null ? 44 : 0);
            float x = p.x > PanelLeft ? PanelLeft - w / 2 - 14 : Mathf.Clamp(p.x, -940 + w / 2, PanelLeft - w / 2);
            float y = Mathf.Clamp(p.y, -530 + h / 2, 500 - h / 2);
            var win = Popup("Menu", x, y, w, h, 0.0f);
            float top = h / 2 - 22;
            if (title != null)
            {
                var t = UIKit.Label("Title", win, title, 18, Theme.Brass, TextAnchor.MiddleCenter, FontStyle.Bold);
                t.rectTransform.Place(0, top - 12, w - 30, 26);
                t.resizeTextForBestFit = true;
                t.resizeTextMinSize = 12;
                t.resizeTextMaxSize = 18;
                top -= 44;
            }
            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                var b = MenuKit.Btn("Item" + i, win, item.Key, () => { ClosePopups(); item.Value(); }, 18);
                MenuKit.Flat(b);
                b.GetComponent<RectTransform>().Place(0, top - 18 - i * 48, w - 32, 42);
            }
        }

        static KeyValuePair<string, Action> Item(string text, Action a) { return new KeyValuePair<string, Action>(text, a); }

        // ================================================================== the filter drawer

        void ToggleDrawer()
        {
            if (drawer != null) { ClosePopups(); return; }
            BuildDrawer();
        }

        static readonly string[] SortKeys = { "name", "mv", "color", "type", "rarity", "newest" };
        static readonly string[] SortNames = { "Name", "Cost", "Color", "Type", "Rarity", "Newest" };

        void BuildDrawer()
        {
            bool fresh = drawer == null;
            var win = Popup("FilterDrawer", 20, 176, 880, 470, 0.0f, fresh);
            drawer = win;
            UpdateFilterMarks();
            Action again = () => { BuildDrawer(); NewSearch(); };

            float lx = -410, cx = -250, y = 188;
            Caption(win, "MANA VALUE", lx, y, 150);
            for (int i = 0; i <= 7; i++)
            {
                int v = i;
                Chip(win, i == 7 ? "7+" : i.ToString(), cx + 27 + i * 60, y, 54, manaValues.Contains(v),
                    () => { if (!manaValues.Remove(v)) manaValues.Add(v); again(); });
            }

            y -= 56;
            Caption(win, "RARITY", lx, y, 150);
            string[] rk = { "C", "U", "R", "M" }, rn = { "Common", "Uncommon", "Rare", "Mythic" };
            for (int i = 0; i < 4; i++)
            {
                string k = rk[i];
                Chip(win, rn[i], cx + 58 + i * 122, y, 116, rarities.Contains(k), () => { if (!rarities.Remove(k)) rarities.Add(k); again(); });
            }

            y -= 56;
            Caption(win, "SEARCH LOOKS IN", lx, y, 150);
            Chip(win, "Name", cx + 58, y, 116, inName, () => { inName = !inName || !(inType || inText); again(); });
            Chip(win, "Type line", cx + 180, y, 116, inType, () => { inType = !inType; if (!(inName || inType || inText)) inName = true; again(); });
            Chip(win, "Rules text", cx + 302, y, 116, inText, () => { inText = !inText; if (!(inName || inType || inText)) inName = true; again(); });

            y -= 56;
            Caption(win, "SET", lx, y, 150);
            float setY = y;
            if (setCode != null)
            {
                Chip(win, setCode + "  ·  " + (setName ?? ""), cx + 170, y, 340, true, () => { setCode = setName = null; again(); }, 15);
                var any = UIKit.Label("Any", win, "click to show every set again", 15, Theme.TextDim, TextAnchor.MiddleLeft, FontStyle.Italic);
                any.rectTransform.Place(cx + 500, y, 300, 24);
            }

            y -= 56;
            Caption(win, "SORT BY", lx, y, 150);
            for (int i = 0; i < SortKeys.Length; i++)
            {
                string k = SortKeys[i];
                Chip(win, SortNames[i], cx + 41 + i * 88, y, 82, sort == k, () => { sort = k; again(); });
            }
            Chip(win, descending ? "High to low" : "Low to high", cx + 596, y, 120, false, () => { descending = !descending; again(); }, 15);

            y -= 56;
            Caption(win, "SHOW", lx, y, 150);
            Chip(win, "Only cards this deck can use", cx + 140, y, 280, legalOnly, () => { legalOnly = !legalOnly; again(); });
            if (IsCommander) Chip(win, "Possible commanders only", cx + 420, y, 264, commandersOnly, () => { commandersOnly = !commandersOnly; again(); });

            y -= 56;
            Caption(win, "CARD SIZE", lx, y, 150);
            int size = PlayerPrefs.GetInt(PrefSize, 1);
            string[] sizes = { "Large", "Medium", "Small" };
            for (int i = 0; i < 3; i++)
            {
                int s = i;
                Chip(win, sizes[i], cx + 50 + i * 106, y, 100, size == s, () =>
                {
                    PlayerPrefs.SetInt(PrefSize, s);
                    PlayerPrefs.Save();
                    SetSize(s);
                    again();
                });
            }
            var reset = MenuKit.Btn("Reset", win, "Clear all filters", () => { ClosePopups(); ResetFilters(); }, 17);
            reset.GetComponent<RectTransform>().Place(318, y, 200, 42);

            // the set box comes last so its suggestions lie over the rows under it
            if (setCode == null)
            {
                var box = MenuKit.Input("Set", win, "Type a set's name or code  (Modern Horizons, MH3...)", 17);
                box.GetComponent<RectTransform>().Place(cx + 190, setY, 380, 42);
                var drop = UIKit.Rect("Suggestions", win);
                drop.Place(cx + 190, setY - 21, 380, 0);
                box.onValueChanged.AddListener(v => SuggestSets(drop, v, again));
            }
        }

        void SuggestSets(RectTransform drop, string typed, Action again)
        {
            UIKit.Clear(drop);
            typed = (typed ?? "").Trim().ToLowerInvariant();
            if (typed.Length == 0 || allSets == null) return;
            var found = allSets.OfType<JObject>()
                .Where(s => (s.Value<string>("code") ?? "").ToLowerInvariant().StartsWith(typed) || (s.Value<string>("name") ?? "").ToLowerInvariant().Contains(typed))
                .OrderBy(s => (s.Value<string>("code") ?? "").ToLowerInvariant() == typed ? 0 : 1)
                .Take(6).ToList();
            if (found.Count == 0) return;
            var bg = Stone.Plate("Bg", drop, new Color32(8, 10, 24, 252));
            bg.rectTransform.Place(0, -found.Count * 20 - 4, 380, found.Count * 40 + 8);
            for (int i = 0; i < found.Count; i++)
            {
                var s = found[i];
                string code = s.Value<string>("code"), name = s.Value<string>("name");
                var b = MenuKit.Btn("Set" + code, drop, code + "   ·   " + name + "   <color=#A0A2C0>" + s.Value<int>("year") + "</color>", () =>
                {
                    setCode = code;
                    setName = name;
                    again();
                }, 16, new Color32(30, 35, 72, 255));
                MenuKit.Flat(b);
                b.GetComponent<RectTransform>().Place(0, -24 - i * 40, 372, 36);
            }
        }

        // ================================================================== menus of a card and of the deck

        void RowMenu(JObject e, RectTransform over)
        {
            HidePreview();
            string section = e.Value<string>("section") ?? "main";
            int count = e.Value<int?>("count") ?? 1, max = e.Value<int?>("max") ?? 4;
            var items = new List<KeyValuePair<string, Action>>();
            if (section == "commander")
            {
                items.Add(Item("Step down as commander", () => Op("uncommander", e)));
            }
            else
            {
                if (count < max) items.Add(Item("Add one more", () => Op("add", e, section)));
                items.Add(Item("Take one out", () => Op("remove", e, section)));
                if (count > 1) items.Add(Item("Take all " + count + " out", () => Op("set", e, section, m => m["count"] = 0)));
                if (CountOf("sideMax") > 0)
                {
                    string to = section == "main" ? "sideboard" : "main";
                    items.Add(Item(section == "main" ? "Move one to the sideboard" : "Move one to the deck", () => Op("move", e, section, m => { m["to"] = to; m["count"] = 1; })));
                }
                if (IsCommander && e.Value<bool?>("canCommand") == true)
                    items.Add(Item(e.Value<string>("crown") == "lead" || e["crown"] == null ? "Make this the commander" : CrownLabel(e), () => Op("commander", e)));
            }
            CraftMenuItem(items, e);
            items.Add(Item("Choose another printing", () =>
            {
                printingFor = e;
                send(new JObject { ["type"] = "card_printings", ["name"] = e.Value<string>("name") });
            }));
            Menu(over, e.Value<string>("name"), items);
        }

        void MoreMenu()
        {
            var items = new List<KeyValuePair<string, Action>>
            {
                Item("Save now", () => SendSave()),
                Item("Save a copy under another name", SaveAsPopup),
                Item("Rename the deck", RenamePopup),
                Item("Deck statistics", StatsPopup),
            };
            if (!IsCommander) items.Add(Item("Change the format", FormatPopup));
            items.Add(Item("Take every card out", () => Confirm("Take every card out of \"" + deck.Value<string>("name") + "\"?\nUndo brings them back.", "Empty the deck", () => Op("clear", null, null, m => m["section"] = "all"), true)));
            var anchor = panel.Find("More") as RectTransform;
            Menu(anchor != null ? anchor : panel, null, items);
        }

        void FormatPopup()
        {
            if (deck == null || IsCommander) return;
            var items = new List<KeyValuePair<string, Action>>();
            foreach (string f in formats)
            {
                string format = f;
                items.Add(Item(format == deck.Value<string>("format") ? "●  " + format : format, () => Op("format", null, null, m => m["format"] = format)));
            }
            var anchor = panel.Find("Format") as RectTransform;
            Menu(anchor != null ? anchor : panel, "Format", items);
        }

        void Confirm(string text, string yes, Action onYes, bool danger)
        {
            var win = Popup("Confirm", 0, 0, 680, 300);
            var t = UIKit.Label("Text", win, text, 24, Theme.Text);
            t.rectTransform.Place(0, 46, 600, 130);
            Color? yesColor = null;
            if (danger) yesColor = new Color32(168, 52, 64, 255);
            var y = MenuKit.Btn("Yes", win, yes, () => { ClosePopups(); onYes(); }, 21, yesColor, !danger);
            y.GetComponent<RectTransform>().Place(-140, -88, 250, 58);
            var n = MenuKit.Btn("No", win, "Cancel", ClosePopups, 21);
            n.GetComponent<RectTransform>().Place(140, -88, 250, 58);
        }

        // ================================================================== naming, saving, leaving

        void NamePopup(string title, string start, string button, Action<string> onName)
        {
            var win = Popup("Name", 0, 60, 700, 290);
            Lintel(win, title, 700, 290);
            var box = MenuKit.Input("Box", win, "Deck name", 24);
            box.GetComponent<RectTransform>().Place(0, 16, 620, 56);
            box.text = start ?? "";
            box.characterLimit = 60;
            Action go = () =>
            {
                string v = (box.text ?? "").Trim();
                if (v.Length == 0) return;
                ClosePopups();
                onName(v);
            };
            box.onSubmit.AddListener(_ => go());
            var ok = MenuKit.Btn("Ok", win, button, go, 21, null, true);
            ok.GetComponent<RectTransform>().Place(190, -84, 240, 58);
            var no = MenuKit.Btn("Cancel", win, "Cancel", ClosePopups, 21);
            no.GetComponent<RectTransform>().Place(-60, -84, 220, 58);
            box.Select();
            box.ActivateInputField();
        }

        void RenamePopup()
        {
            if (deck == null) return;
            NamePopup("Name your deck", deck.Value<string>("name"), "Rename", v => Op("rename", null, null, m => m["name"] = v));
        }

        void SaveAsPopup()
        {
            if (deck == null) return;
            NamePopup("Save a copy", deck.Value<string>("name") + " (copy)", "Save the copy", v => SendSave(v));
        }

        /// <summary>The Done button: saves the deck (when something changed) and goes back to the decks.</summary>
        void Done()
        {
            if (deck == null) { Close(); return; }
            if (!Unsaved)
            {
                if (string.IsNullOrEmpty(deck.Value<string>("id")) && savedId == null) toast("Nothing was changed, so no deck was saved.", Theme.TextDim);
                Close();
                return;
            }
            if (closeOnSave >= 0) return;          // Done was pressed already: its save is on its way
            SendSave(close: true);
        }

        /// <summary>The Back button and Esc: asks first when there are changes that are not saved.</summary>
        void AskLeave()
        {
            if (!Unsaved) { Close(); return; }
            var win = Popup("Leave", 0, 0, 760, 320);
            var t = UIKit.Label("Text", win, "Save your changes to\n\"" + deck.Value<string>("name") + "\"?", 26, Theme.Text);
            t.rectTransform.Place(0, 60, 680, 120);
            var save = MenuKit.Btn("Save", win, "Save and close", () => { ClosePopups(); Done(); }, 21, null, true);
            save.GetComponent<RectTransform>().Place(-236, -92, 230, 58);
            var drop = MenuKit.Btn("Drop", win, "Don't save", () => { ClosePopups(); Close(); }, 21, new Color32(168, 52, 64, 255));
            drop.GetComponent<RectTransform>().Place(0, -92, 210, 58);
            var stay = MenuKit.Btn("Stay", win, "Keep editing", ClosePopups, 21);
            stay.GetComponent<RectTransform>().Place(230, -92, 220, 58);
        }

        // ================================================================== pasting a list, notes

        void ImportPopup()
        {
            var win = Popup("Import", 0, 0, 980, 860);
            Lintel(win, "Paste a decklist", 980, 860);
            var hint = UIKit.Label("Hint", win,
                "One card per line, like \"4 Llanowar Elves\". " + (IsCommander ? "Put your commander under a line that says \"Commander\". " : "Cards under a line that says \"Sideboard\" go to the sideboard. ") +
                "Lists copied from most deck websites work as they are. The list replaces the cards in this deck; Undo brings them back.",
                17, Theme.TextDim, TextAnchor.UpperLeft);
            hint.rectTransform.Place(0, 302, 880, 70);
            var box = MenuKit.Input("List", win, IsCommander ? "Commander\n1 Your Commander\n\nDeck\n1 Sol Ring\n1 Command Tower\n..." : "4 Llanowar Elves\n20 Forest\n...\n\nSideboard\n2 Naturalize", 18, true);
            box.GetComponent<RectTransform>().Place(0, -20, 880, 560);
            var use = MenuKit.Btn("Use", win, "Use this list", () =>
            {
                string text = box.text;
                if (string.IsNullOrWhiteSpace(text)) { toast("Paste a decklist first.", Theme.Ember); return; }
                ClosePopups();
                Op("import", null, null, m => m["text"] = text);
            }, 21, null, true);
            use.GetComponent<RectTransform>().Place(330, -366, 220, 58);
            var paste = MenuKit.Btn("Paste", win, "Paste from clipboard", () => { box.text = GUIUtility.systemCopyBuffer; }, 20);
            paste.GetComponent<RectTransform>().Place(80, -366, 250, 58);
            var no = MenuKit.Btn("Cancel", win, "Cancel", ClosePopups, 20);
            no.GetComponent<RectTransform>().Place(-340, -366, 200, 58);
            box.Select();
        }

        void ShowNotes(string title, List<string> lines)
        {
            float h = Mathf.Min(760, 190 + lines.Count * 34);
            var win = Popup("Notes", 0, 0, 860, h);
            Lintel(win, title, 860, h);
            ScrollRect unused;
            var list = Scroller("Lines", win, 0, 6, 780, h - 190, out unused);
            float y = 6;
            foreach (string line in lines)
            {
                var dot = UIKit.Panel("Dot", list, Theme.Brass, MenuKit.Gem);
                dot.raycastTarget = false;
                dot.rectTransform.PlaceTop(-374, y + 8, 12, 12);
                var t = UIKit.Label("Line", list, line, 19, Theme.Text, TextAnchor.MiddleLeft);
                t.rectTransform.PlaceTop(12, y, 730, 28);
                t.resizeTextForBestFit = true;
                t.resizeTextMinSize = 13;
                t.resizeTextMaxSize = 19;
                y += 34;
            }
            list.sizeDelta = new Vector2(0, y + 6);
            var ok = MenuKit.Btn("Ok", win, "Close", ClosePopups, 21, null, true);
            ok.GetComponent<RectTransform>().Place(0, -h / 2 + 52, 220, 56);
        }

        /// <summary>A scrolling area whose contents are placed by hand (PlaceTop). Returns the content rect: set its height.</summary>
        static RectTransform Scroller(string name, Transform parent, float x, float y, float w, float h, out ScrollRect scroll)
        {
            var bg = UIKit.Panel(name, parent, new Color(0, 0, 0, 0.001f));
            bg.rectTransform.Place(x, y, w, h);
            scroll = bg.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.scrollSensitivity = 40;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            var viewport = UIKit.Rect("Viewport", bg.transform).Fill();
            viewport.gameObject.AddComponent<RectMask2D>();
            var content = UIKit.Rect("Content", viewport);
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = new Vector2(1, 1);
            content.pivot = new Vector2(0.5f, 1);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;
            scroll.viewport = viewport;
            scroll.content = content;
            return content;
        }

        // ================================================================== statistics

        void StatsPopup()
        {
            if (deck == null) return;
            var stats = deck["stats"] as JObject;
            if (stats == null) return;
            MainMenu.DeckDetailsSound();
            var win = Popup("Statistics", 0, 0, 1180, 700);
            Lintel(win, "Deck statistics", 1180, 700, true);

            // the mana curve: a colonnade, one column per mana value
            Caption(win, "MANA CURVE  (CARDS THAT AREN'T LANDS)", -540, 220, 420);
            var curve = stats["curve"] as JArray;
            var creatures = stats["creatureCurve"] as JArray;
            int tallest = 1;
            if (curve != null) foreach (var n in curve) tallest = Mathf.Max(tallest, (int)n);
            var floor = Stone.Slab("Floor", win, -300, -150, 500, 16, 0.2f);
            floor.GetComponent<RawImage>().raycastTarget = false;
            for (int i = 0; i < 8; i++)
            {
                int n = curve != null && i < curve.Count ? (int)curve[i] : 0;
                int cr = creatures != null && i < creatures.Count ? (int)creatures[i] : 0;
                float x = -510 + i * 60, hgt = 26 + 270f * n / tallest;
                var col = UIKit.Sliced("Col" + i, win, "ed_curvecol", n > 0 ? Color.white : new Color(1, 1, 1, 0.35f));
                col.raycastTarget = false;
                col.rectTransform.Place(x, -142 + hgt / 2, 34, hgt);
                var num = UIKit.Label("N", win, n.ToString(), 20, Theme.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
                num.rectTransform.Place(x, -142 + hgt + 16, 60, 26);
                var lab = UIKit.Label("L", win, i == 7 ? "7+" : i.ToString(), 18, Theme.Brass, TextAnchor.MiddleCenter, FontStyle.Bold);
                lab.rectTransform.Place(x, -176, 60, 24);
                var sub = UIKit.Label("C", win, cr > 0 ? cr.ToString() : "", 14, Theme.Aether);
                sub.rectTransform.Place(x, -198, 60, 20);
            }
            var legend = UIKit.Label("Legend", win, "Teal numbers: how many of them are creatures", 15, Theme.TextDim, TextAnchor.MiddleLeft, FontStyle.Italic);
            legend.rectTransform.Place(-340, -228, 400, 22);

            // card types
            Caption(win, "CARD TYPES", 40, 220, 300);
            var typesOf = stats["types"] as JObject;
            float y = 184;
            int whole = Mathf.Max(1, CountOf("main"));
            if (typesOf != null)
                foreach (string g in new[] { "Creatures", "Planeswalkers", "Instants", "Sorceries", "Artifacts", "Enchantments", "Battles", "Lands" })
                {
                    int n = typesOf.Value<int?>(g) ?? 0;
                    if (n == 0) continue;
                    Bar(win, g, n, whole, 40, y, g == "Lands" ? (Color)new Color32(150, 122, 96, 255) : MenuKit.TealBright);
                    y -= 34;
                }

            // colors
            y -= 16;
            Caption(win, "COLORED MANA SYMBOLS IN COSTS", 40, y, 360);
            y -= 36;
            var pips = stats["pips"] as JObject;
            int pipTotal = 0;
            if (pips != null) foreach (char c in "WUBRG") pipTotal += pips.Value<int?>(c.ToString()) ?? 0;
            string[] names = { "White", "Blue", "Black", "Red", "Green" };
            for (int i = 0; i < 5; i++)
            {
                int n = pips != null ? (pips.Value<int?>("WUBRG"[i].ToString()) ?? 0) : 0;
                if (n == 0) continue;
                Bar(win, names[i], n, Mathf.Max(1, pipTotal), 40, y, MenuKit.GemColor("WUBRG"[i]));
                y -= 34;
            }
            if (pipTotal == 0)
            {
                var none = UIKit.Label("None", win, "No colored costs yet.", 17, Theme.TextDim, TextAnchor.MiddleLeft);
                none.rectTransform.Place(240, y, 400, 26);
            }

            // the numbers along the bottom
            float avg = stats.Value<float?>("avgMv") ?? 0f;
            Fact(win, -420, stats.Value<int?>("lands") ?? 0, "lands");
            Fact(win, -200, stats.Value<int?>("creatures") ?? 0, "creatures");
            Fact(win, 20, stats.Value<int?>("otherSpells") ?? 0, "other spells");
            var a = UIKit.Title("Avg", win, avg.ToString("0.00"), 34, Theme.Brass);
            a.rectTransform.Place(240, -276, 200, 44);
            var al = UIKit.Label("AvgL", win, "average mana value", 16, Theme.TextDim);
            al.rectTransform.Place(240, -312, 220, 22);
            var cardsLine = UIKit.Title("Total", win, CountOf(IsCommander ? "total" : "main") + " / " + CountOf("target"), 34, Theme.Text);
            cardsLine.rectTransform.Place(460, -276, 220, 44);
            var cl = UIKit.Label("TotalL", win, "cards", 16, Theme.TextDim);
            cl.rectTransform.Place(460, -312, 220, 22);
        }

        static void Fact(Transform win, float x, int n, string label)
        {
            var v = UIKit.Title("V", win, n.ToString(), 34, Theme.Text);
            v.rectTransform.Place(x, -276, 200, 44);
            var l = UIKit.Label("L", win, label, 16, Theme.TextDim);
            l.rectTransform.Place(x, -312, 200, 22);
        }

        static void Bar(Transform win, string label, int n, int whole, float x, float y, Color color)
        {
            var l = UIKit.Label("Label", win, label, 18, Theme.Text, TextAnchor.MiddleLeft);
            l.rectTransform.Place(x + 70, y, 140, 26);
            var track = Stone.Plate("Track", win, new Color32(10, 12, 28, 255));
            track.raycastTarget = false;
            track.rectTransform.Place(x + 300, y, 300, 18);
            float w = Mathf.Max(8, 300f * n / whole);
            var fill = Stone.Plate("Fill", win, color);
            fill.raycastTarget = false;
            fill.rectTransform.Place(x + 150 + w / 2, y, w, 18);
            var v = UIKit.Label("N", win, n.ToString(), 18, Theme.Text, TextAnchor.MiddleRight, FontStyle.Bold);
            v.rectTransform.Place(x + 480, y, 50, 26);
        }

        // ================================================================== the printings of a card

        void ShowPrintings(JObject msg)
        {
            var e = printingFor;
            var list = msg["printings"] as JArray;
            if (e == null || list == null || msg.Value<string>("name") != e.Value<string>("name")) return;
            if (list.Count <= 1)
            {
                ClosePopups();
                toast(e.Value<string>("name") + " has only this one printing.", Theme.TextDim);
                return;
            }
            var win = Popup("Printings", 0, 0, 1320, 900);
            printingFor = e;
            Lintel(win, "Printings of " + e.Value<string>("name"), 1320, 900, true);
            var hint = UIKit.Label("Hint", win, "Pick the picture you like. It plays the same.", 17, Theme.TextDim, TextAnchor.MiddleLeft);
            hint.rectTransform.Place(-210, 346, 800, 24);
            ScrollRect unused;
            var content = Scroller("Grid", win, 0, -40, 1240, 730, out unused);
            const int perRow = 6;
            float pitchX = 1240f / perRow, w = 172, h = w * 1.4f, pitchY = h + 64;
            string section = e.Value<string>("section") ?? "main", current = CardImages.SetOf(e);
            var faces = new List<KeyValuePair<CardFace, JObject>>();
            for (int i = 0; i < list.Count; i++)
            {
                var p = (JObject)list[i];
                var card = (JObject)e.DeepClone();
                card["set"] = p.Value<string>("set");
                card["rarity"] = p.Value<string>("rarity");
                foreach (string f in new[] { "img", "num", "style" })     // which exact version: its own picture
                    if (p[f] != null) card[f] = p[f]; else card.Remove(f);
                string set = CardImages.SetOf(card), style = p.Value<string>("style");
                card.Remove("issue");
                float x = -620 + pitchX * (i % perRow + 0.5f), top = 12 + (i / perRow) * pitchY;
                var slot = UIKit.Rect("Printing", content);
                slot.PlaceTop(x, top, w, h + 52);
                var hit = UIKit.Panel("Hit", slot, new Color(0, 0, 0, 0.001f));
                hit.rectTransform.Fill();
                if (set == current)
                {
                    var halo = MenuKit.Halo(slot, Theme.Brass, 18f);
                    halo.rectTransform.offsetMin = new Vector2(-18, 34);
                    halo.gameObject.SetActive(true);
                }
                var face = new CardFace("Face", slot, w);
                face.Root.Place(0, 26, w, h);
                faces.Add(new KeyValuePair<CardFace, JObject>(face, card));
                string code = p.Value<string>("set") + (string.IsNullOrEmpty(style) ? "" : "  ·  " + Styled(style));
                var label = UIKit.Label("Set", slot, (p.Value<string>("setName") ?? set) + "\n<color=#A0A2C0>" + code + (p["year"] != null ? "  ·  " + p.Value<int>("year") : "") + "</color>",
                    14, set == current ? Theme.Brass : Theme.Text);
                label.supportRichText = true;
                label.rectTransform.Place(0, -h / 2 - 4, w + 24, 44);
                var hot = Hot.On(slot);
                hot.Left = () =>
                {
                    ClosePopups();
                    if (set != current) Op("printing", e, section, m => m["newSet"] = set);
                };
                slot.gameObject.AddComponent<HoverPop>().Scale = 1.04f;
            }
            content.sizeDelta = new Vector2(0, 12 + ((list.Count + perRow - 1) / perRow) * pitchY + 10);
            FetchFaces(faces);
        }

        /// <summary>"full art" as a label: "Full art".</summary>
        static string Styled(string style) => char.ToUpperInvariant(style[0]) + style.Substring(1);

        /// <summary>Shows many cards: the ones whose pictures are on this PC at once, the rest as their
        /// pictures arrive, in order, a few at a time.</summary>
        void FetchFaces(List<KeyValuePair<CardFace, JObject>> faces)
        {
            foreach (var f in faces)
                if (!f.Key.ShowIfCached(f.Value)) f.Key.Request();
        }

        // ================================================================== the table view: piles by mana value

        /// <summary>Switches between the collection grid and the split layout: one row of the collection along
        /// the top and the deck laid out by cost under it. Both draw the same deck from the engine and keep the
        /// search, its filters and the section being edited; switching saves nothing.</summary>
        void SetTableView(bool on)
        {
            ClosePopups();
            if (tableView == on) return;
            int first = offset;
            if (!on) CaptureTable();
            tableView = on;
            PlayCue("ViewSwitch", DeckCues.ViewSwitch);
            tableHolder.gameObject.SetActive(on);
            float arrowsY = (GridTop + SplitY) / 2f;
            prevBtn.GetComponent<RectTransform>().anchoredPosition = on ? new Vector2(-922, arrowsY) : new Vector2(LeftX - 148, -493);
            nextBtn.GetComponent<RectTransform>().anchoredPosition = on ? new Vector2(422, arrowsY) : new Vector2(LeftX + 148, -493);
            pageLabel.transform.parent.gameObject.SetActive(!on);
            hintLabel.rectTransform.anchoredPosition = on ? new Vector2(-678, -520) : new Vector2(-678, -493);
            UpdateFilterMarks();
            if (on) BuildTable();
            else { UIKit.Clear(tableHolder); tableScroll = null; tableShownFor = null; tableRing = null; }
            // the page size changes: start on the page that holds the first card shown before
            offset = first - first % PageSize;
            cells.Clear();
            if (results != null) { Invalidate(); Search(); }
        }

        void BuildTable()
        {
            CaptureTable();             // where the piles stood, under the section they showed
            UIKit.Clear(tableHolder);
            tableScroll = null;
            tableRing = null;
            tableShownFor = null;
            HidePreview();
            foreach (var key in tableSlots.Keys.ToList()) tableSlots.Remove(key);
            tableLaid = new List<Laid>();
            if (deck == null) return;
            var entries = Section(tab).ToList();
            const float areaW = 1392, top = TableTop, bottom = TableBottom;
            // the seam between the collection row and the deck
            var seam = UIKit.Panel("Divider", tableHolder, new Color(0.62f, 0.72f, 1f, 0.35f));
            seam.raycastTarget = false;
            seam.rectTransform.Place(LeftX, SplitY - 10, areaW, 2);
            if (entries.Count == 0)
            {
                // in the piles' own area, clear of the collection row above (which may be saying "No cards match")
                float cy = PileEmptyY();
                var none = UIKit.Label("None", tableHolder, tab == "sideboard" ? "The sideboard is empty." : "No cards in the deck yet.", 26, Theme.Text);
                none.rectTransform.Place(LeftX, cy + PileEmptyTitleDy, 800, 40);
                var back = MenuKit.Btn("Back", tableHolder, "Browse the collection", () => SetTableView(false), 20);
                back.GetComponent<RectTransform>().Place(LeftX, cy + PileEmptyButtonDy, 280, 52);
                return;
            }

            // nine piles: mana value 0 to 7+, then the lands
            var piles = new List<JObject>[9];
            for (int i = 0; i < 9; i++) piles[i] = new List<JObject>();
            foreach (var e in entries)
            {
                if (e.Value<string>("group") == "Lands") piles[8].Add(e);
                else piles[Mathf.Clamp(e.Value<int?>("mv") ?? 0, 0, 7)].Add(e);
            }
            ScrollRect scroll;
            var content = Scroller("Piles", tableHolder, LeftX, (top + bottom) / 2, areaW, top - bottom, out scroll);
            float pitch = areaW / 9, w = 142, h = w * 1.4f, tallest = 0;
            var faces = new List<KeyValuePair<CardFace, JObject>>();
            for (int p = 0; p < 9; p++)
            {
                float x = -areaW / 2 + pitch * (p + 0.5f);
                int n = piles[p].Sum(e => e.Value<int>("count"));
                var head = Stone.Plate("Head" + p, content, n > 0 ? Stone.Socket : (Color)new Color32(14, 16, 36, 255));
                head.raycastTarget = false;
                head.rectTransform.PlaceTop(x, 6, w, 30);
                string label = p == 8 ? "LANDS" : "COST " + (p == 7 ? "7+" : p.ToString());
                // a long pile closes up so that it still fits the screen (a very long one scrolls)
                float strip = piles[p].Count > 1 ? Mathf.Clamp((top - bottom - 46 - h - 16) / (piles[p].Count - 1), 19, 30) : 30;
                var ht = UIKit.Label("T", head.transform, label + "   <color=#A0A2C0>" + n + "</color>", 15, n > 0 ? Theme.Brass : Theme.TextDim, TextAnchor.MiddleCenter, FontStyle.Bold);
                ht.supportRichText = true;
                ht.rectTransform.Fill();
                for (int i = 0; i < piles[p].Count; i++)
                {
                    var e = piles[p][i];
                    float cardTop = 46 + i * strip;
                    var slot = UIKit.Rect("Card", content);
                    slot.PlaceTop(x, cardTop, w, h);
                    var hit = UIKit.Panel("Hit", slot, new Color(0, 0, 0, 0.001f));
                    hit.rectTransform.Fill();
                    var face = new CardFace("Face", slot, w);
                    face.Root.Place(0, 0, w, h);
                    face.Dim(e.Value<string>("issue") != null);
                    faces.Add(new KeyValuePair<CardFace, JObject>(face, e));
                    int count = e.Value<int>("count");
                    if (count > 1)
                    {
                        var badge = Stone.Plate("Times", slot, new Color32(8, 10, 24, 240));
                        badge.raycastTarget = false;
                        badge.rectTransform.Place(w / 2 - 22, h / 2 - 15, 36, 22);
                        var bt = UIKit.Label("T", badge.transform, "×" + count, 15, Theme.Brass, TextAnchor.MiddleCenter, FontStyle.Bold);
                        bt.rectTransform.Fill();
                    }
                    var laid = new Laid { Key = EntryKey(tab, e), Pile = p, Index = i, Top = cardTop, Height = h };
                    tableLaid.Add(laid);
                    tableSlots[laid.Key] = slot;
                    var place = PlaceFor(tablePlaces, tab);
                    // left-click takes a copy out, right-click opens its menu; either keeps this card in focus
                    var hot = Hot.On(slot);
                    hot.Left = () => { SetFocus(place, laid); Op("remove", e, e.Value<string>("section")); };
                    hot.Right = () => { SetFocus(place, laid); RowMenu(e, slot); };
                    hot.Enter = () =>
                    {
                        SetFocus(place, laid);
                        RingTable(tableLaid.FindIndex(l => l.Key == laid.Key));
                        QueuePreview(e, slot, 0.15f);
                    };
                    hot.Exit = HidePreview;
                    tallest = Mathf.Max(tallest, cardTop + h);
                }
            }
            content.sizeDelta = new Vector2(0, tallest + 24);
            // laid out: the same card back at the same height (or its neighbour in the pile), before it is shown
            var here = PlaceFor(tablePlaces, tab);
            content.anchoredPosition = new Vector2(0, Restore(here, tableLaid, tallest + 24, top - bottom));
            scroll.StopMovement();
            tableScroll = scroll;
            tableShownFor = tab;
            RingTable(RestoreFocus(here, tableLaid));
            FetchFaces(faces);
        }
    }
}
