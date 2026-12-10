// Battle for the Planes - extra interface pieces for the main menu: rounded panels and buttons,
// text boxes, color gems, art images that fill their frame, and hover events.
// All shapes are drawn by code (original art, nothing copied).
using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Planes
{
    public static class MenuKit
    {
        public static readonly Color Rail = new Color32(12, 14, 32, 245);
        public static readonly Color Card = new Color32(24, 28, 56, 240);
        public static readonly Color CardHover = new Color32(40, 46, 86, 250);
        public static readonly Color Teal = new Color32(24, 128, 118, 255);
        public static readonly Color TealBright = new Color32(40, 170, 156, 255);
        public static readonly Color Shade = new Color(0.02f, 0.02f, 0.06f, 0.78f);

        static Sprite rounded, gem, fadeUp;

        /// <summary>White rounded rectangle, drawn 9-sliced so corners stay round at any size.</summary>
        public static Sprite Rounded
        {
            get
            {
                if (rounded != null) return rounded;
                const int s = 48, r = 14;
                var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float cx = Mathf.Clamp(x + 0.5f, r, s - r), cy = Mathf.Clamp(y + 0.5f, r, s - r);
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
                    tex.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(r - d + 0.5f)));
                }
                tex.Apply();
                rounded = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100, 0,
                    SpriteMeshType.FullRect, new Vector4(r + 2, r + 2, r + 2, r + 2));
                return rounded;
            }
        }

        /// <summary>A faceted diamond gem (white, tinted per color) used for deck color markers.</summary>
        public static Sprite Gem
        {
            get
            {
                if (gem != null) return gem;
                const int s = 64;
                var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float nx = (x + 0.5f - s / 2f) / (s / 2f), ny = (y + 0.5f - s / 2f) / (s / 2f);
                    float d = Mathf.Abs(nx) + Mathf.Abs(ny); // diamond distance
                    float a = Mathf.Clamp01((1f - d) * 24f);
                    // facets: upper-left lighter, lower-right darker, dark rim
                    float shade = 0.78f + 0.22f * Mathf.Sign(ny - nx) * (d < 0.55f ? 0.5f : 1f);
                    if (d > 0.84f) shade = 0.35f;
                    tex.SetPixel(x, y, new Color(shade, shade, shade, a));
                }
                tex.Apply();
                gem = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f));
                return gem;
            }
        }

        /// <summary>Vertical fade: transparent at the top, opaque at the bottom. Tint it black for a text scrim.</summary>
        public static Sprite FadeUp
        {
            get
            {
                if (fadeUp != null) return fadeUp;
                var tex = new Texture2D(1, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < 64; y++) tex.SetPixel(0, y, new Color(1, 1, 1, Mathf.SmoothStep(1, 0, y / 63f)));
                tex.Apply();
                fadeUp = Sprite.Create(tex, new Rect(0, 0, 1, 64), new Vector2(0.5f, 0.5f));
                return fadeUp;
            }
        }

        public static Color GemColor(char c)
        {
            switch (char.ToUpperInvariant(c))
            {
                case 'W': return new Color32(240, 230, 190, 255);
                case 'U': return new Color32(70, 140, 230, 255);
                case 'B': return new Color32(130, 100, 150, 255);
                case 'R': return new Color32(225, 85, 60, 255);
                case 'G': return new Color32(70, 175, 95, 255);
                default: return new Color32(170, 170, 180, 255);
            }
        }

        public static Image RoundPanel(string name, Transform parent, Color color)
        {
            var img = UIKit.Panel(name, parent, color, Rounded);
            img.type = Image.Type.Sliced;
            return img;
        }

        /// <summary>A rounded button. primary = teal with a brass edge.</summary>
        public static Button Btn(string name, Transform parent, string text, Action onClick, int fontSize = 22,
                                 Color? color = null, bool primary = false)
        {
            var img = RoundPanel(name, parent, color ?? (primary ? Teal : new Color32(44, 50, 92, 255)));
            var btn = img.gameObject.AddComponent<Button>();
            var colors = btn.colors;
            colors.highlightedColor = new Color(1.3f, 1.3f, 1.3f, 1);
            colors.selectedColor = Color.white;
            colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1);
            colors.disabledColor = new Color(0.5f, 0.5f, 0.55f, 0.5f);
            btn.colors = colors;
            if (primary)
            {
                var o = img.gameObject.AddComponent<Outline>();
                o.effectColor = new Color(Theme.Brass.r, Theme.Brass.g, Theme.Brass.b, 0.9f);
                o.effectDistance = new Vector2(2, -2);
            }
            var label = UIKit.Label("Label", img.transform, text, fontSize, Theme.Text, TextAnchor.MiddleCenter,
                primary ? FontStyle.Bold : FontStyle.Normal);
            label.rectTransform.Fill(6);
            if (onClick != null) btn.onClick.AddListener(() => onClick());
            return btn;
        }

        /// <summary>A text box. Multi-line boxes keep new lines (for decklists).</summary>
        public static InputField Input(string name, Transform parent, string placeholder, int fontSize, bool multiline = false)
        {
            var bg = RoundPanel(name, parent, new Color32(8, 10, 24, 235));
            var input = bg.gameObject.AddComponent<InputField>();
            var align = multiline ? TextAnchor.UpperLeft : TextAnchor.MiddleLeft;
            var text = UIKit.Label("Text", bg.transform, "", fontSize, Theme.Text, align);
            text.supportRichText = false;
            text.rectTransform.Fill(12);
            var ph = UIKit.Label("Placeholder", bg.transform, placeholder, fontSize, new Color(0.6f, 0.6f, 0.7f, 0.7f), align, FontStyle.Italic);
            ph.rectTransform.Fill(12);
            input.textComponent = text;
            input.placeholder = ph;
            input.lineType = multiline ? InputField.LineType.MultiLineNewline : InputField.LineType.SingleLine;
            input.caretColor = Theme.Aether;
            input.selectionColor = new Color(Theme.Aether.r, Theme.Aether.g, Theme.Aether.b, 0.35f);
            input.customCaretColor = true;
            return input;
        }

        /// <summary>A row of color gems, centered on (x, y) in the parent.</summary>
        public static RectTransform Gems(Transform parent, string colors, float x, float y, float size)
        {
            if (string.IsNullOrEmpty(colors)) colors = "C";
            var row = UIKit.Rect("Gems", parent);
            float w = colors.Length * size + (colors.Length - 1) * 4;
            row.Place(x, y, w, size);
            for (int i = 0; i < colors.Length; i++)
            {
                var g = UIKit.Panel("Gem" + colors[i], row, GemColor(colors[i]), Gem);
                g.raycastTarget = false;
                g.rectTransform.Place(-w / 2 + size / 2 + i * (size + 4), 0, size, size);
                var sh = g.gameObject.AddComponent<Shadow>();
                sh.effectColor = new Color(0, 0, 0, 0.7f);
            }
            return row;
        }

        /// <summary>An image that shows card art; call Cover once the texture arrives.</summary>
        public static RawImage Art(string name, Transform parent)
        {
            var rt = UIKit.Rect(name, parent);
            var img = rt.gameObject.AddComponent<RawImage>();
            img.color = new Color(1, 1, 1, 0); // invisible until the art arrives
            img.raycastTarget = false;
            return img;
        }

        /// <summary>Shows a texture so it fills the image's frame without stretching (crops the overflow).</summary>
        public static void Cover(RawImage img, Texture2D tex, float alpha = 1f, float focusY = 0.5f)
        {
            if (img == null || tex == null) return;
            img.texture = tex;
            img.color = new Color(1, 1, 1, alpha);
            var size = img.rectTransform.rect.size;
            if (size.x <= 0 || size.y <= 0) size = img.rectTransform.sizeDelta;
            if (size.x <= 0 || size.y <= 0) { img.uvRect = new Rect(0, 0, 1, 1); return; }
            float frame = size.x / size.y, pic = (float)tex.width / tex.height;
            if (pic > frame)
            {
                float w = frame / pic;
                img.uvRect = new Rect((1 - w) / 2, 0, w, 1);
            }
            else
            {
                float h = pic / frame;
                img.uvRect = new Rect(0, (1 - h) * Mathf.Clamp01(focusY), 1, h); // focusY 1 = keep the top
            }
        }

        /// <summary>Requests card art from Scryfall (through CardImages) and shows it in img when it arrives.</summary>
        public static void LoadArt(RawImage img, string card, string set, string version = "art_crop", float alpha = 1f,
                                   float focusY = 0.6f, bool jumpQueue = false)
        {
            if (img == null || string.IsNullOrEmpty(card) || CardImages.Instance == null) return;
            CardImages.Instance.Request(card, set, tex => { if (img != null) Cover(img, tex, alpha, focusY); }, version, jumpQueue);
        }

        /// <summary>Runs enter/exit when the mouse moves over or off a UI element.</summary>
        public static void OnHover(Component c, Action enter, Action exit = null)
        {
            var trigger = c.gameObject.GetComponent<EventTrigger>() ?? c.gameObject.AddComponent<EventTrigger>();
            if (enter != null)
            {
                var e = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
                e.callback.AddListener(_ => enter());
                trigger.triggers.Add(e);
            }
            if (exit != null)
            {
                var e = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
                e.callback.AddListener(_ => exit());
                trigger.triggers.Add(e);
            }
        }

        /// <summary>Lets mouse-wheel scrolling pass through to the scroll view behind a hover trigger.</summary>
        public static void PassScroll(Component c, ScrollRect scroll)
        {
            var trigger = c.gameObject.GetComponent<EventTrigger>() ?? c.gameObject.AddComponent<EventTrigger>();
            var e = new EventTrigger.Entry { eventID = EventTriggerType.Scroll };
            e.callback.AddListener(data => { if (scroll != null) scroll.OnScroll((PointerEventData)data); });
            trigger.triggers.Add(e);
        }

        /// <summary>A scrolling grid of fixed-size cells. Add children to the returned content transform.</summary>
        public static RectTransform ScrollGrid(string name, Transform parent, Vector2 cell, Vector2 spacing, out ScrollRect scroll)
        {
            var bg = UIKit.Panel(name, parent, new Color(0, 0, 0, 0.001f));
            scroll = bg.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.scrollSensitivity = 40;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            var viewport = UIKit.Rect("Viewport", bg.transform).Fill();
            viewport.gameObject.AddComponent<RectMask2D>();
            var content = UIKit.Rect("Content", viewport);
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = new Vector2(1, 1);
            content.pivot = new Vector2(0.5f, 1);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;
            var grid = content.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = cell;
            grid.spacing = spacing;
            grid.padding = new RectOffset(10, 10, 10, 10);
            grid.childAlignment = TextAnchor.UpperCenter;
            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.viewport = viewport;
            scroll.content = content;
            return content;
        }
    }
}
