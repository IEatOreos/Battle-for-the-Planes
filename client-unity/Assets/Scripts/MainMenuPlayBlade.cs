// Battle for the Planes - the Play menu: what opens when Play is pressed. It covers the page under the tab bar:
//
//   left    your decks for the chosen queue, in two sections that fold open and shut: My Decks (the decks you
//           built or got as a starter) and Starter Decks (the starter choices). Each deck is a deck box with
//           its art, colors and name. Edit Deck (bottom left) opens the chosen deck in the deck editor.
//   right   three tabs. Find Match: the modes (Ranked, Play, Commander), each with its list of queues. Ranked
//           has Constructed Ranked, Commander Ranked and Four-Player Ranked (Meta/Ranked.cs), with your rank on that
//           ladder under them. Ranked games are against the ranked bots near your rank (Meta/RankedBots.cs).
//           Events: the game's events. Recently Played: the queue and deck of your last games.
//           Play (bottom right) goes to battle setup with the chosen deck.
//
// What works today: Constructed Ranked, Commander Ranked and Four-Player Ranked, Bot Match (60-card decks) and Commander Bot Match
// against the AI opponent, the Commander Duel, 60-card Duel and Random Duel events, the starters and your own
// decks. Everything else (games against other players, drafts...) is listed as it will be, marked SOON, and
// says so when picked.
//
// Emblems and logos are art slots and icons with placeholders (docs/art-slots.md): icon/events, icon/findmatch,
// icon/recent, icon/ranked, icon/play, icon/commander, icon/<event id>-event.
//
// Step 2.7 (the 2.2 A panel and the 2.3 A/A deck selection): the panel is a fixed 400 x 1008 picture
// (Art/play_panel/layers/panel) with its bands from the top: tabs 0-144, modes 144-324, queues 324-812 (Events and
// Recently Played take 144-812), two status lines 812-892 and PLAY. The chosen tab, mode and queue sit on their
// own layers (tab-active, mode-active, queue-active and the filled diamond); hover and keyboard focus have theirs
// (hover, a nine-sliced focus). The deck area lists the decks as tiles on a shelf (Art/play_decks/shelf, chosen
// under the selected one) in five columns from screen (46, 212) to y 972, with a dock along the bottom (48, 974)
// that names the chosen deck and holds the one action beside the reason PLAY is off (Art/play_decks/action).
// A SOON queue is only shown: picking it never moves the selection, the status, PLAY or the saved queue. Events and
// Recently Played start with no row picked: PLAY waits for one.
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
        const string PrefQueue = "planes.playQueue", PrefRecentPlay = "planes.recentPlay";

        sealed class PlayQueue
        {
            public string Id, Mode, Name, Blurb;
            public bool Works, Commander;
            /// <summary>AI vs AI: Play opens the watch setup (MainMenuWatch.cs) instead of battle setup.</summary>
            public bool Watch;
            /// <summary>A ranked queue: the ladder its games count toward (Ranked.Constructed, Commander or FourPlayer).</summary>
            public string Ladder;
            /// <summary>A format queue (Standard Play...): your deck must be legal in this format, and the AI brings a
            /// deck of it too ("Standard", "Alchemy", "Historic", "Pioneer", "Timeless" or "Commander").</summary>
            public string Format;
        }

        static readonly string[][] PlayModes = { new[] { "ranked", "Ranked" }, new[] { "play", "Play" }, new[] { "commander", "Commander" } };

        static readonly PlayQueue[] PlayQueues =
        {
            new PlayQueue { Id = "constructed-ranked", Mode = "ranked", Name = "Constructed Ranked", Works = true, Ladder = Ranked.Constructed,
                            Blurb = "Climb the Constructed ladder with a 60-card deck against players near your rank: a win adds BP, a loss takes BP away. Bronze to Mythic." },
            new PlayQueue { Id = "commander-ranked", Mode = "ranked", Name = "Commander Ranked", Works = true, Commander = true, Ladder = Ranked.Commander,
                            Blurb = "Climb the Commander ladder one on one with a Commander deck against players near your rank: a win adds BP, a loss takes BP away. Bronze to Mythic." },
            new PlayQueue { Id = "fourplayer-ranked", Mode = "ranked", Name = "Four-Player Ranked", Works = true, Commander = true, Ladder = Ranked.FourPlayer,
                            Blurb = "A Commander free-for-all with three players near your rank, on its own ladder. Scored by place: 1st earns the most BP, 2nd a little, 3rd and 4th lose some. Bronze to Mythic." },
            new PlayQueue { Id = "bot-match", Mode = "play", Name = "Bot Match", Works = true, Blurb = "A 60-card game against your AI opponent." },
            new PlayQueue { Id = "watch-ai", Mode = "play", Name = "Watch AI vs AI", Works = true, Watch = true,
                            Blurb = "Two AIs play 60-card decks while you watch, at 1x, 2x or 4x. A testing ground: every game is logged." },
            new PlayQueue { Id = "standard-play", Mode = "play", Name = "Standard Play", Works = true, Format = "Standard",
                            Blurb = "A 60-card game against a player near your level, both decks following Standard's rules: the newest sets only." },
            new PlayQueue { Id = "alchemy-play", Mode = "play", Name = "Alchemy Play", Works = true, Format = "Alchemy",
                            Blurb = "A 60-card game against a player near your level, both decks following Alchemy's rules: Standard's sets plus the digital-only cards." },
            new PlayQueue { Id = "historic-play", Mode = "play", Name = "Historic Play", Works = true, Format = "Historic",
                            Blurb = "A 60-card game against a player near your level, both decks following Historic's rules: the digital game's sets since 2017, with its ban list." },
            new PlayQueue { Id = "pioneer-play", Mode = "play", Name = "Pioneer Play", Works = true, Format = "Pioneer",
                            Blurb = "A 60-card game against a player near your level, both decks following Pioneer's rules: sets since Return to Ravnica, with its ban list." },
            new PlayQueue { Id = "timeless-play", Mode = "play", Name = "Timeless Play", Works = true, Format = "Timeless",
                            Blurb = "A 60-card game against a player near your level, both decks following Timeless's rules: every digital card, a short ban list, a few cards restricted to one copy." },
            new PlayQueue { Id = "commander-four", Mode = "commander", Name = "Four-Player Commander", Works = true, Commander = true,
                            Blurb = "You and three AI opponents in a Commander free-for-all: 40 life, 21 commander damage knocks a player out, last one standing wins." },
            new PlayQueue { Id = "commander-bot", Mode = "commander", Name = "Commander Bot Match", Works = true, Commander = true, Blurb = "A Commander game against your AI opponent: 100 cards, 40 life." },
            new PlayQueue { Id = "watch-ai-commander", Mode = "commander", Name = "Watch AI vs AI", Works = true, Commander = true, Watch = true,
                            Blurb = "Two AIs play Commander while you watch, at 1x, 2x or 4x. A testing ground: every game is logged." },
            new PlayQueue { Id = "commander-play", Mode = "commander", Name = "Commander Play", Works = true, Commander = true, Format = "Commander",
                            Blurb = "A Commander game against a player near your level. Your deck must follow Commander's rules: 100 cards, one of each, your commander's colors, the ban list." },
        };

        // events beyond the three on Home (catalog home.events): Quick Draft, Sealed and Cube (MainMenuEvents.cs) and the Gauntlet
        static readonly string[][] SoonEvents =
        {
            new[] { "quick-draft", "Quick Draft", "Draft a set, then play your deck" },
            new[] { "sealed", "Sealed", "Build a deck from six packs" },
            new[] { "cube", "Cube Draft", "Draft from a hand-picked cube of cards" },
            new[] { "gauntlet", "Planeswalker Gauntlet", "Beat every AI difficulty in a row" },
        };

        bool bladeOpen, bladeMineOpen = true, bladeStartersOpen = true;
        string bladeTab = "find", bladeMode, bladeQueue, bladeDeck;
        /// <summary>The row picked in Events (an event id) and in Recently Played (its index): none until the player
        /// picks one, so PLAY never runs a choice the tab didn't show.</summary>
        string bladeEvent;
        int bladeRecent = -1;
        /// <summary>Battle setup (or the watch setup) was opened from the Play menu's PLAY: Cancel goes back to the Play
        /// menu as it was (deck, queue, scroll), without passing through Home.</summary>
        bool setupFromBlade;
        float bladeScrollPos = 1f;
        ScrollRect bladeScroll;
        /// <summary>Where the chosen deck's tile starts in the scrolled list (-1: not in it), and the Show selection
        /// pill that brings it back when it has scrolled away.</summary>
        float bladeChosenTop = -1f;
        GameObject bladeJump;

        // The Play menu's shell stays mounted from the opening press until it has really closed: the shade, the deck
        // area, the panel with its seam, close control, status and Play. Changing tab, mode, queue, deck or fold
        // replaces only the deck area's and the side's insides, so Home never shows through a refresh.
        RectTransform bladeRoot, bladeDecks, bladeTravel, bladeSide;
        Image bladeShade;
        CanvasGroup bladeDeckGroup, bladeTravelGroup, bladeSideGroup, homePlayGroup;
        Button bladePlay, homePlay;
        Text bladeStatus, bladeQueueLine;
        bool bladeClosing;
        /// <summary>The shell is drawn fully open with nothing moving (BladeTick has nothing to do until that changes).</summary>
        bool bladeAtRest;
        // the phases of Specs/1.6-Play/Motion.csv, 0 = closed, 1 = open (unscaled time; a reversal starts where they are)
        float bladeShadeP, bladeTravelP, bladeDeckP, bladeContentT = 1f;
        const float BladeContentIn = 0.115f;

        PlayQueue QueueById(string id) { return PlayQueues.FirstOrDefault(q => q.Id == id); }

        /// <summary>Play: opens the Play menu over Home.</summary>
        void OpenPlayBlade()
        {
            if (decks == null || StartingGame) return;
            if (string.IsNullOrEmpty(bladeQueue) || QueueById(bladeQueue) == null)
            {
                var play = Find(PlayDeckId);
                string saved = PlayerPrefs.GetString(PrefQueue, "");
                bladeQueue = QueueById(saved) != null ? saved : play != null && IsConstructed(play) ? "bot-match" : "commander-bot";
            }
            bladeMode = QueueById(bladeQueue).Mode;
            bladeTab = "find";
            bladeDeck = null;
            bladeEvent = null;
            bladeRecent = -1;
            bladeScrollPos = 1f;
            setupFromBlade = false;
            if (!bladeOpen) BladeOpenSound();
            bladeOpen = true;
            bladeClosing = false;          // opened again while closing: the phases turn round where they are
            if (page != Page.Home) ShowPage(Page.Home);    // ShowPage builds the menu again over Home
            else BuildPlayBlade();
        }

        /// <summary>The decks that fit the chosen queue: Commander decks for Commander, 60-card decks for the rest.</summary>
        bool FitsQueue(JObject d)
        {
            var q = QueueById(bladeQueue);
            return d != null && q != null && IsConstructed(d) != q.Commander;
        }

        string BladeDeckId()
        {
            var d = Find(bladeDeck);
            if (IsMine(d) && FitsQueue(d)) return bladeDeck;
            d = Find(PlayDeckId);
            if (IsMine(d) && FitsQueue(d)) return PlayDeckId;
            d = Profile.Data.RecentDecks.Select(Find).FirstOrDefault(x => IsMine(x) && FitsQueue(x) && Missing(x) == 0)
                ?? decks.OfType<JObject>().FirstOrDefault(x => IsMine(x) && FitsQueue(x) && Missing(x) == 0);
            return d != null ? d.Value<string>("id") : null;
        }

        void BuildPlayBlade() { BuildPlayBlade(false); }

        /// <summary>Draws the Play menu's insides again (the shell stays). <paramref name="atRest"/>: a new shell is
        /// drawn fully open at once, with no slide and no opening sound (coming back from battle setup's Cancel).
        /// The chosen deck, the list's scroll and the keyboard focus stay where they were.</summary>
        void BuildPlayBlade(bool atRest)
        {
            if (!bladeOpen || decks == null) return;
            if (bladeScroll != null) bladeScrollPos = bladeScroll.verticalNormalizedPosition;
            if (tip != null) tip.Hide();
            var es = UnityEngine.EventSystems.EventSystem.current;
            var sel = es != null ? es.currentSelectedGameObject : null;
            string focusName = sel != null && bladeRoot != null && sel.transform.IsChildOf(bladeRoot) ? sel.name : null;
            bladeDeck = BladeDeckId();
            if (bladeRoot == null)
            {
                BuildBladeShell();
                if (atRest)
                {
                    bladeShadeP = bladeTravelP = bladeDeckP = 1f;
                    bladeContentT = BladeContentIn;
                    bladeSideGroup.alpha = 1f;
                }
            }
            UIKit.Clear(bladeDecks);
            UIKit.Clear(bladeSide);
            BuildBladeDecks(bladeDecks);
            BuildBladeSide(bladeSide);
            UpdateBladePlay();
            bladeAtRest = false;        // drawn again in full: Home under it may be new (its Play hidden again)
            BladeTick(0f);
            if (focusName != null && es != null)
            {
                var again = FindDeep(bladeRoot, focusName);
                if (again != null) es.SetSelectedGameObject(again.gameObject);
            }
        }

        /// <summary>Battle setup closed with Cancel: the Play menu stands again as it was left, at once.</summary>
        void ReturnToBlade()
        {
            bladeOpen = true;
            bladeClosing = false;
            if (page != Page.Home) { ShowPage(Page.Home); return; }
            BuildPlayBlade(true);
        }

        /// <summary>The parts that stay while the Play menu is open: the shade (blocking Home from the opening
        /// release until the menu has gone), the deck area, and the panel that slides in from the right.</summary>
        void BuildBladeShell()
        {
            bladeRoot = UIKit.Rect("PlayBlade", overlay);
            bladeRoot.Place(0, PageY, 1920, PageH);
            bladeShade = UIKit.Panel("Shade", bladeRoot, new Color32(5, 7, 17, 0));
            bladeShade.rectTransform.Fill();
            bladeDecks = UIKit.Rect("DeckArea", bladeRoot);
            bladeDecks.Place(-200, 0, 1520, PageH);
            bladeDeckGroup = bladeDecks.gameObject.AddComponent<CanvasGroup>();

            bladeTravel = UIKit.Rect("Panel", bladeRoot).Fill();
            bladeTravelGroup = bladeTravel.gameObject.AddComponent<CanvasGroup>();
            var panelArt = ArtSlots.Sprite("play_panel/layers/panel");
            var side = UIKit.Panel("Side", bladeTravel, panelArt != null ? Color.white : (Color)new Color32(6, 9, 20, 255), panelArt);
            side.rectTransform.Place(760, 0, 400, PageH);
            var seam = MenuEase.Art("Edge", bladeTravel, "home/play_entry/edge", Color.white, 558, 0, 80, PageH);
            if (seam == null)
            {
                var glow = UIKit.Panel("Edge", bladeTravel, new Color(Theme.Ember.r, Theme.Ember.g, Theme.Ember.b, 0.85f));
                glow.raycastTarget = false;
                glow.rectTransform.Place(558, 0, 4, PageH);
                var soft = UIKit.Panel("EdgeGlow", bladeTravel, new Color(Theme.Ember.r, Theme.Ember.g, Theme.Ember.b, 0.22f), Skin.Sprite("glow"));
                soft.raycastTarget = false;
                soft.rectTransform.Place(558, 0, 60, PageH);
            }
            bladeSide = UIKit.Rect("SideContent", side.transform).Fill();
            bladeSideGroup = bladeSide.gameObject.AddComponent<CanvasGroup>();
            bladeContentT = BladeContentIn;

            var close = MenuKit.IconBtn("CloseBlade", bladeTravel, "close", () => { if (bladeOpen) { BladeBackGoSound(); CloseOverlay(); } }, 64);
            BladeBackSound(close);
            close.GetComponent<RectTransform>().Place(500, 440, 64, 64);

            // the two status lines (812-892 of the panel): the queue and its format, then the deck and the next step
            // (or what keeps PLAY off). Only the deck name may be cut; the whole line shows on hover.
            bladeQueueLine = UIKit.Label("PlayQueueLine", bladeTravel, "", 19, MetaUI.Gold, TextAnchor.MiddleCenter, FontStyle.Bold);
            bladeQueueLine.font = Theme.FontMedium;
            bladeQueueLine.raycastTarget = false;
            bladeQueueLine.rectTransform.Place(760, PageH / 2 - 838, 372, 26);
            bladeStatus = UIKit.Label("PlayStatus", bladeTravel, "", 17, Theme.TextDim, TextAnchor.MiddleCenter);
            bladeStatus.font = Theme.FontMedium;
            bladeStatus.raycastTarget = false;
            bladeStatus.rectTransform.Place(760, PageH / 2 - 866, 372, 24);
            bladePlay = PlayFace(bladeTravel, "BladePlay", BladePlay, () => bladeOpen && !bladeClosing && bladeTravelP >= 1f);
            if (bladePlay == null)
            {
                // no Play art yet: the earlier plate
                var playArt = ArtSlots.Sprite("home/play");
                bladePlay = MenuKit.Btn("BladePlay", bladeTravel, "PLAY", BladePlay, 56, playArt != null ? Color.white : (Color?)null, true);
                if (playArt != null)
                {
                    var img = bladePlay.GetComponent<Image>();
                    img.type = Image.Type.Simple;
                    img.sprite = playArt;
                }
                bladePlay.GetComponent<RectTransform>().Place(752, -444, 360, 112);
                var label = bladePlay.GetComponentInChildren<Text>();
                label.font = Theme.FontTitle;
                label.color = Color.white;
                label.horizontalOverflow = HorizontalWrapMode.Overflow;
                label.verticalOverflow = VerticalWrapMode.Overflow;
                label.rectTransform.Fill();
            }
            bladePlay.gameObject.AddComponent<CanvasGroup>();

            bladeShadeP = bladeTravelP = bladeDeckP = Settings.ReducedMotion ? 1f : 0f;
            bladeAtRest = false;
        }

        /// <summary>The two status lines over PLAY and its faded face while it can't start anything. Pressing it then
        /// still explains why (BladePlay).</summary>
        void UpdateBladePlay()
        {
            string action;
            Action act;
            string blocker = BladeBlocker(out action, out act);
            bladeQueueLine.text = BladeQueueLine();
            if (blocker != null)
            {
                bladeStatus.text = blocker;
                bladeStatus.color = Theme.Ember;
            }
            else
            {
                bladeStatus.text = BladeNextLine();
                bladeStatus.color = new Color32(0xE4, 0xDC, 0xC8, 255);
            }
            bladePlay.GetComponent<CanvasGroup>().alpha = blocker == null ? 1f : 0.55f;
        }

        /// <summary>Each frame (MainMenu.OnTick): the opening or closing phases, and the dispose at the end of a close.</summary>
        void BladeTick(float dt)
        {
            if (bladeRoot == null)
            {
                if (homePlayGroup != null && homePlayGroup.alpha < 1f) homePlayGroup.alpha = 1f;
                return;
            }
            bool open = !bladeClosing;
            // open and settled, and already drawn that way: nothing moves, so nothing is set again (each set of the
            // panel's position would have the canvas rebuild the whole menu every frame)
            bool settled = open && bladeShadeP >= 1f && bladeTravelP >= 1f && bladeDeckP >= 1f && bladeContentT >= BladeContentIn;
            if (settled && bladeAtRest) return;
            if (Settings.ReducedMotion) bladeShadeP = bladeTravelP = bladeDeckP = open ? 1f : 0f;     // snaps, no in-between frame
            else
            {
                bladeShadeP = Mathf.Clamp01(bladeShadeP + (open ? dt / 0.240f : -dt / 0.190f));
                bladeTravelP = Mathf.Clamp01(bladeTravelP + (open ? dt / 0.340f : -dt / 0.210f));
                bladeDeckP = Mathf.Clamp01(bladeDeckP + (open ? dt / 0.255f : -dt / 0.135f));
            }
            bladeShade.color = new Color32(5, 7, 17, (byte)Mathf.RoundToInt(255f * 0.91f * MenuEase.QuadOut(bladeShadeP)));
            float v = 1f - bladeTravelP;
            bladeTravel.anchoredPosition = new Vector2(440f * v * v * v, 0);
            bladeDeckGroup.alpha = MenuEase.QuadOut((bladeDeckP * 255f - 85f) / 170f);
            // Home's Play is gone in the first 80 ms of the slide, so two PLAY labels never show together
            if (homePlayGroup != null) homePlayGroup.alpha = 1f - Mathf.Clamp01(bladeTravelP * 340f / 80f);
            bool arrived = open && bladeTravelP >= 1f;
            bladeTravelGroup.interactable = bladeTravelGroup.blocksRaycasts = arrived;   // the shade still blocks under it
            bladeDeckGroup.interactable = bladeDeckGroup.blocksRaycasts = open;
            if (bladeContentT < BladeContentIn)
            {
                bladeContentT = Settings.ReducedMotion ? BladeContentIn : Mathf.Min(BladeContentIn, bladeContentT + dt);
                bladeSideGroup.alpha = 0.68f + 0.32f * MenuEase.QuadOut(bladeContentT / BladeContentIn);
            }
            bladeAtRest = open && bladeShadeP >= 1f && bladeTravelP >= 1f && bladeDeckP >= 1f && bladeContentT >= BladeContentIn;
            if (!open && bladeShadeP <= 0f && bladeTravelP <= 0f && bladeDeckP <= 0f) DisposeBlade();
        }

        /// <summary>A real close has finished: the shell goes, and keyboard focus inside it returns to Home's Play.</summary>
        void DisposeBlade()
        {
            var es = UnityEngine.EventSystems.EventSystem.current;
            var sel = es != null ? es.currentSelectedGameObject : null;
            bool hadFocus = sel != null && bladeRoot != null && sel.transform.IsChildOf(bladeRoot);
            if (bladeRoot != null) UnityEngine.Object.Destroy(bladeRoot.gameObject);
            DropBlade();
            if (hadFocus && homePlay != null) es.SetSelectedGameObject(homePlay.gameObject);
        }

        /// <summary>The shell is gone (closed, or cleared with the overlay): forget it.</summary>
        void DropBlade()
        {
            bladeRoot = null;
            bladeClosing = false;
            bladeAtRest = false;
            bladeScroll = null;
            if (homePlayGroup != null) homePlayGroup.alpha = 1f;
        }

        /// <summary>Removes every pop-up over the page except the Play menu's shell.</summary>
        void ClearOverlayButBlade()
        {
            for (int i = overlay.childCount - 1; i >= 0; i--)
            {
                var c = overlay.GetChild(i);
                if (c != bladeRoot) UnityEngine.Object.Destroy(c.gameObject);
            }
            ForgetEventViews();
        }

        /// <summary>Clears the overlay (pop-up windows, the deck editor, the Play menu) and forgets the Play menu.</summary>
        void ClearOverlay()
        {
            UIKit.Clear(overlay);
            ForgetEventViews();
            DropBlade();
        }

        /// <summary>The illuminated Play face (Step 1.6, B), shared by Home and the Play menu: a fixed 360 x 112
        /// target at (752, -444) in its parent, the aura and the face group with its single PLAY. Each instance
        /// keeps its own state and callback. Null when the art isn't installed (the callers fall back).</summary>
        static Button PlayFace(Transform parent, string name, Action click, Func<bool> ready)
        {
            if (!ArtSlots.Has("home/play_entry/face")) return null;
            var hit = UIKit.Panel(name, parent, new Color(0, 0, 0, 0.001f));
            hit.rectTransform.Place(752, -444, 360, 112);
            var b = hit.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            var fx = hit.gameObject.AddComponent<PlayFaceFx>();
            fx.Ready = ready;
            const string K = "home/play_entry/";
            fx.Aura = MenuEase.Art("Aura", hit.transform, K + "aura", new Color(1, 1, 1, 0.86f), 0, 0, 416, 180);
            var group = UIKit.Rect("FaceGroup", hit.transform);
            group.Place(0, 0, 360, 112);
            fx.FaceGroup = group;
            MenuEase.Art("Face", group, K + "face", Color.white, 0, 0, 320, 80);
            fx.Light = MenuEase.Art("Light", group, K + "light", new Color(1, 1, 1, 0), 0, 0, 416, 180);
            fx.Press = MenuEase.Art("Press", group, K + "press", new Color(1, 1, 1, 0), 0, 0, 320, 80);
            var label = UIKit.Title("Label", group, "PLAY", 44, Color.white);
            label.raycastTarget = false;
            label.alignment = TextAnchor.MiddleCenter;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.rectTransform.Place(0, 0, 208, 64);
            var soft = label.gameObject.AddComponent<Shadow>();
            soft.effectColor = new Color32(0x1A, 0x03, 0x00, 0xED);
            soft.effectDistance = new Vector2(1.5f, -3f);
            var crisp = label.gameObject.AddComponent<Shadow>();
            crisp.effectColor = new Color32(0x45, 0x14, 0x02, 0xFF);
            crisp.effectDistance = new Vector2(1f, -2f);
            fx.Focus = MenuEase.Art("Focus", hit.transform, K + "focus", Color.white, 0, 0, 344, 104);
            if (fx.Focus != null) fx.Focus.enabled = false;
            b.onClick.AddListener(() => { if (fx.Allow()) click(); });
            return b;
        }

        // ------------------------------------------------------------------ what PLAY would do now

        /// <summary>The queue PLAY would use: Find Match's queue, or the one behind the picked event or recent game
        /// (null with no row picked, and for Random Duel, which draws its deck on PLAY).</summary>
        PlayQueue BladeQueue()
        {
            if (bladeTab == "events")
            {
                if (bladeEvent == "gauntlet") return QueueById(bladeQueue);
                return bladeEvent == "sixty" ? QueueById("bot-match") : bladeEvent == "commander" ? QueueById("commander-bot") : null;
            }
            if (bladeTab == "recent")
            {
                var r = BladeRecentRow();
                return r != null ? QueueById(r.Value<string>("queue")) : null;
            }
            return QueueById(bladeQueue);
        }

        JObject BladeRecentRow()
        {
            if (bladeRecent < 0) return null;
            var all = RecentPlays(true);
            return bladeRecent < all.Count ? all[bladeRecent] : null;
        }

        static string FormatOf(PlayQueue q) { return q == null ? "" : q.Watch ? "AI vs AI" : q.Commander ? "100 cards" : "60 cards"; }

        static int AiSeatsOf(PlayQueue q)
        {
            return q == null ? 0 : q.Id == "commander-four" || q.Ladder == Ranked.FourPlayer ? 3 : 1;
        }

        /// <summary>The first status line: the queue and the format of its decks.</summary>
        string BladeQueueLine()
        {
            if (bladeTab == "events")
            {
                if (bladeEvent == null) return "Events";
                if (bladeEvent == "random") return "Random Duel  ·  any ready deck";
                if (IsLimitedEvent(bladeEvent)) return EventTitle(bladeEvent) + "  ·  40-card decks";
                if (bladeEvent == "gauntlet") return EventTitle(bladeEvent) + "  ·  " + FormatOf(BladeQueue());
            }
            if (bladeTab == "recent" && bladeRecent < 0) return "Recently Played";
            var q = BladeQueue();
            return q == null ? "" : q.Name + "  ·  " + FormatOf(q);
        }

        /// <summary>The second status line when PLAY is ready: the deck and what PLAY opens.</summary>
        string BladeNextLine()
        {
            if (bladeTab == "events" && bladeEvent == "random") return "A ready deck is drawn on PLAY  ·  Setup next";
            if (bladeTab == "events" && IsLimitedEvent(bladeEvent))
            {
                var run = LiveRun(bladeEvent);
                return run != null ? "Your run: " + (run.Value<int?>("wins") ?? 0) + "-" + (run.Value<int?>("losses") ?? 0) + "  ·  Event next"
                                   : "Entry " + Profile.EntryOf(Profile.LimitedEvent(bladeEvent)).ToString("N0") + " coins  ·  Event next";
            }
            if (bladeTab == "events" && bladeEvent == "gauntlet")
            {
                var dg = Find(bladeDeck);
                var live = Profile.GauntletLive;
                return (live != null ? "Stage " + (live.Stage + 1) + " of 6" : dg != null ? DisplayName(dg.Value<string>("name")) : "") + "  ·  Gauntlet next";
            }
            var q = BladeQueue();
            if (q != null && q.Watch) return "Two AI seats  ·  Setup next";
            var d = Find(bladeDeck);
            return (d != null ? DisplayName(d.Value<string>("name")) : "") + "  ·  Setup next";
        }

        /// <summary>The decks Random Duel can draw: the player's own, ready to play, of either kind.</summary>
        List<JObject> ReadyDecks()
        {
            return decks.OfType<JObject>().Where(d => IsMine(d) && Missing(d) == 0).ToList();
        }

        /// <summary>Why PLAY can't start now (null: it can), with the one action that helps, if any.</summary>
        string BladeBlocker(out string action, out Action act)
        {
            action = null;
            act = null;
            if (bladeTab == "events" && bladeEvent == null) return "Pick an event";
            if (bladeTab == "events" && IsLimitedEvent(bladeEvent)) return null;
            if (bladeTab == "events" && bladeEvent == "random")
            {
                if (ReadyDecks().Count > 0) return null;
                action = "Build Deck";
                act = () => { bladeOpen = false; ClearOverlay(); ShowPage(Page.Decks); };
                return "No ready deck yet";
            }
            if (bladeTab == "recent" && bladeRecent < 0) return RecentPlays(true).Count == 0 ? "No games yet" : "Pick a recent game";
            var q = BladeQueue();
            if (q == null) return "";
            if (!q.Works) return q.Name + " isn't open yet";
            if (q.Watch) return null;
            if (bladeTab == "recent")
            {
                var row = BladeRecentRow();
                if (row != null && !IsMine(Find(row.Value<string>("deck"))))
                {
                    action = "Change Deck";
                    act = () => { bladeRecent = -1; bladeTab = "find"; bladeQueue = q.Id; bladeMode = q.Mode; bladeContentT = 0f; BuildPlayBlade(); };
                    return "That deck is gone";
                }
            }
            var d = Find(bladeDeck);
            if (d == null)
            {
                if (q.Commander && NeedsStarter) return "Pick your free Commander starter";
                action = "Build Deck";
                act = () => { bladeOpen = false; ClearOverlay(); ShowPage(Page.Decks); };
                return q.Commander ? "No Commander deck of your own yet" : "No 60-card deck of your own yet";
            }
            string id = bladeDeck;
            Action edit = () => { bladeOpen = false; ClearOverlay(); OpenBuilder(id); };
            if (!IsMine(d) || IsConstructed(d) == q.Commander)
            {
                action = "Change Deck";
                act = () => { bladeDeck = null; BuildPlayBlade(); };
                return "This deck doesn't fit " + q.Name;
            }
            if (Missing(d) > 0) { action = "Edit Deck"; act = edit; return "This deck has cards you haven't earned"; }
            if (q.Ladder != null && Problem(d) != null) { action = "Edit Deck"; act = edit; return "Ranked needs a deck that follows its format's rules"; }
            if (q.Format != null && FormatProblem(d, q.Format) != null)
            {
                action = "Edit Deck";
                act = edit;
                return q.Format == "Commander" ? "Commander Play needs a deck that follows Commander's rules" : "This deck isn't legal in " + q.Format;
            }
            return null;
        }

        // ------------------------------------------------------------------ the decks (left)

        /// <summary>Places a rect in the deck area by its top-left corner on the 1920 x 1080 screen.</summary>
        static RectTransform DeckAreaAt(RectTransform rt, float x, float y, float w, float h)
        {
            return rt.Place(x + w / 2 - 760, PageH / 2 - (y - 72) - h / 2, w, h);
        }

        void BuildBladeDecks(RectTransform area)
        {
            var q = BladeQueue();
            bool random = bladeTab == "events" && bladeEvent == "random";
            // the heading: where in the menu, the queue, and what it asks for
            string where = bladeTab == "events" ? "EVENTS" : bladeTab == "recent" ? "RECENTLY PLAYED" : "FIND MATCH";
            string sub = bladeTab == "find" ? (PlayModes.FirstOrDefault(m => m[0] == bladeMode) ?? new[] { "", "" })[1].ToUpperInvariant()
                       : bladeTab == "events" && bladeEvent != null ? (random ? "RANDOM DUEL" : q != null ? q.Name.ToUpperInvariant() : "") : "";
            bool limitedEv = bladeTab == "events" && IsLimitedEvent(bladeEvent);
            bool gauntletEv = bladeTab == "events" && bladeEvent == "gauntlet";
            if (limitedEv || gauntletEv) sub = EventTitle(bladeEvent).ToUpperInvariant();
            var crumb = UIKit.Label("Breadcrumb", area, where + (sub.Length > 0 ? "  /  " + sub : ""), 17, MetaUI.Gold, TextAnchor.MiddleLeft, FontStyle.Bold);
            crumb.raycastTarget = false;
            DeckAreaAt(crumb.rectTransform, 52, 86, 1200, 26);
            string title = random ? "Random Duel" : limitedEv || gauntletEv ? EventTitle(bladeEvent) : q != null ? q.Name : bladeTab == "events" ? "Pick an event" : bladeTab == "recent" ? "Pick a recent game" : "";
            var head = UIKit.Title("QueueTitle", area, title, 46, Color.white, TextAnchor.MiddleLeft);
            head.raycastTarget = false;
            DeckAreaAt(head.rectTransform, 52, 108, 1300, 60);
            MenuKit.Shadowed(head, 0.9f);
            int seats = AiSeatsOf(q);
            string ask = limitedEv ? "Draft or open packs, build a 40-card deck from them, and play until 7 wins or 3 losses"
                : gauntletEv ? "One of your decks against all six AI difficulties in a row  ·  a loss ends the run"
                : random ? "One of your ready decks, either kind, drawn when you press PLAY"
                : q == null ? (bladeTab == "events" ? "Choose an event on the right." : bladeTab == "recent" ? "Choose one of your recent games on the right." : "")
                : q.Watch ? "Two AI seats play while you watch. No deck of yours is needed."
                : (q.Commander ? "100-card Commander deck" : "60-card deck") + "  ·  "
                  + (q.Ladder != null ? (seats == 1 ? "1 ranked opponent, found at Start" : seats + " ranked opponents, found at Start")
                     : q.Format != null ? q.Format + " rules  ·  1 opponent, found at Start"
                                      : seats == 1 ? "1 AI opponent" : seats + " AI opponents");
            var askLine = UIKit.Label("QueueAsk", area, ask, 21, Theme.Text, TextAnchor.MiddleLeft);
            askLine.raycastTarget = false;
            DeckAreaAt(askLine.rectTransform, 52, 168, 1300, 30);

            // the list: only it scrolls, from screen y 212 to 972
            bladeChosenTop = -1f;
            bladeJump = null;
            var view = UIKit.Panel("DeckScroll", area, new Color(0, 0, 0, 0.001f));
            DeckAreaAt(view.rectTransform, 46, 212, 1392, 760);
            bladeScroll = view.gameObject.AddComponent<ScrollRect>();
            bladeScroll.horizontal = false;
            bladeScroll.scrollSensitivity = 40;
            bladeScroll.movementType = ScrollRect.MovementType.Clamped;
            var viewport = UIKit.Rect("Viewport", view.transform).Fill();
            viewport.gameObject.AddComponent<RectMask2D>();
            var list = UIKit.Rect("Content", viewport);
            list.anchorMin = new Vector2(0, 1);
            list.anchorMax = new Vector2(1, 1);
            list.pivot = new Vector2(0.5f, 1);
            list.anchoredPosition = Vector2.zero;
            bladeScroll.viewport = viewport;
            bladeScroll.content = list;
            float top = 0;

            if (limitedEv)
            {
                BladeEventInfo(list, bladeEvent);
                top += 200;
            }
            else if (q != null && q.Watch)
            {
                var none = UIKit.Label("WatchNote", list, "Watch AI vs AI picks both AI decks in its own setup. PLAY opens it.", 21, Theme.TextDim, TextAnchor.MiddleLeft);
                none.rectTransform.PlaceTop(0, top + 10, 1380, 50);
                top += 70;
            }
            else if (q != null || random)
            {
                bool commander = q != null && q.Commander;
                var mine = decks.OfType<JObject>().Where(d => IsMine(d) && (random ? Missing(d) == 0 : IsConstructed(d) != commander))
                    .OrderBy(d => { int i = Profile.Data.RecentDecks.IndexOf(d.Value<string>("id")); return i < 0 ? int.MaxValue : i; })
                    .ThenBy(d => DisplayName(d.Value<string>("name"))).ToList();
                top = BladeSection(list, "MyDecks", "My Decks", mine.Count, bladeMineOpen, () => { bladeMineOpen = !bladeMineOpen; BuildPlayBlade(); }, top);
                if (bladeMineOpen)
                {
                    if (mine.Count == 0)
                    {
                        var none = UIKit.Label("NoDecks", list, random ? "No ready deck of your own yet."
                            : commander ? "No Commander deck of your own yet. Pick your starter below."
                            : "No 60-card deck of your own yet. Build one on the Decks page from the cards you earn.", 21, Theme.TextDim, TextAnchor.MiddleLeft);
                        none.rectTransform.PlaceTop(0, top, 1380, 50);
                        top += 66;
                    }
                    else
                    {
                        int at = random ? -1 : mine.FindIndex(d => d.Value<string>("id") == bladeDeck);
                        if (at >= 0) bladeChosenTop = top + (at / 5) * (300 + 18);
                        top = BladeGrid(list, mine.Select(d => (Action<RectTransform>)(cell => DeckBox(cell, d, !random))).ToList(), top);
                    }
                }
                else
                {
                    // folded: the chosen deck still shows, as one compact row
                    var chosen = mine.FirstOrDefault(d => d.Value<string>("id") == bladeDeck);
                    if (chosen != null)
                    {
                        var row = UIKit.Label("ChosenRow", list, "Chosen:  " + DisplayName(chosen.Value<string>("name")), 21, MetaUI.Gold, TextAnchor.MiddleLeft, FontStyle.Bold);
                        row.rectTransform.PlaceTop(0, top, 1380, 40);
                        top += 50;
                    }
                }

                if (!random)
                {
                    // starters the player doesn't own: their own copy lives in My Decks with its STARTER tag
                    var all = commander ? Catalog.List("starters.commander").ToList()
                                        : (StarterStandard != null ? new List<JObject> { StarterStandard } : new List<JObject>());
                    var starters = all.Where(st => OwnedStarter(st, !commander) == null).ToList();
                    top = BladeSection(list, "StarterDecks", "Starter Decks", starters.Count, bladeStartersOpen, () => { bladeStartersOpen = !bladeStartersOpen; BuildPlayBlade(); }, top + 6);
                    if (bladeStartersOpen)
                    {
                        var own = commander ? all.Select(st => OwnedStarter(st, false)).FirstOrDefault(x => x != null) : null;
                        string intro = NeedsStarter
                            ? (commander ? "Pick one Commander starter to begin. It becomes your own deck, and the 60-card " + (StarterStandard != null ? StarterStandard.Value<string>("name") : "Standard starter") + " comes with it."
                                         : "The 60-card starter comes with your Commander starter. Switch to Commander to pick one.")
                            : own != null ? DisplayName(own.Value<string>("name")) + " is in My Decks. You can only claim one Commander starter."
                            : "Your starter decks are in My Decks. Open packs to earn cards and build more.";
                        var t = UIKit.Label("StarterIntro", list, intro, 20, Theme.TextDim, TextAnchor.MiddleLeft);
                        t.rectTransform.PlaceTop(0, top, 1380, 34);
                        top += 44;
                        top = BladeGrid(list, starters.Select(st => (Action<RectTransform>)(cell => StarterBox(cell, st, !commander))).ToList(), top);
                    }
                }
            }
            list.sizeDelta = new Vector2(0, top + 20);
            bladeScroll.verticalNormalizedPosition = bladeScrollPos;

            // Show selection: over the list's lower right, only while the chosen tile is scrolled out of view
            if (bladeChosenTop >= 0f)
            {
                PanelFeel jumpFeel;
                var jump = PanelButton("ShowSelection", area, 0, 0, 236, 46, ShowBladeSelection, out jumpFeel);
                DeckAreaAt((RectTransform)jump.transform, 1190, 916, 236, 46);
                var pill = UIKit.Panel("Pill", jump.transform, new Color32(8, 11, 24, 240));
                pill.raycastTarget = false;
                pill.rectTransform.Fill();
                pill.transform.SetAsFirstSibling();
                var edge = UIKit.Sliced("Edge", jump.transform, "frame", new Color(MetaUI.Gold.r, MetaUI.Gold.g, MetaUI.Gold.b, 0.7f));
                edge.fillCenter = false;
                edge.raycastTarget = false;
                edge.rectTransform.Fill();
                edge.transform.SetSiblingIndex(1);
                var label = UIKit.Label("Label", jump.transform, "Show selection", 20, MetaUI.Gold, TextAnchor.MiddleCenter, FontStyle.Bold);
                label.raycastTarget = false;
                label.rectTransform.Fill();
                bladeJump = jump.gameObject;
                bladeScroll.onValueChanged.AddListener(_ => UpdateBladeJump());
            }
            UpdateBladeJump();

            BuildBladeDock(area, q, random);
        }

        /// <summary>How far the deck list is scrolled: the list's y at the top of its 760 px window.</summary>
        float BladeScrollTop()
        {
            if (bladeScroll == null || bladeScroll.content == null) return 0f;
            float room = Mathf.Max(0f, bladeScroll.content.sizeDelta.y - 760f);
            return (1f - bladeScroll.verticalNormalizedPosition) * room;
        }

        /// <summary>The chosen tile counts as in view while most of it shows; otherwise Show selection appears.</summary>
        bool BladeChosenInView()
        {
            float off = BladeScrollTop();
            return bladeChosenTop + 300f * 0.7f > off && bladeChosenTop + 300f * 0.3f < off + 760f;
        }

        void UpdateBladeJump()
        {
            if (bladeJump == null) return;
            bool show = bladeChosenTop >= 0f && !BladeChosenInView();
            if (bladeJump.activeSelf != show) bladeJump.SetActive(show);
        }

        /// <summary>Scrolls the list so the chosen tile stands in view (near the top), without changing the pick.</summary>
        void ShowBladeSelection()
        {
            if (bladeScroll == null || bladeChosenTop < 0f) return;
            float room = Mathf.Max(0f, bladeScroll.content.sizeDelta.y - 760f);
            if (room <= 0f) return;
            float target = Mathf.Clamp(bladeChosenTop - 40f, 0f, room);
            bladeScroll.StopMovement();
            bladeScroll.verticalNormalizedPosition = 1f - target / room;
            bladeScrollPos = bladeScroll.verticalNormalizedPosition;
            UpdateBladeJump();
        }

        /// <summary>The dock along the bottom of the deck area (48, 974, 1392 x 106): the chosen deck, what PLAY will
        /// do, and beside it the one action that helps when PLAY is off (Edit Deck otherwise).</summary>
        void BuildBladeDock(RectTransform area, PlayQueue q, bool random)
        {
            var dock = UIKit.Panel("Dock", area, new Color32(8, 11, 24, 214));
            dock.raycastTarget = false;
            DeckAreaAt(dock.rectTransform, 48, 974, 1392, 106);
            var rule = UIKit.Panel("Rule", dock.transform, new Color(1, 1, 1, 0.16f));
            rule.raycastTarget = false;
            rule.rectTransform.Place(0, 52, 1392, 2);
            string emblem = bladeTab == "events" ? (bladeEvent != null ? bladeEvent + "-event" : "events")
                          : bladeTab == "recent" ? "recent" : bladeMode;
            var icon = ArtSlots.Icon("DockEmblem", dock.transform, emblem, Color.white, 58);
            icon.anchoredPosition = new Vector2(-696 + 46, 0);

            string action;
            Action act;
            string blocker = BladeBlocker(out action, out act);
            var d = Find(bladeDeck);
            string name = random ? "Random Duel" : q != null && q.Watch ? q.Name : bladeTab == "events" && IsLimitedEvent(bladeEvent) ? EventTitle(bladeEvent)
                        : d != null ? DisplayName(d.Value<string>("name"))
                        : q != null ? q.Name : bladeTab == "events" ? "Events" : "Recently Played";
            var n = UIKit.Title("DockName", dock.transform, name, 26, Color.white, TextAnchor.MiddleLeft);
            n.raycastTarget = false;
            n.rectTransform.Place(-696 + 94 + 480, 18, 960, 36);
            n.horizontalOverflow = HorizontalWrapMode.Wrap;
            n.resizeTextForBestFit = true;
            n.resizeTextMinSize = 16;
            n.resizeTextMaxSize = 26;

            string line;
            if (blocker != null) line = blocker + (blocker.Length > 0 && !blocker.EndsWith(".") ? "." : "");
            else if (random) line = "Any ready deck of yours  ·  1 AI opponent  ·  PLAY draws one and opens match setup.";
            else if (q != null && q.Watch) line = "Two AI seats  ·  no deck of yours  ·  PLAY opens the watch setup.";
            else if (bladeTab == "events" && IsLimitedEvent(bladeEvent)) line = "40-card decks from the packs you open  ·  best of one  ·  PLAY opens the event.";
            else if (q == null) line = "";
            else
            {
                int seats = AiSeatsOf(q);
                var parts = new List<string> { IsStarterCopy(d) ? "Owned starter" : "Your deck", q.Commander ? "100 cards" : "60 cards",
                    q.Format != null ? q.Format + " rules for both decks" : null,
                    q.Ladder != null ? (seats == 1 ? "1 ranked opponent" : seats + " ranked opponents") : q.Format != null ? "1 opponent" : seats == 1 ? "1 AI opponent" : seats + " AI opponents",
                    "PLAY opens match setup." };
                line = string.Join("  ·  ", parts.Where(x => x != null).ToArray());
                if (Problem(d) != null) line = "Breaks its format's rules: " + Problem(d) + " Casual games still start.";
            }
            var l = UIKit.Label("DockLine", dock.transform, line, 20, blocker != null ? Theme.Ember : Problem(d) != null && q != null && !q.Watch ? Theme.Ember : Theme.Text, TextAnchor.MiddleLeft);
            l.raycastTarget = false;
            l.rectTransform.Place(-696 + 94 + 460, -18, 920, 50);
            l.resizeTextForBestFit = true;
            l.resizeTextMinSize = 14;
            l.resizeTextMaxSize = 20;

            // the action: the recovery beside its reason, or Edit Deck for a ready deck of the player's own
            if (act == null && blocker == null && d != null && q != null && !q.Watch && !random)
            {
                string id = bladeDeck;
                action = "Edit Deck";
                act = () => { bladeOpen = false; ClearOverlay(); OpenBuilder(id); };
            }
            if (act == null) return;
            var go = act;
            var btn = MenuKit.Btn(action.Replace(" ", ""), area, action, () => go(), 24);
            var art = ArtSlots.Sprite("play_decks/action");
            if (art != null)
            {
                var img = btn.GetComponent<Image>();
                img.type = Image.Type.Simple;
                img.sprite = art;
                img.color = Color.white;
                var label = btn.GetComponentInChildren<Text>();
                if (label != null) { label.font = Theme.FontTitle; label.color = MenuKit.PlateText; }
            }
            DeckAreaAt(btn.GetComponent<RectTransform>(), 1156, 997, 268, 60);
        }

        /// <summary>A section title that folds its section open and shut. Returns the next free top.</summary>
        float BladeSection(RectTransform list, string name, string title, int count, bool open, Action toggle, float top)
        {
            var row = UIKit.Rect(name, list);
            row.PlaceTop(0, top, 1392, 46);
            var hit = row.gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0.001f);
            var b = row.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() => toggle());
            MenuKit.PassScroll(row, bladeScroll);
            var chevron = UIKit.Icon("Chevron", row, open ? "down" : "next", Theme.Text, 26);
            chevron.rectTransform.Place(-680, 0, 26, 26);
            var t = UIKit.Title("Title", row, title, 30, Theme.Text, TextAnchor.MiddleLeft);
            t.rectTransform.Place(-60, 0, 1176, 44);
            MenuKit.Shadowed(t, 0.9f);
            var n = UIKit.Label("Count", row, count + (count == 1 ? " deck" : " decks"), 18, Theme.TextDim, TextAnchor.MiddleRight);
            n.rectTransform.Place(600, 0, 180, 30);
            var line = UIKit.Panel("Line", row, new Color(1, 1, 1, 0.16f));
            line.raycastTarget = false;
            line.rectTransform.Place(40, 0, 900, 1);
            return top + 52;
        }

        /// <summary>Lays cells out five to a row from top (columns at screen x 46, 328, 610, 892 and 1174, tiles
        /// 264 x 300, 18 apart); returns the next free top.</summary>
        float BladeGrid(RectTransform list, List<Action<RectTransform>> cells, float top)
        {
            const float w = 264, h = 300, gap = 18;
            for (int i = 0; i < cells.Count; i++)
            {
                int col = i % 5, row = i / 5;
                var cell = UIKit.Rect("Cell" + i, list);
                cell.PlaceTop(-2 * (w + gap) + col * (w + gap), top + row * (h + gap), w, h);
                cells[i](cell);
            }
            int rows = (cells.Count + 4) / 5;
            return top + rows * (h + gap) + 4;
        }

        /// <summary>A deck tile: the shelf, the chosen glow under the box when it is the selected deck (by id), the
        /// live deck box (245), its 23 px name and mana symbols. Focus and hover light the box; only the chosen tile
        /// has the glow and the diamond.</summary>
        Button DeckBoxShell(RectTransform cell, string name, string artCard, string artSet, string colors, string title, bool selected, bool dim)
        {
            var shelf = MenuEase.Art("Shelf", cell, "play_decks/shelf", Color.white, 0, 0, 264, 300);
            if (shelf == null)
            {
                var plate = MenuKit.RoundPanel("Shelf", cell, new Color32(8, 9, 18, 200));
                plate.raycastTarget = false;
                plate.rectTransform.Fill();
            }
            if (selected)
            {
                var chosen = MenuEase.Art("Chosen", cell, "play_decks/chosen", Color.white, 0, 0, 264, 300);
                if (chosen == null)
                {
                    var f = MenuKit.Frame(cell, 2f);
                    f.color = Theme.Brass;
                }
            }
            DeckBoxView.Attach(cell, cell, 0, 32, 245, artCard, artSet, selected, dim);
            if (selected)
            {
                var mark = MenuEase.Art("ChosenMark", cell, "play_panel/layers/diamond", Color.white, 0, -82, 24, 24);
                if (mark == null) Diamond(cell, 0, true).anchoredPosition = new Vector2(0, -82);
            }
            var label = UIKit.Label("Name", cell, title, 23, dim ? Theme.TextDim : Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            label.raycastTarget = false;
            label.rectTransform.Place(0, -104, 248, 30);
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 14;
            label.resizeTextMaxSize = 23;
            MenuKit.Gems(cell, colors, 0, -133, 23);

            var hit = cell.gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0.001f);
            var b = cell.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            cell.name = name;
            MenuKit.PassScroll(cell, bladeScroll);
            PanelLidSound(b, name);
            var ring = FocusFrame(cell, 264, 300);
            var feel = cell.gameObject.AddComponent<PanelFeel>();
            feel.Focus = ring;
            return b;
        }

        void DeckBox(RectTransform cell, JObject d, bool pickable)
        {
            string id = d.Value<string>("id");
            var b = DeckBoxShell(cell, "Deck" + id, d.Value<string>("artCard"), d.Value<string>("artSet"), d.Value<string>("colors"),
                DisplayName(d.Value<string>("name")), id == bladeDeck, Missing(d) > 0);
            var fq = BladeQueue();
            if (Missing(d) > 0) MenuKit.Badge(cell, "MISSING " + Missing(d), Theme.Danger, Color.white, 0, 130, 140);
            else if (fq != null && fq.Format != null && FormatProblem(d, fq.Format) != null) MenuKit.Badge(cell, "NOT LEGAL", new Color32(120, 60, 40, 255), Color.white, 0, 130, 120);
            else if (IsStarterCopy(d)) MenuKit.Badge(cell, "STARTER", new Color32(16, 70, 78, 255), Color.white, 0, 130, 100);
            b.onClick.AddListener(() =>
            {
                if (!pickable) { toast("Random Duel draws one of these when you press PLAY.", Theme.Brass); return; }
                if (bladeDeck == id) return;          // already the chosen deck: nothing changes
                DeckChosenSound();
                bladeDeck = id;
                BuildPlayBlade();
            });
            tip.Attach(b, () => DisplayName(d.Value<string>("name")), () => Subtitle(d), null,
                () => Missing(d) > 0 ? "You haven't earned " + Missing(d) + " of its cards yet." : Problem(d) != null ? Problem(d) : null, Tooltip.Side.Above, 300);
        }

        /// <summary>A starter the player doesn't own: the free choice while they haven't picked one, locked once they
        /// have. (Their own copy is in My Decks, known by its deck id.)</summary>
        void StarterBox(RectTransform cell, JObject s, bool standard)
        {
            string name = s.Value<string>("name");
            bool canPick = !standard && NeedsStarter;
            string artCard = standard ? s.Value<string>("artCard") : s.Value<string>("commander");
            string artSet = standard ? s.Value<string>("artSet") : s.Value<string>("set");
            var b = DeckBoxShell(cell, "Starter" + (s.Value<string>("id") ?? "standard"), artCard, artSet, s.Value<string>("colors"), name, false, !canPick);
            if (canPick) MenuKit.Badge(cell, "FREE", MetaUI.Gold, new Color32(30, 22, 10, 255), 0, 130, 80);
            else MenuKit.Badge(cell, standard && NeedsStarter ? "WITH STARTER" : "LOCKED", new Color32(60, 62, 84, 255), Theme.Text, 0, 130, standard && NeedsStarter ? 140 : 96);
            b.onClick.AddListener(() =>
            {
                if (canPick) { InspectSound(); ConfirmStarter(s); }
                else if (standard && NeedsStarter) toast(name + " comes with your Commander starter. Pick one under Commander.", Theme.Ember);
                else toast("You picked your starter already. Open packs to earn cards and build more decks.", Theme.Ember);
            });
            tip.Attach(b, () => name, () => s.Value<string>("blurb"), null, null, Tooltip.Side.Above, 320);
        }

        // ------------------------------------------------------------------ the tabs, modes and queues (right)

        /// <summary>Places a rect in the panel by its top-left corner in the panel (400 x 1008, y down).</summary>
        static RectTransform SideAt(RectTransform rt, float x, float y, float w, float h)
        {
            return rt.Place(x + w / 2 - 200, PageH / 2 - y - h / 2, w, h);
        }

        static Sprite focusSprite;

        /// <summary>The keyboard focus outline: Art/play_panel/layers/focus nine-sliced 10 source pixels an edge,
        /// drawn 5 reference pixels wide (a plain white ring without the art). Hidden until focus arrives.</summary>
        static Graphic FocusFrame(Transform parent, float w, float h)
        {
            if (focusSprite == null)
            {
                var t = ArtSlots.Texture("play_panel/layers/focus");
                if (t != null)
                    focusSprite = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, new Vector4(10, 10, 10, 10));
            }
            Image img;
            if (focusSprite != null)
            {
                img = UIKit.Panel("Focus", parent, Color.white, focusSprite);
                img.type = Image.Type.Sliced;
                img.pixelsPerUnitMultiplier = 2f;
                img.fillCenter = false;
            }
            else
            {
                img = UIKit.Sliced("Focus", parent, "frame", Color.white);
                img.fillCenter = false;
            }
            img.raycastTarget = false;
            img.rectTransform.Fill();
            img.enabled = false;
            return img;
        }

        /// <summary>A clickable panel control: a clear target with the hover layer (above the backing, under the
        /// text and icon) and the focus outline (over everything, PanelFeel.Start puts it last).</summary>
        Button PanelButton(string name, Transform parent, float x, float y, float w, float h, Action click, out PanelFeel feel)
        {
            var rt = UIKit.Rect(name, parent);
            SideAt(rt, x, y, w, h);
            var hit = rt.gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0.001f);
            var b = rt.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            b.targetGraphic = hit;
            if (click != null) b.onClick.AddListener(() => click());
            feel = rt.gameObject.AddComponent<PanelFeel>();
            Graphic hover = MenuEase.Art("Hover", rt, "play_panel/layers/hover", Color.white, 0, 0, w, h);
            if (hover == null)
            {
                var plain = UIKit.Panel("Hover", rt, new Color(1, 1, 1, 0.06f));
                plain.raycastTarget = false;
                plain.rectTransform.Fill();
                hover = plain;
            }
            else hover.rectTransform.Fill();
            hover.enabled = false;
            feel.Hover = hover;
            feel.Focus = FocusFrame(rt, w, h);
            return b;
        }

        void BuildBladeSide(RectTransform side)
        {
            string[][] tabs = { new[] { "events", "Events" }, new[] { "find", "Find Match" }, new[] { "recent", "Recently Played" } };
            for (int i = 0; i < tabs.Length; i++)
            {
                string id = tabs[i][0];
                bool on = id == bladeTab;
                PanelFeel feel;
                var tab = PanelButton("Tab" + id, side, 8 + 130 * i, 8, 124, 128, () =>
                {
                    if (bladeTab == id) return;         // the tab already showing: nothing to change
                    BladeTabChangeSound(id);
                    bladeTab = id;
                    bladeEvent = null;                  // Events and Recently Played start with no row picked
                    bladeRecent = -1;
                    if (id == "find")
                    {
                        // back to Find Match's own pick (an event or recent game never changes it)
                        string saved = PlayerPrefs.GetString(PrefQueue, "");
                        if (QueueById(saved) != null && QueueById(saved).Works) { bladeQueue = saved; bladeMode = QueueById(saved).Mode; }
                        bladeDeck = null;
                    }
                    bladeContentT = 0f;                 // only the incoming tab's contents come up
                    BuildPlayBlade();
                }, out feel);
                BladeTabSound(tab, id);
                if (on)
                {
                    var active = MenuEase.Art("Active", tab.transform, "play_panel/layers/tab-active", Color.white, 0, 0, 124, 128);
                    if (active != null) active.transform.SetSiblingIndex(0);
                }
                var wrap = UIKit.Rect("EmblemWrap", tab.transform).Fill();
                var group = wrap.gameObject.AddComponent<CanvasGroup>();
                group.blocksRaycasts = false;
                ArtSlots.Icon("Icon", wrap, id == "find" ? "findmatch" : id, Color.white, 58).anchoredPosition = new Vector2(0, 20);
                feel.Wrapper = group;
                feel.Active = on;
                var t = UIKit.Label("Label", tab.transform, tabs[i][1], 17, on ? Color.white : Theme.TextDim, TextAnchor.MiddleCenter, FontStyle.Bold);
                t.raycastTarget = false;
                t.rectTransform.Place(0, -32, 124, 30);
                if (on)
                {
                    var line = UIKit.Panel("Underline", tab.transform, Theme.Aether);
                    line.raycastTarget = false;
                    line.rectTransform.Place(0, -60, 110, 4);
                }
            }

            if (bladeTab == "events") BuildBladeEvents(side);
            else if (bladeTab == "recent") BuildBladeRecent(side);
            else BuildBladeQueues(side);
        }

        /// <summary>A section label in the queue band ("AVAILABLE NOW", "COMING SOON"), 26 tall, with its rule.</summary>
        static void BandLabel(Transform side, string name, string text, float top)
        {
            var t = UIKit.Label(name, side, text, 14, Theme.TextDim, TextAnchor.MiddleLeft, FontStyle.Bold);
            t.raycastTarget = false;
            SideAt(t.rectTransform, 16, top, 368, 26);
            var rule = UIKit.Panel(name + "Rule", side, new Color(1, 1, 1, 0.12f));
            rule.raycastTarget = false;
            SideAt(rule.rectTransform, 160, top + 13, 224, 1);
        }

        void BuildBladeQueues(Transform side)
        {
            for (int i = 0; i < PlayModes.Length; i++)
            {
                string id = PlayModes[i][0];
                bool on = id == bladeMode;
                PanelFeel feel;
                var tile = PanelButton("Mode" + id, side, 8 + 130 * i, 154, 124, 160, () => SelectMode(id), out feel);
                if (on)
                {
                    var active = MenuEase.Art("Active", tile.transform, "play_panel/layers/mode-active", Color.white, 0, 0, 124, 160);
                    if (active != null) active.transform.SetSiblingIndex(0);
                    else
                    {
                        var bar = UIKit.Panel("TopLine", tile.transform, Theme.Ember);
                        bar.raycastTarget = false;
                        bar.rectTransform.Place(0, 78, 110, 4);
                    }
                }
                // the emblem on its own wrapper: 76% while another mode is chosen, whole under the pointer or chosen
                var wrap = UIKit.Rect("EmblemWrap", tile.transform).Fill();
                var group = wrap.gameObject.AddComponent<CanvasGroup>();
                group.blocksRaycasts = false;
                ArtSlots.Icon("Emblem", wrap, id, Color.white, 88).anchoredPosition = new Vector2(0, 15);   // centre at panel y 219
                feel.Wrapper = group;
                feel.Active = on;
                var t = UIKit.Label("Label", tile.transform, PlayModes[i][1], 19, on ? Color.white : Theme.TextDim, TextAnchor.MiddleCenter, FontStyle.Bold);
                t.raycastTarget = false;
                t.rectTransform.Place(0, -56, 124, 30);
            }

            var queues = PlayQueues.Where(q => q.Mode == bladeMode).ToList();
            // the open queues, then the format queues (Standard Play...) under their own band, then any still coming
            var open = queues.Where(q => q.Works && q.Format == null).ToList();
            var byFormat = queues.Where(q => q.Works && q.Format != null).ToList();
            var soon = queues.Where(q => !q.Works).ToList();
            float top = 324;
            BandLabel(side, "AvailableNow", "AVAILABLE NOW", top);
            top += 26;
            foreach (var q in open) { QueueRow(side, q, top); top += 62; }
            if (byFormat.Count > 0)
            {
                BandLabel(side, "ByFormat", "BY FORMAT  ·  VS AI", top);
                top += 26;
                foreach (var q in byFormat) { QueueRow(side, q, top); top += 62; }
            }
            if (soon.Count > 0)
            {
                BandLabel(side, "ComingSoon", "COMING SOON", top);
                top += 26;
                foreach (var q in soon) { QueueRow(side, q, top); top += 62; }
            }

            var chosen = QueueById(bladeQueue);
            if (bladeMode == "ranked" && chosen != null && chosen.Ladder != null)
                BladeRankStrip(side, chosen.Ladder, PageH / 2 - (top + 8) - 85);    // the ladder under the three queues
            else if (bladeMode == "commander" && chosen != null && top + 120 <= 812)
                SeatHelp(side, chosen, top + 8);
        }

        /// <summary>Commander's seat help under its queues: how many seats the chosen queue has and what setup asks.</summary>
        void SeatHelp(Transform side, PlayQueue q, float top)
        {
            var box = UIKit.Panel("SeatHelp", side, new Color32(14, 18, 38, 200));
            box.raycastTarget = false;
            float h = Mathf.Min(150, 804 - top);
            SideAt(box.rectTransform, 16, top, 368, h);
            string seats = q.Id == "commander-four" ? "Four seats" : "Two seats";
            string ask = q.Id == "commander-four" ? "Choose three AI opponents in setup." : q.Watch ? "Two AIs play while you watch." : q.Format != null ? "Your opponent is found when the game starts." : "Set your AI opponent in setup.";
            var a = UIKit.Label("Caption", box.transform, "COMMANDER", 14, MetaUI.Gold, TextAnchor.MiddleCenter, FontStyle.Bold);
            a.rectTransform.Place(0, h / 2 - 26, 340, 20);
            var b = UIKit.Title("Seats", box.transform, seats, 22, MetaUI.Gold);
            b.rectTransform.Place(0, h / 2 - 58, 340, 30);
            var c = UIKit.Label("Ask", box.transform, ask, 17, Theme.Text, TextAnchor.MiddleCenter);
            c.rectTransform.Place(0, h / 2 - 94, 340, 40);
        }

        /// <summary>One queue row (58 tall at x 16): the diamond (hollow, or filled when chosen), the name, the warm
        /// inlay when chosen, SOON with a lock for queues that aren't open, a ranked queue's rank emblem.</summary>
        void QueueRow(Transform side, PlayQueue q, float top)
        {
            bool on = q.Works && q.Id == bladeQueue;
            PanelFeel feel;
            var row = PanelButton("Queue" + q.Id, side, 16, top, 368, 58, () => PickQueue(q), out feel);
            if (on)
            {
                var inlay = MenuEase.Art("Active", row.transform, "play_panel/layers/queue-active", Color.white, 0, 0, 368, 58);
                if (inlay == null)
                {
                    var plain = UIKit.Panel("Active", row.transform, new Color32(46, 34, 20, 255));
                    plain.raycastTarget = false;
                    plain.rectTransform.Fill();
                    inlay = plain;
                }
                inlay.transform.SetSiblingIndex(0);
            }
            else
            {
                var back = UIKit.Panel("Back", row.transform, new Color32(14, 16, 32, 200));
                back.raycastTarget = false;
                back.rectTransform.Fill();
                back.transform.SetSiblingIndex(0);
            }
            if (!q.Works)
            {
                ArtSlots.Icon("Lock", row.transform, "lock", Theme.TextDim, 22).anchoredPosition = new Vector2(-184 + 26, 0);
            }
            else if (on)
            {
                var mark = MenuEase.Art("Diamond", row.transform, "play_panel/layers/diamond", Color.white, -184 + 26, 0, 24, 24);
                if (mark == null) Diamond(row.transform, -184 + 26, true);
            }
            else Diamond(row.transform, -184 + 26, false);
            var t = UIKit.Label("Label", row.transform, q.Name, 21, q.Works ? Color.white : Theme.TextDim, TextAnchor.MiddleLeft, on ? FontStyle.Bold : FontStyle.Normal);
            t.raycastTarget = false;
            t.rectTransform.Place(-184 + 52 + 130, 0, 260, 40);
            if (!q.Works) MenuKit.Badge(row.transform, "SOON", new Color32(54, 58, 92, 255), Theme.Text, 140, 0, 60);
            else if (q.Ladder != null)
            {
                var mini = RankArt.Emblem("RankEmblem", row.transform, q.Ladder, 50);
                mini.anchoredPosition = new Vector2(150, 0);
            }
            tip.Attach(row, () => q.Name, () => q.Blurb, null, null, Tooltip.Side.Left, 320);
        }

        /// <summary>A queue row pressed. A SOON queue only says so: the chosen queue, the status, PLAY and the saved
        /// queue stay as they were.</summary>
        void PickQueue(PlayQueue q)
        {
            if (!q.Works) { toast(q.Name + " isn't open yet. " + q.Blurb, Theme.Ember); return; }
            if (bladeQueue == q.Id) return;
            if (q.Ladder == Ranked.FourPlayer) FourLadderSound();
            bladeQueue = q.Id;
            PlayerPrefs.SetString(PrefQueue, q.Id);
            PlayerPrefs.Save();
            BuildPlayBlade();
        }

        void SelectMode(string mode)
        {
            if (bladeMode == mode) return;
            if (mode == "ranked") RankedModeSound();
            bladeMode = mode;
            var keep = QueueById(bladeQueue);
            if (keep == null || keep.Mode != mode || !keep.Works)
                bladeQueue = (PlayQueues.FirstOrDefault(q => q.Mode == mode && q.Works) ?? PlayQueues.First(q => q.Mode == mode)).Id;
            PlayerPrefs.SetString(PrefQueue, bladeQueue);
            PlayerPrefs.Save();
            bladeContentT = 0f;                 // 115 ms: the new mode's contents come up inside the fixed panel
            BuildPlayBlade();
        }

        static RectTransform Diamond(Transform parent, float x, bool on)
        {
            var outer = UIKit.Panel("Diamond", parent, on ? MetaUI.Gold : new Color(1, 1, 1, 0.55f));
            outer.raycastTarget = false;
            outer.rectTransform.Place(x, 0, 17, 17);
            outer.rectTransform.localEulerAngles = new Vector3(0, 0, 45);
            var inner = UIKit.Panel("Fill", outer.transform, on ? new Color32(255, 236, 170, 255) : new Color32(14, 16, 32, 255));
            inner.raycastTarget = false;
            inner.rectTransform.Fill(on ? 4 : 2);
            return outer.rectTransform;
        }

        void BuildBladeEvents(Transform side)
        {
            var rows = new List<string[]>();
            foreach (var e in Catalog.List("home.events"))
                rows.Add(new[] { e.Value<string>("id"), e.Value<string>("title"), e.Value<string>("text"), "open" });
            rows.AddRange(SoonEvents.Select(e => new[] { e[0], e[1], e[2], SpecialEvents.Contains(e[0]) ? "open" : "soon" }));
            for (int i = 0; i < rows.Count && i < 7; i++)
            {
                string id = rows[i][0], title = rows[i][1];
                bool open = rows[i][3] == "open";
                bool on = open && id == bladeEvent;
                PanelFeel feel;
                var row = PanelButton("PlayEvent" + id, side, 16, 152 + i * 94, 368, 84, () => PickEvent(id, title, open), out feel);
                if (on)
                {
                    var inlay = MenuEase.Art("Active", row.transform, "play_panel/layers/queue-active", Color.white, 0, 0, 368, 84);
                    if (inlay != null) inlay.transform.SetSiblingIndex(0);
                }
                else
                {
                    var back = UIKit.Panel("Back", row.transform, new Color32(14, 16, 32, 200));
                    back.raycastTarget = false;
                    back.rectTransform.Fill();
                    back.transform.SetSiblingIndex(0);
                }
                ArtSlots.Icon("Emblem", row.transform, id + "-event", open ? Color.white : new Color(1, 1, 1, 0.6f), 66).anchoredPosition = new Vector2(-142, 0);
                var t = UIKit.Label("Title", row.transform, title, 21, open ? Color.white : Theme.TextDim, TextAnchor.MiddleLeft, FontStyle.Bold);
                t.raycastTarget = false;
                t.rectTransform.Place(46, 14, 260, 30);
                var s = UIKit.Label("Text", row.transform, rows[i][2], 15, Theme.TextDim, TextAnchor.UpperLeft);
                s.raycastTarget = false;
                s.rectTransform.Place(46, -16, 260, 40);
                if (on)
                {
                    var mark = MenuEase.Art("Diamond", row.transform, "play_panel/layers/diamond", Color.white, 152, 24, 24, 24);
                    if (mark == null) Diamond(row.transform, 152, true).anchoredPosition = new Vector2(152, 24);
                }
                else MenuKit.Badge(row.transform, open ? "OPEN" : "SOON", open ? Theme.Aether : new Color32(54, 58, 92, 255), open ? new Color32(8, 20, 24, 255) : Theme.Text, 148, 26, 60);
            }
        }

        /// <summary>An event row pressed: an open event becomes the pick PLAY uses (its own duel kind and deck); one
        /// that isn't open only says so.</summary>
        void PickEvent(string id, string title, bool open)
        {
            if (!open) { toast(title + " is coming. It isn't open yet.", Theme.Ember); return; }
            if (bladeEvent == id) return;
            EventDetailSound();
            bladeEvent = id;
            if (IsLimitedEvent(id))
            {
                send(new { type = "limited_list" });       // the run in progress, for the status lines
            }
            else if (id == "gauntlet")
            {
                // the Gauntlet plays one of your decks, of either kind: the deck list follows the deck you play with
                var live = Profile.GauntletLive;
                var d = Find(live != null ? live.Deck : bladeDeck ?? PlayDeckId);
                bladeQueue = d != null && IsConstructed(d) ? "bot-match" : "commander-bot";
                if (live != null && d != null) bladeDeck = live.Deck;
            }
            else if (id != "random")
            {
                var q = QueueById(id == "sixty" ? "bot-match" : "commander-bot");
                var d = Find(bladeDeck);
                if (d == null || IsConstructed(d) == q.Commander) bladeDeck = null;   // the event's own kind of deck
                bladeQueue = q.Id;          // for the deck list; Find Match's saved pick is left alone
            }
            bladeContentT = 0f;
            BuildPlayBlade();
        }

        /// <summary>Recently Played, newest first. <paramref name="withGone"/>: also the rows whose deck has gone since
        /// (shown as unavailable rather than silently dropped while the tab is open).</summary>
        List<JObject> RecentPlays(bool withGone = false)
        {
            try
            {
                var a = JArray.Parse(PlayerPrefs.GetString(PrefRecentPlay, "[]"));
                return a.OfType<JObject>().Where(r => QueueById(r.Value<string>("queue")) != null && (withGone || IsMine(Find(r.Value<string>("deck"))))).ToList();
            }
            catch (Exception) { return new List<JObject>(); }
        }

        void NoteRecentPlay(string queue, string deck)
        {
            var list = RecentPlays().Where(r => !(r.Value<string>("queue") == queue && r.Value<string>("deck") == deck)).Take(5).ToList();
            list.Insert(0, new JObject { ["queue"] = queue, ["deck"] = deck });
            PlayerPrefs.SetString(PrefRecentPlay, new JArray(list).ToString(Newtonsoft.Json.Formatting.None));
            PlayerPrefs.Save();
        }

        void BuildBladeRecent(Transform side)
        {
            var recent = RecentPlays(true);
            if (recent.Count == 0)
            {
                var none = UIKit.Label("NoRecent", side, "Nothing yet. The queues and decks of your games show up here, ready to play again.", 19, Theme.TextDim);
                SideAt(none.rectTransform, 30, 200, 340, 120);
                return;
            }
            for (int i = 0; i < recent.Count && i < 6; i++)
            {
                var r = recent[i];
                var q = QueueById(r.Value<string>("queue"));
                var d = Find(r.Value<string>("deck"));
                bool gone = !IsMine(d);
                int index = i;
                bool on = index == bladeRecent;
                PanelFeel feel;
                var row = PanelButton("Recent" + i, side, 16, 152 + i * 109, 368, 95, () =>
                {
                    if (bladeRecent == index) return;
                    DeckChosenSound();
                    bladeRecent = index;
                    bladeQueue = q.Id; bladeMode = q.Mode;
                    if (!gone) bladeDeck = r.Value<string>("deck");
                    bladeContentT = 0f;
                    BuildPlayBlade();
                }, out feel);
                if (on)
                {
                    var inlay = MenuEase.Art("Active", row.transform, "play_panel/layers/queue-active", Color.white, 0, 0, 368, 95);
                    if (inlay != null) inlay.transform.SetSiblingIndex(0);
                }
                else
                {
                    var back = UIKit.Panel("Back", row.transform, new Color32(14, 16, 32, 200));
                    back.raycastTarget = false;
                    back.rectTransform.Fill();
                    back.transform.SetSiblingIndex(0);
                }
                if (!gone)
                {
                    PanelLidSound(row, "Recent" + i);
                    DeckBoxView.Attach(row, row.transform, -136, 0, 88, d.Value<string>("artCard"), d.Value<string>("artSet"));
                }
                var t = UIKit.Label("Deck", row.transform, gone ? "Deck no longer available" : DisplayName(d.Value<string>("name")), 20, gone ? Theme.TextDim : Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
                t.raycastTarget = false;
                t.rectTransform.Place(46, 14, 260, 30);
                var s = UIKit.Label("Queue", row.transform, q.Name, 16, Theme.TextDim, TextAnchor.MiddleLeft);
                s.raycastTarget = false;
                s.rectTransform.Place(46, -16, 260, 26);
                if (on)
                {
                    var mark = MenuEase.Art("Diamond", row.transform, "play_panel/layers/diamond", Color.white, 160, 0, 24, 24);
                    if (mark == null) Diamond(row.transform, 160, true);
                }
            }
        }

        /// <summary>PLAY in the panel: checks the pick again (queue, ownership, copies, kind, rules for Ranked), then
        /// opens battle setup (or the watch setup). Nothing is committed here: Start Game in setup is the commitment.</summary>
        void BladePlay()
        {
            if (setupOpen || StartingGame) return;          // a second press while setup opens
            string action;
            Action act;
            string blocker = BladeBlocker(out action, out act);
            if (blocker != null)
            {
                // the reason in full (the status line is short), and where the way out is
                var d0 = Find(bladeDeck);
                string why = d0 != null && Missing(d0) > 0 && blocker.StartsWith("This deck has") ? "This deck has " + Missing(d0) + " cards you haven't earned yet"
                           : d0 != null && blocker.StartsWith("Ranked needs") ? "Ranked needs a deck that follows its format's rules: " + Problem(d0)
                           : blocker;
                if (why.Length > 0) toast(why.TrimEnd('.') + "." + (action != null ? " " + action + " is beside it." : ""), Theme.Ember);
                return;
            }
            if (bladeTab == "events" && bladeEvent == "random")
            {
                bladeOpen = false;
                setupFromBlade = true;
                PlayMode("random");         // draws one ready deck, once, and opens setup on it
                return;
            }
            if (bladeTab == "events" && (IsLimitedEvent(bladeEvent) || bladeEvent == "gauntlet"))
            {
                string ev = bladeEvent;
                if (ev == "gauntlet" && Profile.GauntletLive == null) { PlayerPrefs.SetString(PrefPlayDeck, bladeDeck); PlayerPrefs.Save(); }
                OpenEvent(ev);
                setupFromBlade = true;      // Close goes back to the Play menu
                return;
            }
            var q = BladeQueue();
            if (q == null) return;
            if (q.Watch)
            {
                setupFromBlade = true;
                OpenWatchSetup(!q.Commander);
                return;
            }
            Ranked.Pending = q.Ladder;      // a ranked queue: the game counts toward that ladder
            playFormat = q.Format;          // a format queue: both decks follow its rules
            playFormatQueue = q.Format != null ? q.Id : null;
            fourPlayer = q.Id == "commander-four" || q.Ladder == Ranked.FourPlayer;
            PlayerPrefs.SetString(PrefPlayDeck, bladeDeck);
            PlayerPrefs.Save();
            bladeOpen = false;          // Recently Played notes the game once it has started (MainMenu.OnGameStarted)
            setupFromBlade = true;
            setupQueueName = q.Ladder == null ? q.Name : null;
            OpenBattleSetup();
        }
    }

    /// <summary>Hover and keyboard focus for one Play panel control: the hover layer while the pointer is on it,
    /// the focus outline only for keyboard or pad focus (a click that selects it doesn't count), and the emblem's
    /// wrapper at 76% unless the control is the chosen one or under the pointer.</summary>
    public sealed class PanelFeel : MonoBehaviour, UnityEngine.EventSystems.IPointerEnterHandler, UnityEngine.EventSystems.IPointerExitHandler,
                                    UnityEngine.EventSystems.ISelectHandler, UnityEngine.EventSystems.IDeselectHandler
    {
        public Graphic Hover, Focus;
        public CanvasGroup Wrapper;
        public bool Active;
        bool over, focused;

        void Start()
        {
            if (Focus != null) Focus.transform.SetAsLastSibling();     // over the highlight and the text
            Apply();
        }

        public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData e) { over = true; Apply(); }
        public void OnPointerExit(UnityEngine.EventSystems.PointerEventData e) { over = false; Apply(); }
        public void OnSelect(UnityEngine.EventSystems.BaseEventData e) { focused = !(e is UnityEngine.EventSystems.PointerEventData); Apply(); }
        public void OnDeselect(UnityEngine.EventSystems.BaseEventData e) { focused = false; Apply(); }
        void OnDisable() { over = focused = false; }

        void Apply()
        {
            if (Hover != null) Hover.enabled = over;
            if (Focus != null) Focus.enabled = focused;
            if (Wrapper != null) Wrapper.alpha = Active || over ? 1f : 0.76f;
        }
    }
}
