// Battle for the Planes - small helpers that build the interface from code, so the project
// needs no hand-made scenes or prefabs. Also holds the game's own color theme, its fonts and the
// loader for the interface art in Resources/UI (frames, buttons, icons, the card back, the emblem).
// All of that art is original, drawn by the scripts in tools/ui.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Planes
{
    public static class Theme
    {
        // "Aether night" palette: deep indigo with teal and brass accents.
        public static readonly Color Background = new Color32(10, 12, 28, 255);
        public static readonly Color Panel = new Color32(20, 24, 48, 235);
        public static readonly Color PanelLight = new Color32(44, 50, 92, 255);
        public static readonly Color Brass = new Color32(222, 184, 104, 255);
        public static readonly Color Aether = new Color32(92, 230, 214, 255);
        public static readonly Color Ember = new Color32(255, 150, 70, 255);
        public static readonly Color Text = new Color32(236, 234, 246, 255);
        public static readonly Color TextDim = new Color32(166, 168, 198, 255);
        public static readonly Color Danger = new Color32(236, 84, 94, 255);

        static readonly Color[] FrameColors =
        {
            new Color32(222, 214, 180, 255), new Color32(70, 130, 210, 255), new Color32(80, 70, 90, 255),
            new Color32(200, 80, 60, 255), new Color32(70, 150, 90, 255),
        };

        public static Color CardFrame(string colors)
        {
            if (string.IsNullOrEmpty(colors)) return new Color32(120, 120, 130, 255);
            colors = colors.ToUpperInvariant();
            int count = 0;
            Color sum = Color.black;
            for (int i = 0; i < 5; i++)
            {
                if (colors.IndexOf("WUBRG"[i]) < 0) continue;
                sum += FrameColors[i];
                count++;
            }
            if (count == 0) return new Color32(150, 150, 160, 255);
            if (count > 1) return new Color32(200, 170, 90, 255); // multicolor: brass
            return sum;
        }

        // ----- fonts: Cinzel for titles, Alegreya Sans for everything else (both SIL Open Font License,
        // see Resources/Fonts). If a font file is missing the built-in font is used instead.
        static Font body, bodyBold, bodyMedium, bodyItalic, title, builtin;

        static Font Builtin
        {
            get
            {
                if (builtin == null) builtin = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                return builtin;
            }
        }

        static Font Load(ref Font slot, string name)
        {
            if (slot == null) slot = Resources.Load<Font>("Fonts/" + name);
            return slot != null ? slot : Builtin;
        }

        public static Font Font => Load(ref body, "AlegreyaSans-Regular");
        public static Font FontBold => Load(ref bodyBold, "AlegreyaSans-Bold");
        public static Font FontMedium => Load(ref bodyMedium, "AlegreyaSans-Medium");
        public static Font FontItalic => Load(ref bodyItalic, "AlegreyaSans-Italic");
        public static Font FontTitle => Load(ref title, "Cinzel-Bold");
        static int hasFonts = -1;
        public static bool HasFonts
        {
            get
            {
                if (hasFonts < 0) hasFonts = Resources.Load<Font>("Fonts/AlegreyaSans-Regular") != null ? 1 : 0;
                return hasFonts == 1;
            }
        }

        /// <summary>The original card back (Resources/UI/cardback).</summary>
        public static Sprite CardBack => Skin.Sprite("cardback");

        /// <summary>A soft white circle, used for round badges.</summary>
        static Sprite round;
        public static Sprite Round
        {
            get
            {
                if (round != null) return round;
                const int s = 96;
                var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(s / 2f, s / 2f));
                    tex.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(s / 2f - 1f - d + 0.5f)));
                }
                tex.Apply();
                round = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f));
                return round;
            }
        }
    }

    /// <summary>Loads the interface art from Resources/UI and turns it into sprites (9-sliced where a border is given).</summary>
    public static class Skin
    {
        static readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();
        static readonly Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>();
        static Sprite fallback;

        // name -> (border in source pixels, source width in pixels)
        static readonly Dictionary<string, Vector2> Borders = new Dictionary<string, Vector2>
        {
            { "panel", new Vector2(40, 192) }, { "panel_soft", new Vector2(22, 96) }, { "button", new Vector2(20, 96) },
            { "pill", new Vector2(47, 96) }, { "action_fill", new Vector2(46, 96) }, { "action_rim", new Vector2(46, 96) }, { "action_edge", new Vector2(46, 96) }, { "button_primary", new Vector2(24, 128) }, { "frame", new Vector2(18, 96) },
            { "shadow", new Vector2(50, 128) }, { "frame_glow", new Vector2(50, 128) },
        };

        // The deck editor's art ("ed_", drawn by tools/ui/make_editor.py) is twice as fine: 2 pixels per layout
        // unit. Slice borders in source pixels: left, bottom, right, top.
        static readonly Dictionary<string, Vector4> EdBorders = new Dictionary<string, Vector4>
        {
            { "ed_trim", new Vector4(18, 18, 18, 18) },
            { "ed_active", new Vector4(18, 18, 18, 18) },
            { "ed_row", new Vector4(18, 18, 18, 18) },
            { "ed_focus", new Vector4(24, 24, 24, 24) },
            { "ed_page", new Vector4(28, 28, 28, 28) },
            { "ed_bevel", new Vector4(16, 16, 16, 16) }, { "ed_plate", new Vector4(12, 12, 12, 12) }, { "ed_inset", new Vector4(16, 16, 16, 16) },
            { "ed_card", new Vector4(26, 26, 26, 26) }, { "ed_curvecol", new Vector4(0, 8, 0, 12) },
        };

        public static Texture2D Texture(string path)
        {
            if (textures.TryGetValue(path, out var t)) return t;
            t = Resources.Load<Texture2D>(path);
            textures[path] = t;
            return t;
        }

        /// <summary>A sprite from Resources/UI/name. Returns a plain rounded shape if the file is missing.</summary>
        public static Sprite Sprite(string name)
        {
            if (sprites.TryGetValue(name, out var s) && s != null) return s;
            var tex = Texture("UI/" + name);
            if (tex == null) return Fallback;
            if (Plates.ContainsKey(name)) return PlateSprite(name, tex);
            tex.wrapMode = TextureWrapMode.Clamp;
            Vector4 border = Vector4.zero;
            if (Borders.TryGetValue(name, out var b))
            {
                float px = b.x * tex.width / b.y, py = b.x * tex.height / b.y;
                // the primary button is wider than tall in the source; its border is the same on every side
                if (name == "button_primary") py = b.x * tex.height / 96f;
                border = new Vector4(px, py, px, py);
            }
            bool fine = name.StartsWith("ed_");
            if (EdBorders.TryGetValue(name, out var eb)) border = eb;
            s = UnityEngine.Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), fine ? 200 : 100, 0,
                SpriteMeshType.FullRect, border);
            sprites[name] = s;
            return s;
        }

        public static bool Has(string name) => Texture("UI/" + name) != null;

        // The fantasy button plates (btn_*): wide bars with round metal ends. Only the ends are kept
        // (left and right border in source pixels, source width); the middle stretches, and the whole plate
        // is scaled to the button's height (PlateFit), so the ends stay round at any size.
        static readonly Dictionary<string, Vector3> Plates = new Dictionary<string, Vector3>
        {
            { "btn_orange", new Vector3(99, 99, 211) }, { "btn_orange_next", new Vector3(99, 121, 234) },
            { "btn_red", new Vector3(99, 99, 211) }, { "btn_blue", new Vector3(99, 99, 211) },
            { "btn_brown", new Vector3(99, 99, 211) },
        };

        static Sprite PlateSprite(string name, Texture2D tex)
        {
            var plate = Plates[name];
            float k = tex.width / plate.z;
            tex.wrapMode = TextureWrapMode.Clamp;
            var s = UnityEngine.Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100, 0,
                SpriteMeshType.FullRect, new Vector4(plate.x * k, 0, plate.y * k, 0));
            sprites[name] = s;
            return s;
        }

        /// <summary>White rounded rectangle drawn in code, used only when an art file is missing.</summary>
        static Sprite Fallback
        {
            get
            {
                if (fallback != null) return fallback;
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
                fallback = UnityEngine.Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100, 0,
                    SpriteMeshType.FullRect, new Vector4(r + 2, r + 2, r + 2, r + 2));
                return fallback;
            }
        }
    }

    public static class UIKit
    {
        public static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            go.layer = parent.gameObject.layer;
            return (RectTransform)go.transform;
        }

        /// <summary>Place a rect by its center, in the 1920x1080 reference space (0,0 = middle of the screen).</summary>
        public static RectTransform Place(this RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        public static RectTransform Fill(this RectTransform rt, float inset = 0)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(inset, inset);
            rt.offsetMax = new Vector2(-inset, -inset);
            return rt;
        }

        public static Image Panel(string name, Transform parent, Color color, Sprite sprite = null)
        {
            var rt = Rect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            if (sprite != null) img.sprite = sprite;
            return img;
        }

        /// <summary>A 9-sliced image from the interface art (panel, frame, shadow...).</summary>
        public static Image Sliced(string name, Transform parent, string art, Color color)
        {
            var img = Panel(name, parent, color, Skin.Sprite(art));
            img.type = Image.Type.Sliced;
            return img;
        }

        /// <summary>An icon from the interface art (white, tinted with <paramref name="color"/>).</summary>
        public static Image Icon(string name, Transform parent, string icon, Color color, float size)
        {
            var img = Panel(name, parent, color, Skin.Sprite("icon_" + icon));
            img.raycastTarget = false;
            img.preserveAspect = true;
            img.rectTransform.sizeDelta = new Vector2(size, size);
            return img;
        }

        public static Text Label(string name, Transform parent, string text, int size, Color color,
                                 TextAnchor align = TextAnchor.MiddleCenter, FontStyle style = FontStyle.Normal)
        {
            var rt = Rect(name, parent);
            var t = rt.gameObject.AddComponent<Text>();
            // big bold text is a title (Cinzel); the rest is body text, using real bold and italic cuts
            if (Theme.HasFonts)
            {
                if (style == FontStyle.Bold && size >= 28) { t.font = Theme.FontTitle; style = FontStyle.Normal; }
                else if (style == FontStyle.Bold) { t.font = Theme.FontBold; style = FontStyle.Normal; }
                else if (style == FontStyle.Italic) { t.font = Theme.FontItalic; style = FontStyle.Normal; }
                else t.font = Theme.Font;
            }
            else t.font = Theme.Font;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.fontStyle = style;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            t.raycastTarget = false;
            return t;
        }

        /// <summary>A title in the display font at any size.</summary>
        public static Text Title(string name, Transform parent, string text, int size, Color color,
                                 TextAnchor align = TextAnchor.MiddleCenter)
        {
            var t = Label(name, parent, text, size, color, align);
            t.font = Theme.FontTitle;
            return t;
        }

        /// <summary>The plain in-game button (same look as MenuKit.Btn; kept for the table's panels).</summary>
        public static Button Button(string name, Transform parent, string text, Action onClick,
                                    Color? color = null, int fontSize = 24)
        {
            return MenuKit.Btn(name, parent, text, onClick, fontSize, color);
        }

        public static void SetButtonText(Button b, string text)
        {
            var t = b.GetComponentInChildren<Text>();
            if (t != null) t.text = text;
        }

        /// <summary>A vertical scrolling list. Add children to the returned content transform.</summary>
        public static RectTransform ScrollList(string name, Transform parent, out ScrollRect scroll)
        {
            var bg = Sliced(name, parent, "panel_soft", new Color(0, 0, 0, 0.32f));
            scroll = bg.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.scrollSensitivity = 34;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            var viewport = Rect("Viewport", bg.transform).Fill(6);
            viewport.gameObject.AddComponent<RectMask2D>();
            var content = Rect("Content", viewport);
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = new Vector2(1, 1);
            content.pivot = new Vector2(0.5f, 1);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 6;
            layout.padding = new RectOffset(6, 6, 6, 6);
            layout.childForceExpandHeight = false;
            layout.childControlHeight = true;
            layout.childControlWidth = true;
            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.viewport = viewport;
            scroll.content = content;
            return content;
        }

        public static void Height(Component c, float h)
        {
            var le = c.gameObject.GetComponent<LayoutElement>();
            if (le == null) le = c.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = h;
            le.minHeight = h;
        }

        public static void Clear(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--) UnityEngine.Object.Destroy(t.GetChild(i).gameObject);
        }

        /// <summary>Creates the canvas, camera and event system the whole game draws into.</summary>
        public static Canvas CreateRootCanvas()
        {
            var camGo = new GameObject("Camera");
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Theme.Background;
            cam.orthographic = true;

            var go = new GameObject("Canvas", typeof(RectTransform));
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            // the whole 1920 x 1080 layout always fits on screen, matching the table camera (TableView)
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            go.AddComponent<GraphicRaycaster>();

            if (UnityEngine.Object.FindAnyObjectByType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem", typeof(EventSystem));
                // Works with either input setting (old Input Manager or the new Input System package).
                var newInput = Type.GetType("UnityEngine.InputSystem.UI.InputSystemUIInputModule, Unity.InputSystem");
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
                if (newInput != null) es.AddComponent(newInput);
#else
                es.AddComponent<StandaloneInputModule>();
#endif
            }
            return canvas;
        }
    }
}
