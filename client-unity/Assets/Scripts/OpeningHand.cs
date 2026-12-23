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
        string shownKey, pressedFor, promptKey;
        int hovered = -1;

        public bool Shown { get { return root.gameObject.activeSelf; } }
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
            };
            // the table goes dark behind the hand, and nothing under it can be clicked
            var veil = UIKit.Panel("Veil", root, new Color(0.02f, 0.03f, 0.07f, 0.82f));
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
            bool fresh = !root.gameObject.activeSelf;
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

        public void Hide()
        {
            if (!root.gameObject.activeSelf) return;
            root.gameObject.SetActive(false);
            if (hovered >= 0) { cardHover(hovered, false); hovered = -1; }
            pressedFor = null;
        }

        /// <summary>The cards in a row across the middle, in hand order; the ones chosen for the bottom raised with a
        /// gold frame. Rebuilt only when the cards themselves change.</summary>
        void Lay(List<JObject> hand, HashSet<int> chosen, bool clickable)
        {
            string key = string.Join(",", hand.Select(c => c.Value<int>("id"))) + (clickable ? "|pick" : "");
            if (key != shownKey)
            {
                shownKey = key;
                UIKit.Clear(row);
                cards.Clear();
                lifted.Clear();
                marks.Clear();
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
                    if (clickable)
                    {
                        var b = face.gameObject.AddComponent<Button>();
                        b.transition = Selectable.Transition.None;
                        b.onClick.AddListener(() => pickCard(cardId));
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
