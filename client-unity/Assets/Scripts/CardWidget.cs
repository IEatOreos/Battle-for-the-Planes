// Battle for the Planes - one card on the table. Glides to its target position, turns when tapped,
// glows when it can be played or chosen, and shows a large preview on hover.
// On the table (TableView) a card can be lifted toward the camera: it tilts to face the player and
// its soft shadow slides away from the playmat's sun, so it reads as a real card above the board.
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Planes
{
    public class CardWidget : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        public int Id;
        public JObject Data;
        public System.Action<CardWidget> Clicked;
        public System.Action<CardWidget, bool> Hovered;

        public Vector2 TargetPos;
        public Vector2 TargetSize;
        public float TargetRotation;
        public int TargetOrder;
        /// <summary>Height above the table in metres (0 = lying on it; hand cards hover about 1 m up).</summary>
        public float TargetLift;
        /// <summary>Extra lift while the pointer is over the card.</summary>
        public float HoverLift = 0.25f;

        RectTransform rt;
        Image frame;
        RawImage art;
        Image back;
        Image glow;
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
            // the card body: a rounded rectangle in the card's color
            frame = gameObject.AddComponent<Image>();
            frame.sprite = Skin.Sprite("panel_soft");
            frame.type = Image.Type.Sliced;
            frame.pixelsPerUnitMultiplier = CornerScale;
            frame.color = new Color32(40, 40, 50, 255);

            // a soft halo around the card when it can be played or chosen
            glow = UIKit.Sliced("Glow", transform, "frame_glow", Theme.Aether);
            glow.raycastTarget = false;
            glow.rectTransform.Fill(-24);
            glow.gameObject.SetActive(false);

            // the picture, cut to the card's rounded corners
            var window = UIKit.Sliced("ArtWindow", transform, "panel_soft", Color.white);
            window.pixelsPerUnitMultiplier = CornerScale * 1.15f;
            window.raycastTarget = false;
            window.rectTransform.Fill(2.5f);
            window.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            art = UIKit.Rect("Art", window.transform).gameObject.AddComponent<RawImage>();
            art.rectTransform.Fill();
            art.raycastTarget = false;
            art.enabled = false;

            nameText = UIKit.Label("Name", transform, "", 13, Color.black, TextAnchor.UpperLeft, FontStyle.Bold);
            nameText.rectTransform.Fill(6);
            costText = UIKit.Label("Cost", transform, "", 12, Color.black, TextAnchor.UpperRight);
            costText.rectTransform.Fill(6);
            costText.rectTransform.offsetMax = new Vector2(-6, -22);
            costText.rectTransform.offsetMin = new Vector2(6, 6);
            typeText = UIKit.Label("Type", transform, "", 11, new Color(0, 0, 0, 0.8f), TextAnchor.MiddleLeft);
            typeText.rectTransform.Fill(6);

            ptText = UIKit.Label("PT", transform, "", 20, Color.white, TextAnchor.LowerRight, FontStyle.Bold);
            ptText.rectTransform.Fill(6);
            ptText.gameObject.AddComponent<Outline>().effectColor = Color.black;

            badge = UIKit.Panel("Badge", transform, new Color(0.1f, 0.1f, 0.2f, 0.9f), Theme.Round);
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

        public void Apply(JObject card)
        {
            Data = card;
            bool hidden = card.Value<bool?>("hidden") ?? false;
            back.gameObject.SetActive(hidden);
            if (hidden)
            {
                glow.gameObject.SetActive(false);
                return;
            }
            string name = card.Value<string>("name") ?? "";
            tint = Playmats.Current.CardTint;
            frame.color = Theme.CardFrame(card.Value<string>("colors")) * tint;
            nameText.text = name;
            costText.text = FormatCost(card.Value<string>("manaCost"));
            typeText.text = card.Value<string>("typeLine");
            if (card.Value<bool?>("isCreature") == true)
            {
                int dmg = card.Value<int?>("damage") ?? 0;
                ptText.text = card.Value<int>("power") + "/" + (card.Value<int>("toughness") - dmg);
                ptText.color = dmg > 0 ? Theme.Danger : Color.white;
            }
            else if (card["loyalty"] != null && card["loyalty"].Type != JTokenType.Null)
            {
                ptText.text = "◆" + card.Value<string>("loyalty");
                ptText.color = Theme.Brass;
            }
            else ptText.text = "";

            // Counters badge (e.g. +1/+1 x3)
            var counters = card["counters"] as JObject;
            int total = 0;
            string first = null;
            if (counters != null)
                foreach (var p in counters.Properties())
                {
                    total += (int)p.Value;
                    if (first == null) first = p.Name;
                }
            badge.gameObject.SetActive(total > 0);
            if (total > 0) badgeText.text = total.ToString();

            // Glow: teal = you can play/activate it, amber = you can choose it right now.
            bool selectable = card.Value<bool?>("selectable") == true;
            bool chosen = card.Value<bool?>("chosen") == true;
            bool actionable = card.Value<bool?>("actionable") == true;
            glow.gameObject.SetActive(selectable || chosen || actionable);
            glowColor = chosen ? Color.white : selectable ? Theme.Ember : Theme.Aether;

            string key = name + "|" + card.Value<string>("setCode");
            if (key != artKey && CardImages.Instance != null)
            {
                artKey = key;
                hasArt = false;
                art.enabled = false;
                bool faceDown = card.Value<bool?>("faceDown") == true;
                if (!faceDown)
                    CardImages.Instance.Request(name, card.Value<string>("setCode"), tex =>
                    {
                        if (this == null || artKey != key) return;
                        art.texture = tex;
                        art.color = tint;
                        art.enabled = true;
                        hasArt = true;
                        nameText.enabled = costText.enabled = typeText.enabled = false;
                    });
            }
            if (!hasArt) nameText.enabled = costText.enabled = typeText.enabled = true;
        }

        public static string FormatCost(string cost)
        {
            if (string.IsNullOrEmpty(cost) || cost == "no cost") return "";
            return cost.Replace("{", "").Replace("}", " ").Trim();
        }

        void Update()
        {
            float k = 1f - Mathf.Exp(-Time.deltaTime * Settings.CardGlide);
            if (!placed)
            {
                rt.anchoredPosition = TargetPos;
                rt.sizeDelta = TargetSize * 0.6f;
                placed = true;
            }
            rt.anchoredPosition = Vector2.Lerp(rt.anchoredPosition, TargetPos, k);
            rt.sizeDelta = Vector2.Lerp(rt.sizeDelta, TargetSize, k);
            rotation = Mathf.LerpAngle(rotation, TargetRotation, k);
            lift = Mathf.Lerp(lift, TargetLift + (hovered ? HoverLift : 0f), k);
            if (shadow == null)
                rt.localEulerAngles = new Vector3(0, 0, rotation);
            else
            {
                // on the table: raise toward the camera and tilt the top edge back to face the player
                float tilt = -12f * Mathf.Clamp01(lift);
                rt.localEulerAngles = new Vector3(tilt, 0, rotation);
                var lp = rt.localPosition;
                rt.localPosition = new Vector3(lp.x, lp.y, -lift * TableView.UnitsPerMetre);
                UpdateShadow();
            }
            if (glow.gameObject.activeSelf)
            {
                var c = glowColor;
                c.a = 0.62f + 0.38f * Mathf.Sin((Time.time - spawnTime) * 5f);
                glow.color = c;
            }
            float scale = Mathf.Min(1f, (Time.time - spawnTime) * 5f);
            nameText.fontSize = Mathf.Max(9, (int)(TargetSize.x / 10f));
            rt.localScale = Vector3.one * Mathf.Lerp(0.6f, 1f, scale);
        }

        void UpdateShadow()
        {
            var srt = shadow.rectTransform;
            srt.anchorMin = srt.anchorMax = srt.pivot = new Vector2(0.5f, 0.5f);
            srt.anchoredPosition = rt.anchoredPosition + TableView.ShadowOffset(lift);
            // higher cards cast larger, softer, fainter shadows
            float grow = 24f + 50f * lift;
            srt.sizeDelta = rt.sizeDelta * rt.localScale.x + new Vector2(grow, grow);
            srt.localEulerAngles = new Vector3(0, 0, rotation);
            float a = Mathf.Lerp(0.62f, 0.32f, Mathf.Clamp01(lift));
            shadow.color = new Color(0, 0, 0, a * Mathf.Min(1f, (Time.time - spawnTime) * 4f));
        }

        public void OnPointerClick(PointerEventData e) { if (Clicked != null) Clicked(this); }

        public void OnPointerEnter(PointerEventData e)
        {
            hovered = true;
            // a raised card comes to the front of its neighbours
            if (shadow != null) { siblingBefore = transform.GetSiblingIndex(); transform.SetAsLastSibling(); }
            if (Hovered != null) Hovered(this, true);
        }

        public void OnPointerExit(PointerEventData e)
        {
            hovered = false;
            if (siblingBefore >= 0 && siblingBefore < transform.parent.childCount) transform.SetSiblingIndex(siblingBefore);
            siblingBefore = -1;
            if (Hovered != null) Hovered(this, false);
        }
    }
}
