// Battle for the Planes - the opening hand (9.3, approved 2026-12-22). While the game deals and players decide on
// their hands, the table is dimmed and the hand lies in a row across the middle of the screen, every card whole, so
// costs and play order read together:
//
//   OPENING HAND  /  You go first  /  7 cards                        Mulligan   Keep 7
//   after a paid redraw: seven new cards                             Mulligan   Keep 6
//   after Keep 6: "1 of 1 selected · Bottom of library", click the card to put on the bottom, Confirm 1 card
//   then: waiting for the other players, until the first turn starts.
//
// It is only a view of the engine's own prompt (Board.ApplyState feeds it): Keep and Mulligan are Forge's OK and
// Cancel, a click on a card selects it, Confirm is OK and Auto is Forge's own Auto. The count of cards a keep costs
// comes from the engine ("keepBottom", the London mulligan in this server), never from the client. A button pressed
// once stays pressed until the engine's next prompt, so a quick double click can't answer twice. Hovering a card
// holds it up larger in place (inspection); the board's opening sounds play as before (Board/BattleCues).
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Planes
{
    public class OpeningHand
    {
        public enum Stage { Decide, Bottom, Waiting }

        static readonly Vector2 CardSize = new Vector2(206, 288);
        const float Gap = 16f, RowY = -6f;
        static readonly Color Gold = new Color32(255, 210, 84, 255);

        readonly RectTransform root, row;
        readonly CanvasGroup group;
        readonly Text caption, heading, sub;
        readonly Button keep, mulligan, confirm, auto;
        readonly Action<int> pickCard;
        readonly Action<int, bool> cardHover;
        readonly Dictionary<int, RectTransform> cards = new Dictionary<int, RectTransform>();
        readonly Dictionary<int, Image> marks = new Dictionary<int, Image>();
        readonly Dictionary<int, Button> picks = new Dictionary<int, Button>();
        readonly Image veil;
        readonly RectTransform flying;
        string shownKey, pressedFor, promptKey;
        int hovered = -1;

        public bool Shown { get { return root.gameObject.activeSelf; } }
        /// <summary>It is going: the veil lifts and its cards travel to the hand and the library.</summary>
        public bool Exiting { get { return exiting; } }

        /// <summary>Where your library lies on screen, in this view's units (the cards sent to the bottom go there).</summary>
        public Func<Vector2?> LibraryPoint;
        /// <summary>Where a card of your hand lies on the table, in this view's units (the kept cards settle there).</summary>
        public Func<int, Pose?> HandBox;
        /// <summary>How a card lies on screen, in this view's units (the hand is a fan: its cards are turned).</summary>
        public struct Pose { public Vector2 Center, Size; public float Angle; }
        /// <summary>Called as this view lets go of a kept card: the one in your hand takes its place in the same frame.</summary>
        public Action<int> HandLanded;
        /// <summary>Called as each card sent to the bottom reaches the library (its count can go up then).</summary>
        public Action ReturnLanded;
        /// <summary>Cards on their way to the library now: the library's count waits for them.</summary>
        public int Returning { get; private set; }

        /// <summary>This card is showing here (in the row, or on its way to the hand): the table's copy of it stays out of
        /// sight meanwhile, so a card never shows twice (9.11).</summary>
        public bool Holds(int id) { return cards.ContainsKey(id) || travelling.Contains(id); }
        public RectTransform Root { get { return root; } }

        public OpeningHand(RectTransform parent, Action<int> pickCard, Action<int, bool> cardHover,
                           Action keepAction, Action mulliganAction, Action confirmAction, Action autoAction, Action<string> buttonHover)
        {
            this.pickCard = pickCard;
            this.cardHover = cardHover;
            root = UIKit.Rect("OpeningHand", parent).Fill();
            // it comes up once the loading screen has gone, never through it (one handoff to the table)
            group = root.gameObject.AddComponent<CanvasGroup>();
            root.gameObject.AddComponent<Ticker>().Tick = () =>
            {
                float target = PlanesApp.LoadingShown ? 0f : 1f;
                group.alpha = Mathf.MoveTowards(group.alpha, target, Time.unscaledDeltaTime / 0.25f);
                Settle();
                Fly();
            };
            // the table goes dark behind the hand, and nothing under it can be clicked
            veil = UIKit.Panel("Veil", root, new Color(0.02f, 0.03f, 0.07f, 0.82f));
            veil.rectTransform.Fill();
            veil.raycastTarget = true;

            caption = UIKit.Label("Caption", root, "◆   O P E N I N G   H A N D   ◆", 17, Theme.Brass, TextAnchor.MiddleCenter, FontStyle.Bold);
            caption.rectTransform.Place(0, 310, 900, 28);
            heading = UIKit.Title("Heading", root, "", 54, Theme.Text);
            heading.rectTransform.Place(0, 252, 1400, 76);
            heading.verticalOverflow = VerticalWrapMode.Overflow;
            MenuKit.Shadowed(heading);
            sub = UIKit.Label("Sub", root, "", 24, new Color32(200, 206, 230, 255), TextAnchor.MiddleCenter);
            sub.supportRichText = true;
            sub.rectTransform.Place(0, 198, 1400, 36);
            foreach (var t in new[] { caption, sub }) t.raycastTarget = false;
            heading.raycastTarget = false;

            row = UIKit.Rect("Cards", root);
            row.Place(0, RowY, 10, 10);
            // cards on their way out of the row (to the library, or into the hand), above everything here
            flying = UIKit.Rect("Flying", root).Fill();

            mulligan = MenuKit.GlowPill("Mulligan", root, "Mulligan", () => Press(mulliganAction), new Color32(58, 66, 168, 255), 24);
            mulligan.GetComponent<RectTransform>().Place(-150, -248, 250, 60);
            keep = MenuKit.GlowPill("Keep", root, "Keep 7", () => Press(keepAction), new Color32(255, 122, 28, 255), 24);
            keep.GetComponent<RectTransform>().Place(150, -248, 250, 60);
            confirm = MenuKit.GlowPill("Confirm", root, "Confirm", () => Press(confirmAction), new Color32(255, 122, 28, 255), 24);
            confirm.GetComponent<RectTransform>().Place(0, -248, 300, 60);
            auto = MenuKit.GlowPill("Auto", root, "Auto", () => Press(autoAction), new Color32(58, 66, 168, 255), 18);
            auto.GetComponent<RectTransform>().Place(250, -248, 140, 46);
            keep.gameObject.AddComponent<HoverRelay>().OnHover = on => { if (on && keep.interactable) buttonHover("Keep"); };
            mulligan.gameObject.AddComponent<HoverRelay>().OnHover = on => { if (on && mulligan.interactable) buttonHover("Mulligan"); };
            root.gameObject.SetActive(false);
        }

        /// <summary>A button sends once: it stays pressed until the engine asks again (a new prompt key).</summary>
        void Press(Action action)
        {
            if (pressedFor != null && pressedFor == promptKey) return;
            pressedFor = promptKey;
            SetButtons(false);
            if (action != null) action();
        }

        void SetButtons(bool on)
        {
            foreach (var b in new[] { keep, mulligan, confirm, auto })
            {
                if (!b.gameObject.activeSelf) continue;
                b.interactable = on && b.interactable;
                MenuKit.SetPillGlow(b, b.interactable);
            }
        }

        /// <summary>Shows the hand. <paramref name="key"/> names the engine's prompt: a button pressed under one key
        /// stays pressed until the key changes.</summary>
        public void Show(Stage stage, string key, string headingText, string subText, List<JObject> hand, HashSet<int> chosen,
                         int keepCount, bool canKeep, bool canMulligan, bool confirmOn, bool autoOn, int required)
        {
            // the game asks again while it was going: it is back at once, not faded in over a hand that has just gone
            bool back = exiting;
            if (exiting) FinishExit();
            bool fresh = !root.gameObject.activeSelf && !back;
            root.gameObject.SetActive(true);
            root.SetAsLastSibling();
            if (fresh) group.alpha = 0f;      // fades in (see the ticker), after any loading screen
            promptKey = key;
            heading.text = headingText;
            sub.text = subText;
            Lay(hand, chosen, stage == Stage.Bottom);

            bool decide = stage == Stage.Decide, bottom = stage == Stage.Bottom;
            keep.gameObject.SetActive(decide);
            mulligan.gameObject.SetActive(decide && canMulligan);
            confirm.gameObject.SetActive(bottom);
            auto.gameObject.SetActive(bottom && autoOn);
            keep.GetComponent<RectTransform>().anchoredPosition = new Vector2(decide && canMulligan ? 150 : 0, -248);
            confirm.GetComponent<RectTransform>().anchoredPosition = new Vector2(autoOn ? -60 : 0, -248);
            auto.GetComponent<RectTransform>().anchoredPosition = new Vector2(150, -248);
            if (decide) MenuKit.SetPill(keep, "Keep " + keepCount, new Color32(255, 122, 28, 255));
            if (bottom) MenuKit.SetPill(confirm, "Confirm " + required + (required == 1 ? " card" : " cards"),
                                        confirmOn ? (Color)new Color32(255, 122, 28, 255) : (Color)new Color32(58, 62, 92, 255));
            bool pressed = pressedFor != null && pressedFor == key;
            keep.interactable = canKeep && !pressed;
            mulligan.interactable = canMulligan && !pressed;
            confirm.interactable = confirmOn && !pressed;
            auto.interactable = autoOn && !pressed;
            foreach (var b in new[] { keep, mulligan, confirm, auto }) MenuKit.SetPillGlow(b, b.interactable);
        }

        /// <summary>The first turn has begun: the hand goes. Cards the game no longer has in your hand (sent to the bottom)
        /// travel to your library face down; the ones you kept travel once, straight to their places in your hand, as
        /// the dark veil lifts (9.11). <paramref name="kept"/>: your hand now; null, or <paramref name="instant"/>,
        /// just closes it (leaving the game).</summary>
        public void Hide(ICollection<int> kept = null, bool instant = false)
        {
            if (!root.gameObject.activeSelf || exiting) { if (instant && exiting) FinishExit(); return; }
            if (hovered >= 0) { cardHover(hovered, false); hovered = -1; }
            pressedFor = null;
            if (instant || kept == null || group.alpha < 0.05f)
            {
                if (!instant && kept != null)
                    foreach (var id in cards.Keys.ToList()) if (kept.Contains(id)) letGo.Add(id);
                FinishExit();
                return;
            }
            exiting = true;
            exitAt = Time.unscaledTime;
            veil.raycastTarget = true;        // nothing under it takes a click until it has gone
            foreach (var b in new[] { keep, mulligan, confirm, auto }) b.interactable = false;
            foreach (var id in cards.Keys.ToList())
            {
                if (kept.Contains(id)) ToHand(id);
                else ToLibrary(id);
            }
        }

        bool exiting;
        float exitAt;
        /// <summary>The veil lifts, and the words and buttons fade, over this long as the cards travel.</summary>
        const float ExitTime = 0.42f, ReturnTime = 0.46f;

        static void Fade(Component c, float alpha)
        {
            var g = c.GetComponent<CanvasGroup>();
            if (g == null) g = c.gameObject.AddComponent<CanvasGroup>();
            g.alpha = alpha;
        }

        void FinishExit()
        {
            exiting = false;
            foreach (var f in flights)
            {
                if (f.Rt != null) { f.Rt.gameObject.SetActive(false); UnityEngine.Object.Destroy(f.Rt.gameObject); }
                if (!f.Library) letGo.Add(f.Id);
            }
            flights.Clear();
            travelling.Clear();
            if (Returning > 0) { Returning = 0; if (ReturnLanded != null) ReturnLanded(); }
            UIKit.Clear(row);
            cards.Clear();
            lifted.Clear();
            marks.Clear();
            picks.Clear();
            shownKey = null;
            group.alpha = 1f;
            veil.color = new Color(veil.color.r, veil.color.g, veil.color.b, 0.82f);
            foreach (var t in new Graphic[] { caption, heading, sub }) t.color = new Color(t.color.r, t.color.g, t.color.b, 1f);
            foreach (var b in new[] { keep, mulligan, confirm, auto }) { Fade(b, 1f); b.transform.localScale = Vector3.one; }
            root.gameObject.SetActive(false);
            foreach (int id in letGo) if (HandLanded != null) HandLanded(id);
            letGo.Clear();
        }
        readonly List<int> letGo = new List<int>();

        // ---- cards leaving the row: to the library (face down) or into the hand
        class Flight
        {
            public RectTransform Rt;
            public int Id;
            public Vector2 From, FromSize;
            public Func<Vector2?> To;
            public Func<Vector2?> ToSize;
            public float Start, Time;
            public bool Library;
            public CanvasGroup Group;
            public GameObject Back;
            public Vector2? LastTo, LastSize;
            public Func<float?> ToAngle;
            public float LastAngle;
        }
        readonly List<Flight> flights = new List<Flight>();
        readonly HashSet<int> travelling = new HashSet<int>();

        Flight Lift(int id, bool library, float seconds)
        {
            RectTransform holder;
            if (!cards.TryGetValue(id, out holder) || holder == null) return null;
            cards.Remove(id);
            marks.Remove(id);
            lifted.Remove(id);
            picks.Remove(id);
            // out of the row, at the very spot it was (nothing jumps)
            Vector2 at = (Vector2)root.InverseTransformPoint(holder.TransformPoint(Vector3.zero));
            Vector2 size = holder.rect.size * holder.localScale.x;
            holder.SetParent(flying, false);
            holder.localScale = Vector3.one;
            holder.anchorMin = holder.anchorMax = holder.pivot = new Vector2(0.5f, 0.5f);
            holder.anchoredPosition = at;
            holder.sizeDelta = size;
            foreach (var g in holder.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
            var mark = holder.Find("Chosen");
            if (mark != null) mark.gameObject.SetActive(false);
            var f = new Flight { Rt = holder, Id = id, From = at, FromSize = size, Start = Time.unscaledTime, Time = seconds, Library = library,
                                 Group = holder.gameObject.AddComponent<CanvasGroup>() };
            flights.Add(f);
            travelling.Add(id);
            return f;
        }

        /// <summary>A card sent to the bottom goes to your library: it turns face down on the way and sinks into the pile.
        /// Reduced motion: it fades where it is. Several go one after another, so the library's count goes up card by card.</summary>
        void ToLibrary(int id)
        {
            var f = Lift(id, true, Settings.ReducedMotion ? 0.16f : ReturnTime);
            if (f == null) return;
            float gap = Settings.ReducedMotion ? 0.07f : 0.12f, now = Time.unscaledTime;
            f.Start = Mathf.Max(now, Mathf.Min(lastReturn + gap, now + 0.36f));
            lastReturn = f.Start;
            Returning++;
            f.To = LibraryPoint;
            f.ToSize = () => f.FromSize * 0.34f;
            var back = UIKit.Panel("Back", f.Rt, Color.white, Theme.CardBack);
            back.rectTransform.Fill();
            back.raycastTarget = false;
            back.gameObject.SetActive(false);
            f.Back = back.gameObject;
        }

        float lastReturn = -10f;

        /// <summary>A kept card goes straight to its place in your hand, once, and is whole all the way: the real one takes
        /// over in the frame it arrives (9.12). Reduced motion: it stays where it is while the veil lifts, then the hand
        /// shows it.</summary>
        void ToHand(int id)
        {
            var f = Lift(id, false, Settings.ReducedMotion ? 0.16f : ExitTime);
            if (f == null) return;
            f.To = () => { var b = HandBox != null ? HandBox(id) : null; return b != null ? b.Value.Center : (Vector2?)null; };
            f.ToSize = () => { var b = HandBox != null ? HandBox(id) : null; return b != null ? b.Value.Size : (Vector2?)null; };
            f.ToAngle = () => { var b = HandBox != null ? HandBox(id) : null; return b != null ? b.Value.Angle : (float?)null; };
        }

        void Fly()
        {
            float now = Time.unscaledTime;
            bool reduced = Settings.ReducedMotion;
            if (exiting)
            {
                // the veil, words and buttons go as the cards travel
                float u = Mathf.Clamp01((now - exitAt) / (reduced ? 0.16f : ExitTime));
                veil.color = new Color(veil.color.r, veil.color.g, veil.color.b, 0.82f * (1f - u));
                foreach (var t in new Graphic[] { caption, heading, sub })
                    t.color = new Color(t.color.r, t.color.g, t.color.b, 1f - u);
                foreach (var b in new[] { keep, mulligan, confirm, auto })
                    if (b.gameObject.activeSelf) b.transform.localScale = Vector3.one * (1f - 0.1f * u);
                foreach (var b in new[] { keep, mulligan, confirm, auto }) Fade(b, 1f - u);
            }
            for (int i = flights.Count - 1; i >= 0; i--)
            {
                var f = flights[i];
                if (f.Rt == null) { flights.RemoveAt(i); travelling.Remove(f.Id); continue; }
                float u = Mathf.Clamp01((now - f.Start) / f.Time), e = u * u * (3f - 2f * u);
                Vector2? to = f.To != null ? f.To() : null;
                Vector2? size = f.ToSize != null ? f.ToSize() : null;
                if (to != null) f.LastTo = to;
                if (size != null) f.LastSize = size;
                float? angle = f.ToAngle != null ? f.ToAngle() : null;
                if (angle != null) f.LastAngle = angle.Value;
                if (reduced || f.LastTo == null)
                {
                    // in place: a card for the library simply fades; a kept one stays until the hand has it
                    f.Group.alpha = f.Library ? 1f - e : 1f;
                }
                else
                {
                    Vector2 p = Vector2.Lerp(f.From, f.LastTo.Value, e);
                    // a small rise on the way to the library, so it reads as lifted off the row and put away
                    if (f.Library) p += new Vector2(0, 60f * Mathf.Sin(Mathf.PI * e));
                    f.Rt.anchoredPosition = p;
                    f.Rt.sizeDelta = Vector2.Lerp(f.FromSize, f.LastSize ?? f.FromSize, e);
                    if (f.Library)
                    {
                        // it turns over halfway (a squeeze across, the back comes up) and sinks into the pile at the end
                        float turn = Mathf.Abs(Mathf.Cos(Mathf.PI * Mathf.Clamp01(u / 0.6f)));
                        f.Rt.localScale = new Vector3(u < 0.6f ? Mathf.Max(0.05f, turn) : 1f, 1f, 1f);
                        if (f.Back != null && u >= 0.3f && !f.Back.activeSelf) f.Back.SetActive(true);
                        f.Group.alpha = u < 0.8f ? 1f : 1f - (u - 0.8f) / 0.2f;
                    }
                    else f.Rt.localEulerAngles = new Vector3(0, 0, Mathf.LerpAngle(0f, f.LastAngle, e));
                }
                if (u < 1f) continue;
                f.Rt.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(f.Rt.gameObject);
                flights.RemoveAt(i);
                travelling.Remove(f.Id);
                if (!f.Library && HandLanded != null) HandLanded(f.Id);
                if (f.Library && Returning > 0)
                {
                    Returning--;
                    if (ReturnLanded != null) ReturnLanded();
                }
            }
            if (exiting && flights.Count == 0 && now - exitAt >= (reduced ? 0.16f : ExitTime)) FinishExit();
        }

        /// <summary>The cards in a row across the middle, in hand order; the ones chosen for the bottom raised with a
        /// gold frame. Rebuilt only when new cards come (a redraw); cards that leave (sent to the bottom) travel to the
        /// library and the rest stay where they are, so the hand settles once, into the hand (9.11).</summary>
        void Lay(List<JObject> hand, HashSet<int> chosen, bool clickable)
        {
            var ids = hand.Select(c => c.Value<int>("id")).ToList();
            string key = string.Join(",", ids);
            if (key != shownKey && shownKey != null && ids.Count < cards.Count && ids.All(cards.ContainsKey))
            {
                // the same hand less the cards sent to the bottom: those go to the library, the rest stay put
                shownKey = key;
                foreach (var id in cards.Keys.Where(k => !ids.Contains(k)).ToList()) ToLibrary(id);
            }
            foreach (var kv in picks) if (kv.Value != null) kv.Value.interactable = clickable;
            if (key != shownKey)
            {
                shownKey = key;
                UIKit.Clear(row);
                cards.Clear();
                lifted.Clear();
                marks.Clear();
                picks.Clear();
                int n = hand.Count;
                float w = CardSize.x, step = w + Gap, scale = n * step - Gap > 1760f ? 1760f / (n * step - Gap) : 1f;
                for (int i = 0; i < n; i++)
                {
                    var c = hand[i];
                    int id = c.Value<int>("id");
                    var holder = UIKit.Rect("Card " + id, row);
                    holder.Place((i - (n - 1) / 2f) * step * scale, 0, CardSize.x * scale, CardSize.y * scale);
                    var mark = UIKit.Sliced("Chosen", holder, "frame", Gold);
                    mark.fillCenter = false;
                    mark.rectTransform.Fill(-7);
                    mark.raycastTarget = false;
                    mark.gameObject.SetActive(false);
                    marks[id] = mark;
                    var face = UIKit.Sliced("Face", holder, "panel_soft", new Color32(34, 36, 52, 255));
                    face.pixelsPerUnitMultiplier = 1.2f;
                    face.rectTransform.Fill();
                    face.gameObject.AddComponent<Mask>().showMaskGraphic = true;
                    var name = UIKit.Label("Name", face.transform, (c.Value<string>("name") ?? "") + "\n" +
                        CardWidget.FormatCost(c.Value<string>("manaCost")), 18, Theme.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
                    name.rectTransform.Fill(12);
                    name.raycastTarget = false;
                    var art = UIKit.Rect("Art", face.transform).gameObject.AddComponent<RawImage>();
                    art.rectTransform.Fill();
                    art.raycastTarget = false;
                    art.enabled = false;
                    if (CardImages.Instance != null)
                        CardImages.Instance.Request(c.Value<string>("name"), CardImages.SetOf(c, "setCode"), tex =>
                        {
                            if (art == null) return;
                            art.texture = tex;
                            art.enabled = true;
                            name.enabled = false;
                        }, "normal", true, c.Value<bool?>("token") == true);
                    face.raycastTarget = true;
                    int cardId = id;
                    var relay = face.gameObject.AddComponent<HoverRelay>();
                    relay.OnHover = on =>
                    {
                        // held up larger in place, over its neighbours, while the pointer is on it
                        holder.localScale = Vector3.one * (on ? 1.32f : 1f);
                        if (on) holder.SetAsLastSibling();
                        if (on) hovered = cardId; else if (hovered == cardId) hovered = -1;
                        cardHover(cardId, on);
                    };
                    {
                        // a card is clicked to choose it for the bottom (only while that is asked)
                        var b = face.gameObject.AddComponent<Button>();
                        b.transition = Selectable.Transition.None;
                        b.onClick.AddListener(() => { if (!exiting) pickCard(cardId); });
                        b.interactable = clickable;
                        picks[id] = b;
                    }
                    cards[id] = holder;
                }
                MenuKit.FadeIn(row, 0.2f, -12f);
            }
            foreach (var kv in cards)
            {
                bool on = chosen != null && chosen.Contains(kv.Key);
                marks[kv.Key].gameObject.SetActive(on);
                lifted[kv.Key] = on;
            }
        }

        /// <summary>A card chosen for the bottom rises 20 units with its gold frame; taken back, it settles again. Both
        /// ease over about 150 ms from wherever the card is, so a quick choose-and-undo reverses smoothly.</summary>
        readonly Dictionary<int, bool> lifted = new Dictionary<int, bool>();

        void Settle()
        {
            float k = Settings.ReducedMotion ? 1f : 1f - Mathf.Exp(-Time.unscaledDeltaTime * 18f);
            foreach (var kv in cards)
            {
                if (kv.Value == null) continue;
                bool on;
                lifted.TryGetValue(kv.Key, out on);
                var p = kv.Value.anchoredPosition;
                kv.Value.anchoredPosition = new Vector2(p.x, Mathf.Lerp(p.y, on ? 20f : 0f, k));
            }
        }
    }
}
