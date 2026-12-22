// Battle for the Planes - full-screen background art behind a menu. The pictures are renders of the
// game's own 3D battlefields (Resources/Backgrounds, made by tools/playmats/build_realm.py), shown so
// they always fill the window, drifting slowly, with a vignette and a tint to keep text readable.
// The main menu's backdrop can show the player's own wallpapers instead (MenuWallpapers), with a small
// credit for the art in the corner; it falls back to the game's own picture when there are none.
using System;
using UnityEngine;
using UnityEngine.UI;

namespace Planes
{
    public class Backdrop : MonoBehaviour
    {
        RawImage back, front;
        Image tint;
        string shown;
        float fade = 1f, clock;
        RectTransform rt;

        // main menu: the player's wallpapers (see MenuWallpapers)
        bool menuArt;
        string fallbackName;
        Text credit;
        Button creditBtn;
        Action openPicker;
        bool packsCredit;           // the Packs page's own credit: larger, inset, over a navy fade (Step 4.5)
        Image creditFade;
        static Sprite cornerFade;

        /// <summary>Creates a backdrop that fills <paramref name="parent"/> and shows the picture called name.</summary>
        /// <summary>With menu set, shows the player's menu wallpaper (see MenuWallpapers) and only uses the picture
        /// called name when there is none.</summary>
        public static Backdrop Create(Transform parent, string name, float dim = 0.42f, bool menu = false)
        {
            var root = UIKit.Rect("Backdrop", parent).Fill();
            var b = root.gameObject.AddComponent<Backdrop>();
            b.rt = root;
            var floor = UIKit.Panel("Base", root, Theme.Background);
            floor.rectTransform.Fill();
            b.back = Layer("Back", root);
            b.front = Layer("Front", root);
            b.tint = UIKit.Panel("Tint", root, new Color(0.02f, 0.03f, 0.08f, dim));
            b.tint.rectTransform.Fill();
            b.tint.raycastTarget = false;
            if (Skin.Has("vignette"))
            {
                var v = UIKit.Panel("Vignette", root, Color.white, Skin.Sprite("vignette"));
                v.rectTransform.Fill();
                v.raycastTarget = false;
            }
            b.BuildCredit(root);
            if (menu) b.ShowMenu(name, dim); else b.Show(name, dim);
            b.fade = 1f;
            b.Paint();
            return b;
        }

        /// <summary>Lets the art credit in the corner open the menu background settings when clicked.</summary>
        public void OnCreditClick(Action open)
        {
            openPicker = open;
            PaintCredit();
        }

        /// <summary>The Packs page's credit (Step 4.5): 21 px italic on 32 px lines, 36 from the right and bottom edges,
        /// wrapping upward, only the words clickable, over a navy fade in the lower right corner that hides the
        /// lettering some wallpapers carry there. Every other page has the small credit as before.</summary>
        public void PacksCredit(bool on)
        {
            if (packsCredit == on) return;
            packsCredit = on;
            PaintCredit();
        }

        /// <summary>660 x 138, transparent at its top and left edges, opaque from 28% across and 51% down.</summary>
        static Sprite CornerFade
        {
            get
            {
                if (cornerFade != null) return cornerFade;
                const int w = 132, h = 28;
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        float across = (x + 0.5f) / w, down = 1f - (y + 0.5f) / h;
                        float a = Mathf.SmoothStep(0f, 1f, across / 0.28f) * Mathf.SmoothStep(0f, 1f, down / 0.51f);
                        tex.SetPixel(x, y, new Color(1, 1, 1, a));
                    }
                tex.Apply();
                cornerFade = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
                return cornerFade;
            }
        }

