// Battle for the Planes - the small effects of a fight: numbers that float up from what was hit, a ring of
// light that bursts out of a card when it is chosen, sparks, a speech bubble ("You've been blocked!"), a
// shake. They are fire-and-forget: each makes its own objects and removes them when it is done.
using System;
using UnityEngine;
using UnityEngine.UI;
using Random = UnityEngine.Random;

namespace Planes
{
    public static class BattleFx
    {
        public static readonly Color Hurt = new Color32(255, 84, 70, 255);
        public static readonly Color Healed = new Color32(120, 236, 150, 255);
        public static readonly Color Gold = new Color32(255, 206, 92, 255);

        /// <summary>A number that pops up at <paramref name="at"/> (in <paramref name="parent"/>'s units), rises and fades.</summary>
        public static void FloatNumber(RectTransform parent, Vector2 at, string text, Color color, int size = 54, System.Func<Vector2?> follow = null,
                                       System.Func<float> presence = null)
        {
            if (parent == null) return;
            var t = UIKit.Title("Float", parent, text, size, color);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.rectTransform.Place(at.x, at.y, 200, 80);
            t.raycastTarget = false;
            var o = t.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(0, 0, 0, 0.9f);
            o.effectDistance = new Vector2(2.2f, -2.2f);
            var glow = t.gameObject.AddComponent<Shadow>();
            glow.effectColor = new Color(color.r, color.g, color.b, 0.45f);
            glow.effectDistance = new Vector2(0, -4);
            var up = t.gameObject.AddComponent<FloatUp>();
            // bound to what it belongs to: it moves with that card (9.11)
            if (follow != null) { up.Follow = follow; up.FollowOffset = at - (follow() ?? at); }
            up.Presence = presence;
        }

        /// <summary>A soft ring that bursts out of a rectangle (a card being chosen) and fades.</summary>
        public static void Ring(Transform parent, Sprite sprite, bool sliced, Color color, float startInset, float grow, float seconds = 0.5f)
        {
            if (parent == null) return;
            var img = UIKit.Panel("Burst", parent, color, sprite);
            if (sliced) img.type = Image.Type.Sliced;
            img.raycastTarget = false;
            img.rectTransform.Fill(startInset);
            img.transform.SetAsFirstSibling();       // behind the card's face
            if (parent.gameObject.layer == TableView.CardLayer) TableView.SetLayer(img.gameObject);
            var b = img.gameObject.AddComponent<RingBurst>();
            b.Start0 = startInset;
            b.Grow = grow;
            b.Seconds = seconds;
        }

        /// <summary>A round flash of light that swells and fades (a hit on a player).</summary>
        public static void Blast(RectTransform parent, Vector2 at, Color color, float size, float seconds = 0.45f)
        {
            if (parent == null) return;
            var img = UIKit.Panel("Blast", parent, color, Skin.Sprite("glow"));
            img.raycastTarget = false;
            img.rectTransform.Place(at.x, at.y, size, size);
            var b = img.gameObject.AddComponent<Swell>();
            b.Seconds = seconds;
        }

        /// <summary>Sparks that fly out from a point and fade.</summary>
        public static void Sparks(RectTransform parent, Vector2 at, Color color, int count = 12, float speed = 420f)
        {
            if (parent == null) return;
            var glow = Skin.Sprite("glow");
            for (int i = 0; i < count; i++)
            {
                var img = UIKit.Panel("Spark", parent, color, glow);
                img.raycastTarget = false;
                float s = Random.Range(12f, 26f);
                img.rectTransform.Place(at.x, at.y, s, s);
                var sp = img.gameObject.AddComponent<Spark>();
                float a = (i + Random.value * 0.6f) / count * Mathf.PI * 2f;
                sp.Velocity = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * speed * Random.Range(0.55f, 1.1f);
            }
        }

