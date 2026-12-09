// Battle for the Planes - one card on the table. Glides to its target position, tilts when tapped,
// glows when it can be played or chosen, and shows a large preview on hover.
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

        RectTransform rt;
        Image frame;
        RawImage art;
        Image back;
        Outline glow;
        Text nameText, costText, typeText, ptText, badgeText;
        Image badge;
        string artKey;
        bool hasArt;
        float spawnTime;
        bool placed;

        public static CardWidget Create(Transform parent, int id)
        {
            var rt = UIKit.Rect("Card " + id, parent);
            var w = rt.gameObject.AddComponent<CardWidget>();
            w.Id = id;
            w.Build();
            return w;
        }

        void Build()
        {
            rt = (RectTransform)transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            frame = gameObject.AddComponent<Image>();
            frame.color = new Color32(40, 40, 50, 255);
            glow = gameObject.AddComponent<Outline>();
            glow.effectDistance = new Vector2(5, -5);
            glow.enabled = false;

            art = UIKit.Rect("Art", transform).gameObject.AddComponent<RawImage>();
            art.rectTransform.Fill(3);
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
                glow.enabled = false;
                return;
            }
            string name = card.Value<string>("name") ?? "";
            frame.color = Theme.CardFrame(card.Value<string>("colors"));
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
            glow.enabled = selectable || chosen || actionable;
            glow.effectColor = chosen ? Color.white : selectable ? Theme.Ember : Theme.Aether;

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
            float k = 1f - Mathf.Exp(-Time.deltaTime * 12f);
            if (!placed)
            {
                rt.anchoredPosition = TargetPos;
                rt.sizeDelta = TargetSize * 0.6f;
                placed = true;
            }
            rt.anchoredPosition = Vector2.Lerp(rt.anchoredPosition, TargetPos, k);
            rt.sizeDelta = Vector2.Lerp(rt.sizeDelta, TargetSize, k);
            float z = Mathf.LerpAngle(rt.localEulerAngles.z, TargetRotation, k);
            rt.localEulerAngles = new Vector3(0, 0, z);
            if (glow.enabled)
            {
                var c = glow.effectColor;
                c.a = 0.6f + 0.4f * Mathf.Sin((Time.time - spawnTime) * 5f);
                glow.effectColor = c;
            }
            float scale = Mathf.Min(1f, (Time.time - spawnTime) * 5f);
            nameText.fontSize = Mathf.Max(9, (int)(TargetSize.x / 10f));
            rt.localScale = Vector3.one * Mathf.Lerp(0.6f, 1f, scale);
        }

        public void OnPointerClick(PointerEventData e) => Clicked?.Invoke(this);
        public void OnPointerEnter(PointerEventData e) => Hovered?.Invoke(this, true);
        public void OnPointerExit(PointerEventData e) => Hovered?.Invoke(this, false);
    }
}
