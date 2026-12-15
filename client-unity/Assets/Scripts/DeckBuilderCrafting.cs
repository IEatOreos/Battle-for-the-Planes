// Battle for the Planes - crafting in the deck editor, as in the big online client. Under the cards sit the
// Craft button and your wildcards (common, uncommon, rare, mythic). Craft mode shows every card the deck can
// use, collected or not: cards you don't have are greyed, the gems under each card count the copies you own
// (up to four), and a click opens the craft window, where one wildcard of the card's rarity makes one copy.
// A deck holding cards you don't have shows a Craft button by its status line that makes all of them at once.
// The wallet's own window shows the Wildcard Track and the Vault. The rules are in Meta/ProfileCrafting.cs.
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
        const float StripY = 414;
        bool craftMode;
        Button craftBtn;
        RectTransform wallet;
        Image craftFlash;
        float craftFlashAt = -1f;
        int craftQty = 1;

        // ================================================================== the Craft toggle and the wallet

        void BuildWallet()
        {
            // the toggle: a hammer, the word, and a small switch that slides on
            var plate = Stone.Plate("Craft", root, Stone.Socket);
            plate.rectTransform.Place(380, StripY, 156, 36);
            craftBtn = plate.gameObject.AddComponent<Button>();
            craftBtn.transition = Selectable.Transition.None;
            craftBtn.onClick.AddListener(ToggleCraft);
            var ham = UIKit.Icon("Hammer", plate.transform, "hammer", Theme.Brass, 20);
            ham.rectTransform.anchoredPosition = new Vector2(-56, 0);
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
                plate.color = craftMode ? MenuKit.Teal : Stone.Socket;
                var word = plate.transform.Find("Label").GetComponent<Text>();
                word.color = craftMode ? Color.white : Theme.Brass;
                plate.transform.Find("Hammer").GetComponent<Image>().color = craftMode ? Color.white : Theme.Brass;
                var track = plate.transform.Find("Switch").GetComponent<Image>();
                track.color = craftMode ? (Color)MenuKit.TealBright : new Color32(30, 34, 66, 255);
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

        /// <summary>In craft mode the gems under a card count the copies owned, and a card not owned is greyed.</summary>
        void MarkCraft(Cell cell)
        {
            var card = cell.Card;
            int? owned = card.Value<int?>("owned");
            if (!craftMode || owned == null) return;      // basic lands, or nothing is limited
            string r = Profile.CraftRarity(card.Value<string>("rarity"));
            int have = owned.Value;
            cell.Face.Dim(have == 0 || card.Value<string>("issue") != null);
            UIKit.Clear(cell.Studs);
            float step = 19, x0 = -(Profile.CraftLimit - 1) * step / 2 + 10;
            if (r != null)
            {
                var wild = WildcardArt.Icon("Wild", cell.Studs, r, 18);
                wild.rectTransform.anchoredPosition = new Vector2(x0 - 24, 0);
            }
            for (int i = 0; i < Profile.CraftLimit; i++)
            {
                var stud = UIKit.Panel("Stud", cell.Studs, i < have ? Profile.RarityColor(r) : (Color)new Color32(44, 49, 92, 255), MenuKit.Gem);
                stud.raycastTarget = false;
                stud.rectTransform.Place(x0 + i * step, 0, 15, 15);
            }
            int inDeck = (card.Value<int?>("inMain") ?? 0) + (card.Value<int?>("inSide") ?? 0);
            cell.CountText.text = have == 0 ? "Not collected  ·  click to craft" : "Owned " + Mathf.Min(have, 99) + (inDeck > 0 ? "  ·  " + inDeck + " in the deck" : "");
            cell.CountText.color = have == 0 ? Profile.RarityColor(r) : Theme.Text;
        }

        // ================================================================== the Redeem Wildcards window

        /// <summary>The card large on a darkened screen, the four diamonds of the copies you own (and the ones
        /// you are about to make, lit), how many to make, the wildcards you have and the total cost.</summary>
        void CraftPopup(JObject card) { craftQty = 1; CraftPopup(card, true); }

        void CraftPopup(JObject card, bool animate)
        {
            if (card == null) return;
            HidePreview();
            string name = card.Value<string>("name");
            string r = Profile.CraftRarity(card.Value<string>("rarity"));
            int owned = Profile.CopiesOf(name);
            int room = Profile.CraftRoom(name);
            craftQty = Mathf.Clamp(craftQty, 1, Mathf.Max(1, room));
            Color tint = r != null ? Profile.RarityColor(r) : Theme.TextDim;
            const float w = 980, h = 660;
            var win = Popup("CraftWindow", 0, 0, w, h, 0.88f, animate);
            Lintel(win, "Redeem Wildcards", w, h, true);

            // the card, large, with its rarity's light behind it
            var light = UIKit.Panel("Light", win, new Color(tint.r, tint.g, tint.b, 0.24f), Skin.Sprite("glow"));
            light.raycastTarget = false;
            light.rectTransform.Place(-262, -46, 520, 640);
            var face = new CardFace("Card", win, 300);
            face.Root.Place(-262, -46, 300, 420);
            face.Show(card, true);
            face.Dim(owned == 0);
            craftFlash = UIKit.Panel("Flash", win, new Color(1, 1, 1, 0), Skin.Sprite("glow"));
            craftFlash.raycastTarget = false;
            craftFlash.rectTransform.Place(-262, -46, 460, 580);

            // what it is
            float x = 186, tw = 500, left = x - tw / 2;
            var title = UIKit.Title("Name", win, name, 30, Stone.GoldText, TextAnchor.MiddleLeft);
            title.rectTransform.Place(x, 176, tw, 40);
            title.resizeTextForBestFit = true;
            title.resizeTextMinSize = 16;
            title.resizeTextMaxSize = 30;
            var sub = UIKit.Label("Printing", win, (r != null ? Profile.RarityName(r) : "Basic land") + "  ·  " + (card.Value<string>("set") ?? ""), 17, tint, TextAnchor.MiddleLeft, FontStyle.Bold);
            sub.rectTransform.Place(x, 140, tw, 24);
            var type = UIKit.Label("Type", win, card.Value<string>("typeLine") ?? "", 16, Theme.TextDim, TextAnchor.MiddleLeft, FontStyle.Italic);
            type.rectTransform.Place(x, 114, tw, 24);

            // the four diamonds: owned in the rarity's color, the copies being made lit up, the rest dark
            int making = room > 0 ? craftQty : 0;
            for (int i = 0; i < Profile.CraftLimit; i++)
            {
                float dx = left + 24 + i * 52;
                bool got = i < owned, lit = !got && i < owned + making;
                if (lit)
                {
                    var halo = UIKit.Panel("Halo" + i, win, new Color(tint.r, tint.g, tint.b, 0.85f), Skin.Sprite("glow"));
                    halo.raycastTarget = false;
                    halo.rectTransform.Place(dx, 64, 78, 78);
                }
                var gem = UIKit.Panel("Diamond" + i, win, got ? tint : lit ? Color.Lerp(tint, Color.white, 0.55f) : (Color)new Color32(44, 49, 92, 255), MenuKit.Gem);
                gem.raycastTarget = false;
                gem.rectTransform.Place(dx, 64, 36, 36);
            }
            string ownText = owned == 0 ? "Not in your collection" : "You own " + owned + (owned == 1 ? " copy" : " copies");
            if (making > 0) ownText += "  ·  +" + making + " to craft";
            var ownLabel = UIKit.Label("Owned", win, ownText, 18, Theme.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            ownLabel.rectTransform.Place(left + 210 + (tw - 210) / 2, 64, tw - 210, 28);
            ownLabel.resizeTextForBestFit = true;
            ownLabel.resizeTextMinSize = 12;
            ownLabel.resizeTextMaxSize = 18;

            // how many
            var ql = UIKit.Label("QuantityLabel", win, "QUANTITY", 15, Theme.Brass, TextAnchor.MiddleLeft, FontStyle.Bold);
            ql.rectTransform.Place(left + 60, 2, 120, 24);
            var minus = Stone.IconButton("QtyDown", win, "minus", left + 168, 2, 40, () => { craftQty--; CraftPopup(card, false); });
            minus.interactable = room > 0 && craftQty > 1;
            var qty = UIKit.Title("Quantity", win, (room > 0 ? craftQty : 0).ToString(), 28, Color.white);
            qty.rectTransform.Place(left + 222, 2, 56, 40);
            var plus = Stone.IconButton("QtyUp", win, "plus", left + 276, 2, 40, () => { craftQty++; CraftPopup(card, false); });
            plus.interactable = room > 0 && craftQty < room;
            foreach (var b in new[] { minus, plus })
                if (!b.interactable) b.GetComponent<Image>().color = new Color(0.5f, 0.5f, 0.55f, 0.4f);
            var most = UIKit.Label("Most", win, room > 0 ? "up to " + room : "", 14, Theme.TextDim, TextAnchor.MiddleLeft, FontStyle.Italic);
            most.rectTransform.Place(left + 360, 2, 100, 24);

            // the wildcards you have and what this costs
            string blocker = Profile.CraftBlocker(card, Mathf.Max(1, making));
            int have = r != null ? Profile.Wildcards(r) : 0;
            bool shortOf = r != null && have < making;
            var cost = Stone.Inset("Cost", win, x, -70, tw, 84);
            if (r != null)
            {
                var ic = WildcardArt.Icon("Wild", cost.transform, r, 46);
                ic.rectTransform.anchoredPosition = new Vector2(-tw / 2 + 38, 0);
                var av = UIKit.Label("AvailableLabel", cost.transform, "AVAILABLE", 13, Theme.TextDim, TextAnchor.MiddleLeft, FontStyle.Bold);
                av.rectTransform.Place(-tw / 2 + 74 + 70, 16, 140, 20);
                var avn = UIKit.Label("Available", cost.transform, have.ToString("N0") + "  " + Profile.RarityName(r).ToLowerInvariant(), 20, tint, TextAnchor.MiddleLeft, FontStyle.Bold);
                avn.rectTransform.Place(-tw / 2 + 74 + 70, -10, 140, 28);
                var rule = UIKit.Panel("Rule", cost.transform, new Color(1, 1, 1, 0.12f));
                rule.raycastTarget = false;
                rule.rectTransform.Place(40, 0, 2, 56);
                var tc = UIKit.Label("TotalLabel", cost.transform, "TOTAL COST", 13, Theme.TextDim, TextAnchor.MiddleLeft, FontStyle.Bold);
                tc.rectTransform.Place(130, 16, 160, 20);
                var tn = UIKit.Label("Total", cost.transform, making + (making == 1 ? " wildcard" : " wildcards"), 20, shortOf ? Theme.Danger : Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
                tn.rectTransform.Place(130, -10, 160, 28);
                var ic2 = WildcardArt.Icon("TotalWild", cost.transform, r, 30);
                ic2.rectTransform.anchoredPosition = new Vector2(tw / 2 - 30, 0);
            }
            else
            {
                var ct = UIKit.Label("Text", cost.transform, "Free: no wildcard needed", 19, Theme.TextDim);
                ct.rectTransform.Fill(6);
            }
            var each = UIKit.Label("Each", win, r != null ? "Each copy costs one " + Profile.RarityName(r).ToLowerInvariant() + " wildcard." : "", 14, Theme.TextDim, TextAnchor.MiddleLeft, FontStyle.Italic);
            each.rectTransform.Place(x, -124, tw, 22);

            if (blocker != null)
            {
                var why = UIKit.Label("Why", win, blocker, 16, room <= 0 ? Theme.TextDim : Theme.Ember, TextAnchor.MiddleLeft, FontStyle.Bold);
                why.rectTransform.Place(x, -152, tw, 30);
                if (room > 0)
                {
                    var warn = UIKit.Icon("Warn", win, "warn", Theme.Ember, 18);
                    warn.rectTransform.anchoredPosition = new Vector2(left - 16, -152);
                }
            }

            var craft = MenuKit.Btn("CraftIt", win, making > 1 ? "CRAFT " + making : "CRAFT", () => CraftOne(card, craftQty), 24, null, true);
            craft.GetComponent<RectTransform>().Place(x - tw / 4 - 4, -212, tw / 2 - 8, 62);
            var hammer = UIKit.Icon("Hammer", craft.transform, "hammer", Color.white, 26);
            hammer.rectTransform.anchoredPosition = new Vector2(-78, 0);
            craft.interactable = blocker == null;
            if (blocker != null) craft.GetComponent<Image>().color = new Color(0.5f, 0.5f, 0.55f, 0.5f);

            // adding it to the deck from here, once you have it
            int inDeck = (card.Value<int?>("inMain") ?? 0) + (card.Value<int?>("inSide") ?? 0);
            int max = card.Value<int?>("max") ?? 4;
            var add = MenuKit.Btn("AddIt", win, "Add to deck", () => { ClosePopups(); Add(card); }, 20);
            add.GetComponent<RectTransform>().Place(x + tw / 4 + 4, -212, tw / 2 - 8, 62);
            add.interactable = owned > inDeck && inDeck < max && card.Value<string>("issue") == null;
            if (!add.interactable) add.GetComponent<Image>().color = new Color(0.5f, 0.5f, 0.55f, 0.4f);

            var foot = UIKit.Label("Foot", win, (inDeck > 0 ? inDeck + " in this deck.  " : "") + "Crafted cards stay in your collection for every deck.", 15, Theme.TextDim, TextAnchor.MiddleLeft, FontStyle.Italic);
            foot.rectTransform.Place(x, -270, tw, 24);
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

        /// <summary>The deck's cards the collection lacks, with how many copies of each (at most up to four
        /// owned, as far as crafting goes). Basic lands are never missing.</summary>
        List<KeyValuePair<JObject, int>> MissingCards()
        {
            var need = new Dictionary<string, int>();
            var any = new Dictionary<string, JObject>();
            foreach (var sec in new[] { "commander", "main", "sideboard" })
                foreach (var e in Section(sec))
                {
                    string name = e.Value<string>("name");
                    if (e.Value<bool?>("basic") == true || Profile.IsBasicLand(name)) continue;
                    need[name] = (need.TryGetValue(name, out var n) ? n : 0) + (e.Value<int?>("count") ?? 1);
                    if (!any.ContainsKey(name)) any[name] = e;
                }
            var list = new List<KeyValuePair<JObject, int>>();
            foreach (var kv in need)
            {
                int have = Profile.CopiesOf(kv.Key);
                int miss = Mathf.Min(kv.Value, Profile.CraftLimit) - have;
                if (miss > 0 && Profile.CraftRarity(any[kv.Key].Value<string>("rarity")) != null) list.Add(new KeyValuePair<JObject, int>(any[kv.Key], miss));
            }
            return list;
        }

        int MissingCount() { return deck == null ? 0 : MissingCards().Sum(kv => kv.Value); }

        /// <summary>The Craft button by the deck's status line, when it holds cards you don't have.</summary>
        void CraftMissingButton(float x, float y, int missing)
        {
            var b = Stone.TextButton("CraftMissing", panel, "Craft " + missing, x, y, 100, 30, CraftMissingPopup, "hammer", 15);
            b.GetComponent<Image>().color = new Color32(150, 84, 14, 255);
            foreach (var g in b.GetComponentsInChildren<Graphic>())
                if (g.gameObject != b.gameObject) g.color = Color.white;
            Tips.Attach(b, "Craft the cards this deck holds that you don't have");
        }

        void CraftMissingPopup()
        {
            var list = MissingCards().OrderByDescending(kv => "CURM".IndexOf(Profile.CraftRarity(kv.Key.Value<string>("rarity")) ?? "C"))
                .ThenBy(kv => kv.Key.Value<string>("name")).ToList();
            if (list.Count == 0) { Notice("You have every card in this deck.", Theme.Aether); return; }
            const int shownRows = 10;
            int rows = Mathf.Min(shownRows, list.Count);
            float w = 760, h = 330 + rows * 34 + (list.Count > shownRows ? 28 : 0);
            var win = Popup("CraftMissing", 0, 0, w, h);
            Lintel(win, "Craft the missing cards", w, h, true);
            float top = h / 2 - 104;
            for (int i = 0; i < rows; i++)
            {
                var e = list[i].Key;
                string r = Profile.CraftRarity(e.Value<string>("rarity"));
                float y = top - i * 34;
                var ic = WildcardArt.Icon("Wild" + i, win, r, 24);
                ic.rectTransform.anchoredPosition = new Vector2(-w / 2 + 56, y);
                var t = UIKit.Label("Row" + i, win, list[i].Value + "x  " + e.Value<string>("name"), 18, Theme.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
                t.rectTransform.Place(-40, y, w - 220, 28);
                var rn = UIKit.Label("Rarity" + i, win, Profile.RarityName(r), 16, Profile.RarityColor(r), TextAnchor.MiddleRight);
                rn.rectTransform.Place(w / 2 - 110, y, 140, 28);
            }
            float y2 = top - rows * 34 - 4;
            if (list.Count > shownRows)
            {
                var more = UIKit.Label("More", win, "and " + (list.Count - shownRows) + " more", 15, Theme.TextDim, TextAnchor.MiddleLeft, FontStyle.Italic);
                more.rectTransform.Place(-40, y2, w - 220, 24);
                y2 -= 28;
            }

            // what it costs, by rarity, against what you have
            var need = new Dictionary<string, int>();
            foreach (var kv in list)
            {
                string r = Profile.CraftRarity(kv.Key.Value<string>("rarity"));
                need[r] = (need.TryGetValue(r, out var n) ? n : 0) + kv.Value;
            }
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
            bool enough = shortBy.Count == 0;
            var note = UIKit.Label("Note", win, enough ? "Each card costs one wildcard of its rarity." : "You need " + string.Join(", ", shortBy) + " wildcard" + (shortBy.Count == 1 && shortBy[0].StartsWith("1 ") ? "" : "s") + ".",
                16, enough ? Theme.TextDim : Theme.Ember, TextAnchor.MiddleCenter, FontStyle.Italic);
            note.rectTransform.Place(0, -h / 2 + 110, w - 80, 26);

            int total = list.Sum(kv => kv.Value);
            var all = MenuKit.Btn("CraftAll", win, "CRAFT ALL " + total, () =>
            {
                int made = Profile.CraftAll(list);
                ClosePopups();
                RefreshWallet();
                Notice(made > 0 ? "Crafted " + made + (made == 1 ? " card." : " cards.") : "Not enough wildcards.", made > 0 ? Theme.Aether : Theme.Ember);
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
            items.Add(Item("Craft a copy  (" + Profile.RarityName(r).ToLowerInvariant() + " wildcard)", () =>
            {
                if (Profile.Craft(e))
                {
                    RefreshWallet();
                    Notice("Crafted " + name + ".", Profile.RarityColor(r));
                }
                else Notice(Profile.CraftBlocker(e) ?? "That card can't be crafted.", Theme.Ember);
            }));
        }
    }
}
