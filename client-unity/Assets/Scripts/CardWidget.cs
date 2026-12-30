// Battle for the Planes - one card on the table. Glides to its target position, turns when tapped,
// glows when it can be played or chosen, and shows a large preview on hover.
// It has two looks. In hand (and wherever the whole card matters) it is the card itself. On the
// battlefield it becomes a board piece (see Pieces.cs): the art in a brass frame with a name plate,
// a power/toughness badge, and chips for counters, tapped and "there are four of these".
// On the table (TableView) a card can be lifted toward the camera: it tilts to face the player and
// its soft shadow slides away from the playmat's sun, so it reads as a real card above the board.
// The board can take a drag that starts on a card (a card from your hand to the table, or the line from a
// blocker to an attacker), and can make a card lunge at something and come back (combat damage).
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Planes
{
    public class CardWidget : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler,
                              IPointerDownHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public int Id;
        public JObject Data;
        public System.Action<CardWidget> Clicked;
        public System.Action<CardWidget, bool> Hovered;
        /// <summary>A drag starts on this card: return true if the board takes it (then Dragged and DragEnded follow).</summary>
        public System.Func<CardWidget, PointerEventData, bool> DragBegan;
        public System.Action<CardWidget, PointerEventData> Dragged, DragEnded;

        public Vector2 TargetPos;
        public Vector2 TargetSize;
        public float TargetRotation;
        public int TargetOrder;
        /// <summary>Height above the table in metres (0 = lying on it; hand cards hover about 1 m up).</summary>
        public float TargetLift;
        /// <summary>Extra lift while the pointer is over the card.</summary>
        public float HoverLift = 0.25f;
        /// <summary>Come in front of the neighbours while the pointer is over it (off for the pieces inside a stack).</summary>
        public bool RaiseOnHover = true;
        /// <summary>Which way this piece faces its enemy: 1 = up the table (your pieces), -1 = down it (the opponent's).
        /// The attack and block marks sit on that edge.</summary>
        public float Facing = 1f;
        /// <summary>Drawn darker: it can't do what the game is asking for now (attack, block).</summary>
        public bool Dimmed;

        /// <summary>Shows a small "Zz" over it: a creature that can't attack yet (summoning sick).</summary>
        public bool Sleeping
        {
            set
            {
                if (value && sleepMark == null)
                {
                    sleepMark = UIKit.Title("Sleeping", transform, "Zz", 26, new Color32(190, 215, 255, 255));
                    sleepMark.raycastTarget = false;
                    var sh = sleepMark.gameObject.AddComponent<Outline>();
                    sh.effectColor = new Color(0.02f, 0.04f, 0.12f, 0.95f);
                    sh.effectDistance = new Vector2(1.6f, -1.6f);
                    var r = sleepMark.rectTransform;
                    r.anchorMin = r.anchorMax = new Vector2(1f, 1f);
                    r.sizeDelta = new Vector2(60, 34);
                    r.anchoredPosition = new Vector2(-14, -4);
                }
                if (sleepMark != null && sleepMark.gameObject.activeSelf != value)
                {
                    sleepMark.gameObject.SetActive(value);
                    if (value) sleepMark.transform.SetAsLastSibling();
                }
            }
        }
        Text sleepMark;
        /// <summary>Not drawn at all (its enlarged copy is showing instead), though it still feels the pointer.</summary>
        public bool Hidden;
        /// <summary>Out of sight for now: the opening hand shows this card itself. Lifted, it is there at once at full
        /// strength, in the very frame that view lets go of it, so the card is never missing between the two (9.12).</summary>
        public bool Veiled
        {
            get { return veiled; }
            set
            {
                if (veiled == value) return;
                veiled = value;
                veilFade = value ? 0f : 1f;
                if (group != null) group.alpha = value || Hidden ? 0f : Dimmed && Kind == PieceKind.Card ? 0.5f : 1f;
            }
        }
        bool veiled;
        float veilFade = 1f;
        /// <summary>Sits exactly on TargetPos instead of gliding there (it is under the pointer, being dragged).</summary>
        public bool Follow;
        /// <summary>The game took it off the table while blows by it or at it were still to land: it leaves (see Depart)
        /// once the last of them has landed and it has recoiled, never before (9.12).</summary>
        public bool DestroyWhenStill;
        /// <summary>Where it goes when it leaves after its swing (a pile on the table), and whether it is a token
        /// (it dissipates where it is).</summary>
        public Vector2? LeaveToward;
        public bool LeaveAsToken;
        /// <summary>Blows on their way to this card (an attacker swinging at it): a card that dies waits for them
        /// before it leaves, so the blow that kills it still lands on it.</summary>
        public int PendingContacts;
        /// <summary>Its place in the fight, kept from the moment a blow by it or at it is on its way until that blow has
        /// landed and the recoil is over, though the game has already sent it home: a blocker stays at the
        /// intercept until the contact (9.12).</summary>
        public Vector2? Held { get; private set; }
        float heldRotation, heldLift;
        /// <summary>The permanent this one is attached to (an aura, an equipment): it stays with it while that is held.</summary>
        public CardWidget Host;
        /// <summary>It goes with this card, which is still fighting (an aura on a creature that dies in this clash).</summary>
        public CardWidget LeaveWith;
        /// <summary>When it is free of the blows planned so far, its own and those at it (Time.time).</summary>
        public float BusyUntil;
        /// <summary>The game no longer has it on the table, but its last blows are still playing out (it dies in this
        /// clash): it stays drawn above its neighbours until it has gone to its pile (9.11).</summary>
        public bool Leaving;
        /// <summary>It has left the game's table and is only fading away (see Depart): it takes no pointer.</summary>
        public bool Departing { get { return departAt >= 0; } }
        /// <summary>How strongly it still shows while it leaves (1 = whole): what belongs to it fades with it.</summary>
        public float Presence { get { return departAt < 0 ? 1f : group.alpha; } }
        /// <summary>It has all but reached the pile it went to: the pile may show it now, and never both do (9.12).</summary>
        public bool Arrived { get { return departAt >= 0 && Time.time - departAt >= departSeconds * (Settings.ReducedMotion ? 0.5f : 0.85f); } }

        RectTransform rt;
        CanvasGroup group;
        bool dragging, dragged;
        Vector2 glidePos;
        Color? highlight;
        // the lunge at a target (combat damage): when it starts, where it goes, what happens when it lands
        float lungeStart = -1f;
        Vector2 lungeTo;
        bool lungeLanded;
        System.Action lungeImpact;
        const float LungeWind = 0.16f, LungeHit = 0.30f, LungeEnd = 0.64f;
        /// <summary>Blows at other things that come while it is already swinging (trample through a blocker, two
        /// blockers, a later damage step): each gets a swing of its own at its own place, one after the other.</summary>
        class Swing { public Vector2 At; public float Start; public System.Action Impact; public string Step; }
        readonly List<Swing> nextLunges = new List<Swing>();
        /// <summary>How long after a lunge starts its blow lands, and how long the recoil from it takes.</summary>
        public const float LungeContact = LungeHit, Recoil = LungeEnd - LungeHit;
        // the recoil of a card that was hit where it stood
        float struckAt = -10f, stayUntil;
        Vector2 struckWay;
        Image frame;
        RawImage art;
        Image back;
        Image glow, bloom;
        Text nameText, costText, typeText, ptText, badgeText;
        Image badge;
        string artKey;
        bool hasArt;
        float spawnTime;
        bool placed, hovered;
        float lift, rotation;
        int siblingBefore = -1;
        Image shadow;
        /// <summary>Shrinks the rounded-corner art so a card's corners look like a real card's.</summary>
        const float CornerScale = 3f;
        Color tint = Color.white, glowColor = Color.white;

        /// <summary>The look right now: Card is the whole card, anything else a board piece.</summary>
        public PieceKind Kind { get; private set; }
        RectTransform cardFace, pieceFace;
        Pieces.Shape shape;
        string shapeArt;
        Image pGlow, pBase, pMask, pPlate, pRim, pBadge, pTap, pCounter, pStack, pAttack, pBlock;
        bool selectable, chosen, actionable, attacking, blocking;
        Color? targeted;
        RawImage pArt, pArtCap, pArtCrown, pCostPatch;
        /// <summary>How many mana symbols the card's cost has (a tile covers them over).</summary>
        int tileCostSymbols, tileCostWide;
        Text pName, pSub, pNoArt, pBadgeText, pCounterText, pStackText;
        readonly Image[] pGems = new Image[3];
        string pieceArtKey;
        bool hasPieceArt, tapped;
        Color plateTint = Color.white;
        float shade = 1f, shadeShown = -1f;
        /// <summary>How dark a tapped piece is drawn (1 = as bright as an untapped one).</summary>
        const float TappedShade = 0.52f;
        /// <summary>How dark a piece is drawn while it can't do what the game is asking (attack, block).</summary>
        const float DimShade = 0.36f;
        /// <summary>How far an attacker rears up toward its enemy, in degrees. It is sprung: when the attack
        /// is declared the card rocks past this angle and settles back to it. The same moment gives the
        /// card a push sideways (sway), so it swings into its attacking tilt (Board.AttackLean) and back.</summary>
        const float AttackTilt = 11f;
        bool charging;
        float lean, leanSpeed, sway, swaySpeed;

        /// <summary>Creates a card. Pass <paramref name="shadows"/> (a layer drawn beneath the cards) to give it a
        /// contact shadow on the table.</summary>
        public static CardWidget Create(Transform parent, int id, Transform shadows = null)
        {
            var rt = UIKit.Rect("Card " + id, parent);
            var w = rt.gameObject.AddComponent<CardWidget>();
            w.Id = id;
            w.Build();
            if (shadows != null)
            {
                w.shadow = UIKit.Rect("Shadow " + id, shadows).gameObject.AddComponent<Image>();
                w.shadow.sprite = TableView.ShadowSprite;
                w.shadow.type = Image.Type.Sliced;
                w.shadow.raycastTarget = false;
                w.shadow.color = new Color(0, 0, 0, 0);
                w.shadow.gameObject.layer = shadows.gameObject.layer;
            }
            if (parent.gameObject.layer == TableView.CardLayer) TableView.SetLayer(w.gameObject);
            return w;
        }

        void OnDestroy()
        {
            if (shadow != null) Destroy(shadow.gameObject);
            // a blow in mid-swing still lands, so the life it takes is not held back for ever
            if (lungeStart >= 0 && !lungeLanded && lungeImpact != null) lungeImpact();
            foreach (var n in nextLunges) if (n.Impact != null) n.Impact();
            nextLunges.Clear();
        }

        void OnDisable()
        {
            if (shadow != null) shadow.enabled = false;
        }

        void OnEnable()
        {
            if (shadow != null) shadow.enabled = true;
        }

        void Build()
        {
            rt = (RectTransform)transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            group = gameObject.AddComponent<CanvasGroup>();
            // the card body: a rounded rectangle in the card's color
            frame = gameObject.AddComponent<Image>();
            frame.sprite = Skin.Sprite("panel_soft");
            frame.type = Image.Type.Sliced;
            frame.pixelsPerUnitMultiplier = CornerScale;
            frame.color = new Color32(40, 40, 50, 255);

            // a card you can play right now: a crisp, bright cyan line hugging its edge with a soft blue bloom
            // around it (instead of the soft halo below)
            float outset;
            bloom = UIKit.Panel("Playable", transform, Color.white, PlayableEdge(HandEdge, out outset));
            bloom.type = Image.Type.Sliced;
            bloom.pixelsPerUnitMultiplier = EdgeDetail;
            bloom.raycastTarget = false;
            bloom.rectTransform.Fill(-outset);
            bloom.gameObject.SetActive(false);
            // a soft halo around the card when it can be chosen, attacks, blocks...
            glow = UIKit.Sliced("Glow", transform, "frame_glow", Theme.Aether);
            glow.raycastTarget = false;
            glow.rectTransform.Fill(-24);
            glow.gameObject.SetActive(false);

            // everything that belongs to the whole-card look sits in one container
            cardFace = UIKit.Rect("CardFace", transform).Fill();
            var face = cardFace.transform;

            // the picture, cut to the card's rounded corners
            var window = UIKit.Sliced("ArtWindow", face, "panel_soft", Color.white);
            window.pixelsPerUnitMultiplier = CornerScale * 1.15f;
            window.raycastTarget = false;
            window.rectTransform.Fill(2.5f);
            window.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            art = UIKit.Rect("Art", window.transform).gameObject.AddComponent<RawImage>();
            art.rectTransform.Fill();
            art.raycastTarget = false;
            art.enabled = false;

            nameText = UIKit.Label("Name", face, "", 13, Color.black, TextAnchor.UpperLeft, FontStyle.Bold);
            nameText.rectTransform.Fill(6);
            costText = UIKit.Label("Cost", face, "", 12, Color.black, TextAnchor.UpperRight);
            costText.rectTransform.Fill(6);
            costText.rectTransform.offsetMax = new Vector2(-6, -22);
            costText.rectTransform.offsetMin = new Vector2(6, 6);
            typeText = UIKit.Label("Type", face, "", 11, new Color(0, 0, 0, 0.8f), TextAnchor.MiddleLeft);
            typeText.rectTransform.Fill(6);

            ptText = UIKit.Label("PT", face, "", 20, Color.white, TextAnchor.LowerRight, FontStyle.Bold);
            ptText.rectTransform.Fill(6);
            ptText.gameObject.AddComponent<Outline>().effectColor = Color.black;

            badge = UIKit.Panel("Badge", face, new Color(0.1f, 0.1f, 0.2f, 0.9f), Theme.Round);
            badge.rectTransform.anchorMin = badge.rectTransform.anchorMax = new Vector2(0, 1);
            badge.rectTransform.sizeDelta = new Vector2(34, 34);
            badge.rectTransform.anchoredPosition = new Vector2(14, -14);
            badge.raycastTarget = false;
            badgeText = UIKit.Label("BadgeText", badge.transform, "", 14, Theme.Brass, TextAnchor.MiddleCenter, FontStyle.Bold);
            badgeText.rectTransform.Fill();
            badge.gameObject.SetActive(false);

            back = UIKit.Panel("Back", transform, Color.white, Theme.CardBack);
            back.rectTransform.Fill();
            back.raycastTarget = false;
            back.gameObject.SetActive(false);

            spawnTime = Time.time;
        }

        /// <summary>Shows a card. <paramref name="kind"/> picks the look (the whole card, or a board piece);
        /// <paramref name="stack"/> is how many identical permanents this one stands for (2 or more shows a count).</summary>
        public void Apply(JObject card, PieceKind kind = PieceKind.Card, int stack = 0)
        {
            Data = card;
            appliedStack = stack;
            bool hidden = card.Value<bool?>("hidden") ?? false;
            if (hidden) kind = PieceKind.Card;
            SetKind(kind);
            back.gameObject.SetActive(hidden);
            tapped = card.Value<bool?>("tapped") == true;
            flyingNow = !hidden && card.Value<bool?>("flying") == true && card.Value<string>("zone") == "Battlefield";
            bool charge = !hidden && card.Value<bool?>("attacking") == true;
            if (charge && !charging)
            {
                // declared this moment: a push into the lean and into the tilt, and a ring of light bursts out
                // (reduced motion: the ring alone)
                if (!Settings.ReducedMotion) { leanSpeed += 70f; swaySpeed -= 85f; }
                Burst(Facing >= 0 ? BattleFx.Gold : Theme.Danger);
            }
            charging = charge;
            bool block = !hidden && card.Value<bool?>("blocking") == true;
            if (block && !blocking && placed) Burst(BlockBlue);
            if (hidden)
            {
                glow.gameObject.SetActive(false);
                bloom.gameObject.SetActive(false);
                return;
            }
            tint = Playmats.Current.CardTint;

            selectable = card.Value<bool?>("selectable") == true;
            chosen = card.Value<bool?>("chosen") == true;
            actionable = card.Value<bool?>("actionable") == true;
            attacking = card.Value<bool?>("attacking") == true;
            blocking = card.Value<bool?>("blocking") == true;
            RefreshGlow();

            if (kind == PieceKind.Card) ApplyCard(card);
            else ApplyPiece(card, stack);
        }

        public static readonly Color BlockBlue = new Color32(110, 170, 255, 255);
        /// <summary>The loud glow of a card you can play right now: a bright, saturated electric blue.</summary>
        public static readonly Color PlayableBlue = new Color32(40, 150, 255, 255);
        static readonly Color PlayableCore = new Color32(150, 225, 255, 255);
        /// <summary>Lit only because it can be played (nothing louder is going on): the playable glow.</summary>
        bool playable;

        /// <summary>The shape of a playable card's edge light, in layout units: the corner radius just outside
        /// the card, the bright line's width and how far the soft bloom reaches past it.</summary>
        public struct Edge { public float Radius, Line, Bloom; }
        public static readonly Edge HandEdge = new Edge { Radius = 6.5f, Line = 3.2f, Bloom = 18f };
        /// <summary>The edge light is drawn at this many pixels per layout unit, so the line stays crisp.</summary>
        public const float EdgeDetail = 3f;
        static readonly Dictionary<Edge, Sprite> edges = new Dictionary<Edge, Sprite>();

        /// <summary>A 9-sliced picture of a playable card's light, drawn in code: a crisp line in pale cyan
        /// with a bright blue rim, and a soft blue bloom fading out around it. Put it on an Image with
        /// pixelsPerUnitMultiplier = EdgeDetail and Fill(-outset) on the card, and the line hugs the card.</summary>
        public static Sprite PlayableEdge(Edge e, out float outset)
        {
            outset = e.Bloom + e.Line + 0.4f;
            if (edges.TryGetValue(e, out var cached)) return cached;
            float k = EdgeDetail;
            float margin = e.Bloom * k, line = e.Line * k, radius = (e.Radius + e.Line) * k;
            int border = Mathf.CeilToInt(margin + radius + 2), size = border * 2 + 4;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            Color core = new Color32(205, 245, 255, 255), rim = new Color32(70, 195, 255, 255), haze = new Color32(35, 140, 255, 255);
            var px = new Color[size * size];
            float lo = margin, hi = size - margin;          // the outer edge of the bright line
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                // signed distance to the line's outer edge (a rounded rectangle): > 0 outside
                float qx = Mathf.Abs(x + 0.5f - size / 2f) - (hi - lo) / 2f + radius;
                float qy = Mathf.Abs(y + 0.5f - size / 2f) - (hi - lo) / 2f + radius;
                float d = new Vector2(Mathf.Max(qx, 0), Mathf.Max(qy, 0)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0) - radius;
                // the line: from d = -line to d = 0, smooth at both sides; palest in its middle
                float inLine = Mathf.Clamp01(0.5f - d) * Mathf.Clamp01(d + line + 0.5f);
                float mid = 1f - Mathf.Abs((d + line / 2f) / (line / 2f));
                Color lineColor = Color.Lerp(rim, core, Mathf.Clamp01(mid * 1.4f));
                // the bloom: outside the line, strong next to it and gone by the edge of the picture
                float t = Mathf.Clamp01(d / margin);
                float bloomA = d > 0 ? Mathf.Pow(1f - t, 1.8f) : 0f;
                float a = Mathf.Max(inLine, bloomA);
                Color c = a <= 0f ? haze : Color.Lerp(Color.Lerp(rim, haze, t), lineColor, inLine / Mathf.Max(a, 0.001f));
                c.a = a;
                px[y * size + x] = c;
            }
            tex.SetPixels(px);
            tex.Apply();
            var s = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect,
                new Vector4(border, border, border, border));
            edges[e] = s;
            return s;
        }

        /// <summary>Glow: white = chosen, the board's own highlight (a blocker whose line is out, a card dragged
        /// onto the table), the arrow's color = a spell or ability on the stack targets it, gold / red =
        /// your attacker / theirs, blue = blocking, amber = you can choose it right now, bright pulsing blue with
        /// an outer bloom = you can play or activate it (or attack or block with it).</summary>
        void RefreshGlow()
        {
            bool hidden = back.gameObject.activeSelf;
            bool lit = !hidden && (selectable || chosen || actionable || attacking || blocking || targeted != null || highlight != null);
            glowColor = chosen ? Color.white : highlight != null ? highlight.Value : targeted != null ? targeted.Value
                      : attacking ? (Facing >= 0 ? BattleFx.Gold : Theme.Danger)
                      : blocking ? BlockBlue : selectable ? Theme.Ember : PlayableCore;
            playable = lit && actionable && !chosen && highlight == null && targeted == null && !attacking && !blocking && !selectable;
            glow.gameObject.SetActive(lit && !playable && Kind == PieceKind.Card);
            bloom.gameObject.SetActive(playable && Kind == PieceKind.Card);
            if (pGlow != null) pGlow.gameObject.SetActive(lit && Kind != PieceKind.Card);
        }

        /// <summary>Marks the card as the target of something on the stack (null = not targeted).</summary>
        public void SetTargeted(Color? color)
        {
            if (targeted == color) return;
            targeted = color;
            RefreshGlow();
        }

        /// <summary>A glow the board asks for (null = none), over the card's own.</summary>
        public void SetHighlight(Color? color)
        {
            if (highlight == color) return;
            highlight = color;
            RefreshGlow();
        }

        /// <summary>A ring of light bursts out of the card's edge (it was just chosen as an attacker or blocker).</summary>
        public void Burst(Color color)
        {
            if (Kind != PieceKind.Card && pGlow != null)
                BattleFx.Ring(pieceFace, pGlow.sprite, false, color, -Pieces.SoftPad * 0.6f, 34f, 0.55f);
            else
                BattleFx.Ring(transform, Skin.Sprite("frame_glow"), true, color, -14f, 40f, 0.55f);
        }

        /// <summary>Makes the card lunge at <paramref name="target"/> (in the table's units), starting at
        /// <paramref name="start"/> (Time.time): it rears back and rises, dashes most of the way there, calls
        /// <paramref name="onImpact"/> as it lands, and glides back to its place. Returns when the blow will land.
        /// While it is already swinging the blow lands with that swing (the same place, see Joins) or gets a swing
        /// of its own after it.</summary>
        public float Lunge(Vector2 target, float start, System.Action onImpact, string step = null)
        {
            if (Joins(target, step))
            {
                // already swinging at the same place: this blow lands with that one
                var first = lungeImpact;
                lungeImpact = () => { if (first != null) first(); if (onImpact != null) onImpact(); };
                return lungeStart + LungeHit;
            }
            var swing = new Swing { At = target, Start = Mathf.Max(start, FreeAt), Impact = onImpact, Step = step };
            if (lungeStart >= 0) nextLunges.Add(swing);
            else Begin(swing);
            return swing.Start + LungeHit;
        }

        string lungeStep;

        /// <summary>A blow at <paramref name="target"/> would land together with the swing under way: the same place, not
        /// landed yet, and not a later damage step (first strike, then regular damage: a swing each).</summary>
        public bool Joins(Vector2 target, string step)
        {
            return lungeStart >= 0 && !lungeLanded && (target - lungeTo).sqrMagnitude <= SameTarget * SameTarget
                   && (step == null || lungeStep == null || step == lungeStep);
        }

        /// <summary>When the swing under way lands (Time.time).</summary>
        public float ContactAt { get { return lungeStart + LungeHit; } }

        /// <summary>When its own swings, under way and waiting, are over (Time.time).</summary>
        public float FreeAt
        {
            get { return nextLunges.Count > 0 ? nextLunges[nextLunges.Count - 1].Start + LungeEnd : lungeStart >= 0 ? lungeStart + LungeEnd : 0f; }
        }

        public bool Lunging { get { return lungeStart >= 0; } }

        /// <summary>The pointer is on it now.</summary>
        public bool IsHovered { get { return hovered; } }

        /// <summary>Two targets closer than this (table units) are the same place: one swing hits both.</summary>
        const float SameTarget = 40f;

        /// <summary>Where it stands now, by the fight if it is held there, else by the game.</summary>
        public Vector2 Place
        {
            get
            {
                if (Held != null) return Held.Value;
                return Host != null && Host.Held != null ? TargetPos + (Host.Held.Value - Host.TargetPos) : TargetPos;
            }
        }

        /// <summary>A blow by it or at it is planned: it keeps its place until <paramref name="until"/> at least.</summary>
        public void Hold(float until)
        {
            BusyUntil = Mathf.Max(BusyUntil, until);
            if (Held != null) return;
            Held = Place;
            heldRotation = TargetRotation;
            heldLift = TargetLift;
        }

        /// <summary>Part of a fight that is still playing out: blows by it or at it to come, or its recoil.</summary>
        public bool InFight { get { return Lunging || PendingContacts > 0 || Held != null; } }

        /// <summary>Blows at it are still on their way (bounded, in case one never lands).</summary>
        bool Awaiting { get { return PendingContacts > 0 && Time.time <= BusyUntil + 0.6f; } }

        /// <summary>A blow from <paramref name="from"/> has landed on it where it stands: it is knocked back a little and
        /// settles. In a <paramref name="mutual"/> clash its recoil lasts as long as the other's, so if both die they
        /// leave together. Reduced motion: no recoil.</summary>
        public void Struck(Vector2 from, bool mutual)
        {
            if (Settings.ReducedMotion) return;
            stayUntil = Mathf.Max(stayUntil, Time.time + (mutual ? Recoil : 0.2f));
            if (Lunging) return;
            struckAt = Time.time;
            struckWay = (glidePos - from).normalized * 20f;
        }

        Vector2 StruckOffset()
        {
            float t = (Time.time - struckAt) / Recoil;
            if (t < 0f || t >= 1f || Settings.ReducedMotion) return Vector2.zero;
            float k = t < 0.18f ? t / 0.18f : 1f - (t - 0.18f) / 0.82f;
            return struckWay * (k * k * (3f - 2f * k));
        }

        /// <summary>Where the lunge has taken the card, and how much higher it is, right now.</summary>
        Vector2 LungeOffset(out float rise)
        {
            rise = 0;
            if (lungeStart < 0) return Vector2.zero;
            float t = Time.time - lungeStart;
            if (t < 0) return Vector2.zero;
            if (Settings.ReducedMotion)
            {
                // reduced motion: no travel; the blow still lands at the same moment, where it is aimed, and a card that
                // died in this clash has no recoil to wait for
                if (t >= LungeHit) Land();
                if (t >= (DestroyWhenStill ? LungeHit : LungeEnd)) EndLunge();
                return Vector2.zero;
            }
            Vector2 way = lungeTo - glidePos;
            // stop short of the target, a little more for a long way
            float reach = Mathf.Clamp01(1f - 70f / Mathf.Max(70f, way.magnitude)) * 0.95f, k;
            if (t < LungeWind)
            {
                float u = t / LungeWind;
                k = -0.07f * Mathf.Sin(u * Mathf.PI * 0.5f);
                rise = 0.55f * u;
            }
            else if (t < LungeHit)
            {
                float u = (t - LungeWind) / (LungeHit - LungeWind);
                k = Mathf.Lerp(-0.07f, reach, u * u);
                rise = Mathf.Lerp(0.55f, 0.1f, u);
            }
            else if (t < LungeEnd)
            {
                Land();
                float u = (t - LungeHit) / (LungeEnd - LungeHit), e = 1f - (1f - u) * (1f - u);
                k = Mathf.Lerp(reach, 0f, e);
                rise = 0.1f * (1f - e);
            }
            else
            {
                Land();
                EndLunge();
                return Vector2.zero;
            }
            return way * k;
        }

        /// <summary>This swing is over; the next one waiting begins.</summary>
        void EndLunge()
        {
            lungeStart = -1f;
            if (nextLunges.Count == 0) return;
            var next = nextLunges[0];
            nextLunges.RemoveAt(0);
            Begin(next);
        }

        void Begin(Swing swing)
        {
            // on time, unless the game stood still for a while
            lungeStart = Time.time - swing.Start > 0.1f ? Time.time : swing.Start;
            lungeTo = swing.At;
            lungeLanded = false;
            lungeImpact = swing.Impact;
            lungeStep = swing.Step;
        }

        /// <summary>Every blow it still has to land lands now, where it stands (reduced motion at the end of a game: the
        /// contact and the outcome settle together, at the cut, 9.11). A card that died then leaves (see Update).</summary>
        public void LandAllNow()
        {
            if (lungeStart < 0 && nextLunges.Count == 0) return;
            if (lungeStart >= 0) Land();
            foreach (var n in nextLunges) if (n.Impact != null) n.Impact();
            nextLunges.Clear();
            lungeStart = -1f;
        }

        /// <summary>The game has taken it off the table, though it still shows until its blows have landed: it is only a
        /// picture now, and takes no pointer (9.12).</summary>
        public void Retire()
        {
            Leaving = true;
            PassThrough = true;
            RaiseOnHover = false;
            hovered = false;
            Clicked = null;
            Hovered = null;
            DragBegan = null;
        }

        /// <summary>Lets go of its place in the fight, or of the table, once the last blow has landed and the recoil is over.</summary>
        void AfterBlows()
        {
            if (Lunging || Awaiting || Time.time < stayUntil) return;
            if (DestroyWhenStill)
            {
                if (LeaveWith == null || LeaveWith.Departing) Depart(LeaveToward, LeaveAsToken);
            }
            else if (Held != null && Time.time >= BusyUntil) Held = null;
        }

        // ---- leaving the table (death, sacrifice, exile, bounce...)
        float departAt = -1f;
        Vector2 departFrom, departTo;
        float departLift;
        bool departToken;
        float departSeconds = DepartTime;
        /// <summary>How long a card takes to leave the table: it sinks, fades and drifts toward where it went.</summary>
        public const float DepartTime = 0.22f;

        /// <summary>The card has left the table: it loses its height and fades over a moment, drifting part of the
        /// way toward <paramref name="toward"/> (its pile, on the table), or a token dissipates where it is. It takes no
        /// pointer meanwhile and is destroyed at the end. It is a picture only: the game no longer has it here.</summary>
        public void Depart(Vector2? toward, bool token)
        {
            if (departAt >= 0) return;
            departAt = Time.time;
            departFrom = placed ? rt.anchoredPosition : glidePos;     // from where it shows, so nothing jumps
            departTo = toward ?? departFrom;
            departLift = lift;
            departToken = token || toward == null;
            // a card goes all the way to its pile, a little longer for a long way; a token dissipates where it is
            // (reduced motion: a short drift toward the pile, as before)
            departSeconds = departToken || Settings.ReducedMotion ? DepartTime
                          : Mathf.Clamp(DepartTime + (departTo - departFrom).magnitude / 2600f, DepartTime, 0.42f);
            Retire();
            if (wing != null) wing.gameObject.SetActive(false);
        }

        void Land()
        {
            if (lungeLanded) return;
            lungeLanded = true;
            var hit = lungeImpact;
            lungeImpact = null;
            if (hit != null) hit();
        }

        void ApplyCard(JObject card)
        {
            string name = card.Value<string>("name") ?? "";
            frame.color = Theme.CardFrame(card.Value<string>("colors")) * tint;
            nameText.text = name;
            costText.text = FormatCost(card.Value<string>("manaCost"));
            typeText.text = card.Value<string>("typeLine");
            if (card.Value<bool?>("isCreature") == true)
            {
                int dmg = DamageShown(card);
                ptText.text = card.Value<int>("power") + "/" + (card.Value<int>("toughness") - dmg);
                ptText.color = dmg > 0 ? Theme.Danger : Color.white;
            }
            else if (Pieces.HasLoyalty(card))
            {
                ptText.text = "◆" + card.Value<string>("loyalty");
                ptText.color = Theme.Brass;
            }
            else ptText.text = "";

            // Counters badge (e.g. +1/+1 x3)
            var counters = card["counters"] as JObject;
            int total = 0;
            if (counters != null)
                foreach (var p in counters.Properties()) total += (int)p.Value;
            badge.gameObject.SetActive(total > 0);
            if (total > 0) badgeText.text = total.ToString();

            bool token = card.Value<bool?>("token") == true;
            int symbols, wide;
            CostCover.Count(card.Value<string>("manaCost"), out symbols, out wide);
            tileCostSymbols = token ? 0 : symbols;
            tileCostWide = wide;
            string key = name + "|" + CardImages.SetOf(card, "setCode");
            if (key != artKey && CardImages.Instance != null)
            {
                artKey = key;
                hasArt = false;
                art.enabled = false;
                bool faceDown = card.Value<bool?>("faceDown") == true;
                var back = faceDown ? Skin.Texture("UI/cardback") : null;
                if (back != null)
                {
                    // a face-down permanent shows its back (its 2/2 stays in the corner)
                    art.texture = back;
                    art.color = tint;
                    art.enabled = true;
                    hasArt = true;
                    nameText.enabled = costText.enabled = typeText.enabled = false;
                }
                else if (!faceDown)
                    CardImages.Instance.Request(name, CardImages.SetOf(card, "setCode"), tex =>
                    {
                        if (this == null || artKey != key) return;
                        art.texture = tex;
                        art.color = tint;
                        art.enabled = true;
                        hasArt = true;
                        nameText.enabled = costText.enabled = typeText.enabled = false;
                    }, "normal", false, token);
            }
            if (!hasArt) nameText.enabled = costText.enabled = typeText.enabled = true;
        }

        // ------------------------------------------------------------------ the board piece

        /// <summary>Switches between the whole card and a piece (or from one piece outline to another).</summary>
        void SetKind(PieceKind kind)
        {
            bool piece = kind != PieceKind.Card;
            if (piece)
            {
                var want = Pieces.Of(kind);
                if (pieceFace == null) BuildPiece();
                if (want.Art != shapeArt) UseShape(want);
            }
            if (kind == Kind && (pieceFace == null || pieceFace.gameObject.activeSelf == piece)) return;
            Kind = kind;
            cardFace.gameObject.SetActive(!piece);
            if (pieceFace != null) pieceFace.gameObject.SetActive(piece);
            // the root image is the card's body; as a piece it only catches the pointer
            frame.color = piece ? new Color(0, 0, 0, 0) : (Color)new Color32(40, 40, 50, 255);
            if (shadow != null)
            {
                shadow.sprite = piece ? Skin.Sprite("piece_" + shapeArt + "_soft") : TableView.ShadowSprite;
                shadow.type = piece ? Image.Type.Simple : Image.Type.Sliced;
            }
            if (!piece) { shade = 1f; shadeShown = -1f; }
        }

        static RectTransform At(RectTransform r, float x, float y, float w, float h)
        {
            r.anchorMin = r.anchorMax = Vector2.zero;
            r.pivot = new Vector2(0.5f, 0.5f);
            r.anchoredPosition = new Vector2(x, y);
            r.sizeDelta = new Vector2(w, h);
            return r;
        }

        static Image Layer(string name, Transform parent)
        {
            var img = UIKit.Panel(name, parent, Color.white);
            img.raycastTarget = false;
            img.rectTransform.Fill();
            return img;
        }

        static Text OneLine(Text t, int smallest)
        {
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = smallest;
            t.resizeTextMaxSize = t.fontSize;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            return t;
        }

        /// <summary>Creates the parts of a piece once; UseShape then fits them to an outline. Everything is laid
        /// out in the outline's own size and the whole face is scaled to the widget, so a piece that is
        /// still growing into place keeps its proportions.</summary>
        void BuildPiece()
        {
            pieceFace = UIKit.Rect("PieceFace", transform);
            pieceFace.anchorMin = pieceFace.anchorMax = pieceFace.pivot = new Vector2(0.5f, 0.5f);
            pieceFace.SetSiblingIndex(cardFace.GetSiblingIndex() + 1);     // under the card back
            var f = pieceFace.transform;

            pGlow = UIKit.Panel("Glow", f, Theme.Aether);
            pGlow.raycastTarget = false;
            pGlow.gameObject.SetActive(false);
            // the attacker's blade rises from behind the piece
            pAttack = UIKit.Panel("Attacking", f, Color.white, Skin.Sprite("piece_attack"));
            pAttack.raycastTarget = false;
            pAttack.gameObject.SetActive(false);
            pBase = Layer("Base", f);
            pBase.color = new Color32(14, 15, 26, 255);
            pNoArt = UIKit.Label("NoArt", f, "", 15, new Color(1, 1, 1, 0.55f), TextAnchor.MiddleCenter, FontStyle.Italic);
            pMask = Layer("ArtMask", f);
            pMask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            pArt = UIKit.Rect("Art", pMask.transform).gameObject.AddComponent<RawImage>();
            pArt.raycastTarget = false;
            pArt.enabled = false;
            // a card tile's bottom edge: the card's own top border, turned over (see TileCrop)
            pArtCap = UIKit.Rect("ArtCap", pMask.transform).gameObject.AddComponent<RawImage>();
            pArtCap.raycastTarget = false;
            pArtCap.enabled = false;
            // an arched (token) tile's crown: the card's own frame color, stretched up into the arch (see TileCrop)
            pArtCrown = UIKit.Rect("ArtCrown", pMask.transform).gameObject.AddComponent<RawImage>();
            pArtCrown.raycastTarget = false;
            pArtCrown.enabled = false;
            // a card tile shows no mana cost: its own name bar painted over the symbols (see CostCover)
            pCostPatch = UIKit.Rect("CostPatch", pMask.transform).gameObject.AddComponent<RawImage>();
            pCostPatch.raycastTarget = false;
            pCostPatch.enabled = false;
            pPlate = Layer("Plate", f);
            pRim = Layer("Rim", f);

            pName = OneLine(UIKit.Label("Name", f, "", 14, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold), 8);
            pSub = OneLine(UIKit.Label("Sub", f, "", 10, Color.white, TextAnchor.MiddleCenter, FontStyle.Italic), 7);
            for (int i = 0; i < pGems.Length; i++)
            {
                pGems[i] = UIKit.Panel("Gem" + i, f, Color.white, MenuKit.Gem);
                pGems[i].raycastTarget = false;
            }

            pBadge = UIKit.Panel("Badge", f, Color.white, Skin.Sprite("piece_badge"));
            pBadge.raycastTarget = false;
            pBadgeText = UIKit.Label("Text", pBadge.transform, "", 17, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            pBadgeText.rectTransform.Fill();
            pBadgeText.rectTransform.offsetMin = new Vector2(2, 1);
            pBadgeText.rectTransform.offsetMax = new Vector2(-2, 1);
            OneLine(pBadgeText, 10);
            var o = pBadgeText.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(0, 0, 0, 0.85f);

            pTap = UIKit.Panel("Tapped", f, new Color32(16, 18, 34, 240), Theme.Round);
            pTap.raycastTarget = false;
            var arrow = UIKit.Icon("Icon", pTap.transform, "tap", Theme.Text, 14);
            arrow.rectTransform.anchoredPosition = Vector2.zero;

            pCounter = UIKit.Sliced("Counters", f, "pill", new Color32(16, 18, 34, 240));
            pCounter.raycastTarget = false;
            pCounter.pixelsPerUnitMultiplier = 5f;
            pCounterText = UIKit.Label("Text", pCounter.transform, "", 13, Theme.Brass, TextAnchor.MiddleCenter, FontStyle.Bold);
            pCounterText.rectTransform.Fill();

            pStack = UIKit.Sliced("Stack", f, "pill", Theme.Brass);
            pStack.raycastTarget = false;
            pStack.pixelsPerUnitMultiplier = 5f;
            pStackText = UIKit.Label("Text", pStack.transform, "", 15, new Color32(28, 20, 8, 255), TextAnchor.MiddleCenter, FontStyle.Bold);
            pStackText.rectTransform.Fill();

            pBlock = UIKit.Panel("Blocking", f, Color.white, Skin.Sprite("piece_block"));
            pBlock.raycastTarget = false;
            pBlock.gameObject.SetActive(false);

            if (gameObject.layer == TableView.CardLayer) TableView.SetLayer(pieceFace.gameObject);
        }

        /// <summary>Fits the parts of the piece to an outline: its pictures, and where everything sits on it.</summary>
        void UseShape(Pieces.Shape s)
        {
            shape = s;
            shapeArt = s.Art;
            float w = s.Size.x, h = s.Size.y, seam = s.Plate + 1f;
            pieceFace.sizeDelta = s.Size;
            pBase.sprite = pMask.sprite = Skin.Sprite("piece_" + s.Art + "_mask");
            pPlate.sprite = Skin.Sprite("piece_" + s.Art + "_plate");
            pRim.sprite = Skin.Sprite("piece_" + s.Art + "_rim");
            pGlow.sprite = Skin.Sprite("piece_" + s.Art + "_soft");
            At(pGlow.rectTransform, w / 2, h / 2, w + 2 * Pieces.SoftPad, h + 2 * Pieces.SoftPad);
            if (shadow != null && Kind != PieceKind.Card) shadow.sprite = pGlow.sprite;

            pPlate.gameObject.SetActive(!s.Tile);
            pName.gameObject.SetActive(!s.Tile);
            if (s.Tile)
            {
                // the top of the card fills the bezel; its own name bar and border say what it is
                float b = TileBezel;
                At(pArt.rectTransform, w / 2, h / 2, w - 2 * b, h - 2 * b);
                At(pArtCap.rectTransform, w / 2, b, w - 2 * b, 0);
                pBase.color = new Color32(19, 17, 14, 255);       // the black of a card's border: the tile's base
                At(pNoArt.rectTransform, w / 2, h / 2, w - 20, h - 24);
                pSub.gameObject.SetActive(false);
                // power/toughness (or loyalty) on a plaque in front of the lower right corner, standing on the black
                // base below the art; the tapped mark at the lower left; counters and the stack's count under the name bar
                At(pBadge.rectTransform, w - b - 3 - 25, b + 1.5f + 12, 50, 24);
                pBadgeText.font = Theme.FontTitle;
                pBadgeText.fontStyle = FontStyle.Italic;
                pBadgeText.fontSize = 16;
                pBadgeText.resizeTextMaxSize = 16;
                At(pTap.rectTransform, 15, 15, 22, 22);
                At(pCounter.rectTransform, 26, h - 30, 38, 20);
                At(pStack.rectTransform, w - 24, h - 30, 38, 22);
                pBadge.sprite = Skin.Sprite(Skin.Has("piece_badge_plaque") ? "piece_badge_plaque" : "piece_badge_light");
                hasPieceArt = false;
                pieceArtKey = null;
                pArt.enabled = pArtCap.enabled = pArtCrown.enabled = pCostPatch.enabled = false;
                return;
            }
            pBase.color = new Color32(14, 15, 26, 255);
            if (pBadgeText.font == Theme.FontTitle)
            {
                pBadgeText.font = Theme.FontBold;
                pBadgeText.fontStyle = FontStyle.Normal;
                pBadgeText.fontSize = 17;
                pBadgeText.resizeTextMaxSize = 17;
            }
            // the art fills everything beside the plate (and tucks a little under its edge)
            if (s.PlateTop)
            {
                At(pArt.rectTransform, w / 2, (h - s.Plate + 1f) / 2, w, h - s.Plate + 1f);
                At(pNoArt.rectTransform, w / 2, (h - seam) / 2, w - 30, h - seam - 24);
            }
            else
            {
                At(pArt.rectTransform, w / 2, (h + s.Plate - 1f) / 2, w, h - s.Plate + 1f);
                At(pNoArt.rectTransform, w / 2, (h + seam) / 2 - 4, w - 30, h - seam - 30);
            }
            if (s.PlateTop)
            {
                // the name in the strip along the top; the creature type moves to the full card on hover
                pName.fontSize = 13;
                At(pName.rectTransform, w / 2, h - s.Plate / 2f - 1f, w - 30, s.Plate - 6);
            }
            else if (s.Tall)
            {
                pName.fontSize = 14;
                At(pName.rectTransform, w / 2, s.Plate - 13.5f, w - 22, 17);
                At(pSub.rectTransform, (9 + w - 50) / 2, 14, w - 59, 14);
            }
            else
            {
                pName.fontSize = 12;
                At(pName.rectTransform, w / 2, 12.5f, w - 30, 15);
            }
            pName.resizeTextMaxSize = pName.fontSize;
            pSub.gameObject.SetActive(s.Tall && !s.PlateTop);
            if (s.PlateTop)
            {
                // power/toughness docked at the lower right of the art, the tapped mark at the lower left,
                // counters at the upper right under the strip
                At(pBadge.rectTransform, w - 29, 17, 50, 28);
                At(pTap.rectTransform, 15, 15, 22, 22);
                At(pCounter.rectTransform, w - 24, h - seam - 14, 38, 20);
                At(pStack.rectTransform, 22, h - seam - 13, 38, 22);
            }
            else
            {
                At(pBadge.rectTransform, w - 23, 12, 50, 28);
                At(pTap.rectTransform, 9, seam + 16, 22, 22);
                At(pCounter.rectTransform, w - 17, seam + 16, 38, 20);
                At(pStack.rectTransform, w - 12, h - 9, 38, 22);
            }
            // a creature's badge is pale enamel with dark digits; a planeswalker's stays dark glass
            pBadge.sprite = Skin.Sprite(s.PlateTop && Skin.Has("piece_badge_light") ? "piece_badge_light" : "piece_badge");
            hasPieceArt = false;      // the art window changed shape: fit the picture again
            pieceArtKey = null;
            pArt.enabled = pArtCap.enabled = pArtCrown.enabled = pCostPatch.enabled = false;
        }

        void ApplyPiece(JObject card, int stack)
        {
            string name = card.Value<string>("name") ?? "";
            string gems = Pieces.GemColors(card);
            plateTint = Pieces.PlateTint(card, gems);
            var ink = Pieces.InkOn(plateTint);
            pName.text = Pieces.ShortName(card);
            pName.color = ink;
            pNoArt.text = pName.text;
            if (shape.Tall)
            {
                pSub.text = Pieces.Subtype(card.Value<string>("typeLine"));
                pSub.color = new Color(ink.r, ink.g, ink.b, 0.78f);
            }

            // gems on the seam: one per color (up to three), a single gold one beyond that
            float seam = shape.PlateTop ? shape.Size.y - shape.Plate - 1f : shape.Plate + 1f, mid = shape.Size.x / 2;
            int n = shape.Tile ? 0 : gems.Length > 3 ? 1 : gems.Length;
            float size = n == 1 ? (shape.Tall ? 12f : 10.5f) : n == 2 ? 10.5f : 9.5f, step = size * 1.04f;
            for (int i = 0; i < pGems.Length; i++)
            {
                pGems[i].gameObject.SetActive(i < n);
                if (i >= n) continue;
                pGems[i].sprite = gems.Length > 3 ? MenuKit.Gem : MenuKit.Mana(gems[i], glossy: false);
                pGems[i].color = gems.Length > 3 ? Theme.Brass : Color.white;
                At(pGems[i].rectTransform, mid + (i - (n - 1) / 2f) * step, seam, size, size);
            }

            // the number that matters: power/toughness, or a planeswalker's loyalty
            bool creature = card.Value<bool?>("isCreature") == true;
            bool walker = !creature && Pieces.HasLoyalty(card);
            pBadge.gameObject.SetActive(creature || walker);
            if (creature)
            {
                int dmg = DamageShown(card);
                bool pale = shape.PlateTop || shape.Tile;
                int power = card.Value<int>("power"), tough = card.Value<int>("toughness");
                pBadgeText.color = pale ? (shape.Tile ? (Color)new Color32(30, 26, 20, 255) : (Color)new Color32(22, 20, 30, 255)) : Color.white;
                pBadgeText.supportRichText = true;
                pBadgeText.text = StatText(power, card.Value<int?>("basePower"), false, pale) + "/"
                                + StatText(tough - dmg, card.Value<int?>("baseToughness"), dmg > 0, pale);
                var outline = pBadgeText.GetComponent<Outline>();
                if (outline != null) outline.enabled = !pale;
                // two-digit numbers ("12/12"): the badge grows inward, staying on the frame's edge
                if (pale)
                {
                    int chars = (power + "/" + (tough - dmg)).Length;
                    float bw = 50f + Mathf.Max(0, chars - 3) * 8f;
                    if (shape.Tile) At(pBadge.rectTransform, shape.Size.x - TileBezel - 3 - bw / 2f, TileBezel + 1.5f + 12, bw, 24);
                    else At(pBadge.rectTransform, shape.Size.x - 4 - bw / 2f, 17, bw, 28);
                }
            }
            else if (walker)
            {
                pBadgeText.text = card.Value<string>("loyalty");
                pBadgeText.color = shape.Tile ? (Color)new Color32(22, 20, 30, 255) : Theme.Brass;
                var outline = pBadgeText.GetComponent<Outline>();
                if (outline != null) outline.enabled = !shape.Tile;
                if (shape.Tile)
                {
                    // a planeswalker's loyalty on the same plaque, a little narrower
                    float bw = 36f + Mathf.Max(0, pBadgeText.text.Length - 1) * 8f;
                    At(pBadge.rectTransform, shape.Size.x - TileBezel - 3 - bw / 2f, TileBezel + 1.5f + 12, bw, 24);
                }
            }

            string counters = Pieces.CounterText(card);
            NoteBadge(pBadgeText.text + "#" + counters);
            pCounter.gameObject.SetActive(counters.Length > 0);
            pCounterText.text = counters;
            pStack.gameObject.SetActive(stack > 1);
            pStackText.text = "×" + stack;
            pTap.gameObject.SetActive(tapped);
            shadeShown = -1f;      // colors may have changed: paint again

            // combat marks on the edge that faces the enemy: a red blade for an attacker, a blue shield for a blocker
            float w = shape.Size.x, h = shape.Size.y;
            bool up = Facing >= 0;
            pAttack.gameObject.SetActive(attacking);
            At(pAttack.rectTransform, w / 2, up ? h + 10 : -10, 80, 56).localEulerAngles = new Vector3(0, 0, up ? 0 : 180);
            pBlock.gameObject.SetActive(blocking);
            At(pBlock.rectTransform, w / 2, up ? h - 1 : 1, 40, 44);

            bool token = card.Value<bool?>("token") == true;
            string key = name + "|" + CardImages.SetOf(card, "setCode");
            if (key != pieceArtKey && CardImages.Instance != null)
            {
                pieceArtKey = key;
                hasPieceArt = false;
                pArt.enabled = pArtCap.enabled = pArtCrown.enabled = pCostPatch.enabled = false;
                var back = card.Value<bool?>("faceDown") == true ? Skin.Texture("UI/cardback") : null;
                if (back != null)
                {
                    // a face-down permanent: the middle of the card back in the art window
                    if (shape.Tile)
                        At(pArt.rectTransform, shape.Size.x / 2, shape.Size.y / 2, shape.Size.x - 2 * TileBezel, shape.Size.y - 2 * TileBezel);
                    MenuKit.Cover(pArt, back, 1f, 0.5f);
                    pArt.enabled = true;
                    hasPieceArt = true;
                    pNoArt.enabled = false;
                    shadeShown = -1f;
                }
                else if (card.Value<bool?>("faceDown") != true)
                {
                    bool tile = shape.Tile;
                    CardImages.Instance.Request(name, CardImages.SetOf(card, "setCode"), tex =>
                    {
                        if (this == null || pieceArtKey != key) return;
                        if (tile) TileCrop(tex);
                        else MenuKit.Cover(pArt, tex, 1f, 0.5f);
                        pArt.enabled = true;
                        hasPieceArt = true;
                        pNoArt.enabled = false;
                        shadeShown = -1f;
                    }, tile ? "normal" : "art_crop", false, token);
                }
            }
            pNoArt.enabled = !hasPieceArt;
        }

        /// <summary>One number of a power/toughness badge: blue while raised above the card's own (a pump, an
        /// anthem, +1/+1 counters), red while lowered or damaged, plain otherwise. Without a base number from the
        /// engine only damage colors it.</summary>
        public static string StatText(int value, int? baseValue, bool damaged, bool pale)
        {
            string color = null;
            if (damaged || (baseValue != null && value < baseValue.Value)) color = pale ? "#B01612" : "#FF807A";
            else if (baseValue != null && value > baseValue.Value) color = pale ? "#1A56D0" : "#7FB8FF";
            return color == null ? value.ToString() : "<color=" + color + ">" + value + "</color>";
        }

        /// <summary>The dark edge around a card tile's picture, in layout units (make_pieces.py TILE_BEZEL).</summary>
        const float TileBezel = 1.0f;

        /// <summary>A card tile, from the bottom up: a black base (a share of the tile's width) for the stat plaque
        /// to stand on, the card's own top border turned over (a share of the card's height: its black edge and
        /// colored frame), then the top of the card - its border, name bar and as much art as fits.</summary>
        const float TileBaseShare = 0.06f, TileCapShare = 0.046f;

        /// <summary>The black edge at the top of a card picture, as a share of its height: an arched tile leaves it
        /// out and draws the border along the arch itself (make_pieces.py TOKEN_EDGE).</summary>
        const float TileTopEdgeShare = 0.03f;

        /// <summary>Each card picture's mana cost cover (CostCover), made once per picture; null: none, the card
        /// keeps its symbols.</summary>
        static readonly Dictionary<Texture2D, CostPatch> costPatches = new Dictionary<Texture2D, CostPatch>();

        sealed class CostPatch
        {
            public Rect Box;          // shares of the card: x, y from the top, width, height
            public Texture2D Pixels;
        }

        /// <summary>The cover over a card picture's mana cost, worked out the first time the picture is shown on a
        /// tile. Only Scryfall's 488 x 680 'normal' pictures, which it was tuned on.</summary>
        static CostPatch CostPatchFor(Texture2D tex, int symbols, int wide)
        {
            if (tex == null || symbols <= 0) return null;
            CostPatch patch;
            if (costPatches.TryGetValue(tex, out patch)) return patch;
            patch = null;
            if (tex.isReadable && tex.width == CostCover.W && tex.height == CostCover.H)
            {
                var px = tex.GetPixels32(0);
                int W = CostCover.W, H = CostCover.H;
                var rgb = new byte[W * H * 3];
                for (int y = 0; y < H; y++)
                {
                    int from = (H - 1 - y) * W, to = y * W * 3;          // Unity's rows run from the bottom
                    for (int x = 0; x < W; x++)
                    {
                        var c = px[from + x];
                        rgb[to + x * 3] = c.r; rgb[to + x * 3 + 1] = c.g; rgb[to + x * 3 + 2] = c.b;
                    }
                }
                var r = CostCover.Make(rgb, symbols, wide);
                if (r != null)
                {
                    int w = r.X1 - r.X0, h = r.Y1 - r.Y0;
                    var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                    var cols = new Color32[w * h];
                    for (int k = 0; k < h; k++)
                        for (int i = 0; i < w; i++)
                        {
                            int o = (k * w + i) * 3;
                            cols[(h - 1 - k) * w + i] = new Color32(r.Rgb[o], r.Rgb[o + 1], r.Rgb[o + 2], 255);
                        }
                    t.SetPixels32(cols);
                    t.Apply(false, true);
                    patch = new CostPatch { Box = new Rect((float)r.X0 / W, (float)r.Y0 / H, (float)w / W, (float)h / H), Pixels = t };
                }
            }
            costPatches[tex] = patch;
            return patch;
        }

        /// <summary>Shows a whole card in a tile (see TileBaseShare), framed all round by the card's own colors, with
        /// its mana cost covered over by the plain end of its name bar.</summary>
        void TileCrop(Texture tex)
        {
            pArt.texture = pArtCap.texture = pArtCrown.texture = tex;
            float b = TileBezel, w = shape.Size.x - 2 * b, h = shape.Size.y - 2 * b;
            pArtCrown.enabled = false;
            if (tex == null || tex.width > tex.height)
            {
                // a sideways card (a battle, a split card's picture): its middle, filling the window
                At(pArt.rectTransform, shape.Size.x / 2, shape.Size.y / 2, w, h);
                MenuKit.Cover(pArt, tex, 1f, 0.5f);
                pArtCap.enabled = pCostPatch.enabled = false;
                return;
            }
            float cardH = w * tex.height / tex.width;            // the whole card's height at the tile's width
            float bottom = TileBaseShare * w;
            float cap = Mathf.Min(TileCapShare * cardH, h * 0.2f);
            // an arched tile (a token): the card starts under the arch's shoulders, without its black top edge,
            // and the arch above is its frame color, stretched up from the band between that edge and the name bar
            float arch = shape.Arch, skip = arch > 0 ? TileTopEdgeShare : 0f;
            float art = h - cap - bottom - arch;
            float share = Mathf.Clamp01(art / cardH);
            At(pArt.rectTransform, shape.Size.x / 2, b + bottom + cap + art / 2, w, art);
            pArt.uvRect = new Rect(0, 1f - skip - share, 1, share);
            if (arch > 0)
            {
                At(pArtCrown.rectTransform, shape.Size.x / 2, shape.Size.y - b - arch / 2f + 0.5f, w, arch + 1f);
                pArtCrown.uvRect = new Rect(0, 1f - TileCapShare, 1, TileCapShare - TileTopEdgeShare);
                pArtCrown.enabled = true;
            }
            At(pArtCap.rectTransform, shape.Size.x / 2, b + bottom + cap / 2, w, cap);
            float capShare = cap / cardH;
            pArtCap.uvRect = new Rect(0, 1f, 1, -capShare);      // upside down: the black edge comes out at the bottom
            pArtCap.enabled = true;

            // the mana cost, found in the card's own picture and painted over with its name bar's own colour
            var patch = CostPatchFor(tex as Texture2D, tileCostSymbols, tileCostWide);
            pCostPatch.enabled = patch != null;
            if (patch != null)
            {
                var box = patch.Box;
                float cardTop = shape.Size.y - b - arch + skip * cardH;     // where the card's top would be
                float top = cardTop - box.y * cardH, low = cardTop - (box.y + box.height) * cardH;
                At(pCostPatch.rectTransform, b + (box.x + box.width / 2) * w, (top + low) / 2, box.width * w, top - low);
                pCostPatch.texture = patch.Pixels;
                pCostPatch.uvRect = new Rect(0, 0, 1, 1);
            }
        }

        /// <summary>Tints the piece: the board's light, darker while tapped.</summary>
        void PaintPiece()
        {
            shadeShown = shade;
            var light = new Color(tint.r * shade, tint.g * shade, tint.b * shade, 1f);
            pArt.color = light;
            pArtCap.color = light;
            pArtCrown.color = light;
            pCostPatch.color = light;
            pRim.color = light;
            pPlate.color = new Color(plateTint.r * light.r, plateTint.g * light.g, plateTint.b * light.b, 1f);
        }

        int appliedStack, damageShown;

        /// <summary>The damage its numbers show: new damage waits while a blow is still on its way to it, so the
        /// toughness drops as that blow lands (see Reshow), not before the swing (9.11).</summary>
        int DamageShown(JObject card)
        {
            int dmg = card.Value<int?>("damage") ?? 0;
            if (PendingContacts > 0 && dmg > damageShown) return damageShown;
            damageShown = dmg;
            return dmg;
        }

        /// <summary>Shows its latest state again (a blow has landed: its damage shows now).</summary>
        public void Reshow()
        {
            if (Data != null && !Departing) Apply(Data, Kind, appliedStack);
        }

        /// <summary>A short red flash (the permanent was damaged).</summary>
        public void FlashDamage()
        {
            var target = Kind != PieceKind.Card && pRim != null ? pRim.gameObject : gameObject;
            if (target.GetComponent<Flash>() == null) target.AddComponent<Flash>().Color = Theme.Danger;
        }

        /// <summary>Makes a new card appear at a place of its own choosing (the copy of a permanent that goes
        /// on the stack for its ability comes out of that permanent) and glide to its target from there.</summary>
        public void StartAt(Vector2 position, Vector2 size)
        {
            rt.anchoredPosition = position;
            glidePos = position;
            rt.sizeDelta = size;
            placed = true;
        }

        public static string FormatCost(string cost)
        {
            if (string.IsNullOrEmpty(cost) || cost == "no cost") return "";
            return cost.Replace("{", "").Replace("}", " ").Trim();
        }

        void Update()
        {
            if (departAt >= 0) { UpdateDeparture(); return; }
            float k = 1f - Mathf.Exp(-Time.deltaTime * Settings.CardGlide);
            bool reduced = Settings.ReducedMotion;
            // turning (tapping, untapping) is quicker than gliding: a clear change within 100 ms, settled by
            // about a quarter of a second at the Normal speed (it follows the speed setting)
            float kTurn = reduced ? 1f : 1f - Mathf.Exp(-Time.deltaTime * Settings.CardGlide * 1.5f);
            if (!placed)
            {
                glidePos = Place;
                rt.sizeDelta = TargetSize * 0.6f;
                placed = true;
            }
            glidePos = Follow ? TargetPos : Vector2.Lerp(glidePos, Place, k);
            float rise;
            rt.anchoredPosition = glidePos + LungeOffset(out rise) + StruckOffset();
            if ((Lunging || Leaving) && transform.GetSiblingIndex() != transform.parent.childCount - 1) transform.SetAsLastSibling();
            rt.sizeDelta = Vector2.Lerp(rt.sizeDelta, TargetSize, k);
            rotation = Mathf.LerpAngle(rotation, Held != null ? heldRotation : TargetRotation, kTurn);
            lift = Mathf.Lerp(lift, (Held != null ? heldLift : TargetLift) + (hovered && !Hidden ? HoverLift * (flightLevel > 0.5f ? 0.5f : 1f) : 0f), k) ;
            float shownLift = lift + rise + FlightLift(rise, reduced);
            // the two springs of an attack: the sideways swing dies away, the rearing-up stays while it attacks
            float dt = Mathf.Min(Time.deltaTime, 0.033f);
            if (reduced)
            {
                // reduced motion: no rocking; the attacker simply rests at its tilt
                sway = swaySpeed = leanSpeed = 0f;
                lean = charging ? AttackTilt : 0f;
            }
            swaySpeed += (-sway * 140f - swaySpeed * 11f) * dt;
            sway += swaySpeed * dt;
            leanSpeed += (((charging ? AttackTilt : 0f) - lean) * 140f - leanSpeed * 11f) * dt;
            lean += leanSpeed * dt;
            float turn = rotation + sway;
            if (shadow == null)
                rt.localEulerAngles = new Vector3(0, 0, turn);
            else
            {
                // an attacker rears up: the edge that faces its enemy lifts off the table
                // on the table: raise toward the camera and tilt the top edge back to face the player
                float tilt = -12f * Mathf.Clamp01(shownLift) - lean * Facing;
                rt.localEulerAngles = new Vector3(tilt, 0, turn);
                var lp = rt.localPosition;
                rt.localPosition = new Vector3(lp.x, lp.y, -shownLift * TableView.UnitsPerMetre);
                UpdateShadow(shownLift);
            }
            bool piece = Kind != PieceKind.Card;
            var halo = piece ? pGlow : glow;
            if (halo != null && halo.gameObject.activeSelf)
            {
                float wave = Mathf.Sin((Time.time - spawnTime) * 4.2f);
                var c = glowColor;
                if (playable && piece) c = Color.Lerp(PlayableBlue, PlayableCore, 0.35f + 0.25f * wave);
                // a playable card never fades out between beats; the rest breathe as before
                c.a = playable ? 0.9f + 0.1f * wave : 0.62f + 0.38f * wave;
                halo.color = c;
            }
            float scale = Mathf.Min(1f, (Time.time - spawnTime) * 5f);
            rt.localScale = Vector3.one * Mathf.Lerp(0.6f, 1f, scale);
            // hidden: its enlarged copy shows instead; dimmed whole cards fade back a little (pieces darken)
            float alpha = Hidden ? 0f : Dimmed && !piece ? 0.5f : 1f;
            group.alpha = Hidden || Veiled ? 0f : Mathf.Lerp(group.alpha, alpha, k);
            if (shadow != null && Hidden) shadow.color = new Color(0, 0, 0, 0);
            if (piece)
            {
                pieceFace.localScale = Vector3.one * (rt.sizeDelta.x / shape.Size.x);
                // the shade settles with the turn, so a tap reads as one movement
                shade = Mathf.Lerp(shade, Dimmed ? DimShade : tapped ? TappedShade : 1f, kTurn);
                if (Mathf.Abs(shade - shadeShown) > 0.004f) PaintPiece();
            }
            else nameText.fontSize = Mathf.Max(9, (int)(TargetSize.x / 10f));
            UpdateWing();
            UpdatePulse();
            AfterBlows();
        }

        void UpdateDeparture()
        {
            float u = Mathf.Clamp01((Time.time - departAt) / departSeconds), e = u * u * (3f - 2f * u);
            bool reduced = Settings.ReducedMotion;
            // above everything it passes on its way
            if (transform.GetSiblingIndex() != transform.parent.childCount - 1) transform.SetAsLastSibling();
            // a card is carried to its pile and fades into it as it arrives (9.11); reduced motion drifts only part of
            // the way; a token dissipates where it is
            glidePos = Vector2.Lerp(departFrom, departTo, departToken ? 0f : (reduced ? 0.35f : 1f) * e);
            rt.anchoredPosition = glidePos;
            lift = Mathf.Lerp(departLift, 0f, e);
            float s = Mathf.Lerp(1f, departToken ? 0.7f : (reduced ? 0.88f : 0.72f), e);
            rt.localScale = Vector3.one * s;
            group.alpha = Veiled ? 0f : departToken || reduced ? 1f - e : 1f - Mathf.Clamp01((u - 0.55f) / 0.45f);
            if (shadow != null)
            {
                var lp = rt.localPosition;
                rt.localPosition = new Vector3(lp.x, lp.y, -lift * TableView.UnitsPerMetre);
                rt.localEulerAngles = new Vector3(-12f * Mathf.Clamp01(lift), 0, rotation + sway);
                var c = shadow.color;
                shadow.color = new Color(0, 0, 0, Mathf.Min(c.a, 0.6f * (1f - e)));
                shadow.rectTransform.anchoredPosition = rt.anchoredPosition + TableView.ShadowOffset(lift);
            }
            if (u >= 1f) Destroy(gameObject);
        }

        // ---- flying: a creature with flying rides above the table (the engine says so: Data "flying")
        /// <summary>0 = on the table, 1 = aloft; eased over about 200 ms up and 180 ms down.</summary>
        float flightLevel;
        bool flyingNow;
        Image wing;
        /// <summary>How high a flier rides (metres) and how far it drifts up and down at rest.</summary>
        const float FlightHeight = 0.24f, FlightDrift = 0.045f;

        /// <summary>The extra height of a flier now: its raised pose and a slow drift (2.6 to 3.4 s a cycle, a
        /// different moment for each card). The drift pauses while it swings and is damped while the pointer or
        /// a choice is on it; reduced motion keeps the height and drops the drift.</summary>
        float FlightLift(float rise, bool reduced)
        {
            float target = flyingNow ? 1f : 0f;
            if (reduced) flightLevel = target;
            else
            {
                float speed = 1f / (target > flightLevel ? 0.2f : 0.18f);
                flightLevel = Mathf.MoveTowards(flightLevel, target, Time.deltaTime * speed);
            }
            if (flightLevel <= 0f) return 0f;
            float eased = flightLevel * flightLevel * (3f - 2f * flightLevel);
            float drift = 0f;
            if (!reduced && rise <= 0f)
            {
                uint h = (uint)(Id * 2654435761u);
                float period = 2.6f + (h % 1000) / 1000f * 0.8f, phase = (h >> 10) % 1000 / 1000f;
                float damp = hovered || selectable || chosen ? 0.25f : 1f;
                drift = Mathf.Sin((Time.time / period + phase) * Mathf.PI * 2f) * FlightDrift * damp;
            }
            // a swing starts from the flier's height and adds only part of its own lift on top: the share eases with
            // the swing's own rise, so neither the windup nor the recovery steps
            return eased * (FlightHeight + drift) * Mathf.Lerp(1f, 0.5f, Mathf.Clamp01(rise / 0.55f));
        }

        /// <summary>The small wing mark at the left edge of a flier (Data "flying"), shown at once when the state
        /// changes, apart from the name, power/toughness, counters and the tapped mark.</summary>
        void UpdateWing()
        {
            bool show = flyingNow && !Hidden && back != null && !back.gameObject.activeSelf;
            if (!show) { if (wing != null && wing.gameObject.activeSelf) wing.gameObject.SetActive(false); return; }
            if (wing == null)
            {
                wing = UIKit.Panel("Flying", transform, Color.white, WingSprite());
                wing.raycastTarget = false;
                wing.preserveAspect = true;
                var r = wing.rectTransform;
                r.anchorMin = r.anchorMax = new Vector2(0f, 0.5f);
                r.pivot = new Vector2(0.5f, 0.5f);
                if (gameObject.layer == TableView.CardLayer) TableView.SetLayer(wing.gameObject);
            }
            if (!wing.gameObject.activeSelf) wing.gameObject.SetActive(true);
            float w = Mathf.Clamp(rt.sizeDelta.x * 0.3f, 20f, 40f);
            wing.rectTransform.sizeDelta = new Vector2(w, w * 0.7f);
            wing.rectTransform.anchoredPosition = new Vector2(w * 0.42f, Kind == PieceKind.Card ? rt.sizeDelta.y * 0.12f : 0f);
            wing.transform.SetAsLastSibling();
        }

        static Sprite wingSprite;

        /// <summary>An original wing mark drawn in code: three swept feathers in pale sky blue with a dark edge,
        /// readable on any art.</summary>
        static Sprite WingSprite()
        {
            if (wingSprite != null) return wingSprite;
            const int W = 96, H = 68;
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color[W * H];
            Color fill = new Color32(214, 236, 255, 255), edge = new Color32(10, 22, 44, 255);
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float best = 99f;
                    // three feathers: ellipses fanned out from the root at the lower left
                    for (int f = 0; f < 3; f++)
                    {
                        float ang = (24f + f * 17f) * Mathf.Deg2Rad, len = 78f - f * 14f, wid = 11f - f * 1.5f;
                        float cx = 10f + Mathf.Cos(ang) * len * 0.5f, cy = 10f + Mathf.Sin(ang) * len * 0.5f;
                        float dx = x + 0.5f - cx, dy = y + 0.5f - cy;
                        float u = (dx * Mathf.Cos(ang) + dy * Mathf.Sin(ang)) / (len * 0.5f);
                        float v = (-dx * Mathf.Sin(ang) + dy * Mathf.Cos(ang)) / wid;
                        best = Mathf.Min(best, Mathf.Sqrt(u * u + v * v));
                    }
                    float inside = Mathf.Clamp01((1f - best) * 10f), rim = Mathf.Clamp01((1.18f - best) * 8f);
                    var c = Color.Lerp(edge, fill, inside);
                    c.a = Mathf.Max(inside, rim) * 0.97f;
                    px[y * W + x] = c;
                }
            tex.SetPixels(px);
            tex.Apply();
            wingSprite = Sprite.Create(tex, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f), 100);
            return wingSprite;
        }

        // ---- a changed number (power/toughness, loyalty, counters) is emphasised once, for about 150 ms
        string badgeShown;
        float pulseAt = -10f;

        void NoteBadge(string value)
        {
            if (badgeShown != null && value != badgeShown && placed && Time.time - spawnTime > 0.5f) pulseAt = Time.time;
            badgeShown = value;
        }

        void UpdatePulse()
        {
            if (pBadge == null) return;
            float t = Time.time - pulseAt;
            float s = t >= 0f && t < 0.15f ? 1f + 0.28f * Mathf.Sin(t / 0.15f * Mathf.PI) : 1f;
            if (Settings.ReducedMotion) s = 1f;
            pBadge.rectTransform.localScale = Vector3.one * s;
            pCounter.rectTransform.localScale = Vector3.one * s;
        }

        void UpdateShadow(float lift)
        {
            if (Hidden) return;
            var srt = shadow.rectTransform;
            srt.anchorMin = srt.anchorMax = srt.pivot = new Vector2(0.5f, 0.5f);
            srt.anchoredPosition = rt.anchoredPosition + TableView.ShadowOffset(lift);
            srt.localEulerAngles = new Vector3(0, 0, rotation + sway);
            float fade = Mathf.Min(1f, (Time.time - spawnTime) * 4f) * veilFade;
            if (Kind != PieceKind.Card)
            {
                // the piece's own outline with a soft edge, a little larger the higher the piece is lifted
                var size = rt.sizeDelta * rt.localScale.x;
                float pad = 2f * Pieces.SoftPad * size.x / shape.Size.x;
                srt.sizeDelta = (size + new Vector2(pad, pad)) * (1f + 0.22f * lift);
                shadow.color = new Color(0, 0, 0, Mathf.Lerp(0.72f, 0.36f, Mathf.Clamp01(lift)) * fade);
                return;
            }
            // higher cards cast larger, softer, fainter shadows
            float grow = 24f + 50f * lift;
            srt.sizeDelta = rt.sizeDelta * rt.localScale.x + new Vector2(grow, grow);
            float a = Mathf.Lerp(0.62f, 0.32f, Mathf.Clamp01(lift));
            shadow.color = new Color(0, 0, 0, a * fade);
        }

        void LateUpdate()
        {
            // a card dying in this clash goes over everything, after any card still swinging has raised itself (9.11)
            if (Leaving && transform.parent != null && transform.GetSiblingIndex() != transform.parent.childCount - 1) transform.SetAsLastSibling();
        }

        public void OnPointerClick(PointerEventData e)
        {
            // the end of a drag the board took is not a click
            if (dragged) { dragged = false; return; }
            if (Clicked != null) Clicked(this);
        }

        public void OnPointerDown(PointerEventData e) { dragged = false; }

        public void OnBeginDrag(PointerEventData e)
        {
            dragging = DragBegan != null && DragBegan(this, e);
            if (dragging) dragged = true;
        }

        public void OnDrag(PointerEventData e)
        {
            if (dragging && Dragged != null) Dragged(this, e);
        }

        public void OnEndDrag(PointerEventData e)
        {
            if (!dragging) return;
            dragging = false;
            if (DragEnded != null) DragEnded(this, e);
        }

        /// <summary>Let the pointer through to what lies under the card (while it is carried around).</summary>
        public bool PassThrough
        {
            set { if (group != null) group.blocksRaycasts = !value; }
        }

        public void OnPointerEnter(PointerEventData e)
        {
            hovered = true;
            // the pointer lay still and the card slid under it: nobody asked to look at it (9.12)
            SlidUnder = e != null && e.delta.sqrMagnitude < 0.01f;
            // a raised card comes to the front of its neighbours
            if (shadow != null && RaiseOnHover) { siblingBefore = transform.GetSiblingIndex(); transform.SetAsLastSibling(); }
            if (Hovered != null) Hovered(this, true);
        }

        /// <summary>The last time the pointer came onto it, it was the card that moved, not the pointer.</summary>
        public bool SlidUnder { get; private set; }

        public void OnPointerExit(PointerEventData e)
        {
            hovered = false;
            if (siblingBefore >= 0 && siblingBefore < transform.parent.childCount) transform.SetSiblingIndex(siblingBefore);
            siblingBefore = -1;
            if (Hovered != null) Hovered(this, false);
        }
    }
}
