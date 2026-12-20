// Battle for the Planes - starter decks. The ready-made decks belong to the AI opponents; the player builds
// from the cards they earn. The first time the Decks page opens, it shows a choice of the five Starter
// Commander Decks (catalog "starters.commander"). The one picked is saved as the player's own deck, with the
// 60-card Standard starter ("starters.standard"), and every card of both goes into the collection.
// Art: the commander's card art; the tiles are art slot "starter/<id>" when final art exists.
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
        readonly Queue<string> pendingStarters = new Queue<string>();   // starter id, or "standard", per deck asked for
        string pendingContentsDeck;

        /// <summary>The player hasn't picked a Commander starter yet (and isn't waiting for one).</summary>
        bool NeedsStarter { get { return string.IsNullOrEmpty(Profile.Data.StarterDeck) && pendingStarters.Count == 0; } }

        static JObject StarterStandard { get { return Catalog.Data.SelectToken("starters.standard") as JObject; } }

        void BuildStarterPicker()
        {
            var starters = Catalog.List("starters.commander").ToList();
            MenuKit.Heading(content, Catalog.Data.SelectToken("starters.title")?.ToString() ?? "Choose your starter deck", -790, 468, 1200, 44);
            var intro = UIKit.Label("Intro", content, Catalog.Data.SelectToken("starters.text")?.ToString() ?? "", 21, Theme.TextDim, TextAnchor.MiddleLeft);
            intro.rectTransform.Place(-40, 404, 1580, 56);

            for (int i = 0; i < starters.Count && i < 5; i++)
                StarterTile(starters[i], -650 + i * 325, 20, i);

            var std = StarterStandard;
            if (std != null && !Profile.Data.StandardStarter)
            {
                var band = MenuKit.RoundPanel("StandardStarter", content, new Color32(14, 17, 38, 225));
                band.rectTransform.Place(0, -392, 1600, 110);
                var art = new ArtSlot("Art", band.transform, "starter/standard", ArtSlots.TintFor("standard", 0.4f, 0.4f), "");
                art.Root.Place(-700, 0, 160, 90);
                var mask = UIKit.Rect("Mask", art.ArtLayer).Fill();
                mask.gameObject.AddComponent<RectMask2D>();
                var pic = MenuKit.Art("Card", mask);
                pic.rectTransform.Fill();
                MenuKit.LoadArt(pic, std.Value<string>("artCard"), std.Value<string>("artSet"), "art_crop", 1f, 0.6f);
                var t = UIKit.Label("Text", band.transform, "<b>Also yours: " + std.Value<string>("name") + "</b>,  a 60-card " + std.Value<string>("format") +
                    " deck\n<size=17><color=#A0A2C0>" + std.Value<string>("blurb") + "</color></size>", 21, Theme.Text, TextAnchor.MiddleLeft);
                t.supportRichText = true;
                t.rectTransform.Place(-120, 0, 980, 90);
                var gems = MenuKit.Gems(band.transform, std.Value<string>("colors"), 430, 0, 26);
                var see = MenuKit.Btn("SeeStandard", band.transform, "See the cards", () => OpenStarterContents(std, true), 19);
                see.GetComponent<RectTransform>().Place(640, 0, 220, 50);
            }
        }

        void StarterTile(JObject s, float x, float y, int index)
        {
            string id = s.Value<string>("id");
            var tile = MenuKit.RoundPanel("Starter" + id, content, MenuKit.Card);
            tile.rectTransform.Place(x, y, 300, 640);

            DeckBoxView.Attach(tile, tile.transform, 0, 169, 286, s.Value<string>("commander"), s.Value<string>("set"));

            var name = UIKit.Title("Name", tile.transform, s.Value<string>("name"), 26, Theme.Brass);
            name.rectTransform.Place(0, -4, 284, 40);
            name.resizeTextForBestFit = true;      // "Draconic Destruction" is long
            name.resizeTextMinSize = 16;
            name.resizeTextMaxSize = 26;
            var cmd = UIKit.Label("Commander", tile.transform, s.Value<string>("commander"), 17, Theme.Text);
            cmd.rectTransform.Place(0, -38, 284, 24);
            var gems = MenuKit.Gems(tile.transform, s.Value<string>("colors"), 0, -70, 26);
            var blurb = UIKit.Label("Blurb", tile.transform, s.Value<string>("blurb"), 17, Theme.TextDim, TextAnchor.UpperCenter);
            blurb.rectTransform.Place(0, -138, 264, 100);

            var see = MenuKit.Btn("See" + id, tile.transform, "See the cards", () => OpenStarterContents(s, false), 18);
            see.GetComponent<RectTransform>().Place(0, -222, 240, 46);
            var choose = MenuKit.Btn("Choose" + id, tile.transform, "Choose", () => ConfirmStarter(s), 22, null, true);
            choose.GetComponent<RectTransform>().Place(0, -280, 240, 56);
            var pop = tile.gameObject.AddComponent<HoverPop>();
            pop.Scale = 1.02f;
            LidSound(tile, index, "starter:" + id);
        }

        void ConfirmStarter(JObject s)
        {
            if (pendingStarters.Count > 0) return;
            StarterChosenSound();
            layers.Clear();     // the question shows over the picker
            var std = StarterStandard;
            Dialog("Start with " + s.Value<string>("name") + "?\n<size=18><color=#A0A2C0>Its 100 cards" +
                   (std != null && !Profile.Data.StandardStarter ? " and " + std.Value<string>("name") + ", a 60-card deck," : "") +
                   " become yours. You can't change this choice later.</color></size>", "Choose", () => TakeStarter(s), false);
        }

        /// <summary>Saves the starter (and the Standard starter, once) as the player's own decks. Their cards are
        /// added to the collection when the engine confirms each save (StarterSaved).</summary>
        void TakeStarter(JObject s)
        {
            if (pendingStarters.Count > 0) return;
            layers.Clear();
            pendingStarters.Enqueue(s.Value<string>("id"));
            send(new { type = "clone_deck", id = s.Value<string>("deck"), name = s.Value<string>("name") });
            var std = StarterStandard;
            if (std != null && !Profile.Data.StandardStarter)
            {
                pendingStarters.Enqueue("standard");
                send(new { type = "save_deck", name = std.Value<string>("name"), text = std.Value<string>("text"), kind = "constructed", format = std.Value<string>("format") });
            }
            UIKit.Clear(content);
            var wait = UIKit.Label("SettingUp", content, "Setting up your decks...", 30, Theme.Text);
            wait.rectTransform.Place(0, 0, 900, 60);
        }

        /// <summary>A deck_saved while starters are on the way: one of them. Returns false for any other save.</summary>
        bool StarterSaved(JObject deck)
        {
            if (pendingStarters.Count == 0) return false;
            string what = pendingStarters.Dequeue();
            int n = Profile.AddDeckCards(deck.Value<string>("text"));
            string id = deck.Value<string>("id") ?? "";
            if (what == "standard") { Profile.Data.StandardStarter = true; Profile.Data.StandardStarterId = id; }
            else
            {
                Profile.Data.StarterDeck = what;
                Profile.Data.StarterDeckId = id;
                PlayerPrefs.SetString(PrefPlayDeck, deck.Value<string>("id"));
                PlayerPrefs.Save();
            }
            Profile.Save();
            toast(DisplayName(deck.Value<string>("name")) + " is yours: " + n + " cards added to your collection.", Theme.Aether);
            return true;
        }

        /// <summary>The player's own copy of a starter (Commander starter by its catalog id, or the 60-card one with
        /// <paramref name="standard"/>), or null. Known by the id the engine returned when it was given, so a renamed
        /// copy is still the starter and a deck that only shares its name is not. A profile from before the ids were
        /// kept: the one deck of the player's that has the starter's name (and its kind) becomes it; none, or more than
        /// one, and no deck is taken for it. Either way a starter is only ever given once (NeedsStarter).</summary>
        JObject OwnedStarter(JObject s, bool standard)
        {
            if (s == null || decks == null) return null;
            if (!standard && Profile.Data.StarterDeck != s.Value<string>("id")) return null;   // not the one picked
            if (standard && !Profile.Data.StandardStarter) return null;
            string id = standard ? Profile.Data.StandardStarterId : Profile.Data.StarterDeckId;
            if (!string.IsNullOrEmpty(id))
            {
                var d = Find(id);
                return IsMine(d) ? d : null;     // deleted: gone for good
            }
            string name = s.Value<string>("name");
            var same = decks.OfType<JObject>().Where(d => IsMine(d) && IsConstructed(d) == standard && DisplayName(d.Value<string>("name")) == name).ToList();
            if (same.Count != 1) return null;
            if (standard) Profile.Data.StandardStarterId = same[0].Value<string>("id");
            else Profile.Data.StarterDeckId = same[0].Value<string>("id");
            Profile.Save();
            return same[0];
        }

        /// <summary>The deck is the player's copy of one of the starters (its STARTER tag).</summary>
        bool IsStarterCopy(JObject d)
        {
            if (!IsMine(d)) return false;
            string id = d.Value<string>("id");
            var commander = Catalog.List("starters.commander").FirstOrDefault(s => s.Value<string>("id") == Profile.Data.StarterDeck);
            return (commander != null && OwnedStarter(commander, false) == d) || (StarterStandard != null && OwnedStarter(StarterStandard, true) == d);
        }

        void StarterFailed()
        {
            if (pendingStarters.Count == 0) return;
            pendingStarters.Clear();
            if (page == Page.Decks) ShowPage(Page.Decks);
        }

        // ------------------------------------------------------------------ a starter's card list

        void OpenStarterContents(JObject s, bool standard)
        {
            if (tip != null) tip.Hide();
            StarterOpenSound(!standard);        // a Commander starter's list comes from the engine
            var l = layers.Push("DeckContents", 0.75f);
            var win = LayerWindow(l, "ContentsWindow", 1400, 900, s.Value<string>("name"));
            var left = UIKit.Rect("Left", win);
            left.Place(-330, -30, 620, 740);
            var mask = UIKit.Rect("Mask", left);
            mask.Place(0, 120, 600, 420);
            mask.gameObject.AddComponent<RectMask2D>();
            var art = MenuKit.Art("Art", mask);
            art.rectTransform.Fill();
            MenuKit.LoadArt(art, standard ? s.Value<string>("artCard") : s.Value<string>("commander"),
                standard ? s.Value<string>("artSet") : s.Value<string>("set"), "art_crop", 1f, 0.6f, true);
            MenuKit.Frame(mask);
            var sub = UIKit.Label("Sub", left, standard ? "60-card " + s.Value<string>("format") + " deck" : "Commander deck  ·  led by " + s.Value<string>("commander"),
                20, Theme.Aether, TextAnchor.UpperLeft);
            sub.rectTransform.Place(0, -134, 600, 30);
            MenuKit.Gems(left, s.Value<string>("colors"), -240, -180, 30);
            var blurb = UIKit.Label("Blurb", left, s.Value<string>("blurb"), 18, Theme.TextDim, TextAnchor.UpperLeft, FontStyle.Italic);
            blurb.rectTransform.Place(0, -246, 600, 70);
            if (!standard)
            {
                var choose = MenuKit.Btn("ChooseThis", left, "Choose this deck", () => ConfirmStarter(s), 22, null, true);
                choose.GetComponent<RectTransform>().Place(0, -330, 320, 60);
            }

            Caption(win, "CONTENTS", 40, 370, 300);
            ScrollRect scroll;
            var list = UIKit.ScrollList("ContentsList", win, out scroll);
            ((RectTransform)list.parent.parent).Place(370, -40, 620, 740);
            if (standard)
            {
                FillContentsList(list, s.Value<string>("text"));
                return;
            }
            var loading = UIKit.Label("Loading", list, "Loading the list...", 19, Theme.TextDim);
            UIKit.Height(loading, 40);
            pendingContentsDeck = s.Value<string>("deck");
            send(new { type = "get_deck", id = pendingContentsDeck });
        }

        /// <summary>The engine sent a deck's list: fill the open contents window.</summary>
        void FillDeckContents(JObject deck)
        {
            if (pendingContentsDeck == null || deck.Value<string>("id") != pendingContentsDeck) return;
            pendingContentsDeck = null;
            StarterListArrivedSound();
            var top = layers.Top;
            var list = top != null ? FindDeep(top, "ContentsList") : null;
            var inner = list != null ? FindDeep(list, "Content") : null;
            if (inner != null) FillContentsList(inner, deck.Value<string>("text"));
        }

        static void FillContentsList(RectTransform list, string text)
        {
            UIKit.Clear(list);
            var lines = (text ?? "").Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
            foreach (var line in lines)
            {
                bool head = !char.IsDigit(line[0]);
                string shown = head ? line.TrimStart('/', ' ') : line;
                var t = UIKit.Label(head ? "Section" : "Card", list, shown, head ? 18 : 19, head ? Theme.Brass : Theme.Text, TextAnchor.MiddleLeft, head ? FontStyle.Bold : FontStyle.Normal);
                UIKit.Height(t, head ? 34 : 28);
                if (!head) CardFocusSound(t);
            }
            if (lines.Count > 0) ContentsDealSound();      // the list appears
        }
    }
}
