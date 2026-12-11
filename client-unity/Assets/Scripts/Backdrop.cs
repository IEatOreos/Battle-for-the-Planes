// Battle for the Planes - full-screen background art behind a menu. The pictures are renders of the
// game's own 3D battlefields (Resources/Backgrounds, made by tools/playmats/build_realm.py), shown so
// they always fill the window, drifting slowly, with a vignette and a tint to keep text readable.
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

        /// <summary>Creates a backdrop that fills <paramref name="parent"/> and shows the picture called name.</summary>
        public static Backdrop Create(Transform parent, string name, float dim = 0.42f)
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
            b.Show(name, dim);
            b.fade = 1f;
            b.Paint();
            return b;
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
            if (name == shown) return;
            shown = name;
            var tex = Skin.Texture("Backgrounds/" + name);
            back.texture = front.texture;
            back.color = new Color(1, 1, 1, back.texture != null ? 1f : 0f);
            front.texture = tex;
            fade = 0f;
            Paint();
        }

        void Update()
        {
            clock += Time.unscaledDeltaTime;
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