        /// <summary>A speech bubble with a few words that appears, stays a moment and fades.</summary>
        public static void Callout(RectTransform parent, Vector2 at, string text, float seconds = 2.8f)
        {
            if (parent == null) return;
            var root = UIKit.Rect("Callout", parent);
            float w = Mathf.Max(220, text.Length * 12f + 60);
            root.Place(at.x, at.y, w, 56);
            var shade = UIKit.Sliced("Shade", root, "shadow", new Color(0, 0, 0, 0.7f));
            shade.rectTransform.Fill(-22);
            var body = UIKit.Sliced("Body", root, "panel_soft", new Color32(12, 14, 28, 245));
            body.pixelsPerUnitMultiplier = 1.4f;
            body.rectTransform.Fill();
            var edge = UIKit.Sliced("Edge", root, "frame", Theme.Brass);
            edge.fillCenter = false;
            edge.rectTransform.Fill(-2);
            // the tail of the bubble: a small rotated square under its lower left
            var tail = UIKit.Panel("Tail", root, new Color32(12, 14, 28, 245));
            tail.rectTransform.anchorMin = tail.rectTransform.anchorMax = new Vector2(0.25f, 0f);
            tail.rectTransform.sizeDelta = new Vector2(18, 18);
            tail.rectTransform.anchoredPosition = new Vector2(0, -2);
            tail.rectTransform.localEulerAngles = new Vector3(0, 0, 45);
            tail.transform.SetSiblingIndex(1);
            var label = UIKit.Label("Text", root, text, 22, Theme.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            label.rectTransform.Fill(8);
            foreach (var g in root.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
            var life = root.gameObject.AddComponent<Bubble>();
            life.Seconds = seconds;
        }
    }

    /// <summary>Rises and fades, then removes itself (FloatNumber).</summary>
    public class FloatUp : MonoBehaviour
    {
        public float Seconds = 1.25f, Rise = 90f;
        /// <summary>Where the thing it belongs to is now (a card that moves on: the number goes with it), null once
        /// that is gone; the number then carries on from where it last was.</summary>
        public System.Func<Vector2?> Follow;
        public Vector2 FollowOffset;
        /// <summary>How strongly the thing it belongs to still shows: the number fades and goes with it, so none is
        /// left behind over the pile (9.12).</summary>
        public System.Func<float> Presence;
        RectTransform rt;
        Graphic g;
        Vector2 home;
        float t;

        void Start()
        {
            rt = (RectTransform)transform;
            g = GetComponent<Graphic>();
            home = rt.anchoredPosition;
        }

        void Update()
        {
            t += Time.deltaTime;
            if (Follow != null && rt != null)
            {
                var at = Follow();
                if (at != null) home = at.Value + FollowOffset;
                else Follow = null;
            }
            float k = Mathf.Clamp01(t / Seconds), there = Presence != null ? Mathf.Clamp01(Presence()) : 1f;
            // a quick pop to full size, then a slow drift upward while it fades
            float pop = t < 0.12f ? Mathf.Lerp(0.4f, 1.3f, t / 0.12f) : Mathf.Lerp(1.3f, 1f, Mathf.Clamp01((t - 0.12f) / 0.15f));
            rt.localScale = Vector3.one * pop;
            rt.anchoredPosition = home + new Vector2(0, Rise * (1f - (1f - k) * (1f - k)));
            if (g != null)
            {
                var c = g.color;
                c.a = (k < 0.6f ? 1f : 1f - (k - 0.6f) / 0.4f) * there;
                g.color = c;
            }
            if (k >= 1f || there <= 0f) Destroy(gameObject);
        }
    }

    /// <summary>Grows from a rectangle's edge outward while it fades (Ring).</summary>
    public class RingBurst : MonoBehaviour
    {
        public float Start0, Grow = 40f, Seconds = 0.5f;
        Image img;
        Color color;
        float t;

        void Start()
        {
            img = GetComponent<Image>();
            color = img.color;
        }

        void Update()
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / Seconds);
            float e = 1f - (1f - k) * (1f - k);
            ((RectTransform)transform).Fill(Start0 - Grow * e);
            img.color = new Color(color.r, color.g, color.b, color.a * (1f - k) * (1f - k));
            if (k >= 1f) Destroy(gameObject);
        }
    }

