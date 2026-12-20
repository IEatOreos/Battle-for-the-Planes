// Battle for the Planes - the interface kit: framed windows, buttons, toggles, text boxes, color gems,
// art images that fill their frame, hover and fade animations. Shapes come from the art in
// Resources/UI (drawn by tools/ui/make_ui.py, original work).
using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Planes
{
    public static class MenuKit
    {
        public static readonly Color Rail = new Color32(9, 11, 26, 236);
        public static readonly Color Card = new Color32(24, 28, 58, 238);
        public static readonly Color CardHover = new Color32(42, 48, 92, 250);
        public static readonly Color Teal = new Color32(28, 142, 130, 255);
        public static readonly Color TealBright = new Color32(40, 170, 156, 255);
        public static readonly Color Neutral = new Color32(56, 63, 112, 255);
        public static readonly Color Shade = new Color(0.01f, 0.01f, 0.04f, 0.80f);
        public static readonly Color Ink = new Color32(13, 15, 34, 250);

        static Sprite fadeUp;

        /// <summary>White rounded rectangle, 9-sliced so corners stay round at any size.</summary>
        public static Sprite Rounded => Skin.Sprite("panel_soft");

        /// <summary>A faceted diamond gem (white, tinted per color) used for deck color markers.</summary>
        public static Sprite Gem => Skin.Sprite("gem");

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

        // Uploaded sprite sheets, in WUBRG order. Only the first five glossy
        // badges are mana. Colorless uses the existing diamond in both styles.
        const string ManaColors = "WUBRG";
        static readonly Sprite[] flatMana = new Sprite[5], glossMana = new Sprite[5];

        public static Sprite Mana(char symbol, bool glossy = true)
        {
            char c = char.ToUpperInvariant(symbol);
            int i = ManaColors.IndexOf(c);
            if (i < 0) return Skin.Sprite("ed_pip_c");
            var sprites = glossy ? glossMana : flatMana;
            if (sprites[i] == null) LoadManaSheet(sprites, glossy);
            return sprites[i];
        }

        static void LoadManaSheet(Sprite[] sprites, bool glossy)
        {
            string key = glossy ? "mana_gloss" : "mana_flat";
            var sheet = Resources.Load<Texture2D>("UI/" + key);
            int size = glossy ? 216 : 252;
            for (int i = 0; i < sprites.Length; i++)
            {
                if (sheet == null || !sheet.isReadable)
                {
                    sprites[i] = Skin.Sprite("ed_pip_" + char.ToLowerInvariant(ManaColors[i]));
                    continue;
                }

                // Centers measured from top left. Inset the circle slightly to
                // keep the white paper and cast shadows outside the UI sprite.
                int cx = glossy ? 233 + 294 * (i % 2) : Mathf.RoundToInt(409.6f + i * 307.2f);
                int cy = glossy ? 114 + 267 * (i / 2) : 563;
                int half = size / 2;
                var pixels = sheet.GetPixels(cx - half, sheet.height - cy - half, size, size);
                Color rim = pixels[half * size + 3];
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - half, dy = y + 0.5f - half;
                    float alpha = Mathf.Clamp01(half - Mathf.Sqrt(dx * dx + dy * dy));
                    int p = y * size + x;
                    if (alpha == 0) pixels[p] = rim;
                    pixels[p].a = alpha;
                }
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, true)
                {
                    name = key + "_" + ManaColors[i],
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Trilinear
                };
                tex.SetPixels(pixels);
                tex.Apply(true, true);
                sprites[i] = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f),
                    100, 0, SpriteMeshType.FullRect);
            }
            if (sheet != null) Resources.UnloadAsset(sheet);
        }

        public static Color GemColor(char c)
        {
            switch (char.ToUpperInvariant(c))
            {
                case 'W': return new Color32(244, 234, 196, 255);
                case 'U': return new Color32(72, 146, 236, 255);
                case 'B': return new Color32(140, 108, 162, 255);
                case 'R': return new Color32(232, 88, 62, 255);
                case 'G': return new Color32(72, 182, 98, 255);
                default: return new Color32(176, 178, 190, 255);
            }
        }

        public static Image RoundPanel(string name, Transform parent, Color color)
        {
            return UIKit.Sliced(name, parent, "panel_soft", color);
        }

        /// <summary>A framed window: soft drop shadow, indigo glass and a brass edge. Returns the window's
        /// rect: place it with Place() or Fill() and add the contents to it.</summary>
        public static RectTransform Window(string name, Transform parent, float alpha = 1f)
        {
            var root = UIKit.Rect(name, parent);
            var sh = UIKit.Sliced("Shadow", root, "shadow", new Color(0, 0, 0, 0.85f * alpha));
            sh.raycastTarget = false;
            sh.rectTransform.anchorMin = Vector2.zero;
            sh.rectTransform.anchorMax = Vector2.one;
            sh.rectTransform.offsetMin = new Vector2(-34, -46);
            sh.rectTransform.offsetMax = new Vector2(34, 22);
            var glass = UIKit.Sliced("Glass", root, "panel", new Color(1, 1, 1, alpha));
            glass.rectTransform.Fill();
            return root;
        }

        /// <summary>A thin brass picture frame around its parent (for art and thumbnails).</summary>
        public static Image Frame(Transform parent, float outset = 2f)
        {
            var f = UIKit.Sliced("Frame", parent, "frame", Color.white);
            f.raycastTarget = false;
            f.fillCenter = false;
            f.rectTransform.Fill(-outset);
            return f;
        }

        /// <summary>A heading in the title font with the brass ornament line under it. x, y = left end of the text.</summary>
        public static Text Heading(Transform parent, string text, float x, float y, float width, int size = 44)
        {
            var t = UIKit.Title("Heading", parent, text, size, Theme.Text, TextAnchor.MiddleLeft);
            t.rectTransform.Place(x + width / 2, y, width, size + 16);
            var sh = t.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0, 0, 0, 0.75f);
            sh.effectDistance = new Vector2(2, -2);
            return t;
        }

        public static Image Divider(Transform parent, float x, float y, float width)
        {
            var d = UIKit.Panel("Divider", parent, Color.white, Skin.Sprite("divider"));
            d.raycastTarget = false;
            d.rectTransform.Place(x, y, width, 20);
            return d;
        }

        /// <summary>The cream lettering on the fantasy button plates.</summary>
        public static readonly Color PlateText = new Color32(255, 244, 222, 255);

        /// <summary>Which fantasy plate a button color becomes: warm colors the orange (gold rim), red the
        /// crimson, blue the blue (silver rim), and quiet or dark colors the brown (silver rim).</summary>
        public static string PlateFor(Color c)
        {
            Color.RGBToHSV(c, out float h, out float s, out float v);
            h *= 360f;
            if (s < 0.55f || v < 0.35f) return "btn_brown";
            if (h < 12f || h >= 330f) return "btn_red";
            if (h < 70f) return "btn_orange";
            if (h >= 170f && h < 270f) return "btn_blue";
            return "btn_brown";
        }

        /// <summary>A button. primary = the call-to-action. Plain buttons and the call-to-action wear the fantasy
        /// plates (brown and orange); buttons given their own color keep the flat look.</summary>
        public static Button Btn(string name, Transform parent, string text, Action onClick, int fontSize = 22,
                                 Color? color = null, bool primary = false)
        {
            bool clear = color.HasValue && color.Value.a <= 0.01f;
            bool plate = !clear && (!color.HasValue || (primary && color.Value == Teal)) && Skin.Has("btn_brown");
            Image img;
            if (plate)
            {
                img = UIKit.Sliced(name, parent, primary ? "btn_orange" : "btn_brown", Color.white);
                var fit = img.gameObject.AddComponent<PlateFit>();
                // square buttons and rows of a list go back to the flat look (see PlateFit)
                bool flatPrimary = primary && Skin.Has("button_primary");
                fit.Fallback = Skin.Sprite(flatPrimary ? "button_primary" : "button");
                fit.FallbackColor = flatPrimary ? Color.white : primary ? Teal : Neutral;
                fit.RowsGoFlat = true;
            }
            else if (primary && Skin.Has("button_primary") && !color.HasValue)
                img = UIKit.Sliced(name, parent, "button_primary", Color.white);
            else if (primary && Skin.Has("button_primary") && color.HasValue && color.Value == Teal)
                img = UIKit.Sliced(name, parent, "button_primary", Color.white);
            else
                img = UIKit.Sliced(name, parent, clear ? "panel_soft" : "button", color ?? (primary ? Teal : Neutral));
            var btn = img.gameObject.AddComponent<Button>();
            var colors = btn.colors;
            colors.normalColor = new Color(0.90f, 0.90f, 0.90f, 1);
            colors.highlightedColor = Color.white;
            colors.selectedColor = new Color(0.90f, 0.90f, 0.90f, 1);
            colors.pressedColor = new Color(0.68f, 0.68f, 0.68f, 1);
            colors.disabledColor = new Color(0.45f, 0.45f, 0.5f, 0.55f);
            colors.fadeDuration = 0.08f;
            btn.colors = colors;
            var label = UIKit.Label("Label", img.transform, text, fontSize, plate ? PlateText : Theme.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            label.rectTransform.Fill(6);
            label.supportRichText = true;
            if (plate)
            {
                var sh = label.gameObject.AddComponent<Shadow>();
                sh.effectColor = new Color(0.08f, 0.04f, 0f, 0.85f);
                sh.effectDistance = new Vector2(1.5f, -2f);
            }
            else if (primary)
            {
                var sh = label.gameObject.AddComponent<Shadow>();
                sh.effectColor = new Color(0, 0.1f, 0.1f, 0.7f);
                sh.effectDistance = new Vector2(1.5f, -1.5f);
            }
            if (onClick != null) btn.onClick.AddListener(() => onClick());
            if (!clear) img.gameObject.AddComponent<HoverPop>();
            return btn;
        }

        /// <summary>One of the in-game turn buttons: a fantasy plate (orange with a gold rim, blue or brown with
        /// a silver rim, crimson; picked from the color) with cream lettering, a small second line under the words
        /// (PillSub) and a soft halo of the plate's color around it. Recolor and relabel it with SetPill.</summary>
        public static Button GlowPill(string name, Transform parent, string text, Action onClick, Color color, int fontSize = 20)
        {
            var root = UIKit.Rect(name, parent);
            var glow = UIKit.Sliced("Glow", root, "frame_glow", color);
            glow.raycastTarget = false;
            glow.rectTransform.Fill(-18);
            glow.gameObject.AddComponent<Throb>().Low = 0.6f;
            var fill = UIKit.Sliced("Fill", root, PlateFor(color), Color.white);
            fill.rectTransform.Fill();
            fill.gameObject.AddComponent<PlateFit>();
            var btn = root.gameObject.AddComponent<Button>();
            btn.targetGraphic = fill;
            var colors = btn.colors;
            colors.normalColor = new Color(0.9f, 0.9f, 0.9f, 1);
            colors.highlightedColor = Color.white;
            colors.selectedColor = new Color(0.9f, 0.9f, 0.9f, 1);
            colors.pressedColor = new Color(0.7f, 0.7f, 0.7f, 1);
            colors.disabledColor = new Color(0.5f, 0.5f, 0.55f, 0.8f);
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.08f;
            btn.colors = colors;
            var label = UIKit.Title("Label", root, text, fontSize, PlateText);
            label.raycastTarget = false;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 10;
            label.resizeTextMaxSize = fontSize;
            var sh = label.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0.08f, 0.03f, 0f, 0.9f);
            sh.effectDistance = new Vector2(1.5f, -2f);
            // the second line ("To Combat") sits in its own small orange plate just under the button
            var bubble = UIKit.Sliced("SubPlate", root, "btn_orange", Color.white);
            bubble.raycastTarget = false;
            bubble.gameObject.AddComponent<PlateFit>();
            var br = bubble.rectTransform;
            br.anchorMin = br.anchorMax = new Vector2(0.5f, 0f);
            br.pivot = new Vector2(0.5f, 1f);
            bubble.gameObject.SetActive(false);
            var sub = UIKit.Title("Sub", bubble.transform, "", Mathf.Max(12, Mathf.RoundToInt(fontSize * 0.6f)), PlateText);
            sub.rectTransform.Fill();
            sub.horizontalOverflow = HorizontalWrapMode.Overflow;
            sub.raycastTarget = false;
            var subShadow = sub.gameObject.AddComponent<Shadow>();
            subShadow.effectColor = sh.effectColor;
            subShadow.effectDistance = new Vector2(1f, -1.4f);
            var lay = root.gameObject.AddComponent<PlateLabels>();
            lay.Main = label;
            lay.Sub = sub;
            lay.SubPlate = br;
            if (onClick != null) btn.onClick.AddListener(() => onClick());
            root.gameObject.AddComponent<HoverPop>().Scale = 1.05f;
            SetPill(btn, text, color);
            return btn;
        }

        /// <summary>The small second line inside a GlowPill (for example "To Combat" under "Next"). Empty = one line.</summary>
        public static Text PillSub(Button b)
        {
            var lay = b.GetComponent<PlateLabels>();
            return lay != null ? lay.Sub : null;
        }

        /// <summary>Gives a GlowPill its words and color: the plate follows the color, and so does the halo.
        /// arrows: the orange plate with the double arrow on its right end (the button that moves the game on).</summary>
        public static void SetPill(Button b, string text, Color color, bool arrows = false)
        {
            var lay = b.GetComponent<PlateLabels>();
            if (lay != null) lay.Main.text = text;
            else UIKit.SetButtonText(b, text);
            var fill = b.transform.Find("Fill");
            if (fill != null)
            {
                string plate = PlateFor(color);
                bool withArrows = arrows && plate == "btn_orange" && Skin.Has("btn_orange_next");
                if (withArrows) plate = "btn_orange_next";
                var img = fill.GetComponent<Image>();
                var sprite = Skin.Sprite(plate);
                if (img.sprite != sprite)
                {
                    img.sprite = sprite;
                    var fit = fill.GetComponent<PlateFit>();
                    if (fit != null) fit.Refit();
                }
                if (lay != null) lay.Arrows = withArrows;
            }
            var glow = b.transform.Find("Glow");
            if (glow != null)
            {
                var g = glow.GetComponent<Image>();
                g.color = new Color(color.r, color.g, color.b, g.color.a);       // the halo's alpha is breathing (Throb)
            }
        }

        /// <summary>Lights or puts out the breathing glow behind a GlowPill.</summary>
        public static void SetPillGlow(Button b, bool on)
        {
            var g = b.transform.Find("Glow");
            if (g != null && g.gameObject.activeSelf != on) g.gameObject.SetActive(on);
        }

        /// <summary>Stops a button from growing under the mouse (for rows in a list). Returns the same button.</summary>
        public static Button Flat(Button b)
        {
            var pop = b.GetComponent<HoverPop>();
            if (pop != null) UnityEngine.Object.Destroy(pop);
            var fit = b.GetComponent<PlateFit>();
            if (fit != null) fit.Plain();
            return b;
        }

        /// <summary>A square button that shows an icon instead of text.</summary>
        public static Button IconBtn(string name, Transform parent, string icon, Action onClick, float size = 48, Color? color = null)
        {
            var b = Btn(name, parent, "", onClick, 12, color);
            b.GetComponent<RectTransform>().sizeDelta = new Vector2(size, size);
            var ic = UIKit.Icon("Icon", b.transform, icon, Theme.Text, size * 0.56f);
            ic.rectTransform.anchorMin = ic.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            ic.rectTransform.anchoredPosition = Vector2.zero;
            return b;
        }

        /// <summary>An on/off switch with its label on the left (rich text, so a small hint line can follow the
        /// label). Calls onChange with the new value. Returns the whole row.</summary>
        public static RectTransform Toggle(string name, Transform parent, string label, bool value, Action<bool> onChange,
                                           float width = 640)
        {
            var row = UIKit.Rect(name, parent);
            row.sizeDelta = new Vector2(width, 60);
            var text = UIKit.Label("Label", row, label, 22, Theme.Text, TextAnchor.MiddleLeft);
            text.supportRichText = true;
            text.rectTransform.Fill();
            text.rectTransform.offsetMax = new Vector2(-110, 0);
            var track = UIKit.Sliced("Track", row, "pill", Color.white);
            track.rectTransform.anchorMin = track.rectTransform.anchorMax = new Vector2(1, 0.5f);
            track.rectTransform.pivot = new Vector2(1, 0.5f);
            track.rectTransform.anchoredPosition = Vector2.zero;
            track.rectTransform.sizeDelta = new Vector2(84, 40);
            var knob = UIKit.Panel("Knob", track.transform, Color.white, Theme.Round);
            knob.raycastTarget = false;
            knob.rectTransform.sizeDelta = new Vector2(32, 32);
            bool state = value;
            Action paint = () =>
            {
                track.color = state ? TealBright : (Color)new Color32(46, 50, 84, 255);
                knob.rectTransform.anchorMin = knob.rectTransform.anchorMax = new Vector2(state ? 1 : 0, 0.5f);
                knob.rectTransform.anchoredPosition = new Vector2(state ? -21 : 21, 0);
                knob.color = state ? Color.white : (Color)new Color32(170, 172, 196, 255);
            };
            paint();
            var btn = track.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() => { state = !state; paint(); if (onChange != null) onChange(state); });
            return row;
        }

        /// <summary>A setting's label (with an optional smaller hint under it), for rows that end in a button or choices.</summary>
        public static Text RowLabel(Transform parent, string label, string hint, float x, float y, float width)
        {
            string text = string.IsNullOrEmpty(hint) ? label : label + "\n<size=16><color=#A0A2C0>" + hint + "</color></size>";
            var t = UIKit.Label("RowLabel", parent, text, 22, Theme.Text, TextAnchor.MiddleLeft);
            t.supportRichText = true;
            t.rectTransform.Place(x + width / 2, y, width, 60);
            return t;
        }

        /// <summary>A small rounded tag ("MINE", "PLAYING"...).</summary>
        public static Image Badge(Transform parent, string text, Color bg, Color fg, float x, float y, float w = 76)
        {
            var b = UIKit.Sliced("Badge" + text, parent, "pill", bg);
            b.rectTransform.Place(x, y, w, 26);
            b.raycastTarget = false;
            var t = UIKit.Label("Text", b.transform, text, 14, fg, TextAnchor.MiddleCenter, FontStyle.Bold);
            t.rectTransform.Fill();
            return b;
        }

        /// <summary>A soft coloured halo around its parent, used to mark the selected item. Starts hidden.</summary>
        public static Image Halo(Transform parent, Color color, float outset = 24f)
        {
            var g = UIKit.Sliced("Halo", parent, "frame_glow", color);
            g.raycastTarget = false;
            g.rectTransform.Fill(-outset);
            g.gameObject.SetActive(false);
            return g;
        }

        /// <summary>A dark veil over everything behind a pop-up. Clicking it runs onClick (if given).</summary>
        public static Image Veil(Transform parent, Action onClick = null, float alpha = 0.80f)
        {
            var shade = UIKit.Panel("Veil", parent, new Color(0.01f, 0.01f, 0.04f, alpha));
            shade.rectTransform.Fill();
            if (onClick != null)
            {
                var b = shade.gameObject.AddComponent<Button>();
                b.transition = Selectable.Transition.None;
                b.onClick.AddListener(() => onClick());
            }
            return shade;
        }

        /// <summary>Gives a text a soft drop shadow so it reads over art.</summary>
        public static Text Shadowed(Text t, float alpha = 0.85f)
        {
            var sh = t.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0, 0, 0, alpha);
            sh.effectDistance = new Vector2(1.5f, -1.5f);
            return t;
        }

        /// <summary>A row of choices where exactly one is picked (like radio buttons).</summary>
        public static RectTransform Segmented(string name, Transform parent, string[] options, int index, Action<int> onChange,
                                              float width = 420, float height = 46, int fontSize = 19)
        {
            var row = UIKit.Rect(name, parent);
            row.sizeDelta = new Vector2(width, height);
            var buttons = new Button[options.Length];
            float w = (width - (options.Length - 1) * 6) / options.Length;
            int current = index;
            Action paint = () =>
            {
                for (int i = 0; i < buttons.Length; i++)
                {
                    buttons[i].GetComponent<Image>().color = i == current ? TealBright : (Color)new Color32(46, 52, 96, 255);
                    buttons[i].GetComponentInChildren<Text>().color = i == current ? Color.white : Theme.TextDim;
                }
            };
            for (int i = 0; i < options.Length; i++)
            {
                int k = i;
                var b = Btn("Option" + i, row, options[i], () => { current = k; paint(); if (onChange != null) onChange(k); }, fontSize, new Color32(46, 52, 96, 255));
                b.GetComponent<RectTransform>().Place(-width / 2 + w / 2 + i * (w + 6), 0, w, height);
                buttons[i] = b;
            }
            paint();
            return row;
        }

        /// <summary>A text box. Multi-line boxes keep new lines (for decklists).</summary>
        public static InputField Input(string name, Transform parent, string placeholder, int fontSize, bool multiline = false)
        {
            var bg = RoundPanel(name, parent, new Color32(7, 9, 22, 240));
            var edge = UIKit.Sliced("Edge", bg.transform, "frame_glow", new Color(Theme.Aether.r, Theme.Aether.g, Theme.Aether.b, 0f));
            edge.raycastTarget = false;
            edge.rectTransform.Fill(-34);
            var input = bg.gameObject.AddComponent<InputField>();
            var align = multiline ? TextAnchor.UpperLeft : TextAnchor.MiddleLeft;
            var text = UIKit.Label("Text", bg.transform, "", fontSize, Theme.Text, align);
            text.supportRichText = false;
            text.rectTransform.Fill(14);
            var ph = UIKit.Label("Placeholder", bg.transform, placeholder, fontSize, new Color(0.62f, 0.63f, 0.74f, 0.7f), align, FontStyle.Italic);
            ph.rectTransform.Fill(14);
            input.textComponent = text;
            input.placeholder = ph;
            input.lineType = multiline ? InputField.LineType.MultiLineNewline : InputField.LineType.SingleLine;
            input.caretColor = Theme.Aether;
            input.selectionColor = new Color(Theme.Aether.r, Theme.Aether.g, Theme.Aether.b, 0.35f);
            input.customCaretColor = true;
            input.transition = Selectable.Transition.None;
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
                var g = UIKit.Panel("Gem" + colors[i], row, Color.white, Mana(colors[i]));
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
        public static void Cover(RawImage img, Texture tex, float alpha = 1f, float focusY = 0.5f)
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
            grid.padding = new RectOffset(14, 14, 14, 14);
            grid.childAlignment = TextAnchor.UpperCenter;
            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.viewport = viewport;
            scroll.content = content;
            return content;
        }

        /// <summary>Fades a freshly built screen or window in (and lets it rise a little).</summary>
        public static void FadeIn(Component c, float seconds = 0.22f, float rise = 14f)
        {
            if (c == null) return;
            var f = c.gameObject.AddComponent<FadeInEffect>();
            f.Seconds = seconds;
            f.Rise = rise;
        }
    }

    /// <summary>Grows a button a touch while the mouse is over it.</summary>
    public class HoverPop : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public float Scale = 1.035f;
        bool over;
        Selectable selectable;

        void Awake() { selectable = GetComponent<Selectable>(); }
        void OnDisable() { over = false; transform.localScale = Vector3.one; }
        public void OnPointerEnter(PointerEventData e) { over = true; }
        public void OnPointerExit(PointerEventData e) { over = false; }

        void Update()
        {
            bool on = over && (selectable == null || selectable.interactable);
            float target = on ? Scale : 1f;
            float s = Mathf.Lerp(transform.localScale.x, target, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 18f));
            transform.localScale = new Vector3(s, s, 1f);
        }
    }

    /// <summary>Keeps a fantasy button plate's round ends round: scales the plate's ends to the button's height.
    /// With a Fallback, a button that is nearly square, or a row in a list (it doesn't grow under the mouse),
    /// goes back to the flat look, since a bar with round ends doesn't fit there.</summary>
    public class PlateFit : MonoBehaviour
    {
        public Sprite Fallback;
        public Color FallbackColor = Color.white;
        public bool RowsGoFlat;
        Image img;
        bool plain;

        void Start()
        {
            var rt = (RectTransform)transform;
            if (Fallback != null && ((RowsGoFlat && GetComponent<HoverPop>() == null) || rt.rect.width < rt.rect.height * 1.7f))
                Plain();
            else Refit();
        }

        void OnRectTransformDimensionsChange() { Refit(); }

        public void Refit()
        {
            if (plain) return;
            if (img == null) img = GetComponent<Image>();
            if (img == null || img.sprite == null) return;
            float h = ((RectTransform)transform).rect.height;
            if (h > 1f) img.pixelsPerUnitMultiplier = img.sprite.rect.height / h;
        }

        /// <summary>Back to the flat button look.</summary>
        public void Plain()
        {
            if (plain || Fallback == null) return;
            plain = true;
            if (img == null) img = GetComponent<Image>();
            if (img == null) return;
            img.sprite = Fallback;
            img.color = FallbackColor;
            img.pixelsPerUnitMultiplier = 1f;
            var t = GetComponentInChildren<Text>();
            if (t != null && t.color == MenuKit.PlateText) t.color = Theme.Text;
        }
    }

    /// <summary>Lays out a GlowPill's words: the main words centered on the button (clear of its round ends and
    /// of the double arrow), and the second line, when there is one, in its own small plate just under it,
    /// as wide as its words.</summary>
    public class PlateLabels : MonoBehaviour
    {
        public Text Main, Sub;
        public RectTransform SubPlate;
        public bool Arrows;
        Vector3 last = new Vector3(-1, -1, -1);
        string lastSub;

        void LateUpdate()
        {
            if (Main == null) return;
            var rt = (RectTransform)transform;
            float h = rt.rect.height, w = rt.rect.width;
            bool two = Sub != null && Sub.gameObject.activeSelf && !string.IsNullOrEmpty(Sub.text);
            var key = new Vector3(h, w, Arrows ? 1 : 0);
            if (key != last)
            {
                last = key;
                // the same room on both sides, so the words stay in the middle even beside the arrows
                float side = Mathf.Min(h * 0.32f, w * 0.18f) + (Arrows ? h * 0.48f : 0f);
                var m = Main.rectTransform;
                m.anchorMin = Vector2.zero;
                m.anchorMax = Vector2.one;
                m.offsetMin = new Vector2(side, h * 0.1f);
                m.offsetMax = new Vector2(-side, -h * 0.1f);
                lastSub = null;
            }
            if (SubPlate == null) return;
            if (SubPlate.gameObject.activeSelf != two) SubPlate.gameObject.SetActive(two);
            if (!two || Sub.text == lastSub) return;
            lastSub = Sub.text;
            float ph = Mathf.Round(Mathf.Clamp(h * 0.5f, 26f, 34f));
            SubPlate.anchoredPosition = new Vector2(0, -3f);
            SubPlate.sizeDelta = new Vector2(Mathf.Max(ph * 3.4f, Sub.preferredWidth + ph * 1.3f), ph);
        }
    }

    /// <summary>Fade and rise on appearing; removes itself when done.</summary>
    public class FadeInEffect : MonoBehaviour
    {
        public float Seconds = 0.22f, Rise = 14f;
        CanvasGroup group;
        RectTransform rt;
        Vector2 home;
        float t;
        bool addedGroup;

        // invisible from the frame it is added: Start can come a frame later, and until then the new screen would
        // show at full strength for that frame before the fade begins from nothing
        void Awake()
        {
            group = GetComponent<CanvasGroup>();
            if (group == null) { group = gameObject.AddComponent<CanvasGroup>(); addedGroup = true; }
            group.alpha = 0f;
        }

        void Start()
        {
            if (group == null) Awake();
            rt = transform as RectTransform;
            if (rt != null) home = rt.anchoredPosition;
            Apply(0);
        }

        void Apply(float k)
        {
            float e = 1f - (1f - k) * (1f - k);
            group.alpha = e;
            if (rt != null && Rise != 0) rt.anchoredPosition = home + new Vector2(0, -Rise * (1f - e));
        }

        void Update()
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / Mathf.Max(0.01f, Seconds));
            Apply(k);
            if (k >= 1f)
            {
                if (addedGroup) Destroy(group);
                Destroy(this);
            }
        }
    }
}