        void BuildCredit(RectTransform root)
        {
            creditFade = UIKit.Panel("CreditFade", root, new Color32(8, 9, 22, 255), CornerFade);
            creditFade.raycastTarget = false;
            var cf = creditFade.rectTransform;
            cf.anchorMin = cf.anchorMax = cf.pivot = new Vector2(1, 0);
            cf.anchoredPosition = Vector2.zero;
            cf.sizeDelta = new Vector2(660, 138);
            creditFade.gameObject.SetActive(false);
            var holder = UIKit.Rect("Credit", root);
            holder.anchorMin = holder.anchorMax = holder.pivot = new Vector2(1, 0);
            holder.anchoredPosition = new Vector2(-22, 12);
            holder.sizeDelta = new Vector2(900, 30);
            var hit = holder.gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0.001f);
            creditBtn = holder.gameObject.AddComponent<Button>();
            creditBtn.transition = Selectable.Transition.None;
            creditBtn.onClick.AddListener(() => { if (openPicker != null) openPicker(); });
            credit = UIKit.Label("Text", holder, "", 15, new Color(1, 1, 1, 0.62f), TextAnchor.MiddleRight, FontStyle.Italic);
            credit.rectTransform.Fill();
            credit.raycastTarget = false;
            MenuKit.Shadowed(credit, 0.9f);
            MenuKit.OnHover(creditBtn, () => { if (openPicker != null) credit.color = new Color(1, 1, 1, 0.95f); },
                                       () => credit.color = new Color(1, 1, 1, 0.62f));
            holder.gameObject.SetActive(false);
        }

        void PaintCredit()
        {
            if (credit == null) return;
            bool on = menuArt && MenuWallpapers.Active && MenuWallpapers.Current != null;
            string text = on ? MenuWallpapers.Credit(MenuWallpapers.CurrentFile) : null;
            if (string.IsNullOrEmpty(text)) on = false;
            var holder = (RectTransform)credit.transform.parent;
            holder.gameObject.SetActive(on);
            // the fade belongs to the Packs page's wallpaper whether or not it has a credit
            if (creditFade != null) creditFade.gameObject.SetActive(packsCredit && menuArt);
            if (!on) return;
            credit.text = text;
            creditBtn.GetComponent<Image>().raycastTarget = openPicker != null;
            if (packsCredit)
            {
                credit.fontSize = 21;
                PackArtKit.LineHeight(credit, 32f);
                credit.alignment = TextAnchor.LowerRight;
                credit.horizontalOverflow = HorizontalWrapMode.Wrap;
                credit.verticalOverflow = VerticalWrapMode.Overflow;
                // the hit area is the words themselves: as wide as the longest line (at most 600), as tall as its lines
                credit.horizontalOverflow = HorizontalWrapMode.Overflow;
                float w = Mathf.Min(600f, credit.preferredWidth + 2f);
                credit.horizontalOverflow = HorizontalWrapMode.Wrap;
                holder.anchoredPosition = new Vector2(-36, 36);
                holder.sizeDelta = new Vector2(w, 32f);
                float hgt = Mathf.Max(32f, credit.preferredHeight);
                holder.sizeDelta = new Vector2(w, hgt);
            }
            else
            {
                credit.fontSize = 15;
                credit.lineSpacing = 1f;
                credit.alignment = TextAnchor.MiddleRight;
                credit.horizontalOverflow = HorizontalWrapMode.Wrap;
                credit.verticalOverflow = VerticalWrapMode.Truncate;
                holder.anchoredPosition = new Vector2(-22, 12);
                holder.sizeDelta = new Vector2(900, 30);
            }
        }

        void OnEnable() { MenuWallpapers.Changed += OnWallpaper; }
        void OnDisable() { MenuWallpapers.Changed -= OnWallpaper; }

        void OnWallpaper()
        {
            if (this == null || !menuArt) return;
            Present();
        }

        /// <summary>Shows the main menu's wallpaper (or, when there is none, the game's picture called fallback).</summary>
        public void ShowMenu(string fallback, float dim = 0.42f)
        {
            tint.color = new Color(0.02f, 0.03f, 0.08f, dim);
            menuArt = true;
            fallbackName = fallback;
            Present();
        }

        void Present()
        {
            if (MenuWallpapers.Active)
            {
                // while the first picture loads, keep what is on screen (the plain floor at start-up)
                var tex = MenuWallpapers.Current;
                if (tex != null) Put("wall:" + MenuWallpapers.CurrentFile, tex);
            }
            else Put(fallbackName, Skin.Texture("Backgrounds/" + fallbackName));
            PaintCredit();
        }

        static RawImage Layer(string name, Transform parent)
        {
            var img = UIKit.Rect(name, parent).Fill().gameObject.AddComponent<RawImage>();
            img.raycastTarget = false;
            img.color = new Color(1, 1, 1, 0);
            return img;
        }

        /// <summary>Cross-fades to another picture.</summary>
        public void Show(string name, float dim = 0.42f)
        {
            tint.color = new Color(0.02f, 0.03f, 0.08f, dim);
            menuArt = false;
            PaintCredit();
            if (name == shown) return;
            Put(name, Skin.Texture("Backgrounds/" + name));
        }

        void Put(string key, Texture tex)
        {
            if (key == shown) return;
            shown = key;
            back.texture = front.texture;
            back.color = new Color(1, 1, 1, back.texture != null ? 1f : 0f);
            front.texture = tex;
            fade = 0f;
            Paint();
        }

        void Update()
        {
            clock += Time.unscaledDeltaTime;
            if (menuArt) MenuWallpapers.Tick();
            if (fade < 1f) fade = Mathf.Min(1f, fade + Time.unscaledDeltaTime / 0.6f);
            Paint();
        }

        void Paint()
        {
            if (front == null) return;
            front.color = new Color(1, 1, 1, front.texture != null ? Mathf.SmoothStep(0, 1, fade) : 0f);
            if (fade >= 1f && back.texture != null) { back.texture = null; back.color = new Color(1, 1, 1, 0); }
            Fit(front, 0f);
            Fit(back, 1.7f);
        }

        /// <summary>Fills the screen without stretching, a little zoomed in so the picture can drift.</summary>
        void Fit(RawImage img, float phase)
        {
            var tex = img.texture;
            if (tex == null) return;
            var size = rt.rect.size;
            if (size.x <= 0 || size.y <= 0) return;
            float frame = size.x / size.y, pic = (float)tex.width / tex.height;
            float w0 = 1f, h0 = 1f;
            if (pic > frame) w0 = frame / pic; else h0 = pic / frame;
            // show a slightly smaller window of the picture and let it wander inside the full one
            const float zoom = 1.06f;
            float w = w0 / zoom, h = h0 / zoom;
            float t = clock * 0.05f + phase;
            float x = (1f - w0) / 2f + (w0 - w) * (0.5f + 0.5f * Mathf.Sin(t));
            float y = (1f - h0) / 2f + (h0 - h) * (0.5f + 0.5f * Mathf.Cos(t * 0.8f));
            img.uvRect = new Rect(x, y, w, h);
        }
    }
}
