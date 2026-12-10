// Battle for the Planes - the glowing arcs over the table: from a spell or ability on the stack to each
// thing it targets, from a blocker to the attacker it blocks, and from an attacker to the planeswalker
// it attacks. One Graphic draws them all, on the game's screen canvas so they pass over the cards and
// the panels. The ends follow the cards as they glide, so the mesh is rebuilt every frame while any
// arrow is shown.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Planes
{
    public class ArrowLayer : MaskableGraphic
    {
        public struct Arrow
        {
            /// <summary>The two ends, in this layer's own coordinates; null while an end is not on screen.</summary>
            public Func<Vector2?> From, To;
            public Color Color;
            /// <summary>0..1: how visible (the top of the stack is drawn fully, older items fainter).</summary>
            public float Strength;
            /// <summary>How high the arc rises, as a share of its length.</summary>
            public float Rise;
        }

        readonly List<Arrow> arrows = new List<Arrow>();
        static Texture2D soft;
        const int Steps = 30;

        public static ArrowLayer Create(Transform parent)
        {
            var layer = UIKit.Rect("Arrows", parent).Fill().gameObject.AddComponent<ArrowLayer>();
            layer.raycastTarget = false;
            return layer;
        }

        public void Set(List<Arrow> list)
        {
            arrows.Clear();
            if (list != null) arrows.AddRange(list);
            SetVerticesDirty();
        }

        /// <summary>A strip that is bright in the middle and fades to nothing at both edges.</summary>
        public override Texture mainTexture
        {
            get
            {
                if (soft != null) return soft;
                soft = new Texture2D(2, 32, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < 32; y++)
                {
                    float v = 1f - Mathf.Abs((y + 0.5f) / 32f * 2f - 1f);
                    var c = new Color(1, 1, 1, Mathf.SmoothStep(0, 1, v));
                    soft.SetPixel(0, y, c);
                    soft.SetPixel(1, y, c);
                }
                soft.Apply();
                return soft;
            }
        }

        void Update()
        {
            if (arrows.Count > 0) SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            float top = rectTransform.rect.yMax - 24f;
            foreach (var a in arrows)
            {
                Vector2? from = a.From != null ? a.From() : null, to = a.To != null ? a.To() : null;
                if (from == null || to == null) continue;
                Vector2 p0 = from.Value, p2 = to.Value;
                float length = Vector2.Distance(p0, p2);
                if (length < 30f) continue;
                // the arc rises toward the top of the screen, but never leaves it
                var p1 = (p0 + p2) / 2f + Vector2.up * (length * a.Rise + 40f);
                // (the curve peaks halfway between the chord and this control point)
                p1.y = Mathf.Min(p1.y, 2f * top - (p0.y + p2.y) / 2f);
                float s = Mathf.Clamp01(a.Strength);
                var glow = new Color(a.Color.r, a.Color.g, a.Color.b, 0.55f * s);
                var core = Color.Lerp(a.Color, Color.white, 0.72f);
                core.a = 0.95f * s;
                Ribbon(vh, p0, p1, p2, 15f, glow, 34f);
                Ribbon(vh, p0, p1, p2, 4.2f, core, 30f);
                Head(vh, p1, p2, 40f, 21f, glow);
                Head(vh, p1, p2, 30f, 13f, core);
            }
        }

        static Vector2 Bezier(Vector2 a, Vector2 b, Vector2 c, float t)
        {
            float u = 1f - t;
            return u * u * a + 2f * u * t * b + t * t * c;
        }

        /// <summary>The curve as a soft-edged band that stops <paramref name="shortBy"/> units before the end
        /// (where the arrow head takes over). It starts faint and a slow pulse runs along it.</summary>
        void Ribbon(VertexHelper vh, Vector2 p0, Vector2 p1, Vector2 p2, float halfWidth, Color color, float shortBy)
        {
            float length = Vector2.Distance(p0, p1) + Vector2.Distance(p1, p2);
            float tEnd = Mathf.Clamp01(1f - shortBy / Mathf.Max(1f, length));
            int start = vh.currentVertCount;
            for (int i = 0; i <= Steps; i++)
            {
                float t = tEnd * i / Steps;
                Vector2 p = Bezier(p0, p1, p2, t);
                Vector2 dir = (2f * (1f - t) * (p1 - p0) + 2f * t * (p2 - p1)).normalized;
                var n = new Vector2(-dir.y, dir.x) * halfWidth;
                var c = color;
                float pulse = 0.82f + 0.18f * Mathf.Sin(Time.unscaledTime * 5f - t * 9f);
                c.a *= Mathf.Lerp(0.25f, 1f, Mathf.Clamp01(t * 2.2f)) * pulse;
                vh.AddVert(p + n, c, new Vector2(0.5f, 0f));
                vh.AddVert(p - n, c, new Vector2(0.5f, 1f));
                if (i == 0) continue;
                int k = start + i * 2;
                vh.AddTriangle(k - 2, k - 1, k);
                vh.AddTriangle(k - 1, k + 1, k);
            }
        }

        /// <summary>The arrow head: a triangle at the end of the curve, soft toward its edges.</summary>
        void Head(VertexHelper vh, Vector2 p1, Vector2 p2, float length, float halfWidth, Color color)
        {
            Vector2 dir = (p2 - p1).normalized;
            var n = new Vector2(-dir.y, dir.x);
            Vector2 tip = p2, back = p2 - dir * length;
            Vector2 a = back + n * halfWidth, b = back - n * halfWidth, centre = (tip + a + b) / 3f;
            int k = vh.currentVertCount;
            var edge = new Vector2(0.5f, 0.12f);
            vh.AddVert(centre, color, new Vector2(0.5f, 0.5f));
            vh.AddVert(tip, color, edge);
            vh.AddVert(a, color, edge);
            vh.AddVert(b, color, edge);
            vh.AddTriangle(k, k + 1, k + 2);
            vh.AddTriangle(k, k + 2, k + 3);
            vh.AddTriangle(k, k + 3, k + 1);
        }
    }
}
