// Battle for the Planes - crafting in the deck editor, as in the big online client. Over the cards sit your
// wildcards (common, uncommon, rare, mythic) and the Craft toggle, which turns gold when on. Craft mode shows
// every card the deck can use, collected or not: cards you don't have are greyed, and the four diamonds over
// each card count the copies you own. A click opens Redeem Wildcards over the darkened editor: the card in the
// middle with four diamonds over it, minus / Craft / plus under it, your wildcards and the cost on the right.
// One wildcard of the card's rarity makes one copy. A deck holding cards you don't have shows a Craft button by
// its status line that makes all of them at once. The wallet's own window shows the Wildcard Track and the
// Vault. The rules are in Meta/ProfileCrafting.cs.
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
        /// <summary>The strip between the search bar and the cards: the wildcards, then the Craft toggle.</summary>
        const float StripY = 446;     // under the toolbar's rule, over the cards (GridTop)
        bool craftMode;
        Button craftBtn;
        RectTransform wallet;
        Image craftFlash;
        float craftFlashAt = -1f;
        int craftQty = 1;
        /// <summary>The gold of the Craft toggle when on, and the orange of the copies about to be made.</summary>
        static readonly Color CraftGold = new Color32(214, 152, 34, 255), Making = new Color32(255, 150, 36, 255);

        // ================================================================== the Craft toggle and the wallet

        void BuildWallet()
        {
            // the toggle: the lotus, the word, and a small switch that slides on; all of it turns gold when on
            var plate = Stone.Plate("Craft", root, Stone.Socket);
            plate.rectTransform.Place(380, StripY, 156, 36);
            craftBtn = plate.gameObject.AddComponent<Button>();
            craftBtn.transition = Selectable.Transition.None;
            craftBtn.onClick.AddListener(ToggleCraft);
            var lotus = WildcardArt.Lotus("Lotus", plate.transform, Theme.Brass, 24);
            lotus.rectTransform.anchoredPosition = new Vector2(-54, 0);
            var word = UIKit.Label("Label", plate.transform, "CRAFT", 16, Theme.Brass, TextAnchor.MiddleLeft, FontStyle.Bold);
            word.rectTransform.Place(-4, 0, 70, 28);
            var track = MenuKit.RoundPanel("Switch", plate.transform, new Color32(30, 34, 66, 255));
            track.raycastTarget = false;
            track.rectTransform.Place(50, 0, 40, 20);
            var knob = UIKit.Panel("Knob", track.transform, Theme.TextDim, Theme.Round);
            knob.raycastTarget = false;
            knob.rectTransform.Place(-10, 0, 16, 16);
            plate.gameObject.AddComponent<HoverPop>().Scale = 1.04f;
            Tips.Attach(plate, "Craft: show the cards you don't have, and make them with wildcards");

            wallet = UIKit.Rect("Wallet", root).Place(150, StripY, 266, 36);
            var hit = UIKit.Panel("Hit", wallet, new Color(0, 0, 0, 0.001f));
            hit.rectTransform.Fill();
            Hot.On(hit).Left = WalletPopup;
            Tips.Attach(hit, "Your wildcards  ·  click for the Wildcard Track and the Vault");
            RefreshWallet();
        }

        void RefreshWallet()
        {
            if (wallet == null) return;
            var items = wallet.Find("Items") as RectTransform;
            if (items == null) items = UIKit.Rect("Items", wallet).Fill();
            UIKit.Clear(items);
            for (int i = 0; i < 4; i++)
            {
                string r = Profile.WildcardRarities[i];
                float x = -133 + 33 + i * 66;
                var ic = WildcardArt.Icon("Wild" + r, items, r, 28);
                ic.rectTransform.anchoredPosition = new Vector2(x - 14, 0);
                int n = Profile.Wildcards(r);
                var t = UIKit.Label("Count" + r, items, n.ToString("N0"), 17, n > 0 ? Profile.RarityColor(r) : Theme.TextDim, TextAnchor.MiddleLeft, FontStyle.Bold);
                t.raycastTarget = false;
                t.rectTransform.Place(x + 18, 0, 40, 30);
            }
            if (craftBtn != null)
            {
                var plate = craftBtn.GetComponent<Image>();
                plate.color = craftMode ? CraftGold : Stone.Socket;
                var word = plate.transform.Find("Label").GetComponent<Text>();
                word.color = craftMode ? Color.white : Theme.Brass;
                plate.transform.Find("Lotus").GetComponent<Image>().color = craftMode || WildcardArt.OwnLotus ? Color.white : Theme.Brass;
                var track = plate.transform.Find("Switch").GetComponent<Image>();
                track.color = craftMode ? new Color32(120, 74, 8, 255) : new Color32(30, 34, 66, 255);
                var knob = (RectTransform)track.transform.Find("Knob");
                knob.anchoredPosition = new Vector2(craftMode ? 10 : -10, 0);
                knob.GetComponent<Image>().color = craftMode ? Color.white : Theme.TextDim;
            }
        }

        void ToggleCraft()
        {
            craftMode = !craftMode;
            HidePreview();
            RefreshWallet();
            Notice(craftMode ? "Craft mode: every card is shown. Click one to craft it." : "Craft mode off: only your cards are shown.", Theme.Aether);
            NewSearch();
        }

        /// <summary>The wildcards in full: how many of each, the two Wildcard Tracks and the Vault.</summary>
        void WalletPopup()
        {
            MainMenu.WildcardsOpenSound();
            var win = Popup("Wildcards", 0, 0, 820, 560);
            Lintel(win, "Wildcards", 820, 560, true);
            for (int i = 0; i < 4; i++)
            {
                string r = Profile.WildcardRarities[i];
                float x = -270 + i * 180;
                var ic = WildcardArt.Icon("Wild" + r, win, r, 76);
                ic.rectTransform.anchoredPosition = new Vector2(x, 112);
                var n = UIKit.Title("Count" + r, win, Profile.Wildcards(r).ToString("N0"), 30, Profile.RarityColor(r));
                n.rectTransform.Place(x, 52, 150, 36);
                var name = UIKit.Label("Name" + r, win, Profile.RarityName(r), 16, Theme.TextDim);
                name.rectTransform.Place(x, 24, 150, 24);
            }

            int every = Profile.TrackEvery;
            TrackRow(win, -40, "U", "Wildcard Track", "uncommon wildcard", every - Profile.TrackLeft(false), every);
            string next = Profile.NextTrackRare;
            TrackRow(win, -100, next, "Wildcard Track", (next == "M" ? "mythic" : "rare") + " wildcard (every fifth is mythic)", every - Profile.TrackLeft(true), every);
            TrackRow(win, -160, "M", "Vault", "1 mythic, 2 rare and 3 uncommon wildcards", Profile.Data.Vault, Profile.VaultSize, true);

            var how = UIKit.Label("How", win, "Every pack moves both tracks on. Cards in packs can also turn into wildcards, and copies past your fourth of a common or uncommon fill the Vault.",
                15, Theme.TextDim, TextAnchor.MiddleCenter, FontStyle.Italic);
            how.rectTransform.Place(0, -222, 720, 44);
        }

        void TrackRow(RectTransform win, float y, string r, string title, string what, int have, int of, bool percent = false)
        {
            var ic = WildcardArt.Icon("Icon", win, r, 34);
            ic.rectTransform.anchoredPosition = new Vector2(-350, y);
            var t = UIKit.Label("Title", win, title, 17, Theme.Brass, TextAnchor.MiddleLeft, FontStyle.Bold);
            t.rectTransform.Place(-252, y + 12, 156, 24);
            var w = UIKit.Label("What", win, "Next: " + what, 15, Theme.TextDim, TextAnchor.MiddleLeft);
            w.rectTransform.Place(32, y + 12, 404, 22);
            var bar = MetaUI.Progress(win, "Bar", have, of, Profile.RarityColor(r), false, 12);
            bar.Place(70, y - 12, 620, 12);
            var n = UIKit.Label("N", win, percent ? (100f * have / Mathf.Max(1, of)).ToString("0.0") + "%" : have + " of " + of + " packs", 15, Theme.Text, TextAnchor.MiddleRight, FontStyle.Bold);
            n.rectTransform.Place(320, y + 12, 140, 22);
        }

        // ================================================================== craft mode on the collection

        /// <summary>In craft mode the four diamonds over a card count the copies owned, and a card not owned is greyed.</summary>
        void MarkCraft(Cell cell)
        {
            var card = cell.Card;
            int? owned = card.Value<int?>("owned");
            if (!craftMode || owned == null) return;      // basic lands, or nothing is limited
            string r = Profile.CraftRarity(card.Value<string>("rarity"));
            int have = owned.Value;
            cell.Face.Dim(have == 0 || card.Value<string>("issue") != null);
            UIKit.Clear(cell.Studs);
            float step = 19, x0 = -(Profile.CraftLimit - 1) * step / 2;
            for (int i = 0; i < Profile.CraftLimit; i++)
            {
                var stud = WildcardArt.Diamond(i < have ? "Got" : "Stud", cell.Studs, i < have ? "owned" : "empty", i < have ? Making : (Color)new Color32(44, 49, 92, 255), 15);
                stud.rectTransform.anchoredPosition = new Vector2(x0 + i * step, 0);
            }
            int inDeck = InDeck(card);                     // the commander's seat counts too
            cell.CountText.text = have == 0 ? "Not collected  ·  click to craft" : "Owned " + Mathf.Min(have, 99) + (inDeck > 0 ? "  ·  " + inDeck + " in the deck" : "");
            cell.CountText.color = have == 0 ? Profile.RarityColor(r) : Theme.Text;
        }

        // ================================================================== the Redeem Wildcards window

        /// <summary>Redeem Wildcards over the darkened editor: the card in the middle (one more wildcard stacked
        /// behind it for each copy asked for), four diamonds over it (the copies you own, then the ones you are
        /// about to make, lit), minus / Craft / plus under it, your wildcards and the cost on the right, and any
        /// warning at the bottom: not enough wildcards, and apart from that whether the deck's format allows it.
        /// Nothing changes until Craft is pressed; closing it leaves the profile as it was.</summary>
        void CraftPopup(JObject card) { craftQty = 1; CraftPopup(card, true); }

        void CraftPopup(JObject card, bool animate)
        {
            if (card == null) return;
            HidePreview();
            ClosePopups();
            string name = card.Value<string>("name");
            string r = Profile.CraftRarity(card.Value<string>("rarity"));
            string rarity = r != null ? Profile.RarityName(r) : "Basic land";
            int owned = Profile.CopiesOf(name);
            int room = Profile.CraftRoom(name);
            craftQty = Mathf.Clamp(craftQty, 1, Mathf.Max(1, room));
            int making = room > 0 ? craftQty : 0;
            Color tint = r != null ? Profile.RarityColor(r) : Theme.TextDim;

            MenuKit.Veil(popups, ClosePopups, 0.95f);
            var win = UIKit.Rect("CraftWindow", popups).Place(0, 0, 1920, 1080);
            if (animate) MenuKit.FadeIn(win, 0.14f, 8f);
            var heading = UIKit.Title("Heading", win, "Redeem Wildcards", 54, Stone.GoldText);
            heading.rectTransform.Place(0, 440, 900, 70);
            var sub = UIKit.Label("Printing", win, name + "  ·  " + rarity + "  ·  " + (card.Value<string>("set") ?? ""), 18, Theme.TextDim, TextAnchor.MiddleCenter, FontStyle.Italic);
            sub.rectTransform.Place(0, 392, 900, 26);
            Stone.IconButton("Close", win, "close", 880, 440, 44, ClosePopups);

            // the light behind the card, the wildcards stacked behind it, then the card itself
            const float cw = 340, ch = 476, cy = 60;
            var light = UIKit.Panel("Light", win, new Color(Making.r, Making.g, Making.b, 0.5f), Skin.Sprite("glow"));
            light.raycastTarget = false;
            light.rectTransform.Place(0, cy, cw + 320, ch + 320);
            var rim = UIKit.Rect("Rim", win).Place(0, cy, cw, ch);
            var fire = MenuKit.Halo(rim, Making, 30f);      // the card burns at its edges while it waits to be made
            fire.gameObject.SetActive(true);
            for (int k = making; k >= 1; k--)
            {
                var back = UIKit.Rect("Stack" + k, win).Place(30 * k, cy, cw - 8, ch - 12);
                WildcardArt.Face(back, r ?? "C");
            }
            var face = new CardFace("Card", win, cw);
            face.Root.Place(0, cy, cw, ch);
            face.Show(card, true);
            face.Dim(owned == 0 && making == 0);
            craftFlash = UIKit.Panel("Flash", win, new Color(1, 1, 1, 0), Skin.Sprite("glow"));
            craftFlash.raycastTarget = false;
            craftFlash.rectTransform.Place(0, cy, cw + 160, ch + 160);

            // the four diamonds over the card: owned, then the copies being made (lit), then the rest
            float gy = cy + ch / 2 + 38, step = 46;
            for (int i = 0; i < Profile.CraftLimit; i++)
            {
                float dx = (i - (Profile.CraftLimit - 1) / 2f) * step;
                bool got = i < owned, lit = !got && i < owned + making;
                if (lit)
                {
                    var halo = UIKit.Panel("Halo" + i, win, new Color(Making.r, Making.g, Making.b, 0.9f), Skin.Sprite("glow"));
                    halo.raycastTarget = false;
                    halo.rectTransform.Place(dx, gy, 70, 70);
                }
                var gem = WildcardArt.Diamond("Diamond" + i, win, got ? "owned" : lit ? "making" : "empty", got ? tint : lit ? Making : (Color)new Color32(44, 49, 92, 255), 28);
                gem.rectTransform.anchoredPosition = new Vector2(dx, gy);
            }

            // minus, Craft, plus under the card
            string blocker = Profile.CraftBlocker(card, Mathf.Max(1, making));
            float by = cy - ch / 2 - 64;
            var craft = MenuKit.Btn("CraftIt", win, "Craft", () => CraftOne(card, craftQty), 28, null, true);
            craft.GetComponent<RectTransform>().Place(0, by, 250, 64);
            craft.interactable = blocker == null;
            if (blocker != null) craft.GetComponent<Image>().color = new Color(0.45f, 0.45f, 0.5f, 0.55f);
            var minus = Stone.IconButton("QtyDown", win, "minus", -168, by, 48, () => { craftQty--; CraftPopup(card, false); }, "One copy fewer");
            minus.interactable = room > 0 && craftQty > 1;
            var plus = Stone.IconButton("QtyUp", win, "plus", 168, by, 48, () => { craftQty++; CraftPopup(card, false); }, "One copy more");
            plus.interactable = room > 0 && craftQty < room;
            foreach (var b in new[] { minus, plus })
                if (!b.interactable) b.GetComponent<Image>().color = new Color(0.5f, 0.5f, 0.55f, 0.4f);

            // on the left: what you own of it
            var ownTitle = UIKit.Label("OwnedLabel", win, "IN YOUR COLLECTION", 15, Theme.TextDim, TextAnchor.MiddleCenter, FontStyle.Bold);
            ownTitle.rectTransform.Place(-600, cy + 40, 320, 24);
            var ownN = UIKit.Title("OwnedCount", win, owned + " / " + Profile.CraftLimit, 44, owned > 0 ? tint : Theme.Text);
            ownN.rectTransform.Place(-600, cy - 8, 320, 60);
            string ownText = owned == 0 ? "Not in your collection" : "You own " + owned + (owned == 1 ? " copy" : " copies");
            var own = UIKit.Label("Owned", win, ownText, 17, Theme.Text, TextAnchor.MiddleCenter);
            own.rectTransform.Place(-600, cy - 58, 320, 26);
            var most = UIKit.Label("Most", win, room > 0 ? "up to " + room + " more" : "", 15, Theme.TextDim, TextAnchor.MiddleCenter, FontStyle.Italic);
            most.rectTransform.Place(-600, cy - 86, 320, 24);

            // on the right: the wildcards you have, and under them what this costs
            int have = r != null ? Profile.Wildcards(r) : 0;
            bool shortOf = r != null && have < making;
            if (r != null)
            {
                var ic = WildcardArt.Icon("Wild", win, r, 84);
                ic.rectTransform.anchoredPosition = new Vector2(600, cy + 120);
                var avn = UIKit.Title("Available", win, "x" + have.ToString("N0"), 46, Color.white);
                avn.rectTransform.Place(600, cy + 44, 320, 60);
                var av = UIKit.Label("AvailableLabel", win, rarity + " wildcards available", 16, tint, TextAnchor.MiddleCenter, FontStyle.Bold);
                av.rectTransform.Place(600, cy + 6, 360, 24);
                var tn = UIKit.Title("Total", win, "x" + making, 46, shortOf ? Theme.Danger : Color.white);
                tn.rectTransform.Place(600, cy - 100, 320, 60);
                var each = UIKit.Label("Each", win, "Crafting will use " + making + " " + rarity + " wildcard" + (making == 1 ? "." : "s."), 17, Theme.Text, TextAnchor.MiddleCenter);
                each.rectTransform.Place(600, cy - 140, 420, 26);
            }
            else
            {
                var ct = UIKit.Label("Total", win, "Free: no wildcard needed", 20, Theme.TextDim);
                ct.rectTransform.Place(600, cy, 400, 30);
            }

            // the warnings, at the bottom: the format first, then why Craft is off
            float wy = by - 74;
            string issue = card.Value<string>("issue");
            if (issue != null)
            {
                var legal = UIKit.Label("Legality", win, "Important note: " + issue.TrimEnd('.') + ".", 17, Theme.Ember, TextAnchor.MiddleCenter);
                legal.rectTransform.Place(0, wy, 1000, 26);
                wy -= 28;
            }
            if (blocker != null)
            {
                var why = UIKit.Label("Why", win, blocker, 17, room <= 0 ? Theme.TextDim : Theme.Ember, TextAnchor.MiddleCenter, FontStyle.Bold);
                why.rectTransform.Place(0, wy, 1000, 26);
                wy -= 28;
            }
            int inDeck = InDeck(card);
            var foot = UIKit.Label("Foot", win, (inDeck > 0 ? inDeck + " in this deck.  " : "") + "Crafted cards stay in your collection for every deck.", 14, Theme.TextDim, TextAnchor.MiddleCenter, FontStyle.Italic);
            foot.rectTransform.Place(0, -500, 1000, 22);
        }

        void CraftOne(JObject card, int n)
        {
            if (!Profile.Craft(card, n))
            {
                Notice(Profile.CraftBlocker(card, n) ?? "That card can't be crafted.", Theme.Ember);
                return;
            }
            string r = Profile.CraftRarity(card.Value<string>("rarity"));
            // the engine answers with the new collection; until then the window shows the new count itself
            int owns = (card.Value<int?>("owned") ?? 0) + n;
            card["owned"] = owns;
            if (card["limit"] != null) card["max"] = Mathf.Min(card.Value<int>("limit"), owns);
            foreach (var c in cells) if (c.Card == card && c.Root != null) Mark(c);     // its diamonds and count at once
            RefreshWallet();
            craftQty = 1;
            CraftPopup(card, false);
            StartFlash(r);
            Notice("Crafted " + (n > 1 ? n + " copies of " : "") + card.Value<string>("name") + ".", Profile.RarityColor(r));
        }

        void StartFlash(string r)
        {
            if (craftFlash == null) return;
            var c = Profile.RarityColor(r);
            craftFlash.color = new Color(c.r, c.g, c.b, 1f);
            craftFlashAt = Time.unscaledTime;
        }

        /// <summary>The light that blooms over a card as it is crafted, then fades (from the editor's heartbeat).</summary>
        void TickCraft()
        {
            if (craftFlashAt < 0) return;
            float t = (Time.unscaledTime - craftFlashAt) / 0.9f;
            if (craftFlash == null || t >= 1f)
            {
                craftFlashAt = -1f;
                if (craftFlash != null) craftFlash.color = new Color(craftFlash.color.r, craftFlash.color.g, craftFlash.color.b, 0);
                return;
            }
            var col = craftFlash.color;
            craftFlash.color = new Color(col.r, col.g, col.b, (1f - t) * (1f - t));
            craftFlash.rectTransform.localScale = Vector3.one * (0.85f + 0.35f * t);
        }

        // ================================================================== crafting what a deck is missing

        /// <summary>Every card name the deck holds, once, with its copies across the commander's seat, the deck and
        /// the sideboard together (a card split between the deck and the sideboard is one demand).</summary>
        List<KeyValuePair<JObject, int>> Demand()
        {
            var need = new Dictionary<string, int>();
            var any = new Dictionary<string, JObject>();
            var order = new List<string>();
            foreach (var sec in new[] { "commander", "main", "sideboard" })
                foreach (var e in Section(sec))
                {
                    string name = e.Value<string>("name");
                    if (string.IsNullOrEmpty(name)) continue;
                    if (!any.ContainsKey(name)) { any[name] = e; order.Add(name); }
                    need[name] = (need.TryGetValue(name, out var n) ? n : 0) + (e.Value<int?>("count") ?? 1);
                }
            return order.Select(n => new KeyValuePair<JObject, int>(any[n], need[n])).ToList();
        }

        /// <summary>What crafting this deck's missing cards would cost now (counted again each time it is asked).</summary>
        CraftQuote QuoteMissing() { return Profile.QuoteCrafts(deck == null ? new List<KeyValuePair<JObject, int>>() : Demand()); }

        int MissingCount() { return deck == null ? 0 : QuoteMissing().Total; }

        /// <summary>The Craft button by the deck's status line, when it holds cards you don't have.</summary>
        void CraftMissingButton(float x, float y, int missing)
        {
            var b = Stone.TextButton("CraftMissing", panel, "Craft " + missing, x, y, 100, 30, CraftMissingPopup, "hammer", 15);
            b.GetComponent<Image>().color = new Color32(150, 84, 14, 255);
            foreach (var g in b.GetComponentsInChildren<Graphic>())
                if (g.gameObject != b.gameObject) g.color = Color.white;
            Tips.Attach(b, "Craft the cards this deck holds that you don't have");
        }

        /// <summary>Review before spending: every card to craft (the whole list scrolls, nothing is hidden behind
        /// "and N more"), the copies crafting can't make, the cost against your wildcards, then Craft all or
        /// Cancel. Craft all spends this one quote once; if the collection changed meanwhile it asks again.</summary>
        void CraftMissingPopup()
        {
            var quote = QuoteMissing();
            var lines = quote.Lines.OrderByDescending(l => "CURM".IndexOf(l.Rarity)).ThenBy(l => l.Name).ToList();
            if (lines.Count == 0 && quote.Uncraftable.Count == 0) { Notice("You have every card in this deck.", Theme.Aether); return; }
            const int shownRows = 10;
            int rowCount = lines.Count + quote.Uncraftable.Count;
            int rows = Mathf.Min(shownRows, rowCount);
            float w = 760, h = 330 + rows * 34;
            var win = Popup("CraftMissing", 0, 0, w, h);
            Lintel(win, "Craft the missing cards", w, h, true);
            float top = h / 2 - 104;

            // the list: all of it, scrolling past ten rows
            ScrollRect scroll;
            var list = Scroller("Quote", win, 0, top + 17 - rows * 17, w - 60, rows * 34, out scroll);
            float lx = -(w - 60) / 2;
            for (int i = 0; i < lines.Count; i++)
            {
                var l = lines[i];
                float y = 17 + i * 34;
                var ic = WildcardArt.Icon("Wild" + i, list, l.Rarity, 24);
                ic.rectTransform.anchorMin = ic.rectTransform.anchorMax = new Vector2(0.5f, 1);
                ic.rectTransform.anchoredPosition = new Vector2(lx + 26, -y);
                var t = UIKit.Label("Row" + i, list, l.Count + "x  " + l.Name, 18, Theme.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
                t.rectTransform.PlaceTop(-10, y - 14, w - 220, 28);
                var rn = UIKit.Label("Rarity" + i, list, Profile.RarityName(l.Rarity), 16, Profile.RarityColor(l.Rarity), TextAnchor.MiddleRight);
                rn.rectTransform.PlaceTop((w - 60) / 2 - 80, y - 14, 140, 28);
            }
            for (int j = 0; j < quote.Uncraftable.Count; j++)
            {
                var u = quote.Uncraftable[j];
                float y = 17 + (lines.Count + j) * 34;
                var t = UIKit.Label("Uncraftable" + j, list, u.Value + "x  " + u.Key + "  ·  can't be crafted", 16, Theme.TextDim, TextAnchor.MiddleLeft, FontStyle.Italic);
                t.rectTransform.PlaceTop(-10, y - 14, w - 120, 28);
            }
            list.sizeDelta = new Vector2(0, rowCount * 34 + 4);
            if (rowCount > shownRows)
            {
                var more = UIKit.Label("Scroll", win, "Scroll for all " + rowCount + " cards", 13, Theme.TextDim, TextAnchor.MiddleRight, FontStyle.Italic);
                more.rectTransform.Place(w / 2 - 150, top + 30, 240, 18);
            }
            float y2 = top - rows * 34 - 4;

            // what it costs, by rarity, against what you have
            var need = quote.Cost();
            var shortBy = new List<string>();
            float cx = -w / 2 + 60;
            y2 -= 34;
            foreach (var r in Profile.WildcardRarities)
            {
                if (!need.ContainsKey(r)) continue;
                int have = Profile.Wildcards(r);
                var ic = WildcardArt.Icon("Need" + r, win, r, 34);
                ic.rectTransform.anchoredPosition = new Vector2(cx, y2);
                var t = UIKit.Label("NeedText" + r, win, need[r] + "<size=14><color=#A0A2C0>  needed, you have " + have + "</color></size>", 22, have >= need[r] ? Profile.RarityColor(r) : Theme.Danger, TextAnchor.MiddleLeft, FontStyle.Bold);
                t.supportRichText = true;
                t.rectTransform.Place(cx + 96, y2, 156, 30);
                if (have < need[r]) shortBy.Add((need[r] - have) + " more " + Profile.RarityName(r).ToLowerInvariant());
                cx += 170;
            }
            bool enough = shortBy.Count == 0 && quote.Total > 0;
            string noteText = quote.Total == 0 ? "None of these can be crafted: open packs to find them."
                : shortBy.Count == 0 ? "Each card costs one wildcard of its rarity." + (quote.UncraftableTotal > 0 ? " The greyed ones can't be crafted." : "")
                : "You need " + string.Join(", ", shortBy) + " wildcard" + (shortBy.Count == 1 && shortBy[0].StartsWith("1 ") ? "" : "s") + ".";
            var note = UIKit.Label("Note", win, noteText, 16, enough ? Theme.TextDim : Theme.Ember, TextAnchor.MiddleCenter, FontStyle.Italic);
            note.rectTransform.Place(0, -h / 2 + 110, w - 80, 26);

            Button all = null;
            all = MenuKit.Btn("CraftAll", win, "CRAFT ALL " + quote.Total, () =>
            {
                if (all != null) all.interactable = false;          // one press, one craft
                string why;
                int made = Profile.CraftAll(quote, out why);
                ClosePopups();
                RefreshWallet();
                if (made > 0) Notice("Crafted " + made + (made == 1 ? " card." : " cards."), Theme.Aether);
                else if (why != null && why.Contains("Review")) { Notice(why, Theme.Ember); CraftMissingPopup(); }
                else Notice(why ?? "Nothing was crafted.", Theme.Ember);
            }, 22, null, true);
            all.GetComponent<RectTransform>().Place(-140, -h / 2 + 56, 260, 58);
            all.interactable = enough;
            if (!enough) all.GetComponent<Image>().color = new Color(0.5f, 0.5f, 0.55f, 0.5f);
            var cancel = MenuKit.Btn("Cancel", win, "Cancel", ClosePopups, 20);
            cancel.GetComponent<RectTransform>().Place(140, -h / 2 + 56, 260, 58);
        }

        /// <summary>The deck list's menu offers to craft a card the collection doesn't have enough of.</summary>
        void CraftMenuItem(List<KeyValuePair<string, Action>> items, JObject e)
        {
            string name = e.Value<string>("name");
            string r = Profile.CraftRarity(e.Value<string>("rarity"));
            if (r == null || Profile.IsBasicLand(name) || e.Value<bool?>("basic") == true) return;
            int inDeck = Section("main").Concat(Section("sideboard")).Concat(Section("commander"))
                .Where(o => o.Value<string>("name") == name).Sum(o => o.Value<int?>("count") ?? 1);
            if (Profile.CopiesOf(name) >= Mathf.Min(inDeck, Profile.CraftLimit)) return;
            // through the Redeem Wildcards window, which shows the cost and lets the player cancel before spending
            items.Add(Item("Craft a copy...  (" + Profile.RarityName(r).ToLowerInvariant() + " wildcard)", () => CraftPopup(e)));
        }
    }
}
