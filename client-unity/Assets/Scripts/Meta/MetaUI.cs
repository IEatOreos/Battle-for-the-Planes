// Battle for the Planes - pieces shared by the menu's pages: the one hover tooltip, the stack of overlays
// (Inbox, Options, Settings...) that Back or Esc closes one at a time, reward chips, progress bars and a
// small tween. Each piece keeps its art, text and click target on separate children (see ArtSlots.cs).
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Planes
{
    /// <summary>The single hover tooltip: anchored to the element under the mouse, never blocking clicks, kept
    /// on screen. Showing it for one element replaces whatever it showed for another.</summary>
    public class Tooltip
    {
        public enum Side { Below, Above, Left, Right }
        readonly RectTransform layer;
        RectTransform box;
        Component owner;

        public Tooltip(RectTransform layer) { this.layer = layer; }

        public bool Visible { get { return box != null; } }

        public void Show(Component anchor, string title, string body, JArray rewards = null, string footer = null,
                         Side side = Side.Below, float width = 360)
        {
            Hide();
            if (anchor == null) return;
            owner = anchor;
            box = UIKit.Rect("Tooltip", layer);
            var art = UIKit.Rect("Art", box).Fill();
            var bg = MenuKit.RoundPanel("Back", art, new Color32(8, 9, 22, 246));
            bg.rectTransform.Fill();
            bg.raycastTarget = false;
            var edge = UIKit.Sliced("Edge", art, "frame", new Color(Theme.Brass.r, Theme.Brass.g, Theme.Brass.b, 0.55f));
            edge.fillCenter = false;
            edge.raycastTarget = false;
            edge.rectTransform.Fill(-1);
            var text = UIKit.Rect("Text", box).Fill();

            float y = -14, pad = 18;
            if (!string.IsNullOrEmpty(title))
            {
                var t = UIKit.Label("Title", text, title, 21, Theme.Brass, TextAnchor.UpperLeft, FontStyle.Bold);
                t.rectTransform.anchorMin = new Vector2(0, 1); t.rectTransform.anchorMax = new Vector2(1, 1);
                t.rectTransform.pivot = new Vector2(0.5f, 1);
                t.rectTransform.offsetMin = new Vector2(pad, 0); t.rectTransform.offsetMax = new Vector2(-pad, 0);
                t.rectTransform.anchoredPosition = new Vector2(0, y);
                t.rectTransform.sizeDelta = new Vector2(-2 * pad, 28);
                y -= 32;
            }
            if (!string.IsNullOrEmpty(body))
            {
                int lines = EstimateLines(body, width - 2 * pad, 18);
                var b = UIKit.Label("Body", text, body, 18, Theme.Text, TextAnchor.UpperLeft);
                b.supportRichText = true;
                b.rectTransform.anchorMin = new Vector2(0, 1); b.rectTransform.anchorMax = new Vector2(1, 1);
                b.rectTransform.pivot = new Vector2(0.5f, 1);
                b.rectTransform.anchoredPosition = new Vector2(0, y);
                b.rectTransform.sizeDelta = new Vector2(-2 * pad, lines * 23);
                y -= lines * 23 + 6;
            }
            if (rewards != null && rewards.Count > 0)
            {
                foreach (var r in rewards.OfType<JObject>())
                {
                    var chip = MetaUI.RewardChip(text, r, width - 2 * pad);
                    chip.anchorMin = chip.anchorMax = new Vector2(0.5f, 1);
                    chip.anchoredPosition = new Vector2(0, y - 18);
                    y -= 40;
                }
                y -= 4;
            }
            if (!string.IsNullOrEmpty(footer))
            {
                var f = UIKit.Label("Footer", text, footer, 16, Theme.Aether, TextAnchor.UpperLeft, FontStyle.Italic);
                f.supportRichText = true;
                f.rectTransform.anchorMin = new Vector2(0, 1); f.rectTransform.anchorMax = new Vector2(1, 1);
                f.rectTransform.pivot = new Vector2(0.5f, 1);
                f.rectTransform.anchoredPosition = new Vector2(0, y);
                int lines = EstimateLines(footer, width - 2 * pad, 16);
                f.rectTransform.sizeDelta = new Vector2(-2 * pad, lines * 21);
                y -= lines * 21 + 4;
            }
            float h = -y + 10;
            box.sizeDelta = new Vector2(width, h);
            Position(anchor.GetComponent<RectTransform>() ?? anchor.transform as RectTransform, side, width, h);
        }

        static int EstimateLines(string s, float width, int size)
        {
            string plain = System.Text.RegularExpressions.Regex.Replace(s ?? "", "<[^>]+>", "");
            int perLine = Mathf.Max(8, (int)(width / (size * 0.47f)));
            return plain.Split('\n').Sum(l => Mathf.Max(1, Mathf.CeilToInt(l.Length / (float)perLine)));
        }

        void Position(RectTransform anchor, Side side, float w, float h)
        {
            if (anchor == null) return;
            Vector3 c = layer.InverseTransformPoint(anchor.position);
            var size = anchor.rect.size;
            float x = c.x, y = c.y;
            const float gap = 12;
            switch (side)
            {
                case Side.Below: y = c.y - size.y / 2 - gap - h / 2; if (y - h / 2 < -530) y = c.y + size.y / 2 + gap + h / 2; break; // flip up near the bottom
                case Side.Above: y = c.y + size.y / 2 + gap + h / 2; if (y + h / 2 > 530) y = c.y - size.y / 2 - gap - h / 2; break;
                case Side.Left: x = c.x - size.x / 2 - gap - w / 2; break;
                case Side.Right: x = c.x + size.x / 2 + gap + w / 2; break;
            }
            x = Mathf.Clamp(x, -950 + w / 2, 950 - w / 2);
            y = Mathf.Clamp(y, -530 + h / 2, 530 - h / 2);
            box.anchorMin = box.anchorMax = new Vector2(0.5f, 0.5f);
            box.anchoredPosition = new Vector2(x, y);
        }

        /// <summary>Hides the tooltip (only if it belongs to <paramref name="from"/>, when given).</summary>
        public void Hide(Component from = null)
        {
            if (from != null && from != owner) return;
            if (box != null) UnityEngine.Object.Destroy(box.gameObject);
            box = null;
            owner = null;
        }

        /// <summary>Shows on hover, hides on leave.</summary>
        public void Attach(Component target, Func<string> title, Func<string> body, Func<JArray> rewards = null,
                           Func<string> footer = null, Side side = Side.Below, float width = 360)
        {
            MenuKit.OnHover(target, () => Show(target, title != null ? title() : null, body != null ? body() : null,
                rewards != null ? rewards() : null, footer != null ? footer() : null, side, width), () => Hide(target));
        }
    }

    /// <summary>Overlays that open on top of each other (Inbox, then Options, then Settings). Back, a click on
    /// the veil, or Esc closes only the top one; whatever is under it stays exactly as it was.</summary>
    public class LayerStack
    {
        readonly RectTransform root;
        readonly List<RectTransform> layers = new List<RectTransform>();
        readonly List<Action> onClose = new List<Action>();

        public LayerStack(RectTransform root) { this.root = root; }

        public int Count { get { return layers.Count; } }
        public RectTransform Top { get { return layers.Count > 0 ? layers[layers.Count - 1] : null; } }

        /// <summary>Opens a layer with its own veil (blocks everything under it). Returns the layer to build into.</summary>
        public RectTransform Push(string name, float veil = 0.62f, Action closed = null, bool veilCloses = true)
        {
            var l = UIKit.Rect(name, root).Fill();
            MenuKit.Veil(l, veilCloses ? (Action)Pop : null, veil);
            layers.Add(l);
            onClose.Add(closed);
            return l;
        }

        /// <summary>Rebuilds the top layer in place (keeps its spot in the stack).</summary>
        public RectTransform Replace(string name, float veil = 0.62f, Action closed = null)
        {
            if (layers.Count > 0)
            {
                UnityEngine.Object.Destroy(layers[layers.Count - 1].gameObject);
                layers.RemoveAt(layers.Count - 1);
                onClose.RemoveAt(onClose.Count - 1);
            }
            return Push(name, veil, closed);
        }

        public void Pop()
        {
            if (layers.Count == 0) return;
            int i = layers.Count - 1;
            var l = layers[i];
            var cb = onClose[i];
            layers.RemoveAt(i);
            onClose.RemoveAt(i);
            if (l != null) UnityEngine.Object.Destroy(l.gameObject);
            if (cb != null) cb();
        }

        public void Clear()
        {
            while (layers.Count > 0) Pop();
        }

        public bool IsOpen(string name) { return layers.Any(l => l != null && l.name == name); }
    }

    public static class MetaUI
    {
        public static readonly Color Bar = new Color32(7, 8, 20, 238);
        public static readonly Color Gold = new Color32(255, 206, 110, 255);

        /// <summary>A row with a reward's icon and its description.</summary>
        public static RectTransform RewardChip(Transform parent, JObject r, float width)
        {
            var row = UIKit.Rect("Reward", parent);
            row.sizeDelta = new Vector2(width, 34);
            var ic = ArtSlots.Icon("Icon", row, Catalog.IconKey(r), RewardColor(r), 28);
            ic.anchorMin = ic.anchorMax = new Vector2(0, 0.5f);
            ic.anchoredPosition = new Vector2(16, 0);
            var t = UIKit.Label("Text", row, Catalog.Describe(r), 18, Theme.Text, TextAnchor.MiddleLeft);
            t.rectTransform.Fill();
            t.rectTransform.offsetMin = new Vector2(40, 0);
            return row;
        }

        public static Color RewardColor(JObject r)
        {
            switch (r != null ? r.Value<string>("kind") : null)
            {
                case "coins": return Gold;
                case "xp": return Theme.Aether;
                case "pack": return new Color32(255, 150, 90, 255);
                case "style": return new Color32(150, 120, 255, 255);
                case "wildcard": return Profile.RarityColor(Profile.CraftRarity(r.Value<string>("rarity")));
                case "sleeve": return r.Value<string>("id") != null ? Catalog.SleeveTint(r.Value<string>("id")) : Theme.Text;
                default: return Theme.Brass;
            }
        }

        /// <summary>A horizontal bar filled to value/max, with an optional "n / m" label on it.</summary>
        public static RectTransform Progress(Transform parent, string name, float value, float max, Color fill, bool label = true, float height = 14)
        {
            var track = MenuKit.RoundPanel(name, parent, new Color32(36, 40, 72, 255));
            track.raycastTarget = false;
            track.rectTransform.sizeDelta = new Vector2(200, height);
            float f = max <= 0 ? 0 : Mathf.Clamp01(value / max);
            if (f > 0)
            {
                var bar = MenuKit.RoundPanel("Fill", track.transform, fill);
                bar.raycastTarget = false;
                bar.rectTransform.anchorMin = Vector2.zero;
                bar.rectTransform.anchorMax = new Vector2(Mathf.Max(f, height / 200f * 0.9f), 1);
                bar.rectTransform.offsetMin = bar.rectTransform.offsetMax = Vector2.zero;
            }
            if (label)
            {
                var t = UIKit.Label("Value", track.transform, ((int)value).ToString("N0") + " / " + ((int)max).ToString("N0"), Mathf.Max(11, (int)(height * 0.85f)), Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
                t.rectTransform.Fill();
                MenuKit.Shadowed(t, 1f);
            }
            return track.rectTransform;
        }

        /// <summary>A small orange diamond that marks something new on a tab or button.</summary>
        public static Image NewMark(Transform parent, float x, float y, float size = 16)
        {
            var g = UIKit.Panel("NewMark", parent, Theme.Ember, MenuKit.Gem);
            g.raycastTarget = false;
            g.rectTransform.Place(x, y, size, size);
            return g;
        }

        /// <summary>A number in a small round badge (unread mail).</summary>
        public static Image CountBadge(Transform parent, int n, float x, float y)
        {
            var b = UIKit.Panel("Count", parent, Theme.Danger, Theme.Round);
            b.raycastTarget = false;
            b.rectTransform.Place(x, y, 24, 24);
            var t = UIKit.Label("N", b.transform, n > 99 ? "99" : n.ToString(), 14, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            t.rectTransform.Fill();
            b.gameObject.SetActive(n > 0);
            return b;
        }

        /// <summary>A plain text button with no plate (category bars, tabs inside a page).</summary>
        public static Button TextTab(string name, Transform parent, string text, Action onClick, bool on, int size = 22)
        {
            var b = MenuKit.Btn(name, parent, text, onClick, size, new Color(0, 0, 0, 0));
            MenuKit.Flat(b);
            var t = b.GetComponentInChildren<Text>();
            t.color = on ? Theme.Brass : Theme.TextDim;
            var line = UIKit.Panel("Underline", b.transform, on ? Theme.Brass : new Color(0, 0, 0, 0));
            line.raycastTarget = false;
            line.rectTransform.anchorMin = new Vector2(0.15f, 0); line.rectTransform.anchorMax = new Vector2(0.85f, 0);
            line.rectTransform.pivot = new Vector2(0.5f, 0);
            line.rectTransform.anchoredPosition = new Vector2(0, 2);
            line.rectTransform.sizeDelta = new Vector2(0, 3);
            return b;
        }
    }

    /// <summary>Moves a value toward a target over time (paging rails, deals, flips). Retargets from wherever it
    /// is, so fast clicks never jump.</summary>
    public class Tween : MonoBehaviour
    {
        public float Value, Target, Speed = 10f;
        public Action<float> Apply;
        public Action Settled;
        bool settled = true;

        public void To(float target) { Target = target; settled = false; }
        public void Snap(float v) { Value = Target = v; settled = true; if (Apply != null) Apply(v); }

        void Update()
        {
            if (settled) return;
            Value = Mathf.Lerp(Value, Target, 1f - Mathf.Exp(-Time.unscaledDeltaTime * Speed));
            if (Mathf.Abs(Value - Target) < 0.002f) { Value = Target; settled = true; }
            if (Apply != null) Apply(Value);
            if (settled && Settled != null) Settled();
        }
    }
}
