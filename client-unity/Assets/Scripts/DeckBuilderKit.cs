// Battle for the Planes - the stone work of the deck editor: marble slabs, the cornice and its dentils,
// fluted columns, chips and buttons set into the stone, mana costs as small colored discs, and the card
// faces the game draws itself while a card's picture is on its way from Scryfall.
// The shapes come from the "ed_" art in Resources/UI, drawn by tools/ui/make_editor.py (original work).
using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Planes
{
    public static class Stone
    {
        public static readonly Color GoldText = new Color32(255, 231, 182, 255);
        public static readonly Color Ink = new Color32(24, 26, 48, 255);          // text cut into marble
        public static readonly Color InkDim = new Color32(184, 201, 221, 255);
        public static readonly Color Deep = new Color32(6, 11, 19, 255);         // the dark between the stones
        public static readonly Color Socket = new Color32(12, 18, 26, 255);       // dark settings for gems and icons
        public static readonly Color ChipOff = new Color32(33, 44, 62, 255);
        public static readonly Color Marble = new Color32(255, 255, 255, 255);    // tint of the marble itself

        static Texture2D marbleTex;

        static Texture2D Repeating(string name)
        {
            var t = Skin.Texture("UI/" + name);
            if (t != null) t.wrapMode = TextureWrapMode.Repeat;
            return t;
        }

        /// <summary>A block of marble, w x h units, centered on (x, y). shift moves the veins so two
        /// slabs side by side don't show the same ones.</summary>
        public static RectTransform Slab(string name, Transform parent, float x, float y, float w, float h, float shift = 0f, bool bevel = true)
        {
            var rt = UIKit.Rect(name, parent).Place(x, y, w, h);
            if (marbleTex == null) marbleTex = Repeating("ed_marble");
            var m = rt.gameObject.AddComponent<RawImage>();
            m.texture = marbleTex;
            m.color = marbleTex != null ? Marble : (Color)new Color32(236, 233, 226, 255);
            m.uvRect = new Rect(shift, shift * 0.37f, w / 1024f, h / 256f);    // the picture covers 1024 x 256 units
            if (bevel)
            {
                var b = UIKit.Sliced("Bevel", rt, "ed_bevel", Color.white);
                b.raycastTarget = false;
                b.rectTransform.Fill();
            }
            return rt;
        }

        /// <summary>Drifting mist in the card's colors: what a picture frame shows until (or unless) the art arrives.</summary>
        public static RawImage Mist(Transform parent, string colors, string seed)
        {
            var rt = UIKit.Rect("Mist", parent).Fill();
            var cloud = rt.gameObject.AddComponent<RawImage>();
            cloud.texture = Skin.Texture("UI/ed_cloud");
            cloud.color = cloud.texture != null ? Color.Lerp(RowColor(colors ?? "", false), new Color32(92, 100, 150, 255), 0.35f) : (Color)new Color32(16, 18, 38, 255);
            cloud.raycastTarget = false;
            int hash = 0;
            foreach (char ch in seed ?? "") hash = hash * 31 + ch;
            float u = (hash & 255) / 255f * 0.4f, v = ((hash >> 8) & 255) / 255f * 0.5f;
            cloud.uvRect = new Rect(u, v, 0.6f, 0.5f);
            return cloud;
        }

        /// <summary>A band that repeats sideways (dentils, the Greek key). tile = width of one repeat in units.</summary>
        public static RawImage Band(string name, Transform parent, string art, float x, float y, float w, float h, float tile)
        {
            var rt = UIKit.Rect(name, parent).Place(x, y, w, h);
            var img = rt.gameObject.AddComponent<RawImage>();
            img.texture = Repeating(art);
            img.uvRect = new Rect(0, 0, w / tile, 1);
            img.raycastTarget = false;
            if (img.texture == null) img.color = new Color(0, 0, 0, 0);
            return img;
        }

        /// <summary>A moulding that stretches sideways (the cornice, the gilded fillet).</summary>
        public static Image Moulding(string name, Transform parent, string art, float x, float y, float w, float h)
        {
            var img = UIKit.Panel(name, parent, Color.white, Skin.Sprite(art));
            img.raycastTarget = false;
            img.rectTransform.Place(x, y, w, h);
            if (!Skin.Has(art)) img.color = new Color(0, 0, 0, 0);
            return img;
        }

        /// <summary>A fluted column with its capital and base, standing from top down to bottom, centered on x.</summary>
        public static RectTransform Column(Transform parent, float x, float top, float bottom)
        {
            var root = UIKit.Rect("Column", parent).Place(x, (top + bottom) / 2, 48, top - bottom);
            float half = (top - bottom) / 2;
            var shaft = UIKit.Panel("Shaft", root, Color.white, Skin.Sprite("ed_shaft"));
            shaft.raycastTarget = false;
            shaft.rectTransform.Place(0, 0 - 5, 30, top - bottom - 46);
            var cap = UIKit.Panel("Capital", root, Color.white, Skin.Sprite("ed_capital"));
            cap.raycastTarget = false;
            cap.rectTransform.Place(0, half - 16, 48, 32);
            var foot = UIKit.Panel("Base", root, Color.white, Skin.Sprite("ed_base"));
            foot.raycastTarget = false;
            foot.rectTransform.Place(0, -half + 11, 48, 22);
            return root;
        }

        /// <summary>A dark field cut into the stone.</summary>
        public static Image Inset(string name, Transform parent, float x, float y, float w, float h)
        {
            var img = UIKit.Sliced(name, parent, "ed_inset", Color.white);
            img.rectTransform.Place(x, y, w, h);
            return img;
        }

        /// <summary>A small stone tablet in any color (list rows, chips, tabs).</summary>
        public static Image Plate(string name, Transform parent, Color color)
        {
            return UIKit.Sliced(name, parent, "ed_plate", color);
        }

        public static Sprite Mana(char c) => MenuKit.Mana(c, glossy: false);

        public static Image Trim(Transform parent, string sprite = "ed_trim")
        {
            var border = UIKit.Sliced("Trim", parent, sprite, Color.white);
            border.rectTransform.Fill();
            border.raycastTarget = false;
            return border;
        }

        static void Feel(Button b)
        {
            var c = b.colors;
            c.normalColor = new Color(0.90f, 0.90f, 0.90f, 1);
            c.highlightedColor = Color.white;
            c.selectedColor = new Color(0.90f, 0.90f, 0.90f, 1);
            c.pressedColor = new Color(0.66f, 0.66f, 0.66f, 1);
            c.disabledColor = new Color(0.55f, 0.55f, 0.6f, 0.45f);
            c.fadeDuration = 0.08f;
            b.colors = c;
        }

        /// <summary>A square button with an icon, dark with a brass sign: reads on marble and on the dark wall alike.</summary>
        public static Button IconButton(string name, Transform parent, string icon, float x, float y, float size, Action onClick, string tip = null)
        {
            var img = Plate(name, parent, Socket);
            img.rectTransform.Place(x, y, size, size);
            var b = img.gameObject.AddComponent<Button>();
            Feel(b);
            if (size >= 40) Trim(img.transform);
            var ic = UIKit.Icon("Icon", img.transform, icon, Theme.Brass, size * 0.56f);
            ic.rectTransform.anchoredPosition = Vector2.zero;
            if (onClick != null) b.onClick.AddListener(() => onClick());
            img.gameObject.AddComponent<HoverPop>().Scale = 1.06f;
            if (tip != null) Tips.Attach(img, tip);
            return b;
        }

        /// <summary>A text button in the same dark stone.</summary>
        /// <summary>A tool on the deck's plinth: a dark plate with the icon over its name.</summary>
        public static Button ToolButton(string name, Transform parent, string icon, string label, float x, float y, float w, float h, Action onClick, string tip = null)
        {
            var img = Plate(name, parent, Socket);
            img.rectTransform.Place(x, y, w, h);
            var b = img.gameObject.AddComponent<Button>();
            Feel(b);
            Trim(img.transform);
            var ic = UIKit.Icon("Icon", img.transform, icon, GoldText, 24);
            ic.rectTransform.anchoredPosition = new Vector2(0, 8);
            var t = UIKit.Label("Label", img.transform, label, 13, GoldText, TextAnchor.MiddleCenter, FontStyle.Bold);
            t.raycastTarget = false;
            t.rectTransform.Place(0, -h / 2 + 11, w - 4, 16);
            if (onClick != null) b.onClick.AddListener(() => onClick());
            img.gameObject.AddComponent<HoverPop>().Scale = 1.06f;
            if (tip != null) Tips.Attach(img, tip);
            return b;
        }

        public static Button TextButton(string name, Transform parent, string text, float x, float y, float w, float h, Action onClick, string icon = null, int fontSize = 18)
        {
            var img = Plate(name, parent, Socket);
            img.rectTransform.Place(x, y, w, h);
            var b = img.gameObject.AddComponent<Button>();
            Feel(b);
            Trim(img.transform);
            var label = UIKit.Label("Label", img.transform, text, fontSize, Theme.Brass, TextAnchor.MiddleCenter, FontStyle.Bold);
            label.rectTransform.Fill(4);
            if (icon != null)
            {
                var ic = UIKit.Icon("Icon", img.transform, icon, Theme.Brass, h * 0.5f);
                ic.rectTransform.Place(-w / 2 + h * 0.5f + 2, 0, h * 0.5f, h * 0.5f);
                label.rectTransform.offsetMin = new Vector2(h * 0.8f, 4);
            }
            if (onClick != null) b.onClick.AddListener(() => onClick());
            img.gameObject.AddComponent<HoverPop>().Scale = 1.04f;
            return b;
        }

        /// <summary>The symbols of a mana cost ("{2}{W}{W}") as colored discs, laid out leftward from
        /// (right, y). Returns the width they take.</summary>
        public static float Cost(Transform parent, string cost, float right, float y, float size)
        {
            var symbols = Symbols(cost);
            float step = size + 2, x = right - size / 2;
            for (int i = symbols.Count - 1; i >= 0; i--)
            {
                Disc(parent, symbols[i], x, y, size);
                x -= step;
            }
            return symbols.Count * step;
        }

        public static List<string> Symbols(string cost)
        {
            var list = new List<string>();
            if (string.IsNullOrEmpty(cost) || cost == "no cost") return list;
            int i = 0;
            while (i < cost.Length)
            {
                int a = cost.IndexOf('{', i);
                if (a < 0) break;
                int b = cost.IndexOf('}', a);
                if (b < 0) break;
                list.Add(cost.Substring(a + 1, b - a - 1));
                i = b + 1;
            }
            return list;
        }

        public static Color DiscColor(string symbol)
        {
            char c = symbol.Length > 0 ? char.ToUpperInvariant(symbol[0]) : 'C';
            if (symbol.Length > 1 && char.IsDigit(c) && symbol.IndexOf('/') > 0) c = char.ToUpperInvariant(symbol[symbol.Length - 1]);
            switch (c)
            {
                case 'W': return new Color32(246, 238, 204, 255);
                case 'U': return new Color32(128, 184, 244, 255);
                case 'B': return new Color32(168, 144, 190, 255);
                case 'R': return new Color32(240, 128, 100, 255);
                case 'G': return new Color32(120, 202, 136, 255);
                default: return new Color32(198, 200, 212, 255);
            }
        }

        static void Disc(Transform parent, string symbol, float x, float y, float size)
        {
            var d = UIKit.Panel("Mana" + symbol, parent, DiscColor(symbol), Theme.Round);
            d.raycastTarget = false;
            d.rectTransform.Place(x, y, size, size);
            if (symbol.Length == 1 && "WUBRGC".IndexOf(symbol[0]) >= 0)
            {
                d.sprite = Mana(symbol[0]);
                d.color = Color.white;
                return;
            }
            string text = symbol.Replace("/P", "p").Replace("/", "");
            var t = UIKit.Label("T", d.transform, text, Mathf.RoundToInt(size * (text.Length > 1 ? 0.54f : 0.72f)), new Color32(20, 20, 32, 255), TextAnchor.MiddleCenter, FontStyle.Bold);
            t.rectTransform.Fill(-4);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
        }

        /// <summary>The color a card's row or frame takes: its own color laid into dark stone.</summary>
        public static Color RowColor(string colors, bool land)
        {
            Color c = land && string.IsNullOrEmpty(colors) ? (Color)new Color32(150, 122, 96, 255) : Theme.CardFrame(colors);
            return Color.Lerp(c, new Color32(18, 20, 44, 255), 0.52f);
        }

        public static string GroupName(string group)
        {
            switch (group)
            {
                case "Creatures": return "CREATURES";
                case "Planeswalkers": return "PLANESWALKERS";
                case "Battles": return "BATTLES";
                case "Instants": return "INSTANTS";
                case "Sorceries": return "SORCERIES";
                case "Artifacts": return "ARTIFACTS";
                case "Enchantments": return "ENCHANTMENTS";
                case "Lands": return "LANDS";
                default: return (group ?? "OTHER").ToUpperInvariant();
            }
        }
    }

    /// <summary>Mouse events of one interface element: left and right click, enter, exit and the wheel.
    /// The wheel goes to the scroll view behind the element unless Scroll is set.</summary>
    public class Hot : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler, IScrollHandler
    {
        public Action Left, Right, Enter, Exit;
        public Action<float> Scroll;
        ScrollRect behind;
        bool looked;

        public static Hot On(Component c)
        {
            var h = c.gameObject.GetComponent<Hot>();
            return h != null ? h : c.gameObject.AddComponent<Hot>();
        }

        public void OnPointerClick(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Right) { if (Right != null) Right(); }
            else if (e.button == PointerEventData.InputButton.Left) { if (Left != null) Left(); }
        }

        public void OnPointerEnter(PointerEventData e) { if (Enter != null) Enter(); }
        public void OnPointerExit(PointerEventData e) { if (Exit != null) Exit(); }

        public void OnScroll(PointerEventData e)
        {
            if (Scroll != null) { Scroll(e.scrollDelta.y); return; }
            if (!looked) { looked = true; behind = transform.parent != null ? transform.parent.GetComponentInParent<ScrollRect>() : null; }
            if (behind != null) behind.OnScroll(e);
        }
    }

    /// <summary>Small labels that appear under an element while the mouse rests on it.</summary>
    public static class Tips
    {
        static RectTransform layer;
        static RectTransform tip;
        static Text text;

        public static void Use(RectTransform tipLayer)
        {
            layer = tipLayer;
            tip = null;
        }

        public static void Attach(Component c, string label)
        {
            var hot = Hot.On(c);
            var rt = c.transform as RectTransform;
            hot.Enter += () => Show(rt, label);
            hot.Exit += Hide;
        }

        public static void Show(RectTransform over, string label)
        {
            if (layer == null || over == null || string.IsNullOrEmpty(label)) return;
            if (tip == null)
            {
                var bg = Stone.Plate("Tip", layer, new Color32(8, 10, 24, 246));
                bg.raycastTarget = false;
                tip = bg.rectTransform;
                text = UIKit.Label("Text", tip, "", 16, Theme.Text);
                text.rectTransform.Fill(4);
            }
            text.text = label;
            float wide = label.Length * 8.2f + 26;
            float w = Mathf.Clamp(wide, 70, 460), h = wide > 460 ? 50 : 30;     // a long tip takes two lines
            Vector3 p = layer.InverseTransformPoint(over.position);
            float y = p.y - over.rect.height * (over.pivot.y) - 20;
            if (y < -510) y = p.y + over.rect.height * (1 - over.pivot.y) + 20;
            tip.Place(Mathf.Clamp(p.x, -950 + w / 2, 950 - w / 2), y, w, h);
            tip.gameObject.SetActive(true);
            tip.SetAsLastSibling();
        }

        public static void Hide()
        {
            if (tip != null) tip.gameObject.SetActive(false);
        }
    }

    /// <summary>One card, shown whole. Until its picture arrives (or when there is no connection), the
    /// game draws the card itself from the engine's data: name, cost, type, rules text, power and toughness.</summary>
    public class CardFace
    {
        public readonly RectTransform Root;
        readonly RectTransform sheet;
        readonly RawImage art;
        readonly Image dim;
        string shown;
        JObject current;
        bool hasPicture, asked;

        const float W = 200, H = 280;

        public CardFace(string name, Transform parent, float width)
        {
            Root = UIKit.Rect(name, parent);
            Root.sizeDelta = new Vector2(width, width * H / W);
            sheet = UIKit.Rect("Sheet", Root);
            sheet.Place(0, 0, W, H);
            sheet.localScale = Vector3.one * (width / W);
            art = MenuKit.Art("Picture", Root);
            art.rectTransform.Fill();
            dim = UIKit.Panel("Dim", Root, new Color(0.02f, 0.02f, 0.06f, 0.62f), Skin.Sprite("ed_card"));
            dim.type = Image.Type.Sliced;
            dim.raycastTarget = false;
            dim.rectTransform.Fill();
            dim.gameObject.SetActive(false);
        }

        /// <summary>Greys the card out (a card the deck can't use).</summary>
        public void Dim(bool on) { dim.gameObject.SetActive(on); }

        /// <summary>Shows a card and asks for its picture.</summary>
        public void Show(JObject card, bool urgent = false)
        {
            if (!Take(card)) return;
            Request(urgent);
        }

        /// <summary>Draws the card (null = the one already shown) and puts its picture on it if that is on
        /// this PC already. Returns false when the picture still has to be fetched.</summary>
        public bool ShowIfCached(JObject card)
        {
            if (Root == null) return true;
            if (card != null) Take(card);
            if (current == null || hasPicture || CardImages.Instance == null) return true;
            if (!CardImages.Instance.Has(current.Value<string>("name"), CardImages.SetOf(current))) return false;
            Request(true);
            return true;
        }

        /// <summary>Asks for the picture of the card that is shown.</summary>
        public void Request(bool urgent = false)
        {
            if (Root == null || current == null || hasPicture || asked || CardImages.Instance == null) return;
            asked = true;
            string key = shown;
            CardImages.Instance.Request(current.Value<string>("name"), CardImages.SetOf(current), tex =>
            {
                if (art == null || shown != key) return;
                hasPicture = true;
                art.texture = tex;
                art.uvRect = new Rect(0, 0, 1, 1);
                art.color = Color.white;
                if (sheet != null) sheet.gameObject.SetActive(false);
            }, "normal", urgent);
        }

        /// <summary>Makes card the one shown. Returns false if it already was.</summary>
        bool Take(JObject card)
        {
            string key = card.Value<string>("name") + "|" + CardImages.SetOf(card);
            if (key == shown) return false;
            CardImages.Learn(card);
            shown = key;
            current = card;
            hasPicture = false;
            asked = false;
            art.texture = null;
            art.color = new Color(1, 1, 1, 0);
            Draw(card);
            return true;
        }

        void Draw(JObject card)
        {
            UIKit.Clear(sheet);
            sheet.gameObject.SetActive(true);
            string colors = card.Value<string>("colors") ?? "";
            bool land = card.Value<string>("group") == "Lands";
            Color frame = land && colors.Length == 0 ? (Color)new Color32(150, 122, 96, 255) : Theme.CardFrame(colors);
            var body = UIKit.Sliced("Body", sheet, "ed_card", Color.white);
            body.raycastTarget = false;
            body.rectTransform.Fill();
            var inner = Stone.Plate("Frame", sheet, Color.Lerp(frame, new Color32(22, 24, 46, 255), 0.30f));
            inner.raycastTarget = false;
            inner.rectTransform.Place(0, 2, W - 14, H - 20);

            var nameBar = Stone.Plate("NameBar", sheet, Color.Lerp(frame, Color.white, 0.72f));
            nameBar.raycastTarget = false;
            nameBar.rectTransform.Place(0, 118, W - 22, 24);
            float costW = Stone.Cost(sheet, card.Value<string>("manaCost"), W / 2 - 14, 118, 15);
            var nm = UIKit.Label("Name", sheet, card.Value<string>("name"), 14, Stone.Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            nm.rectTransform.Place(-W / 2 + 15 + (W - 34 - costW) / 2, 118, W - 34 - costW, 22);
            nm.resizeTextForBestFit = true;
            nm.resizeTextMinSize = 9;
            nm.resizeTextMaxSize = 14;

            var pic = UIKit.Rect("Art", sheet).Place(0, 50, W - 24, 106);
            var cloud = pic.gameObject.AddComponent<RawImage>();
            cloud.texture = Skin.Texture("UI/ed_cloud");
            cloud.color = Color.Lerp(frame, new Color32(60, 66, 110, 255), 0.35f);
            cloud.raycastTarget = false;
            int hash = 0;
            foreach (char ch in card.Value<string>("name") ?? "") hash = hash * 31 + ch;
            float u = (hash & 255) / 255f * 0.4f, v = ((hash >> 8) & 255) / 255f * 0.3f;
            cloud.uvRect = new Rect(u, v, 0.6f, 0.7f);                // every card shows its own corner of the mist

            var typeBar = Stone.Plate("TypeBar", sheet, Color.Lerp(frame, Color.white, 0.72f));
            typeBar.raycastTarget = false;
            typeBar.rectTransform.Place(0, -15, W - 22, 20);
            var tl = UIKit.Label("Type", sheet, card.Value<string>("typeLine"), 11, Stone.Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            tl.rectTransform.Place(-8, -15, W - 50, 18);
            tl.resizeTextForBestFit = true;
            tl.resizeTextMinSize = 8;
            tl.resizeTextMaxSize = 11;
            var rar = UIKit.Panel("Rarity", sheet, RarityColor(card.Value<string>("rarity")), MenuKit.Gem);
            rar.raycastTarget = false;
            rar.rectTransform.Place(W / 2 - 22, -15, 13, 13);

            var box = Stone.Plate("TextBox", sheet, new Color32(232, 228, 216, 255));
            box.raycastTarget = false;
            box.rectTransform.Place(0, -76, W - 24, 96);
            var rules = UIKit.Label("Rules", sheet, card.Value<string>("text") ?? "", 11, Stone.Ink, TextAnchor.UpperLeft);
            rules.rectTransform.Place(0, -76, W - 36, 86);
            rules.resizeTextForBestFit = true;
            rules.resizeTextMinSize = 7;
            rules.resizeTextMaxSize = 11;

            string corner = null;
            if (card["power"] != null && card["toughness"] != null) corner = card.Value<string>("power") + "/" + card.Value<string>("toughness");
            else if (card["loyalty"] != null) corner = card.Value<string>("loyalty");
            if (corner != null)
            {
                var pt = Stone.Plate("PT", sheet, Color.Lerp(frame, Color.white, 0.72f));
                pt.raycastTarget = false;
                pt.rectTransform.Place(W / 2 - 34, -124, 44, 22);
                var ptt = UIKit.Label("T", pt.transform, corner, 14, Stone.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
                ptt.rectTransform.Fill();
            }
        }

        public static Color RarityColor(string r)
        {
            switch (r)
            {
                case "U": return new Color32(176, 190, 204, 255);
                case "R": return new Color32(226, 190, 96, 255);
                case "M": return new Color32(238, 122, 62, 255);
                case "S": return new Color32(190, 130, 220, 255);
                default: return new Color32(40, 42, 54, 255);
            }
        }
    }
}
