// Battle for the Planes - the battle setup window ("Match Setup 03"): your deck and the AI opponent as two tall
// banners either side of a large preview of the battlefield, a strip of five battlefields under it, and the Home
// screen's Play plate as Start. The layout follows the artist's handoff (client-unity/Builds/MatchSetup/README.md):
// every rectangle is given on the 1920 x 1080 reference by its top-left corner, x, y, width and height, and the
// canvas scales the whole window to 1440p and 4K.
//
// The pictures come by key from Resources/Art (match/..., home/play, via ArtSlots); when one is missing the old
// flat look stands in, so nothing breaks before the art is installed. Art, effects, text and click targets sit on
// separate layers: the window's Art, Fx, Text and Controls, and inside each control its own Art and Text.
// Deck art, the AI's portrait, names and lines are filled in from the decks and the AI Opponent page.
using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Planes
{
    public partial class MainMenu
    {
        const int StripSlots = 5;
        int stripFirst;     // the first battlefield shown in the strip
        /// <summary>The battle setup is for four-player Commander: you and three AIs (the Play menu's Four-Player
        /// Commander queue). Kept for "Play again"; the other ways into battle setup clear it.</summary>
        static bool fourPlayer;
        /// <summary>The battle setup window is open (with the pick-a-seat's-deck list it opens).</summary>
        bool setupOpen;

        /// <summary>Forgets what the battle setup was opened for: not ranked, two players.</summary>
        static void ForgetSetup()
        {
            Ranked.Pending = null;
            fourPlayer = false;
        }

        static readonly Color SetupCream = new Color32(246, 234, 212, 255);
        static readonly Color SetupGold = new Color32(236, 206, 140, 255);
        static readonly Color SetupTeal = new Color32(120, 228, 216, 255);
        static readonly Color SetupInk = new Color32(5, 9, 20, 255);

        static Font cinzelMedium;
        static Font CinzelMedium
        {
            get
            {
                if (cinzelMedium == null) cinzelMedium = Resources.Load<Font>("Fonts/Cinzel-Medium");
                return cinzelMedium != null ? cinzelMedium : Theme.FontTitle;
            }
        }

        void OpenBattleSetup()
        {
            if (decks == null || StartingGame) return;
            ClearOverlay();
            setupOpen = true;
            if (tip != null) tip.Hide();
            if (backdrop != null) backdrop.Show("battle", 0.30f);
            MenuUnderSetup(false);   // only the wallpaper shows behind the window (CloseOverlay brings the page back)
            MenuKit.Veil(overlay, CloseOverlay, 0.62f);

            var root = UIKit.Rect("BattleSetup", overlay);
            root.Place(0, 0, 1920, 1080);
            MenuKit.FadeIn(root, 0.18f, 10f);
            // Clicks inside the window stay in it; the veil around it (and Esc, and Close) closes it.
            var block = UIKit.Panel("Block", root, new Color(0, 0, 0, 0.001f));
            At(block.rectTransform, 56, 140, 1808, 916);
            var art = UIKit.Rect("Art", root).Fill();
            var fx = UIKit.Rect("Fx", root).Fill();
            var text = UIKit.Rect("Text", root).Fill();
            var controls = UIKit.Rect("Controls", root).Fill();

            var yours = Find(PlayDeckId);
            bool sixty = IsConstructed(yours);

            // ---- the heading: Battle Setup, the game's rules, Close
            SetupText(text, "Title", "Battle Setup", 52, SetupCream, CinzelMedium, 960, 66, 1100, 72, 1f);
            string ladder = RankedLadderFor(yours);
            SetupText(text, "Facts", ladder != null
                    ? Ranked.LadderName(ladder) + " Ranked  ·  " + Ranked.Title(ladder) + "  ·  " + Ranked.RulesLine(ladder)
                    : fourPlayer ? "Commander Free-for-All  ·  4 players  ·  40 life  ·  last one standing wins"
                    : sixty ? "60-card Duel  ·  60-card decks  ·  20 life" : "Commander Duel  ·  100-card decks  ·  40 life",
                25, ladder != null ? (Color)RankArt.UnrankedOrange : SetupGold, Theme.Font, 960, 119, 1100, 36, 0.9f);
            var close = SetupControl(controls, "Close", null, 1844 - 28, 64 - 28, 56, 56, CloseOverlay);
            var x = ArtSlots.Icon("Icon", close.transform.Find("Art"), "close", SetupCream, 30);
            x.anchoredPosition = Vector2.zero;
            close.GetComponent<SetupFeel>().Art = x.GetComponent<Graphic>();

            // ---- the two banners
            DeckBanner(art, text, controls, yours);
            if (ladder != null) RankedOpponents(art, text, controls, ladder);
            else if (fourPlayer) FourSeatPanel(art, text, controls);
            else OpponentBanner(art, text, controls, yours, sixty);

            // ---- the battlefield: its picture, name and the strip of choices
            BattlefieldPicker(art, fx, text, controls);

            // ---- Start
            startStatus = SetupText(text, "StartStatus", "", 22, Theme.Aether, Theme.Font, 960, 909, 1000, 32, 0.9f);
            startBtn = SetupControl(controls, "Start", "home/play", 780, 932, 360, 112, StartGame, "Start Game", 30, MenuKit.Teal);
            string blocker = StartBlocker(yours, sixty);
            startBtn.interactable = blocker == null;
            if (blocker != null)
            {
                startStatus.text = blocker;
                startStatus.color = new Color32(255, 150, 140, 255);
            }
            else if (Problem(yours) != null)
            {
                // not ranked: a deck that breaks its format's rules may still play, with a word about it
                startStatus.text = "This deck breaks its format's rules: " + Problem(yours);
                startStatus.color = Theme.Ember;
            }
        }

        /// <summary>The ladder the game will count toward: the Play menu's ranked queue, while the deck still fits it
        /// (a 60-card deck for Constructed, a Commander deck for Commander). Null: not a ranked game.</summary>
        string RankedLadderFor(JObject deck)
        {
            string l = Ranked.Pending;
            if (l == null || deck == null) return null;
            if ((l == Ranked.FourPlayer) != fourPlayer) return null;      // the Four-Player ladder is four-player games only
            return IsConstructed(deck) == (l == Ranked.Constructed) ? l : null;
        }

        /// <summary>Hides or shows the page, the top bar and the footer under the battle setup window.</summary>
        void MenuUnderSetup(bool on)
        {
            foreach (var part in new[] { pageHolder, footer, topBar })
                if (part != null) part.gameObject.SetActive(on);
            if (on && tip != null) tip.Hide();     // a tooltip from the window would outlive it
        }

        /// <summary>Why Start is off (null: the game can start).</summary>
        string StartBlocker(JObject yours, bool sixty)
        {
            if (yours == null) return "Pick your starter deck on the Decks page first.";
            if (Missing(yours) > 0) return "Your deck has " + Missing(yours) + " cards you haven't earned yet.";
            if (RankedLadderFor(yours) != null && Problem(yours) != null) return "Ranked needs a deck that follows its format's rules: " + Problem(yours);
            if (fourPlayer) return sixty ? "Four-Player Commander needs a Commander deck. Pick one on the Decks page." : null;
            if (OppMode == Opponent.Chosen && OppDeck(sixty) == null && RankedLadderFor(yours) == null) return "Pick a deck for the AI to start.";
            return null;
        }

        // ================================================================== banners

        void DeckBanner(RectTransform art, RectTransform text, RectTransform controls, JObject yours)
        {
            var pic = Banner(art, "YourDeck", 70, "match/deck", Theme.Brass);
            string card = yours != null ? yours.Value<string>("artCard") : null;
            if (!string.IsNullOrEmpty(card)) MenuKit.LoadArt(pic, card, yours.Value<string>("artSet"), "art_crop", 1f, 0.6f, true);
            else MenuKit.Cover(pic, ArtSlots.Texture("match/dawn"), 1f, 0.7f);

            if (yours != null)
            {
                var preview = UIKit.Panel("DeckPreview", pic.transform.parent, new Color(0.025f, .036f, .07f, .66f));
                preview.rectTransform.Fill();
                preview.raycastTarget = true;
                DeckBoxView.Attach(preview, preview.transform, 0, 0, 322, card, yours.Value<string>("artSet"));
                BoxLidSound(preview, "Setup" + yours.Value<string>("id"));
            }
            SetupText(text, "YourDeckLabel", "Your Deck", 24, Theme.Brass, CinzelMedium, 250, 222, 312, 34, 0f);
            var name = SetupText(text, "DeckName", "", 30, SetupCream, CinzelMedium, 250, 693, 312, 42, 0.9f);
            FitLine(name, yours != null ? DisplayName(yours.Value<string>("name")) : "No deck yet", 30, 16, 312, controls);
            var sub = SetupText(text, "DeckLine", yours != null ? Subtitle(yours) : "Pick your starter deck on the Decks page", 23, SetupGold, Theme.Font, 250, 740, 312, 30, 0.9f);
            FitLine(sub, sub.text, 23, 15, 312, controls);
            if (yours != null)
            {
                var gems = MenuKit.Gems(text, yours.Value<string>("colors"), 0, 0, 22);
                gems.anchoredPosition = new Vector2(250 - 960, 540 - 772);
            }
            SetupControl(controls, "ChangeDeck", "match/change", 116, 800, 268, 60, () => { CloseOverlay(); ShowPage(Page.Decks); },
                "Change Deck", 22, MenuKit.Neutral);
        }

        void OpponentBanner(RectTransform art, RectTransform text, RectTransform controls, JObject yours, bool sixty)
        {
            var pic = Banner(art, "Opponent", 1490, "match/opponent", SetupTeal);
            int avatar = AiSetup.Avatar;
            var commanderDeck = CommanderArtDeck(yours, sixty);
            string card = commanderDeck != null ? commanderDeck.Value<string>("artCard") : null;
            if (avatar >= 0)
            {
                // a Forge avatar is a small square picture: it keeps its shape in a medallion
                var window = pic.transform.parent;
                var glow = UIKit.Panel("Glow", window, new Color(SetupTeal.r, SetupTeal.g, SetupTeal.b, 0.22f), Skin.Sprite("glow"));
                glow.raycastTarget = false;
                glow.rectTransform.Place(0, 20, 440, 440);
                var medallion = new AiPortrait(window, 240, "Medallion");
                medallion.Root.anchoredPosition = new Vector2(0, 20);
                medallion.Show(avatar, null);
                medallion.Frame(AiSetup.Border);
            }
            else if (avatar == AiSetup.CommanderArt && !string.IsNullOrEmpty(card))
                MenuKit.LoadArt(pic, card, commanderDeck.Value<string>("artSet"), "art_crop", 1f, 0.6f, true);
            else MenuKit.Cover(pic, ArtSlots.Texture("match/mage"), 1f, 0.7f);

            SetupText(text, "OpponentLabel", "Opponent", 24, SetupTeal, CinzelMedium, 1670, 222, 312, 34, 0f);
            var name = SetupText(text, "OpponentName", "", 30, SetupCream, CinzelMedium, 1670, 693, 312, 42, 0.9f);
            FitLine(name, AiSetup.Name, 30, 16, 312, controls);
            var level = SetupText(text, "Difficulty", AiSetup.Label(AiSetup.Profile) + " difficulty", 23, SetupTeal, Theme.Font, 1670, 740, 312, 30, 0.9f);
            FitLine(level, level.text, 23, 15, 312, controls);
            var deck = SetupText(text, "OpponentDeck", "", 21, Theme.Text, Theme.Font, 1670, 770, 312, 28, 0.9f);
            FitLine(deck, OppDeckLine(yours, sixty), 21, 14, 312, controls);
            SetupControl(controls, "EditOpponent", "match/edit", 1536, 800, 268, 60, () => { CloseOverlay(); ShowPage(Page.Opponent); },
                "Edit Opponent", 22, MenuKit.Teal);
        }

        /// <summary>A ranked game: the opponents are found when Start is pressed, among the ranked players near your
        /// rank (RankedBots). One banner for a duel, three seats for Four-Player; nothing to set up.</summary>
        void RankedOpponents(RectTransform art, RectTransform text, RectTransform controls, string ladder)
        {
            int seats = Ranked.SeatsOf(ladder) - 1;
            string near = Ranked.IsUnranked(ladder) ? "Matched with players starting the season" : "Matched near " + Ranked.Title(ladder);
            if (seats <= 1)
            {
                var pic = Banner(art, "Opponent", 1490, "match/opponent", SetupTeal);
                MenuKit.Cover(pic, ArtSlots.Texture("match/mage"), 1f, 0.7f);
                var window = pic.transform.parent;
                var glow = UIKit.Panel("Glow", window, new Color(SetupTeal.r, SetupTeal.g, SetupTeal.b, 0.22f), Skin.Sprite("glow"));
                glow.raycastTarget = false;
                glow.rectTransform.Place(0, 20, 440, 440);
                var medallion = new AiPortrait(window, 240, "Medallion");
                medallion.Root.anchoredPosition = new Vector2(0, 20);
                medallion.Show(AiSetup.RandomAvatar, null);
                SetupText(text, "OpponentLabel", "Opponent", 24, SetupTeal, CinzelMedium, 1670, 222, 312, 34, 0f);
                var name = SetupText(text, "OpponentName", "", 30, SetupCream, CinzelMedium, 1670, 693, 312, 42, 0.9f);
                FitLine(name, "Ranked Opponent", 30, 16, 312, controls);
                var line = SetupText(text, "RankedMatch", "", 21, SetupTeal, Theme.Font, 1670, 740, 312, 30, 0.9f);
                FitLine(line, near, 21, 14, 312, controls);
                var when = SetupText(text, "RankedWhen", "", 19, Theme.Text, Theme.Font, 1670, 770, 312, 28, 0.9f);
                FitLine(when, "Found when you press Start", 19, 13, 312, controls);
                return;
            }
            const float left = 1490, width = 360, height = 220, gap = 22;
            for (int i = 0; i < seats && i < AiSetup.FourSeats; i++)
            {
                float top = 184 + i * (height + gap);
                var back = UIKit.Panel("Seat" + i, art, new Color(SetupInk.r, SetupInk.g, SetupInk.b, 0.92f));
                back.raycastTarget = true;     // keeps clicks inside the window
                At(back.rectTransform, left, top, width, height);
                var rim = UIKit.Sliced("Seat" + i + "Rim", art, "frame", SetupTeal);
                rim.fillCenter = false;
                rim.raycastTarget = false;
                At(rim.rectTransform, left, top, width, height);
                var portrait = new AiPortrait(art, 118, "Seat" + i + "Portrait");
                portrait.Root.anchoredPosition = new Vector2(left + 82 - 960, 540 - (top + 80));
                portrait.Show(AiSetup.RandomAvatar, null);
                const float cx = left + 254, w = 190;
                SetupText(text, "Seat" + i + "Place", AiSetup.SeatPlaces[i], 17, SetupTeal, Theme.Font, cx, top + 30, w, 26, 0.9f);
                var name = SetupText(text, "Seat" + i + "Name", "", 26, SetupCream, CinzelMedium, cx, top + 62, w, 36, 0.9f);
                FitLine(name, "Opponent", 26, 15, w, controls);
                var line = SetupText(text, "Seat" + i + "Rank", "", 17, SetupTeal, Theme.Font, cx, top + 96, w, 26, 0.9f);
                FitLine(line, Ranked.IsUnranked(ladder) ? "Starting the season" : "Near " + Ranked.Title(ladder), 17, 12, w, controls);
                var when = SetupText(text, "Seat" + i + "When", "", 16, Theme.Text, Theme.Font, cx, top + 124, w, 24, 0.9f);
                FitLine(when, "Found at Start", 16, 12, w, controls);
            }
        }

        /// <summary>Four-player Commander: the three AI seats, stacked where the opponent's banner stands. Each shows
        /// its portrait, where it sits, its name, difficulty and deck, with buttons to change the difficulty and deck.</summary>
        void FourSeatPanel(RectTransform art, RectTransform text, RectTransform controls)
        {
            const float left = 1490, width = 360, height = 220, gap = 22;
            for (int i = 0; i < AiSetup.FourSeats; i++)
            {
                int seat = i;
                float top = 184 + i * (height + gap);
                var back = UIKit.Panel("Seat" + i, art, new Color(SetupInk.r, SetupInk.g, SetupInk.b, 0.92f));
                back.raycastTarget = true;     // keeps clicks inside the window
                At(back.rectTransform, left, top, width, height);
                var rim = UIKit.Sliced("Seat" + i + "Rim", art, "frame", SetupTeal);
                rim.fillCenter = false;
                rim.raycastTarget = false;
                At(rim.rectTransform, left, top, width, height);

                var deckObj = SeatDeckObject(seat);
                var portrait = new AiPortrait(art, 118, "Seat" + i + "Portrait");
                portrait.Root.anchoredPosition = new Vector2(left + 82 - 960, 540 - (top + 80));
                portrait.Show(AiSetup.SeatAvatar(seat), deckObj);
                if (seat == 0) portrait.Frame(AiSetup.Border);

                const float cx = left + 254, w = 190;
                SetupText(text, "Seat" + i + "Place", AiSetup.SeatPlaces[seat], 17, SetupTeal, Theme.Font, cx, top + 30, w, 26, 0.9f);
                var name = SetupText(text, "Seat" + i + "Name", "", 26, SetupCream, CinzelMedium, cx, top + 62, w, 36, 0.9f);
                FitLine(name, AiSetup.SeatName(seat), 26, 15, w, controls);
                var level = SetupText(text, "Seat" + i + "Difficulty", "", 18, SetupTeal, Theme.Font, cx, top + 96, w, 26, 0.9f);
                var deckLine = SetupText(text, "Seat" + i + "Deck", "", 16, Theme.Text, Theme.Font, cx, top + 124, w, 24, 0.9f);
                Action refresh = () => level.text = AiSetup.Label(AiSetup.SeatProfile(seat)) + " difficulty";
                refresh();
                FitLine(deckLine, deckObj != null ? DisplayName(deckObj.Value<string>("name")) : "A matched deck", 16, 12, w, controls);

                Button diff = null;
                diff = SetupControl(controls, "Seat" + i + "Level", "match/change", left + 16, top + 152, 160, 52, () =>
                {
                    var all = AiSetup.Profiles();
                    int at = all.IndexOf(AiSetup.SeatProfile(seat));
                    AiSetup.SetSeatProfile(seat, all[(at + 1) % all.Count]);
                    refresh();
                    tip.Show(diff, AiSetup.Label(AiSetup.SeatProfile(seat)), AiSetup.Blurb(AiSetup.SeatProfile(seat)), null, null, Tooltip.Side.Left, 320);
                }, "Difficulty", 19, MenuKit.Neutral);
                tip.Attach(diff, () => AiSetup.Label(AiSetup.SeatProfile(seat)) + " difficulty",
                           () => AiSetup.Blurb(AiSetup.SeatProfile(seat)) + "\n\nClick for the next difficulty.", null, null, Tooltip.Side.Left, 320);
                SetupControl(controls, "Seat" + i + "DeckButton", "match/edit", left + 184, top + 152, 160, 52,
                    () => OpenOpponentList(OpenBattleSetup, AiSetup.SeatName(seat), id => { AiSetup.SetSeatDeck(seat, id); OpenBattleSetup(); }),
                    "Deck", 19, MenuKit.Teal);
            }
        }

        /// <summary>The Commander deck picked for a four-player seat, or null for a random one.</summary>
        JObject SeatDeckObject(int seat)
        {
            var d = Find(AiSetup.SeatDeck(seat));
            return d != null && !IsConstructed(d) ? d : null;
        }

        /// <summary>A tall banner: the mask, the picture inside it and the rim over both. Returns the picture.</summary>
        static RawImage Banner(RectTransform art, string name, float x, string rimKey, Color fallbackRim)
        {
            var mask = SetupImage(art, name, "match/banner_mask", x, 184, 360, 704, SetupInk);
            mask.raycastTarget = true;     // keeps clicks inside the window
            if (mask.sprite != null) mask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            else mask.gameObject.AddComponent<RectMask2D>();
            var back = UIKit.Panel("Back", mask.transform, SetupInk);
            back.raycastTarget = false;
            back.rectTransform.Fill();
            // the picture's window: 12, 65, 336 x 448 inside the banner
            var window = UIKit.Rect("Picture", mask.transform);
            window.Place(12 + 168 - 180, 352 - 65 - 224, 336, 448);
            var pic = MenuKit.Art("Art", window);
            pic.rectTransform.Place(0, 0, 336, 448);

            var rim = SetupImage(art, name + "Rim", rimKey, x, 184, 360, 704, Color.clear);
            if (rim.sprite == null)
            {
                UnityEngine.Object.Destroy(rim.gameObject);
                var frame = UIKit.Sliced(name + "Rim", art, "frame", fallbackRim);
                frame.fillCenter = false;
                frame.raycastTarget = false;
                At(frame.rectTransform, x, 184, 360, 704);
            }
            return pic;
        }

        // ================================================================== the battlefield

        void BattlefieldPicker(RectTransform art, RectTransform fx, RectTransform text, RectTransform controls)
        {
            SetupImage(art, "Header", "match/header", 510, 155, 900, 42, Color.clear);
            SetupText(text, "BattlefieldLabel", "Battlefield", 25, SetupGold, CinzelMedium, 960, 176, 400, 36, 0f);

            // the picture of the chosen battlefield, clipped by the mask, with the frame over it
            var mask = SetupImage(art, "Field", "match/field_mask", 472, 206, 976, 556, SetupInk);
            mask.raycastTarget = true;     // hover: the battlefield's description
            if (mask.sprite != null) mask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            else mask.gameObject.AddComponent<RectMask2D>();
            var back = UIKit.Panel("Back", mask.transform, SetupInk);
            back.raycastTarget = false;
            back.rectTransform.Fill();
            var hero = MenuKit.Art("Art", mask.transform);
            hero.rectTransform.Place(0, 0, 960, 540);     // 480, 214 on the reference
            var frame = SetupImage(art, "FieldFrame", "match/field", 472, 206, 976, 556, Color.clear);
            if (frame.sprite == null)
            {
                UnityEngine.Object.Destroy(frame.gameObject);
                var f = UIKit.Sliced("FieldFrame", art, "frame", Theme.Brass);
                f.fillCenter = false;
                f.raycastTarget = false;
                At(f.rectTransform, 472, 206, 976, 556);
            }
            var fieldName = SetupText(text, "FieldName", "", 34, SetupCream, CinzelMedium, 960, 707, 900, 48, 1f);
            tip.Attach(mask, () => Playmats.Current.Name, () => FieldBlurb(Playmats.Current), null, null, Tooltip.Side.Below, 420);

            // the strip: five battlefields from the full list, arrows to scroll it
            var all = Playmats.All;
            int maxFirst = Mathf.Max(0, all.Length - StripSlots);
            stripFirst = Mathf.Clamp(Playmats.CurrentIndex - StripSlots / 2, 0, maxFirst);
            var pictures = new RawImage[StripSlots];
            var hits = new Button[StripSlots];
            var selected = SetupImage(fx, "Selected", "match/selected", 506, 780, 172, 104, Color.clear);
            if (selected.sprite == null)
            {
                UnityEngine.Object.Destroy(selected.gameObject);
                selected = UIKit.Sliced("Selected", fx, "frame", Theme.Brass);
                selected.fillCenter = false;
                selected.raycastTarget = false;
            }
            Button prev = null, next = null;

            Action refresh = () =>
            {
                var cur = Playmats.Current;
                MenuKit.Cover(hero, FieldPicture(cur));
                fieldName.text = cur.Name;
                for (int i = 0; i < StripSlots; i++)
                {
                    int index = stripFirst + i;
                    bool shown = index < all.Length;
                    pictures[i].gameObject.SetActive(shown);
                    hits[i].gameObject.SetActive(shown);
                    if (shown) MenuKit.Cover(pictures[i], Playmats.Thumbnail(all[index]) ?? FieldPicture(all[index]));
                }
                int at = Playmats.CurrentIndex - stripFirst;
                selected.gameObject.SetActive(at >= 0 && at < StripSlots);
                At(selected.rectTransform, 506 + 184 * Mathf.Clamp(at, 0, StripSlots - 1), 780, 172, 104);
                prev.interactable = stripFirst > 0;
                next.interactable = stripFirst < maxFirst;
            };

            for (int i = 0; i < StripSlots; i++)
            {
                int slot = i;
                var pic = MenuKit.Art("Field" + i, art);
                At(pic.rectTransform, 512 + 184 * i, 787, 160, 90);
                pictures[i] = pic;
                var hit = SetupControl(controls, "FieldChoice" + i, null, 512 + 184 * i, 787, 160, 90, () =>
                {
                    Playmats.Select(stripFirst + slot);
                    refresh();
                });
                var feel = hit.GetComponent<SetupFeel>();
                feel.Art = pic;
                feel.Squash = false;
                tip.Attach(hit, () => all[Mathf.Min(stripFirst + slot, all.Length - 1)].Name,
                           () => FieldBlurb(all[Mathf.Min(stripFirst + slot, all.Length - 1)]), null, null, Tooltip.Side.Above, 380);
                feel.Focused = on => { if (on) tip.Show(hit, all[Mathf.Min(stripFirst + slot, all.Length - 1)].Name,
                                                         FieldBlurb(all[Mathf.Min(stripFirst + slot, all.Length - 1)]), null, null, Tooltip.Side.Above, 380);
                                       else tip.Hide(hit); };
                hits[i] = hit;
            }
            prev = SetupControl(controls, "Previous", "match/next", 464, 792, 44, 80, () => { stripFirst = Mathf.Max(0, stripFirst - 1); refresh(); });
            prev.transform.Find("Art").localScale = new Vector3(-1, 1, 1);   // the same arrow, mirrored
            next = SetupControl(controls, "Next", "match/next", 1412, 792, 44, 80, () => { stripFirst = Mathf.Min(maxFirst, stripFirst + 1); refresh(); });
            if (all.Length <= StripSlots)
            {
                prev.gameObject.SetActive(false);
                next.gameObject.SetActive(false);
            }
            refresh();
        }

        /// <summary>The big picture of a battlefield: the whole painting for a painted board, the thumbnail for a 3D one.</summary>
        static Texture FieldPicture(Playmats.Option o)
        {
            if (o.Kind == Playmats.Kind.Image)
            {
                var painting = Skin.Texture("Playmats/" + o.Id);
                if (painting != null) return painting;
            }
            return Playmats.Thumbnail(o);
        }

        static string FieldBlurb(Playmats.Option o)
        {
            return o.Blurb + (o.Kind == Playmats.Kind.Board3D ? "\n\n<color=#78E4D8>3D board with its own lighting.</color>"
                                                               : "\n\n<color=#78E4D8>Painted board.</color>");
        }

        // ================================================================== building blocks

        /// <summary>Places a rect by its top-left corner on the 1920 x 1080 reference (y down).</summary>
        static RectTransform At(RectTransform rt, float x, float y, float w, float h)
        {
            return rt.Place(x + w / 2 - 960, 540 - y - h / 2, w, h);
        }

        static readonly Dictionary<string, Sprite> setupSprites = new Dictionary<string, Sprite>();

        /// <summary>The picture for an art key as a full-rect sprite (masks need the whole rectangle), or null.</summary>
        static Sprite SetupSprite(string key)
        {
            Sprite s;
            if (setupSprites.TryGetValue(key, out s) && s != null) return s;
            var t = ArtSlots.Texture(key);
            if (t == null) return null;
            t.wrapMode = TextureWrapMode.Clamp;
            s = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect);
            setupSprites[key] = s;
            return s;
        }

        /// <summary>An image showing an art key (a plain panel in <paramref name="fallback"/> when the art is missing).</summary>
        static Image SetupImage(Transform parent, string name, string key, float x, float y, float w, float h, Color fallback)
        {
            var sprite = SetupSprite(key);
            var img = UIKit.Panel(name, parent, sprite != null ? Color.white : fallback, sprite);
            img.raycastTarget = false;
            At(img.rectTransform, x, y, w, h);
            return img;
        }

        /// <summary>A line of text centred on (cx, cy) of the reference.</summary>
        static Text SetupText(Transform parent, string name, string value, int size, Color color, Font font,
                              float cx, float cy, float w, float h, float shadow)
        {
            var t = UIKit.Label(name, parent, value, size, color);
            t.font = font;
            t.supportRichText = false;
            t.rectTransform.Place(cx - 960, 540 - cy, w, h);
            if (shadow > 0) MenuKit.Shadowed(t, shadow);
            return t;
        }

        /// <summary>A clickable plate: the click target on the root, its art and its label on their own layers.</summary>
        static Button SetupControl(Transform parent, string name, string key, float x, float y, float w, float h, Action onClick,
                                   string label = null, int size = 22, Color? fallback = null)
        {
            var root = UIKit.Rect(name, parent);
            At(root, x, y, w, h);
            var hit = root.gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0.001f);
            var btn = root.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.targetGraphic = hit;
            if (onClick != null) btn.onClick.AddListener(() => onClick());
            var feel = root.gameObject.AddComponent<SetupFeel>();

            var artLayer = UIKit.Rect("Art", root).Fill();
            if (key != null)
            {
                var sprite = SetupSprite(key);
                Image plate;
                if (sprite != null) plate = UIKit.Panel("Plate", artLayer, Color.white, sprite);
                else
                {
                    plate = UIKit.Sliced("Plate", artLayer, "button", fallback ?? MenuKit.Neutral);
                    if (fallback == null) plate.color = new Color(1, 1, 1, 0.6f);
                }
                plate.raycastTarget = false;
                plate.rectTransform.Fill();
                feel.Art = plate;
            }
            if (label != null)
            {
                var textLayer = UIKit.Rect("Text", root).Fill();
                var t = UIKit.Label("Label", textLayer, label, size, MenuKit.PlateText);
                t.font = CinzelMedium;
                t.rectTransform.Fill();
                MenuKit.Shadowed(t, 0.9f);
                feel.Label = t;
            }
            return btn;
        }

        /// <summary>Sets a one-line text at the largest size from max down to min that fits the width; if even the
        /// smallest is too wide, cuts it with "..." and shows the whole text on hover.</summary>
        void FitLine(Text t, string full, int max, int min, float width, Transform hoverParent)
        {
            full = full ?? "";
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.resizeTextForBestFit = false;
            int size = max;
            while (size > min && LineWidth(t, full, size) > width) size--;
            t.fontSize = size;
            t.text = full;
            if (LineWidth(t, full, size) <= width) return;
            string cut = full;
            while (cut.Length > 1 && LineWidth(t, cut.TrimEnd() + "...", size) > width) cut = cut.Substring(0, cut.Length - 1);
            t.text = cut.TrimEnd() + "...";
            var hover = UIKit.Panel(t.name + "Whole", hoverParent, new Color(0, 0, 0, 0.001f));
            hover.rectTransform.Place(t.rectTransform.anchoredPosition.x, t.rectTransform.anchoredPosition.y, width, t.rectTransform.sizeDelta.y);
            tip.Attach(hover, null, () => full, null, null, Tooltip.Side.Above, 380);
        }

        static float LineWidth(Text t, string s, int size)
        {
            var settings = t.GetGenerationSettings(Vector2.zero);
            settings.fontSize = size;
            settings.resizeTextForBestFit = false;
            float ppu = t.pixelsPerUnit > 0 ? t.pixelsPerUnit : 1f;
            return t.cachedTextGeneratorForLayout.GetPreferredWidth(s, settings) / ppu;
        }
    }

    /// <summary>How the battle setup's plates answer the mouse and keyboard: 12% brighter under the pointer or
    /// keyboard focus, 97% size while pressed, 45% brightness while disabled.</summary>
    public class SetupFeel : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler,
                             ISelectHandler, IDeselectHandler
    {
        public Graphic Art;
        public Text Label;
        public bool Squash = true;
        public Action<bool> Focused;

        static Shader shader;
        static bool shaderTried;
        Material material;
        Selectable selectable;
        Color labelColor;
        bool over, down, focused, started;
        float bright = -1f;

        void Start()
        {
            selectable = GetComponent<Selectable>();
            if (!shaderTried)
            {
                shaderTried = true;
                shader = Resources.Load<Shader>("Shaders/UIBrighten");
            }
            if (Art != null && shader != null && shader.isSupported)
            {
                material = new Material(shader);
                Art.material = material;
            }
            if (Label != null) labelColor = Label.color;
            started = true;
        }

        void OnDestroy() { if (material != null) Destroy(material); }
        void OnDisable() { over = down = false; transform.localScale = Vector3.one; }

        public void OnPointerEnter(PointerEventData e) { over = true; }
        public void OnPointerExit(PointerEventData e) { over = false; down = false; }
        public void OnPointerDown(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left) down = true; }
        public void OnPointerUp(PointerEventData e) { down = false; }

        // a click selects the button too; only keyboard focus (arrow keys, a pad) counts as focus here
        public void OnSelect(BaseEventData e)
        {
            focused = !(e is PointerEventData);
            if (focused && Focused != null) Focused(true);
        }

        public void OnDeselect(BaseEventData e)
        {
            if (focused && Focused != null) Focused(false);
            focused = false;
        }

        void Update()
        {
            if (!started) return;
            bool live = selectable == null || selectable.IsInteractable();
            float b = !live ? 0.45f : (over || focused) ? 1.12f : 1f;
            if (!Mathf.Approximately(b, bright))
            {
                bright = b;
                if (material != null) material.SetFloat("_Brightness", b);
                else if (Art != null)
                {
                    float v = Mathf.Min(1f, b);
                    Art.color = new Color(v, v, v, Art.color.a);
                }
                if (Label != null)
                {
                    float v = live ? 1f : 0.45f;
                    Label.color = new Color(labelColor.r * v, labelColor.g * v, labelColor.b * v, labelColor.a);
                }
            }
            float target = Squash && live && down && over ? 0.97f : 1f;
            float now = transform.localScale.x;
            if (now == target) return;      // at rest: setting the same scale would still have the canvas rebuild it
            float s = Mathf.Lerp(now, target, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 28f));
            if (Mathf.Abs(s - target) < 0.0005f) s = target;
            transform.localScale = new Vector3(s, s, 1f);
        }
    }
}
