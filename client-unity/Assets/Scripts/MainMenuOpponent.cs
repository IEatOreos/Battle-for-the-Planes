// Battle for the Planes - the main menu's AI Opponent page, like Forge's own AI settings: who you face
// (a portrait from Forge's avatars, its avatar border and a name), how well they play (Easy, Normal or Hard: the
// engine's hidden skill levels), how they like to play (their style) and the deck they bring. Everything is kept between sessions (AiSetup.cs and MainMenu's saved opponent deck).
// The battle setup window shows the same opponent as a summary with an Edit button that comes here.
using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Planes
{
    public partial class MainMenu
    {
        Opponent OppMode { get { return (Opponent)Mathf.Clamp(PlayerPrefs.GetInt(PrefOppMode, 0), 0, 2); } }

        /// <summary>The deck picked for the AI, if it suits the game your deck plays (Commander or 60-card).</summary>
        JObject OppDeck(bool sixty)
        {
            var opp = Find(PlayerPrefs.GetString(PrefOppDeck, ""));
            return opp != null && IsConstructed(opp) == sixty ? opp : null;
        }

        /// <summary>The deck whose commander's art the AI's portrait shows when no avatar is picked (null: not known before the game).</summary>
        JObject CommanderArtDeck(JObject yours, bool sixty)
        {
            if (sixty) return null;          // 60-card decks have no commander
            switch (OppMode)
            {
                case Opponent.Mirror: return yours;
                case Opponent.Chosen: return OppDeck(false);
                default: return null;
            }
        }

        /// <summary>One line on the AI's deck.</summary>
        string OppDeckLine(JObject yours, bool sixty)
        {
            var opp = OppDeck(sixty);
            switch (OppMode)
            {
                case Opponent.Mirror:
                    return yours != null ? "A copy of your deck, " + DisplayName(yours.Value<string>("name")) : "The same random deck as you";
                case Opponent.Chosen:
                    return opp != null ? DisplayName(opp.Value<string>("name")) : "No deck picked yet";
                default:
                    return "A deck that suits its difficulty";
            }
        }

        string PortraitLine(int avatar)
        {
            if (avatar == AiSetup.RandomAvatar) return "A random portrait each game";
            if (avatar == AiSetup.CommanderArt) return "Its commander's art";
            return "Forge portrait " + (avatar + 1) + " of " + AiSetup.AvatarCount;
        }

        /// <summary>The engine sent its AI profiles and portraits: show them if the AI Opponent page is open.</summary>
        public void OnAiOptions()
        {
            if (page == Page.Opponent && pageHolder != null && !BuilderOpen && overlay != null && overlay.childCount == 0) ShowPage(Page.Opponent);
            else if (pageHolder != null && !BuilderOpen && overlay != null && overlay.childCount == 0 && (layers == null || layers.Count == 0))
            {
                if (page == Page.Profile || page == Page.Store) ShowPage(page);   // portraits and avatar offers
                else BuildFooter();                                               // the AI opponent's portrait
            }
        }

        // ================================================================== the summary in battle setup

        void OpponentSummary(RectTransform win, JObject yours, bool sixty)
        {
            Caption(win, "OPPONENT  (FORGE AI)", -720, 52, 400);
            var box = MenuKit.RoundPanel("Opponent", win, MenuKit.Card);
            box.rectTransform.Place(-400, -66, 640, 196);
            var portrait = new AiPortrait(box.transform, 150);
            portrait.Root.anchoredPosition = new Vector2(-222, 0);
            portrait.Show(AiSetup.Avatar, CommanderArtDeck(yours, sixty));
            portrait.Frame(AiSetup.Border);

            var name = UIKit.Title("OppName", box.transform, AiSetup.Name, 28, Theme.Text, TextAnchor.MiddleLeft);
            name.rectTransform.Place(92, 58, 400, 40);
            var level = UIKit.Label("OppLevel", box.transform, AiSetup.Label(AiSetup.Profile) + " difficulty", 20, Theme.Aether, TextAnchor.MiddleLeft);
            level.rectTransform.Place(92, 20, 400, 28);
            var deck = UIKit.Label("OppDeck", box.transform, OppDeckLine(yours, sixty), 18, Theme.Text, TextAnchor.UpperLeft);
            deck.rectTransform.Place(92, -18, 400, 48);
            deck.resizeTextForBestFit = true;
            deck.resizeTextMinSize = 14;
            deck.resizeTextMaxSize = 18;
            var edit = MenuKit.Btn("EditOpponent", box.transform, "Edit opponent", () => { CloseOverlay(); ShowPage(Page.Opponent); }, 18);
            edit.GetComponent<RectTransform>().Place(192, -66, 200, 44);
        }

        // ================================================================== the AI Opponent page

        void BuildOpponent()
        {
            MenuKit.Heading(content, "AI Opponent", -790, 468, 700, 44);
            var sub = UIKit.Label("SubHeading", content, "Choose who you face, the deck they bring and how well they play. Every game uses this until you change it.",
                22, Theme.Text, TextAnchor.MiddleLeft);
            sub.rectTransform.Place(-140, 422, 1300, 30);
            MenuKit.Shadowed(sub);

            if (decks == null)
            {
                var wait = UIKit.Label("Loading", content, "Loading decks...", 28, Theme.Text);
                wait.rectTransform.Place(0, 0, 800, 60);
                return;
            }
            var yours = Find(PlayDeckId);
            bool sixty = IsConstructed(yours);

            // ---- left: portrait and name
            var left = MenuKit.Window("PortraitPanel", content);
            left.Place(-560, -20, 500, 780);
            Caption(left, "PORTRAIT", -220, 356, 300);
            var portrait = new AiPortrait(left, 280);
            portrait.Root.anchoredPosition = new Vector2(0, 170);
            portrait.Show(AiSetup.Avatar, CommanderArtDeck(yours, sixty));
            portrait.Frame(AiSetup.Border);
            var pickLine = UIKit.Label("PortraitLine", left, PortraitLine(AiSetup.Avatar), 19, Theme.TextDim);
            pickLine.rectTransform.Place(0, 2, 440, 28);
            var choose = MenuKit.Btn("ChoosePortrait", left, "Choose portrait", OpenPortraits, 22, null, true);
            choose.GetComponent<RectTransform>().Place(0, -56, 300, 62);

            MenuKit.Divider(left, 0, -104, 440);
            Caption(left, "NAME", -220, -128, 300);
            var nameBox = MenuKit.Input("Name", left, AiSetup.DefaultName, 24);
            nameBox.GetComponent<RectTransform>().Place(0, -170, 440, 56);
            nameBox.text = AiSetup.Name;
            nameBox.characterLimit = 30;
            nameBox.onEndEdit.AddListener(v => { AiSetup.Name = v; nameBox.text = AiSetup.Name; });
            nameBox.onValueChanged.AddListener(v => { if (!string.IsNullOrWhiteSpace(v)) AiSetup.Name = v; });
            var nameHint = UIKit.Label("NameHint", left, "Shown on the table and in the game log.", 17, Theme.TextDim, TextAnchor.MiddleLeft);
            nameHint.rectTransform.Place(0, -216, 440, 26);

            // its avatar border: any of them, apart from yours
            Caption(left, "BORDER", -220, -252, 300);
            BorderSwatches(left, -298, AiSetup.Border, id => { AiSetup.Border = id; ShowPage(Page.Opponent); });
            var reset = MenuKit.Btn("ResetOpponent", left, "Reset to Forge AI", () =>
            {
                AiSetup.Name = AiSetup.DefaultName;
                AiSetup.Avatar = AiSetup.CommanderArt;
                AiSetup.Profile = AiSetup.DefaultSkill;
                AiSetup.Style = AiSetup.AutoStyle;
                AiSetup.Border = Borders.Default;
                ShowPage(Page.Opponent);
            }, 18);
            reset.GetComponent<RectTransform>().Place(0, -354, 240, 44);

            // ---- middle: difficulty
            var mid = MenuKit.Window("DifficultyPanel", content);
            mid.Place(0, -20, 580, 780);
            Caption(mid, "DIFFICULTY", -250, 356, 500);
            string current = AiSetup.Profile;
            var choices = AiSetup.Profiles();
            float step = Mathf.Min(100, 440f / Mathf.Max(1, choices.Count));
            float y = 300;
            foreach (var p in choices)
            {
                ProfileRow(mid, p, p == current, y, step - 8);
                y -= step;
            }

            // its play style: apart from how well it plays
            Caption(mid, "PLAY STYLE", -250, -96, 500);
            var styles = AiSetup.StyleChoices();
            string style = AiSetup.Style;
            var styleSeg = MenuKit.Segmented("Style", mid, styles.Select(x => x == AiSetup.AutoStyle ? "Its deck's" : AiSetup.StyleLabel(x)).ToArray(),
                AiSetup.IsPersonality(style) ? -1 : Mathf.Max(0, styles.IndexOf(style)), i =>
                {
                    AiSetup.Style = styles[i];
                    ShowPage(Page.Opponent);
                }, 520, 50, 18);
            styleSeg.anchoredPosition = new Vector2(0, -144);
            // or a personality in its place: one choice across both rows (a row shows nothing lit when the other holds it)
            Caption(mid, "OR A PERSONALITY", -250, -200, 500);
            var personalities = AiSetup.PersonalityChoices();
            var personaSeg = MenuKit.Segmented("Personality", mid, personalities.Select(AiSetup.StyleLabel).ToArray(),
                personalities.IndexOf(style), i =>
                {
                    AiSetup.Style = personalities[i];
                    ShowPage(Page.Opponent);
                }, 520, 50, 18);
            personaSeg.anchoredPosition = new Vector2(0, -248);
            var styleText = UIKit.Label("StyleBlurb", mid, AiSetup.StyleBlurb(style), 17, Theme.TextDim, TextAnchor.UpperLeft);
            styleText.rectTransform.Place(0, -322, 520, 70);

            // ---- right: the AI's deck
            var right = MenuKit.Window("DeckPanel", content);
            right.Place(560, -20, 500, 780);
            Caption(right, "DECK", -220, 356, 300);
            var mode = OppMode;
            var seg = MenuKit.Segmented("DeckMode", right, new[] { "Matched", "Mirror", "Pick one" }, (int)mode, i =>
            {
                PlayerPrefs.SetInt(PrefOppMode, i);
                PlayerPrefs.Save();
                if ((Opponent)i == Opponent.Chosen && OppDeck(sixty) == null) OpenOpponentList(() => ShowPage(Page.Opponent));
                else ShowPage(Page.Opponent);
            }, 440, 50, 19);
            seg.anchoredPosition = new Vector2(0, 306);

            var shown = mode == Opponent.Mirror ? yours : mode == Opponent.Chosen ? OppDeck(sixty) : null;
            var card = MenuKit.RoundPanel("AiDeck", right, MenuKit.Card);
            card.rectTransform.Place(0, 140, 440, 250);
            var mask = UIKit.Rect("ArtMask", card.transform).Fill(4);
            mask.gameObject.AddComponent<RectMask2D>();
            var art = MenuKit.Art("Art", mask);
            art.rectTransform.Fill();
            var scrim = UIKit.Panel("Scrim", mask, new Color(0.02f, 0.02f, 0.07f, 0.9f), MenuKit.FadeUp);
            scrim.rectTransform.anchorMin = new Vector2(0, 0);
            scrim.rectTransform.anchorMax = new Vector2(1, 0);
            scrim.rectTransform.pivot = new Vector2(0.5f, 0);
            scrim.rectTransform.anchoredPosition = Vector2.zero;
            scrim.rectTransform.sizeDelta = new Vector2(0, 150);
            scrim.raycastTarget = false;
            if (shown != null)
            {
                MenuKit.LoadArt(art, shown.Value<string>("artCard"), shown.Value<string>("artSet"), "art_crop", 1f, 0.6f, true);
                var gems = MenuKit.Gems(card.transform, shown.Value<string>("colors"), 0, -98, 24);
                gems.anchoredPosition = new Vector2(-196 + gems.sizeDelta.x / 2, -98);
            }
            else
            {
                var em = UIKit.Panel("Emblem", mask, new Color(1, 1, 1, 0.4f), Skin.Sprite("emblem"));
                em.raycastTarget = false;
                em.preserveAspect = true;
                em.rectTransform.Place(0, 62, 120, 120);
            }
            string title = shown != null ? DisplayName(shown.Value<string>("name"))
                : mode == Opponent.Chosen ? "No deck picked yet" : mode == Opponent.Mirror ? "Same as yours" : "Matched to its difficulty";
            var deckName = UIKit.Title("AiDeckName", card.transform, title, 24, Theme.Text, TextAnchor.MiddleLeft);
            deckName.rectTransform.Place(0, -30, 400, 34);
            deckName.resizeTextForBestFit = true;
            deckName.resizeTextMinSize = 16;
            deckName.resizeTextMaxSize = 24;
            MenuKit.Shadowed(deckName, 1f);
            var deckSub = UIKit.Label("AiDeckSub", card.transform, shown != null ? Subtitle(shown) : sixty ? "60-card deck" : "Commander deck", 17, Theme.Aether, TextAnchor.MiddleLeft);
            deckSub.rectTransform.Place(0, -64, 400, 26);
            MenuKit.Shadowed(deckSub, 1f);

            string about = mode == Opponent.Mirror
                ? (yours != null ? "The AI plays a copy of the deck you play with." : "The AI plays the same random deck as you.")
                : mode == Opponent.Chosen
                    ? (shown != null ? "The AI always brings this deck." : "Pick a deck for the AI below.")
                    : sixty ? "Each game the AI brings a different 60-card deck that suits its difficulty: a casual deck on Easy, one of the strongest on Hard."
                            : "Each game the AI brings a different ready-made Commander deck that suits its difficulty: a casual deck on Easy, one of the strongest on Hard.";
            var aboutText = UIKit.Label("AiDeckAbout", right, about, 19, Theme.Text, TextAnchor.UpperLeft);
            aboutText.rectTransform.Place(0, -32, 440, mode == Opponent.Random ? 90 : 60);
            if (mode == Opponent.Chosen)
            {
                var pick = MenuKit.Btn("PickAiDeck", right, shown != null ? "Pick another deck" : "Pick the AI's deck",
                    () => OpenOpponentList(() => ShowPage(Page.Opponent)), 20, null, shown == null);
                pick.GetComponent<RectTransform>().Place(0, -118, 300, 56);
            }
            MenuKit.Divider(right, 0, -210, 440);
            var kind = UIKit.Label("AiDeckKind", right, (sixty
                ? "You play a 60-card deck, so the AI gets a 60-card deck too."
                : "You play a Commander deck, so the AI gets a Commander deck too.") + " Change yours on the Decks page.",
                17, Theme.TextDim, TextAnchor.UpperLeft);
            kind.rectTransform.Place(0, -262, 440, 70);
            var editDeck = MenuKit.Btn("EditAiDeck", right, "Open in the deck editor", () => { if (shown != null) OpenBuilder(shown.Value<string>("id")); }, 18);
            editDeck.GetComponent<RectTransform>().Place(0, -336, 280, 44);
            editDeck.interactable = shown != null && mode == Opponent.Chosen && IsMine(shown);   // the AI's own decks stay as they are

            // ---- Play
            var playBtn = MenuKit.Btn("PlayVs", content, "", () => { ForgetSetup(); OpenBattleSetup(); }, 34, null, true);
            playBtn.GetComponent<RectTransform>().Place(0, -470, 560, 84);
            var label = playBtn.GetComponentInChildren<Text>();
            label.font = Theme.FontTitle;
            label.text = "PLAY  VS  " + AiSetup.Name.ToUpperInvariant();
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 18;
            label.resizeTextMaxSize = 34;
        }

        void ProfileRow(RectTransform parent, string profile, bool selected, float y, float height)
        {
            Color baseColor = selected ? (Color)new Color32(74, 62, 32, 255) : MenuKit.Card;
            var row = MenuKit.RoundPanel("Profile" + profile, parent, baseColor);
            row.rectTransform.Place(0, y, 520, height);
            var btn = row.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() =>
            {
                AiSetup.Profile = profile;
                ShowPage(Page.Opponent);
            });
            MenuKit.OnHover(row, () => { if (row != null && !selected) row.color = MenuKit.CardHover; }, () => { if (row != null) row.color = baseColor; });
            if (selected) MenuKit.Frame(row.transform, 1f).color = Theme.Brass;
            var title = UIKit.Title("Name", row.transform, AiSetup.Label(profile), 22, selected ? Theme.Brass : Theme.Text, TextAnchor.MiddleLeft);
            title.rectTransform.Place(-20, height / 2 - 22, 440, 30);
            title.raycastTarget = false;
            var blurb = UIKit.Label("Blurb", row.transform, AiSetup.Blurb(profile), 16, Theme.TextDim, TextAnchor.UpperLeft);
            blurb.rectTransform.Place(-20, -12, 440, Mathf.Max(20, height - 44));
            blurb.raycastTarget = false;
            if (selected)
            {
                var tick = UIKit.Icon("Check", row.transform, "check", Theme.Brass, 30);
                tick.rectTransform.anchoredPosition = new Vector2(226, 0);
            }
        }

        // ================================================================== portrait picker

        void OpenPortraits()
        {
            ClearOverlay();
            MenuKit.Veil(overlay, ClosePortraits, 0.72f);
            var win = MenuKit.Window("Portraits", overlay);
            win.Place(0, 0, 1500, 920);
            MenuKit.FadeIn(win, 0.18f, 10f);
            MenuKit.Heading(win, "Choose a portrait", -690, 386, 900, 40);
            var close = MenuKit.IconBtn("Close", win, "close", ClosePortraits, 48);
            close.GetComponent<RectTransform>().Place(686, 386, 48, 48);
            MenuKit.Divider(win, 0, 340, 1400);

            var yours = Find(PlayDeckId);
            bool sixty = IsConstructed(yours);
            int chosen = AiSetup.Avatar;
            ScrollRect scroll;
            var grid = MenuKit.ScrollGrid("Grid", win, new Vector2(140, 164), new Vector2(14, 14), out scroll);
            ((RectTransform)scroll.transform).Place(0, -38, 1420, 740);

            PortraitTile(grid, scroll, AiSetup.CommanderArt, chosen, sixty ? "No art" : "Commander", CommanderArtDeck(yours, sixty));
            PortraitTile(grid, scroll, AiSetup.RandomAvatar, chosen, "Random", null);
            for (int i = 0; i < AiSetup.AvatarCount; i++) PortraitTile(grid, scroll, i, chosen, null, null);
            if (AiSetup.AvatarCount == 0)
            {
                var none = UIKit.Label("NoAvatars", win, "Forge's portraits weren't found. Rebuild the engine (build-server.bat) and start the game again.", 20, Theme.TextDim);
                none.rectTransform.Place(0, -300, 1300, 40);
            }
        }

        void PortraitTile(RectTransform grid, ScrollRect scroll, int index, int chosen, string caption, JObject deck)
        {
            bool selected = index == chosen;
            Color baseColor = selected ? (Color)new Color32(74, 62, 32, 255) : MenuKit.Card;
            var tile = MenuKit.RoundPanel(index >= 0 ? "Avatar" + index : index == AiSetup.RandomAvatar ? "AvatarRandom" : "AvatarCommander", grid, baseColor);
            var btn = tile.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() =>
            {
                AiSetup.Avatar = index;
                ClosePortraits();
            });
            MenuKit.OnHover(tile, () => { if (tile != null && !selected) tile.color = MenuKit.CardHover; }, () => { if (tile != null) tile.color = baseColor; });
            MenuKit.PassScroll(tile, scroll);
            var p = new AiPortrait(tile.transform, 112);
            p.Root.anchoredPosition = new Vector2(0, caption != null ? 10 : 0);
            p.Show(index, deck);
            p.Frame(AiSetup.Border);
            if (caption != null)
            {
                var t = UIKit.Label("Caption", tile.transform, caption, 16, selected ? Theme.Brass : Theme.Text);
                t.rectTransform.Place(0, -64, 136, 24);
                t.raycastTarget = false;
            }
            if (selected) MenuKit.Frame(tile.transform, 1f).color = Theme.Brass;
        }

        /// <summary>A row of the avatar borders to click, the chosen one lit, each naming itself on hover.</summary>
        void BorderSwatches(RectTransform parent, float y, string chosen, Action<string> pick)
        {
            var ids = Borders.All.Select(b => b.Value<string>("id")).Where(id => !string.IsNullOrEmpty(id)).ToList();
            const float cell = 56, step = 70;
            var row = UIKit.Rect("Borders", parent);
            row.Place(0, y, step * ids.Count, cell);
            for (int i = 0; i < ids.Count; i++)
            {
                string id = ids[i];
                bool on = id == chosen;
                var sw = UIKit.Panel("Border" + id, row, on ? new Color(Theme.Brass.r, Theme.Brass.g, Theme.Brass.b, 0.55f) : new Color(1, 1, 1, 0.001f), Skin.Sprite("glow"));
                sw.rectTransform.Place((i - (ids.Count - 1) / 2f) * step, 0, cell + 8, cell + 8);
                var art = UIKit.Rect("Art", sw.transform).gameObject.AddComponent<RawImage>();
                art.raycastTarget = false;
                art.rectTransform.Place(0, 0, cell * 1.2f, cell * 1.2f);   // the frame fills the cell; its empty corners spill over
                var tex = Borders.Art(id);
                if (tex != null) art.texture = tex;
                else art.texture = Skin.Sprite("orb_ring").texture;
                art.color = on ? Color.white : new Color(0.75f, 0.75f, 0.8f, 0.7f);   // the chosen one stands out
                var b = sw.gameObject.AddComponent<Button>();
                b.transition = Selectable.Transition.None;
                b.onClick.AddListener(() => pick(id));
                var pop = sw.gameObject.AddComponent<HoverPop>();
                pop.Scale = 1.12f;
                if (tip != null) tip.Attach(b, () => Borders.Name(id), () => Borders.Tier(id) + " border" + (on ? "  ·  in use" : ""), null, null, Tooltip.Side.Above, 280);
            }
        }

        void ClosePortraits()
        {
            ClearOverlay();
            ShowPage(Page.Opponent);
        }
    }
}
