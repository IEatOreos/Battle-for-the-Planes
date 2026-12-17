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
        }

        static readonly string[][] PlayModes = { new[] { "ranked", "Ranked" }, new[] { "play", "Play" }, new[] { "commander", "Commander" } };

        const string Online = "Games against other players are coming. Bot Match plays the same decks against the AI today.";

        static readonly PlayQueue[] PlayQueues =
        {
            new PlayQueue { Id = "constructed-ranked", Mode = "ranked", Name = "Constructed Ranked", Works = true, Ladder = Ranked.Constructed,
                            Blurb = "Climb the Constructed ladder with a 60-card deck against players near your rank: a win adds BP, a loss takes BP away. Bronze to Mythic." },
            new PlayQueue { Id = "commander-ranked", Mode = "ranked", Name = "Commander Ranked", Works = true, Commander = true, Ladder = Ranked.Commander,
                            Blurb = "Climb the Commander ladder one on one with a Commander deck against players near your rank: a win adds BP, a loss takes BP away. Bronze to Mythic." },
            new PlayQueue { Id = "fourplayer-ranked", Mode = "ranked", Name = "Four-Player Ranked", Works = true, Commander = true, Ladder = Ranked.FourPlayer,
                            Blurb = "A Commander free-for-all with three players near your rank, on its own ladder. Scored by place: 1st earns the most BP, 2nd a little, 3rd and 4th lose some. Bronze to Mythic." },
            new PlayQueue { Id = "standard-play", Mode = "play", Name = "Standard Play", Blurb = Online },
            new PlayQueue { Id = "alchemy-play", Mode = "play", Name = "Alchemy Play", Blurb = Online },
            new PlayQueue { Id = "historic-play", Mode = "play", Name = "Historic Play", Blurb = Online },
            new PlayQueue { Id = "pioneer-play", Mode = "play", Name = "Pioneer Play", Blurb = Online },
            new PlayQueue { Id = "timeless-play", Mode = "play", Name = "Timeless Play", Blurb = Online },
            new PlayQueue { Id = "bot-match", Mode = "play", Name = "Bot Match", Works = true, Blurb = "A 60-card game against your AI opponent." },
            new PlayQueue { Id = "watch-ai", Mode = "play", Name = "Watch AI vs AI", Works = true, Watch = true,
                            Blurb = "Two AIs play 60-card decks while you watch, at 1x, 2x or 4x. A testing ground: every game is logged." },
            new PlayQueue { Id = "commander-play", Mode = "commander", Name = "Commander Play", Commander = true, Blurb = Online },
            new PlayQueue { Id = "commander-four", Mode = "commander", Name = "Four-Player Commander", Works = true, Commander = true,
                            Blurb = "You and three AI opponents in a Commander free-for-all: 40 life, 21 commander damage knocks a player out, last one standing wins." },
            new PlayQueue { Id = "commander-bot", Mode = "commander", Name = "Commander Bot Match", Works = true, Commander = true, Blurb = "A Commander game against your AI opponent: 100 cards, 40 life." },
            new PlayQueue { Id = "watch-ai-commander", Mode = "commander", Name = "Watch AI vs AI", Works = true, Commander = true, Watch = true,
                            Blurb = "Two AIs play Commander while you watch, at 1x, 2x or 4x. A testing ground: every game is logged." },
        };

        // events beyond the three on Home (catalog home.events): listed, not open yet
        static readonly string[][] SoonEvents =
        {
            new[] { "quick-draft", "Quick Draft", "Draft against AI drafters, then play your deck" },
            new[] { "sealed", "Sealed", "Build a deck from six packs" },
            new[] { "cube", "Cube Draft", "Draft from a hand-picked cube of cards" },
            new[] { "gauntlet", "Planeswalker Gauntlet", "Beat every AI difficulty in a row" },
        };

        bool bladeOpen, bladeMineOpen = true, bladeStartersOpen = true;
        string bladeTab = "find", bladeMode, bladeQueue, bladeDeck;
        float bladeScrollPos = 1f;
        ScrollRect bladeScroll;

        // The Play menu's shell stays mounted from the opening press until it has really closed: the shade, the deck
        // area, the panel with its seam, close control, status and Play. Changing tab, mode, queue, deck or fold
        // replaces only the deck area's and the side's insides, so Home never shows through a refresh.
        RectTransform bladeRoot, bladeDecks, bladeTravel, bladeSide;
        Image bladeShade;
        CanvasGroup bladeDeckGroup, bladeTravelGroup, bladeSideGroup, homePlayGroup;
        Button bladePlay, homePlay;
        Text bladeStatus;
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
            bladeScrollPos = 1f;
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

        void BuildPlayBlade()
        {
            if (!bladeOpen || decks == null) return;
            if (bladeScroll != null) bladeScrollPos = bladeScroll.verticalNormalizedPosition;
            if (tip != null) tip.Hide();
            bladeDeck = BladeDeckId();
            if (bladeRoot == null) BuildBladeShell();
            UIKit.Clear(bladeDecks);
            UIKit.Clear(bladeSide);
            BuildBladeDecks(bladeDecks);
            BuildBladeSide(bladeSide);
            UpdateBladePlay();
            bladeAtRest = false;        // drawn again in full: Home under it may be new (its Play hidden again)
            BladeTick(0f);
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
            var side = UIKit.Panel("Side", bladeTravel, new Color32(6, 9, 20, 255));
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

            bladeStatus = UIKit.Label("PlayStatus", bladeTravel, "", 17, Theme.TextDim, TextAnchor.MiddleCenter);
            bladeStatus.font = Theme.FontMedium;
            bladeStatus.raycastTarget = false;
            bladeStatus.rectTransform.Place(760, -366, 380, 26);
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

        /// <summary>The status over Play and its faded face while the queue or deck can't start a game. Pressing it
        /// then still explains why (BladePlay).</summary>
        void UpdateBladePlay()
        {
            var q = QueueById(bladeQueue);
            var d = Find(bladeDeck);
            bool illegal = q != null && q.Ladder != null && Problem(d) != null;     // ranked needs a legal deck
            bool ready = q != null && q.Works && (q.Watch || (d != null && Missing(d) == 0 && !illegal));
            bladeStatus.text = q == null ? "" : !q.Works ? q.Name + " isn't open yet"
                : q.Watch ? q.Name + "  ·  pick both decks next"
                : d == null ? "Pick a deck" : Missing(d) > 0 ? "This deck has cards you haven't earned"
                : illegal ? "Ranked needs a deck that follows its format's rules" : q.Name + "  ·  " + DisplayName(d.Value<string>("name"));
            bladeStatus.color = ready ? (Color)new Color32(0xAA, 0xB7, 0xCE, 255) : Theme.Ember;
            bladePlay.GetComponent<CanvasGroup>().alpha = ready ? 1f : 0.55f;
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
        }

        /// <summary>Clears the overlay (pop-up windows, the deck editor, the Play menu) and forgets the Play menu.</summary>
        void ClearOverlay()
        {
            UIKit.Clear(overlay);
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

        // ------------------------------------------------------------------ the decks (left)

        void BuildBladeDecks(RectTransform area)
        {
            // a scrolling column: the sections are placed from the top by hand (no layout groups)
            var view = UIKit.Panel("DeckScroll", area, new Color(0, 0, 0, 0.001f));
            view.rectTransform.Place(-30, 40, 1460, 840);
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
            var q = QueueById(bladeQueue);
            float top = 0;
            var mine = decks.OfType<JObject>().Where(d => IsMine(d) && FitsQueue(d))
                .OrderBy(d => { int i = Profile.Data.RecentDecks.IndexOf(d.Value<string>("id")); return i < 0 ? int.MaxValue : i; })
                .ThenBy(d => DisplayName(d.Value<string>("name"))).ToList();

            top = BladeSection(list, "MyDecks", "My Decks", mine.Count, bladeMineOpen, () => { bladeMineOpen = !bladeMineOpen; BuildPlayBlade(); }, top);
            if (bladeMineOpen)
            {
                if (mine.Count == 0)
                {
                    var none = UIKit.Label("NoDecks", list, q.Commander
                        ? "No Commander deck of your own yet. Pick your starter below."
                        : "No 60-card deck of your own yet. Build one on the Decks page from the cards you earn.", 21, Theme.TextDim, TextAnchor.MiddleLeft);
                    none.rectTransform.PlaceTop(0, top, 1380, 50);
                    top += 70;
                }
                else top = BladeGrid(list, mine.Select(d => (Action<RectTransform>)(cell => DeckBox(cell, d))).ToList(), top);
            }

            var starters = q.Commander ? Catalog.List("starters.commander").ToList()
                                       : (StarterStandard != null ? new List<JObject> { StarterStandard } : new List<JObject>());
            top = BladeSection(list, "StarterDecks", "Starter Decks", starters.Count, bladeStartersOpen, () => { bladeStartersOpen = !bladeStartersOpen; BuildPlayBlade(); }, top + 10);
            if (bladeStartersOpen)
            {
                string intro = NeedsStarter
                    ? (q.Commander ? "Pick one Commander starter to begin. It becomes your own deck, and the 60-card " + (StarterStandard != null ? StarterStandard.Value<string>("name") : "Standard starter") + " comes with it. Every other deck is built from cards you earn."
                                   : "The 60-card starter comes with your Commander starter. Switch to Commander to pick one.")
                    : "Your starter decks are in My Decks. Open packs to earn cards and build more.";
                var t = UIKit.Label("StarterIntro", list, intro, 20, Theme.TextDim, TextAnchor.UpperLeft);
                t.rectTransform.PlaceTop(0, top, 1380, 56);
                top += 64;
                top = BladeGrid(list, starters.Select(s => (Action<RectTransform>)(cell => StarterBox(cell, s, !q.Commander))).ToList(), top);
            }

            list.sizeDelta = new Vector2(0, top + 20);
            bladeScroll.verticalNormalizedPosition = bladeScrollPos;

            // Edit Deck, bottom left
            var edit = MenuKit.Btn("EditDeck", area, "Edit Deck", () => { if (bladeDeck != null) { bladeOpen = false; ClearOverlay(); OpenBuilder(bladeDeck); } }, 28);
            edit.GetComponent<RectTransform>().Place(-540, -444, 300, 76);
            edit.interactable = bladeDeck != null;
        }

        /// <summary>A section title that folds its section open and shut. Returns the next free top.</summary>
        float BladeSection(RectTransform list, string name, string title, int count, bool open, Action toggle, float top)
        {
            var row = UIKit.Rect(name, list);
            row.PlaceTop(0, top, 1400, 76);
            var hit = row.gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0.001f);
            var b = row.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() => toggle());
            MenuKit.PassScroll(row, bladeScroll);
            var chevron = UIKit.Icon("Chevron", row, open ? "down" : "next", Theme.Text, 34);
            chevron.rectTransform.Place(-670, 0, 34, 34);
            var t = UIKit.Title("Title", row, title, 46, Theme.Text, TextAnchor.MiddleLeft);
            t.rectTransform.Place(-60, 0, 1160, 70);
            MenuKit.Shadowed(t, 0.9f);
            var n = UIKit.Label("Count", row, count + (count == 1 ? " deck" : " decks"), 18, Theme.TextDim, TextAnchor.MiddleRight);
            n.rectTransform.Place(600, 0, 180, 30);
            var line = UIKit.Panel("Line", row, new Color(1, 1, 1, 0.16f));
            line.raycastTarget = false;
            line.rectTransform.Place(0, -38, 1400, 2);
            return top + 92;
        }

        /// <summary>Lays cells out five to a row from top; returns the next free top.</summary>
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
            return top + rows * (h + gap) + 6;
        }

        /// <summary>Clickable deck with a live art wrap, name and mana colors.</summary>
        Button DeckBoxShell(RectTransform cell, string name, string artCard, string artSet, string colors, string title, bool selected, bool dim)
        {
            DeckBoxView.Attach(cell, cell, 0, 32, 245, artCard, artSet, selected, dim);
            MenuKit.Gems(cell, colors, 0, -66, 28);
            var plate = MenuKit.RoundPanel("NamePlate", cell, new Color32(8, 9, 18, 240));
            plate.rectTransform.Place(0, -118, 262, 56);
            plate.raycastTarget = false;
            var label = UIKit.Label("Name", plate.transform, title, 21, dim ? Theme.TextDim : Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            label.rectTransform.Fill(6);
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 13;
            label.resizeTextMaxSize = 21;
            if (selected)
            {
                var f = MenuKit.Frame(cell, 2f);
                f.color = Theme.Brass;
                var halo = MenuKit.Halo(cell, Theme.Brass, 14f);
                halo.gameObject.SetActive(true);
                halo.transform.SetAsFirstSibling();
            }

            var hit = cell.gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0.001f);
            var b = cell.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            cell.name = name;
            MenuKit.PassScroll(cell, bladeScroll);
            BoxLidSound(b, name);
            return b;
        }

        void DeckBox(RectTransform cell, JObject d)
        {
            string id = d.Value<string>("id");
            var b = DeckBoxShell(cell, "Deck" + id, d.Value<string>("artCard"), d.Value<string>("artSet"), d.Value<string>("colors"),
                DisplayName(d.Value<string>("name")), id == bladeDeck, Missing(d) > 0);
            if (Missing(d) > 0) MenuKit.Badge(cell, "MISSING " + Missing(d), Theme.Danger, Color.white, 0, 120, 140);
            b.onClick.AddListener(() =>
            {
                bladeDeck = id;
                BuildPlayBlade();
            });
            tip.Attach(b, () => DisplayName(d.Value<string>("name")), () => Subtitle(d), null,
                () => Missing(d) > 0 ? "You haven't earned " + Missing(d) + " of its cards yet." : null, Tooltip.Side.Above, 300);
        }

        /// <summary>A starter: the player's own copy when they have it, the choice while they haven't picked
        /// one, or locked once they picked another.</summary>
        void StarterBox(RectTransform cell, JObject s, bool standard)
        {
            string name = s.Value<string>("name");
            var own = decks.OfType<JObject>().FirstOrDefault(d => IsMine(d) && DisplayName(d.Value<string>("name")) == name);
            bool canPick = !standard && own == null && NeedsStarter;
            bool locked = own == null && !canPick;
            string artCard = standard ? s.Value<string>("artCard") : s.Value<string>("commander");
            string artSet = standard ? s.Value<string>("artSet") : s.Value<string>("set");
            string id = own != null ? own.Value<string>("id") : null;
            var b = DeckBoxShell(cell, "Starter" + (s.Value<string>("id") ?? "standard"), artCard, artSet, s.Value<string>("colors"), name,
                id != null && id == bladeDeck, locked);
            if (own != null) MenuKit.Badge(cell, "YOURS", Theme.Aether, new Color32(8, 20, 24, 255), 0, 120, 90);
            else if (canPick) MenuKit.Badge(cell, "FREE", MetaUI.Gold, new Color32(30, 22, 10, 255), 0, 120, 80);
            else MenuKit.Badge(cell, standard && NeedsStarter ? "WITH STARTER" : "LOCKED", new Color32(60, 62, 84, 255), Theme.Text, 0, 120, standard && NeedsStarter ? 140 : 96);
            b.onClick.AddListener(() =>
            {
                if (own != null) { bladeDeck = id; BuildPlayBlade(); }
                else if (canPick) ConfirmStarter(s);
                else if (standard && NeedsStarter) toast(name + " comes with your Commander starter. Pick one under Commander.", Theme.Ember);
                else toast("You picked your starter already. Open packs to earn cards and build more decks.", Theme.Ember);
            });
            tip.Attach(b, () => name, () => s.Value<string>("blurb"), null, null, Tooltip.Side.Above, 320);
        }

        // ------------------------------------------------------------------ the tabs, modes and queues (right)

        void BuildBladeSide(RectTransform side)
        {
            string[][] tabs = { new[] { "events", "Events" }, new[] { "find", "Find Match" }, new[] { "recent", "Recently Played" } };
            for (int i = 0; i < tabs.Length; i++)
            {
                string id = tabs[i][0];
                bool on = id == bladeTab;
                var tab = MenuKit.Btn("Tab" + id, side, "", () =>
                {
                    if (bladeTab == id) return;         // the tab already showing: nothing to change
                    BladeTabChangeSound(id);
                    bladeTab = id;
                    bladeContentT = 0f;                 // only the incoming tab's contents come up
                    BuildPlayBlade();
                }, 16, on ? new Color32(30, 34, 64, 255) : new Color(0, 0, 0, 0));
                BladeTabSound(tab, id);
                MenuKit.Flat(tab);
                tab.GetComponent<RectTransform>().Place(-130 + i * 130, 420, 124, 128);
                ArtSlots.Icon("Icon", tab.transform, id == "find" ? "findmatch" : id, on ? Color.white : Theme.TextDim, 58).anchoredPosition = new Vector2(0, 20);
                var t = UIKit.Label("Label", tab.transform, tabs[i][1], 17, on ? Color.white : Theme.TextDim, TextAnchor.MiddleCenter, FontStyle.Bold);
                t.rectTransform.Place(0, -38, 124, 40);
                if (on)
                {
                    var line = UIKit.Panel("Underline", tab.transform, Theme.Aether);
                    line.raycastTarget = false;
                    line.rectTransform.Place(0, -62, 110, 4);
                }
            }

            if (bladeTab == "events") BuildBladeEvents(side);
            else if (bladeTab == "recent") BuildBladeRecent(side);
            else BuildBladeQueues(side);
        }

        void BuildBladeQueues(Transform side)
        {
            for (int i = 0; i < PlayModes.Length; i++)
            {
                string id = PlayModes[i][0];
                bool on = id == bladeMode;
                var tile = MenuKit.Btn("Mode" + id, side, "", () => SelectMode(id), 16, on ? new Color32(34, 38, 70, 255) : new Color(0, 0, 0, 0));
                MenuKit.Flat(tile);
                tile.GetComponent<RectTransform>().Place(-130 + i * 130, 250, 124, 160);
                if (on)
                {
                    var bar = UIKit.Panel("TopLine", tile.transform, Theme.Ember);
                    bar.raycastTarget = false;
                    bar.rectTransform.Place(0, 78, 110, 4);
                }
                ArtSlots.Icon("Emblem", tile.transform, id, on ? Color.white : new Color(1, 1, 1, 0.7f), 88).anchoredPosition = new Vector2(0, 18);
                var t = UIKit.Label("Label", tile.transform, PlayModes[i][1], 19, on ? Color.white : Theme.TextDim, TextAnchor.MiddleCenter, FontStyle.Bold);
                t.rectTransform.Place(0, -54, 124, 30);
            }

            var queues = PlayQueues.Where(q => q.Mode == bladeMode).ToList();
            for (int i = 0; i < queues.Count; i++)
            {
                var q = queues[i];
                bool on = q.Id == bladeQueue;
                var row = MenuKit.Btn("Queue" + q.Id, side, "", () => { bladeQueue = q.Id; PlayerPrefs.SetString(PrefQueue, q.Id); PlayerPrefs.Save(); BuildPlayBlade(); },
                    16, on ? new Color32(30, 34, 64, 255) : new Color32(14, 16, 32, 255));
                MenuKit.Flat(row);
                row.GetComponent<RectTransform>().Place(0, 100 - i * 62, 396, 58);
                Diamond(row.transform, -160, on);
                var t = UIKit.Label("Label", row.transform, q.Name, 21, q.Works ? Color.white : Theme.TextDim, TextAnchor.MiddleLeft);
                t.rectTransform.Place(10, 0, 260, 40);
                if (!q.Works) MenuKit.Badge(row.transform, "SOON", new Color32(54, 58, 92, 255), Theme.Text, 156, 0, 60);
                else if (q.Ladder != null)
                {
                    var mini = RankArt.Emblem("RankEmblem", row.transform, q.Ladder, 50);
                    mini.anchoredPosition = new Vector2(164, 0);
                }
                tip.Attach(row, () => q.Name, () => q.Blurb, null, null, Tooltip.Side.Left, 320);
            }

            // Ranked: your rank on the chosen queue's ladder
            var chosen = QueueById(bladeQueue);
            if (bladeMode == "ranked" && chosen != null && chosen.Ladder != null)
                BladeRankStrip(side, chosen.Ladder, 100 - queues.Count * 62 - 70);
        }

        void SelectMode(string mode)
        {
            bladeMode = mode;
            var keep = QueueById(bladeQueue);
            if (keep == null || keep.Mode != mode)
                bladeQueue = (PlayQueues.FirstOrDefault(q => q.Mode == mode && q.Works) ?? PlayQueues.First(q => q.Mode == mode)).Id;
            PlayerPrefs.SetString(PrefQueue, bladeQueue);
            PlayerPrefs.Save();
            BuildPlayBlade();
        }

        static void Diamond(Transform parent, float x, bool on)
        {
            var outer = UIKit.Panel("Diamond", parent, on ? MetaUI.Gold : new Color(1, 1, 1, 0.55f));
            outer.raycastTarget = false;
            outer.rectTransform.Place(x, 0, 22, 22);
            outer.rectTransform.localEulerAngles = new Vector3(0, 0, 45);
            var inner = UIKit.Panel("Fill", outer.transform, on ? new Color32(255, 236, 170, 255) : new Color32(14, 16, 32, 255));
            inner.raycastTarget = false;
            inner.rectTransform.Fill(on ? 4 : 3);
        }

        void BuildBladeEvents(Transform side)
        {
            var rows = new List<string[]>();
            foreach (var e in Catalog.List("home.events"))
                rows.Add(new[] { e.Value<string>("id"), e.Value<string>("title"), e.Value<string>("text"), "open" });
            rows.AddRange(SoonEvents.Select(e => new[] { e[0], e[1], e[2], "soon" }));
            for (int i = 0; i < rows.Count; i++)
            {
                string id = rows[i][0], title = rows[i][1];
                bool open = rows[i][3] == "open";
                var row = MenuKit.Btn("PlayEvent" + id, side, "", () => PickEvent(id, title, open), 16, new Color32(14, 16, 32, 255));
                MenuKit.Flat(row);
                row.GetComponent<RectTransform>().Place(0, 290 - i * 92, 396, 86);
                ArtSlots.Icon("Emblem", row.transform, id + "-event", open ? Color.white : new Color(1, 1, 1, 0.6f), 66).anchoredPosition = new Vector2(-152, 0);
                var t = UIKit.Label("Title", row.transform, title, 21, open ? Color.white : Theme.TextDim, TextAnchor.MiddleLeft, FontStyle.Bold);
                t.rectTransform.Place(46, 16, 290, 30);
                var s = UIKit.Label("Text", row.transform, rows[i][2], 15, Theme.TextDim, TextAnchor.UpperLeft);
                s.rectTransform.Place(46, -16, 290, 40);
                MenuKit.Badge(row.transform, open ? "OPEN" : "SOON", open ? Theme.Aether : new Color32(54, 58, 92, 255), open ? new Color32(8, 20, 24, 255) : Theme.Text, 158, 28, 60);
            }
        }

        void PickEvent(string id, string title, bool open)
        {
            if (!open) { toast(title + " is coming. It isn't open yet.", Theme.Ember); return; }
            if (id == "random") { bladeOpen = false; PlayMode("random"); return; }
            bladeQueue = id == "sixty" ? "bot-match" : "commander-bot";
            bladeMode = QueueById(bladeQueue).Mode;
            bladeTab = "find";
            bladeContentT = 0f;
            EventDetailSound();
            PlayerPrefs.SetString(PrefQueue, bladeQueue);
            PlayerPrefs.Save();
            BuildPlayBlade();
        }

        List<JObject> RecentPlays()
        {
            try
            {
                var a = JArray.Parse(PlayerPrefs.GetString(PrefRecentPlay, "[]"));
                return a.OfType<JObject>().Where(r => QueueById(r.Value<string>("queue")) != null && IsMine(Find(r.Value<string>("deck")))).ToList();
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
            var recent = RecentPlays();
            if (recent.Count == 0)
            {
                var none = UIKit.Label("NoRecent", side, "Nothing yet. The queues and decks of your games show up here, ready to play again.", 19, Theme.TextDim);
                none.rectTransform.Place(0, 240, 340, 120);
                return;
            }
            for (int i = 0; i < recent.Count; i++)
            {
                var r = recent[i];
                var q = QueueById(r.Value<string>("queue"));
                var d = Find(r.Value<string>("deck"));
                string qid = q.Id, did = d.Value<string>("id");
                var row = MenuKit.Btn("Recent" + i, side, "", () =>
                {
                    bladeQueue = qid; bladeMode = q.Mode; bladeDeck = did; bladeTab = "find";
                    bladeContentT = 0f;
                    BuildPlayBlade();
                }, 16, new Color32(14, 16, 32, 255));
                MenuKit.Flat(row);
                row.GetComponent<RectTransform>().Place(0, 280 - i * 100, 396, 92);
                BoxLidSound(row, "Recent" + i);
                DeckBoxView.Attach(row, row.transform, -146, 0, 88, d.Value<string>("artCard"), d.Value<string>("artSet"));
                var t = UIKit.Label("Deck", row.transform, DisplayName(d.Value<string>("name")), 20, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
                t.rectTransform.Place(46, 14, 290, 30);
                var s = UIKit.Label("Queue", row.transform, q.Name, 16, Theme.TextDim, TextAnchor.MiddleLeft);
                s.rectTransform.Place(46, -16, 290, 26);
            }
        }

        void BladePlay()
        {
            var q = QueueById(bladeQueue);
            var d = Find(bladeDeck);
            if (q == null) return;
            if (!q.Works) { toast(q.Name + " isn't open yet. " + q.Blurb, Theme.Ember); return; }
            if (q.Watch) { OpenWatchSetup(!q.Commander); return; }
            if (d == null) { toast(q.Commander ? "Pick a Commander deck first." : "Pick a 60-card deck first.", Theme.Ember); return; }
            if (Missing(d) > 0) { toast("This deck has " + Missing(d) + " cards you haven't earned yet. Edit it or open packs.", Theme.Ember); return; }
            if (q.Ladder != null && Problem(d) != null) { toast("Ranked needs a deck that follows its format's rules. " + Problem(d), Theme.Ember); return; }
            Ranked.Pending = q.Ladder;      // a ranked queue: the game counts toward that ladder
            fourPlayer = q.Id == "commander-four" || q.Ladder == Ranked.FourPlayer;
            PlayerPrefs.SetString(PrefPlayDeck, bladeDeck);
            PlayerPrefs.Save();
            bladeOpen = false;          // Recently Played notes the game once it has started (MainMenu.OnGameStarted)
            OpenBattleSetup();
        }
    }
}