    /// <summary>A round flash that swells to twice its size and fades.</summary>
    public class Swell : MonoBehaviour
    {
        public float Seconds = 0.45f;
        Image img;
        Color color;
        float t;

        void Start()
        {
            img = GetComponent<Image>();
            color = img.color;
        }

        void Update()
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / Seconds);
            transform.localScale = Vector3.one * Mathf.Lerp(0.5f, 2f, 1f - (1f - k) * (1f - k));
            img.color = new Color(color.r, color.g, color.b, color.a * (1f - k));
            if (k >= 1f) Destroy(gameObject);
        }
    }

    /// <summary>One spark: flies, slows, shrinks and goes out.</summary>
    public class Spark : MonoBehaviour
    {
        public Vector2 Velocity;
        public float Seconds = 0.55f;
        Image img;
        Color color;
        float t;

        void Start()
        {
            img = GetComponent<Image>();
            color = img.color;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            t += dt;
            var rt = (RectTransform)transform;
            rt.anchoredPosition += Velocity * dt;
            Velocity *= Mathf.Exp(-dt * 4f);
            float k = Mathf.Clamp01(t / Seconds);
            rt.localScale = Vector3.one * (1f - k * 0.7f);
            img.color = new Color(color.r, color.g, color.b, color.a * (1f - k));
            if (k >= 1f) Destroy(gameObject);
        }
    }

    /// <summary>Fades a callout in, holds it, fades it out and removes it.</summary>
    public class Bubble : MonoBehaviour
    {
        public float Seconds = 2.8f;
        CanvasGroup group;
        float t;

        void Start()
        {
            group = gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;
        }

        void Update()
        {
            t += Time.deltaTime;
            group.alpha = Mathf.Min(Mathf.Clamp01(t / 0.18f), Mathf.Clamp01((Seconds - t) / 0.4f));
            float pop = t < 0.18f ? Mathf.Lerp(0.7f, 1.06f, t / 0.18f) : Mathf.Lerp(1.06f, 1f, Mathf.Clamp01((t - 0.18f) / 0.12f));
            transform.localScale = Vector3.one * pop;
            if (t >= Seconds) Destroy(gameObject);
        }
    }

    /// <summary>Shakes a panel for a moment (a player taking a hit), then puts it back.</summary>
    public class Shake : MonoBehaviour
    {
        public float Seconds = 0.38f, Strength = 11f;
        RectTransform rt;
        Vector2 home;
        float t;

        public static void On(RectTransform target, float strength = 11f)
        {
            if (target == null) return;
            var s = target.GetComponent<Shake>();
            if (s != null) { s.t = 0; s.Strength = Mathf.Max(s.Strength, strength); return; }
            s = target.gameObject.AddComponent<Shake>();
            s.Strength = strength;
        }

        void Start()
        {
            rt = (RectTransform)transform;
            home = rt.anchoredPosition;
        }

        void Update()
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / Seconds);
            float a = Strength * (1f - k);
            rt.anchoredPosition = home + new Vector2(Mathf.Sin(t * 71f) * a, Mathf.Cos(t * 53f) * a * 0.6f);
            if (k >= 1f)
            {
                rt.anchoredPosition = home;
                Destroy(this);
            }
        }
    }

    /// <summary>Runs an action after a delay, once (then removes itself).</summary>
    public class Later : MonoBehaviour
    {
        public Action Run;
        public float At;

        public static void Do(GameObject host, float seconds, Action run)
        {
            if (host == null || run == null) return;
            var l = host.AddComponent<Later>();
            l.At = Time.time + seconds;
            l.Run = run;
        }

        void Update()
        {
            if (Time.time < At) return;
            var r = Run;
            Run = null;
            Destroy(this);
            if (r != null) r();
        }
    }
}
