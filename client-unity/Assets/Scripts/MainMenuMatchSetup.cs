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
//
// Step 2.7 (2.4 B and 2.5): the deck's portrait fills your banner with the live deck box (244) over it at (128, 398);
// the selected battlefield carries a check (Art/play_setup/check) and the painting a shade under its name
// (field-shade); four-player seats sit on their own plate (seat, or ranked-seat with the orbit, helmet and table
// diagram for a ranked seat still unassigned); a ranked duel's banner shows the sky, orbit and helmet. Ranked shows
// your rank top left and how opponents are found top right. The band y 891-947 holds one line: the reason Start is
// off, a casual warning, or a ranked game's BP rule. Start stays at (780, 947). Opponents of a ranked game are
// assigned only when Start is pressed. The seats arrive from 28 px to the right (360 ms each, 55 ms apart) while
// their buttons stay still; reduced motion places them at once.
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
        /// <summary>The Watch AI vs AI window is open: its start, like battle setup's, can't be closed under it.</summary>
        bool watchOpen;

        /// <summary>Forgets what the battle setup was opened for: not ranked, two players.</summary>
        /// <summary>Battle setup was opened from a format queue (Standard Play...): its format ("Standard", ...,
        /// "Commander") and the queue's id, for Recently Played. Null otherwise.</summary>
        static string playFormat, playFormatQueue;

        /// <summary>Why a deck can't play in a format queue, or null. A 60-card deck's legality comes with it in the
        /// deck list (per queue format); Commander Play goes by the deck's own Commander problem.</summary>
        static string FormatProblem(JObject d, string format)
        {
            if (d == null || format == null) return null;
            if (format == "Commander") return IsConstructed(d) ? "it's a 60-card deck." : Problem(d);
            if (!IsConstructed(d)) return "it's a Commander deck.";
            var legality = d["legality"] as JObject;
            if (legality == null) return null;          // not told: the engine checks at the start
            string p = legality.Value<string>(format);
            return string.IsNullOrEmpty(p) ? null : p.Replace("\n\n", " ").Replace("\n", ", ");
        }

        static void ForgetSetup()
        {
            Ranked.Pending = null;
            playFormat = playFormatQueue = null;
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

        /// <summary>The Play menu queue battle setup was opened for (its name heads the rules line), or null.</summary>
        string setupQueueName;
        /// <summary>The window's parts that the frame clock moves: the seats arriving, the field fading in, a seat's
        /// brightening, the Start veil and a refused start's way back to ready.</summary>
        readonly List<SetupMotion> setupMotion = new List<SetupMotion>();
        Image startVeil;
        float startVeilT = -1f, retryAt = -1f;
        /// <summary>A picker over battle setup (a seat's deck list): Esc and Back close only it.</summary>
        Action pickerBack;

        void OpenBattleSetup()
        {
            if (decks == null || StartingGame) return;
            bool entering = !setupOpen && pickerBack == null;       // not a return from one of its own pickers
            pickerBack = null;
            ClearOverlay();
            setupOpen = true;
            setupMotion.Clear();
            startVeil = null;
            startVeilT = retryAt = -1f;
            if (entering) SetupInSound();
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
            string pending = Ranked.Pending;        // the ranked queue asked for, even when the deck no longer fits it
            int ais = fourPlayer ? 3 : 1;
            string game = sixty ? "60 cards  ·  20 life" : "100 cards  ·  40 life";
            string head = pending != null ? Ranked.LadderName(pending) + " Ranked" + (sixty || pending == Ranked.Commander ? "" : "  ·  Commander")
                        : setupQueueName ?? (fourPlayer ? "Commander Free-for-All" : sixty ? "60-card Duel" : "Commander Duel");
            // ranked and the format queues match you with players (the player-like bots): no AI is named
            bool matched = pending != null || (playFormat != null && !fourPlayer);
            SetupText(text, "Facts", head + "  ·  " + game + "  ·  " + ais + (matched ? (ais == 1 ? " opponent" : " opponents") : ais == 1 ? " AI opponent" : " AI opponents"),
                25, SetupGold, Theme.Font, 960, 117, 1180, 36, 0.9f);
            var close = SetupControl(controls, "Close", null, 1844 - 28, 64 - 28, 56, 56, CancelSetup);
            var x = ArtSlots.Icon("Icon", close.transform.Find("Art"), "close", SetupCream, 30);
            x.anchoredPosition = Vector2.zero;
            close.GetComponent<SetupFeel>().Art = x.GetComponent<Graphic>();

            // ---- ranked: your rank (top left) and how the opponents are found (top right)
            if (pending != null) RankGroup(art, text, pending);
            if (matched) OpponentSummary(text, "Automatic Matching",
                ais == 1 ? "Start Game finds your opponent." : "Start Game finds all three opponents.");
            else if (fourPlayer) OpponentSummary(text, "Choose Your Opponents", "Set each AI's difficulty and deck.");

            // ---- the two banners
            DeckBanner(art, text, controls, yours);
            if (ladder != null) RankedOpponents(art, text, controls, ladder);
            else if (pending != null) RankedOpponents(art, text, controls, pending);    // blocked below: the deck doesn't fit
            else if (playFormat != null && !fourPlayer) RankedOpponents(art, text, controls, sixty ? Ranked.Constructed : Ranked.Commander, true);
            else if (fourPlayer) FourSeatPanel(art, text, controls);
            else OpponentBanner(art, text, controls, yours, sixty);

            // ---- the battlefield: its picture, name and the strip of choices
            BattlefieldPicker(art, fx, text, controls);

            // ---- the band over Start (y 891-947): one line, the blocker, a casual warning, or a ranked game's rule
            startStatus = SetupText(text, "StartStatus", "", 22, Theme.Aether, Theme.Font, 960, 919, 1100, 52, 0.9f);
            startStatus.horizontalOverflow = HorizontalWrapMode.Wrap;
            startStatus.resizeTextForBestFit = true;
            startStatus.resizeTextMinSize = 15;
            startStatus.resizeTextMaxSize = 22;
            SetupControl(controls, "Cancel", null, 150, 963, 200, 48, CancelSetup, "\u2039 Cancel", 22);
            startBtn = SetupControl(controls, "Start", "home/play", 780, 947, 360, 112, StartGame, "Start Game", 30, MenuKit.Teal);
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
            else if (ladder != null)
            {
                string rule = Ranked.RulesLine(ladder);
                startStatus.text = char.ToUpperInvariant(rule[0]) + rule.Substring(1);
                startStatus.color = SetupGold;
            }
            else if (playFormat != null)
            {
                startStatus.text = "Both decks follow " + playFormat + "'s rules.";
                startStatus.color = SetupGold;
            }
            // the start veil (190 ms when a start is accepted): freezes every control under it until the engine answers
            startVeil = UIKit.Panel("StartVeil", root, new Color(0.02f, 0.03f, 0.07f, 0f));
            startVeil.rectTransform.Fill();
            startVeil.raycastTarget = true;
            startVeil.gameObject.SetActive(false);
        }

        /// <summary>Cancel, Close, the veil around the window and Esc: the window goes with what it was set up for
        /// (CloseOverlay). Opened from the Play menu, the Play menu stands again as it was, without passing Home.
        /// Nothing happens while a start is on its way (the engine's answer decides).</summary>
        void CancelSetup()
        {
            if (StartingGame) return;
            SetupCancelSound();
            CloseOverlay();
        }

        /// <summary>Your rank on the ladder (70, 71, 360 x 96): the 64 px emblem, YOUR RANK and its title.</summary>
        void RankGroup(RectTransform art, RectTransform text, string ladder)
        {
            var group = UIKit.Rect("RankGroup", art);
            At(group, 70, 71, 360, 96);
            var e = RankArt.Emblem("RankEmblem", group, ladder, 64);
            e.anchoredPosition = new Vector2(-180 + 94, 0);
            SetupText(text, "RankCaption", "YOUR RANK", 17, SetupCream, Theme.FontMedium, 70 + 142 + 110, 71 + 32, 220, 24, 0.8f).alignment = TextAnchor.MiddleLeft;
            var t = SetupText(text, "RankTitle", Ranked.Title(ladder), 28, SetupGold, CinzelMedium, 70 + 142 + 110, 71 + 60, 220, 36, 0.9f);
            t.alignment = TextAnchor.MiddleLeft;
        }

        /// <summary>Over the opponents (1462, 74, 416 x 95): how they are chosen.</summary>
        void OpponentSummary(RectTransform text, string title, string line)
        {
            SetupText(text, "OpponentSummary", title, 24, SetupTeal, CinzelMedium, 1670, 74 + 32, 416, 34, 0.9f);
            SetupText(text, "OpponentSummaryLine", line, 19, SetupCream, Theme.Font, 1670, 74 + 67, 416, 28, 0.9f);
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
            if (!IsMine(yours)) return "That deck isn't yours to play. Pick one of your own.";
            if (Ranked.Pending != null && RankedLadderFor(yours) == null)
                return Ranked.LadderName(Ranked.Pending) + " Ranked needs " + (Ranked.Pending == Ranked.Constructed ? "a 60-card deck." : "a Commander deck.") + " Change Deck to pick one.";
            if (RankedLadderFor(yours) != null && Problem(yours) != null) return "Ranked needs a deck that follows its format's rules: " + Problem(yours);
            if (playFormat != null && Ranked.Pending == null && FormatProblem(yours, playFormat) != null)
                return (playFormat == "Commander" ? "Commander Play needs a deck that follows Commander's rules: " : "This deck isn't legal in " + playFormat + ": ")
                       + FormatProblem(yours, playFormat) + " Change Deck to pick another.";
            if (fourPlayer && Ranked.Pending == null)
                for (int seat = 0; seat < AiSetup.FourSeats; seat++)
                {
                    // an AI's deck picked by id must still be there; a random one is always fine
                    string id = AiSetup.SeatDeck(seat);
                    if (!string.IsNullOrEmpty(id) && SeatDeckObject(seat) == null)
                        return "The deck picked for the AI " + AiSetup.SeatPlaces[seat].ToLowerInvariant() + " is gone. Pick another, or a random one.";
                }
            if (fourPlayer) return sixty ? "Four-Player Commander needs a Commander deck. Pick one on the Decks page." : null;
            if (OppMode == Opponent.Chosen && OppDeck(sixty) == null && RankedLadderFor(yours) == null && playFormat == null) return "Pick a deck for the AI to start.";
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
                // 2.4 B: the deck's portrait fills the window, the live box (244) stands over its lower half at
                // (128, 398) on the screen, and a soft shade under it keeps the box readable
                var window = pic.transform.parent;
                var shade = UIKit.Panel("BoxShade", window, new Color(0, 0, 0, 0.5f), Skin.Sprite("glow"));
                shade.raycastTarget = false;
                shade.rectTransform.Place(0, 224 - (398 + 122 - 249), 300, 300);
                var preview = UIKit.Rect("DeckPreview", window);
                preview.Place(0, 224 - (398 + 122 - 249), 244, 244);
                var hit = preview.gameObject.AddComponent<Image>();
                hit.color = new Color(0, 0, 0, 0.001f);
                DeckBoxView.Attach(preview, preview, 0, 0, 244, card, yours.Value<string>("artSet"));
                PanelLidSound(preview, "Setup" + yours.Value<string>("id"));
            }
            SetupText(text, "YourDeckLabel", "Your Deck", 24, Theme.Brass, CinzelMedium, 250, 222, 312, 34, 0f);
            var name = SetupText(text, "DeckName", "", 30, SetupCream, CinzelMedium, 250, 693, 312, 42, 0.9f);
            FitLine(name, yours != null ? DisplayName(yours.Value<string>("name")) : "No deck yet", 30, 16, 312, controls);
            var sub = SetupText(text, "DeckLine", yours != null ? (IsConstructed(yours) ? "60 cards" : "Commander  ·  100 cards") : "Pick your starter deck on the Decks page", 23, SetupGold, Theme.Font, 250, 740, 312, 30, 0.9f);
            FitLine(sub, sub.text, 23, 15, 312, controls);
            if (yours != null)
            {
                var gems = MenuKit.Gems(text, yours.Value<string>("colors"), 0, 0, 22);
                gems.anchoredPosition = new Vector2(250 - 960, 540 - 772);
            }
            SetupControl(controls, "ChangeDeck", "match/change", 116, 800, 268, 60, () =>
            {
                if (StartingGame) return;
                // from the Play menu: back to its deck choice, the queue kept; otherwise the Decks page
                if (setupFromBlade) { InspectSound(); CloseOverlay(); return; }
                CloseOverlay();
                ShowPage(Page.Decks);
            }, "Change Deck", 22, MenuKit.Neutral);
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
            SetupControl(controls, "EditOpponent", "match/edit", 1536, 800, 268, 60, () =>
            {
                if (StartingGame) return;
                InspectSound();
                setupFromBlade = false;         // the AI Opponent page's own Play comes back to setup
                CloseOverlay();
                ShowPage(Page.Opponent);
            }, "Edit Opponent", 22, MenuKit.Teal);
        }

        /// <summary>A ranked game: the opponents are found when Start is pressed, among the ranked players near your
        /// rank (RankedBots). Until then each is a silver helmet in an orbit: one banner with the sky for a duel, three
        /// ranked seats for Four-Player with the table diagram of where each sits. Nothing to set up, no tab stops.</summary>
        void RankedOpponents(RectTransform art, RectTransform text, RectTransform controls, string ladder, bool casual = false)
        {
            int seats = Ranked.SeatsOf(ladder) - 1;
            if (seats <= 1)
            {
                var pic = Banner(art, "Opponent", 1490, "match/opponent", SetupTeal);
                var sky = ArtSlots.Texture("play_ranked/sky");
                if (sky != null) { pic.texture = sky; pic.color = Color.white; pic.uvRect = new Rect(0, 0, 1, 1); }
                else MenuKit.Cover(pic, ArtSlots.Texture("match/mage"), 1f, 0.7f);
                var window = pic.transform.parent;
                Orbit(window, "Medallion", 240, 0, 14);     // local (60, 155) in the banner
                SetupText(text, "OpponentLabel", "Opponent", 24, SetupTeal, CinzelMedium, 1670, 222, 312, 34, 0f);
                var name = SetupText(text, "OpponentName", "", 30, SetupCream, CinzelMedium, 1670, 693, 312, 42, 0.9f);
                FitLine(name, casual ? "Player" : "Ranked Player", 30, 16, 312, controls);
                var line = SetupText(text, "RankedMatch", "", 21, SetupTeal, Theme.Font, 1670, 740, 312, 30, 0.9f);
                FitLine(line, casual ? "Matching favors players near your level" : Ranked.IsUnranked(ladder) ? "Matching favors players starting the season" : "Matching favors a similar rank", 21, 14, 312, controls);
                var when = SetupText(text, "RankedWhen", "Your opponent is revealed when the game starts.", 19, Theme.Text, Theme.Font, 1670, 793, 312, 56, 0.9f);
                when.horizontalOverflow = HorizontalWrapMode.Wrap;
                return;
            }
            string[] diagrams = { "play_ranked/left", "play_ranked/across", "play_ranked/right" };
            for (int i = 0; i < seats && i < AiSetup.FourSeats; i++)
            {
                float top = 184 + i * 242;
                var seat = SeatPlate(art, "Seat" + i, "play_ranked/ranked-seat", top, i);
                seat.Visual.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0.001f);    // keeps clicks inside the window
                Orbit(seat.Visual, "Seat" + i + "Portrait", 118, 23 + 59 - 180, 110 - (51 + 59));
                MenuEase.Art("Diagram", seat.Visual, diagrams[i], Color.white, 179 + 63 - 180, 110 - (114 + 38), 126, 76);
                var place = SetupText(seat.Visual, "Seat" + i + "Place", AiSetup.SeatPlaces[i].ToUpperInvariant(), 17, SetupCream, Theme.FontMedium, 0, 0, 200, 24, 0.8f);
                place.rectTransform.Place(242 - 180, 110 - 47, 200, 24);
                var name = SetupText(seat.Visual, "Seat" + i + "Name", "Ranked Player", 26, SetupCream, CinzelMedium, 0, 0, 200, 34, 0.9f);
                name.rectTransform.Place(242 - 180, 110 - 85, 200, 34);
            }
        }

        /// <summary>The silver ranked medallion: the orbit with the helmet (icon/avatar) at 58% of it, centred on
        /// (x, y) of its parent.</summary>
        static void Orbit(Transform parent, string name, float size, float x, float y)
        {
            var root = UIKit.Rect(name, parent);
            root.Place(x, y, size, size);
            var orbit = MenuEase.Art("Orbit", root, "play_ranked/orbit", Color.white, 0, 0, size, size);
            if (orbit == null)
            {
                var ring = UIKit.Panel("Orbit", root, new Color(0.7f, 0.78f, 0.9f, 0.5f), Skin.Sprite("orb_ring"));
                ring.raycastTarget = false;
                ring.rectTransform.Fill();
            }
            var helmet = ArtSlots.Icon("Helmet", root, "avatar", Color.white, size * 0.58f);
            helmet.anchoredPosition = Vector2.zero;
            foreach (var g in root.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
        }

        /// <summary>A seat's plate in the right column (1490, 184 / 426 / 668, 360 x 220): the art on a moving layer
        /// (Visual) that arrives from the right, while the seat's buttons, built on the window's control layer, stay
        /// where they are. Returns both.</summary>
        SeatParts SeatPlate(RectTransform art, string name, string key, float top, int index)
        {
            var visual = UIKit.Rect(name, art);
            At(visual, 1490, top, 360, 220);
            var plate = MenuEase.Art("Plate", visual, key, Color.white, 0, 0, 360, 220);
            if (plate == null)
            {
                var back = UIKit.Panel("Plate", visual, new Color(SetupInk.r, SetupInk.g, SetupInk.b, 0.92f));
                back.raycastTarget = false;
                back.rectTransform.Fill();
                var rim = UIKit.Sliced("Rim", visual, "frame", SetupTeal);
                rim.fillCenter = false;
                rim.raycastTarget = false;
                rim.rectTransform.Fill();
            }
            var group = visual.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = true;
            var arrive = visual.gameObject.AddComponent<SetupMotion>();
            arrive.Arrive(visual.anchoredPosition, index * 0.055f);
            arrive.Sweep(0.18f + index * 0.055f);       // every seat's light is gone by 580 ms
            setupMotion.Add(arrive);
            return new SeatParts { Visual = visual, Motion = arrive };
        }

        struct SeatParts { public RectTransform Visual; public SetupMotion Motion; }

        /// <summary>Four-player Commander: the three AI seats, stacked where the opponent's banner stands, in seat
        /// order (left, across, right). Each shows its portrait (118 at 23, 19), where it sits, its name, difficulty
        /// and deck (x 247; y 26, 59, 92, 122), with Difficulty and Deck under them (16 and 184, 152; 160 x 52).
        /// Actions are by seat index, never by name: two AIs with one name stay two seats.</summary>
        void FourSeatPanel(RectTransform art, RectTransform text, RectTransform controls)
        {
            const float left = 1490;
            for (int i = 0; i < AiSetup.FourSeats; i++)
            {
                int seat = i;
                float top = 184 + i * 242;
                var parts = SeatPlate(art, "Seat" + i, "play_setup/seat", top, i);
                var v = parts.Visual;
                v.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0.001f);    // keeps clicks inside the window

                var deckObj = SeatDeckObject(seat);
                var portrait = new AiPortrait(v, 118, "Seat" + i + "Portrait");
                portrait.Root.anchoredPosition = new Vector2(23 + 59 - 180, 110 - (19 + 59));
                portrait.Show(AiSetup.SeatAvatar(seat), deckObj);
                if (seat == 0) portrait.Frame(AiSetup.Border);

                const float cx = 247 - 180, w = 200;
                Func<string, int, Color, Font, float, float, Text> line = (n, size, c, f, y, h) =>
                {
                    var t = SetupText(v, n, "", size, c, f, 0, 0, w, h, 0.9f);
                    t.rectTransform.Place(cx, 110 - y, w, h);
                    return t;
                };
                line("Seat" + i + "Place", 17, SetupTeal, Theme.FontMedium, 26, 24).text = AiSetup.SeatPlaces[seat].ToUpperInvariant();
                var name = line("Seat" + i + "Name", 26, SetupCream, CinzelMedium, 59, 36);
                FitLine(name, AiSetup.SeatName(seat), 26, 15, w, controls);
                var level = line("Seat" + i + "Difficulty", 19, SetupTeal, Theme.Font, 92, 26);
                var deckLine = line("Seat" + i + "Deck", 18, SetupCream, Theme.Font, 122, 26);
                Action refresh = () => level.text = AiSetup.Label(AiSetup.SeatProfile(seat));
                refresh();
                string seatDeck = AiSetup.SeatDeck(seat);
                FitLine(deckLine, deckObj != null ? DisplayName(deckObj.Value<string>("name"))
                        : !string.IsNullOrEmpty(seatDeck) ? "Deck no longer available" : "Random deck", 18, 12, w, controls);

                Button diff = null;
                var touched = parts.Motion;
                diff = SetupControl(controls, "Seat" + i + "Level", "match/change", left + 16, top + 152, 160, 52, () =>
                {
                    if (StartingGame) return;
                    var all = AiSetup.Profiles();
                    int at = all.IndexOf(AiSetup.SeatProfile(seat));
                    AiSetup.SetSeatProfile(seat, all[(at + 1) % all.Count]);
                    refresh();
                    SeatDifficultySound();
                    touched.Brighten();         // 185 ms: only this seat
                    tip.Show(diff, AiSetup.Label(AiSetup.SeatProfile(seat)), AiSetup.Blurb(AiSetup.SeatProfile(seat)), null, null, Tooltip.Side.Left, 320);
                }, "Difficulty", 19, MenuKit.Neutral);
                tip.Attach(diff, () => AiSetup.SeatPlaces[seat] + ": " + AiSetup.Label(AiSetup.SeatProfile(seat)) + " difficulty",
                           () => AiSetup.Blurb(AiSetup.SeatProfile(seat)) + "\n\nClick for the next difficulty.", null, null, Tooltip.Side.Left, 320);
                var deckBtn = SetupControl(controls, "Seat" + i + "DeckButton", "match/edit", left + 184, top + 152, 160, 52, () =>
                {
                    if (StartingGame) return;
                    InspectSound();
                    OpenSeatDeckPicker(seat);
                }, "Deck", 19, MenuKit.Teal);
                tip.Attach(deckBtn, () => AiSetup.SeatPlaces[seat] + ": deck", () => deckObj != null ? DisplayName(deckObj.Value<string>("name")) : "A random deck that suits its difficulty",
                           null, null, Tooltip.Side.Left, 320);
            }
        }

        /// <summary>A seat's deck list over battle setup: picking one (or random) sets that seat only; Back or Esc
        /// returns to setup with everything else as it was.</summary>
        void OpenSeatDeckPicker(int seat)
        {
            if (tip != null) tip.Hide();        // a seat's tooltip never outlives the setup under the picker
            Action back = () => { PickerBackSound(); pickerBack = null; OpenBattleSetup(); };
            OpenOpponentList(back, AiSetup.SeatName(seat) + " (" + AiSetup.SeatPlaces[seat].ToLowerInvariant() + ")", id =>
            {
                pickerBack = null;
                AiSetup.SetSeatDeck(seat, id);
                OpenBattleSetup();
            });
            pickerBack = back;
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
            // the shade under the name (960 x 130 at 480, 624), clipped by the painting's mask
            var shadeArt = ArtSlots.Sprite("play_setup/field-shade");
            if (shadeArt != null)
            {
                var shade = UIKit.Panel("FieldShade", mask.transform, Color.white, shadeArt);
                shade.raycastTarget = false;
                shade.rectTransform.Place(0, 278 - (624 - 206) - 65, 960, 130);
            }
            var fade = hero.gameObject.AddComponent<SetupMotion>();
            setupMotion.Add(fade);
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
            // the check over the selected battlefield (160 x 90, over its picture; the selected rim stays)
            var check = SetupImage(fx, "Check", "play_setup/check", 512, 787, 160, 90, Color.clear);
            if (check.sprite == null) UnityEngine.Object.Destroy(check.gameObject);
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
                if (check != null)
                {
                    check.gameObject.SetActive(at >= 0 && at < StripSlots);
                    At(check.rectTransform, 512 + 184 * Mathf.Clamp(at, 0, StripSlots - 1), 787, 160, 90);
                }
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
                    if (StartingGame || stripFirst + slot == Playmats.CurrentIndex) return;
                    Playmats.Select(stripFirst + slot);
                    refresh();
                    FieldChosenSound();
                    fade.FadeIn(0.26f);     // the new painting fades in; the strip holds still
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

    /// <summary>Battle setup's small motions, on unscaled time: a seat plate arriving from 28 px to the right (360 ms
    /// after its delay; only the art moves, its buttons stay put), a seat brightening for 185 ms when its difficulty
    /// changes, and the battlefield's painting fading in (260 ms). Reduced motion skips all three: the end pose at once.</summary>
    public sealed class SetupMotion : MonoBehaviour
    {
        public const float ArriveSeconds = 0.36f, ArriveTravel = 28f, BrightSeconds = 0.185f, SweepEnds = 0.58f;
        Vector2 home;
        bool arriving, hasHome;
        float arriveT = -1f, brightT = -1f, fadeT = -1f, fadeSeconds, sweepT = -1f, sweepFrom;
        Image glint;
        RectTransform sweep;

        /// <summary>Anything still moving.</summary>
        public bool Busy { get { return arriving || brightT >= 0f || fadeT >= 0f || sweepT >= 0f; } }

        /// <summary>The decorative light that crosses a seat's plate once it has arrived: it starts at
        /// <paramref name="from"/> seconds and ends with every seat's at 580 ms (SweepEnds). Purely a picture: no
        /// hit area moves, and reduced motion skips it.</summary>
        public void Sweep(float from)
        {
            if (Settings.ReducedMotion || from >= SweepEnds) return;
            if (sweep == null)
            {
                var clip = UIKit.Rect("SweepClip", transform);
                clip.Fill();
                clip.gameObject.AddComponent<RectMask2D>();
                var band = UIKit.Panel("Sweep", clip, new Color(0.86f, 0.95f, 1f, 0f), Skin.Sprite("glow"));
                band.raycastTarget = false;
                sweep = band.rectTransform;
            }
            sweep.parent.SetAsLastSibling();
            sweepFrom = from;
            sweepT = 0f;
            Pose();
        }

        public void Arrive(Vector2 at, float delay)
        {
            home = at;
            hasHome = true;
            if (Settings.ReducedMotion) return;
            arriving = true;
            arriveT = -delay;
            Pose();
        }

        public void Brighten()
        {
            if (Settings.ReducedMotion) return;
            if (glint == null)
            {
                glint = UIKit.Panel("Glint", transform, new Color(0.75f, 0.95f, 1f, 0f));
                glint.raycastTarget = false;
                glint.rectTransform.Fill();
            }
            glint.transform.SetAsLastSibling();
            brightT = 0f;
        }

        public void FadeIn(float seconds)
        {
            if (Settings.ReducedMotion) return;
            fadeSeconds = seconds;
            fadeT = 0f;
            Pose();
        }

        void Update()
        {
            if (!Busy) return;
            float dt = Time.unscaledDeltaTime;
            if (arriving) arriveT += dt;
            if (brightT >= 0f) brightT += dt;
            if (fadeT >= 0f) fadeT += dt;
            if (sweepT >= 0f) sweepT += dt;
            Pose();
        }

        void OnDisable() { Finish(); }

        /// <summary>Straight to the end pose (the window closing, reduced motion turned on).</summary>
        public void Finish()
        {
            arriving = false;
            brightT = fadeT = sweepT = -1f;
            Pose();
        }

        void Pose()
        {
            var rt = (RectTransform)transform;
            var group = GetComponent<CanvasGroup>();
            if (arriving)
            {
                float u = Mathf.Clamp01(arriveT / ArriveSeconds);
                float e = MenuEase.CubicOut(u);
                rt.anchoredPosition = home + new Vector2(ArriveTravel * (1f - e), 0);
                if (group != null) group.alpha = arriveT < 0f ? 0f : e;
                if (u >= 1f) arriving = false;
            }
            if (!arriving && hasHome) { rt.anchoredPosition = home; hasHome = false; }
            if (!arriving && group != null && group.alpha < 1f) group.alpha = 1f;
            if (glint != null)
            {
                float u = brightT < 0f ? 1f : Mathf.Clamp01(brightT / BrightSeconds);
                var c = glint.color;
                c.a = brightT < 0f ? 0f : 0.16f * Mathf.Sin(Mathf.PI * u);
                glint.color = c;
                if (u >= 1f) brightT = -1f;
            }
            if (sweep != null)
            {
                // the band crosses the plate left to right between sweepFrom and 580 ms, brightest midway
                var size = ((RectTransform)transform).sizeDelta;
                float u = sweepT < sweepFrom ? 0f : Mathf.Clamp01((sweepT - sweepFrom) / (SweepEnds - sweepFrom));
                sweep.Place(-size.x / 2 - 60 + (size.x + 120) * MenuEase.QuadOut(u), 0, 90, size.y);
                var band = sweep.GetComponent<Image>();
                var c = band.color;
                c.a = sweepT < sweepFrom ? 0f : 0.22f * Mathf.Sin(Mathf.PI * u);
                band.color = c;
                if (sweepT >= SweepEnds) { sweepT = -1f; c.a = 0f; band.color = c; }
            }
            var g = GetComponent<Graphic>();
            if (g != null && fadeSeconds > 0f)
            {
                float u = fadeT < 0f ? 1f : Mathf.Clamp01(fadeT / fadeSeconds);
                var c = g.color;
                c.a = MenuEase.QuadOut(u);
                g.color = c;
                if (u >= 1f) fadeT = -1f;
            }
        }
    }
}
