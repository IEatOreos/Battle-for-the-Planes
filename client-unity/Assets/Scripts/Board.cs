// Battle for the Planes - the game table. Rebuilt from every "state" message the engine sends:
// cards are matched by id, so they glide from zone to zone instead of popping.
//
// Layout (1920x1080 reference, 0,0 = screen center):
//   left column  : player panels (life, counts, mana) and command zones
//   middle       : opponent lands / opponent creatures / your creatures / your lands / your hand
//                  On the battlefield cards are board pieces (Pieces.cs): creatures and planeswalkers in the
//                  front row, lands and the other permanents behind them. Identical tokens and lands share
//                  a stack with a count, and auras and equipment tuck in behind what they are attached to.
//   right column : no boxes. Menu button; the last few lines of the game log, which fade away; what the
//                  game is asking; whose turn it is with a dot for each step; and the turn buttons: a glowing
//                  pill that names the next step ("Next / To Combat", blue "End Turn" when it ends your turn),
//                  a small pill under it for the second choice, and a round skip button (pass until my turn).
//                  While the opponent acts, a bronze bar with an hourglass stands in for them.
//   the stack    : no panel. Spells and abilities waiting to resolve lie on the table as cards, to the
//                  right of the battlefield, with a line beneath saying what resolves next.
// The menu button (or Esc) opens the pause menu: resume, battlefield, settings, concede.
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Planes
{
    public class Board
    {
        readonly EngineConnection engine;
        readonly RectTransform layer, overlay, cardsLayer, shadowsLayer;
        readonly Action<string, Color> toast;
        readonly Dictionary<int, CardWidget> widgets = new Dictionary<int, CardWidget>();
        readonly Dictionary<int, PlayerHud> huds = new Dictionary<int, PlayerHud>();
        readonly List<string> log = new List<string>();

        Text turnText, stepText, promptText;
        readonly Image[] stepDots = new Image[PhaseNames.Length];
        Image stepLine;
        Button okButton, cancelButton, passButton;
        Text okSubtitle, waitText;
        string nextSubtitle = "";
        GameObject waitBar;
        /// <summary>The log lines on screen (newest last) and when each was written: they fade away.</summary>
        readonly Text[] logLines = new Text[LogShown];
        readonly List<float> logTimes = new List<float>();
        const int LogShown = 4;
        const float LogLife = 14f;
        /// <summary>Where the right-column parts sit (screen units, 0,0 = centre); the column's left edge.</summary>
        const float ColumnLeft = 628, ColumnCentre = 786;
        /// <summary>The turn buttons' colors: go on (orange), end your turn (blue), the second choice (indigo glass).</summary>
        static readonly Color PillNext = new Color32(255, 122, 28, 255), PillEnd = new Color32(36, 132, 255, 255),
                              PillQuiet = new Color32(70, 78, 140, 255), WaitBronze = new Color32(150, 112, 66, 255);
        RectTransform logPanel;
        RectTransform previewPanel, previewCard, previewTextBox;
        RawImage previewArt;
        Text previewText;
        JObject previewOf;
        GameObject previewShadow;
        /// <summary>Size of the pop-up card, and where it sits when it is not beside a card on the table.</summary>
        static readonly Vector2 PreviewSize = new Vector2(330, 460), PreviewHome = new Vector2(-640, 60);
        GameObject dialog, pause;
        readonly Decisions decisions;
        JObject state;
        int youId = -1;

        static readonly Vector2 FieldSize = new Vector2(110, 154);
        static readonly Vector2 LandSize = new Vector2(92, 129);
        static readonly Vector2 HandSize = new Vector2(150, 210);
        // how high each zone's cards sit above the table, in metres
        const float HandLift = 1f, CombatLift = 0.2f;
        const float FieldCenterX = -60, FieldWidth = 1220;
        // board pieces: the space between neighbours and between the two halves of a row, how far each
        // piece of a stack peeks out from under the one in front, and how many of them show
        const float PieceGap = 12, SectionGap = 34, StackStepX = 9, StackStepY = 7, AttachPeek = 20;
        const int StackShown = 4;
        /// <summary>How far a tapped piece leans over, in degrees (it also dims and shows an arrow chip).</summary>
        const float TappedLean = -13f;
        /// <summary>The slight tilt of a declared attacker that is not tapped (yet, or ever: vigilance). The card
        /// swings into it when the attack is declared (CardWidget).</summary>
        const float AttackLean = -6f;
        static readonly Vector2 FaceDownSize = new Vector2(118, 166);
        /// <summary>Permanents that carry an aura or equipment (they never join a stack), and the cards attached to them.</summary>
        readonly HashSet<int> hosts = new HashSet<int>();
        readonly List<JObject> attachments = new List<JObject>();
        bool piecesShown;
        /// <summary>The arcs from spells to their targets and from blockers to attackers (Arrows.cs).</summary>
        readonly ArrowLayer arrows;
        // ---- the stack on the table
        /// <summary>The card that stands for each item on the stack, by stack id.</summary>
        readonly Dictionary<int, CardWidget> stackWidgets = new Dictionary<int, CardWidget>();
        /// <summary>Cards made only for the stack, by stack id: an ability of a permanent that stays where it is
        /// (a spell uses its own card, see BuildStack).</summary>
        readonly Dictionary<int, CardWidget> stackCopies = new Dictionary<int, CardWidget>();
        readonly Dictionary<CardWidget, JObject> stackItems = new Dictionary<CardWidget, JObject>();
        JArray stackNow;
        JObject stackHover;
        RectTransform stackSign;
        Text stackText;
        Image stackHalo;
        /// <summary>The middle of the pile, the size of its cards, how far each older one peeks out from
        /// under the one in front, and how high the pile floats above the table (metres).</summary>
        static readonly Vector2 StackCentre = new Vector2(780, 356), StackCardSize = new Vector2(134, 188);
        const float StackPeek = 38, StackLift = 0.3f;
        static readonly Color SpellBlue = new Color32(96, 200, 255, 255);

        /// <summary>One place in a row: a single piece, or a stack of identical ones.</summary>
        class Slot
        {
            public List<JObject> Cards;
            public PieceKind Kind;
            public Vector2 Size;
            public bool GapBefore;
            public float X;
            public float Width { get { return Size.x + (Mathf.Min(Cards.Count, StackShown) - 1) * StackStepX; } }
        }
        static readonly string[] PhaseNames = { "Untap", "Upkeep", "Draw", "Main 1", "Combat", "Main 2", "End" };
        static readonly Color Glass = new Color(1, 1, 1, 0.93f);

        public Board(RectTransform layer, RectTransform overlay, EngineConnection engine, Action<string, Color> toast = null)
        {
            this.layer = layer;
            this.overlay = overlay;
            this.engine = engine;
            this.toast = toast ?? ((text, color) => { });
            BuildStatic();
            arrows = ArrowLayer.Create(layer);
            // cards lie on the table in perspective (see TableView); the panels stay flat on screen
            cardsLayer = TableView.CreateCardCanvas(layer, out shadowsLayer);
            BuildStackZone();
            BuildPreview();
            decisions = new Decisions(overlay, engine, ShowPreview, CardFromRef);
            // lives on a child of the game layer, so it goes away with the game
            UIKit.Rect("Keys", layer).gameObject.AddComponent<KeyWatcher>().OnEscape = TogglePause;
        }

        // ------------------------------------------------------------------ static parts

        void BuildStatic()
        {
            // ---- right column
            var menuBtn = MenuKit.IconBtn("Menu", layer, "pause", TogglePause, 46);
            menuBtn.GetComponent<RectTransform>().Place(922, 510, 46, 46);
            var menuHint = UIKit.Label("MenuHint", layer, "Menu  (Esc)", 15, Theme.Text, TextAnchor.MiddleRight);
            menuHint.rectTransform.Place(820, 510, 140, 24);
            MenuKit.Shadowed(menuHint);

            // a soft shade with no edge behind the words on the right, so they read on any playmat
            var shade = UIKit.Sliced("ColumnShade", layer, "shadow", new Color(0, 0, 0, 0.95f));
            shade.rectTransform.Place(ColumnCentre, -96, 420, 340);
            shade.raycastTarget = false;

            // ---- whose turn it is, and where in the turn: one line of words and a row of dots, no box
            var turn = UIKit.Rect("Turn", layer);
            turn.Place(ColumnCentre, -190, 340, 70);
            turnText = UIKit.Label("Who", turn, "", 17, Theme.Text, TextAnchor.MiddleLeft);
            turnText.supportRichText = true;
            turnText.rectTransform.Place(ColumnLeft - ColumnCentre + 150, 16, 300, 26);
            MenuKit.Shadowed(turnText);
            const float dotStep = 19f, dotsLeft = ColumnLeft - ColumnCentre + 8;
            stepLine = UIKit.Panel("Line", turn, new Color(1, 1, 1, 0.22f));
            stepLine.rectTransform.Place(dotsLeft + dotStep * 3, -14, dotStep * 6, 2);
            for (int i = 0; i < stepDots.Length; i++)
            {
                stepDots[i] = UIKit.Panel("Step" + i, turn, Theme.TextDim, Theme.Round);
                stepDots[i].rectTransform.Place(dotsLeft + i * dotStep, -14, 8, 8);
            }
            stepText = UIKit.Label("Step", turn, "", 16, Theme.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            stepText.rectTransform.Place(dotsLeft + dotStep * 6 + 20 + 100, -14, 200, 24);
            MenuKit.Shadowed(stepText);
            foreach (var g in turn.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;

            // ---- the game log: its last few lines, no box; each line fades away after a while
            logPanel = UIKit.Rect("Log", layer);
            logPanel.Place(ColumnCentre, -10, 340, LogShown * 21);
            for (int i = 0; i < LogShown; i++)
            {
                logLines[i] = UIKit.Label("Line" + i, logPanel, "", 14, Theme.Text, TextAnchor.MiddleLeft);
                logLines[i].supportRichText = true;
                logLines[i].verticalOverflow = VerticalWrapMode.Truncate;
                logLines[i].rectTransform.Place(ColumnLeft - ColumnCentre + 165, LogShown * 10.5f - 10.5f - i * 21, 330, 21);
                logLines[i].raycastTarget = false;
                MenuKit.Shadowed(logLines[i], 0.95f);
            }
            logPanel.gameObject.AddComponent<Ticker>().Tick = FadeLog;
            logPanel.gameObject.SetActive(Settings.ShowLog);

            // ---- what the game is asking (only when it is more than "your move": the buttons say that)
            promptText = UIKit.Label("Asking", layer, "", 17, Theme.Text, TextAnchor.LowerLeft);
            promptText.rectTransform.Place(ColumnCentre, -110, 310, 72);
            promptText.raycastTarget = false;
            MenuKit.Shadowed(promptText, 0.95f);

            // ---- the turn buttons
            okButton = MenuKit.GlowPill("OK", layer, "Next", () => engine.Send(new { type = "action", action = "ok" }), PillNext, 21);
            okButton.GetComponent<RectTransform>().Place(ColumnCentre, -262, 184, 46);
            okSubtitle = UIKit.Label("Next", layer, "", 15, Theme.Text, TextAnchor.MiddleCenter);
            okSubtitle.rectTransform.Place(ColumnCentre, -297, 184, 22);
            okSubtitle.raycastTarget = false;
            MenuKit.Shadowed(okSubtitle, 0.95f);
            passButton = MenuKit.GlowPill("PassTurn", layer, "", () =>
                engine.Send(new { type = "action", action = "pass_until_end_of_turn" }), PillNext, 12);
            passButton.GetComponent<RectTransform>().Place(ColumnCentre + 124, -297, 34, 34);
            var skip = UIKit.Icon("Icon", passButton.transform, "skip", Color.white, 20);
            skip.rectTransform.anchorMin = skip.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            skip.rectTransform.anchoredPosition = Vector2.zero;
            // the skip button has no words: while the pointer is on it, the line under Next says what it does
            passButton.gameObject.AddComponent<HoverRelay>().OnHover = on =>
                okSubtitle.text = on ? "Pass until my turn" : nextSubtitle;
            cancelButton = MenuKit.GlowPill("Cancel", layer, "Cancel", () => engine.Send(new { type = "action", action = "cancel" }), PillQuiet, 15);
            cancelButton.GetComponent<RectTransform>().Place(ColumnCentre, -336, 140, 28);
            MenuKit.SetPillGlow(cancelButton, false);

            // ---- while the opponent acts: a bronze bar with an hourglass, and whose move it is under it
            var bar = UIKit.Rect("Waiting", layer);
            bar.Place(ColumnCentre, -262, 210, 32);
            UIKit.Sliced("Fill", bar, "action_fill", WaitBronze).rectTransform.Fill();
            UIKit.Sliced("Rim", bar, "action_rim", Color.white).rectTransform.Fill();
            var glass = UIKit.Icon("Hourglass", bar, "hourglass", new Color32(40, 26, 12, 255), 22);
            glass.rectTransform.anchorMin = glass.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            glass.rectTransform.anchoredPosition = Vector2.zero;
            glass.gameObject.AddComponent<Throb>().Low = 0.35f;
            foreach (var g in bar.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
            waitBar = bar.gameObject;
            waitText = UIKit.Label("WaitingFor", layer, "", 15, Theme.TextDim, TextAnchor.MiddleCenter);
            waitText.rectTransform.Place(ColumnCentre, -297, 260, 22);
            waitText.raycastTarget = false;
            MenuKit.Shadowed(waitText, 0.95f);
        }

        /// <summary>The step after this one, for the subtitle under the Next button ("To Combat").</summary>
        static string NextStep(string phase)
        {
            switch (phase)
            {
                case "UNTAP":
                case "UPKEEP": return "Draw";
                case "DRAW": return "Main 1";
                case "MAIN1": return "Combat";
                case "COMBAT_BEGIN": return "Attackers";
                case "COMBAT_DECLARE_ATTACKERS": return "Blockers";
                case "COMBAT_DECLARE_BLOCKERS":
                case "COMBAT_FIRST_STRIKE_DAMAGE": return "Damage";
                case "MAIN2": return "End";
                case "END_OF_TURN":
                case "CLEANUP": return "Next turn";
                default: return phase != null && phase.StartsWith("COMBAT") ? "Main 2" : "";
            }
        }

        /// <summary>Fades the log lines with age (newest at the bottom, fully lit for a while).</summary>
        void FadeLog()
        {
            float now = Time.unscaledTime;
            int n = logTimes.Count;
            for (int i = 0; i < LogShown; i++)
            {
                int k = n - LogShown + i;               // which entry this line shows (the last line is the newest)
                var c = logLines[i].color;
                c.a = k < 0 ? 0f : Mathf.Clamp01((LogLife - (now - logTimes[k])) / 3f) * (0.55f + 0.45f * (i + 1) / LogShown);
                logLines[i].color = c;
            }
        }

        /// <summary>The stack has no panel of its own: its cards lie on the playmat like every other card.
        /// All that is added is a glow on the table beneath them, in the playmat's own light, and a few
        /// words under the pile. Both show only while something is waiting to resolve.</summary>
        void BuildStackZone()
        {
            var mote = Playmats.Current.MoteColor;
            stackHalo = UIKit.Panel("StackHalo", shadowsLayer, new Color(mote.r, mote.g, mote.b, 0.34f), Skin.Sprite("glow"));
            stackHalo.raycastTarget = false;
            stackHalo.rectTransform.Place(StackCentre.x, StackCentre.y, 400, 360);
            stackHalo.gameObject.AddComponent<Throb>().Speed = 2.2f;

            stackSign = UIKit.Rect("StackSign", cardsLayer);
            stackSign.Place(StackCentre.x, StackCentre.y - 156, 320, 72);
            // a soft shade (no edge, no frame) so the words read on a bright playmat too
            UIKit.Sliced("Shade", stackSign, "shadow", new Color(0, 0, 0, 0.62f)).rectTransform.Fill(-20);
            stackText = UIKit.Label("Text", stackSign, "", 15, Theme.Text, TextAnchor.UpperCenter);
            stackText.supportRichText = true;
            stackText.rectTransform.Fill(2);
            MenuKit.Shadowed(stackText);
            foreach (var g in stackSign.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;

            TableView.SetLayer(stackHalo.gameObject);
            TableView.SetLayer(stackSign.gameObject);
            stackHalo.gameObject.SetActive(false);
            stackSign.gameObject.SetActive(false);
        }

        static int PhaseIndex(string p)
        {
            switch (p)
            {
                case "UNTAP": return 0;
                case "UPKEEP": return 1;
                case "DRAW": return 2;
                case "MAIN1": return 3;
                case "MAIN2": return 5;
                case "END_OF_TURN":
                case "CLEANUP": return 6;
                default: return p != null && p.StartsWith("COMBAT") ? 4 : -1;
            }
        }

        static string CombatStep(string p)
        {
            switch (p)
            {
                case "COMBAT_DECLARE_ATTACKERS": return "Attackers";
                case "COMBAT_DECLARE_BLOCKERS": return "Blockers";
                case "COMBAT_FIRST_STRIKE_DAMAGE": return "First strike";
                case "COMBAT_DAMAGE": return "Damage";
                case "COMBAT_END": return "Combat ends";
                default: return "Combat";
            }
        }

        /// <summary>The pop-up that shows a whole card: the card picture alone, or its text in a small
        /// window until the picture has arrived (and for cards Scryfall has no picture of).</summary>
        void BuildPreview()
        {
            previewPanel = UIKit.Rect("Preview", overlay);
            previewPanel.Place(PreviewHome.x, PreviewHome.y, PreviewSize.x, PreviewSize.y);
            previewShadow = UIKit.Sliced("Shadow", previewPanel, "shadow", new Color(0, 0, 0, 0.92f)).gameObject;
            ((RectTransform)previewShadow.transform).Fill(-34);

            previewTextBox = MenuKit.Window("TextBox", previewPanel).Fill();
            previewText = UIKit.Label("Text", previewTextBox, "", 18, Theme.Text, TextAnchor.UpperLeft);
            previewText.rectTransform.Fill(22);
            previewText.supportRichText = true;

            // the card picture, cut to a card's round corners
            var card = UIKit.Sliced("Card", previewPanel, "panel_soft", Color.white);
            card.pixelsPerUnitMultiplier = 0.9f;
            card.rectTransform.Fill();
            card.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            previewCard = card.rectTransform;
            previewArt = UIKit.Rect("Art", previewCard).gameObject.AddComponent<RawImage>();
            previewArt.rectTransform.Fill();

            foreach (var g in previewPanel.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
            previewPanel.gameObject.SetActive(false);
        }

        void ShowPreview(JObject card) { ShowPreview(card, null); }

        /// <summary>Shows the whole card. With <paramref name="beside"/> (a card or piece on the table) the
        /// pop-up opens right next to it; otherwise at its usual place left of the table.</summary>
        void ShowPreview(JObject card, RectTransform beside)
        {
            previewOf = card;
            if (card == null || card.Value<bool?>("hidden") == true)
            {
                previewPanel.gameObject.SetActive(false);
                return;
            }
            previewPanel.gameObject.SetActive(true);
            previewPanel.anchoredPosition = PreviewPlace(beside);
            string name = card.Value<string>("name");
            string text = "<b><size=24>" + name + "</size></b>   " + CardWidget.FormatCost(card.Value<string>("manaCost")) +
                          "\n<color=#DEB868>" + card.Value<string>("typeLine") + "</color>\n\n" + card.Value<string>("oracleText");
            if (card.Value<bool?>("isCreature") == true)
                text += "\n\n<b>" + card.Value<int>("power") + " / " + card.Value<int>("toughness") + "</b>";
            var counters = card["counters"] as JObject;
            if (counters != null && counters.Count > 0)
                text += "\nCounters: " + string.Join(", ", counters.Properties().Select(p => p.Name + " x" + p.Value));
            previewText.text = text;
            previewTextBox.gameObject.SetActive(true);
            previewCard.gameObject.SetActive(false);
            previewShadow.SetActive(false);        // the text window brings its own
            if (CardImages.Instance == null) return;
            CardImages.Instance.Request(name, card.Value<string>("setCode"), tex =>
            {
                // the pointer may have moved on to another card while this picture was on its way
                if (previewPanel == null || !previewPanel.gameObject.activeSelf || previewOf != card) return;
                previewArt.texture = tex;
                previewCard.gameObject.SetActive(true);
                previewShadow.SetActive(true);
                previewTextBox.gameObject.SetActive(false);
            }, "normal", true, card.Value<bool?>("token") == true);
        }

        /// <summary>Where the pop-up goes: to the right of the hovered card when it fits on the table there,
        /// otherwise to its left, level with it and kept on screen.</summary>
        Vector2 PreviewPlace(RectTransform beside)
        {
            Rect r;
            if (beside == null || !OnScreenRect(beside, out r)) return PreviewHome;
            var area = overlay.rect;
            float w = PreviewSize.x, h = PreviewSize.y;
            const float gap = 16;
            float right = r.xMax + gap + w / 2, left = r.xMin - gap - w / 2;
            float tableRight = FieldCenterX + FieldWidth / 2 + 50, tableLeft = FieldCenterX - FieldWidth / 2 - 35;
            float x = right + w / 2 <= tableRight ? right
                    : left - w / 2 >= tableLeft ? left
                    : right + w / 2 <= area.xMax - 10 ? right : left;
            x = Mathf.Clamp(x, area.xMin + w / 2 + 10, area.xMax - w / 2 - 10);
            float y = Mathf.Clamp(r.center.y, area.yMin + h / 2 + 10, area.yMax - h / 2 - 10);
            return new Vector2(x, y);
        }

        static readonly Vector3[] corners = new Vector3[4];

        /// <summary>The box a card on the table covers on screen, in the overlay's own units.</summary>
        bool OnScreenRect(RectTransform card, out Rect box)
        {
            box = new Rect();
            var cam = TableView.CardCamera;
            if (cam == null || card == null) return false;
            card.GetWorldCorners(corners);
            float xMin = float.MaxValue, xMax = float.MinValue, yMin = float.MaxValue, yMax = float.MinValue;
            foreach (var corner in corners)
            {
                Vector3 screen = cam.WorldToScreenPoint(corner);
                Vector2 local;
                if (screen.z <= 0 || !RectTransformUtility.ScreenPointToLocalPointInRectangle(overlay, screen, null, out local)) return false;
                xMin = Mathf.Min(xMin, local.x); xMax = Mathf.Max(xMax, local.x);
                yMin = Mathf.Min(yMin, local.y); yMax = Mathf.Max(yMax, local.y);
            }
            box = Rect.MinMaxRect(xMin, yMin, xMax, yMax);
            return true;
        }

        // ------------------------------------------------------------------ state

        public void ApplyState(JObject msg)
        {
            state = msg;
            var game = (JObject)msg["game"];
            youId = game.Value<int?>("youId") ?? -1;
            var players = (JArray)game["players"];
            var you = players.FirstOrDefault(p => p.Value<bool>("isYou")) as JObject;
            var opp = players.FirstOrDefault(p => !p.Value<bool>("isYou")) as JObject;

            // whose turn: their name in their color (teal = you, amber = the opponent), and the step as a dot
            var active = players.FirstOrDefault(p => p.Value<int>("id") == game.Value<int?>("activePlayerId")) as JObject;
            bool yourTurn = active != null && active.Value<bool>("isYou");
            var turnColor = yourTurn ? Theme.Aether : Theme.Ember;
            string who = active == null ? "" : yourTurn ? "Your turn" : active.Value<string>("name") + "'s turn";
            turnText.text = "<color=#DEB868><size=14>TURN " + game.Value<int>("turn") + "</size></color>   " +
                            "<color=#" + ColorUtility.ToHtmlStringRGB(turnColor) + ">" + who + "</color>";
            string phase = game.Value<string>("phase");
            int step = PhaseIndex(phase);
            for (int i = 0; i < stepDots.Length; i++)
            {
                bool on = i == step, past = step >= 0 && i < step;
                stepDots[i].color = on ? turnColor : past ? new Color(turnColor.r, turnColor.g, turnColor.b, 0.55f) : new Color(1, 1, 1, 0.28f);
                stepDots[i].rectTransform.sizeDelta = on ? new Vector2(13, 13) : new Vector2(7, 7);
            }
            stepText.text = step < 0 ? "" : step == 4 ? CombatStep(phase) : PhaseNames[step];
            stepText.color = turnColor;

            // what the game is asking, and the turn buttons
            var prompt = (JObject)msg["prompt"];
            var okInfo = (JObject)prompt["ok"];
            var cancelInfo = (JObject)prompt["cancel"];
            bool yourMove = okInfo.Value<bool>("enabled");
            string message = prompt.Value<string>("message");
            bool priority = message != null && message.StartsWith("Priority:");
            promptText.text = CleanPrompt(message);

            okButton.gameObject.SetActive(yourMove);
            okSubtitle.gameObject.SetActive(yourMove);
            passButton.gameObject.SetActive(yourMove && priority);
            waitBar.SetActive(!yourMove);
            waitText.gameObject.SetActive(!yourMove);
            string mainLabel = okInfo.Value<string>("label");
            if (yourMove && priority)
            {
                // with nothing else to do, the button names where pressing it takes the game
                bool ending = yourTurn && (step == 5 || step == 6);
                mainLabel = ending ? "End Turn" : yourTurn ? "Next" : "Pass";
                MenuKit.SetPill(okButton, mainLabel, ending ? PillEnd : PillNext);
                string next = NextStep(phase);
                nextSubtitle = ending || next.Length == 0 ? "" : "To " + next;
            }
            else
            {
                if (string.IsNullOrEmpty(mainLabel)) mainLabel = "OK";
                MenuKit.SetPill(okButton, mainLabel, PillNext);
                nextSubtitle = "";
            }
            okSubtitle.text = nextSubtitle;
            okButton.interactable = yourMove;
            MenuKit.SetPillGlow(okButton, yourMove);
            string second = cancelInfo.Value<string>("label");
            bool showSecond = cancelInfo.Value<bool>("enabled") && !string.IsNullOrEmpty(second) && second != mainLabel;
            cancelButton.gameObject.SetActive(showSecond);
            if (showSecond) UIKit.SetButtonText(cancelButton, second);
            var waitingOn = yourTurn ? null : active;
            waitText.text = waitingOn != null ? waitingOn.Value<string>("name") + "'s move" : "Waiting…";
            decisions.UpdateTray(prompt);

            var seen = new HashSet<int>();
            piecesShown = Settings.ArtPieces;
            FindAttachments(opp, you);
            if (opp != null) LayoutPlayer(opp, false, seen);
            if (you != null) LayoutPlayer(you, true, seen);
            PlaceAttachments(seen);
            BuildStack(game["stack"] as JArray, seen);

            foreach (var id in widgets.Keys.Where(k => !seen.Contains(k)).ToList())
            {
                Object.Destroy(widgets[id].gameObject);
                widgets.Remove(id);
            }
            foreach (var w in widgets.Values.Concat(stackCopies.Values).OrderBy(w => w.TargetOrder)) w.transform.SetAsLastSibling();

            BuildArrows(game);
        }

        static string CleanPrompt(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            // Forge's priority prompt repeats the turn and step that the tracker and the buttons already show
            if (s.StartsWith("Priority:")) return "";
            return s;
        }

        void LayoutPlayer(JObject p, bool isYou, HashSet<int> seen)
        {
            int id = p.Value<int>("id");
            PlayerHud hud;
            if (!huds.TryGetValue(id, out hud))
            {
                hud = new PlayerHud(layer, p, isYou, engine, ShowZone);
                huds[id] = hud;
            }
            hud.Apply(p);

            var zones = (JObject)p["zones"];
            var field = zones["Battlefield"].Cast<JObject>().ToList();
            if (piecesShown) LayoutPieces(field, isYou, seen);
            else
            {
                var lands = field.Where(c => c.Value<bool?>("isLand") == true).ToList();
                var others = field.Where(c => c.Value<bool?>("isLand") != true).ToList();
                Row(lands, isYou ? -235 : 395, LandSize, FieldWidth, FieldCenterX, 10, seen);
                Row(others, isYou ? -60 : 215, FieldSize, FieldWidth, FieldCenterX, 20, seen, isYou ? -1 : 1);
            }
            var hand = zones["Hand"].Cast<JObject>().ToList();
            // your hand is held up toward you, above the near edge of the table
            if (isYou) Row(hand, -418, HandSize * 0.94f, 1100, -90, 40, seen, 0, HandLift);
            else Row(hand, 505, new Vector2(56, 78), 500, FieldCenterX, 40, seen);
            var command = zones["Command"].Cast<JObject>().ToList();
            Row(command, isYou ? -160 : 130, new Vector2(92, 129), 220, -830, 30, seen);
        }

        /// <summary>The widget of a card, made the first time the card is seen.</summary>
        CardWidget Widget(JObject c, HashSet<int> seen)
        {
            int id = c.Value<int>("id");
            seen.Add(id);
            CardWidget w;
            if (!widgets.TryGetValue(id, out w))
            {
                w = CardWidget.Create(cardsLayer, id, shadowsLayer);
                w.Clicked = OnCardClicked;
                w.Hovered = OnCardHovered;
                widgets[id] = w;
            }
            return w;
        }

        /// <summary>A row of whole cards (hands, command zones, and the battlefield when board pieces are switched off).</summary>
        void Row(List<JObject> cards, float y, Vector2 size, float width, float centerX, int order,
                 HashSet<int> seen, float attackDir = 0, float lift = 0)
        {
            int n = cards.Count;
            if (n == 0) return;
            float step = n == 1 ? 0 : Mathf.Min(size.x + 12, (width - size.x) / (n - 1));
            float start = centerX - step * (n - 1) / 2f;
            for (int i = 0; i < n; i++)
            {
                var c = cards[i];
                var w = Widget(c, seen);
                w.Facing = attackDir > 0 ? -1f : 1f;
                w.Apply(c);
                float yy = y, ll = lift;
                // creatures in combat step toward the middle of the table and rise a little off it
                if (attackDir != 0 && (c.Value<bool?>("attacking") == true || c.Value<bool?>("blocking") == true))
                {
                    yy += -attackDir * 40;
                    ll += CombatLift;
                }
                w.TargetPos = new Vector2(start + step * i, yy);
                w.TargetSize = size;
                w.TargetRotation = c.Value<bool?>("tapped") == true ? -90 : attackDir != 0 && c.Value<bool?>("attacking") == true ? AttackLean : 0;
                w.TargetOrder = order * 1000 + i;
                w.TargetLift = ll;
                w.HoverLift = lift > 0 ? 0.3f : 0.12f;
                w.RaiseOnHover = true;
            }
        }

        // ------------------------------------------------------------------ board pieces

        static int? AttachedTo(JObject c)
        {
            var t = c["attachedToId"];
            return t == null || t.Type == JTokenType.Null ? (int?)null : (int)t;
        }

        /// <summary>Notes which permanents carry an aura or equipment, so they are laid out first and the
        /// attached cards are tucked in behind them afterwards.</summary>
        void FindAttachments(params JObject[] players)
        {
            hosts.Clear();
            attachments.Clear();
            if (!piecesShown) return;
            var fields = new List<JObject>();
            foreach (var p in players)
                if (p != null) fields.AddRange(p["zones"]["Battlefield"].Cast<JObject>());
            var onField = new HashSet<int>(fields.Select(c => c.Value<int>("id")));
            foreach (var c in fields)
            {
                int? host = AttachedTo(c);
                if (host == null || host.Value == c.Value<int>("id") || !onField.Contains(host.Value)) continue;
                hosts.Add(host.Value);
                attachments.Add(c);
            }
        }

        bool IsAttachment(JObject c)
        {
            int? host = AttachedTo(c);
            return host != null && hosts.Contains(host.Value) && host.Value != c.Value<int>("id");
        }

        /// <summary>One player's battlefield as board pieces: creatures then planeswalkers in the front row,
        /// lands then every other permanent in the back row.</summary>
        void LayoutPieces(List<JObject> field, bool isYou, HashSet<int> seen)
        {
            var creatures = new List<JObject>();
            var walkers = new List<JObject>();
            var lands = new List<JObject>();
            var others = new List<JObject>();
            foreach (var c in field)
            {
                if (IsAttachment(c)) continue;
                switch (Pieces.KindOf(c))
                {
                    case PieceKind.Card:       // face-down and unknown: it stands with the creatures
                    case PieceKind.Creature:
                    case PieceKind.Token: creatures.Add(c); break;
                    case PieceKind.Walker: walkers.Add(c); break;
                    case PieceKind.Land: lands.Add(c); break;
                    default: others.Add(c); break;
                }
            }
            PieceRow(creatures, walkers, isYou ? -56 : 215, 20, seen, isYou ? -1 : 1);
            PieceRow(lands, others, isYou ? -210 : 362, 10, seen, 0);
        }

        /// <summary>Turns cards into slots. Identical ones (see Pieces.StackKey) share a slot; the untapped and
        /// the tapped ones of a kind sit side by side, so tapping a land moves it one stack over.</summary>
        void AddSlots(List<Slot> slots, List<JObject> cards, bool newSection)
        {
            var order = new List<string>();
            var groups = new Dictionary<string, List<JObject>[]>();
            foreach (var c in cards)
            {
                int id = c.Value<int>("id");
                string key = Pieces.StackKey(c, hosts.Contains(id)) ?? "#" + id;
                List<JObject>[] g;
                if (!groups.TryGetValue(key, out g))
                {
                    g = new[] { new List<JObject>(), new List<JObject>() };
                    groups[key] = g;
                    order.Add(key);
                }
                g[c.Value<bool?>("tapped") == true ? 1 : 0].Add(c);
            }
            bool first = true;
            foreach (string key in order)
                foreach (var half in groups[key])
                {
                    if (half.Count == 0) continue;
                    var kind = Pieces.KindOf(half[0]);
                    slots.Add(new Slot
                    {
                        Cards = half, Kind = kind, Size = kind == PieceKind.Card ? FaceDownSize : Pieces.Of(kind).Size,
                        GapBefore = newSection && first && slots.Count > 0,
                    });
                    first = false;
                }
        }

        /// <summary>Lays one row of pieces, centred on the field; a row too long for the table is squeezed so
        /// the pieces overlap instead of running off it.</summary>
        void PieceRow(List<JObject> first, List<JObject> second, float y, int order, HashSet<int> seen, float attackDir)
        {
            var slots = new List<Slot>();
            AddSlots(slots, first, false);
            AddSlots(slots, second, true);
            if (slots.Count == 0) return;
            float x = 0;
            for (int i = 0; i < slots.Count; i++)
            {
                if (i > 0) x += slots[i].GapBefore ? SectionGap : PieceGap;
                slots[i].X = x;
                x += slots[i].Width;
            }
            float total = x, last = slots[slots.Count - 1].Width, squeeze = 1f;
            if (total > FieldWidth && total > last) squeeze = (FieldWidth - last) / (total - last);
            float left = FieldCenterX - Mathf.Min(total, FieldWidth) / 2f;

            for (int i = 0; i < slots.Count; i++)
            {
                var slot = slots[i];
                float sx = left + slot.X * squeeze + slot.Size.x / 2f;
                for (int k = 0; k < slot.Cards.Count; k++)
                {
                    var c = slot.Cards[k];
                    var w = Widget(c, seen);
                    w.Facing = attackDir > 0 ? -1f : 1f;       // the opponent's pieces face down the table
                    // the first piece of a stack lies in front and carries the count
                    w.Apply(c, slot.Kind, k == 0 ? slot.Cards.Count : 0);
                    int depth = Mathf.Min(k, StackShown - 1);
                    float yy = y + depth * StackStepY, ll = 0;
                    // creatures in combat step toward the middle of the table and rise a little off it
                    if (attackDir != 0 && (c.Value<bool?>("attacking") == true || c.Value<bool?>("blocking") == true))
                    {
                        yy += -attackDir * 30;
                        ll += CombatLift;
                    }
                    w.TargetPos = new Vector2(sx + depth * StackStepX, yy);
                    w.TargetSize = slot.Size;
                    // a tapped piece leans over and dims (CardWidget) instead of turning on its side
                    w.TargetRotation = c.Value<bool?>("tapped") == true ? (slot.Kind == PieceKind.Card ? -20 : TappedLean)
                                     : attackDir != 0 && c.Value<bool?>("attacking") == true ? AttackLean : 0;
                    w.TargetOrder = order * 1000 + i * 20 + 10 + (9 - Mathf.Min(k, 9));
                    w.TargetLift = ll;
                    w.HoverLift = k == 0 ? 0.12f : 0f;
                    w.RaiseOnHover = k == 0;
                }
            }
        }

        /// <summary>Auras and equipment sit behind the permanent they are attached to, peeking out above it.</summary>
        void PlaceAttachments(HashSet<int> seen)
        {
            if (attachments.Count == 0) return;
            // twice, so an aura on an equipped equipment finds its host already in place
            for (int pass = 0; pass < 2; pass++)
            {
                var count = new Dictionary<int, int>();
                foreach (var c in attachments)
                {
                    int host = AttachedTo(c).Value;
                    var kind = Pieces.KindOf(c);
                    var size = kind == PieceKind.Card ? FaceDownSize : Pieces.Of(kind).Size;
                    var w = Widget(c, seen);
                    if (pass == 0) w.Apply(c, kind, 0);
                    CardWidget hw;
                    if (!widgets.TryGetValue(host, out hw)) continue;
                    int n;
                    count.TryGetValue(host, out n);
                    count[host] = n + 1;
                    w.TargetPos = new Vector2(hw.TargetPos.x, hw.TargetPos.y + hw.TargetSize.y / 2f - size.y / 2f + AttachPeek * (n + 1));
                    w.TargetSize = size;
                    w.TargetRotation = hw.TargetRotation;
                    w.TargetOrder = hw.TargetOrder - 1 - Mathf.Min(n, 8);
                    w.TargetLift = hw.TargetLift;
                    w.HoverLift = 0.12f;
                    w.RaiseOnHover = true;       // hovering the sliver that shows brings the whole piece forward
                }
            }
        }

        void OnCardClicked(CardWidget w)
        {
            if (dialog != null || pause != null) return;
            JObject item;
            if (stackItems.TryGetValue(w, out item))
            {
                // a card on the stack stands for a spell or ability, which is chosen as such
                if (item.Value<bool?>("selectable") == true)
                    engine.Send(new { type = "action", action = "select_stack_item", stackId = item.Value<int>("id") });
                return;
            }
            engine.Send(new { type = "action", action = "select_card", cardId = w.Id });
        }

        void OnCardHovered(CardWidget w, bool on)
        {
            ShowPreview(on ? w.Data : null, (RectTransform)w.transform);
            JObject item;
            stackHover = on && stackItems.TryGetValue(w, out item) ? item : null;
            WriteStackSign();
        }

        // ------------------------------------------------------------------ the stack

        /// <summary>Lays the stack on the table as a loose pile of cards: what resolves next in front, the
        /// older ones peeking out behind it. A spell is its own card, so it glides here from the hand and
        /// on to the battlefield when it resolves; an ability gets a copy of its permanent's card, which
        /// comes out of that permanent.</summary>
        void BuildStack(JArray stack, HashSet<int> seen)
        {
            stackNow = stack;
            stackHover = null;
            stackWidgets.Clear();
            stackItems.Clear();
            int n = stack != null ? stack.Count : 0;
            var kept = new HashSet<int>();
            float peek = n > 1 ? Mathf.Min(StackPeek, 104f / (n - 1)) : 0;
            for (int i = 0; i < n; i++)
            {
                var item = stack[i] as JObject;
                if (item == null) continue;
                int sid = item.Value<int>("id");
                var src = item["sourceCard"] as JObject;
                int? cardId = IntOrNull(item["sourceCardId"]);
                // the face it shows: the source card as it is printed (not tapped, not marked as an attacker),
                // lit when the item itself can be chosen
                var face = src != null ? (JObject)src.DeepClone() : new JObject();
                if (src == null) face["name"] = Shorten(item.Value<string>("text"), 40);
                face["selectable"] = item.Value<bool?>("selectable") == true;
                face["chosen"] = false;
                face["actionable"] = false;
                face["tapped"] = false;
                face["attacking"] = false;
                face["blocking"] = false;

                CardWidget w;
                if (src != null && cardId != null && !seen.Contains(cardId.Value))
                {
                    face["id"] = cardId.Value;
                    w = Widget(face, seen);
                }
                else
                {
                    if (!stackCopies.TryGetValue(sid, out w) || w == null)
                    {
                        w = CardWidget.Create(cardsLayer, cardId ?? -1, shadowsLayer);
                        w.Clicked = OnCardClicked;
                        w.Hovered = OnCardHovered;
                        CardWidget source;
                        if (cardId != null && widgets.TryGetValue(cardId.Value, out source) && source != null)
                        {
                            var from = (RectTransform)source.transform;
                            w.StartAt(from.anchoredPosition, from.sizeDelta);
                        }
                        stackCopies[sid] = w;
                    }
                    kept.Add(sid);
                }
                w.Facing = 1f;
                w.Apply(face);
                float k = i - (n - 1) / 2f;
                w.TargetPos = StackCentre + new Vector2(k * peek, k * peek * 0.45f);
                w.TargetSize = StackCardSize;
                // a loose pile: each card lies a little askew, always the same way for the same item
                w.TargetRotation = ((sid * 37 % 7 + 7) % 7 - 3) * 0.9f;
                w.TargetOrder = 50000 + (n - i) * 2;
                w.TargetLift = StackLift;
                w.HoverLift = 0.15f;
                w.RaiseOnHover = true;
                stackWidgets[sid] = w;
                stackItems[w] = item;
            }
            foreach (int sid in stackCopies.Keys.Where(id => !kept.Contains(id)).ToList())
            {
                if (stackCopies[sid] != null) Object.Destroy(stackCopies[sid].gameObject);
                stackCopies.Remove(sid);
            }

            stackHalo.gameObject.SetActive(n > 0);
            stackSign.gameObject.SetActive(n > 0);
            if (n > 0)
            {
                // the glow takes the color of the light in the air of this playmat (its alpha is breathing)
                var mote = Playmats.Current.MoteColor;
                stackHalo.color = new Color(mote.r, mote.g, mote.b, stackHalo.color.a);
            }
            WriteStackSign();
        }

        /// <summary>The words under the pile: what resolves next, or the item under the pointer.</summary>
        void WriteStackSign()
        {
            if (stackText == null) return;
            int n = stackNow != null ? stackNow.Count : 0;
            if (n == 0) return;
            var item = stackHover ?? stackNow[0] as JObject;
            string head = stackHover != null && stackHover != stackNow[0] ? "ON THE STACK" : n > 1 ? "RESOLVES NEXT  ·  " + n + " WAITING" : "RESOLVES NEXT";
            stackText.text = "<color=#DEB868><size=13><b>" + head + "</b></size></color>\n" +
                             Shorten(item != null ? item.Value<string>("text") : "", 96);
        }

        // ------------------------------------------------------------------ arrows (targets and blocks)

        static int? IntOrNull(JToken t) { return t == null || t.Type == JTokenType.Null ? (int?)null : (int)t; }

        /// <summary>Draws an arc from everything on the stack to what it targets (blue for yours, amber for the
        /// opponent's; the top of the stack brightest), from each blocker to its attacker, and from an attacker
        /// to the planeswalker it attacks. Targeted permanents glow in the arrow's color.</summary>
        void BuildArrows(JObject game)
        {
            var list = new List<ArrowLayer.Arrow>();
            var targeted = new Dictionary<int, Color>();
            var stack = game["stack"] as JArray;
            if (stack != null)
                for (int i = 0; i < stack.Count; i++)
                {
                    var item = stack[i] as JObject;
                    var targets = item != null ? item["targets"] as JArray : null;
                    if (targets == null || targets.Count == 0) continue;
                    var color = IntOrNull(item["controllerId"]) == youId ? SpellBlue : Theme.Ember;
                    // the arc starts at the card that stands for this item in the pile
                    int sid = item.Value<int>("id");
                    var from = WidgetPoint(() => { CardWidget sw; return stackWidgets.TryGetValue(sid, out sw) ? sw : null; });
                    foreach (var t in targets.OfType<JObject>())
                    {
                        int? id = IntOrNull(t["id"]);
                        if (id == null) continue;
                        Func<Vector2?> to = null;
                        if (t.Value<string>("kind") == "card")
                        {
                            to = CardPoint(id.Value);
                            if (!targeted.ContainsKey(id.Value)) targeted[id.Value] = color;
                        }
                        else if (t.Value<string>("kind") == "player") to = PlayerPoint(id.Value);
                        if (to == null) continue;
                        list.Add(new ArrowLayer.Arrow { From = from, To = to, Color = color, Strength = i == 0 ? 1f : 0.45f, Rise = 0.30f });
                    }
                }

            var combat = game["combat"] as JArray;
            if (combat != null)
                foreach (var a in combat.OfType<JObject>())
                {
                    int? attacker = IntOrNull(a["attackerId"]);
                    if (attacker == null) continue;
                    var blockers = a["blockerIds"] as JArray;
                    if (blockers != null)
                        foreach (var b in blockers)
                            list.Add(new ArrowLayer.Arrow { From = CardPoint((int)b), To = CardPoint(attacker.Value), Color = CardWidget.BlockBlue, Strength = 0.9f, Rise = 0.10f });
                    var defender = a["defender"] as JObject;
                    int? walker = defender != null && defender.Value<string>("kind") == "card" ? IntOrNull(defender["id"]) : null;
                    if (walker != null)
                        list.Add(new ArrowLayer.Arrow { From = CardPoint(attacker.Value), To = CardPoint(walker.Value), Color = Theme.Danger, Strength = 0.9f, Rise = 0.18f });
                }

            foreach (var kv in widgets)
            {
                Color c;
                kv.Value.SetTargeted(targeted.TryGetValue(kv.Key, out c) ? c : (Color?)null);
            }
            arrows.Set(list);
            arrows.transform.SetAsLastSibling();     // over the player panels, which are made after it
        }

        /// <summary>The middle of a card on the table, in the arrow layer's coordinates (null while it has no widget).</summary>
        Func<Vector2?> CardPoint(int id)
        {
            return WidgetPoint(() => { CardWidget w; return widgets.TryGetValue(id, out w) ? w : null; });
        }

        Func<Vector2?> WidgetPoint(Func<CardWidget> which)
        {
            return () =>
            {
                var w = which();
                var cam = TableView.CardCamera;
                if (cam == null || w == null) return null;
                Vector3 screen = cam.WorldToScreenPoint(w.transform.position);
                Vector2 local;
                if (screen.z <= 0 || !RectTransformUtility.ScreenPointToLocalPointInRectangle(arrows.rectTransform, screen, null, out local)) return null;
                return local;
            };
        }

        Vector2 PanelPoint(RectTransform rt, float x, float y)
        {
            return arrows.rectTransform.InverseTransformPoint(rt.TransformPoint(Rect.NormalizedToPoint(rt.rect, new Vector2(x, y))));
        }

        /// <summary>A player's life orb.</summary>
        Func<Vector2?> PlayerPoint(int playerId)
        {
            return () =>
            {
                PlayerHud hud;
                if (!huds.TryGetValue(playerId, out hud) || hud.Orb == null) return null;
                return PanelPoint(hud.Orb, 0.5f, 0.5f);
            };
        }

        // ------------------------------------------------------------------ events (animation hooks)

        public void OnEvent(JObject ev)
        {
            string kind = ev.Value<string>("kind");
            var data = ev["data"] as JObject;
            if (data == null) return;
            string line = null;
            switch (kind)
            {
                case "TurnBegan":
                    line = "<color=#DEB868>Turn " + data.Value<int>("turnNumber") + ": " + RefName(data["turnOwner"]) + "</color>";
                    break;
                case "LandPlayed":
                    line = RefName(data["player"]) + " plays " + RefName(data["land"]);
                    break;
                case "SpellAbilityCast":
                    line = "Cast: " + Shorten(RefName(data["si"]), 60);
                    break;
                case "PlayerLivesChanged":
                {
                    var player = data["player"];
                    int pid = player != null && player.Type != JTokenType.Null ? player.Value<int>("id") : -1;
                    int delta = data.Value<int>("newLives") - data.Value<int>("oldLives");
                    PlayerHud hud;
                    if (huds.TryGetValue(pid, out hud)) hud.Pulse(delta);
                    line = RefName(data["player"]) + (delta >= 0 ? " gains " : " loses ") + Mathf.Abs(delta) + " life";
                    break;
                }
                case "CardDamaged":
                {
                    var card = data["card"];
                    int cid = card != null && card.Type != JTokenType.Null ? card.Value<int>("id") : -1;
                    CardWidget w;
                    if (widgets.TryGetValue(cid, out w)) w.FlashDamage();
                    break;
                }
                case "CardSacrificed":
                    line = RefName(data["card"]) + " is sacrificed";
                    break;
            }
            if (line == null) return;
            log.Add(line.Contains("<") ? line : Shorten(line, 44));
            logTimes.Add(Time.unscaledTime);
            if (log.Count > LogShown) { log.RemoveAt(0); logTimes.RemoveAt(0); }
            for (int i = 0; i < LogShown; i++)
            {
                int k = log.Count - LogShown + i;
                logLines[i].text = k >= 0 ? log[k] : "";
            }
            FadeLog();
        }

        static string RefName(JToken r) { return r == null || r.Type == JTokenType.Null ? "?" : r.Value<string>("name"); }

        static string Shorten(string s, int n) { return s == null ? "" : s.Length <= n ? s : s.Substring(0, n - 1) + "…"; }

        // ------------------------------------------------------------------ zone viewer

        void ShowZone(JObject player, string zone)
        {
            if (player == null) return;
            var zones = player["zones"] as JObject;
            var cards = zones != null ? zones[zone] as JArray : null;
            var d = Dialog(player.Value<string>("name") + "  ·  " + zone + "  (" + (cards != null ? cards.Count : 0) + ")");
            ScrollRect unused;
            var list = UIKit.ScrollList("List", d, out unused);
            ((RectTransform)list.parent.parent).Place(0, -10, 820, 480);
            if (cards == null || cards.Count == 0)
            {
                var none = UIKit.Label("None", d, "No cards here.", 20, Theme.TextDim, TextAnchor.MiddleCenter, FontStyle.Italic);
                none.rectTransform.Place(0, -10, 600, 40);
            }
            if (cards != null)
                foreach (JObject c in cards)
                {
                    var card = c;
                    var b = MenuKit.Flat(MenuKit.Btn("Card", list, c.Value<string>("name") ?? "Hidden card", null, 20, (Color)new Color32(36, 42, 78, 240)));
                    var t = b.GetComponentInChildren<Text>();
                    t.alignment = TextAnchor.MiddleLeft;
                    t.font = Theme.Font;
                    t.rectTransform.offsetMin = new Vector2(18, 4);
                    UIKit.Height(b, 44);
                    var hover = b.gameObject.AddComponent<HoverRelay>();
                    hover.OnHover = on => ShowPreview(on ? card : null);
                }
            var close = MenuKit.Btn("Close", d, "Close", CloseDialog, 22);
            close.GetComponent<RectTransform>().Place(0, -296, 240, 54);
        }

        // ------------------------------------------------------------------ requests (questions from the engine)

        public void ShowRequest(JObject req) { decisions.Show(req); }

        /// <summary>Drops any open question and the pause menu (the game is over).</summary>
        public void ClearDecisions()
        {
            decisions.Reset();
            ClosePause();
            CloseDialog();
        }

        RectTransform Dialog(string title)
        {
            CloseDialog();
            var shade = MenuKit.Veil(overlay, CloseDialog, 0.55f);
            shade.name = "Dialog";
            shade.transform.SetAsFirstSibling(); // keep the card preview above the dialog
            var box = MenuKit.Window("Box", shade.transform);
            box.Place(140, 0, 900, 700);
            MenuKit.FadeIn(box, 0.16f, 8f);
            var t = UIKit.Title("Title", box, title, 26, Theme.Brass);
            t.rectTransform.Place(0, 296, 820, 50);
            dialog = shade.gameObject;
            return box;
        }

        void CloseDialog()
        {
            if (dialog != null) Object.Destroy(dialog);
            dialog = null;
            if (previewPanel != null) previewPanel.gameObject.SetActive(false);
        }

        JObject CardFromRef(JObject opt)
        {
            if (opt == null) return null;
            CardWidget w;
            if (opt.Value<string>("kind") == "card" && widgets.TryGetValue(opt.Value<int>("id"), out w)) return w.Data;
            if (opt.Value<string>("kind") == "card")
                return new JObject { ["name"] = opt.Value<string>("name"), ["hidden"] = false };
            return null;
        }

        // ------------------------------------------------------------------ pause menu

        void TogglePause()
        {
            if (pause != null) ClosePause();
            else OpenPause();
        }

        void ClosePause()
        {
            if (pause != null) Object.Destroy(pause);
            pause = null;
            // settings may have changed while the menu was open
            if (logPanel != null) logPanel.gameObject.SetActive(Settings.ShowLog);
            if (state != null && piecesShown != Settings.ArtPieces) ApplyState(state);
        }

        /// <summary>Starts a pause screen: the veil that holds it (clicking outside goes back to the game).</summary>
        RectTransform PauseRoot(Action onVeilClick)
        {
            if (pause != null) Object.Destroy(pause);
            var veil = MenuKit.Veil(overlay, onVeilClick, 0.66f);
            veil.name = "Pause";
            pause = veil.gameObject;
            if (previewPanel != null) previewPanel.gameObject.SetActive(false);
            return veil.rectTransform;
        }

        void OpenPause()
        {
            var root = PauseRoot(ClosePause);
            var win = MenuKit.Window("PauseMenu", root);
            win.Place(0, 10, 520, 640);
            MenuKit.FadeIn(win, 0.16f, 8f);
            var title = UIKit.Title("Title", win, "Game menu", 34, Theme.Brass);
            title.rectTransform.Place(0, 250, 440, 50);
            MenuKit.Divider(win, 0, 208, 420);
            var note = UIKit.Label("Note", win, "The game waits for you while this is open.", 16, Theme.TextDim, TextAnchor.MiddleCenter, FontStyle.Italic);
            note.rectTransform.Place(0, 178, 440, 24);

            var resume = MenuKit.Btn("Resume", win, "Resume", ClosePause, 26, null, true);
            resume.GetComponent<RectTransform>().Place(0, 100, 400, 76);
            var field = MenuKit.Btn("Battlefield", win, "Change battlefield", OpenPauseBattlefields, 22);
            field.GetComponent<RectTransform>().Place(0, 14, 400, 60);
            var settings = MenuKit.Btn("Settings", win, "Settings", OpenPauseSettings, 22);
            settings.GetComponent<RectTransform>().Place(0, -58, 400, 60);
            var concede = MenuKit.Btn("Concede", win, "Concede this game", AskConcede, 22, (Color)new Color32(150, 46, 58, 255));
            concede.GetComponent<RectTransform>().Place(0, -160, 400, 60);
            var hint = UIKit.Label("Hint", win, "Battlefield:  " + Playmats.Current.Name, 16, Theme.TextDim);
            hint.rectTransform.Place(0, -250, 440, 24);
        }

        void OpenPauseBattlefields()
        {
            var root = PauseRoot(OpenPause);
            var win = MenuKit.Window("Battlefields", root);
            win.Place(0, 0, 1500, 900);
            MenuKit.FadeIn(win, 0.16f, 8f);
            MenuKit.Heading(win, "Choose a battlefield", -690, 386, 900, 40);
            MenuKit.Divider(win, 0, 340, 1400);
            var blurb = UIKit.Label("Blurb", win, "", 22, Theme.Text);
            blurb.supportRichText = true;
            blurb.rectTransform.Place(0, -262, 1300, 60);
            Action show = () =>
            {
                blurb.text = "<b>" + Playmats.Current.Name + "</b>\n" + Playmats.Current.Blurb;
                // cards take on the new board's light
                if (state != null) ApplyState(state);
            };
            var gallery = SettingsView.Gallery(win, 4, 320, show);
            gallery.anchoredPosition = new Vector2(0, 70);
            blurb.text = "<b>" + Playmats.Current.Name + "</b>\n" + Playmats.Current.Blurb;
            var done = MenuKit.Btn("Done", win, "Done", OpenPause, 26, null, true);
            done.GetComponent<RectTransform>().Place(0, -364, 320, 76);
        }

        void OpenPauseSettings()
        {
            var root = PauseRoot(OpenPause);
            var win = MenuKit.Window("Settings", root);
            win.Place(0, 0, 1780, 1000);
            MenuKit.FadeIn(win, 0.16f, 8f);
            MenuKit.Heading(win, "Settings", -830, 440, 600, 38);
            var body = UIKit.Rect("Body", win);
            body.Place(0, 10, 1660, 800);
            SettingsView.Build(body, toast, OpenPauseSettings, OpenPauseBattlefields, true);
            var done = MenuKit.Btn("Done", win, "Done", OpenPause, 24, null, true);
            done.GetComponent<RectTransform>().Place(700, -438, 260, 62);
        }

        void AskConcede()
        {
            if (!Settings.ConfirmConcede) { Concede(); return; }
            var root = PauseRoot(OpenPause);
            var win = MenuKit.Window("ConcedeDialog", root);
            win.Place(0, 0, 680, 340);
            MenuKit.FadeIn(win, 0.14f, 8f);
            var t = UIKit.Label("Text", win, "Concede this game?\n<size=20><color=#A0A2C0>It will count as a loss on your record.</color></size>", 28, Theme.Text);
            t.supportRichText = true;
            t.rectTransform.Place(0, 56, 600, 140);
            var yes = MenuKit.Btn("Yes", win, "Concede", Concede, 22, (Color)new Color32(168, 52, 64, 255));
            yes.GetComponent<RectTransform>().Place(-140, -96, 240, 62);
            var no = MenuKit.Btn("No", win, "Keep playing", ClosePause, 22, null, true);
            no.GetComponent<RectTransform>().Place(140, -96, 240, 62);
        }

        void Concede()
        {
            ClosePause();
            engine.Send(new { type = "action", action = "concede" });
        }
    }

    /// <summary>Player panel: name, life orb (click it to target that player), counts, mana pool, graveyard and exile.</summary>
    public class PlayerHud
    {
        readonly Image orb, orbGlow, ring;
        readonly Text life, library, hand;
        readonly RectTransform manaRow;
        readonly Button graveBtn, exileBtn;
        readonly int playerId;
        readonly Color ringIdle;
        JObject data;
        string manaShown;

        /// <summary>The life orb (arrows that target the player end here).</summary>
        public RectTransform Orb { get { return orb != null ? orb.rectTransform : null; } }

        public PlayerHud(RectTransform parent, JObject p, bool isYou, EngineConnection engine,
                         Action<JObject, string> showZone)
        {
            playerId = p.Value<int>("id");
            float y = isYou ? -330 : 330;
            var accent = isYou ? Theme.Aether : Theme.Ember;
            var panel = MenuKit.Window(isYou ? "YouHud" : "OppHud", parent, 0.95f);
            panel.Place(-830, y, 250, 208);

            var name = UIKit.Title("Name", panel, p.Value<string>("name"), 19, accent);
            name.rectTransform.Place(0, 80, 220, 28);
            name.horizontalOverflow = HorizontalWrapMode.Overflow;

            orbGlow = UIKit.Panel("OrbGlow", panel, new Color(Theme.Ember.r, Theme.Ember.g, Theme.Ember.b, 0.95f), Skin.Sprite("glow"));
            orbGlow.raycastTarget = false;
            orbGlow.rectTransform.Place(-62, 10, 190, 190);
            orbGlow.gameObject.AddComponent<Throb>();
            orbGlow.gameObject.SetActive(false);
            orb = UIKit.Panel("LifeOrb", panel, isYou ? (Color)new Color32(52, 190, 178, 255) : (Color)new Color32(226, 104, 78, 255), Skin.Sprite("orb"));
            orb.rectTransform.Place(-62, 10, 92, 92);
            ring = UIKit.Panel("Ring", orb.transform, Color.white, Skin.Sprite("orb_ring"));
            ring.raycastTarget = false;
            ring.rectTransform.Fill(-9);
            ringIdle = new Color(0.82f, 0.82f, 0.82f, 1f);
            var btn = orb.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() => engine.Send(new { type = "action", action = "select_player", playerId }));
            life = UIKit.Title("Life", orb.transform, "40", 38, Color.white);
            life.rectTransform.Fill(-10);
            var lifeShadow = life.gameObject.AddComponent<Outline>();
            lifeShadow.effectColor = new Color(0, 0, 0, 0.75f);
            lifeShadow.effectDistance = new Vector2(1.5f, -1.5f);

            library = Count(panel, "library", 34);
            hand = Count(panel, "hand", -2);

            manaRow = UIKit.Rect("Mana", panel);
            manaRow.Place(0, -48, 230, 26);

            graveBtn = ZoneButton(panel, "graveyard", -60, () => showZone(data, "Graveyard"));
            exileBtn = ZoneButton(panel, "exile", 60, () => showZone(data, "Exile"));
        }

        static Text Count(Transform panel, string icon, float y)
        {
            var ic = UIKit.Icon("Icon" + icon, panel, icon, Theme.TextDim, 24);
            ic.rectTransform.Place(18, y, 24, 24);
            var t = UIKit.Label("Count" + icon, panel, "", 17, Theme.Text, TextAnchor.MiddleLeft);
            t.rectTransform.Place(76, y, 84, 26);
            return t;
        }

        static Button ZoneButton(Transform panel, string icon, float x, Action onClick)
        {
            var b = MenuKit.Btn("Zone" + icon, panel, "", onClick, 15, (Color)new Color32(40, 46, 88, 255));
            b.GetComponent<RectTransform>().Place(x, -80, 112, 30);
            var t = b.GetComponentInChildren<Text>();
            t.rectTransform.offsetMin = new Vector2(30, 0);
            var ic = UIKit.Icon("Icon", b.transform, icon, Theme.Text, 20);
            ic.rectTransform.Place(-40, 0, 20, 20);
            return b;
        }

        public void Apply(JObject p)
        {
            data = p;
            life.text = p.Value<int>("life").ToString();
            var z = (JObject)p["zoneSizes"];
            library.text = "Library  " + z.Value<int>("library");
            hand.text = "Hand  " + z.Value<int>("hand");
            UIKit.SetButtonText(graveBtn, "Grave  " + z.Value<int>("graveyard"));
            UIKit.SetButtonText(exileBtn, "Exile  " + z.Value<int>("exile"));

            // mana pool: one gem per color that holds mana, with its amount
            var pool = (JObject)p["manaPool"];
            var parts = pool.Properties().Where(pr => (int)pr.Value > 0).ToList();
            string key = string.Join(",", parts.Select(pr => pr.Name + (int)pr.Value));
            if (key != manaShown)
            {
                manaShown = key;
                UIKit.Clear(manaRow);
                float w = parts.Count * 54, x = -w / 2 + 12;
                foreach (var pr in parts)
                {
                    var gem = UIKit.Panel("Gem", manaRow, MenuKit.GemColor(ManaLetter(pr.Name)), MenuKit.Gem);
                    gem.raycastTarget = false;
                    gem.rectTransform.Place(x, 0, 22, 22);
                    var n = UIKit.Label("N", manaRow, ((int)pr.Value).ToString(), 17, Theme.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
                    n.rectTransform.Place(x + 28, 0, 28, 24);
                    x += 54;
                }
            }

            orbGlow.gameObject.SetActive(p.Value<bool?>("selectable") == true);
            bool priority = p.Value<bool?>("hasPriority") == true;
            orb.transform.localScale = Vector3.one * (priority ? 1.07f : 1f);
            ring.color = priority ? Color.white : ringIdle;
        }

        /// <summary>The engine names mana by letter or by word; both give the gem's color.</summary>
        static char ManaLetter(string name)
        {
            if (string.IsNullOrEmpty(name)) return 'C';
            switch (name.ToLowerInvariant())
            {
                case "white": return 'W';
                case "blue": return 'U';
                case "black": return 'B';
                case "red": return 'R';
                case "green": return 'G';
                case "colorless": return 'C';
                default: return char.ToUpperInvariant(name[0]);
            }
        }

        public void Pulse(int delta)
        {
            orb.gameObject.AddComponent<Flash>().Color = delta < 0 ? Theme.Danger : Color.white;
        }
    }

    /// <summary>Briefly tints an image (damage, life change).</summary>
    public class Flash : MonoBehaviour
    {
        public Color Color = Color.red;
        Image img;
        Color original;
        float t;

        void Start()
        {
            img = GetComponent<Image>();
            if (img == null) { Destroy(this); return; }
            original = img.color;
        }

        void Update()
        {
            if (img == null) return;
            t += Time.deltaTime;
            float k = Mathf.Sin(Mathf.Clamp01(t / 0.5f) * Mathf.PI);
            img.color = Color.Lerp(original, Color, k);
            if (t >= 0.5f)
            {
                img.color = original;
                Destroy(this);
            }
        }
    }

    /// <summary>Makes a glow breathe slowly (its alpha rises and falls) to draw the eye.</summary>
    public class Throb : MonoBehaviour
    {
        public float Low = 0.45f, Speed = 3.2f;
        Graphic g;
        float full;

        void Awake()
        {
            g = GetComponent<Graphic>();
            if (g != null) full = g.color.a;
        }

        void Update()
        {
            if (g == null) return;
            var c = g.color;
            c.a = full * Mathf.Lerp(Low, 1f, 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * Speed));
            g.color = c;
        }
    }

    /// <summary>Calls back every frame (for small animations that need no class of their own).</summary>
    public class Ticker : MonoBehaviour
    {
        public Action Tick;
        void Update() { if (Tick != null) Tick(); }
    }

    /// <summary>Calls back when Esc is pressed (opens and closes the pause menu).</summary>
    public class KeyWatcher : MonoBehaviour
    {
        public Action OnEscape;

        void Update()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            if (OnEscape != null && Input.GetKeyDown(KeyCode.Escape)) OnEscape();
#endif
        }
    }

    /// <summary>Forwards pointer enter/exit to a callback (used for card previews in lists).</summary>
    public class HoverRelay : MonoBehaviour, UnityEngine.EventSystems.IPointerEnterHandler, UnityEngine.EventSystems.IPointerExitHandler
    {
        public Action<bool> OnHover;
        public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData e) { if (OnHover != null) OnHover(true); }
        public void OnPointerExit(UnityEngine.EventSystems.PointerEventData e) { if (OnHover != null) OnHover(false); }
    }
}
