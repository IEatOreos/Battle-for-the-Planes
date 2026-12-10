// Battle for the Planes - the glowing arcs over the table: from a spell or ability on the stack to each
// thing it targets, from a blocker to the attacker it blocks, and from an attacker to the planeswalker
// it attacks. One Graphic draws them all, on the game's screen canvas so they pass over the cards and
// the panels. The ends follow the cards as they glide, and the arcs are alive (see below), so the mesh
// is rebuilt every frame while any arrow is shown.
//
// Each arc is drawn to look like a strand of light hanging in the air above the table:
//   - it bows away from the straight line between its ends, and casts a faint shadow along that line
//   - it is thicker at the top of the bow (nearer the eye) and thin where it leaves and lands
//   - two fine strands wind round its core, brighter as they pass in front, so it seems to turn
//   - ripples of width and brightness run along it from its source to its target
//   - sparks drift along it and twinkle, and two bright beads race down it
//   - rings spread out on the table where it lands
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
            /// <summary>How far the arc bows, as a share of its length.</summary>
            public float Rise;
        }

        readonly List<Arrow> arrows = new List<Arrow>();
        static Texture2D brushes;
        const int Steps = 36;
        /// <summary>How far before its end the band stops, where the arrow head takes over.</summary>
        const float HeadRoom = 30f;

        // the brushes share one texture: a strip that is soft across its width (left), a soft round dot (right)
        const float StripU = 0.125f;
        const float DotU0 = 0.5f, DotU1 = 1f;

        // one arc, sampled: where it runs, which way is "across" it, how far along, how near the eye
        static readonly Vector2[] at = new Vector2[Steps + 1], across = new Vector2[Steps + 1];
        static readonly float[] along = new float[Steps + 1], near = new float[Steps + 1];
        // one band along that arc: how far off the centre line, how wide, what color at each sample
        static readonly float[] shift = new float[Steps + 1], half = new float[Steps + 1];
        static readonly Color[] paint = new Color[Steps + 1];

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

        public override Texture mainTexture
        {
            get
            {
                if (brushes != null) return brushes;
                const int w = 64, h = 32;
                brushes = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                var px = new Color[w * h];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        float a = 0f;
                        if (x < 16)
                            a = Mathf.SmoothStep(0, 1, 1f - Mathf.Abs((y + 0.5f) / h * 2f - 1f));
                        else if (x >= 32)
                        {
                            float dx = (x + 0.5f - 48f) / 16f, dy = (y + 0.5f - 16f) / 16f;
                            float d = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                            a = d * d * (3f - 2f * d);
                        }
                        px[y * w + x] = new Color(1, 1, 1, a);      // white throughout, so soft edges never darken
                    }
                brushes.SetPixels(px);
                brushes.Apply();
                return brushes;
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
            float now = Time.unscaledTime;
            for (int index = 0; index < arrows.Count; index++)
            {
                var a = arrows[index];
                Vector2? from = a.From != null ? a.From() : null, to = a.To != null ? a.To() : null;
                if (from == null || to == null) continue;
                Vector2 p0 = from.Value, p2 = to.Value;
                float length = Vector2.Distance(p0, p2);
                if (length < 30f) continue;

                // the arc bows to the upper side of the straight line between its ends (sideways when
                // that line runs straight up the table), but never leaves the screen
                Vector2 line = (p2 - p0) / length;
                var bow = new Vector2(-line.y, line.x);
                if (bow.y < 0) bow = -bow;
                var p1 = (p0 + p2) / 2f + bow * (length * a.Rise + 40f);
                // (the curve peaks halfway between the chord and this control point)
                p1.y = Mathf.Min(p1.y, 2f * top - (p0.y + p2.y) / 2f);

                float s = Mathf.Clamp01(a.Strength);
                Color tint = a.Color, pale = Color.Lerp(a.Color, Color.white, 0.72f);
                float reach = Vector2.Distance(p0, p1) + Vector2.Distance(p1, p2);
                float tEnd = Mathf.Clamp01(1f - HeadRoom / Mathf.Max(1f, reach));
                for (int i = 0; i <= Steps; i++)
                {
                    float t = tEnd * i / Steps;
                    at[i] = Bezier(p0, p1, p2, t);
                    Vector2 dir = Tangent(p0, p1, p2, t);
                    across[i] = new Vector2(-dir.y, dir.x);
                    along[i] = t;
                    near[i] = 0.72f + 0.5f * Mathf.Sin(Mathf.PI * t);        // the top of the bow is nearest the eye
                }

                // ---- its shadow on the table, along the straight line beneath it: sharp where the arc
                // leaves and lands, wide and faint under the top of the bow
                for (int i = 0; i <= Steps; i++)
                {
                    float t = (float)i / Steps, height = Mathf.Sin(Mathf.PI * t);
                    at[i] = Vector2.Lerp(p0, p2, t) + new Vector2(5f, -7f) * height;
                    across[i] = new Vector2(-line.y, line.x);
                    shift[i] = 0;
                    half[i] = 6f + 9f * height;
                    paint[i] = new Color(0, 0, 0, 0.30f * s * (1f - 0.55f * height) * Mathf.Clamp01(Mathf.Min(t, 1f - t) * 12f));
                }
                Band(vh);
                for (int i = 0; i <= Steps; i++)
                {
                    at[i] = Bezier(p0, p1, p2, along[i]);
                    Vector2 dir = Tangent(p0, p1, p2, along[i]);
                    across[i] = new Vector2(-dir.y, dir.x);
                }

                // ---- a wide, faint haze of its light, then the glow itself, swelling and fading as
                // ripples run from the source to the target
                for (int i = 0; i <= Steps; i++)
                {
                    shift[i] = 0;
                    half[i] = 32f * near[i];
                    paint[i] = Alpha(tint, 0.20f * s * Lead(along[i]));
                }
                Band(vh);
                for (int i = 0; i <= Steps; i++)
                {
                    float t = along[i], ripple = Mathf.Sin(now * 6.5f - t * 17f);
                    shift[i] = 0;
                    half[i] = 17f * near[i] * (1f + 0.26f * ripple);
                    paint[i] = Alpha(tint, 0.66f * s * Lead(t) * (0.74f + 0.26f * Mathf.Sin(now * 6.5f - t * 17f + 0.9f)));
                }
                Band(vh);

                // ---- two fine strands winding round the core; a strand is wider and brighter while it
                // passes in front, which is what makes the arc look round and turning
                float winds = Mathf.Max(2f, length / 170f);
                for (int strand = 0; strand < 2; strand++)
                {
                    for (int i = 0; i <= Steps; i++)
                    {
                        float t = along[i], angle = t * winds * 2f * Mathf.PI - now * 4.2f + strand * Mathf.PI;
                        float front = Mathf.Cos(angle), taper = Mathf.Sqrt(Mathf.Max(0f, Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / Mathf.Max(0.01f, tEnd)))));
                        shift[i] = Mathf.Sin(angle) * 8.5f * near[i] * taper;
                        half[i] = 2.6f * near[i] * (1f + 0.45f * front);
                        paint[i] = Alpha(Color.Lerp(tint, Color.white, 0.45f + 0.3f * front), s * Lead(t) * (0.5f + 0.4f * front));
                    }
                    Band(vh);
                }

                // ---- the bright core
                for (int i = 0; i <= Steps; i++)
                {
                    float t = along[i];
                    shift[i] = 0;
                    half[i] = 4.2f * near[i];
                    paint[i] = Alpha(pale, 0.95f * s * Lead(t) * (0.84f + 0.16f * Mathf.Sin(now * 6.5f - t * 17f)));
                }
                Band(vh);

                // ---- two beads of light racing from the source to the target
                for (int bead = 0; bead < 2; bead++)
                {
                    float t = Mathf.Repeat(now * 0.55f + bead * 0.5f + index * 0.31f, 1f) * tEnd;
                    Vector2 p = Bezier(p0, p1, p2, t), dir = Tangent(p0, p1, p2, t);
                    float size = 0.72f + 0.5f * Mathf.Sin(Mathf.PI * t), show = s * Mathf.Clamp01(Mathf.Min(t, tEnd - t) * 14f);
                    Dot(vh, p, dir * 30f * size, new Vector2(-dir.y, dir.x) * 8f * size, Alpha(Color.white, 0.85f * show));
                    Star(vh, p, 17f * size, now * 1.3f + bead, Alpha(Color.white, 0.9f * show));
                }

                // ---- sparks: each drifts along the arc at its own pace, a little to one side, and twinkles
                int sparks = Mathf.Clamp((int)(length / 42f), 6, 22);
                for (int j = 0; j < sparks; j++)
                {
                    uint seed = (uint)(index * 7919 + j * 104729 + 17);
                    float h1 = Hash(seed), h2 = Hash(seed + 1u), h3 = Hash(seed + 2u), h4 = Hash(seed + 3u);
                    float twinkle = Mathf.Max(0f, Mathf.Sin(now * (4.5f + 6f * h2) + h1 * 40f));
                    twinkle *= twinkle * twinkle;
                    if (twinkle < 0.04f) continue;
                    float t = Mathf.Repeat(h1 + now * (0.07f + 0.09f * h2), 1f) * tEnd;
                    Vector2 dir = Tangent(p0, p1, p2, t);
                    float size = 0.72f + 0.5f * Mathf.Sin(Mathf.PI * t);
                    Vector2 p = Bezier(p0, p1, p2, t) + new Vector2(-dir.y, dir.x) * ((h3 - 0.5f) * 30f * size);
                    var c = Alpha(Color.Lerp(tint, Color.white, 0.6f + 0.4f * h4), s * twinkle * Mathf.Clamp01(Mathf.Min(t, tEnd - t) * 10f));
                    Star(vh, p, (5f + 11f * h4) * size * (0.5f + 0.5f * twinkle), h3 * 1.6f + now * 0.6f, c);
                }

                // ---- rings spreading on the table where the arc lands (wider than tall: they lie flat)
                for (int ring = 0; ring < 2; ring++)
                {
                    float age = Mathf.Repeat(now * 0.85f + ring * 0.5f + index * 0.17f, 1f);
                    Ring(vh, p2, Mathf.Lerp(12f, 50f, age), 3.2f + 2.4f * age, Alpha(pale, 0.7f * s * (1f - age) * (1f - age)));
                }

                // ---- the arrow head
                float beat = 0.9f + 0.1f * Mathf.Sin(now * 6.5f - 17f);
                Head(vh, p1, p2, 40f, 21f, Alpha(tint, 0.55f * s * beat));
                Head(vh, p1, p2, 30f, 13f, Alpha(pale, 0.95f * s));
            }
        }

        static Color Alpha(Color c, float a) { c.a = a; return c; }

        /// <summary>An arc starts faint where it leaves its source and is fully lit by the middle.</summary>
        static float Lead(float t) { return Mathf.Lerp(0.45f, 1f, Mathf.Clamp01(t * 2.2f)); }

        static Vector2 Bezier(Vector2 a, Vector2 b, Vector2 c, float t)
        {
            float u = 1f - t;
            return u * u * a + 2f * u * t * b + t * t * c;
        }

        static Vector2 Tangent(Vector2 a, Vector2 b, Vector2 c, float t)
        {
            return (2f * (1f - t) * (b - a) + 2f * t * (c - b)).normalized;
        }

        /// <summary>A number from 0 to 1 that is always the same for the same seed (which spark goes where).</summary>
        static float Hash(uint n)
        {
            unchecked
            {
                n = (n << 13) ^ n;
                n = n * (n * n * 15731u + 789221u) + 1376312589u;
                return (n & 0x7fffffffu) / 2147483648f;
            }
        }

        /// <summary>One soft-edged band along the sampled arc, from the shift / half / paint buffers.</summary>
        static void Band(VertexHelper vh)
        {
            int start = vh.currentVertCount;
            for (int i = 0; i <= Steps; i++)
            {
                Vector2 centre = at[i] + across[i] * shift[i], n = across[i] * half[i];
                vh.AddVert(centre + n, paint[i], new Vector2(StripU, 0f));
                vh.AddVert(centre - n, paint[i], new Vector2(StripU, 1f));
                if (i == 0) continue;
                int k = start + i * 2;
                vh.AddTriangle(k - 2, k - 1, k);
                vh.AddTriangle(k - 1, k + 1, k);
            }
        }

        /// <summary>A soft dot stretched to <paramref name="x"/> and <paramref name="y"/> either side of its centre.</summary>
        static void Dot(VertexHelper vh, Vector2 centre, Vector2 x, Vector2 y, Color color)
        {
            int k = vh.currentVertCount;
            vh.AddVert(centre - x - y, color, new Vector2(DotU0, 0f));
            vh.AddVert(centre - x + y, color, new Vector2(DotU0, 1f));
            vh.AddVert(centre + x + y, color, new Vector2(DotU1, 1f));
            vh.AddVert(centre + x - y, color, new Vector2(DotU1, 0f));
            vh.AddTriangle(k, k + 1, k + 2);
            vh.AddTriangle(k, k + 2, k + 3);
        }

        /// <summary>A four-pointed glint: two thin crossed streaks and a bright middle.</summary>
        static void Star(VertexHelper vh, Vector2 centre, float size, float turn, Color color)
        {
            var u = new Vector2(Mathf.Cos(turn), Mathf.Sin(turn));
            var v = new Vector2(-u.y, u.x);
            Dot(vh, centre, u * size, v * size * 0.2f, color);
            Dot(vh, centre, v * size, u * size * 0.2f, color);
            Dot(vh, centre, u * size * 0.42f, v * size * 0.42f, color);
        }

        /// <summary>A ring lying on the table: half as tall as it is wide.</summary>
        static void Ring(VertexHelper vh, Vector2 centre, float radius, float thick, Color color)
        {
            const int sides = 28;
            const float flat = 0.5f;
            int start = vh.currentVertCount;
            for (int i = 0; i <= sides; i++)
            {
                float angle = i * 2f * Mathf.PI / sides;
                var spoke = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle) * flat);
                Vector2 p = centre + spoke * radius, n = spoke.normalized * thick;
                vh.AddVert(p + n, color, new Vector2(StripU, 0f));
                vh.AddVert(p - n, color, new Vector2(StripU, 1f));
                if (i == 0) continue;
                int k = start + i * 2;
                vh.AddTriangle(k - 2, k - 1, k);
                vh.AddTriangle(k - 1, k + 1, k);
            }
        }

        /// <summary>The arrow head: a triangle at the end of the curve, soft toward its edges.</summary>
        static void Head(VertexHelper vh, Vector2 p1, Vector2 p2, float length, float halfWidth, Color color)
        {
            Vector2 dir = (p2 - p1).normalized;
            var n = new Vector2(-dir.y, dir.x);
            Vector2 tip = p2, back = p2 - dir * length;
            Vector2 a = back + n * halfWidth, b = back - n * halfWidth, centre = (tip + a + b) / 3f;
            int k = vh.currentVertCount;
            var edge = new Vector2(StripU, 0.12f);
            vh.AddVert(centre, color, new Vector2(StripU, 0.5f));
            vh.AddVert(tip, color, edge);
            vh.AddVert(a, color, edge);
            vh.AddVert(b, color, edge);
            vh.AddTriangle(k, k + 1, k + 2);
            vh.AddTriangle(k, k + 2, k + 3);
            vh.AddTriangle(k, k + 3, k + 1);
        }
    }
}
