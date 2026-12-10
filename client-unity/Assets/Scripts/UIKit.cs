// Battle for the Planes - small helpers that build the interface from code, so the project
// needs no hand-made scenes or prefabs. Also holds the game's own color theme and the
// procedurally generated playmat and card back (original art, nothing copied).
using System;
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
        public static readonly Color PanelLight = new Color32(36, 42, 78, 240);
        public static readonly Color Brass = new Color32(214, 176, 98, 255);
        public static readonly Color Aether = new Color32(92, 230, 214, 255);
        public static readonly Color Ember = new Color32(255, 150, 70, 255);
        public static readonly Color Text = new Color32(232, 230, 244, 255);
        public static readonly Color TextDim = new Color32(160, 160, 190, 255);
        public static readonly Color Danger = new Color32(230, 80, 90, 255);

        public static Color CardFrame(string colors)
        {
            if (string.IsNullOrEmpty(colors)) return new Color32(120, 120, 130, 255);
            colors = colors.ToUpperInvariant();
            int count = 0;
            Color sum = Color.black;
            void Add(char k, Color c) { if (colors.IndexOf(k) >= 0) { sum += c; count++; } }
            Add('W', new Color32(222, 214, 180, 255));
            Add('U', new Color32(70, 130, 210, 255));
            Add('B', new Color32(80, 70, 90, 255));
            Add('R', new Color32(200, 80, 60, 255));
            Add('G', new Color32(70, 150, 90, 255));
            if (count == 0) return new Color32(150, 150, 160, 255);
            if (count > 1) return new Color32(200, 170, 90, 255); // multicolor: brass
            return sum;
        }

        static Font font;
        public static Font Font
        {
            get
            {
                if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                return font;
            }
        }

        static Sprite playmat, cardBack, round;

        /// <summary>Original procedural playmat: indigo radial glow, faint orbit rings and stars.</summary>
        public static Sprite Playmat
        {
            get
            {
                if (playmat != null) return playmat;
                const int w = 512, h = 288;
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                var rnd = new System.Random(7);
                var px = new Color[w * h];
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float nx = (x - w / 2f) / (w / 2f), ny = (y - h / 2f) / (h / 2f);
                    float d = Mathf.Sqrt(nx * nx * 0.6f + ny * ny);
                    Color c = Color.Lerp(new Color32(34, 30, 78, 255), new Color32(8, 10, 24, 255), Mathf.Clamp01(d));
                    float ring = Mathf.Abs(Mathf.Sin(d * 18f));
                    if (ring < 0.03f) c = Color.Lerp(c, Aether, 0.12f * (1 - d));
                    if (Mathf.Abs(ny) < 0.004f) c = Color.Lerp(c, Brass, 0.25f); // the line between the two sides
                    px[y * w + x] = c;
                }
                for (int i = 0; i < 260; i++)
                {
                    int x = rnd.Next(w), y = rnd.Next(h);
                    px[y * w + x] = Color.Lerp(px[y * w + x], Color.white, (float)rnd.NextDouble() * 0.6f);
                }
                tex.SetPixels(px);
                tex.Apply();
                playmat = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
                return playmat;
            }
        }

        /// <summary>Original card back: dark violet with a brass ring and a teal core.</summary>
        public static Sprite CardBack
        {
            get
            {
                if (cardBack != null) return cardBack;
                const int w = 100, h = 140;
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float nx = (x - w / 2f) / (w / 2f), ny = (y - h / 2f) / (h / 2f) * 1.4f;
                    float d = Mathf.Sqrt(nx * nx + ny * ny);
                    Color c = Color.Lerp(new Color32(60, 36, 96, 255), new Color32(18, 12, 34, 255), d);
                    if (Mathf.Abs(d - 0.62f) < 0.05f) c = Brass;
                    if (d < 0.22f) c = Color.Lerp(Aether, c, d / 0.22f);
                    if (x < 4 || y < 4 || x >= w - 4 || y >= h - 4) c = new Color32(12, 10, 20, 255);
                    tex.SetPixel(x, y, c);
                }
                tex.Apply();
                cardBack = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
                return cardBack;
            }
        }

        /// <summary>A soft white circle, used for life orbs and badges.</summary>
        public static Sprite Round
        {
            get
            {
                if (round != null) return round;
                const int s = 64;
                var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
                for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(s / 2f - 0.5f, s / 2f - 0.5f)) / (s / 2f);
                    tex.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01((1 - d) * 8f)));
                }
                tex.Apply();
                round = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f));
                return round;
            }
        }
    }

    public static class UIKit
    {
        public static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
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

        public static Text Label(string name, Transform parent, string text, int size, Color color,
                                 TextAnchor align = TextAnchor.MiddleCenter, FontStyle style = FontStyle.Normal)
        {
            var rt = Rect(name, parent);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = Theme.Font;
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

        public static Button Button(string name, Transform parent, string text, Action onClick,
                                    Color? color = null, int fontSize = 24)
        {
            var img = Panel(name, parent, color ?? Theme.PanelLight);
            var btn = img.gameObject.AddComponent<Button>();
            var colors = btn.colors;
            colors.highlightedColor = new Color(1.25f, 1.25f, 1.25f, 1);
            colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1);
            colors.disabledColor = new Color(0.45f, 0.45f, 0.5f, 0.6f);
            btn.colors = colors;
            var outline = img.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(Theme.Brass.r, Theme.Brass.g, Theme.Brass.b, 0.8f);
            outline.effectDistance = new Vector2(2, -2);
            var label = Label("Label", img.transform, text, fontSize, Theme.Text);
            label.rectTransform.Fill(4);
            if (onClick != null) btn.onClick.AddListener(() => onClick());
            return btn;
        }

        public static void SetButtonText(Button b, string text)
        {
            var t = b.GetComponentInChildren<Text>();
            if (t != null) t.text = text;
        }

        /// <summary>A vertical scrolling list. Add children to the returned content transform.</summary>
        public static RectTransform ScrollList(string name, Transform parent, out ScrollRect scroll)
        {
            var bg = Panel(name, parent, new Color(0, 0, 0, 0.35f));
            scroll = bg.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.scrollSensitivity = 30;
            var viewport = Rect("Viewport", bg.transform).Fill(4);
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
