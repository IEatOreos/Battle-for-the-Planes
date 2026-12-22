// Battle for the Planes - small drawing helpers for the Packs page (Steps 4.2 to 4.5): a horizontal fade for fine
// rules, letter spacing for small capitals, a rect placed from its top left, and mana and tap symbols drawn inside
// a line of legacy UI text (the rules of an inspected card).
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace Planes
{
    public static class PackArtKit
    {
        static Sprite fadeX;
        static Font cinzelMedium;

        /// <summary>Transparent on the left, opaque on the right (a fine rule that fades in toward the text).</summary>
        public static Sprite FadeX
        {
            get
            {
                if (fadeX != null) return fadeX;
                var tex = new Texture2D(64, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int x = 0; x < 64; x++) tex.SetPixel(x, 0, new Color(1, 1, 1, Mathf.SmoothStep(0, 1, x / 63f)));
                tex.Apply();
                fadeX = Sprite.Create(tex, new Rect(0, 0, 64, 1), new Vector2(0.5f, 0.5f));
                return fadeX;
            }
        }

        /// <summary>Cinzel Medium (the opening's set line), else the title font.</summary>
        public static Font CinzelMedium
        {
            get
            {
                if (cinzelMedium == null) cinzelMedium = Resources.Load<Font>("Fonts/Cinzel-Medium");
                return cinzelMedium != null ? cinzelMedium : Theme.FontTitle;
            }
        }

        /// <summary>Text with a hair space between its letters, when the font has one (legacy UI text has no tracking).</summary>
        public static string Spaced(string text, Font font)
        {
            char gap = font != null && font.HasCharacter('\u200A') ? '\u200A' : font != null && font.HasCharacter('\u2009') ? '\u2009' : '\0';
            if (gap == '\0' || string.IsNullOrEmpty(text)) return text;
            var b = new StringBuilder();
            for (int i = 0; i < text.Length; i++)
            {
                if (i > 0) b.Append(gap);
                b.Append(text[i]);
            }
            return b.ToString();
        }

        /// <summary>A rect whose top left sits x right and y down from its parent's top left.</summary>
        public static RectTransform TopLeft(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        /// <summary>Legacy text at size px with lines lineHeight px apart (Alegreya's own spacing is a little wider).</summary>
        public static void LineHeight(Text t, float lineHeight)
        {
            var f = t.font;
            float natural = f != null && f.dynamic && f.fontSize > 0 && f.lineHeight > 0 ? f.lineHeight * t.fontSize / f.fontSize : t.fontSize * 1.2f;
            t.lineSpacing = natural > 0 ? lineHeight / natural : 1f;
        }

        /// <summary>Whether a {symbol} is drawn as art: the five colours, colourless, the tap symbol and generic
        /// numbers or X. Anything else (hybrid, Phyrexian, energy...) stays as written.</summary>
        public static bool Drawn(string symbol)
        {
            if (string.IsNullOrEmpty(symbol)) return false;
            if (symbol.Length == 1 && "WUBRGCTX".IndexOf(symbol[0]) >= 0) return true;
            int n;
            return symbol.Length <= 2 && int.TryParse(symbol, out n);
        }

        static readonly Color Paper = new Color32(226, 221, 210, 255), TapPaper = new Color32(219, 218, 225, 255), Ink = new Color32(23, 22, 36, 255);

        /// <summary>One symbol as a small round piece of art, size px across, centred at (x, y) from the parent's top left.</summary>
        public static Image Symbol(Transform parent, string symbol, float x, float y, float size)
        {
            var d = UIKit.Panel("Sym" + symbol, parent, Paper, Theme.Round);
            d.raycastTarget = false;
            var rt = d.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(size, size);
            if (symbol.Length == 1 && "WUBRG".IndexOf(symbol[0]) >= 0)
            {
                d.sprite = MenuKit.Mana(symbol[0], false);
                d.color = Color.white;
                return d;
            }
            if (symbol == "T")
            {
                d.color = TapPaper;
                var tap = UIKit.Panel("Tap", d.transform, Ink, Skin.Sprite("icon_tap"));
                tap.raycastTarget = false;
                tap.preserveAspect = true;
                tap.rectTransform.Fill(size * 0.12f);
                return d;
            }
            if (symbol == "C")
            {
                d.sprite = MenuKit.Mana('C', false);
                d.color = Color.white;
                return d;
            }
            var t = UIKit.Label("N", d.transform, symbol, Mathf.RoundToInt(size * (symbol.Length > 1 ? 0.62f : 0.8f)), Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            t.font = Theme.FontBold;
            t.rectTransform.Fill(-4);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return d;
        }

        /// <summary>A cost ("{2}{R}{R}") as symbols in a row ending at right, centred on y (top-left coordinates).
        /// Returns the row's width (0 for no cost).</summary>
        public static float Cost(Transform parent, string cost, float right, float y, float size)
        {
            var symbols = Stone.Symbols(cost);
            float step = size + 3f, x = right - size / 2f;
            for (int i = symbols.Count - 1; i >= 0; i--)
            {
                if (Drawn(symbols[i])) Symbol(parent, symbols[i], x, y, size);
                else
                {
                    var t = UIKit.Label("Sym", parent, "{" + symbols[i] + "}", Mathf.RoundToInt(size * 0.8f), Theme.Text, TextAnchor.MiddleRight);
                    t.horizontalOverflow = HorizontalWrapMode.Overflow;
                    TopLeft(t.rectTransform, x - size * 1.5f, y - size / 2f, size * 2f, size);
                }
                x -= step;
            }
            return symbols.Count * step - (symbols.Count > 0 ? 3f : 0f);
        }

        /// <summary>A paragraph of rules text with its symbols drawn: each drawn {symbol} is held open by non-breaking
        /// spaces as wide as its art, and the art is laid over that gap once the line breaks are known. Placed with its
        /// top left at (x, y) of parent, width w; returns its height. The text itself never changes otherwise.</summary>
        public static float Rules(Transform parent, string name, string text, float x, float y, float w, int size, float lineHeight, Color color, float symbol)
        {
            var t = UIKit.Label(name, parent, "", size, color, TextAnchor.UpperLeft);
            t.supportRichText = false;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            LineHeight(t, lineHeight);
            var rt = TopLeft(t.rectTransform, x, y, w, lineHeight);
            float ppu = Mathf.Max(0.01f, t.pixelsPerUnit);
            var settings = t.GetGenerationSettings(new Vector2(w, 0f));
            var gen = new TextGenerator();
            float nb = gen.GetPreferredWidth("\u00A0\u00A0\u00A0\u00A0\u00A0\u00A0\u00A0\u00A0", settings) / ppu / 8f;
            int hold = nb > 0.1f ? Mathf.CeilToInt((symbol + 3f) / nb) : 4;
            var runs = new List<KeyValuePair<int, string>>();     // where each drawn symbol's gap starts, and the symbol
            var b = new StringBuilder();
            int i = 0;
            while (i < text.Length)
            {
                int close = text[i] == '{' ? text.IndexOf('}', i) : -1;
                if (close > i && Drawn(text.Substring(i + 1, close - i - 1)))
                {
                    runs.Add(new KeyValuePair<int, string>(b.Length, text.Substring(i + 1, close - i - 1)));
                    b.Append('\u00A0', hold);
                    i = close + 1;
                    continue;
                }
                b.Append(text[i]);
                i++;
            }
            string shown = b.ToString();
            t.text = shown;
            float h = gen.GetPreferredHeight(shown, settings) / ppu;
            rt.sizeDelta = new Vector2(w, Mathf.Max(lineHeight, h));
            if (runs.Count == 0) return rt.sizeDelta.y;
            var place = t.GetGenerationSettings(rt.sizeDelta);
            gen.Populate(shown, place);
            var chars = gen.characters;
            var lines = gen.lines;
            float gapW = hold * nb;
            foreach (var r in runs)
            {
                if (r.Key >= chars.Count) continue;
                var c = chars[r.Key];
                int line = 0;
                for (int l = 0; l < lines.Count; l++) if (lines[l].startCharIdx <= r.Key) line = l;
                float cy = lines.Count > 0 ? (lines[line].topY - lines[line].height * 0.5f) / ppu : c.cursorPos.y / ppu;
                // the generator measures from the rect's pivot (top left here)
                Symbol(rt, r.Value, c.cursorPos.x / ppu + gapW / 2f, -cy + 1f, symbol);
            }
            return rt.sizeDelta.y;
        }
    }
}
