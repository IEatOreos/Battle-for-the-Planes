// Battle for the Planes - the game table. Rebuilt from every "state" message the engine sends:
// cards are matched by id, so they glide from zone to zone instead of popping.
//
// Layout (1920x1080 reference, 0,0 = screen center):
//   players      : a round portrait with the life total beneath it (Avatars.cs): the opponent's at the top
//                  middle of the table, yours at the bottom middle, between your battlefield and your hand
//   left column  : player panels (counts, mana, graveyard and exile) and command zones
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
//   your hand    : held low along the bottom edge in a slight fan. Hovering a card shows it large; drag it
//                  along the hand to reorder it, or onto the table to play it (mana is paid automatically).
// When the game asks for something on the table the screen changes with it (see Mode): a banner across
// the middle says what it wants, cards that can't take part dim, and two buttons replace the turn buttons:
//   attackers    : No Attacks / All Attack, then Cancel Attacks / "2 Attackers"
//   blockers     : drag a line from one of your creatures to an attacker (or click it); No Blocks, then
//                  Cancel Blocks / "1 Blocker". When the opponent blocks you, a bubble says so.
//   targets      : the spell shows large on the right with an arc to the target under the pointer;
//                  Cancel / "Submit 1"
// Combat damage plays out: each creature lunges at what it hits, damage numbers float up, a player who is
// hit shakes and flashes (and the life on their plate drops as the blow lands), and each landing blow plays
// an impact sound (BattleSounds): light or heavy by its damage, or the finishing hit for the blow that wins.
// The table's other sounds (the opening hand, the hand, lands, turns, casting, combat choices, each swing and the
// opponent's defeat) are chosen by BattleCues.cs from what happens here, and played by BattleAudio.cs.
// The menu button (or Esc) opens the pause menu: resume, battlefield, settings, concede.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Planes
{
    public class Board
    {
        readonly EngineConnection engine;
        readonly RectTransform layer, overlay, cardsLayer, shadowsLayer, pilesLayer;
        readonly Action<string, Color> toast;
        readonly Dictionary<int, CardWidget> widgets = new Dictionary<int, CardWidget>();
        readonly Dictionary<int, PlayerHud> huds = new Dictionary<int, PlayerHud>();
        readonly Dictionary<int, PlayerAvatar> avatars = new Dictionary<int, PlayerAvatar>();
        /// <summary>Damage numbers, bursts and bubbles: over everything on the game screen.</summary>
        readonly RectTransform fxLayer;
        /// <summary>The last thing the engine told us about every card, by id (a spell being cast has left the
        /// hand but is not on the stack yet; its picture is still wanted).</summary>
        readonly Dictionary<int, JObject> lastSeen = new Dictionary<int, JObject>();
        /// <summary>The zone a card was last seen in before the one it is in now, by id.</summary>
        readonly Dictionary<int, string> zoneBefore = new Dictionary<int, string>();

        /// <summary>What the game is asking of you on the table right now.</summary>
        enum Mode { None, Attack, Block, Target }
        Mode mode;
        Button topPill, bottomPill;
        Text modeSubtitle;
        Action topAction, bottomAction;
        RectTransform banner;
        Text bannerText;
        static readonly Color PillAttack = new Color32(232, 52, 64, 255), PillOff = new Color32(58, 62, 92, 255);

        // ---- your hand
        /// <summary>The order you keep your hand in (card ids): new cards join at the right; dragging reorders.</summary>
        readonly List<int> handOrder = new List<int>();
        List<JObject> handCards = new List<JObject>();
        CardWidget handDrag, zoomed;
        bool dragOverBoard;
        /// <summary>A card dropped on the table to be played: it stays where it was dropped until the engine
        /// moves it, and its mana is paid with the Auto button.</summary>
        int playingId = -1, autoPayId = -1;
        float playingSince, autoPayUntil;
        static readonly Vector2 HandZoomSize = new Vector2(290, 405);

        // ---- blocking, targeting, combat
        /// <summary>Your creature whose blocking line is out (dragged or clicked), or -1.</summary>
        int blockFrom = -1;
        bool blockDragging;
        int hoverCard = -1, hoverPlayer = -1;
        /// <summary>Your attackers that are blocked (to say so once, when it happens).</summary>
        HashSet<int> blockedSeen = new HashSet<int>();
        RectTransform castPanel, castCard, castTextBox;
        RawImage castArt;
        Text castText;
        JObject castOf;
        RectTransform tipBox;
        Text tipText;
        /// <summary>When the next attacker may start its swing (blows land one after another).</summary>
        float nextStrike;
        // the game's result, once it has arrived (OnGameOver), for the match-winning blow's sound
        bool matchOver, finisherPlayed;
        string matchWinner;
        readonly List<string> log = new List<string>();

        Text turnText, stepText, promptText;
        /// <summary>The five phase emblems above the Next button (PhaseTrack.cs).</summary>
        PhaseTrack phases;
        RectTransform turnRow, columnShade;
        /// <summary>The whole game log (the fading lines show only the last few), and the panel that shows it.</summary>
        readonly List<string> history = new List<string>();
        GameObject logButton, historyPanel;
        Text historyText;
        Button okButton, cancelButton, passButton;
        Text okSubtitle, waitText;
        string nextSubtitle = "";
        GameObject waitBar;
        /// <summary>Holds the menu and log buttons and the log in the top right corner of any window.</summary>
        RectTransform topRight;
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
        RectTransform previewPanel, previewCard, previewTextBox, previewPlayable;
        /// <summary>The playable light around the enlarged hand card: its corners are rounder and it is twice as big.</summary>
        static readonly CardWidget.Edge PreviewEdge = new CardWidget.Edge { Radius = 19f, Line = 5f, Bloom = 26f };
        RawImage previewArt;
        Text previewText;
        JObject previewOf;
        GameObject previewShadow;
        /// <summary>Size of the pop-up card, and where it sits when it is not beside a card on the table.</summary>
        static readonly Vector2 PreviewSize = new Vector2(360, 505), PreviewHome = new Vector2(-640, 60);
        GameObject dialog, pause;
        readonly Decisions decisions;
        /// <summary>Which battle sound plays when (BattleCues.cs), and what the turn buttons say now, for their sounds.</summary>
        readonly BattleCues cues;
        string okLabelNow = "", cancelLabelNow = "";
        bool priorityNow, yourTurnNow, openerNow;
        int stackCountNow;

        // ---- 9.3 the opening hand: a view of its own over the dimmed table (OpeningHand.cs)
        OpeningHand opening;
        bool openingStarted;
        // ---- the help box by the corner buttons (what the game asks while choosing attackers, blockers or a
        // target: 9.5, 9.8 and the motion review), and the one-click target hint in place of a disabled Submit 0
        RectTransform helpBox, hintBox;
        Text helpTitle, helpBody, hintName;
        bool oneClickTarget;
        // ---- 9.9 the stack panel: the next effect in gold, the item under it in a row of its own (blue to inspect)
        RectTransform stackPanel, stackLowerHit;
        Image stackLowerBack;
        Text stackTopHead, stackTopKind, stackTopName, stackTopText, stackLowHead, stackLowKind, stackLowName, stackLowText;
        int inspectId = -1;
        bool lowerRowHovered;
        const float StackPanelW = 340f;
        // ---- 9.5 one impact for an attacker and its blocker hitting each other in one damage step
        /// <summary>Two creatures meeting in one damage step: one swing and one contact for both their blows (9.12).</summary>
        class Clash
        {
            public int Biggest;
            public bool Played, Landed;
            /// <summary>Whose blows it holds, and what each does as it lands (the card it hits, and the hit).</summary>
            public readonly HashSet<int> Sources = new HashSet<int>();
            public readonly List<KeyValuePair<CardWidget, Action>> Hits = new List<KeyValuePair<CardWidget, Action>>();
        }
        readonly Dictionary<string, Clash> clashes = new Dictionary<string, Clash>();
        /// <summary>Blocks whose damage has started to play out (their shield link is gone): "blocker|attacker".</summary>
        readonly HashSet<string> struckPairs = new HashSet<string>();
        // ---- 9.6 who each new attacker goes at (four players)
        readonly Dictionary<int, RectTransform> defenderTags = new Dictionary<int, RectTransform>();
        readonly Dictionary<int, int> defenderOf = new Dictionary<int, int>();
        // ---- 9.7 the end of the game
        Image inputLock;
        /// <summary>Set by PlanesApp: shows the result when a lost game's last blow has landed (OnGameOver said -1).</summary>
        public Action ResultReady;
        bool lossFired;
        /// <summary>A lost game's result waits this long after the last blow on your portrait (9.7, approved).</summary>
        const float LossAfterContact = 0.35f;
        // ---- a spell's own card waits where it was dropped while its target is chosen: hidden while the casting
        // panel shows it (one preview, 9.8)
        CardWidget castHidden;
        float turnPulseAt = -10f;
        JObject state;
        int youId = -1;
        // AI vs AI (WatchControls.cs): both seats are the AI's; the bottom one stands where "you" would
        bool watching;
        WatchBar watchBar;

        static readonly Vector2 FieldSize = new Vector2(110, 154);
        static readonly Vector2 LandSize = new Vector2(92, 129);
        // how high each zone's cards sit above the table, in metres
        const float HandLift = 1f, CombatLift = 0.2f;
        // board pieces: the space between neighbours and between the two halves of a row, how far each
        // piece of a stack peeks out from under the one in front, and how many of them show
        const float PieceGap = 12, SectionGap = 34, StackStepX = 9, StackStepY = 7, AttachPeek = 20;
        const int StackShown = 4;
        /// <summary>A crowded row: how far the room between pieces may close up, and how small its pieces may get,
        /// before they start to overlap.</summary>
        const float MinGapShare = 0.33f, MinCrowdScale = 0.8f;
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
        const float StackLift = 0.3f;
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

        /// <summary>A slot as it was placed in a creature row this state (see PairBlockers): its pieces, where it
        /// sits and how wide it is, and the stretch of table the row may use.</summary>
        class PlacedSlot
        {
            public List<CardWidget> Widgets = new List<CardWidget>();
            public float X, Width;
        }
        readonly List<KeyValuePair<Spot, List<PlacedSlot>>> creatureRows = new List<KeyValuePair<Spot, List<PlacedSlot>>>();

        // ---- where everything lies on the table
        /// <summary>A row of the battlefield: its line across the table and the stretch it may fill (table
        /// units). Anchor 0 centres the row in that stretch; 1 keeps it against the right end (it grows to the
        /// left); -1 against the left end.</summary>
        class Spot
        {
            public float Y, Left, Right;
            public int Anchor;
            /// <summary>The line for whole cards (board pieces switched off), when it differs.</summary>
            public float? CardY;
            public Spot(float y, float left, float right, int anchor = 0, float? cardY = null)
            { Y = y; Left = left; Right = right; Anchor = anchor; CardY = cardY; }
            public float Width { get { return Right - Left; } }
            /// <summary>Where a row this long starts on the left.</summary>
            public float Start(float length)
            {
                float shown = Mathf.Min(length, Width);
                return Anchor > 0 ? Right - shown : Anchor < 0 ? Left : (Left + Right) / 2f - shown / 2f;
            }
        }

        /// <summary>The table's layout. Wide: the camera shows the whole table (kept for games of three or more
        /// players). Close: two players; the camera comes in on the middle of the table, so cards, portraits and
        /// piles are larger, and each player's lands lie beside their portrait with their other permanents on
        /// its other side, under the row of creatures. Table units unless marked "screen".</summary>
        class Layout
        {
            /// <summary>How far the camera comes in (TableView.Zoom), its tilt off straight overhead (degrees) and
            /// its distance from the table (metres): nearer gives a stronger perspective.</summary>
            public float Zoom = 1f, CamTilt = TableView.WideTilt, CamDist = TableView.WideDist;
            /// <summary>The size of creatures (and piles and whole cards), of the other permanents, and of the
            /// portraits (screen), against the wide view's; and how much smaller the opponent's pieces are.</summary>
            public float Scale = 1f, PermScale = 1f, AvatarScale = 1f, OppScale = 1f;
            /// <summary>The room between neighbouring lands (table units; null: as between other pieces).</summary>
            public float? LandGap;
            public float HandY = -505, HandTop = -345, HandX = -60, HandWidth = 1100;
            public Vector2 HandSize = new Vector2(150, 210);
            /// <summary>The portraits (screen).</summary>
            public Vector2 AvatarYou = new Vector2(-60, -318), AvatarOpp = new Vector2(-60, 468);
            /// <summary>The middle of the opponent's fanned hand, the size of its cards and the most room between them.</summary>
            public Vector2 TheirHand = new Vector2(-60, 566), TheirCard = new Vector2(84, 118);
            public float TheirStep = 48, TheirSpread = 400;
            public Spot YouCreatures = new Spot(-50, -670, 550), OppCreatures = new Spot(205, -670, 550);
            /// <summary>Lands; the other permanents share their row unless they have one of their own.</summary>
            public Spot YouLands = new Spot(-200, -670, 550, 0, -215), OppLands = new Spot(350, -670, 550, 0, 352);
            public Spot YouOthers, OppOthers;
            public Vector2 YouCommand = new Vector2(-830, -160), OppCommand = new Vector2(-830, 130);
            public float CommandWidth = 220;
            /// <summary>The middle of each player's three piles (the library), and whether the opponent's name lies
            /// left of their piles (else right).</summary>
            public Vector2 YouPiles = new Vector2(-749, -378), OppPiles = new Vector2(344, 453);
            /// <summary>Where the opponent's name starts (its left end), when it lies in a corner of its own
            /// instead of beside their piles.</summary>
            public Vector2? OppName;
            /// <summary>The corner cluster: the turn buttons, the phase emblems and the turn line over them, and the
            /// game's question above (screen). Null keeps the wide view's right-hand column.</summary>
            public Vector2? Next;
            /// <summary>The fading log lines stay on screen (else the log opens from a small button).</summary>
            public bool LogShown = true;
            public Vector2 StackCentre = new Vector2(780, 356), StackCardSize = new Vector2(134, 188);
            public float StackPeek = 38, StackSignY = -156, StackSignScale = 1f;
            /// <summary>The banner across the middle of the table, and the left and right ends of the field (screen).</summary>
            public Vector2 Banner = new Vector2(-60, 82);
            public float FieldLeft = -705, FieldRight = 600;
            /// <summary>The piles' size against the wide table's (null: PermScale).</summary>
            public float? PileScale;
            /// <summary>Where the folded log's button sits (screen, top right corner holder).</summary>
            public Vector2 LogButton = new Vector2(898, 462);
            /// <summary>The portraits as points on the table (projected to the screen when the game starts), in
            /// place of AvatarYou and AvatarOpp. An opponent's is in its seat's own frame.</summary>
            public Vector2? AvatarYouTable, AvatarOppTable;

            // ---- more than two players: each opponent has a seat of its own
            /// <summary>The opponents' seats in turn order after you (on your left, across, on your right), each a
            /// layout whose Opp... fields (and Scale, PermScale, AvatarScale...) hold that seat. Null: one opponent,
            /// across the table, in this layout's own Opp... fields.</summary>
            public Layout[] Seats;
            /// <summary>A seat's own frame on the table: every Opp... place of the seat is given as if it sat across
            /// the table (its side of the field toward the far edge, the middle of the table down), then turned
            /// SeatAngle degrees (counter-clockwise) about the table centre and moved by SeatOrigin. 90 seats a player
            /// on your left, facing the middle; -90 on your right.</summary>
            public Vector2 SeatOrigin;
            public float SeatAngle;

            /// <summary>A point of this seat's own frame as a point on the table.</summary>
            public Vector2 SeatPoint(Vector2 local) { return SeatOrigin + Turn(local, SeatAngle); }

            public static Vector2 Turn(Vector2 v, float degrees)
            {
                float a = degrees * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a);
                return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
            }

            public static readonly Layout Wide = new Layout();

            /// <summary>Four-player Commander (and three): the camera shows the whole table, as in the wide view. You
            /// sit at the near edge; the opponents sit one to a side, in turn order: on your left, across, on your
            /// right (with three players, left and right). The side seats' cards lie turned to face the middle.
            /// Each seat has its own flat, clear spot for its piles: yours in the near left corner, the opponent
            /// across in the far right one (the wide view's spots), the side seats' in the far corners on their
            /// side. Every place is listed in tools/playmats/keepclear.py for the boards.</summary>
            public static readonly Layout Four = new Layout
            {
                Scale = 0.8f, PermScale = 0.68f, AvatarScale = 1f, PileScale = 0.85f,
                HandY = -470, HandTop = -345, HandX = 0, HandWidth = 900, HandSize = new Vector2(130, 182),
                AvatarYouTable = new Vector2(0, -275),
                YouCreatures = new Spot(-150, -520, 520),
                YouLands = new Spot(-268, -520, -80, 1), YouOthers = new Spot(-268, 80, 520, -1),
                YouCommand = new Vector2(-570, -400), CommandWidth = 80,
                YouPiles = new Vector2(-749, -378),
                StackCentre = new Vector2(430, 10), StackCardSize = new Vector2(100, 140), StackPeek = 28,
                StackSignY = -90, StackSignScale = 0.72f,
                Banner = new Vector2(-120, 28), FieldLeft = -620, FieldRight = 620,
                Next = new Vector2(815, -409), LogShown = false, LogButton = new Vector2(700, 510),
                Seats = new[]
                {
                    SideSeat(90),
                    new Layout
                    {
                        Scale = 0.64f, PermScale = 0.544f, AvatarScale = 0.85f, PileScale = 0.75f,
                        OppCreatures = new Spot(165, -500, 500),
                        OppLands = new Spot(270, -500, -80, 1), OppOthers = new Spot(270, 80, 500, -1),
                        OppCommand = new Vector2(-470, 440), CommandWidth = 70,
                        OppPiles = new Vector2(344, 450), OppName = new Vector2(-380, 440),
                        // the hand of card backs at the seat's scale (the 1v1 hand's size times 0.544 / 0.785), on
                        // screen; the portrait in front of it at the top, as in a two-player game
                        TheirHand = new Vector2(0, 498), TheirCard = new Vector2(46, 65), TheirStep = 26, TheirSpread = 210,
                        AvatarOppTable = new Vector2(0, 436),
                    },
                    SideSeat(-90),
                },
            };

            /// <summary>A seat on your left (angle 90) or right (-90). In its own frame its field runs along the
            /// table's side, from a little above your field to near the far corner; its piles, portrait and
            /// command zone sit in that far corner, its hand along the side edge.</summary>
            static Layout SideSeat(float angle)
            {
                float k = angle > 0 ? 1f : -1f;      // the right seat is the left one mirrored
                return new Layout
                {
                    SeatOrigin = new Vector2(-800 * k, 0), SeatAngle = angle,
                    Scale = 0.64f, PermScale = 0.544f, AvatarScale = 0.85f, PileScale = 0.75f,
                    OppCreatures = new Spot(-140, k > 0 ? -120 : -240, k > 0 ? 240 : 120),
                    OppLands = new Spot(-35, k > 0 ? -120 : -240, k > 0 ? 240 : 120),
                    OppCommand = new Vector2(270 * k, 60), CommandWidth = 70,
                    OppPiles = new Vector2(420 * k, 75),
                    // the name lies flat beneath the portrait (its left end, in the seat's frame)
                    OppName = new Vector2(330 * k, k > 0 ? 40 : -200),
                    // the hand of card backs at the seat's scale, inside the side edge of the screen
                    TheirHand = new Vector2(0, 70), TheirCard = new Vector2(46, 65), TheirStep = 26, TheirSpread = 200,
                    AvatarOppTable = new Vector2(420 * k, -80),
                };
            }

            /// <summary>Two players, at about the scale of the big online clients' one-on-one table.</summary>
            /// <summary>Two players, laid out after the big online clients' one-on-one table (Marshall's layout
            /// guide, measured at 1920 x 1080): your creatures about 190 x 156 on screen and the opponent's 92% of
            /// that, both portraits on the middle line with their life plates at 15% and 84% down, the lands
            /// spread out left of each portrait, the hand pinned to the bottom edge, the turn buttons in the
            /// bottom right corner with the phase emblems over them, and the log folded away.</summary>
            public static readonly Layout Close = new Layout
            {
                // 15 degrees off overhead from 11 m: the same untapped creature is about 190 px wide in your row
                // and 174 px in the opponent's at 1920 x 1080 (perspective gives 0.97 of that, OppScale the rest)
                Zoom = 1.4f, CamTilt = 15f, CamDist = 11f,
                Scale = 1f, PermScale = 0.84f, AvatarScale = 1.3f, OppScale = 0.935f, LandGap = 24,
                HandY = -370, HandTop = -266, HandX = 0, HandWidth = 658, HandSize = new Vector2(120, 168),
                AvatarYou = new Vector2(0, -290), AvatarOpp = new Vector2(0, 450),
                TheirHand = new Vector2(0, 435), TheirCard = new Vector2(67, 94), TheirStep = 38, TheirSpread = 300,
                YouCreatures = new Spot(-39, -452, 452), OppCreatures = new Spot(145, -469, 469),
                YouLands = new Spot(-168.5f, -544, -156, 1), OppLands = new Spot(259, -591, -170, 1),
                YouOthers = new Spot(-168.5f, 69, 386, -1), OppOthers = new Spot(259, 75, 284, -1),
                YouCommand = new Vector2(-610, -109), OppCommand = new Vector2(-637, 112), CommandWidth = 150,
                YouPiles = new Vector2(-505, -306), OppPiles = new Vector2(427, 358), OppName = new Vector2(-692, 401),
                StackCentre = new Vector2(559, 168), StackCardSize = new Vector2(100, 140), StackPeek = 28,
                StackSignY = -90, StackSignScale = 0.72f,
                Banner = new Vector2(0, 72), FieldLeft = -700, FieldRight = 660,
                Next = new Vector2(815, -409), LogShown = false,
            };
        }
        Layout L = Layout.Wide;
        bool layoutChosen;
        /// <summary>More than two players at the table (Commander free-for-all).</summary>
        bool multiplayer;
        /// <summary>The seat layout each opponent's card was laid out in this state, by card id (yours are not listed).</summary>
        readonly Dictionary<int, Layout> layoutOf = new Dictionary<int, Layout>();

        static readonly string[] PhaseNames = { "Untap", "Upkeep", "Draw", "Main 1", "Combat", "Main 2", "End" };
        static readonly Color Glass = new Color(1, 1, 1, 0.93f);

        public Board(RectTransform layer, RectTransform overlay, EngineConnection engine, Action<string, Color> toast = null)
        {
            this.layer = layer;
            this.overlay = overlay;
            this.engine = engine;
            this.toast = toast ?? ((text, color) => { });
            cues = new BattleCues(id => { CardWidget cw; return widgets.TryGetValue(id, out cw) && cw != null ? cw.Data : null; });
            BuildStatic();
            arrows = ArrowLayer.Create(layer);
            fxLayer = UIKit.Rect("Effects", layer).Fill();
            // cards lie on the table in perspective (see TableView); the panels stay flat on screen
            cardsLayer = TableView.CreateCardCanvas(layer, out shadowsLayer);
            // the libraries, graveyards and exiles lie on the table too, under the cards
            pilesLayer = UIKit.Rect("Piles", cardsLayer.parent).Fill();
            pilesLayer.SetSiblingIndex(cardsLayer.GetSiblingIndex());
            BuildStackZone();
            BuildPreview();
            decisions = new Decisions(overlay, engine, ShowPreview, CardFromRef);
            // lives on a child of the game layer, so it goes away with the game
            UIKit.Rect("Keys", layer).gameObject.AddComponent<KeyWatcher>().OnEscape = TogglePause;
            opening = new OpeningHand(overlay,
                id => engine.Send(new { type = "action", action = "select_card", cardId = id }),
                (id, on) => { if (on) cues.HandFocus(id, true, Input.mousePosition); else cues.HandUnfocus(id); },
                () => { cues.OkPressed("Keep", false, 0, false); SendOk(); }, SendCancel, SendOk, SendCancel,
                label => cues.ButtonHover(label, false));
            // the cards leaving the opening hand go to real places on the table: your library, and your hand (9.11)
            opening.LibraryPoint = () =>
            {
                PlayerHud hud;
                if (youId < 0 || !huds.TryGetValue(youId, out hud)) return null;
                return OverlayPoint(cardsLayer.TransformPoint(hud.LibraryAt));
            };
            opening.HandBox = id =>
            {
                CardWidget w;
                if (!widgets.TryGetValue(id, out w) || w == null) return null;
                // the card itself, not the box around it: a fanned card is turned, and the one that flies to it turns too
                ((RectTransform)w.transform).GetWorldCorners(corners);
                var at = new Vector2[4];           // lower left, upper left, upper right, lower right
                for (int i = 0; i < 4; i++)
                {
                    var p = OverlayPoint(corners[i]);
                    if (p == null) return null;
                    at[i] = p.Value;
                }
                Vector2 across = ((at[2] - at[1]) + (at[3] - at[0])) / 2f, up = ((at[1] - at[0]) + (at[2] - at[3])) / 2f;
                return new OpeningHand.Pose
                {
                    Center = (at[0] + at[1] + at[2] + at[3]) / 4f,
                    Size = new Vector2(across.magnitude, up.magnitude),
                    Angle = Mathf.Atan2(across.y, across.x) * Mathf.Rad2Deg,
                };
            };
            // the moment a kept card's copy has gone, the real one stands in its place, in the same frame (9.12)
            opening.HandLanded = id =>
            {
                CardWidget w;
                if (widgets.TryGetValue(id, out w) && w != null) w.Veiled = false;
            };
            opening.ReturnLanded = () =>
            {
                PlayerHud hud;
                if (youId >= 0 && huds.TryGetValue(youId, out hud)) { hud.LibraryLag = opening.Returning; hud.Reapply(); }
            };
            BuildStackPanel();
            fxLayer.gameObject.AddComponent<Ticker>().Tick = EveryFrame;
        }

        // ------------------------------------------------------------------ static parts

        void BuildStatic()
        {
            // ---- right column
            // (pinned to the top right corner of any window: see Pin)
            topRight = Corner("TopRight", new Vector2(1, 1));
            var menuBtn = MenuKit.IconBtn("Menu", topRight, "pause", TogglePause, 46);
            menuBtn.GetComponent<RectTransform>().Place(922, 510, 46, 46);
            var menuHint = UIKit.Label("MenuHint", topRight, "Menu  (Esc)", 15, Theme.Text, TextAnchor.MiddleRight);
            menuHint.rectTransform.Place(820, 510, 140, 24);
            MenuKit.Shadowed(menuHint);

            // a soft shade with no edge behind the words on the right, so they read on any playmat
            var shade = UIKit.Sliced("ColumnShade", layer, "shadow", new Color(0, 0, 0, 0.95f));
            shade.rectTransform.Place(ColumnCentre, -96, 420, 340);
            shade.raycastTarget = false;
            columnShade = shade.rectTransform;
            // Marshall wants the corner clear: no box behind the buttons and words (their own shadows carry them)
            shade.gameObject.SetActive(false);

            // ---- whose turn it is and the step, on one line; under it the phase emblems, over the Next button
            var turn = UIKit.Rect("Turn", layer);
            turn.Place(ColumnCentre, -190, 340, 70);
            turnRow = turn;
            turnText = UIKit.Label("Who", turn, "", 17, Theme.Text, TextAnchor.MiddleLeft);
            turnText.supportRichText = true;
            turnText.rectTransform.Place(ColumnLeft - ColumnCentre + 150, 26, 300, 26);
            MenuKit.Shadowed(turnText);
            stepText = UIKit.Label("Step", turn, "", 16, Theme.Text, TextAnchor.MiddleRight, FontStyle.Bold);
            stepText.rectTransform.Place(92, 26, 160, 24);
            MenuKit.Shadowed(stepText);
            foreach (var g in turn.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
            phases = new PhaseTrack(turn, new Vector2(-24, -14));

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
            promptText.rectTransform.Place(ColumnCentre, -100, 310, 92);
            promptText.supportRichText = true;
            promptText.raycastTarget = false;
            MenuKit.Shadowed(promptText, 0.95f);

            // ---- the turn buttons
            // the big plate names the move, and a small orange plate under it where it takes the game ("To Combat")
            okButton = MenuKit.GlowPill("OK", layer, "Next", () =>
            {
                cues.OkPressed(okLabelNow, priorityNow, stackCountNow, yourTurnNow);
                engine.Send(new { type = "action", action = "ok" });
            }, PillNext, 26);
            okButton.gameObject.AddComponent<HoverRelay>().OnHover = on =>
            {
                if (on && okButton.interactable) cues.ButtonHover(okLabelNow, nextSubtitle == "To Combat");
            };
            okButton.GetComponent<RectTransform>().Place(ColumnCentre - 24, -268, 220, 64);
            okSubtitle = MenuKit.PillSub(okButton);
            passButton = MenuKit.GlowPill("PassTurn", layer, "", () =>
            {
                cues.PassPressed(yourTurnNow);
                engine.Send(new { type = "action", action = "pass_until_end_of_turn" });
            }, PillNext, 12);
            passButton.GetComponent<RectTransform>().Place(ColumnCentre + 116, -268, 52, 42);
            var skip = UIKit.Icon("Icon", passButton.transform, "skip", MenuKit.PlateText, 22);
            skip.rectTransform.anchorMin = skip.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            skip.rectTransform.anchoredPosition = Vector2.zero;
            // the skip button has no words: while the pointer is on it, the small plate under Next says what it does
            passButton.gameObject.AddComponent<HoverRelay>().OnHover = on =>
                okSubtitle.text = on ? "Pass until my turn" : nextSubtitle;
            cancelButton = MenuKit.GlowPill("Cancel", layer, "Cancel", () => engine.Send(new { type = "action", action = "cancel" }), PillQuiet, 16);
            cancelButton.gameObject.AddComponent<HoverRelay>().OnHover = on => { if (on) cues.ButtonHover(cancelLabelNow, false); };
            cancelButton.GetComponent<RectTransform>().Place(ColumnCentre - 24, -370, 170, 36);   // under Next's step plate
            MenuKit.SetPillGlow(cancelButton, false);

            // ---- while the opponent acts: the brown plate with the hourglass, and whose move it is under it
            var bar = UIKit.Rect("Waiting", layer);
            bar.Place(ColumnCentre - 24, -268, 220, 52);
            if (Skin.Has("btn_wait"))
            {
                var plate = UIKit.Panel("Plate", bar, Color.white, Skin.Sprite("btn_wait"));
                plate.preserveAspect = true;
                plate.rectTransform.Fill();
            }
            else
            {
                UIKit.Sliced("Fill", bar, "action_fill", WaitBronze).rectTransform.Fill();
                UIKit.Sliced("Rim", bar, "action_rim", Color.white).rectTransform.Fill();
                var glass = UIKit.Icon("Hourglass", bar, "hourglass", new Color32(40, 26, 12, 255), 22);
                glass.rectTransform.anchorMin = glass.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                glass.rectTransform.anchoredPosition = Vector2.zero;
                glass.gameObject.AddComponent<Throb>().Low = 0.35f;
            }
            foreach (var g in bar.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
            waitBar = bar.gameObject;
            waitText = UIKit.Label("WaitingFor", layer, "", 15, Theme.TextDim, TextAnchor.MiddleCenter);
            waitText.rectTransform.Place(ColumnCentre - 24, -308, 260, 22);
            waitText.raycastTarget = false;
            MenuKit.Shadowed(waitText, 0.95f);

            // ---- the two buttons of an attack, a block or a choice of targets (they replace the turn buttons)
            topPill = MenuKit.GlowPill("ModeTop", layer, "", () => { if (topAction != null) topAction(); }, PillEnd, 18);
            topPill.GetComponent<RectTransform>().Place(ColumnCentre - 24, -222, 200, 42);
            bottomPill = MenuKit.GlowPill("ModeBottom", layer, "", () => { if (bottomAction != null) bottomAction(); }, PillNext, 25);
            bottomPill.GetComponent<RectTransform>().Place(ColumnCentre - 24, -282, 236, 64);
            modeSubtitle = MenuKit.PillSub(bottomPill);
            topPill.gameObject.SetActive(false);
            bottomPill.gameObject.SetActive(false);
            modeSubtitle.gameObject.SetActive(false);
            foreach (var pill in new[] { topPill, bottomPill })
                pill.gameObject.AddComponent<HoverRelay>().OnHover = on => { if (on && mode == Mode.Attack) cues.ButtonHover("", true); };

            // ---- the banner across the middle of the table: what the game wants ("Choose attackers")
            banner = UIKit.Rect("Banner", layer);
            banner.Place(L.Banner.x, L.Banner.y, 820, 50);
            var band = UIKit.Sliced("Band", banner, "shadow", new Color(0, 0, 0, 0.88f));
            band.rectTransform.Fill(-16);
            band.rectTransform.offsetMin = new Vector2(-160, -16);
            band.rectTransform.offsetMax = new Vector2(160, 16);
            bannerText = UIKit.Label("Text", banner, "", 26, Theme.Text, TextAnchor.MiddleCenter);
            bannerText.rectTransform.Fill();
            bannerText.horizontalOverflow = HorizontalWrapMode.Overflow;
            MenuKit.Shadowed(bannerText);
            foreach (var g in banner.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
            banner.gameObject.SetActive(false);

            // ---- the help box above the attack, block and target buttons: what the game asks, kept off the table
            // so it never covers the cards being chosen (9.5, 9.8; the attack prompt by the motion review)
            helpBox = UIKit.Rect("Help", layer);
            helpBox.Place(ColumnCentre - 24, -150, 300, 74);
            var hb = UIKit.Sliced("Back", helpBox, "panel_soft", new Color32(10, 12, 28, 228));
            hb.pixelsPerUnitMultiplier = 1.6f;
            hb.rectTransform.Fill();
            helpTitle = UIKit.Title("Title", helpBox, "", 20, Theme.Text, TextAnchor.UpperLeft);
            helpTitle.rectTransform.Fill(12);
            helpTitle.rectTransform.offsetMax = new Vector2(-12, -9);
            helpBody = UIKit.Label("Body", helpBox, "", 16, new Color32(196, 200, 226, 255), TextAnchor.LowerLeft);
            helpBody.supportRichText = true;
            helpBody.rectTransform.Fill(12);
            helpBody.rectTransform.offsetMin = new Vector2(12, 10);
            foreach (var g in helpBox.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
            helpBox.gameObject.SetActive(false);

            // ---- a target picked with one click: in place of a disabled "Submit 0", what a click will choose
            // (no button: it takes no input)
            hintBox = UIKit.Rect("ClickToChoose", layer);
            hintBox.Place(ColumnCentre - 24, -282, 236, 60);
            var hback = UIKit.Sliced("Back", hintBox, "panel_soft", new Color32(10, 14, 34, 236));
            hback.pixelsPerUnitMultiplier = 1.6f;
            hback.rectTransform.Fill();
            var hedge = UIKit.Sliced("Edge", hintBox, "frame", new Color(SpellBlue.r, SpellBlue.g, SpellBlue.b, 0.7f));
            hedge.fillCenter = false;
            hedge.rectTransform.Fill(-1);
            var htitle = UIKit.Label("Title", hintBox, "CLICK TO CHOOSE", 14, SpellBlue, TextAnchor.UpperCenter, FontStyle.Bold);
            htitle.rectTransform.Fill(6);
            hintName = UIKit.Title("Name", hintBox, "", 19, Theme.Text, TextAnchor.LowerCenter);
            hintName.rectTransform.Fill(6);
            hintName.rectTransform.offsetMin = new Vector2(6, 8);
            hintName.horizontalOverflow = HorizontalWrapMode.Overflow;
            foreach (var g in hintBox.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
            hintBox.gameObject.SetActive(false);

            // the turn line stands out for a moment when the turn passes to another player (see OnEvent TurnBegan)
            turnRow.gameObject.AddComponent<Ticker>().Tick = () =>
            {
                float t = Time.unscaledTime - turnPulseAt;
                float k = t >= 0f && t < 0.6f && !Settings.ReducedMotion ? Mathf.Sin(t / 0.6f * Mathf.PI) : 0f;
                turnText.rectTransform.localScale = Vector3.one * (1f + 0.14f * k);
                var c = turnText.color;
                turnText.color = new Color(c.r, c.g, c.b, t >= 0f && t < 0.6f && Settings.ReducedMotion ? 0.6f + 0.4f * (t / 0.6f) : 1f);
            };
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
            stackHalo.rectTransform.Place(L.StackCentre.x, L.StackCentre.y, 400, 360);
            stackHalo.gameObject.AddComponent<Throb>().Speed = 2.2f;

            stackSign = UIKit.Rect("StackSign", cardsLayer);
            stackSign.Place(L.StackCentre.x, L.StackCentre.y + L.StackSignY, 320, 72);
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
            // a card in your hand that you can play keeps its loud blue glow while held up large
            // (it must never catch the pointer: the card under it would lose the hover and flicker)
            float outset;
            var edge = UIKit.Panel("Playable", previewPanel, Color.white, CardWidget.PlayableEdge(PreviewEdge, out outset));
            edge.type = Image.Type.Sliced;
            edge.pixelsPerUnitMultiplier = CardWidget.EdgeDetail;
            edge.raycastTarget = false;
            edge.rectTransform.Fill(-outset);
            previewPlayable = edge.rectTransform;
            previewPlayable.gameObject.SetActive(false);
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

            // the words that explain what the card's state and keywords mean, beside the pop-up
            tipBox = UIKit.Rect("Tips", overlay);
            var tipBack = UIKit.Sliced("Back", tipBox, "panel_soft", new Color32(10, 12, 26, 240));
            tipBack.pixelsPerUnitMultiplier = 1.4f;
            tipBack.rectTransform.Fill();
            var tipEdge = UIKit.Sliced("Edge", tipBox, "frame", new Color(Theme.Brass.r, Theme.Brass.g, Theme.Brass.b, 0.7f));
            tipEdge.fillCenter = false;
            tipEdge.rectTransform.Fill(-1);
            tipText = UIKit.Label("Text", tipBox, "", 17, Theme.Text, TextAnchor.UpperLeft);
            tipText.supportRichText = true;
            tipText.verticalOverflow = VerticalWrapMode.Overflow;
            tipText.rectTransform.Fill(14);
            foreach (var g in tipBox.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
            tipBox.gameObject.SetActive(false);

            // the spell you are choosing targets for, large on the right of the table
            castPanel = UIKit.Rect("Casting", overlay);
            castPanel.Place(ColumnCentre - 10, 100, 250, 349);
            var castGlow = UIKit.Sliced("Glow", castPanel, "frame_glow", SpellBlue);
            castGlow.rectTransform.Fill(-30);
            castGlow.gameObject.AddComponent<Throb>().Low = 0.55f;
            UIKit.Sliced("Shadow", castPanel, "shadow", new Color(0, 0, 0, 0.9f)).rectTransform.Fill(-30);
            castTextBox = MenuKit.Window("TextBox", castPanel).Fill();
            castText = UIKit.Label("Text", castTextBox, "", 17, Theme.Text, TextAnchor.UpperLeft);
            castText.supportRichText = true;
            castText.rectTransform.Fill(18);
            var cc = UIKit.Sliced("Card", castPanel, "panel_soft", Color.white);
            cc.pixelsPerUnitMultiplier = 0.9f;
            cc.rectTransform.Fill();
            cc.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            castCard = cc.rectTransform;
            castArt = UIKit.Rect("Art", castCard).gameObject.AddComponent<RawImage>();
            castArt.rectTransform.Fill();
            foreach (var g in castPanel.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
            castPanel.gameObject.SetActive(false);
        }

        void ShowPreview(JObject card) { ShowPreview(card, null); }

        /// <summary>Shows the whole card. With <paramref name="beside"/> (a card or piece on the table) the
        /// pop-up opens right next to it; otherwise at its usual place left of the table. With
        /// <paramref name="zoomOf"/> (a card in your hand) it is that card held up large above the hand.</summary>
        void ShowPreview(JObject card, RectTransform beside, RectTransform zoomOf = null)
        {
            previewOf = card;
            inspected = null;
            if (card == null || card.Value<bool?>("hidden") == true)
            {
                previewPanel.gameObject.SetActive(false);
                tipBox.gameObject.SetActive(false);
                return;
            }
            previewPanel.gameObject.SetActive(true);
            previewPanel.sizeDelta = zoomOf != null ? HandZoomSize : PreviewSize;
            var keepClear = beside != null ? KeepClear(beside) : null;
            previewPanel.anchoredPosition = zoomOf != null ? ZoomPlace(zoomOf) : ClearOf(PreviewPlace(beside), beside, keepClear);
            previewPlayable.gameObject.SetActive(zoomOf != null && card.Value<bool?>("actionable") == true);
            ShowTips(card, keepClear);
            // your own face-down permanent: you may peek at the real card; anyone else's shows its back
            var shown = card["real"] as JObject ?? card;
            bool faceDown = card.Value<bool?>("faceDown") == true;
            string name = shown.Value<string>("name");
            string text = "<b><size=24>" + name + "</size></b>   " + CardWidget.FormatCost(shown.Value<string>("manaCost")) +
                          "\n<color=#DEB868>" + shown.Value<string>("typeLine") + "</color>\n\n" + shown.Value<string>("oracleText");
            if (shown.Value<bool?>("isCreature") == true)
                text += "\n\n<b>" + shown.Value<int>("power") + " / " + shown.Value<int>("toughness") + "</b>";
            if (faceDown)
                text = "<color=#9FC8FF><i>Face down: a " + card.Value<int>("power") + "/" + card.Value<int>("toughness") +
                       " creature to everyone else</i></color>\n\n" + text;
            var counters = card["counters"] as JObject;
            if (counters != null && counters.Count > 0)
                text += "\nCounters: " + string.Join(", ", counters.Properties().Select(p => p.Name + " x" + p.Value));
            previewText.text = text;
            previewTextBox.gameObject.SetActive(true);
            previewCard.gameObject.SetActive(false);
            previewShadow.SetActive(false);        // the text window brings its own
            if (faceDown && shown == card)
            {
                // someone else's face-down card: its back is all there is to see
                var back = Skin.Texture("UI/cardback");
                if (back != null)
                {
                    previewArt.texture = back;
                    previewCard.gameObject.SetActive(true);
                    previewShadow.SetActive(true);
                    previewTextBox.gameObject.SetActive(false);
                }
                return;
            }
            if (CardImages.Instance == null) return;
            CardImages.Instance.Request(name, CardImages.SetOf(shown, "setCode"), tex =>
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
            float tableRight = L.FieldRight, tableLeft = L.FieldLeft;
            // choosing a target: the pop-up opens on the far side from the spell (on the right), never between them
            float x = mode == Mode.Target && left - w / 2 >= area.xMin + 10 ? left
                    : right + w / 2 <= tableRight ? right
                    : left - w / 2 >= tableLeft ? left
                    : right + w / 2 <= area.xMax - 10 ? right : left;
            x = Mathf.Clamp(x, area.xMin + w / 2 + 10, area.xMax - w / 2 - 10);
            float y = Mathf.Clamp(r.center.y, area.yMin + h / 2 + 10, area.yMax - h / 2 - 10);
            // never over the turn buttons in the corner: the choice being made stays in sight
            if (L.Next != null)
            {
                var n = L.Next.Value;
                if (x + w / 2 > n.x - 150 && y - h / 2 < n.y + 250)
                    x = Mathf.Min(x, left, n.x - 150 - w / 2);
            }
            return new Vector2(x, y);
        }

        /// <summary>What a pop-up must not hide while a fight is being decided: the names over the attackers, the banner, the
        /// other creatures in the fight, the opponents' portraits and names (all on screen, in the overlay's units), and
        /// the piece looked at itself.</summary>
        List<Rect> KeepClear(RectTransform beside)
        {
            var list = new List<Rect>();
            Rect r;
            foreach (var tag in defenderTags.Values)
                if (tag != null && tag.gameObject.activeInHierarchy) list.Add(OverlayRect(tag));
            if (banner.gameObject.activeInHierarchy) list.Add(OverlayRect(bannerText.rectTransform, bannerText.preferredWidth));
            foreach (var w in widgets.Values)
                if (w != null && (w.transform == beside || InCombat(w)) && OnScreenRect((RectTransform)w.transform, out r)) list.Add(r);
            if (mode == Mode.Attack || mode == Mode.Block)
                foreach (var kv in avatars)
                {
                    if (kv.Key == youId) continue;
                    list.Add(OverlayRect(kv.Value.Portrait));
                    PlayerHud hud;
                    if (huds.TryGetValue(kv.Key, out hud) && OnScreenRect(hud.NamePlate, out r)) list.Add(r);
                }
            return list;
        }

        /// <summary>A part of the screen in the overlay's units (<paramref name="width"/>: narrower than its box, centred).</summary>
        Rect OverlayRect(RectTransform rt, float width = -1f)
        {
            var box = rt.rect;
            if (width >= 0f && width < box.width) box = new Rect(box.center.x - width / 2f, box.y, width, box.height);
            Vector2 a = overlay.InverseTransformPoint(rt.TransformPoint(box.min)), b = overlay.InverseTransformPoint(rt.TransformPoint(box.max));
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }

        /// <summary>How much of <paramref name="clear"/> a box of this size would hide (square units).</summary>
        static float Hides(Vector2 centre, Vector2 size, List<Rect> clear)
        {
            float sum = 0f;
            foreach (var r in clear)
            {
                float x = Mathf.Min(centre.x + size.x / 2f, r.xMax) - Mathf.Max(centre.x - size.x / 2f, r.xMin);
                float y = Mathf.Min(centre.y + size.y / 2f, r.yMax) - Mathf.Max(centre.y - size.y / 2f, r.yMin);
                if (x > 0f && y > 0f) sum += x * y;
            }
            return sum;
        }

        /// <summary>The usual place if it hides nothing that must stay in sight, else the nearest place that hides least.</summary>
        Vector2 ClearOf(Vector2 usual, RectTransform beside, List<Rect> clear)
        {
            Rect piece;
            var size = PreviewSize;
            if (beside == null || clear == null || clear.Count == 0 || !OnScreenRect(beside, out piece)) return usual;
            if (Hides(usual, size, clear) <= 0f) return usual;
            var area = overlay.rect;
            float loX = area.xMin + size.x / 2f + 10f, hiX = area.xMax - size.x / 2f - 10f;
            float loY = area.yMin + size.y / 2f + 10f, hiY = area.yMax - size.y / 2f - 10f;
            // the edges of everything to keep clear are where a clear place can begin
            var xs = new List<float> { usual.x, loX, hiX };
            var ys = new List<float> { usual.y, loY, hiY };
            foreach (var r in clear)
            {
                xs.Add(r.xMin - size.x / 2f - 12f);
                xs.Add(r.xMax + size.x / 2f + 12f);
                ys.Add(r.yMin - size.y / 2f - 12f);
                ys.Add(r.yMax + size.y / 2f + 12f);
            }
            Vector2 best = usual;
            float least = float.MaxValue;
            foreach (float x in xs)
                foreach (float y in ys)
                {
                    var at = new Vector2(x, y);
                    if (x < loX || x > hiX || y < loY || y > hiY) continue;
                    // never over the turn buttons in the corner
                    if (L.Next != null && x + size.x / 2f > L.Next.Value.x - 150f && y - size.y / 2f < L.Next.Value.y + 250f) continue;
                    // hiding anything is worse than opening farther away
                    float cost = Hides(at, size, clear) + (at - usual).magnitude;
                    if (cost < least) { least = cost; best = at; }
                }
            return best;
        }

        /// <summary>Where a hand card held up large goes: straight above where it sits, its lower edge just off
        /// the bottom of the screen.</summary>
        Vector2 ZoomPlace(RectTransform card)
        {
            var area = overlay.rect;
            float w = HandZoomSize.x, h = HandZoomSize.y;
            Rect r;
            float x = OnScreenRect(card, out r) ? r.center.x : 0;
            x = Mathf.Clamp(x, area.xMin + w / 2 + 10, area.xMax - w / 2 - 10);
            return new Vector2(x, area.yMin + h / 2 + 6);
        }

        static readonly string[][] Keywords =
        {
            new[] { "Flying", "Can't be blocked except by creatures with flying or reach." },
            new[] { "Reach", "Can block creatures with flying." },
            new[] { "Trample", "Combat damage beyond what kills its blockers goes to the player or planeswalker it attacks." },
            new[] { "Haste", "Can attack and use {T} abilities the turn it comes under your control." },
            new[] { "Vigilance", "Attacking doesn't cause it to tap." },
            new[] { "Deathtouch", "Any amount of damage it deals to a creature is enough to destroy it." },
            new[] { "Lifelink", "Damage it deals also causes its controller to gain that much life." },
            new[] { "Double strike", "Deals both first-strike and regular combat damage." },
            new[] { "First strike", "Deals combat damage before creatures without first strike." },
            new[] { "Menace", "Can't be blocked except by two or more creatures." },
            new[] { "Hexproof", "Can't be the target of spells or abilities your opponents control." },
            new[] { "Indestructible", "Damage and effects that say \"destroy\" don't destroy it." },
            new[] { "Defender", "Can't attack." },
            new[] { "Ward", "Whenever it becomes the target of a spell or ability an opponent controls, counter it unless that player pays the ward cost." },
            new[] { "Flash", "You may cast it any time you could cast an instant." },
            new[] { "Shroud", "Can't be the target of spells or abilities." },
        };

        /// <summary>What the card's state and keywords mean, one short entry each.</summary>
        static List<string> Tips(JObject card)
        {
            var tips = new List<string>();
            bool field = card.Value<string>("zone") == "Battlefield", creature = card.Value<bool?>("isCreature") == true;
            if (field && card.Value<bool?>("tapped") == true)
                tips.Add("<b>Tapped</b>\n" + (creature ? "Creatures tap when they attack. Tapped creatures can't block." : "It has been used this turn."));
            if (field && creature && card.Value<bool?>("summoningSick") == true)
                tips.Add("<b>Summoning sick</b>\nIt came under its controller's control this turn: it can't attack or use {T} abilities yet.");
            if (field && card.Value<bool?>("faceDown") == true)
                tips.Add("<b>Face down</b>\n" + (card["real"] is JObject
                    ? "To everyone else it's a 2/2 creature with no name. Only you can see what it really is."
                    : "A 2/2 creature with no name, text or cost. Its controller knows what it really is."));
            if (field && card.Value<bool?>("attacking") == true) tips.Add("<b>Attacking</b>\nIt is attacking this combat.");
            if (field && card.Value<bool?>("blocking") == true) tips.Add("<b>Blocking</b>\nIt is blocking an attacker this combat.");
            string text = card.Value<string>("oracleText") ?? "";
            var parts = new List<string>();
            foreach (var line in text.Split('\n'))
                foreach (var part in line.Split(',', ';'))
                    parts.Add(part.Trim());
            foreach (var k in Keywords)
                if (parts.Any(part => part.StartsWith(k[0], StringComparison.OrdinalIgnoreCase) && part.Length <= k[0].Length + 14
                                      && !(k[0] == "First strike" && part.StartsWith("Double", StringComparison.OrdinalIgnoreCase))))
                    tips.Add("<b>" + k[0] + "</b>\n" + k[1]);
            return tips;
        }

        /// <summary>Puts the tips beside the pop-up (on the side with more room), level with its top.</summary>
        void ShowTips(JObject card, List<Rect> clear = null)
        {
            var tips = Tips(card);
            if (tips.Count == 0) { tipBox.gameObject.SetActive(false); return; }
            const float w = 300;
            tipText.text = "<size=15>" + string.Join("\n\n", tips) + "</size>";
            tipBox.gameObject.SetActive(true);
            tipBox.sizeDelta = new Vector2(w, 100);
            float h = Mathf.Max(54, tipText.preferredHeight + 30);
            var p = previewPanel.anchoredPosition;
            var size = previewPanel.sizeDelta;
            var area = overlay.rect;
            float x = p.x > 0 ? p.x - size.x / 2 - 14 - w / 2 : p.x + size.x / 2 + 14 + w / 2;
            float y = Mathf.Clamp(p.y + size.y / 2 - h / 2, area.yMin + h / 2 + 8, area.yMax - h / 2 - 8);
            if (clear != null)
            {
                // on the side that hides nothing of the fight; where neither does, the card speaks for itself (9.12)
                float other = p.x > 0 ? p.x + size.x / 2 + 14 + w / 2 : p.x - size.x / 2 - 14 - w / 2;
                float here = Hides(new Vector2(x, y), new Vector2(w, h), clear);
                if (here > 0f && other - w / 2 > area.xMin + 8 && other + w / 2 < area.xMax - 8)
                {
                    float there = Hides(new Vector2(other, y), new Vector2(w, h), clear);
                    if (there < here) { x = other; here = there; }
                }
                if (here > 0f && (mode == Mode.Attack || mode == Mode.Block)) { tipBox.gameObject.SetActive(false); return; }
            }
            tipBox.anchoredPosition = new Vector2(x, y);
            tipBox.sizeDelta = new Vector2(w, h);
            tipBox.SetAsLastSibling();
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
            if (!layoutChosen) UseLayout(players.Count <= 2 ? Layout.Close : Layout.Four);
            if (game.Value<bool?>("watching") == true) StartWatching(game.Value<int?>("watchSpeed") ?? Watch.Speed);
            var you = players.FirstOrDefault(p => p.Value<bool>("isYou")) as JObject;
            var opps = Opponents(players);
            var opp = opps.FirstOrDefault();
            multiplayer = players.Count > 2;

            // whose turn: their name in their color (teal = you, amber = the opponent), and the step as a dot
            var active = players.FirstOrDefault(p => p.Value<int>("id") == game.Value<int?>("activePlayerId")) as JObject;
            bool yourTurn = active != null && active.Value<bool>("isYou");
            var turnColor = yourTurn ? Theme.Aether : Theme.Ember;
            string who = active == null ? "" : yourTurn && !watching ? "Your turn" : active.Value<string>("name") + "'s turn";
            turnText.text = "<color=#DEB868><size=14>TURN " + game.Value<int>("turn") + "</size></color>   " +
                            "<color=#" + ColorUtility.ToHtmlStringRGB(turnColor) + ">" + who + "</color>";
            string phase = game.Value<string>("phase");
            int step = PhaseIndex(phase);
            phases.Show(PhaseTrack.SlotOf(step));
            stepText.text = step < 0 ? "" : step == 4 ? CombatStep(phase) : PhaseNames[step];
            stepText.color = turnColor;

            // what the game is asking
            var prompt = (JObject)msg["prompt"];
            var okInfo = (JObject)prompt["ok"];
            var cancelInfo = (JObject)prompt["cancel"];
            bool okOn = okInfo.Value<bool>("enabled"), cancelOn = cancelInfo.Value<bool>("enabled");
            string message = prompt.Value<string>("message") ?? "";
            bool priority = message.StartsWith("Priority:");
            string okLabel = okInfo.Value<string>("label") ?? "", cancelLabel = cancelInfo.Value<string>("label") ?? "";
            int? promptCard = IntOrNull(prompt["cardId"]);

            Remember(players, game["stack"] as JArray);
            AutoPay(okLabel, okOn, priority);
            if (playingId >= 0 && priority && Time.time - playingSince > 0.6f) playingId = -1;

            mode = watching ? Mode.None : ModeOf(game, players, prompt, phase, yourTurn, okOn, priority, message, cancelLabel, promptCard);
            if (mode != Mode.Block) { blockFrom = -1; blockDragging = false; }
            // the attack, the blocks or the target are settled: what was looked at to choose them goes (9.12)
            if (mode != modeBefore && modeBefore != Mode.None) StaleInspection();
            modeBefore = mode;
            // more than one opponent: the attack goes at the player picked (Forge's "current defender"), and a
            // click on another portrait switches to them
            var defender = mode == Mode.Attack && multiplayer
                ? players.OfType<JObject>().FirstOrDefault(p => !p.Value<bool>("isYou") && p.Value<bool?>("chosen") == true) : null;
            bool pickFirst = message.IndexOf("Who would you like to start this game", StringComparison.OrdinalIgnoreCase) >= 0;
            // paying for a spell or ability: the cost across the table, so it is plain what the game waits for
            string payCost = mode == Mode.None ? PayCost(message) : null;
            // what the game asks while you choose attackers, blockers or a target: in the help box by the buttons,
            // never across the cards being chosen (9.5, 9.8, and the attack prompt by the motion review)
            string helpT = null, helpB = null;
            if (mode == Mode.Attack)
            {
                helpT = "Choose attackers";
                helpB = defender != null ? "Click a creature to attack " + NameWithSeat(defender, false) + ", or a portrait to switch."
                                         : "Click each creature you want to attack with.";
            }
            else if (mode == Mode.Block) { helpT = "Choose blockers"; helpB = "Drag or click to assign a block."; }
            else if (mode == Mode.Target) { helpT = "Choose a target"; helpB = Restriction(message); }
            helpTitle.text = helpT ?? "";
            helpBody.text = helpB ?? "";
            helpBox.gameObject.SetActive(helpT != null && !watching);
            promptText.text = helpT != null || pickFirst ? "" : CleanPrompt(message);
            // the banner across the table: whom new attackers go at (four players, 9.6), the coin toss, a cost to pay
            bannerText.supportRichText = true;
            bannerText.text = defender != null ? "New attackers face  <color=#FFC25A>" + NameWithSeat(defender, true) + "</color>"
                            : pickFirst ? "You won the coin toss. Click the portrait of the player who goes first."
                            : payCost != null ? "Pay " + payCost + ":  tap your lands" + (okOn ? ", or press Auto" : "") : "";
            // its dark band is no wider than those words need, clear of the side players' creatures
            banner.sizeDelta = new Vector2(defender != null ? Mathf.Min(820f, bannerText.preferredWidth + 240f) : 820f, banner.sizeDelta.y);
            banner.gameObject.SetActive(defender != null || payCost != null || pickFirst);
            if (logPanel != null) logPanel.gameObject.SetActive(Settings.ShowLog && L.LogShown && mode != Mode.Target);

            // the turn buttons (while the game asks for attackers, blockers or targets, the mode's buttons instead)
            bool special = mode != Mode.None;
            okButton.gameObject.SetActive(!special && okOn);
            okSubtitle.gameObject.SetActive(!special && okOn);
            passButton.gameObject.SetActive(!special && okOn && priority);
            waitBar.SetActive(!special && !okOn && !cancelOn);
            waitText.gameObject.SetActive(!special && !okOn && !cancelOn);
            string mainLabel = okLabel;
            var stackForButton = game["stack"] as JArray;
            int waitingOnStack = stackForButton != null ? stackForButton.Count : 0;
            if (okOn && priority && waitingOnStack > 0)
            {
                // something is waiting to resolve (9.2, approved): passing gives the others their chance to respond and
                // resolves the top item; it does not move the turn on. The count is the stack's own, as on the stack sign.
                mainLabel = "Pass priority";
                MenuKit.SetPill(okButton, mainLabel, PillNext, true);
                nextSubtitle = waitingOnStack + " on stack";
            }
            else if (okOn && priority)
            {
                // with nothing else to do, the button names where pressing it takes the game
                bool ending = yourTurn && (step == 5 || step == 6);
                mainLabel = ending ? "End Turn" : yourTurn ? "Next" : "Pass";
                MenuKit.SetPill(okButton, mainLabel, ending ? PillEnd : PillNext, !ending);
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
            okButton.interactable = okOn;
            MenuKit.SetPillGlow(okButton, okOn);
            bool showSecond = !special && cancelOn && !string.IsNullOrEmpty(cancelLabel) && cancelLabel != mainLabel;
            cancelButton.gameObject.SetActive(showSecond);
            if (showSecond) UIKit.SetButtonText(cancelButton, cancelLabel);
            var waitingOn = yourTurn ? null : active;
            waitText.text = waitingOn != null ? waitingOn.Value<string>("name") + "'s move" : "Waiting…";
            oneClickTarget = mode == Mode.Target && !okOn && (prompt.Value<int?>("selectMin") ?? 0) == 1
                             && (prompt.Value<int?>("selectMax") ?? 0) == 1 && ChosenCount(game) == 0;
            ModeButtons(game, you, okOn, cancelOn);
            decisions.UpdateTray(prompt);
            UpdateOpening(game, prompt, you, okOn, cancelOn, okLabel, cancelLabel, message, pickFirst);
            if (watching)
            {
                // nobody plays: the speed buttons stand where the turn buttons would
                foreach (var b in new Component[] { okButton, okSubtitle, passButton, cancelButton, waitText })
                    b.gameObject.SetActive(false);
                waitBar.SetActive(false);
                promptText.text = "";
                banner.gameObject.SetActive(false);
            }

            var seen = new HashSet<int>();
            piecesShown = Settings.ArtPieces;
            creatureRows.Clear();
            layoutOf.Clear();
            FindAttachments(players.OfType<JObject>().ToArray());
            for (int i = 0; i < opps.Count; i++) LayoutOpponent(opps[i], SeatFor(i, opps.Count), seen);
            if (you != null) LayoutPlayer(you, true, seen);
            NoteCombat(game);
            PairBlockers(game);
            PlaceAttachments(seen);
            BuildStack(game["stack"] as JArray, seen);

            foreach (var id in widgets.Keys.Where(k => !seen.Contains(k)).ToList())
            {
                var w = widgets[id];
                // a card dropped on the table to be played waits where it was dropped while its mana is paid
                if (id == playingId && w != null) continue;
                widgets.Remove(id);
                if (w == null) continue;
                if (w == handDrag) handDrag = null;
                if (w == zoomed) HideZoom();
                if (w == castHidden) castHidden = null;
                if (hoverCard == id) hoverCard = -1;
                if (w == inspected || w == waitingHover) { DropInspection(); waitingHover = null; }
                // it leaves the table toward where it went (its graveyard, exile or library), a token dissipates
                Vector2? toward;
                bool token;
                LeaveFor(id, w, players, out toward, out token);
                if (OpeningCovers(w, id)) w.Veiled = true;     // a card sent back from the opening hand: that view shows its trip
                w.LeaveToward = toward;
                w.LeaveAsToken = token;
                if (!token) travelling[id] = w;      // its pile shows it once it gets there, not before
                // a creature that dies in this clash stays until the last blow by it or at it has landed and it has
                // recoiled, then leaves from there, and an aura on it goes with it (it stays drawn above its
                // neighbours meanwhile, though they close up the row behind it: 9.11, 9.12)
                if (w.Host != null && w.Host.InFight && !seen.Contains(w.Host.Id)) w.LeaveWith = w.Host;
                if (w.InFight || w.LeaveWith != null)
                {
                    w.DestroyWhenStill = true;
                    w.Retire();
                    lingering[id] = w;
                    continue;
                }
                w.Depart(toward, token);
            }
            foreach (var h in huds.Values) h.ShowPiles();
            VeilHand();
            SortCards();

            MarkWhoCanAct(you);
            Threats(game, players);
            SayWhenBlocked(game, yourTurn);
            ShowCast(mode == Mode.Target ? promptCard : null);
            RefreshHighlights();
            if ((game["combat"] == null || game["combat"].Type == JTokenType.Null || ((JArray)game["combat"]).Count == 0) && !BlowsPending())
            {
                // combat is over and its blows have landed: its links and clashes are done with
                struckPairs.Clear();
                clashes.Clear();
                whooshes.Clear();
            }
            BuildArrows(game);
            UpdateDefenderTags(game, players);

            // what the buttons say now (their sounds go by it), then the sounds this state brings
            okLabelNow = okOn ? mainLabel : "";
            cancelLabelNow = showSecond ? cancelLabel : "";
            priorityNow = okOn && priority;
            yourTurnNow = yourTurn;
            openerNow = !watching && okOn && okLabel.StartsWith("Keep", StringComparison.OrdinalIgnoreCase);   // Forge's Keep / Mulligan
            var stackNowArr = game["stack"] as JArray;
            stackCountNow = stackNowArr != null ? stackNowArr.Count : 0;
            cues.OnState(game, mode.ToString(), openerNow);
        }

        /// <summary>A holder that keeps its children at the same distance from one corner of the screen (corner:
        /// (1, 0) bottom right, (1, 1) top right) whatever the window's shape. Its children are placed in the
        /// usual centred 1920 x 1080 units: at 1920 x 1080 nothing moves; a wider or taller window carries them
        /// out to its corner instead of leaving them inside it.</summary>
        RectTransform Corner(string name, Vector2 corner)
        {
            var rt = UIKit.Rect(name, layer);
            rt.anchorMin = rt.anchorMax = corner;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = Vector2.zero;
            rt.anchoredPosition = new Vector2((0.5f - corner.x) * 1920f, (0.5f - corner.y) * 1080f);
            return rt;
        }

        /// <summary>Moves pieces of the screen into a corner holder (see Corner), keeping their places and their
        /// order of drawing.</summary>
        void Pin(RectTransform corner, params Component[] parts)
        {
            var list = parts.Where(c => c != null).Select(c => c.transform)
                            .Where(t => t.parent == layer).OrderBy(t => t.GetSiblingIndex()).ToList();
            if (list.Count == 0) return;
            corner.SetSiblingIndex(list[0].GetSiblingIndex());
            foreach (var t in list) t.SetParent(corner, false);
        }

        /// <summary>A vector turned counter-clockwise by <paramref name="degrees"/> (a seat's frame on the table).</summary>
        public static Vector2 TurnVector(Vector2 v, float degrees) { return Layout.Turn(v, degrees); }

        /// <summary>The other players in turn order, starting with the one after you (the seating order the
        /// engine sends, turned so that you come first).</summary>
        static List<JObject> Opponents(JArray players)
        {
            var all = players.OfType<JObject>().ToList();
            int me = all.FindIndex(p => p.Value<bool>("isYou"));
            if (me < 0) return all.Skip(1).ToList();
            return Enumerable.Range(1, all.Count - 1).Select(k => all[(me + k) % all.Count]).ToList();
        }

        /// <summary>The seat of opponent <paramref name="i"/> of <paramref name="n"/> (in turn order after you): the
        /// layout's own opponent places with one opponent; with three, left, across, right; with two, left and right.</summary>
        Layout SeatFor(int i, int n)
        {
            if (L.Seats == null || n <= 1) return L.Seats != null && n == 1 ? L.Seats[1] : L;
            if (n == 2) return L.Seats[i == 0 ? 0 : 2];
            return L.Seats[Mathf.Min(i, L.Seats.Length - 1)];
        }

        /// <summary>Lays out an opponent in their seat: in the seat's own frame first (as if they sat across the
        /// table), then every card they got this state is turned and moved into the seat.</summary>
        void LayoutOpponent(JObject p, Layout seat, HashSet<int> seen)
        {
            var main = L;
            var before = new HashSet<int>(seen);
            L = seat;
            try { LayoutPlayer(p, false, seen); }
            finally { L = main; }
            foreach (int id in seen.Where(k => !before.Contains(k)))
            {
                layoutOf[id] = seat;
                CardWidget w;
                if (seat == main || !widgets.TryGetValue(id, out w) || w == null) continue;
                if (seat.SeatAngle == 0 && seat.SeatOrigin == Vector2.zero) continue;
                w.TargetPos = seat.SeatPoint(w.TargetPos);
                w.TargetRotation += seat.SeatAngle;
            }
        }

        /// <summary>Sets the table's layout for this game (chosen once, by the number of players) and brings the
        /// camera in to match.</summary>
        void UseLayout(Layout l)
        {
            layoutChosen = true;
            L = l;
            TableView.Zoom = l.Zoom;
            TableView.Tilt = l.CamTilt;
            TableView.Dist = l.CamDist;
            banner.anchoredPosition = l.Banner;
            float k = l.StackCardSize.x / Layout.Wide.StackCardSize.x;
            stackHalo.rectTransform.anchoredPosition = l.StackCentre;
            stackHalo.rectTransform.sizeDelta = new Vector2(400, 360) * k;
            stackSign.anchoredPosition = l.StackCentre + new Vector2(0, l.StackSignY);
            stackSign.localScale = Vector3.one * l.StackSignScale;

            if (l.Next != null)
            {
                // the corner cluster, from the bottom up: Cancel, Next (and its step plate), the phase emblems,
                // the turn line, the attack/block buttons, and the game's question above them
                var n = l.Next.Value;
                okButton.GetComponent<RectTransform>().Place(n.x, n.y, 245, 56);
                passButton.GetComponent<RectTransform>().Place(n.x - 122 - 36, n.y, 52, 42);
                cancelButton.GetComponent<RectTransform>().Place(n.x, n.y - 86, 170, 36);
                waitBar.GetComponent<RectTransform>().Place(n.x, n.y, 245, 52);
                waitText.rectTransform.Place(n.x, n.y - 44, 260, 22);
                bottomPill.GetComponent<RectTransform>().Place(n.x, n.y, 260, 60);
                topPill.GetComponent<RectTransform>().Place(n.x, n.y + 137, 210, 42);
                turnRow.anchoredPosition = new Vector2(n.x + 24, n.y + 69);
                turnText.rectTransform.anchoredPosition = new Vector2(n.x - 123 + 150 - (n.x + 24), 26);
                stepText.rectTransform.anchoredPosition = new Vector2(n.x + 123 - 80 - (n.x + 24), 26);
                promptText.rectTransform.Place(n.x - 15, n.y + 213, 300, 92);
                columnShade.Place(n.x - 15, n.y + 90, 440, 420);
                helpBox.Place(n.x, n.y + 214, 300, 74);
                hintBox.Place(n.x, n.y, 260, 60);
                // the whole cluster keeps to the bottom right corner on any window
                Pin(Corner("BottomRight", new Vector2(1, 0)), columnShade, promptText, helpBox, turnRow, topPill, bottomPill,
                    hintBox, waitBar.transform, waitText, cancelButton, passButton, okButton);
            }
            if (!l.LogShown) BuildLogButton();
        }

        /// <summary>The log folded away: a small button by the menu opens the whole game's log.</summary>
        void BuildLogButton()
        {
            if (logButton != null) return;
            if (logPanel != null) logPanel.gameObject.SetActive(false);
            var b = MenuKit.Btn("Log", topRight, "Log", ToggleHistory, 16, new Color32(34, 38, 74, 230));
            b.GetComponent<RectTransform>().Place(L.LogButton.x, L.LogButton.y, 92, 32);
            logButton = b.gameObject;
        }

        void ToggleHistory()
        {
            if (historyPanel != null) { Object.Destroy(historyPanel); historyPanel = null; return; }
            var panel = MenuKit.RoundPanel("GameLog", topRight, new Color32(12, 14, 30, 240));
            panel.rectTransform.Place(700, 250, 460, 380);
            var title = UIKit.Title("Title", panel.transform, "Game log", 20, Theme.Brass);
            title.rectTransform.Place(0, 166, 420, 30);
            historyText = UIKit.Label("Lines", panel.transform, "", 15, Theme.Text, TextAnchor.LowerLeft);
            historyText.supportRichText = true;
            historyText.verticalOverflow = VerticalWrapMode.Truncate;
            historyText.rectTransform.Place(0, -14, 420, 320);
            historyPanel = panel.gameObject;
            topRight.SetAsLastSibling();       // the open log lies over the rest of the screen
            ShowHistory();
        }

        void ShowHistory()
        {
            if (historyText == null) return;
            int from = Mathf.Max(0, history.Count - 15);
            historyText.text = string.Join("\n", history.Skip(from));
        }

        void SortCards()
        {
            foreach (var w in widgets.Values.Concat(stackCopies.Values).Where(w => w != null).OrderBy(w => w.TargetOrder))
                if (!w.Lunging) w.transform.SetAsLastSibling();
        }

        /// <summary>Keeps the last word on every card the engine shows.</summary>
        void Remember(JArray players, JArray stack)
        {
            foreach (var p in players.OfType<JObject>())
            {
                var zones = p["zones"] as JObject;
                if (zones == null) continue;
                foreach (var z in zones.Properties())
                    foreach (var c in (z.Value as JArray ?? new JArray()).OfType<JObject>())
                    {
                        int cid = c.Value<int>("id");
                        JObject before;
                        if (lastSeen.TryGetValue(cid, out before) && before.Value<string>("zone") != z.Name) zoneBefore[cid] = before.Value<string>("zone");
                        if (c.Value<bool?>("hidden") != true) lastSeen[cid] = c;
                    }
            }
            if (stack != null)
                foreach (var item in stack.OfType<JObject>())
                {
                    var src = item["sourceCard"] as JObject;
                    if (src != null && src.Value<bool?>("hidden") != true) lastSeen[src.Value<int>("id")] = src;
                }
        }

        /// <summary>A card dropped on the table pays for itself: when the engine asks for its mana and can pay
        /// it automatically, press Auto.</summary>
        void AutoPay(string okLabel, bool okOn, bool priority)
        {
            if (autoPayId < 0) return;
            if (Time.time > autoPayUntil) { autoPayId = -1; return; }
            if (okOn && okLabel == "Auto")
            {
                autoPayId = -1;
                engine.Send(new { type = "action", action = "ok" });
                return;
            }
            // back to an ordinary priority prompt: the play is done (a land, a free spell) or was called off
            if (priority && Time.time - playingSince > 0.6f) autoPayId = -1;
        }

        Mode ModeOf(JObject game, JArray players, JObject prompt, string phase, bool yourTurn, bool okOn, bool priority,
                    string message, string cancelLabel, int? promptCard)
        {
            // Forge's attack prompt: OK confirms, the second button is "Alpha Strike" (nobody attacks yet) or
            // "Call Back" (take every attacker back)
            if (yourTurn && phase == "COMBAT_DECLARE_ATTACKERS" && okOn && (cancelLabel == "Alpha Strike" || cancelLabel == "Call Back"))
                return Mode.Attack;
            if (!yourTurn && phase == "COMBAT_DECLARE_BLOCKERS" && okOn && message.StartsWith("Select")
                && message.IndexOf("block", StringComparison.OrdinalIgnoreCase) >= 0)
                return Mode.Block;
            // choosing targets: "<card> - Select target creature", with things on the table to pick
            if (!priority && promptCard != null && message.Contains(" - ") && !message.StartsWith("Pay"))
            {
                bool any = players.OfType<JObject>().Any(p => p.Value<bool?>("selectable") == true ||
                               (p["zones"] as JObject ?? new JObject()).Properties().Any(z =>
                                   (z.Value as JArray ?? new JArray()).Any(c => c.Value<bool?>("selectable") == true)));
                var stack = game["stack"] as JArray;
                if (!any && stack != null) any = stack.Any(i => i.Value<bool?>("selectable") == true);
                if (any) return Mode.Target;
            }
            return Mode.None;
        }

        /// <summary>"Shock (12) - Select any target\nTargeted: ..." → "Select any target." (With Forge's detailed
        /// prompts the ability's text comes first and the "Select ..." line after it.)</summary>
        static string TargetLine(string message)
        {
            string line = null;
            foreach (var raw in (message ?? "").Split('\n'))
            {
                string l = raw;
                int d = l.IndexOf(" - ", StringComparison.Ordinal);
                if (d >= 0) l = l.Substring(d + 3);
                l = l.Trim();
                if (line == null && l.Length > 0) line = l;
                if (l.StartsWith("Select", StringComparison.OrdinalIgnoreCase) || l.StartsWith("Choose", StringComparison.OrdinalIgnoreCase)) { line = l; break; }
            }
            line = (line ?? "").Trim();
            if (line.Length == 0) return "Choose a target.";
            line = char.ToUpperInvariant(line[0]) + line.Substring(1);
            return line.EndsWith(".") || line.EndsWith(")") ? line : line + ".";
        }

        /// <summary>What may be chosen, from the engine's prompt ("Select any target." gives "Any target.").</summary>
        static string Restriction(string message)
        {
            string line = TargetLine(message);
            foreach (var verb in new[] { "Select ", "Choose " })
                if (line.StartsWith(verb, StringComparison.OrdinalIgnoreCase)) line = line.Substring(verb.Length);
            return line.Length == 0 ? "" : char.ToUpperInvariant(line[0]) + line.Substring(1);
        }

        /// <summary>The click-to-choose hint names the legal target under the pointer (a card or a player), else says
        /// what kind of target is wanted.</summary>
        void UpdateHint()
        {
            if (hintBox == null || !hintBox.gameObject.activeSelf) return;
            string name = null;
            CardWidget hw;
            if (hoverCard >= 0 && widgets.TryGetValue(hoverCard, out hw) && hw != null && hw.Data != null && hw.Data.Value<bool?>("selectable") == true)
                name = hw.Data.Value<string>("name");
            else if (hoverPlayer >= 0 && state != null)
            {
                var p = ((JArray)state["game"]["players"]).OfType<JObject>().FirstOrDefault(x => x.Value<int>("id") == hoverPlayer);
                if (p != null && p.Value<bool?>("selectable") == true) name = p.Value<bool>("isYou") ? "You" : p.Value<string>("name");
            }
            hintName.text = name ?? "<color=#9AA0C8>a target</color>";
            hintName.supportRichText = true;
        }

        Mode modeBefore;

        /// <summary>The choice is made: the pop-up goes, and opens again only when the pointer moves on a piece.</summary>
        void StaleInspection()
        {
            var was = inspected;
            if (was == null) return;
            DropInspection();
            if (was.IsHovered) WaitToInspect(was);
        }

        void SendOk() { StaleInspection(); engine.Send(new { type = "action", action = "ok" }); }
        void SendCancel() { engine.Send(new { type = "action", action = "cancel" }); }

        static List<JObject> Field(JObject player)
        {
            return player == null ? new List<JObject>() : player["zones"]["Battlefield"].OfType<JObject>().ToList();
        }

        /// <summary>The two buttons of the mode: the lesser choice on top, the main one below it.</summary>
        void ModeButtons(JObject game, JObject you, bool okOn, bool cancelOn)
        {
            bool on = mode != Mode.None;
            bottomPill.gameObject.SetActive(on);
            string sub = "";
            string top = null, bottom = null;
            Color topColor = PillEnd, bottomColor = PillNext;
            topAction = bottomAction = null;
            switch (mode)
            {
                case Mode.Attack:
                {
                    int n = Field(you).Count(c => c.Value<bool?>("attacking") == true);
                    if (n == 0)
                    {
                        top = "No Attacks"; topColor = PillEnd; topAction = SendOk;
                        bottom = "All Attack"; bottomColor = PillNext; bottomAction = SendCancel;   // Alpha Strike
                    }
                    else
                    {
                        top = "Cancel Attacks"; topColor = PillQuiet; topAction = SendCancel;       // Call Back
                        bottom = n + (n == 1 ? " Attacker" : " Attackers"); bottomColor = PillAttack; bottomAction = SendOk;
                        sub = "To Blockers";
                    }
                    break;
                }
                case Mode.Block:
                {
                    int n = Field(you).Count(c => c.Value<bool?>("blocking") == true);
                    if (n == 0)
                    {
                        bottom = "No Blocks"; bottomColor = PillEnd; bottomAction = SendOk;
                    }
                    else
                    {
                        top = "Cancel Blocks"; topColor = PillQuiet; topAction = CancelBlocks;
                        bottom = n + (n == 1 ? " Blocker" : " Blockers"); bottomColor = PillAttack; bottomAction = SendOk;
                        sub = "To Damage";
                    }
                    break;
                }
                case Mode.Target:
                {
                    int n = ChosenCount(game);
                    if (cancelOn) { top = "Cancel"; topColor = PillEnd; topAction = SendCancel; }
                    // one required target that a single click finishes (the engine's own limits, 1 to 1): no Submit,
                    // the hint says what a click chooses (9.8). Optional, several or divided targets keep Submit.
                    if (oneClickTarget) break;
                    bottom = "Submit " + n; bottomColor = okOn ? PillNext : PillOff;
                    if (okOn) bottomAction = SendOk;
                    break;
                }
            }
            if (mode == Mode.Target && oneClickTarget) bottomPill.gameObject.SetActive(false);
            hintBox.gameObject.SetActive(mode == Mode.Target && oneClickTarget && !watching);
            UpdateHint();
            topPill.gameObject.SetActive(top != null);
            if (top != null) { MenuKit.SetPill(topPill, top, topColor); MenuKit.SetPillGlow(topPill, true); }
            if (bottom != null)
            {
                MenuKit.SetPill(bottomPill, bottom, bottomColor);
                bottomPill.interactable = bottomAction != null;
                MenuKit.SetPillGlow(bottomPill, bottomAction != null);
            }
            modeSubtitle.text = sub;
            modeSubtitle.gameObject.SetActive(on && sub.Length > 0);
        }

        // ------------------------------------------------------------------ the opening hand (9.3)

        /// <summary>Shows the opening hand while the game is being set up (no turn has started): Keep or Mulligan with
        /// the engine's count of cards a keep sends to the bottom, then the choice of those cards, then waiting for
        /// the others. Hidden once the first turn begins, and for the coin toss (the portraits are clicked for that).</summary>
        void UpdateOpening(JObject game, JObject prompt, JObject you, bool okOn, bool cancelOn, string okLabel, string cancelLabel,
                           string message, bool pickFirst)
        {
            bool started = game.Value<string>("phase") != null;
            bool decide = okOn && okLabel.StartsWith("Keep", StringComparison.OrdinalIgnoreCase);
            var left = Regex.Match(message, @"Return (\d+) card\(s\) to the bottom of your library");
            bool bottom = !decide && left.Success;
            if (decide || bottom) openingStarted = true;
            if (watching || you == null || started || pickFirst || !openingStarted)
            {
                // the first turn has begun: the kept cards go into your hand, the rest to your library (9.11)
                var kept = you != null && started && !watching
                    ? new HashSet<int>((you["zones"]["Hand"] as JArray ?? new JArray()).OfType<JObject>().Select(c => c.Value<int>("id")))
                    : null;
                opening.Hide(kept);
                return;
            }
            // the hand as the engine has it now, in the order you keep it (new cards at the right)
            var hand = (you["zones"]["Hand"] as JArray ?? new JArray()).OfType<JObject>()
                       .OrderBy(c => { int i = handOrder.IndexOf(c.Value<int>("id")); return i < 0 ? int.MaxValue : i; }).ToList();
            var chosen = new HashSet<int>(hand.Where(c => c.Value<bool?>("chosen") == true).Select(c => c.Value<int>("id")));
            // who goes first, from the engine's own question ("you are going first" / "Forge AI is going first")
            string head = "You go first";
            var other = Regex.Match(message, @"(?m)^(.+?) is going first");
            if (other.Success) head = other.Groups[1].Value.Trim() + " goes first";
            else if (message.IndexOf("you are going first", StringComparison.OrdinalIgnoreCase) < 0 && !string.IsNullOrEmpty(openingHead)) head = openingHead;
            openingHead = head;
            int owed = prompt.Value<int?>("keepBottom") ?? 0;
            string key = (decide ? "D" : bottom ? "B" : "W") + "|" + okLabel + "|" + okOn + "|" + cancelOn + "|" +
                         string.Join(",", hand.Select(c => c.Value<int>("id"))) + "|" + chosen.Count;
            if (decide)
            {
                int keepN = Mathf.Max(0, hand.Count - owed);
                string sub = hand.Count + " cards" + (owed > 0 ? "   ·   Keep " + keepN + ", then choose " + owed + (owed == 1 ? " card" : " cards") + " for the bottom" : "");
                opening.Show(OpeningHand.Stage.Decide, key, head, sub, hand, null, keepN, true,
                             cancelOn && cancelLabel.StartsWith("Mulligan", StringComparison.OrdinalIgnoreCase), false, false, 0);
            }
            else if (bottom)
            {
                int required = int.Parse(left.Groups[1].Value) + chosen.Count;
                string sub = chosen.Count + " of " + required + " selected   ·   Bottom of library";
                opening.Show(OpeningHand.Stage.Bottom, key, head, sub, hand, chosen, 0, false, false, okOn,
                             cancelOn && cancelLabel == "Auto", required);
            }
            else
            {
                opening.Show(OpeningHand.Stage.Waiting, key, head, hand.Count + " cards   ·   Waiting for the other players", hand, null,
                             0, false, false, false, false, 0);
            }
            // the turn buttons stay out of sight under the opening hand
            foreach (var c in new Component[] { okButton, okSubtitle, passButton, cancelButton, waitText }) c.gameObject.SetActive(false);
            waitBar.SetActive(false);
        }
        string openingHead;

        // ------------------------------------------------------------------ whom each new attacker faces (9.6)

        /// <summary>While you choose attackers with several opponents: over each attacker's orange marker, the name of
        /// the player it attacks (from its own combat record) and a small arrow toward that player's seat. A new
        /// portrait choice changes the banner only; tags already placed stay. Crowded tags, or two players with one
        /// name, use the seat instead (Left, Across, Right), with the full name while the pointer is on the attacker.
        /// They take no pointer, and go when the choice is over.</summary>
        void UpdateDefenderTags(JObject game, JArray players)
        {
            defenderOf.Clear();
            var combat = game["combat"] as JArray;
            if (mode == Mode.Attack && multiplayer && !watching && combat != null)
                foreach (var a in combat.OfType<JObject>())
                {
                    int? att = IntOrNull(a["attackerId"]);
                    var d = a["defender"] as JObject;
                    CardWidget w;
                    if (att == null || d == null || d.Value<string>("kind") != "player") continue;
                    if (!widgets.TryGetValue(att.Value, out w) || w == null || w.Data == null || IntOrNull(w.Data["controllerId"]) != youId) continue;
                    defenderOf[att.Value] = d.Value<int>("id");
                }
            foreach (int id in defenderTags.Keys.Where(k => !defenderOf.ContainsKey(k)).ToList())
            {
                if (defenderTags[id] != null) Object.Destroy(defenderTags[id].gameObject);
                defenderTags.Remove(id);
            }
            foreach (var kv in defenderOf)
            {
                RectTransform tag;
                if (!defenderTags.TryGetValue(kv.Key, out tag) || tag == null)
                {
                    tag = UIKit.Rect("DefenderTag " + kv.Key, fxLayer);
                    tag.sizeDelta = new Vector2(120, 32);
                    var back = UIKit.Sliced("Back", tag, "pill", new Color32(20, 16, 14, 236));
                    back.rectTransform.Fill();
                    var edge = UIKit.Sliced("Edge", tag, "pill", new Color(Theme.Ember.r, Theme.Ember.g, Theme.Ember.b, 0.9f));
                    edge.fillCenter = false;
                    edge.rectTransform.Fill(-1);
                    var arrow = UIKit.Panel("Arrow", tag, new Color32(255, 194, 90, 255), TriangleSprite());
                    arrow.rectTransform.anchorMin = arrow.rectTransform.anchorMax = new Vector2(0f, 0.5f);
                    arrow.rectTransform.sizeDelta = new Vector2(16, 16);
                    arrow.rectTransform.anchoredPosition = new Vector2(18, 0);
                    var text = UIKit.Label("Name", tag, "", 18, Theme.Text, TextAnchor.MiddleLeft);
                    text.rectTransform.Fill();
                    text.rectTransform.offsetMin = new Vector2(32, 0);
                    text.horizontalOverflow = HorizontalWrapMode.Overflow;
                    foreach (var g in tag.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
                    defenderTags[kv.Key] = tag;
                }
            }
            PlaceDefenderTags();
        }

        /// <summary>A player's name, with their seat when another player at the table has the same name ("Vesna,
        /// Left"), so two of one name are never confused (9.11).</summary>
        string NameWithSeat(JObject player, bool rich)
        {
            string name = player.Value<string>("name") ?? "?";
            int id = player.Value<int?>("id") ?? -1;
            var all = state != null ? state["game"]["players"] as JArray : null;
            bool shared = all != null && all.OfType<JObject>().Count(p => p.Value<string>("name") == name) > 1;
            if (!shared || id < 0) return name;
            return name + (rich ? "</color><color=#C9CBE0>  (" + SeatWord(id) + ")" : " (" + SeatWord(id) + ")");
        }

        /// <summary>The seat word for an opponent: Left, Across or Right, from where their portrait is.</summary>
        string SeatWord(int playerId)
        {
            PlayerAvatar av;
            if (!avatars.TryGetValue(playerId, out av)) return "?";
            var c = av.Center();
            return Mathf.Abs(c.x) > Mathf.Abs(c.y) * 1.2f ? (c.x < 0 ? "Left" : "Right") : "Across";
        }

        // the banner keeps clear of the names over the attackers (9.13): it rises as far as the highest of them needs, and
        // stays there until the choice is over
        float bannerLift;
        const float BannerLine = 16f, BannerGap = 6f, TagStep = 36f;

        void LiftBanner(float lift)
        {
            if (Mathf.Approximately(lift, bannerLift) && lift > 0f) return;
            bannerLift = lift;
            banner.anchoredPosition = L.Banner + new Vector2(0, lift);
        }

        /// <summary>Whether the tag at place <paramref name="i"/> would be clear of every tag before it at this height.</summary>
        static bool TagFits(List<KeyValuePair<RectTransform, Vector2>> order, int i, float y)
        {
            var b = order[i].Key;
            for (int j = 0; j < i; j++)
            {
                var a = order[j].Key;
                if (Mathf.Abs(b.anchoredPosition.x - a.anchoredPosition.x) < (a.sizeDelta.x + b.sizeDelta.x) / 2f + 6f && Mathf.Abs(y - a.anchoredPosition.y) < TagStep - 0.5f) return false;
            }
            return true;
        }

        /// <summary>How wide a tag is with these words on it.</summary>
        static float TagWidth(Text text, string words)
        {
            return text.cachedTextGeneratorForLayout.GetPreferredWidth(words, text.GetGenerationSettings(Vector2.zero)) / text.pixelsPerUnit + 46f;
        }

        void PlaceDefenderTags()
        {
            if (defenderTags.Count == 0) { LiftBanner(0f); return; }
            var names = new Dictionary<int, string>();
            if (state != null)
                foreach (var p in ((JArray)state["game"]["players"]).OfType<JObject>()) names[p.Value<int>("id")] = p.Value<string>("name");
            var placed = new List<KeyValuePair<RectTransform, Vector2>>();
            foreach (var kv in defenderTags)
            {
                CardWidget w;
                int def;
                if (kv.Value == null || !defenderOf.TryGetValue(kv.Key, out def) || !widgets.TryGetValue(kv.Key, out w) || w == null)
                {
                    if (kv.Value != null) kv.Value.gameObject.SetActive(false);
                    continue;
                }
                // over the attacker's facing edge, above its orange marker
                var edge = WidgetEdge(() => w, new Vector2(0.5f, 1f))();
                if (edge == null) { kv.Value.gameObject.SetActive(false); continue; }
                var at = (Vector2)fxLayer.InverseTransformPoint(arrows.rectTransform.TransformPoint(edge.Value)) + new Vector2(0, 58);
                placed.Add(new KeyValuePair<RectTransform, Vector2>(kv.Value, at));
            }
            // a name two opponents share: the seat word (Left, Across, Right) for every tag, the full name on focus.
            // Tags that would touch take turns, one a step higher; a cluster too tight for that uses the seat words too.
            bool sameNames = names.Values.GroupBy(n => n).Any(g => g.Count() > 1);
            var order = placed.OrderBy(p => p.Value.x).ToList();
            bool tooTight = false;
            for (int i = 2; i < order.Count; i++)
                if (order[i].Value.x - order[i - 2].Value.x < 190f) tooTight = true;
            float top = float.MinValue;                          // the highest any tag can come, looked at or not
            var wide = new List<float>();                        // each tag's width with the pointer on its attacker
            foreach (var pair in order)
            {
                var tagRt = pair.Key;
                int attacker = defenderTags.First(kv => kv.Value == tagRt).Key;
                int def;
                if (!defenderOf.TryGetValue(attacker, out def)) { wide.Add(0f); continue; }
                tagRt.gameObject.SetActive(true);
                bool focus = hoverCard == attacker;
                string name;
                names.TryGetValue(def, out name);
                // on focus the name, and its seat with it when another opponent shares the name (9.11)
                string full = sameNames ? (name ?? "?") + "  ·  " + SeatWord(def) : name ?? "?";
                string shown = (sameNames || tooTight) && !focus ? SeatWord(def) : full;
                var text = tagRt.GetComponentInChildren<Text>();
                if (text.text != shown) text.text = shown;
                tagRt.sizeDelta = new Vector2(text.preferredWidth + 46f, 32f);
                tagRt.anchoredPosition = pair.Value;
                wide.Add(TagWidth(text, full));
                top = Mathf.Max(top, pair.Value.y + 16f);
            }
            // side by side tags that overlap: every second one steps up, clear of its neighbours (while creatures are still
            // moving, by whatever little it takes, 9.14)
            for (int i = 1; i < order.Count; i++)
            {
                var a = order[i - 1].Key;
                var b = order[i].Key;
                float need = (a.sizeDelta.x + b.sizeDelta.x) / 2f + 6f;
                float own = b.anchoredPosition.y, best = own;
                if (!TagFits(order, i, own))
                {
                    best = float.MaxValue;
                    for (int j = 0; j < i; j++)
                        foreach (float y in new[] { order[j].Key.anchoredPosition.y + TagStep, order[j].Key.anchoredPosition.y - TagStep })
                            if (y > own - 8f && Mathf.Abs(y - own) < Mathf.Abs(best - own) && TagFits(order, i, y)) best = y;
                    if (best == float.MaxValue) best = own + TagStep;
                    b.anchoredPosition = new Vector2(b.anchoredPosition.x, best);
                }
                top = Mathf.Max(top, best + 16f);
                // room for the step is kept as soon as a look at either attacker could need it, so the banner never
                // moves because the pointer does
                float could = Mathf.Max(a.sizeDelta.x + wide[i], wide[i - 1] + b.sizeDelta.x) / 2f + 6f;
                if (Mathf.Abs(order[i].Value.x - order[i - 1].Value.x) < Mathf.Max(need, could))
                    top = Mathf.Max(top, order[i].Value.y + 16f + TagStep);
            }
            float needs = top + BannerGap + BannerLine - L.Banner.y;
            if (needs > bannerLift) LiftBanner(needs + 4f);      // (a little over: a creature looked at rises a few units)
            foreach (var pair in order)
            {
                var tagRt = pair.Key;
                int attacker = defenderTags.First(kv => kv.Value == tagRt).Key;
                int def;
                PlayerAvatar av;
                var arrow = tagRt.Find("Arrow");
                // the small arrow points from the tag toward the defender's portrait (by where it is on screen)
                if (arrow != null && defenderOf.TryGetValue(attacker, out def) && avatars.TryGetValue(def, out av))
                {
                    Vector2 dir = av.Center() - tagRt.anchoredPosition;
                    arrow.localEulerAngles = new Vector3(0, 0, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f);
                }
                tagRt.SetAsLastSibling();
            }
            KeepPreviewClear();
        }

        /// <summary>The pop-up opened first and a name has come up, or moved, under it since (the creature looked at has just
        /// been declared): it opens again where it hides nothing (9.14).</summary>
        void KeepPreviewClear()
        {
            if (inspected == null || !previewPanel.gameObject.activeSelf) return;
            foreach (var tag in defenderTags.Values)
            {
                if (tag == null || !tag.gameObject.activeInHierarchy) continue;
                var name = new List<Rect> { OverlayRect(tag) };
                if (Hides(previewPanel.anchoredPosition, previewPanel.sizeDelta, name) <= 0f
                    && (!tipBox.gameObject.activeSelf || Hides(tipBox.anchoredPosition, tipBox.sizeDelta, name) <= 0f)) continue;
                var beside = (RectTransform)inspected.transform;
                var clear = KeepClear(beside);
                previewPanel.anchoredPosition = ClearOf(PreviewPlace(beside), beside, clear);
                ShowTips(inspected.Data, clear);
                return;
            }
        }

        static Sprite triangle;

        /// <summary>A small solid triangle pointing up (the seat arrow on a defender tag), drawn in code.</summary>
        static Sprite TriangleSprite()
        {
            if (triangle != null) return triangle;
            const int S = 32;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float fy = (y + 0.5f) / S, fx = Mathf.Abs((x + 0.5f) / S - 0.5f) * 2f;
                    float inside = Mathf.Clamp01((1f - fy - fx * 0.92f) * 14f) * Mathf.Clamp01(fy * 14f);
                    px[y * S + x] = new Color(1, 1, 1, inside);
                }
            tex.SetPixels(px);
            tex.Apply();
            triangle = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100);
            return triangle;
        }

        /// <summary>Every frame: the defender tags follow their attackers as they glide.</summary>
        void EveryFrame()
        {
            if (defenderTags.Count > 0) PlaceDefenderTags();
            VeilHand();
            Arrivals();
            WatchInspection();
        }

        /// <summary>The opening hand shows your hand itself: the table's copies stay out of sight until it lets go of them.</summary>
        void VeilHand()
        {
            if (!opening.Shown && !veiling) return;
            veiling = opening.Shown;
            foreach (var kv in widgets) if (kv.Value != null) kv.Value.Veiled = OpeningCovers(kv.Value, kv.Key);
        }
        bool veiling;

        /// <summary>The opening hand stands for this card now (9.11): while it is up, every card of your hand; as it
        /// goes, the cards still travelling from it.</summary>
        bool OpeningCovers(CardWidget w, int id)
        {
            if (!opening.Shown) return false;
            if (opening.Exiting) return opening.Holds(id);
            return opening.Holds(id) || (w.Data != null && w.Data.Value<string>("zone") == "Hand" && IntOrNull(w.Data["controllerId"]) == youId);
        }

        /// <summary>How many targets are picked so far (cards, players and spells).</summary>
        static int ChosenCount(JObject game)
        {
            int n = 0;
            foreach (var p in ((JArray)game["players"]).OfType<JObject>())
            {
                if (p.Value<bool?>("chosen") == true) n++;
                foreach (var z in ((JObject)p["zones"]).Properties())
                    n += (z.Value as JArray ?? new JArray()).Count(c => c.Value<bool?>("chosen") == true);
            }
            var stack = game["stack"] as JArray;
            if (stack != null) n += stack.Count(i => i.Value<bool?>("chosen") == true);
            return n;
        }

        /// <summary>While attackers or blockers are chosen, your creatures that can't take part are drawn dark.</summary>
        void MarkWhoCanAct(JObject you)
        {
            var dim = new HashSet<int>();
            var asleep = new HashSet<int>();
            if (mode == Mode.Attack || mode == Mode.Block)
                foreach (var c in Field(you))
                {
                    if (c.Value<bool?>("isCreature") != true) continue;
                    bool acting = c.Value<bool?>("actionable") == true || c.Value<bool?>(mode == Mode.Attack ? "attacking" : "blocking") == true;
                    if (!acting) dim.Add(c.Value<int>("id"));
                    // why it can't attack: it came in this turn
                    if (!acting && mode == Mode.Attack && c.Value<bool?>("summoningSick") == true) asleep.Add(c.Value<int>("id"));
                }
            foreach (var kv in widgets)
            {
                kv.Value.Dimmed = dim.Contains(kv.Key);
                kv.Value.Sleeping = asleep.Contains(kv.Key);
            }
        }

        /// <summary>A red ring burns round a player who is being attacked (or is about to be).</summary>
        void Threats(JObject game, JArray players)
        {
            var under = new HashSet<int>();
            var combat = game["combat"] as JArray;
            // the game may leave combat while its blows still play out on the table: their links stay until they meet
            if (combat != null && combat.Count > 0) heldCombat = combat;
            else if (heldCombat != null && BlowsPending()) combat = heldCombat;
            else heldCombat = null;
            if (combat != null)
                foreach (var a in combat.OfType<JObject>())
                {
                    var d = a["defender"] as JObject;
                    if (d != null && d.Value<string>("kind") == "player") under.Add(d.Value<int>("id"));
                }
            if (mode == Mode.Attack)
                foreach (var p in players.OfType<JObject>())
                    // with several opponents, only the one the attack goes at (the others are a click away)
                    if (!p.Value<bool>("isYou") && (!multiplayer || p.Value<bool?>("chosen") == true)) under.Add(p.Value<int>("id"));
            foreach (var kv in avatars) kv.Value.SetThreat(under.Contains(kv.Key));
        }

        /// <summary>When the opponent blocks one of your attackers: a bubble says so, and the attacker flares.</summary>
        void SayWhenBlocked(JObject game, bool yourTurn)
        {
            var now = new HashSet<int>();
            var combat = game["combat"] as JArray;
            // the game may leave combat while its blows still play out on the table: their links stay until they meet
            if (combat != null && combat.Count > 0) heldCombat = combat;
            else if (heldCombat != null && BlowsPending()) combat = heldCombat;
            else heldCombat = null;
            if (combat != null)
                foreach (var a in combat.OfType<JObject>())
                {
                    int? att = IntOrNull(a["attackerId"]);
                    var blockers = a["blockerIds"] as JArray;
                    CardWidget w;
                    if (att != null && blockers != null && blockers.Count > 0 && widgets.TryGetValue(att.Value, out w) && w.Data != null
                        && IntOrNull(w.Data["controllerId"]) == youId)
                        now.Add(att.Value);
                }
            var fresh = now.Where(id => !blockedSeen.Contains(id)).ToList();
            blockedSeen = now;
            if (!yourTurn || fresh.Count == 0) return;
            foreach (int id in fresh) widgets[id].Burst(Theme.Ember);
            BattleFx.Callout(fxLayer, new Vector2(ColumnCentre - 30, 150), "You've been blocked!");
        }

        /// <summary>The spell you are choosing targets for, shown large on the right (null hides it).</summary>
        void ShowCast(int? cardId)
        {
            // the spell's own card, waiting where it was dropped, hides while the casting panel shows it: one copy
            CardWidget dropped = null;
            if (cardId != null && cardId.Value == playingId) widgets.TryGetValue(playingId, out dropped);
            if (castHidden != null && castHidden != dropped) castHidden.Hidden = false;
            castHidden = dropped;
            if (dropped != null) dropped.Hidden = true;
            JObject card = null;
            CardWidget w;
            if (cardId != null && !lastSeen.TryGetValue(cardId.Value, out card) && widgets.TryGetValue(cardId.Value, out w)) card = w.Data;
            if (card == null || card.Value<bool?>("hidden") == true)
            {
                castOf = null;
                castPanel.gameObject.SetActive(false);
                return;
            }
            bool fresh = !castPanel.gameObject.activeSelf;
            castPanel.gameObject.SetActive(true);
            if (fresh) MenuKit.FadeIn(castPanel, 0.18f, -10f);
            if (castOf != null && castOf.Value<int>("id") == card.Value<int>("id")) return;
            castOf = card;
            string name = card.Value<string>("name");
            castText.text = "<b><size=22>" + name + "</size></b>   " + CardWidget.FormatCost(card.Value<string>("manaCost")) +
                            "\n<color=#DEB868>" + card.Value<string>("typeLine") + "</color>\n\n" + card.Value<string>("oracleText");
            castTextBox.gameObject.SetActive(true);
            castCard.gameObject.SetActive(false);
            if (CardImages.Instance == null) return;
            var want = card;
            CardImages.Instance.Request(name, CardImages.SetOf(card, "setCode"), tex =>
            {
                if (castPanel == null || castOf != want) return;
                castArt.texture = tex;
                castCard.gameObject.SetActive(true);
                castTextBox.gameObject.SetActive(false);
            }, "normal", true, card.Value<bool?>("token") == true);
        }

        /// <summary>The glows the board itself adds: a card carried over the table (teal = it can be played,
        /// red = it can't), the blocker whose line is out (white).</summary>
        void RefreshHighlights()
        {
            foreach (var kv in widgets)
            {
                Color? h = null;
                if (kv.Value == handDrag && dragOverBoard)
                    h = kv.Value.Data != null && kv.Value.Data.Value<bool?>("actionable") == true ? Theme.Aether : Theme.Danger;
                else if (kv.Key == blockFrom) h = Color.white;
                kv.Value.SetHighlight(h);
            }
        }

        void RefreshArrows()
        {
            if (state != null) BuildArrows((JObject)state["game"]);
        }

        static string CleanPrompt(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            // Forge's priority prompt repeats the turn and step that the tracker and the buttons already show
            if (s.StartsWith("Priority:")) return "";
            s = s.Replace("\r", "").Trim();
            string cost = PayCost(s);
            if (cost != null) s = Regex.Replace(s, @"Pay Mana Cost:\s*(\{[^}]+\})+", "Pay  " + cost);
            // Forge puts what it asks for last, under the spell's description: put it first, so a long
            // description can never push it out of the box
            var parts = s.Split(new[] { "\n\n" }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) return s;
            return "<b>" + parts[parts.Length - 1].Trim() + "</b>\n<size=14><color=#B9BDD9>" +
                   string.Join("  ", parts.Take(parts.Length - 1).Select(p => p.Trim())) + "</color></size>";
        }

        /// <summary>The mana still to pay, when the game is asking for it ("1 U U"), else null.</summary>
        static string PayCost(string message)
        {
            if (string.IsNullOrEmpty(message)) return null;
            var m = Regex.Match(message, @"Pay Mana Cost:\s*((\{[^}]+\})+)");
            return m.Success ? CardWidget.FormatCost(m.Groups[1].Value) : null;
        }

        void LayoutPlayer(JObject p, bool isYou, HashSet<int> seen)
        {
            int id = p.Value<int>("id");
            PlayerHud hud;
            if (!huds.TryGetValue(id, out hud))
            {
                hud = new PlayerHud(pilesLayer, shadowsLayer, p, isYou, isYou ? L.YouPiles : L.SeatPoint(L.OppPiles), L.PileScale ?? L.PermScale, L.Zoom,
                                    isYou || L.OppName == null ? (Vector2?)null : L.SeatPoint(L.OppName.Value), ShowZone, PreviewAt,
                                    isYou ? 0f : L.SeatAngle);
                hud.OnItsWay = OnItsWay;
                huds[id] = hud;
            }
            PlayerAvatar avatar;
            if (!avatars.TryGetValue(id, out avatar))
            {
                var at = isYou ? (L.AvatarYouTable != null ? TableView.ToScreen(L.AvatarYouTable.Value) : L.AvatarYou)
                               : (L.AvatarOppTable != null ? TableView.ToScreen(L.SeatPoint(L.AvatarOppTable.Value)) : L.AvatarOpp);
                avatar = new PlayerAvatar(layer, fxLayer, p, isYou, at, engine, OnAvatarHovered);
                avatar.Root.localScale = Vector3.one * L.AvatarScale;
                if (!isYou) avatar.UseForgeAvatar(AiSetup.GameAvatarOf(p.Value<string>("name")));   // the portrait picked for this AI
                else if (watching) avatar.UseForgeAvatar(Watch.SeatAvatar);  // AI vs AI: the bottom AI's own portrait
                avatar.SetBorder(isYou && !watching ? Profile.EquippedBorder
                    : RankedBots.BorderOf(p.Value<string>("name")) ?? AiSetup.Border);   // each player's own border (a ranked bot's is its own)
                avatars[id] = avatar;
            }
            // more than one opponent: while you choose attackers, every opponent still in can be picked to attack
            avatar.ForcePick = multiplayer && mode == Mode.Attack && !isYou;
            avatar.Apply(p);
            // "out of the game" by the name comes up with OUT on the portrait: once the blows still landing have
            // landed and the life on the plate has settled (9.11), not when the engine first says so
            var hudNow = hud;
            if (isYou) hud.LibraryLag = opening.Returning;
            avatar.OutCameUp = () => { hudNow.SetOut(true); hudNow.Reapply(); };
            hud.SetOut(p.Value<bool?>("hasLost") == true && avatar.OutShown);
            hud.Apply(p);
            avatar.SetTurn(multiplayer && state != null && IntOrNull(state["game"]["activePlayerId"]) == id);

            var zones = (JObject)p["zones"];
            var field = zones["Battlefield"].Cast<JObject>().ToList();
            if (piecesShown) LayoutPieces(field, isYou, seen);
            else
            {
                var lands = field.Where(c => c.Value<bool?>("isLand") == true).ToList();
                var others = field.Where(c => c.Value<bool?>("isLand") != true).ToList();
                var ls = isYou ? L.YouLands : L.OppLands;
                Row(lands, ls.CardY ?? ls.Y, LandSize * L.Scale, ls, 10, seen);
                var cs = isYou ? L.YouCreatures : L.OppCreatures;
                Row(others, cs.CardY ?? cs.Y, FieldSize * L.Scale, cs, 20, seen, isYou ? -1 : 1);
            }
            var hand = zones["Hand"].Cast<JObject>().ToList();
            // your hand is held low along the near edge of the table, in a slight fan
            if (isYou) LayoutHand(hand, seen);
            else LayoutTheirHand(hand, seen);
            var command = zones["Command"].Cast<JObject>().ToList();
            var cmd = isYou ? L.YouCommand : L.OppCommand;
            Row(command, cmd.y, new Vector2(92, 129) * L.PermScale, new Spot(cmd.y, cmd.x - L.CommandWidth / 2, cmd.x + L.CommandWidth / 2), 30, seen);
        }

        /// <summary>The opponent's hand: card backs fanned out behind their portrait at the far edge, held
        /// upside down as they would hold them, the tops running off the table.</summary>
        void LayoutTheirHand(List<JObject> hand, HashSet<int> seen)
        {
            int n = hand.Count;
            if (n == 0) return;
            var size = L.TheirCard;
            float step = n == 1 ? 0 : Mathf.Min(L.TheirStep, L.TheirSpread / (n - 1));
            for (int i = 0; i < n; i++)
            {
                var c = hand[i];
                bool fresh = !widgets.ContainsKey(c.Value<int>("id"));
                var w = Widget(c, seen);
                if (fresh) ComeFrom(w, c, IntOrNull(c["ownerId"]) ?? IntOrNull(c["controllerId"]) ?? -1, size);
                w.Facing = -1f;
                w.Apply(c);
                float off = i - (n - 1) / 2f;
                // a fan held from above: the outer cards turn out and ride a little higher
                w.TargetPos = new Vector2(L.TheirHand.x + off * step, L.TheirHand.y + off * off * 1.4f);
                w.TargetSize = size;
                w.TargetRotation = 180f + off * 2.2f;
                w.TargetOrder = 40 * 1000 + i;
                w.TargetLift = 0;
                w.HoverLift = 0;
                w.RaiseOnHover = false;
            }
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
                w.DragBegan = OnDragBegan;
                w.Dragged = OnDragged;
                w.DragEnded = OnDragEnded;
                widgets[id] = w;
            }
            return w;
        }

        /// <summary>A row of whole cards (hands, command zones, and the battlefield when board pieces are switched off).</summary>
        void Row(List<JObject> cards, float y, Vector2 size, Spot spot, int order,
                 HashSet<int> seen, float attackDir = 0, float lift = 0)
        {
            int n = cards.Count;
            if (n == 0) return;
            float step = n == 1 ? 0 : Mathf.Min(size.x + 12 * L.Scale, (spot.Width - size.x) / (n - 1));
            float start = spot.Start(step * (n - 1) + size.x) + size.x / 2f;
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
                    yy += -attackDir * 40 * L.Scale;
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

        // ------------------------------------------------------------------ your hand

        /// <summary>Your hand in the order you keep it: cards already held keep their places, new ones join at
        /// the right.</summary>
        void LayoutHand(List<JObject> hand, HashSet<int> seen)
        {
            var ids = new HashSet<int>(hand.Select(c => c.Value<int>("id")));
            handOrder.RemoveAll(id => !ids.Contains(id));
            foreach (var c in hand)
            {
                int id = c.Value<int>("id");
                if (!handOrder.Contains(id)) handOrder.Add(id);
            }
            handCards = hand.OrderBy(c => handOrder.IndexOf(c.Value<int>("id"))).ToList();
            PlaceHand(seen);
        }

        /// <summary>Lays out the hand: low along the bottom edge (the upper half of each card shows), fanned a
        /// little. A card being carried keeps its gap while it is over the hand and gives it up over the table.
        /// With <paramref name="seen"/> null only the places change (the hand is being rearranged by a drag).</summary>
        void PlaceHand(HashSet<int> seen)
        {
            var size = L.HandSize * 0.94f;
            var cards = handCards.Where(c => !(handDrag != null && dragOverBoard && c.Value<int>("id") == handDrag.Id)).ToList();
            int n = cards.Count;
            float step = n <= 1 ? 0 : Mathf.Min(size.x + 10, (L.HandWidth - size.x) / (n - 1));
            float start = L.HandX - step * (n - 1) / 2f;
            foreach (var c in handCards)
            {
                int id = c.Value<int>("id");
                CardWidget w;
                if (seen != null)
                {
                    bool fresh = !widgets.ContainsKey(id);
                    w = Widget(c, seen);
                    if (fresh) ComeFrom(w, c, youId, size);
                    w.Facing = 1f;
                    w.Apply(c);
                }
                else if (!widgets.TryGetValue(id, out w)) continue;
                if (w == handDrag || id == playingId) continue;      // under the pointer, or dropped to be played
                int i = cards.IndexOf(c);
                if (i < 0) continue;
                float off = i - (n - 1) / 2f;
                w.TargetPos = new Vector2(start + step * i, L.HandY - off * off * 1.6f);
                w.TargetSize = size;
                w.TargetRotation = Mathf.Clamp(-off * 1.8f, -10f, 10f);
                w.TargetOrder = 40 * 1000 + i;
                w.TargetLift = HandLift;
                w.HoverLift = 0.15f;
                w.RaiseOnHover = true;
            }
        }

        /// <summary>A card new to a hand comes from where it was: a drawn card from its owner's library, one returned
        /// from a graveyard or exile from that pile (the motion review: draw toward the hand, from the right place).</summary>
        void ComeFrom(CardWidget w, JObject c, int ownerId, Vector2 size)
        {
            PlayerHud hud;
            if (ownerId < 0 || !huds.TryGetValue(ownerId, out hud)) return;
            string zone;
            zoneBefore.TryGetValue(c.Value<int>("id"), out zone);
            var from = zone == "Graveyard" ? hud.GraveAt : zone == "Exile" ? hud.ExileAt : hud.LibraryAt;
            w.StartAt(from, size * 0.6f);
        }

        /// <summary>Where a card that has left the table went, by the latest state: toward its owner's graveyard or
        /// exile pile, else (a library, an opponent's hidden hand) toward the library; a token just dissipates.</summary>
        void LeaveFor(int id, CardWidget w, JArray players, out Vector2? toward, out bool token)
        {
            toward = null;
            token = w.Data != null && w.Data.Value<bool?>("token") == true;
            if (token) return;
            int owner = w.Data != null ? IntOrNull(w.Data["ownerId"]) ?? -1 : -1;
            string zone = null;
            foreach (var p in players.OfType<JObject>())
            {
                var zones = p["zones"] as JObject;
                if (zones == null) continue;
                foreach (var z in zones.Properties())
                    if ((z.Value as JArray ?? new JArray()).Any(c => c.Value<int?>("id") == id))
                    {
                        zone = z.Name;
                        owner = p.Value<int>("id");
                    }
            }
            PlayerHud hud;
            if (owner < 0 || !huds.TryGetValue(owner, out hud)) return;
            toward = zone == "Graveyard" ? hud.GraveAt : zone == "Exile" ? hud.ExileAt : hud.LibraryAt;
            // an opponent's seat is turned: their piles are given in the table's own frame already (PlayerHud)
        }

        bool IsYourHandCard(CardWidget w)
        {
            return w != null && w.Data != null && w.Data.Value<string>("zone") == "Hand" && IntOrNull(w.Data["controllerId"]) == youId
                   && handCards.Any(c => c.Value<int>("id") == w.Id);
        }

        /// <summary>Holds a hand card up large above the hand (the card itself hides meanwhile).</summary>
        void ShowZoom(CardWidget w)
        {
            if (zoomed != null && zoomed != w) zoomed.Hidden = false;
            zoomed = w;
            w.Hidden = true;
            ShowPreview(w.Data, null, (RectTransform)w.transform);
        }

        void HideZoom()
        {
            if (zoomed == null) return;
            if (zoomed != null) zoomed.Hidden = false;
            zoomed = null;
            HidePreview();
        }

        void HidePreview()
        {
            previewOf = null;
            inspected = null;
            if (previewPanel != null) previewPanel.gameObject.SetActive(false);
            if (tipBox != null) tipBox.gameObject.SetActive(false);
        }

        /// <summary>A point on the screen as a place on the table (the cards' own units).</summary>
        /// <summary>Where a point of the table's world lands in the opening hand's view (its units), if on screen.</summary>
        Vector2? OverlayPoint(Vector3 world)
        {
            var cam = TableView.CardCamera;
            if (cam == null) return null;
            Vector3 screen = cam.WorldToScreenPoint(world);
            Vector2 local;
            if (screen.z <= 0 || !RectTransformUtility.ScreenPointToLocalPointInRectangle(opening.Root, screen, null, out local)) return null;
            return local;
        }

        bool TablePoint(Vector2 screen, out Vector2 local)
        {
            local = Vector2.zero;
            var cam = TableView.CardCamera;
            return cam != null && RectTransformUtility.ScreenPointToLocalPointInRectangle(cardsLayer, screen, cam, out local);
        }

        // ------------------------------------------------------------------ dragging

        bool OnDragBegan(CardWidget w, PointerEventData e)
        {
            if (dialog != null || pause != null || state == null || w.Data == null || watching) return false;
            var d = w.Data;
            // blocking: the line from one of your creatures that can block (or already blocks)
            if (mode == Mode.Block && IntOrNull(d["controllerId"]) == youId && d.Value<string>("zone") == "Battlefield"
                && (d.Value<bool?>("actionable") == true || d.Value<bool?>("blocking") == true))
            {
                blockFrom = w.Id;
                blockDragging = true;
                RefreshHighlights();
                RefreshArrows();
                return true;
            }
            if (IsYourHandCard(w))
            {
                HideZoom();
                cues.Lift(d.Value<bool?>("isLand") == true);
                handDrag = w;
                dragOverBoard = false;
                w.PassThrough = true;
                w.Follow = true;
                w.TargetLift = 0.55f;
                w.TargetRotation = 0;
                w.transform.SetAsLastSibling();
                MoveHandCard(e.position);
                return true;
            }
            return false;
        }

        void OnDragged(CardWidget w, PointerEventData e)
        {
            if (w == handDrag) MoveHandCard(e.position);
        }

        /// <summary>The carried card follows the pointer. Over the hand it finds its new place there; over the
        /// table it glows teal if it can be played now (red if not).</summary>
        void MoveHandCard(Vector2 screen)
        {
            Vector2 at;
            if (handDrag == null || !TablePoint(screen, out at)) return;
            handDrag.TargetPos = at;
            bool over = at.y > L.HandTop;
            if (over != dragOverBoard)
            {
                dragOverBoard = over;
                // a land crossing out of the hand while it can be played: its swish, once a drag (9.4)
                if (over && handDrag.Data != null)
                    cues.Crossed(handDrag.Data.Value<bool?>("isLand") == true, handDrag.Data.Value<bool?>("actionable") == true);
                handDrag.TargetSize = over ? L.HandSize * 1.02f : L.HandSize * 0.94f;
                RefreshHighlights();
            }
            if (!over)
            {
                // its new place: after every other card that lies left of the pointer
                var others = handCards.Where(c => c.Value<int>("id") != handDrag.Id).ToList();
                int index = others.Count(c => { CardWidget o; return widgets.TryGetValue(c.Value<int>("id"), out o) && o.TargetPos.x < at.x; });
                var mine = handCards.FirstOrDefault(c => c.Value<int>("id") == handDrag.Id);
                if (mine != null)
                {
                    others.Insert(index, mine);
                    handCards = others;
                    handOrder.Clear();
                    handOrder.AddRange(handCards.Select(c => c.Value<int>("id")));
                }
            }
            PlaceHand(null);
        }

        void OnDragEnded(CardWidget w, PointerEventData e)
        {
            if (blockDragging)
            {
                blockDragging = false;
                var target = e.pointerCurrentRaycast.gameObject != null ? e.pointerCurrentRaycast.gameObject.GetComponentInParent<CardWidget>() : null;
                if (target != null && IsEnemyAttacker(target.Data) && blockFrom >= 0) AssignBlock(target.Id, blockFrom);
                blockFrom = -1;
                RefreshHighlights();
                RefreshArrows();
                return;
            }
            if (w != handDrag) return;
            handDrag = null;
            w.PassThrough = false;
            w.Follow = false;
            bool play = dragOverBoard;
            dragOverBoard = false;
            if (play && w.Data != null && w.Data.Value<bool?>("actionable") == true)
            {
                // it stays where it was dropped, a little above the table, until the engine moves it
                w.TargetLift = 0.6f;
                playingId = w.Id;
                playingSince = Time.time;
                autoPayId = w.Id;
                autoPayUntil = Time.time + 20f;
                engine.Send(new { type = "action", action = "select_card", cardId = w.Id });
            }
            else if (play && w.Data != null)
            {
                toast("You can't play " + w.Data.Value<string>("name") + " right now.", Theme.TextDim);
                cues.Returned();
            }
            else cues.Returned();
            RefreshHighlights();
            PlaceHand(null);
            SortCards();
        }

        // ------------------------------------------------------------------ blocking

        bool IsEnemyAttacker(JObject c)
        {
            return c != null && c.Value<bool?>("attacking") == true && IntOrNull(c["controllerId"]) != youId;
        }

        /// <summary>Blocks an attacker with one of your creatures (or takes that block back if it is already
        /// there): Forge's block prompt picks the attacker first, then the blocker.</summary>
        void AssignBlock(int attacker, int blocker)
        {
            engine.Send(new { type = "action", action = "select_card", cardId = attacker });
            engine.Send(new { type = "action", action = "select_card", cardId = blocker });
        }

        /// <summary>Takes back every block you have made.</summary>
        void CancelBlocks()
        {
            var combat = state != null ? state["game"]["combat"] as JArray : null;
            if (combat == null) return;
            foreach (var a in combat.OfType<JObject>())
            {
                int? att = IntOrNull(a["attackerId"]);
                var blockers = a["blockerIds"] as JArray;
                if (att == null || blockers == null) continue;
                foreach (var b in blockers)
                {
                    CardWidget w;
                    if (widgets.TryGetValue((int)b, out w) && w.Data != null && IntOrNull(w.Data["controllerId"]) == youId)
                        AssignBlock(att.Value, (int)b);
                }
            }
        }

        List<int> EnemyAttackers()
        {
            return widgets.Where(kv => IsEnemyAttacker(kv.Value.Data)).Select(kv => kv.Key).ToList();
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
            float side = isYou ? 1f : L.OppScale;
            PieceRow(creatures, walkers, isYou ? L.YouCreatures : L.OppCreatures, 20, seen, isYou ? -1 : 1, side);
            var others2 = isYou ? L.YouOthers : L.OppOthers;
            if (others2 == null) PieceRow(lands, others, isYou ? L.YouLands : L.OppLands, 10, seen, 0, side);
            else
            {
                // lands on one side of the portrait, spread out; the other permanents on the other side
                PieceRow(lands, new List<JObject>(), isYou ? L.YouLands : L.OppLands, 10, seen, 0, side, L.LandGap);
                PieceRow(others, new List<JObject>(), others2, 12, seen, 0, side);
            }
        }

        /// <summary>Turns cards into slots. Identical ones (see Pieces.StackKey) share a slot; the untapped and
        /// the tapped ones of a kind sit side by side, so tapping a land moves it one stack over.</summary>
        /// <summary>How large a piece of this kind lies on the table, against its shape's own size.</summary>
        float KindScale(PieceKind kind) { return KindScale(kind, L); }

        static float KindScale(PieceKind kind, Layout l)
        {
            return kind == PieceKind.Creature || kind == PieceKind.Token || kind == PieceKind.Card ? l.Scale : l.PermScale;
        }

        void AddSlots(List<Slot> slots, List<JObject> cards, bool newSection, float side)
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
                        Cards = half, Kind = kind, Size = (kind == PieceKind.Card ? FaceDownSize : Pieces.Of(kind).Size) * KindScale(kind) * side,
                        GapBefore = newSection && first && slots.Count > 0,
                    });
                    first = false;
                }
        }

        /// <summary>Lays one row of pieces in its stretch of the table. A crowded row closes up, then shrinks a
        /// little, and only a row still too long is squeezed so the pieces overlap instead of running off it.</summary>
        void PieceRow(List<JObject> first, List<JObject> second, Spot spot, int order, HashSet<int> seen, float attackDir,
                      float side = 1f, float? gap = null)
        {
            float y = spot.Y, sc = L.Scale * side;
            var slots = new List<Slot>();
            AddSlots(slots, first, false, side);
            AddSlots(slots, second, true, side);
            if (slots.Count == 0) return;
            // a crowded row uses its whole stretch first, then closes up the room between pieces (to a third),
            // then makes the pieces smaller (to 80%), and only then lets them overlap
            float pieces = 0, gaps = 0;
            for (int i = 0; i < slots.Count; i++)
            {
                pieces += slots[i].Width;
                if (i > 0) gaps += slots[i].GapBefore ? SectionGap * sc : gap ?? PieceGap * sc;
            }
            float gapK = 1f, shrink = 1f;
            if (pieces + gaps > spot.Width)
            {
                if (gaps > 0) gapK = Mathf.Clamp((spot.Width - pieces) / gaps, MinGapShare, 1f);
                if (pieces + gaps * gapK > spot.Width)
                    shrink = Mathf.Clamp((spot.Width - gaps * gapK) / pieces, MinCrowdScale, 1f);
            }
            float x = 0;
            for (int i = 0; i < slots.Count; i++)
            {
                slots[i].Size *= shrink;
                if (i > 0) x += (slots[i].GapBefore ? SectionGap * sc : gap ?? PieceGap * sc) * gapK;
                slots[i].X = x;
                x += slots[i].Width;
            }
            sc *= shrink;
            float total = x, last = slots[slots.Count - 1].Width, squeeze = 1f;
            if (total > spot.Width && total > last) squeeze = (spot.Width - last) / (total - last);
            float left = spot.Start(total);

            List<PlacedSlot> placed = null;
            if (attackDir != 0 && L.SeatAngle == 0 && L.SeatOrigin == Vector2.zero)
            {
                placed = new List<PlacedSlot>();
                creatureRows.Add(new KeyValuePair<Spot, List<PlacedSlot>>(spot, placed));
            }
            for (int i = 0; i < slots.Count; i++)
            {
                var slot = slots[i];
                float sx = left + slot.X * squeeze + slot.Size.x / 2f;
                PlacedSlot ps = null;
                if (placed != null)
                {
                    ps = new PlacedSlot { X = sx - slot.Size.x / 2f + slot.Width / 2f, Width = slot.Width };
                    placed.Add(ps);
                }
                for (int k = 0; k < slot.Cards.Count; k++)
                {
                    var c = slot.Cards[k];
                    var w = Widget(c, seen);
                    if (ps != null) ps.Widgets.Add(w);
                    w.Facing = attackDir > 0 ? -1f : 1f;       // the opponent's pieces face down the table
                    // the first piece of a stack lies in front and carries the count
                    w.Apply(c, slot.Kind, k == 0 ? slot.Cards.Count : 0);
                    int depth = Mathf.Min(k, StackShown - 1);
                    float yy = y + depth * StackStepY * sc, ll = 0;
                    // creatures in combat step toward the middle of the table and rise a little off it
                    if (attackDir != 0 && (c.Value<bool?>("attacking") == true || c.Value<bool?>("blocking") == true))
                    {
                        yy += -attackDir * 30 * sc;
                        ll += CombatLift;
                    }
                    w.TargetPos = new Vector2(sx + depth * StackStepX * sc, yy);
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

        /// <summary>Blockers step across from the attacker they block, as at a real table: each creature row with
        /// a blocker in it is laid out again with every blocker as close as it fits to its attacker (two blockers
        /// on one attacker side by side, centred on it), and the other pieces of the row moving aside to make room.
        /// Only the positions change; which creature blocks which comes from the engine's combat list, by id.</summary>
        void PairBlockers(JObject game)
        {
            var combat = game["combat"] as JArray;
            if (combat == null || combat.Count == 0 || creatureRows.Count == 0) return;
            // where each blocker would like to stand: across from its attacker, spread out when there are several
            var want = new Dictionary<int, float>();
            foreach (var a in combat.OfType<JObject>())
            {
                int? att = IntOrNull(a["attackerId"]);
                var blockers = a["blockerIds"] as JArray;
                CardWidget aw;
                if (att == null || blockers == null || blockers.Count == 0 || !widgets.TryGetValue(att.Value, out aw)) continue;
                int n = blockers.Count;
                for (int j = 0; j < n; j++)
                {
                    int b = (int)blockers[j];
                    CardWidget bw;
                    if (!widgets.TryGetValue(b, out bw) || want.ContainsKey(b)) continue;
                    float step = bw.TargetSize.x + PieceGap * L.Scale;
                    want[b] = aw.TargetPos.x + (j - (n - 1) / 2f) * step;
                }
            }
            if (want.Count == 0) return;
            foreach (var row in creatureRows)
            {
                var slots = row.Value;
                if (!slots.Any(ps => ps.Widgets.Count == 1 && want.ContainsKey(ps.Widgets[0].Id))) continue;
                // the slots in the order they will stand: by where each wants to be (a blocker across from its
                // attacker, anything else where it already is), keeping the row's order among equals
                var desired = slots.Select(ps =>
                {
                    float wish;
                    return ps.Widgets.Count == 1 && want.TryGetValue(ps.Widgets[0].Id, out wish) ? wish : ps.X;
                }).ToList();
                var order = Enumerable.Range(0, slots.Count).OrderBy(i => desired[i]).ThenBy(i => i).ToList();
                // left to right, each as near its wish as the one before allows; then back from the right end,
                // and finally against the left end, so the row stays inside its stretch of the table
                float gap = PieceGap * L.Scale * 0.5f;
                var spot = row.Key;
                // a row already squeezed to fit keeps its places (the lines still show who blocks whom)
                if (slots.Sum(ps => ps.Width) + gap * (slots.Count - 1) > spot.Width) continue;
                var x = new float[order.Count];
                for (int k = 0; k < order.Count; k++)
                {
                    var ps = slots[order[k]];
                    x[k] = desired[order[k]];
                    if (k > 0) x[k] = Mathf.Max(x[k], x[k - 1] + slots[order[k - 1]].Width / 2f + gap + ps.Width / 2f);
                }
                for (int k = order.Count - 1; k >= 0; k--)
                {
                    var ps = slots[order[k]];
                    float limit = k == order.Count - 1 ? spot.Right - ps.Width / 2f
                                : x[k + 1] - slots[order[k + 1]].Width / 2f - gap - ps.Width / 2f;
                    x[k] = Mathf.Min(x[k], limit);
                }
                for (int k = 0; k < order.Count; k++)
                {
                    var ps = slots[order[k]];
                    float limit = k == 0 ? spot.Left + ps.Width / 2f : x[k - 1] + slots[order[k - 1]].Width / 2f + gap + ps.Width / 2f;
                    x[k] = Mathf.Max(x[k], limit);
                }
                for (int k = 0; k < order.Count; k++)
                {
                    var ps = slots[order[k]];
                    float dx = x[k] - ps.X;
                    if (Mathf.Abs(dx) < 0.01f) continue;
                    ps.X = x[k];
                    foreach (var w in ps.Widgets) w.TargetPos = new Vector2(w.TargetPos.x + dx, w.TargetPos.y);
                }
            }
        }

        /// <summary>Auras and equipment sit behind the permanent they are attached to, peeking out above it.</summary>
        void PlaceAttachments(HashSet<int> seen)
        {
            // (a card that has just left the table keeps its host: an aura goes with the creature it was on)
            foreach (int id in seen)
            {
                CardWidget was;
                if (widgets.TryGetValue(id, out was) && was != null) was.Host = null;
            }
            if (attachments.Count == 0) return;
            // twice, so an aura on an equipped equipment finds its host already in place
            for (int pass = 0; pass < 2; pass++)
            {
                var count = new Dictionary<int, int>();
                foreach (var c in attachments)
                {
                    int host = AttachedTo(c).Value;
                    var kind = Pieces.KindOf(c);
                    // sized and turned like what it is attached to (an opponent's seat has its own scale and angle)
                    Layout seat;
                    if (!layoutOf.TryGetValue(host, out seat)) seat = L;
                    float side = seat != L ? 1f : IntOrNull(c["controllerId"]) == youId ? 1f : L.OppScale;
                    var size = (kind == PieceKind.Card ? FaceDownSize : Pieces.Of(kind).Size) * KindScale(kind, seat) * side;
                    var w = Widget(c, seen);
                    if (pass == 0) { w.Apply(c, kind, 0); w.Host = null; }
                    CardWidget hw;
                    if (!widgets.TryGetValue(host, out hw)) continue;
                    int n;
                    count.TryGetValue(host, out n);
                    count[host] = n + 1;
                    var peek = new Vector2(0, hw.TargetSize.y / 2f - size.y / 2f + AttachPeek * seat.Scale * (n + 1));
                    w.TargetPos = hw.TargetPos + Layout.Turn(peek, seat.SeatAngle);
                    w.Host = hw;                 // it stays with it while that is held in a fight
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
            if (dialog != null || pause != null || watching) return;
            JObject item;
            if (stackItems.TryGetValue(w, out item))
            {
                // a card on the stack stands for a spell or ability, which is chosen as such
                if (item.Value<bool?>("selectable") == true)
                    engine.Send(new { type = "action", action = "select_stack_item", stackId = item.Value<int>("id") });
                return;
            }
            if (mode == Mode.Block && w.Data != null)
            {
                var d = w.Data;
                bool yours = IntOrNull(d["controllerId"]) == youId && d.Value<string>("zone") == "Battlefield";
                if (yours && (d.Value<bool?>("actionable") == true || d.Value<bool?>("blocking") == true))
                {
                    // one attacker: block it (or stop blocking it); several: the line comes out, click an attacker
                    var attackers = EnemyAttackers();
                    if (attackers.Count == 1) { blockFrom = -1; AssignBlock(attackers[0], w.Id); }
                    else blockFrom = blockFrom == w.Id ? -1 : w.Id;
                    RefreshHighlights();
                    RefreshArrows();
                    return;
                }
                if (blockFrom >= 0 && IsEnemyAttacker(d))
                {
                    AssignBlock(w.Id, blockFrom);
                    blockFrom = -1;
                    RefreshHighlights();
                    RefreshArrows();
                    return;
                }
            }
            engine.Send(new { type = "action", action = "select_card", cardId = w.Id });
        }

        void OnCardHovered(CardWidget w, bool on)
        {
            if (on) hoverCard = w.Id;
            else if (hoverCard == w.Id) hoverCard = -1;
            // the name over an attacker opens out while the pointer is on it: first that, then a pop-up clear of it
            if (on) PlaceDefenderTags();
            if (!on) cues.HandUnfocus(w.Id);
            else if (handDrag == null && !blockDragging && IsYourHandCard(w)) cues.HandFocus(w.Id, openerNow, Input.mousePosition);
            if (handDrag == null && !blockDragging)
            {
                if (on && IsYourHandCard(w)) ShowZoom(w);
                else
                {
                    if (zoomed != null) HideZoom();
                    if (on && OnField(w) && (w.SlidUnder || BlowsPending())) { DropInspection(); WaitToInspect(w); }
                    else if (on) Inspect(w);
                    else { waitingHover = null; ShowPreview(null, null); }
                }
            }
            JObject item;
            stackHover = on && stackItems.TryGetValue(w, out item) ? item : null;
            // inspecting an item under the top one (its exposed edge): its own row opens in blue (9.9)
            if (on && stackHover != null && stackNow != null && stackNow.Count > 1 && stackHover != stackNow[0] as JObject)
                inspectId = stackHover.Value<int>("id");
            else if (!on && !lowerRowHovered && stackItems.ContainsKey(w)) inspectId = -1;
            WriteStackSign();
            if (mode == Mode.Target || mode == Mode.Block || stackItems.ContainsKey(w)) RefreshArrows();
            UpdateHint();
        }

        // ---- looking at a piece on the battlefield (9.12): the pop-up is something the player asks for with the pointer. It
        // goes when what they looked at has moved on (the attack, the block or the target is confirmed, the piece moves
        // or leaves, blows begin), and comes back only when the pointer moves on a piece again, never by itself
        CardWidget inspected, waitingHover;
        Vector2 inspectedAt, waitingFrom;

        /// <summary>Where the pointer is (a recorded route puts its drawn pointer here, so the real mouse cannot act in it).</summary>
        public static Func<Vector2> PointerPosition = () => Input.mousePosition;

        bool OnField(CardWidget w)
        {
            return w != null && w.Data != null && w.Data.Value<string>("zone") == "Battlefield" && !stackItems.ContainsKey(w);
        }

        void Inspect(CardWidget w)
        {
            waitingHover = null;
            ShowPreview(w.Data, (RectTransform)w.transform);
            inspected = OnField(w) ? w : null;
            inspectedAt = w.TargetPos;
        }

        /// <summary>The pop-up opens on this piece once the pointer moves on it.</summary>
        void WaitToInspect(CardWidget w)
        {
            waitingHover = w;
            waitingFrom = PointerPosition();
        }

        /// <summary>Takes the pop-up of a battlefield piece away (a card in hand or on a pile stays up).</summary>
        void DropInspection()
        {
            if (inspected == null) return;
            inspected = null;
            HidePreview();
        }

        /// <summary>Every frame: a pop-up that has gone stale goes, and one that waits for the pointer opens.</summary>
        void WatchInspection()
        {
            if (inspected != null && (inspected.Leaving || (inspected.TargetPos - inspectedAt).sqrMagnitude > 30f * 30f || BlowsPending()))
            {
                var was = inspected;
                DropInspection();
                if (!was.Leaving && was.IsHovered) WaitToInspect(was);
            }
            if (waitingHover == null) return;
            if (waitingHover.Leaving || !waitingHover.IsHovered) { waitingHover = null; return; }
            if ((PointerPosition() - waitingFrom).sqrMagnitude < 4f * 4f) return;
            if (BlowsPending()) { waitingFrom = PointerPosition(); return; }
            if (handDrag == null && !blockDragging && dialog == null) Inspect(waitingHover);
        }

        void OnAvatarHovered(int playerId, bool on)
        {
            if (on) hoverPlayer = playerId;
            else if (hoverPlayer == playerId) hoverPlayer = -1;
            if (mode == Mode.Target) RefreshArrows();
            UpdateHint();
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
            // the item being inspected stays inspected while it is still on the stack (by its id); a resolved one goes
            if (inspectId >= 0 && (stack == null || !stack.OfType<JObject>().Skip(1).Any(i => i.Value<int>("id") == inspectId)))
                inspectId = -1;
            stackWidgets.Clear();
            stackItems.Clear();
            int n = stack != null ? stack.Count : 0;
            var kept = new HashSet<int>();
            float peek = n > 1 ? Mathf.Min(L.StackPeek, 104f * L.Scale / (n - 1)) : 0;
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
                w.TargetPos = L.StackCentre + new Vector2(k * peek, k * peek * 0.45f);
                w.TargetSize = L.StackCardSize;
                // a loose pile: each card lies a little askew, always the same way for the same item
                w.TargetRotation = ((sid * 37 % 7 + 7) % 7 - 3) * 0.9f;
                w.TargetOrder = 50000 + (n - i) * 2;
                w.TargetLift = StackLift;
                w.HoverLift = 0.15f;
                w.RaiseOnHover = true;
                stackWidgets[sid] = w;
                stackItems[w] = item;
            }
            // the pointer still on a card of the pile through a refresh: it stays the one inspected
            foreach (var kv in stackItems)
                if (kv.Key != null && kv.Key.IsHovered) stackHover = kv.Value;
            foreach (int sid in stackCopies.Keys.Where(id => !kept.Contains(id)).ToList())
            {
                if (stackCopies[sid] != null) Object.Destroy(stackCopies[sid].gameObject);
                stackCopies.Remove(sid);
            }

            stackHalo.gameObject.SetActive(n > 0);
            stackSign.gameObject.SetActive(false);       // the stack panel (9.9) says it now, readable at any size
            if (n > 0)
            {
                // the glow takes the color of the light in the air of this playmat (its alpha is breathing)
                var mote = Playmats.Current.MoteColor;
                stackHalo.color = new Color(mote.r, mote.g, mote.b, stackHalo.color.a);
            }
            WriteStackSign();
        }

        /// <summary>The stack panel under the pile (9.9, approved): what resolves next in gold, always; with more than
        /// one item, the one under it in a row of its own ("2 OF 2 · SPELL · Lightning Bolt"). Hovering that row or
        /// the item's exposed edge in the pile opens its details in blue in the same place, without touching the gold
        /// part; leaving closes it. All from the engine's public data: the item's kind, its source, its description
        /// and its chosen targets (owner and controller apart). Inspecting sends nothing to the game.</summary>
        void BuildStackPanel()
        {
            stackPanel = UIKit.Rect("StackPanel", layer);
            stackPanel.anchorMin = stackPanel.anchorMax = new Vector2(0.5f, 0.5f);
            stackPanel.pivot = new Vector2(0.5f, 1f);
            stackPanel.sizeDelta = new Vector2(StackPanelW, 120);
            var back = UIKit.Sliced("Back", stackPanel, "panel_soft", new Color32(12, 15, 30, 238));
            back.pixelsPerUnitMultiplier = 1.4f;
            back.rectTransform.Fill();
            stackLowerBack = UIKit.Sliced("Lower", stackPanel, "panel_soft", new Color32(24, 48, 92, 0));
            stackLowerBack.pixelsPerUnitMultiplier = 1.4f;
            var frame = UIKit.Sliced("Frame", stackPanel, "frame", new Color(Theme.Brass.r, Theme.Brass.g, Theme.Brass.b, 0.9f));
            frame.fillCenter = false;
            frame.rectTransform.Fill(-1);
            stackTopHead = PanelText("TopHead", 14, Theme.Brass, FontStyle.Bold, false);
            stackTopKind = PanelText("TopKind", 14, Theme.Brass, FontStyle.Bold, false);
            stackTopKind.alignment = TextAnchor.UpperRight;
            stackTopName = PanelText("TopName", 22, Theme.Text, FontStyle.Normal, true);
            stackTopText = PanelText("TopText", 16, new Color32(222, 226, 240, 255), FontStyle.Normal, false);
            stackLowHead = PanelText("LowHead", 13, new Color32(130, 196, 255, 255), FontStyle.Bold, false);
            stackLowKind = PanelText("LowKind", 13, new Color32(130, 196, 255, 255), FontStyle.Bold, false);
            stackLowKind.alignment = TextAnchor.UpperRight;
            stackLowName = PanelText("LowName", 20, Theme.Text, FontStyle.Normal, true);
            stackLowText = PanelText("LowText", 15, new Color32(214, 230, 250, 255), FontStyle.Normal, false);
            foreach (var g in stackPanel.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
            // the lower row can be reached on its own: the pointer on it inspects the item under the top one
            var hit = UIKit.Panel("LowerHit", stackPanel, new Color(0, 0, 0, 0));
            hit.raycastTarget = true;
            stackLowerHit = hit.rectTransform;
            hit.gameObject.AddComponent<HoverRelay>().OnHover = on =>
            {
                lowerRowHovered = on;
                if (on && stackNow != null && stackNow.Count > 1 && inspectId < 0) inspectId = ((JObject)stackNow[1]).Value<int>("id");
                if (!on) inspectId = -1;
                WriteStackSign();
                RefreshArrows();
            };
            stackPanel.gameObject.SetActive(false);
        }

        Text PanelText(string name, int size, Color color, FontStyle style, bool title)
        {
            var t = title ? UIKit.Title(name, stackPanel, "", size, color, TextAnchor.UpperLeft)
                          : UIKit.Label(name, stackPanel, "", size, color, TextAnchor.UpperLeft, style);
            t.supportRichText = true;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            var r = t.rectTransform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0f, 1f);
            return t;
        }

        /// <summary>Puts a line of the panel at <paramref name="y"/> from its top, as tall as its words need.</summary>
        static float Put(Text t, float x, float y, float w)
        {
            if (string.IsNullOrEmpty(t.text)) { t.gameObject.SetActive(false); return 0f; }
            t.gameObject.SetActive(true);
            t.rectTransform.sizeDelta = new Vector2(w, 10);
            float h = Mathf.Ceil(t.preferredHeight) + 1f;
            t.rectTransform.sizeDelta = new Vector2(w, h);
            t.rectTransform.anchoredPosition = new Vector2(x, y);
            return h;
        }

        /// <summary>What kind of item it is, as the engine says ("kind"): a spell, a triggered or an activated ability.</summary>
        static string KindOf(JObject item)
        {
            string k = item.Value<string>("kind");
            if (k == "trigger") return "TRIGGER";
            if (k == "ability") return "ABILITY";
            if (k == "spell") return "SPELL";
            var src = item["sourceCard"] as JObject;
            return src != null && src.Value<string>("zone") == "Stack" ? "SPELL" : "ABILITY";
        }

        /// <summary>The engine's own public description of a stack item, without what the panel shows apart: the
        /// source's name before it (the panel's title) and the "(Targeting: ...)" tail (the engine's target list,
        /// below), and without Forge's object numbers and link brackets.</summary>
        static string Effect(JObject item, string sourceName)
        {
            string t = item.Value<string>("text") ?? "";
            if (!string.IsNullOrEmpty(sourceName) && t.StartsWith(sourceName + " - ", StringComparison.Ordinal)) t = t.Substring(sourceName.Length + 3);
            t = Regex.Replace(t, @"\s*\(Targeting:.*$", "", RegexOptions.Singleline);
            t = t.Replace("[[", "").Replace("]]", "");
            // Forge adds what caused a trigger in brackets ("[Card: Lightning Bolt, Activator: You, ...]"), meant for its
            // own log: the panel shows the item's own rules text without it (the cause is the item below, on the stack)
            t = Regex.Replace(t, @"\s*\[(Card|Activator|SpellAbility|Cause|Source)[^\]]*\]", "");
            t = Regex.Replace(t, @"\s\(\d+\)", "");
            return t.Trim();
        }

        /// <summary>The item's chosen targets, by the engine's list: a card with whose it is (its controller, and its
        /// owner too when that is someone else), a player by name.</summary>
        string Targets(JObject item)
        {
            var targets = item["targets"] as JArray;
            if (targets == null || targets.Count == 0) return "";
            var parts = new List<string>();
            foreach (var t in targets.OfType<JObject>())
            {
                string name = t.Value<string>("name") ?? "?";
                int? id = IntOrNull(t["id"]);
                if (t.Value<string>("kind") == "player") { parts.Add(id == youId ? "You" : name); continue; }
                int? controller = IntOrNull(t["controllerId"]), owner = null;
                CardWidget w;
                if (id != null && widgets.TryGetValue(id.Value, out w) && w != null && w.Data != null) owner = IntOrNull(w.Data["ownerId"]);
                string whose = controller == null ? "" : controller == youId ? "yours" : PlayerName(controller.Value) + "'s";
                if (owner != null && controller != null && owner != controller)
                    whose += ", owned by " + (owner == youId ? "you" : PlayerName(owner.Value));
                parts.Add(name + (whose.Length > 0 ? "  <color=#9AA0C8>(" + whose + ")</color>" : ""));
            }
            return (targets.Count == 1 ? "Target:  " : "Targets:  ") + string.Join(",  ", parts);
        }

        string PlayerName(int id)
        {
            if (state == null) return "?";
            var p = ((JArray)state["game"]["players"]).OfType<JObject>().FirstOrDefault(x => x.Value<int>("id") == id);
            return p == null ? "?" : p.Value<string>("name");
        }

        static string SourceName(JObject item)
        {
            var src = item["sourceCard"] as JObject;
            if (src != null && src.Value<bool?>("hidden") != true) return src.Value<string>("name");
            string t = item.Value<string>("text") ?? "";
            int d = t.IndexOf(" - ", StringComparison.Ordinal);
            return d > 0 ? t.Substring(0, d) : Shorten(t, 40);
        }

        void WriteStackSign()
        {
            if (stackPanel == null) return;
            int n = stackNow != null ? stackNow.Count : 0;
            stackPanel.gameObject.SetActive(n > 0);
            if (n == 0) { inspectId = -1; return; }
            // under the pile, readable on screen at any size (it lies flat, not on the table in perspective)
            float peek = n > 1 ? Mathf.Min(L.StackPeek, 104f * L.Scale / (n - 1)) : 0;
            float lowest = L.StackCentre.y - (n - 1) / 2f * peek * 0.45f - L.StackCardSize.y / 2f - 12f;
            var at = TableView.ToScreen(new Vector2(L.StackCentre.x, lowest));
            float x = Mathf.Min(at.x, 960f - StackPanelW / 2f - 12f);
            stackPanel.anchoredPosition = new Vector2(x, at.y);

            const float pad = 14f, w = StackPanelW - 2 * pad;
            var top = stackNow[0] as JObject;
            string topName = SourceName(top);
            stackTopHead.text = "◆  RESOLVES NEXT";
            stackTopKind.text = KindOf(top);
            stackTopName.text = topName;
            string tt = Effect(top, topName), tg = Targets(top);
            stackTopText.text = tt + (tg.Length > 0 ? (tt.Length > 0 ? "\n" : "") + tg : "");
            float y = -10f;
            Put(stackTopKind, pad, y, w);
            y -= Put(stackTopHead, pad, y, w) + 4f;
            y -= Put(stackTopName, pad, y, w);
            y -= Put(stackTopText, pad, y, w) + 8f;

            JObject low = null;
            int index = 1;
            if (n > 1)
            {
                for (int i = 1; i < n && inspectId >= 0; i++)
                    if (((JObject)stackNow[i]).Value<int>("id") == inspectId) { low = (JObject)stackNow[i]; index = i; }
                bool open = low != null;
                if (low == null) low = (JObject)stackNow[1];
                string lowName = SourceName(low);
                float rowTop = y;
                if (open)
                {
                    stackLowHead.text = "INSPECTING  " + (index + 1) + " OF " + n;
                    stackLowKind.text = KindOf(low);
                    stackLowName.text = lowName;
                    string lt = Effect(low, lowName), lg = Targets(low);
                    stackLowText.text = lt + (lg.Length > 0 ? (lt.Length > 0 ? "\n" : "") + lg : "");
                    y -= 8f;
                    Put(stackLowKind, pad, y, w);
                    y -= Put(stackLowHead, pad, y, w) + 3f;
                    y -= Put(stackLowName, pad, y, w);
                    y -= Put(stackLowText, pad, y, w) + 10f;
                }
                else
                {
                    stackLowHead.text = (index + 1) + " OF " + n + "   ·   " + KindOf(low) + "   ·   <color=#FFFFFF>" + lowName + "</color>"
                                      + (n > 2 ? "   <color=#8FA6C8>+" + (n - 2) + " more</color>" : "");
                    stackLowKind.text = "";
                    stackLowName.text = "";
                    stackLowText.text = "";
                    y -= 8f;
                    Put(stackLowKind, pad, y, w);
                    y -= Put(stackLowHead, pad, y, w) + 8f;
                    Put(stackLowName, pad, y, w);
                    Put(stackLowText, pad, y, w);
                }
                var lb = stackLowerBack.rectTransform;
                lb.anchorMin = lb.anchorMax = lb.pivot = new Vector2(0.5f, 1f);
                lb.anchoredPosition = new Vector2(0, rowTop + 2f);
                lb.sizeDelta = new Vector2(StackPanelW - 8f, rowTop - y - 2f);
                stackLowerBack.color = open ? new Color32(24, 52, 98, 245) : new Color32(20, 30, 54, 200);
                stackLowerBack.gameObject.SetActive(true);
                stackLowerHit.gameObject.SetActive(true);
                stackLowerHit.anchorMin = stackLowerHit.anchorMax = stackLowerHit.pivot = new Vector2(0.5f, 1f);
                stackLowerHit.anchoredPosition = lb.anchoredPosition;
                stackLowerHit.sizeDelta = lb.sizeDelta;
            }
            else
            {
                foreach (var t in new[] { stackLowHead, stackLowKind, stackLowName, stackLowText }) t.gameObject.SetActive(false);
                stackLowerBack.gameObject.SetActive(false);
                stackLowerHit.gameObject.SetActive(false);
                inspectId = -1;
            }
            stackPanel.sizeDelta = new Vector2(StackPanelW, -y + 4f);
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
                    // the arc starts at the card that stands for this item in the pile: from its middle when it is on
                    // top, from the edge that still shows when another item covers it (9.8)
                    int sid = item.Value<int>("id");
                    Func<CardWidget> card = () => { CardWidget sw; return stackWidgets.TryGetValue(sid, out sw) ? sw : null; };
                    bool covered = i > 0;
                    var from = covered ? WidgetEdge(card, new Vector2(0.9f, 0.82f)) : WidgetPoint(card);
                    // covered, it says in words what it aims at, once (the inspection row says it instead while open)
                    string srcName = SourceName(item);
                    foreach (var t in targets.OfType<JObject>())
                    {
                        int? id = IntOrNull(t["id"]);
                        if (id == null) continue;
                        Func<Vector2?> to = null;
                        Func<Rect?> box = null;
                        string targetName = t.Value<string>("name");
                        if (t.Value<string>("kind") == "card")
                        {
                            to = CardPoint(id.Value);
                            box = CardBox(id.Value);
                            if (!targeted.ContainsKey(id.Value)) targeted[id.Value] = color;
                        }
                        else if (t.Value<string>("kind") == "player")
                        {
                            to = PlayerPoint(id.Value);
                            box = PortraitBox(id.Value);
                            if (id.Value == youId) targetName = "You";
                        }
                        if (to == null) continue;
                        string label = covered && inspectId != sid ? srcName + "  →  " + targetName : null;
                        list.Add(new ArrowLayer.Arrow { From = from, To = to, ToBox = box, Color = color, Strength = covered ? 0.7f : 1f,
                                                        Rise = 0.30f, Label = label });
                    }
                }

            var combat = game["combat"] as JArray;
            // the game may leave combat while its blows still play out on the table: their links stay until they meet
            if (combat != null && combat.Count > 0) heldCombat = combat;
            else if (heldCombat != null && BlowsPending()) combat = heldCombat;
            else heldCombat = null;
            if (combat != null)
                foreach (var a in combat.OfType<JObject>())
                {
                    int? attacker = IntOrNull(a["attackerId"]);
                    if (attacker == null) continue;
                    var blockers = a["blockerIds"] as JArray;
                    if (blockers != null)
                        foreach (var b in blockers)
                        {
                            // one short link per block the engine has confirmed (9.5): from the blocker's shield to the
                            // attacker's near edge, beside its orange marker so names, stats and the marker stay clear.
                            // Your blocks in blue, the opponent's (blocking your attackers) in gold. It lasts through
                            // confirmation and priority, and goes when the damage starts to play out.
                            int bid = (int)b;
                            if (struckPairs.Contains(bid + "|" + attacker.Value)) continue;
                            CardWidget bw = Seen(bid);
                            bool yours = bw != null && bw.Data != null && IntOrNull(bw.Data["controllerId"]) == youId;
                            int att = attacker.Value;
                            // the link runs beside the pair, just outside their outer edges, bowing away from them: the
                            // cards stand close, and a link in the gap between them hid under the attacker's orange marker
                            // (9.11). From the blocker's side near its facing edge to the attacker's side near its own, clear
                            // of names (top), stats (lower right) and the tapped mark; several blockers split left and right
                            int n = blockers.Count, j = blockers.IndexOf(b);
                            bool right = n > 1 && j >= (n + 1) / 2;
                            float x = right ? 1.03f : -0.03f;
                            list.Add(new ArrowLayer.Arrow { From = CardSideNearFacing(bid, x, 0.22f), To = CardSideNearFacing(att, x, 0.34f),
                                Color = yours ? CardWidget.BlockBlue : BattleFx.Gold, Strength = 0.95f, Rise = 0.05f, BowSide = right ? 1 : -1, Solid = true });
                        }
                    var defender = a["defender"] as JObject;
                    int? walker = defender != null && defender.Value<string>("kind") == "card" ? IntOrNull(defender["id"]) : null;
                    if (walker != null)
                        list.Add(new ArrowLayer.Arrow { From = CardPoint(attacker.Value), To = CardPoint(walker.Value), Color = Theme.Danger, Strength = 0.9f, Rise = 0.18f });
                    // more than two at the table: who each attacker goes at is not plain from where it stands
                    else if (multiplayer && defender != null && defender.Value<string>("kind") == "player"
                             && (blockers == null || blockers.Count == 0))
                        list.Add(new ArrowLayer.Arrow { From = CardPoint(attacker.Value), To = PlayerPoint(defender.Value<int>("id")),
                            Color = Theme.Danger, Strength = 0.7f, Rise = 0.2f });
                }

            // blocking: the line from your creature to the pointer, or to the attacker under it
            if (mode == Mode.Block && blockFrom >= 0 && widgets.ContainsKey(blockFrom))
            {
                CardWidget hw;
                bool onAttacker = hoverCard >= 0 && widgets.TryGetValue(hoverCard, out hw) && IsEnemyAttacker(hw.Data);
                list.Add(new ArrowLayer.Arrow { From = CardPoint(blockFrom), To = onAttacker ? CardPoint(hoverCard) : PointerPoint(),
                    Color = CardWidget.BlockBlue, Strength = 1f, Rise = 0.12f });
            }

            // choosing targets: arcs from the spell to what is picked, and to the target under the pointer
            if (mode == Mode.Target)
            {
                Func<Vector2?> from = castPanel.gameObject.activeSelf ? (() => PanelPoint(castPanel, 0.03f, 0.6f)) : (Func<Vector2?>)null;
                if (from != null)
                {
                    var players = (JArray)game["players"];
                    foreach (var kv in widgets)
                    {
                        var d = kv.Value.Data;
                        if (d == null) continue;
                        bool picked = d.Value<bool?>("chosen") == true;
                        bool aiming = kv.Key == hoverCard && d.Value<bool?>("selectable") == true;
                        // the head stops at the card's edge (9.8), so the card itself stays readable
                        if (picked || aiming)
                            list.Add(new ArrowLayer.Arrow { From = from, To = CardPoint(kv.Key), ToBox = CardBox(kv.Key), Color = SpellBlue,
                                                            Strength = picked ? 0.8f : 1f, Rise = 0.28f });
                    }
                    foreach (var p in players.OfType<JObject>())
                    {
                        int pid = p.Value<int>("id");
                        bool picked = p.Value<bool?>("chosen") == true;
                        bool aiming = pid == hoverPlayer && p.Value<bool?>("selectable") == true;
                        if (picked || aiming)
                            list.Add(new ArrowLayer.Arrow { From = from, To = PlayerPoint(pid), ToBox = PortraitBox(pid), Color = SpellBlue,
                                                            Strength = picked ? 0.8f : 1f, Rise = 0.28f });
                    }
                }
            }

            foreach (var kv in widgets)
            {
                Color c;
                kv.Value.SetTargeted(targeted.TryGetValue(kv.Key, out c) ? c : (Color?)null);
            }
            arrows.Set(list);
            arrows.transform.SetAsLastSibling();     // over the player panels and portraits, which are made after it
            fxLayer.SetAsLastSibling();
        }

        /// <summary>The pointer, in the arrow layer's coordinates.</summary>
        Func<Vector2?> PointerPoint()
        {
            return () =>
            {
#if ENABLE_LEGACY_INPUT_MANAGER
                Vector2 screen = Input.mousePosition;
                Vector2 local;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(arrows.rectTransform, screen, null, out local)) return local;
#endif
                return null;
            };
        }

        /// <summary>The middle of a card on the table, in the arrow layer's coordinates (null while it has no widget).</summary>
        Func<Vector2?> CardPoint(int id)
        {
            return WidgetPoint(() => Seen(id));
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

        /// <summary>A point of a card given in shares of its own rectangle (0,0 lower left, 1,1 upper right), turned
        /// and lifted as the card is, in the arrow layer's coordinates.</summary>
        Func<Vector2?> WidgetEdge(Func<CardWidget> which, Vector2 share)
        {
            return () =>
            {
                var w = which();
                var cam = TableView.CardCamera;
                if (cam == null || w == null) return null;
                var rt = (RectTransform)w.transform;
                var r = rt.rect;
                Vector3 world = rt.TransformPoint(new Vector3(r.xMin + r.width * share.x, r.yMin + r.height * share.y, 0));
                Vector3 screen = cam.WorldToScreenPoint(world);
                Vector2 local;
                if (screen.z <= 0 || !RectTransformUtility.ScreenPointToLocalPointInRectangle(arrows.rectTransform, screen, null, out local)) return null;
                return local;
            };
        }

        /// <summary>A point on the edge of a card that faces its enemy (the top of yours, the bottom of an opponent's),
        /// <paramref name="along"/> of the way across it.</summary>
        Func<Vector2?> CardFacingEdge(int id, float along)
        {
            Func<CardWidget> which = () => Seen(id);
            var up = WidgetEdge(which, new Vector2(along, 1f));
            var down = WidgetEdge(which, new Vector2(along, 0f));
            return () =>
            {
                var w = which();
                if (w == null) return null;
                return w.Facing >= 0 ? up() : down();
            };
        }

        /// <summary>A point on a card's side (<paramref name="x"/> in shares across it: just outside the left or the right
        /// edge), <paramref name="depth"/> of its height in from the edge that faces its enemy.</summary>
        Func<Vector2?> CardSideNearFacing(int id, float x, float depth)
        {
            Func<CardWidget> which = () => Seen(id);
            var up = WidgetEdge(which, new Vector2(x, 1f - depth));
            var down = WidgetEdge(which, new Vector2(x, depth));
            return () =>
            {
                var w = which();
                if (w == null) return null;
                return w.Facing >= 0 ? up() : down();
            };
        }

        /// <summary>The box a card covers on screen, in the arrow layer's coordinates (for arrow heads at its edge).</summary>
        Func<Rect?> CardBox(int id)
        {
            return () =>
            {
                CardWidget w;
                var cam = TableView.CardCamera;
                if (cam == null || !widgets.TryGetValue(id, out w) || w == null) return null;
                ((RectTransform)w.transform).GetWorldCorners(corners);
                float xMin = float.MaxValue, xMax = float.MinValue, yMin = float.MaxValue, yMax = float.MinValue;
                foreach (var corner in corners)
                {
                    Vector3 screen = cam.WorldToScreenPoint(corner);
                    Vector2 local;
                    if (screen.z <= 0 || !RectTransformUtility.ScreenPointToLocalPointInRectangle(arrows.rectTransform, screen, null, out local)) return null;
                    xMin = Mathf.Min(xMin, local.x); xMax = Mathf.Max(xMax, local.x);
                    yMin = Mathf.Min(yMin, local.y); yMax = Mathf.Max(yMax, local.y);
                }
                return Rect.MinMaxRect(xMin, yMin, xMax, yMax);
            };
        }

        /// <summary>The box of a player's portrait (its round face), in the arrow layer's coordinates.</summary>
        Func<Rect?> PortraitBox(int playerId)
        {
            return () =>
            {
                PlayerAvatar av;
                if (!avatars.TryGetValue(playerId, out av) || av.Portrait == null) return null;
                Vector2 a = PanelPoint(av.Portrait, 0.12f, 0.12f), b = PanelPoint(av.Portrait, 0.88f, 0.88f);
                return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
            };
        }

        Vector2 PanelPoint(RectTransform rt, float x, float y)
        {
            return arrows.rectTransform.InverseTransformPoint(rt.TransformPoint(Rect.NormalizedToPoint(rt.rect, new Vector2(x, y))));
        }

        /// <summary>A player's portrait.</summary>
        Func<Vector2?> PlayerPoint(int playerId)
        {
            return () =>
            {
                PlayerAvatar av;
                if (!avatars.TryGetValue(playerId, out av) || av.Portrait == null) return null;
                return PanelPoint(av.Portrait, 0.5f, 0.5f);
            };
        }

        /// <summary>Where a player's portrait is, as a place on the table (an attacker swings at it).</summary>
        Vector2? AvatarOnTable(PlayerAvatar av)
        {
            var screen = RectTransformUtility.WorldToScreenPoint(null, av.Portrait.TransformPoint(av.Portrait.rect.center));
            Vector2 local;
            return TablePoint(screen, out local) ? local : (Vector2?)null;
        }

        /// <summary>Where a card on the table is, in the effects layer's units.</summary>
        Vector2? CardOnScreen(CardWidget w)
        {
            var cam = TableView.CardCamera;
            if (cam == null || w == null) return null;
            Vector3 screen = cam.WorldToScreenPoint(w.transform.position);
            Vector2 local;
            if (screen.z <= 0 || !RectTransformUtility.ScreenPointToLocalPointInRectangle(fxLayer, screen, null, out local)) return null;
            return local;
        }

        /// <summary>A creature swings at something: it lunges, and <paramref name="impact"/> plays as it lands.
        /// Several blows in a row land one after another. The swing waits until both sides are free of their earlier
        /// blows, and both keep their places in the fight until this one has landed (9.12).</summary>
        void Strike(CardWidget attacker, Vector2 at, Action impact, PlayerAvatar victim, string step = null, float notBefore = 0f, CardWidget target = null)
        {
            float contact, now = Time.time;
            if (attacker.Joins(at, step)) contact = attacker.Lunge(at, now, impact, step);     // it lands with the swing under way
            else
            {
                // the attack, and any block on it, read on the table before the blow lands (see CombatReadyAt)
                float start = Mathf.Max(now, notBefore - CardWidget.LungeContact);
                if (!attacker.Lunging)
                {
                    start = Mathf.Max(start, nextStrike);
                    nextStrike = start + 0.17f;
                }
                start = Mathf.Max(start, attacker.FreeAt, attacker.BusyUntil);
                if (target != null) start = Mathf.Max(start, target.BusyUntil - CardWidget.LungeContact);
                start = ApartFromOthers(start + CardWidget.LungeContact) - CardWidget.LungeContact;
                contact = attacker.Lunge(at, start, impact, step);
                // the swing's whoosh starts with the lunge and fades as it lands, where the hit takes over
                float before;
                bool again = swungAt.TryGetValue(attacker.Id, out before) && start - before < SameFight;
                swungAt[attacker.Id] = start;
                whooshes.Add(BattleAudio.After(start - now, () =>
                {
                    var whoosh = BattleAudio.Play("Attack/SwingA", again ? BattleAudio.Cast * AgainGain : BattleAudio.Cast);
                    BattleAudio.FadeAt(whoosh, BattleAudio.Now + CardWidget.LungeContact);
                }));
            }
            attacker.Hold(contact + CardWidget.Recoil);
            if (target != null) target.Hold(contact + 0.12f);
            if (victim != null)
            {
                victim.PendingHits++;
                victim.HoldLife(contact - now + 0.4f);
                victim.ContactDue = Mathf.Max(victim.ContactDue, contact);
            }
        }

        /// <summary>The swings' sounds still to come (their tickets), and when the blows planned so far land.</summary>
        readonly List<int> whooshes = new List<int>();
        /// <summary>When each creature last swung: a further swing of the same one in the same fight (double strike,
        /// several blockers) whooshes 3 dB quieter (9.13).</summary>
        readonly Dictionary<int, float> swungAt = new Dictionary<int, float>();
        const float SameFight = 4f, AgainGain = 0.708f;
        readonly List<float> contacts = new List<float>();
        /// <summary>Two separate blows never land in one frame, not even at 30 frames a second.</summary>
        const float ContactGap = 0.04f;

        float ApartFromOthers(float contact)
        {
            contacts.RemoveAll(c => c < Time.time - 1f);
            contacts.Sort();
            foreach (float c in contacts)
                if (Mathf.Abs(contact - c) < ContactGap) contact = c + ContactGap;
            contacts.Add(contact);
            return contact;
        }

        /// <summary>Two creatures hit each other, or one hits the other. Both blows of the pair in one damage step are one
        /// swing: whoever's comes first moves (the attacker, as a rule), the other stands at the intercept, and both
        /// hits, the one impact sound and the end of their link come at that contact (9.12).</summary>
        void Meet(CardWidget mover, CardWidget target, int amount, Action hit, string step)
        {
            int a = mover.Id, b = target.Id;
            string key = (step ?? "?") + "|" + Mathf.Min(a, b) + "|" + Mathf.Max(a, b);
            Clash clash;
            if (clashes.TryGetValue(key, out clash) && !clash.Landed)
            {
                // the other's answer (or more from the same one), before they have met: it lands with it
                clash.Biggest = Mathf.Max(clash.Biggest, amount);
                clash.Sources.Add(a);
                clash.Hits.Add(new KeyValuePair<CardWidget, Action>(target, hit));
                target.PendingContacts++;
                return;
            }
            // an answer that comes after they met still gets its swing, but the pair has had its one sound (9.5, approved)
            bool late = clash != null && !clash.Sources.Contains(a);
            clash = new Clash { Biggest = amount, Played = late };
            clash.Sources.Add(a);
            clash.Hits.Add(new KeyValuePair<CardWidget, Action>(target, hit));
            clashes[key] = clash;
            target.PendingContacts++;
            target.Hold(0f);
            var meeting = clash;
            Strike(mover, target.Held.Value, () =>
            {
                meeting.Landed = true;
                // their block link stays until they meet (9.11: the block reads before the contact)
                struckPairs.Add(a + "|" + b);
                struckPairs.Add(b + "|" + a);
                RefreshArrows();
                // the bigger of their blows picks the sound, never the two added (9.5, approved)
                if (!meeting.Played && meeting.Biggest > 0) { meeting.Played = true; BattleSounds.Hit(meeting.Biggest, false, "clash " + key); }
                foreach (var h in meeting.Hits) if (h.Key != null) h.Key.PendingContacts = Mathf.Max(0, h.Key.PendingContacts - 1);
                if (target != null && mover != null) target.Struck(mover.Place, meeting.Hits.Any(h => h.Key == mover));
                foreach (var h in meeting.Hits) h.Value();
            }, null, step, CombatReadyAt(a, b), target);
        }

        // when each attack and each block was first seen on the table (Time.time), so a blow never lands before
        // the tap of its attacker and the move of its blocker have been seen (9.11)
        readonly Dictionary<int, float> attackSeen = new Dictionary<int, float>();
        readonly Dictionary<string, float> blockSeen = new Dictionary<string, float>();
        /// <summary>How long an attacker's tap, and a blocker's step across with its shield link, show before the blow
        /// lands. Only the pictures wait: the game itself has moved on, and input follows the game.</summary>
        const float AttackRead = 0.40f, BlockRead = 0.55f;

        /// <summary>Cards the game has taken off the table whose last blows are still playing out (see CardWidget.Leaving):
        /// their block links and arrows still find them.</summary>
        readonly Dictionary<int, CardWidget> lingering = new Dictionary<int, CardWidget>();
        /// <summary>Cards on their way to a pile, or still fighting before they go there: the pile's picture and count leave
        /// them out until they arrive, so no card shows twice (9.12). The pile's list has them at once.</summary>
        readonly Dictionary<int, CardWidget> travelling = new Dictionary<int, CardWidget>();

        bool OnItsWay(int id)
        {
            CardWidget w;
            return travelling.TryGetValue(id, out w) && w != null && !w.Arrived;
        }

        /// <summary>The piles take in the cards that have reached them.</summary>
        void Arrivals()
        {
            if (travelling.Count == 0) return;
            var there = travelling.Where(kv => kv.Value == null || kv.Value.Arrived).Select(kv => kv.Key).ToList();
            if (there.Count == 0) return;
            foreach (int id in there) travelling.Remove(id);
            foreach (var h in huds.Values) h.ShowPiles();
        }
        /// <summary>The last combat the table saw, kept while its blows play out after the game has left combat.</summary>
        JArray heldCombat;

        CardWidget Seen(int id)
        {
            CardWidget w;
            if (widgets.TryGetValue(id, out w)) return w;
            return lingering.TryGetValue(id, out w) && w != null && !w.Departing ? w : null;
        }

        /// <summary>A blow is still on its way somewhere on the table.</summary>
        bool BlowsPending()
        {
            foreach (var w in widgets.Values.Concat(lingering.Values))
                if (w != null && (w.Lunging || w.PendingContacts > 0)) return true;
            return false;
        }

        void NoteCombat(JToken game)
        {
            foreach (var id in lingering.Where(kv => kv.Value == null).Select(kv => kv.Key).ToList()) lingering.Remove(id);
            var combat = game["combat"] as JArray;
            if (combat == null || combat.Count == 0) { attackSeen.Clear(); blockSeen.Clear(); return; }
            // a new combat: the links struck in the last one are history
            if (attackSeen.Count == 0 && !BlowsPending()) struckPairs.Clear();
            foreach (var a in combat.OfType<JObject>())
            {
                int? att = IntOrNull(a["attackerId"]);
                if (att == null) continue;
                if (!attackSeen.ContainsKey(att.Value)) attackSeen[att.Value] = Time.time;
                var blockers = a["blockerIds"] as JArray;
                if (blockers == null) continue;
                foreach (var b in blockers)
                {
                    string key = att.Value + "|" + (int)b;
                    if (!blockSeen.ContainsKey(key)) blockSeen[key] = Time.time;
                }
            }
        }

        /// <summary>The earliest moment a blow between these two cards (or from <paramref name="a"/> at a player, when
        /// <paramref name="b"/> is -1) may land: once the attack and the block on it have been seen.</summary>
        float CombatReadyAt(int a, int b)
        {
            float at = 0f, seen;
            int attacker = attackSeen.ContainsKey(a) ? a : b, other = attacker == a ? b : a;
            if (attacker >= 0 && attackSeen.TryGetValue(attacker, out seen)) at = Mathf.Max(at, seen + AttackRead);
            if (other >= 0 && blockSeen.TryGetValue(attacker + "|" + other, out seen)) at = Mathf.Max(at, seen + BlockRead);
            return at;
        }

        static int RefId(JToken r)
        {
            return r == null || r.Type == JTokenType.Null || r["id"] == null ? -1 : r.Value<int>("id");
        }

        bool InCombat(CardWidget w)
        {
            return w != null && w.Data != null && (w.Data.Value<bool?>("attacking") == true || w.Data.Value<bool?>("blocking") == true);
        }

        // ------------------------------------------------------------------ events (animation hooks)

        public void OnEvent(JObject ev)
        {
            string kind = ev.Value<string>("kind");
            var data = ev["data"] as JObject;
            if (data == null) return;
            cues.OnEvent(kind, data);
            string line = null;
            switch (kind)
            {
                case "TurnBegan":
                {
                    line = "<color=#DEB868>Turn " + data.Value<int>("turnNumber") + ": " + RefName(data["turnOwner"]) + "</color>";
                    // the eye goes to the player whose turn it is now: a sweep round their portrait and the turn line
                    // stands out for a moment (in a duel too); nothing waits for it
                    PlayerAvatar tav;
                    if (avatars.TryGetValue(RefId(data["turnOwner"]), out tav)) tav.SweepTurn();
                    turnPulseAt = Time.unscaledTime;
                    break;
                }
                case "LandPlayed":
                    line = RefName(data["player"]) + " plays " + RefName(data["land"]);
                    break;
                case "SpellAbilityCast":
                    line = "Cast: " + Shorten(RefName(data["si"]), 60);
                    break;
                case "PlayerLivesChanged":
                {
                    int pid = RefId(data["player"]);
                    int delta = data.Value<int>("newLives") - data.Value<int>("oldLives");
                    PlayerAvatar av;
                    if (avatars.TryGetValue(pid, out av))
                    {
                        // the game's word on their life, ahead of the state that carries it (the result can come between)
                        av.Announce(data.Value<int>("newLives"));
                        if (delta > 0) av.Heal(delta);
                        // life lost without damage (paid, drained): no blow is coming, so show it now
                        else if (delta < 0)
                            Later.Do(layer.gameObject, 0.12f, () =>
                            {
                                if (av.PendingHits == 0 && Time.time - av.LastHit > 0.7f) av.Hit(-delta);
                            });
                    }
                    line = RefName(data["player"]) + (delta >= 0 ? " gains " : " loses ") + Mathf.Abs(delta) + " life";
                    break;
                }
                case "PlayerDamaged":
                {
                    int pid = RefId(data["target"]), src = RefId(data["source"]);
                    int amount = data.Value<int?>("amount") ?? 0;
                    string victim = RefName(data["target"]);
                    PlayerAvatar av;
                    if (amount <= 0 || !avatars.TryGetValue(pid, out av)) break;
                    CardWidget sw;
                    Vector2? at;
                    // combat damage: the creature lunges at the player's portrait and the blow lands there
                    if (data.Value<bool?>("combat") == true && (sw = Seen(src)) != null
                        && (at = AvatarOnTable(av)) != null)
                    {
                        string blow = "blow " + (data.Value<string>("step") ?? "?") + " #" + src + " on player " + pid;
                        Strike(sw, at.Value, () => { BattleSounds.Hit(amount, FinishingBlow(av, victim), blow); av.Hit(amount); }, av, data.Value<string>("step"),
                               CombatReadyAt(src, -1));
                    }
                    else
                    {
                        if (data.Value<bool?>("combat") == true) BattleSounds.Hit(amount, FinishingBlow(av, victim), "blow #" + src + " on player " + pid);
                        av.Hit(amount);
                    }
                    break;
                }
                case "CardDamaged":
                {
                    int cid = RefId(data["card"]), src = RefId(data["source"]);
                    int amount = data.Value<int?>("amount") ?? 0;
                    CardWidget w = Seen(cid), sw = Seen(src);
                    if (w == null) break;
                    Action hit = () =>
                    {
                        if (w == null) return;
                        w.FlashDamage();
                        w.Reshow();   // its toughness drops now, as the blow lands
                        var p = CardOnScreen(w);
                        // the number belongs to the card: it rides with it, and goes with it if it dies (9.11, 9.12)
                        var bound = w;
                        if (p != null && amount > 0)
                            BattleFx.FloatNumber(fxLayer, p.Value + new Vector2(0, 30), "-" + amount, BattleFx.Hurt, 44, () => CardOnScreen(bound),
                                                 () => bound != null ? bound.Presence : 0f);
                    };
                    // an attacker and its blocker hit each other: each lunges at the other. Combat damage between two
                    // creatures counts even when the table missed the block itself (the engine sends blocks at once
                    // now, but a creature removed from combat can still deal its damage)
                    bool combatDamage = data.Value<bool?>("combatStep") == true && (InCombat(sw) || InCombat(w));
                    if (sw != null && sw != w && (combatDamage || (InCombat(sw) && InCombat(w))))
                        Meet(sw, w, amount, hit, data.Value<string>("step"));
                    else hit();
                    break;
                }
                case "CardSacrificed":
                    line = RefName(data["card"]) + " is sacrificed";
                    break;
            }
            if (line == null) return;
            log.Add(line.Contains("<") ? line : Shorten(line, 44));
            logTimes.Add(Time.unscaledTime);
            history.Add(line.Contains("<") ? line : Shorten(line, 56));
            if (history.Count > 200) history.RemoveAt(0);
            ShowHistory();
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

        /// <summary>Shows a card large at a given place (the top card of a graveyard or exile pile); null hides it.</summary>
        void PreviewAt(JObject card, Vector2 at)
        {
            if (dialog != null) return;
            ShowPreview(card, null);
            if (card == null || !previewPanel.gameObject.activeSelf) return;
            // kept whole on screen: a pile at the edge (the player on your right) would push it off
            var area = overlay.rect;
            var half = previewPanel.sizeDelta / 2f;
            previewPanel.anchoredPosition = new Vector2(Mathf.Clamp(at.x, area.xMin + half.x + 10, area.xMax - half.x - 10),
                                                        Mathf.Clamp(at.y, area.yMin + half.y + 10, area.yMax - half.y - 10));
        }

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

        /// <summary>The game's result has arrived (null winner: a draw). A combat blow still landing on a player who
        /// lost is the match-winning one, and gets the finishing impact sound. Returns false for a second copy of the
        /// result, which changes nothing. <paramref name="showIn"/>: how long the result screen should wait. On your
        /// win the opponent's portrait bursts (Result/DefeatBurst) just after the finishing blow lands, or at once
        /// when no blow is still on its way, and the Victory title follows the burst. <paramref name="knockedOut"/>: you are
        /// out while the others play on (no winner yet).</summary>
        public bool OnGameOver(string winner, bool localWin, out float showIn, bool knockedOut = false)
        {
            showIn = 0f;
            if (matchOver) return false;
            matchOver = true;
            matchWinner = winner;
            // the result is accepted: the table takes no more input (only the result's own buttons will act)
            LockInput();
            if (watching) return true;
            // who is out is known now, before the last state says so: OUT comes up with the settled life (not after a draw)
            foreach (var kv in avatars)
                if (localWin ? kv.Key != youId : kv.Key == youId && (knockedOut || !string.IsNullOrEmpty(winner))) kv.Value.MarkOut();
            if (Settings.ReducedMotion)
            {
                // the swings that had not begun yet make no sound any more; the impacts keep theirs (9.12)
                foreach (int ticket in whooshes) BattleAudio.Cancel(ticket);
                whooshes.Clear();
                // reduced motion: no blow is left to play out after the game is decided. Every contact still on its way
                // lands now, in place, and the life and OUT settle with them: the outcome comes at the cut (9.11)
                foreach (var w in widgets.Values.Concat(lingering.Values).ToList())
                    if (w != null) w.LandAllNow();
                foreach (var av in avatars.Values) av.SettleNow();
            }
            if (!localWin)
            {
                // a lost game with blows still landing on you (9.7, approved): the result waits until the last of them
                // has landed and the life and OUT have settled, then 350 ms more, so the final hit can be seen. Not for
                // a loss with nothing on its way. Bounded, in case a blow never lands.
                PlayerAvatar me;
                if (!Settings.ReducedMotion && youId >= 0 && avatars.TryGetValue(youId, out me) && me.PendingHits > 0)
                {
                    showIn = -1f;
                    float due = Mathf.Clamp(me.ContactDue - Time.time, 0f, 3f);
                    me.Settled = () => FireLoss(LossAfterContact);
                    Later.Do(layer.gameObject, due + LossAfterContact + 0.6f, () => FireLoss(0f));
                }
                // reduced motion: the blows have just landed in place; the settled life and OUT stay up as long before the
                // cut, or they would be on screen for a single frame (9.14)
                else if (Settings.ReducedMotion && youId >= 0 && avatars.TryGetValue(youId, out me))
                    showIn = Mathf.Clamp(me.LastHit + LossAfterContact - Time.time, 0f, LossAfterContact);
                return true;
            }
            burstWanted = true;
            bool pending = avatars.Any(kv => kv.Key != youId && kv.Value.PendingHits > 0);
            if (!pending)
            {
                Burst();
                showIn = BurstLead + VictoryAfterBurst;
                return true;
            }
            // when the last blow still on its way to one of them lands
            float contactIn = Mathf.Clamp(avatars.Where(kv => kv.Key != youId && kv.Value.PendingHits > 0).Max(kv => kv.Value.ContactDue) - Time.time, 0f, 2.5f);
            BattleAudio.After(contactIn + 0.25f, Burst);   // in case that blow never lands
            showIn = contactIn + BurstLead + VictoryAfterBurst;
            return true;
        }

        const float BurstLead = 0.12f, VictoryAfterBurst = 1.5f;

        /// <summary>The lost game's result comes up (once): <paramref name="after"/> seconds from now.</summary>
        void FireLoss(float after)
        {
            if (lossFired) return;
            lossFired = true;
            Action show = () => { var r = ResultReady; ResultReady = null; if (r != null) r(); };
            if (after > 0f) Later.Do(layer.gameObject, after, show);
            else show();
        }

        /// <summary>Nothing on the table can be clicked or dragged any more (the game is over).</summary>
        void LockInput()
        {
            if (inputLock != null) return;
            inputLock = UIKit.Panel("GameOverLock", overlay, new Color(0, 0, 0, 0));
            inputLock.rectTransform.Fill();
            inputLock.raycastTarget = true;
            inputLock.transform.SetAsLastSibling();
            HideZoom();
            HidePreview();
            if (handDrag != null) { handDrag.Follow = false; handDrag.PassThrough = false; handDrag = null; }
            blockFrom = -1;
            blockDragging = false;
        }
        bool burstWanted, burstDone;

        /// <summary>The opponent's portrait bursts (once), a moment after the finishing impact starts.</summary>
        void Burst()
        {
            if (!burstWanted || burstDone) return;
            burstDone = true;
            BattleAudio.Later("Result/DefeatBurst", BurstLead, BattleAudio.Banner);
        }

        /// <summary>Whether the blow landing now on <paramref name="av"/> (player <paramref name="victim"/>) is the one
        /// that won the match: the result has arrived, this player isn't the winner, it is the last blow still to
        /// land on them, and no finishing sound has played yet. Without a result (it hasn't arrived by the impact,
        /// or a player was knocked out of a game that goes on) the blow is an ordinary one.</summary>
        bool FinishingBlow(PlayerAvatar av, string victim)
        {
            if (!matchOver || finisherPlayed || string.IsNullOrEmpty(matchWinner) || victim == null || victim == matchWinner) return false;
            if (av.PendingHits > 1) return false;
            finisherPlayed = true;
            Burst();
            return true;
        }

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
            HidePreview();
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
            if (matchOver && pause == null) return;     // the game is over: only the result's own buttons act
            if (pause != null) ClosePause();
            else OpenPause();
        }

        void ClosePause()
        {
            if (pause != null) Object.Destroy(pause);
            pause = null;
            if (watchBar != null) watchBar.Release();   // AI vs AI: the game carries on
            // settings may have changed while the menu was open
            if (logPanel != null) logPanel.gameObject.SetActive(Settings.ShowLog && L.LogShown);
            if (state != null && piecesShown != Settings.ArtPieces) ApplyState(state);
        }

        /// <summary>Starts a pause screen: the veil that holds it (clicking outside goes back to the game).</summary>
        RectTransform PauseRoot(Action onVeilClick)
        {
            if (pause != null) Object.Destroy(pause);
            var veil = MenuKit.Veil(overlay, onVeilClick, 0.66f);
            veil.name = "Pause";
            pause = veil.gameObject;
            HideZoom();
            HidePreview();
            return veil.rectTransform;
        }

        void OpenPause()
        {
            if (watchBar != null) watchBar.Hold();      // AI vs AI: the game waits while the menu is open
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
            var concede = watching
                ? MenuKit.Btn("StopWatching", win, "Stop watching", Watch.Stop, 22, (Color)new Color32(150, 46, 58, 255))
                : MenuKit.Btn("Concede", win, "Concede this game", AskConcede, 22, (Color)new Color32(150, 46, 58, 255));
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

        /// <summary>AI vs AI: the first state says so. The speed buttons go where the turn buttons stand.</summary>
        void StartWatching(int speed)
        {
            Watch.Heard(speed);
            if (watching) return;
            watching = true;
            RectTransform holder = layer;
            var at = new Vector2(ColumnCentre - 24, -268);
            if (L.Next != null)
            {
                holder = Corner("WatchCorner", new Vector2(1, 0));     // kept to the bottom right corner like Next
                at = L.Next.Value;
            }
            watchBar = new WatchBar(holder, at);
        }

        /// <summary>AI vs AI: the engine plays at a new speed.</summary>
        public void OnWatchSpeed(int speed)
        {
            Watch.Heard(speed);
            if (watchBar != null) watchBar.Show(speed);
        }

        void Concede()
        {
            ClosePause();
            engine.Send(new { type = "action", action = "concede" });
        }
    }

    /// <summary>Player panel in the left column: name, cards in library and hand, mana pool, graveyard and exile.
    /// (Life is on the player's portrait on the table, see PlayerAvatar.)</summary>
    public class PlayerHud
    {
        // No box: the player's name, the mana they have floating, and their library, graveyard and exile as
        // piles of cards in their corner of the table (yours bottom left: graveyard, library, exile; the
        // opponent's top right: exile, library, graveyard).
        // where the libraries lie on the table comes from the board's layout (the boards keep those spots clear
        // of props): yours in the near left corner, the opponent's on the far edge to the right
        const float PileStep = 94;

        readonly Text name;
        readonly RectTransform manaRow;
        readonly ZonePile library, grave, exile;
        /// <summary>Where this player's piles lie on the table (the cards' own units): a card leaving the table heads
        /// for its pile, a card drawn comes from the library.</summary>
        public Vector2 GraveAt, LibraryAt, ExileAt;
        public RectTransform NamePlate { get { return plate.rectTransform; } }
        /// <summary>Cards counted in the library that are still on their way there (shown once they land).</summary>
        public int LibraryLag;
        /// <summary>This card is still on its way to a pile, or fighting before it goes there: the graveyard and exile show
        /// it once it arrives (9.12). Their lists, and everything the game asks, have it at once.</summary>
        public Func<int, bool> OnItsWay;
        readonly Image plate;
        readonly bool isYou, plateCentred;
        string playerName;
        JObject data;
        string manaShown;

        /// <param name="at">The library's place on the table; the graveyard and exile lie either side of it.</param>
        /// <param name="scale">The piles' size against the wide table's.</param>
        /// <param name="zoom">How far the camera is zoomed in (to place the pop-up card on screen beside the piles).</param>
        /// <param name="nameAt">Where the opponent's name starts, in a corner of its own (else right of their piles).</param>
        /// <param name="angle">How far the seat is turned (a player on your left or right): the piles lie in a
        /// line along the seat's own edge, turned with it. The name stays level.</param>
        public PlayerHud(RectTransform table, RectTransform shadows, JObject p, bool isYou, Vector2 at, float scale, float zoom,
                         Vector2? nameAt, Action<JObject, string> showZone, Action<JObject, Vector2> preview, float angle = 0f)
        {
            this.isYou = isYou;
            playerName = p.Value<string>("name");
            var accent = isYou ? Theme.Aether : Theme.Ember;
            float step = PileStep * scale, pw = ZonePile.W * scale, ph = ZonePile.H * scale;
            // the name lies on the table beside the piles: yours above them, the opponent's to one side
            // (with their hand size); any floating mana next to it
            float nameX = isYou ? at.x : nameAt != null ? nameAt.Value.x + 160 : at.x + step + pw / 2 + 14 + 160;
            float nameY = isYou ? at.y + ph / 2 + 22 : nameAt != null ? nameAt.Value.y : at.y + 14;
            // a dark plate behind it (sized to the words in Apply), so it reads as a nameplate on any board
            plate = UIKit.Sliced("NamePlate", table, "pill", new Color(0.03f, 0.03f, 0.08f, 0.72f));
            plate.raycastTarget = false;
            plate.rectTransform.Place(nameX, nameY, 200, 34);
            plateCentred = isYou;
            name = UIKit.Title("Name", table, playerName, 19, accent,
                isYou ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft);
            name.rectTransform.Place(nameX, nameY, 320, 28);
            name.horizontalOverflow = HorizontalWrapMode.Overflow;
            name.supportRichText = true;
            name.raycastTarget = false;
            MenuKit.Shadowed(name, 0.95f);

            manaRow = UIKit.Rect("Mana", table);
            manaRow.Place(isYou ? at.x : nameX - 160 + 150, isYou ? nameY + 30 : nameY - 32, 300, 26);

            // the pop-up of a pile's top card, on screen: above your piles, below the opponent's
            var screen = TableView.ToScreen(at);
            float preY = isYou ? TableView.ToScreen(at + new Vector2(0, ph / 2)).y + 270
                               : TableView.ToScreen(at - new Vector2(0, ph / 2)).y - 270;
            Action<JObject, bool> hover = (card, on) => preview(on ? card : null, new Vector2(screen.x, preY));
            // yours: graveyard left of the library and exile right of it; the opponent's the other way round
            float side = isYou ? -step : step;
            var along = Board.TurnVector(new Vector2(side, 0), angle);
            grave = new ZonePile(table, shadows, "Graveyard", at + along, scale, () => showZone(data, "Graveyard"), hover, angle);
            library = new ZonePile(table, shadows, "Library", at, scale, null, null, angle);
            GraveAt = at + along;
            LibraryAt = at;
            ExileAt = at - along;
            library.UseSleeve(isYou ? Profile.Data.Sleeve : OpponentSleeve(p));
            exile = new ZonePile(table, shadows, "Exile", at - along, scale, () => showZone(data, "Exile"), hover, angle);
        }

        /// <summary>The sleeve on an opponent's library: the one the game names for them ("sleeve"), else a random
        /// one from the catalog for a computer opponent (picked once, when their piles are made, so it holds for
        /// the whole game), else the plain card back.</summary>
        static string OpponentSleeve(JObject p)
        {
            string named = p.Value<string>("sleeve");
            if (!string.IsNullOrEmpty(named)) return named;
            if (p.Value<bool?>("isAI") != true) return "default";
            var ids = Catalog.Sleeves.Select(s => s.Value<string>("id")).Where(id => !string.IsNullOrEmpty(id)).ToList();
            return ids.Count == 0 ? "default" : ids[UnityEngine.Random.Range(0, ids.Count)];
        }

        public void Apply(JObject p)
        {
            data = p;
            // the name the game gives now (it can change during a game: a review fixture renames players), never the
            // one it had when these piles were made (9.11: a plate read Forge AI while its tag said Vesna)
            playerName = p.Value<string>("name") ?? playerName;
            var z = (JObject)p["zoneSizes"];
            // the opponent's hand is hidden: how many cards it holds goes with the name
            string label = isOut ? playerName + "   <size=15>out of the game</size>"
                : isYou ? playerName : playerName + "   <size=15><color=#C9CBE0>" + z.Value<int>("hand") +
                (z.Value<int>("hand") == 1 ? " card" : " cards") + " in hand</color></size>";
            if (name.text != label)
            {
                name.text = label;
                // the plate hugs the words: centred under yours, from the left end under the opponent's
                float w = name.preferredWidth + 34;
                var r = name.rectTransform;
                plate.rectTransform.sizeDelta = new Vector2(w, 34);
                plate.rectTransform.anchoredPosition = plateCentred ? r.anchoredPosition
                    : new Vector2(r.anchoredPosition.x - r.sizeDelta.x / 2 + w / 2 - 17, r.anchoredPosition.y);
            }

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
                    var gem = UIKit.Panel("Gem", manaRow, Color.white, MenuKit.Mana(ManaLetter(pr.Name)));
                    gem.raycastTarget = false;
                    gem.rectTransform.Place(x, 0, 22, 22);
                    var n = UIKit.Label("N", manaRow, ((int)pr.Value).ToString(), 17, Theme.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
                    n.rectTransform.Place(x + 28, 0, 28, 24);
                    MenuKit.Shadowed(n, 0.95f);
                    x += 54;
                }
            }
        }

        /// <summary>Shows the last player data again (after SetOut).</summary>
        public void Reapply() { if (data != null) { Apply(data); ShowPiles(); } }

        /// <summary>The library, graveyard and exile as they lie on the table: the game's own, less the cards still on
        /// their way there. Called once the cards leaving the table are known, so a pile never shows one early.</summary>
        public void ShowPiles()
        {
            if (data == null) return;
            var z = (JObject)data["zoneSizes"];
            var zones = data["zones"] as JObject;
            // cards on their way to the library from the opening hand count once they arrive (9.11)
            library.Apply(Mathf.Max(0, z.Value<int>("library") - LibraryLag), null);
            Pile(grave, z.Value<int>("graveyard"), zones != null ? zones["Graveyard"] as JArray : null);
            Pile(exile, z.Value<int>("exile"), zones != null ? zones["Exile"] as JArray : null);
        }

        void Pile(ZonePile pile, int size, JArray cards)
        {
            JObject top = null;
            int coming = 0;
            if (cards != null)
                foreach (var c in cards.OfType<JObject>())
                    if (OnItsWay != null && OnItsWay(c.Value<int?>("id") ?? -1)) coming++;
                    else top = c;                   // the last one put there
            pile.Apply(Mathf.Max(0, size - coming), top, size);
        }

        /// <summary>A player out of the game: their name dims and says so.</summary>
        public void SetOut(bool on)
        {
            if (on == isOut) return;
            isOut = on;
            name.color = on ? Theme.TextDim : (isYou ? Theme.Aether : Theme.Ember);
            name.text = "";        // written again (with "out") by the next Apply
        }
        bool isOut;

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
    /// <summary>A pile of cards lying on the table in a player's corner, in 3D: the library (face down) or the
    /// graveyard or exile (the top card face up). It is a real stack, as high as its cards are many, so the
    /// table camera sees its edges; its shadow falls on the table. It carries a count, says its name on hover;
    /// a graveyard or exile opens its list when clicked and shows its top card on hover.</summary>
    public class ZonePile
    {
        public const float W = 84, H = 117;
        /// <summary>How high a card stands (layout units): 60 cards make a deck a fifth as high as a card is long.</summary>
        const float PerCard = 0.38f, MaxHeight = 40f, SliceStep = 1.25f;
        public readonly RectTransform Root;
        readonly string zone;
        readonly RectTransform top, slices;
        readonly Image slot, icon, backTop, shadow, contact;
        readonly RectTransform faceBox;
        readonly RawImage face;
        readonly Text count, label;
        readonly GameObject badge;
        readonly List<Image> sliceImages = new List<Image>();
        JObject topCard;
        string faceKey;
        int shownCount = -1, listed = -1;
        bool hovered;

        /// <summary>This pile's size (W x H times the layout's scale) and how much higher each card makes it.</summary>
        readonly float w, h, s;

        /// <summary>Shows a sleeve (Profile, Customization) on the library's top card.</summary>
        public void UseSleeve(string id)
        {
            if (backTop == null) return;
            Color tint;
            backTop.sprite = ArtSlots.SleeveSprite(id, out tint);
            backTop.preserveAspect = true;
            backTop.color = tint;
        }

        /// <summary>How far the pile is turned on the table (a player seated on your left or right).</summary>
        readonly float angle;

        public ZonePile(RectTransform table, RectTransform shadows, string zone, Vector2 at, float scale, Action onClick, Action<JObject, bool> onHoverTop,
                        float angle = 0f)
        {
            this.angle = angle;
            s = scale;
            w = W * scale;
            h = H * scale;
            this.zone = zone;
            bool lib = zone == "Library";
            Root = UIKit.Rect(zone + "Pile", table);
            Root.Place(at.x, at.y, w, h);

            // its shadow on the table, cast by the light like the cards'
            shadow = UIKit.Rect(zone + "PileShadow", shadows).gameObject.AddComponent<Image>();
            shadow.sprite = TableView.ShadowSprite;
            shadow.type = Image.Type.Sliced;
            shadow.raycastTarget = false;
            shadow.color = new Color(0, 0, 0, 0.5f);
            shadow.rectTransform.Place(at.x, at.y, w + 18, h + 18);
            // and the dark line where it meets the table, so it sits on it rather than above it
            contact = UIKit.Rect(zone + "PileContact", shadows).gameObject.AddComponent<Image>();
            contact.sprite = TableView.ShadowSprite;
            contact.type = Image.Type.Sliced;
            contact.raycastTarget = false;
            contact.color = new Color(0, 0, 0, 0.9f);
            contact.rectTransform.Place(at.x, at.y, w + 10, h + 10);

            // where the pile goes, faint while it is empty
            slot = UIKit.Sliced("Slot", Root, "panel_soft", new Color(0.55f, 0.62f, 0.9f, 0.14f));
            slot.pixelsPerUnitMultiplier = 2.4f;
            slot.rectTransform.Fill();
            icon = UIKit.Icon("Icon", Root, lib ? "library" : zone == "Graveyard" ? "graveyard" : "exile", new Color(0.8f, 0.84f, 1f, 0.4f), 34);
            icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            icon.rectTransform.anchoredPosition = Vector2.zero;

            // the body: thin slices of card edge stacked up toward the camera (filled in by Apply)
            slices = UIKit.Rect("Edges", Root).Fill();

            // the top face rides on top of the stack
            top = UIKit.Rect("Top", Root).Fill();
            if (lib)
            {
                backTop = UIKit.Panel("Back", top, Color.white, Theme.CardBack);
                backTop.rectTransform.Fill();
            }
            else
            {
                // the top card, cut to a card's round corners
                var box = UIKit.Sliced("Card", top, "panel_soft", Color.white);
                box.pixelsPerUnitMultiplier = 2.4f;
                box.rectTransform.Fill();
                box.gameObject.AddComponent<Mask>().showMaskGraphic = false;
                faceBox = box.rectTransform;
                face = UIKit.Rect("Art", faceBox).gameObject.AddComponent<RawImage>();
                face.rectTransform.Fill();
                if (zone == "Exile")
                {
                    // exile: a cold violet light over the card
                    face.color = new Color(0.82f, 0.86f, 1f, 1f);
                    var veil = UIKit.Panel("Veil", faceBox, new Color(0.45f, 0.35f, 0.9f, 0.2f));
                    veil.rectTransform.Fill();
                }
            }

            // the count, on a small plate over the bottom edge of the top card
            var plate = UIKit.Sliced("Count", top, "pill", new Color32(14, 16, 32, 235));
            plate.rectTransform.anchorMin = plate.rectTransform.anchorMax = new Vector2(0.5f, 0f);
            plate.rectTransform.sizeDelta = new Vector2(46, 26);
            plate.rectTransform.anchoredPosition = new Vector2(0, 2);
            badge = plate.gameObject;
            count = UIKit.Title("N", plate.transform, "", 17, Theme.Text);
            count.rectTransform.Fill();

            // its name, shown while the pointer is on it
            label = UIKit.Label("Name", top, zone, 16, Theme.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            label.rectTransform.anchorMin = label.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            label.rectTransform.sizeDelta = new Vector2(160, 24);
            label.rectTransform.anchoredPosition = new Vector2(0, 16);
            MenuKit.Shadowed(label, 0.95f);
            label.gameObject.SetActive(false);

            if (angle != 0f)
            {
                // a turned pile: the pile, its shadow and its count turn with the seat; the words stay level
                Root.localEulerAngles = new Vector3(0, 0, angle);
                shadow.rectTransform.localEulerAngles = new Vector3(0, 0, angle);
                contact.rectTransform.localEulerAngles = new Vector3(0, 0, angle);
                count.rectTransform.localEulerAngles = new Vector3(0, 0, -angle);
                label.rectTransform.localEulerAngles = new Vector3(0, 0, -angle);
            }
            foreach (var g in Root.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;
            // one invisible face on top catches the pointer for the whole pile
            var hit = UIKit.Panel("Hit", top, new Color(0, 0, 0, 0));
            hit.rectTransform.Fill();
            hit.raycastTarget = true;
            if (onClick != null)
            {
                var b = hit.gameObject.AddComponent<Button>();
                b.transition = Selectable.Transition.None;
                b.onClick.AddListener(() => { if (listed > 0) onClick(); });
            }
            hit.gameObject.AddComponent<HoverRelay>().OnHover = on =>
            {
                hovered = on;
                label.gameObject.SetActive(on);
                label.text = zone + "  ·  " + Mathf.Max(0, listed);
                Lay();
                if (onHoverTop != null) onHoverTop(topCard, on && topCard != null);
            };
        }

        /// <param name="n">How many cards lie there now, to look at.</param>
        /// <param name="list">How many the game counts there: more while some are still on their way. The pile can be
        /// opened for all of them (-1: the same).</param>
        public void Apply(int n, JObject card, int list = -1)
        {
            topCard = card;
            if (list < n) list = n;
            if (n != shownCount || list != listed)
            {
                shownCount = n;
                listed = list;
                if (hovered) label.text = zone + "  ·  " + listed;
                count.text = n.ToString();
                badge.SetActive(n > 0);
                if (faceBox != null) faceBox.gameObject.SetActive(n > 0);
                slot.gameObject.SetActive(n == 0);
                icon.gameObject.SetActive(n == 0);
                top.gameObject.SetActive(listed > 0);     // it catches the pointer as soon as there is a list to open
                shadow.gameObject.SetActive(n > 0);
                contact.gameObject.SetActive(n > 0);
                Lay();
            }
            if (face == null) return;
            // the top card's picture (a face-down card in exile shows its back)
            bool hidden = card == null || card.Value<bool?>("hidden") == true || card.Value<bool?>("faceDown") == true;
            string key = card == null ? "" : hidden ? "back" : card.Value<string>("name") + "|" + CardImages.SetOf(card, "setCode");
            if (key == faceKey) return;
            faceKey = key;
            if (card == null) return;
            face.texture = Skin.Texture("UI/cardback");
            if (hidden || CardImages.Instance == null) return;
            CardImages.Instance.Request(card.Value<string>("name"), CardImages.SetOf(card, "setCode"), tex =>
            {
                if (face == null || faceKey != key) return;
                face.texture = tex;
            }, "normal", false, card.Value<bool?>("token") == true);
        }

        /// <summary>Builds the stack as high as the pile's cards (a little higher while the pointer is on it,
        /// as if picked up) and moves the top face and the shadow to match.</summary>
        void Lay()
        {
            int n = Mathf.Max(0, shownCount);
            float height = n == 0 ? 0f : Mathf.Min(MaxHeight * s, 1.5f + n * PerCard * s);
            int want = Mathf.CeilToInt(height / SliceStep);
            bool lib = zone == "Library";
            while (sliceImages.Count < want)
            {
                int i = sliceImages.Count;
                // card edges: paper white with fine darker lines; a library's backs make its edges darker
                var c = lib ? (i % 2 == 0 ? new Color32(70, 52, 40, 255) : new Color32(150, 140, 128, 255))
                            : (i % 2 == 0 ? new Color32(205, 200, 190, 255) : new Color32(150, 146, 140, 255));
                if (i == 0) c = new Color32(24, 22, 26, 255);        // the bottom card, in the table's shade
                var img = UIKit.Sliced("Edge" + i, slices, "panel_soft", c);
                img.pixelsPerUnitMultiplier = 2.4f;
                img.raycastTarget = false;
                img.rectTransform.Fill();
                sliceImages.Add(img);
            }
            for (int i = 0; i < sliceImages.Count; i++)
            {
                var img = sliceImages[i];
                img.gameObject.SetActive(i < want);
                var lp = img.rectTransform.localPosition;
                img.rectTransform.localPosition = new Vector3(lp.x, lp.y, -i * SliceStep);
            }
            float lift = hovered && n > 0 ? 6f * s : 0f;
            var tp = top.localPosition;
            top.localPosition = new Vector3(tp.x, tp.y, -(height + lift));
            // the cast shadow runs from the foot of the stack to where the light throws its top, so it
            // touches the pile instead of floating beside it
            var home = Root.anchoredPosition;
            var off = TableView.ShadowOffset((height + lift) / TableView.UnitsPerMetre) - TableView.ShadowOffset(0f);
            var srt = shadow.rectTransform;
            srt.anchoredPosition = home + off / 2f;
            var own = Board.TurnVector(off, -angle);      // the shadow's reach along the pile's own sides
            srt.sizeDelta = new Vector2(w + 14 + Mathf.Abs(own.x), h + 14 + Mathf.Abs(own.y));
        }
    }

    public class HoverRelay : MonoBehaviour, UnityEngine.EventSystems.IPointerEnterHandler, UnityEngine.EventSystems.IPointerExitHandler
    {
        public Action<bool> OnHover;
        public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData e) { if (OnHover != null) OnHover(true); }
        public void OnPointerExit(UnityEngine.EventSystems.PointerEventData e) { if (OnHover != null) OnHover(false); }
    }
}
