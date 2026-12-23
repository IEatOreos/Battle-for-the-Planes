// Battle for the Planes - the glowing arcs over the table: from a spell or ability on the stack to each
// thing it targets, from a blocker to the attacker it blocks, and from an attacker to the planeswalker
// it attacks. One Graphic draws them all, on the game's screen canvas so they pass over the cards and
// the panels. The ends follow the cards as they glide, and the arcs are alive (see below), so the mesh
// is rebuilt every frame while any arrow is shown.
//
// Each arc is drawn as a stream of plasma hanging in the air above the table:
//   - it bows away from the straight line between its ends, and casts a faint shadow along that line
//   - it is thicker at the top of the bow (nearer the eye) and thin where it leaves and lands
//   - its core wavers, and three thin filaments drift round it like the tendrils in a plasma globe
//   - short jagged threads of static jump out of the core and back, a few at a time, many times a second
//   - its glow flickers a little, and ripples of width run along it from its source to its target
//   - faint rings spread out on the table where it lands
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
            /// <summary>Optional: the box (this layer's coordinates) of what the arc lands on or leaves from. The end
            /// is then moved from the box's middle to its edge, on the side that faces the other end, so the head
            /// touches the card instead of covering it.</summary>
            public Func<Rect?> ToBox, FromBox;
            /// <summary>Optional: a few words carried over the top of the arc ("Lightning Bolt → Llanowar Elves").</summary>
            public string Label;
            /// <summary>Optional: -1 bows the arc toward the left of the screen, +1 toward the right, whatever way it
            /// runs (a short block link hugging the outside of a pair of cards); 0 keeps the usual upward bow.</summary>
            public int BowSide;
            /// <summary>Optional: a crisp line with a dark edge instead of the glowing arc (a short block link, which must
            /// read on a light board as well as a dark one, 9.11).</summary>
            public bool Solid;
        }

        /// <summary>Where an arc runs now (null when an end is off screen), with its ends moved to the edges of
        /// their boxes: the same ends the mesh uses.</summary>
        static bool Ends(Arrow a, out Vector2 p0, out Vector2 p2)
        {
            p0 = p2 = Vector2.zero;
            Vector2? from = a.From != null ? a.From() : null, to = a.To != null ? a.To() : null;
            if (from == null || to == null) return false;
            p0 = from.Value;
            p2 = to.Value;
            Rect? tb = a.ToBox != null ? a.ToBox() : null, fb = a.FromBox != null ? a.FromBox() : null;
            if (tb != null) p2 = EdgeToward(tb.Value, p2, p0);
            if (fb != null) p0 = EdgeToward(fb.Value, p0, p2);
            return true;
        }

        /// <summary>The point where the line from <paramref name="inside"/> toward <paramref name="other"/> leaves the
        /// box, a little outside it (the point itself when it is not inside the box).</summary>
        static Vector2 EdgeToward(Rect box, Vector2 inside, Vector2 other)
        {
            if (!box.Contains(inside)) return inside;
            Vector2 d = other - inside;
            if (d.sqrMagnitude < 1f) return inside;
            float tx = d.x > 0 ? (box.xMax - inside.x) / d.x : d.x < 0 ? (box.xMin - inside.x) / d.x : float.MaxValue;
            float ty = d.y > 0 ? (box.yMax - inside.y) / d.y : d.y < 0 ? (box.yMin - inside.y) / d.y : float.MaxValue;
            float t = Mathf.Min(tx, ty);
            if (t <= 0f || t >= 1f) return inside;
            return inside + d * t + d.normalized * 4f;
        }

        // ---- the words over an arc (see Arrow.Label)
        readonly List<RectTransform> labels = new List<RectTransform>();

        void LateUpdate()
        {
            int used = 0;
            float top = rectTransform.rect.yMax - 24f;
            for (int i = 0; i < arrows.Count; i++)
            {
                var a = arrows[i];
                if (string.IsNullOrEmpty(a.Label)) continue;
                Vector2 p0, p2;
                bool on = Ends(a, out p0, out p2) && Vector2.Distance(p0, p2) >= 30f;
                if (used >= labels.Count)
                {
                    var box = UIKit.Rect("ArrowLabel", transform);
                    box.anchorMin = box.anchorMax = box.pivot = new Vector2(0.5f, 0.5f);
                    var back = UIKit.Sliced("Back", box, "pill", new Color32(14, 24, 46, 235));
                    back.raycastTarget = false;
                    back.rectTransform.Fill();
                    var t = UIKit.Label("Text", box, "", 17, Color.white, TextAnchor.MiddleCenter);
                    t.raycastTarget = false;
                    t.horizontalOverflow = HorizontalWrapMode.Overflow;
                    t.rectTransform.Fill();
                    labels.Add(box);
                }
                var label = labels[used++];
                label.gameObject.SetActive(on);
                if (!on) continue;
                var text = label.GetComponentInChildren<Text>();
                if (text.text != a.Label) text.text = a.Label;
                label.sizeDelta = new Vector2(text.preferredWidth + 30f, 34f);
                float length = Vector2.Distance(p0, p2);
                Vector2 line = (p2 - p0) / length, bow = new Vector2(-line.y, line.x);
                if (bow.y < 0) bow = -bow;
                if (a.BowSide != 0 && Mathf.Sign(bow.x) != a.BowSide) bow = -bow;
                var p1 = (p0 + p2) / 2f + bow * (length * a.Rise + 40f);
                p1.y = Mathf.Min(p1.y, 2f * top - (p0.y + p2.y) / 2f);
                // under the top of the bow, so the words never sit on the arc's own light
                label.anchoredPosition = Bezier(p0, p1, p2, 0.5f) - bow * 30f;
                label.SetAsLastSibling();
            }
            for (int i = used; i < labels.Count; i++)
                if (labels[i].gameObject.activeSelf) labels[i].gameObject.SetActive(false);
        }

        readonly List<Arrow> arrows = new List<Arrow>();
        static Texture2D brushes;
        const int Steps = 36;
        /// <summary>How far before its end the band stops, where the arrow head takes over.</summary>
        const float HeadRoom = 30f;

        // the brush: a strip that is soft across its width (the left part of the texture)
        const float StripU = 0.125f;

        // one arc, sampled: where it runs, which way is "across" it, how far along, how near the eye
        static readonly Vector2[] at = new Vector2[Steps + 1], across = new Vector2[Steps + 1];
        static readonly float[] along = new float[Steps + 1], near = new float[Steps + 1];
        // one band along that arc: how far off the centre line, how wide, what color at each sample
        static readonly float[] shift = new float[Steps + 1], half = new float[Steps + 1];
        static readonly Color[] paint = new Color[Steps + 1];
        // one thread of static: a short jagged line
        const int Kinks = 9;
        static readonly Vector2[] thread = new Vector2[Kinks];

        public static ArrowLayer Create(Transform parent)
        {
            var go = UIKit.Rect("Arrows", parent).Fill().gameObject;
            // a Graphic draws through a CanvasRenderer, and this Unity does not add one for a Graphic of our own: without
            // it the layer was never drawn at all (no spell, block or attack line showed, 9.1 to 9.8)
            if (go.GetComponent<CanvasRenderer>() == null) go.AddComponent<CanvasRenderer>();
            var layer = go.AddComponent<ArrowLayer>();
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
                const int w = 32, h = 32;
                brushes = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                var px = new Color[w * h];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        // white throughout, so soft edges never darken
                        float a = Mathf.SmoothStep(0, 1, 1f - Mathf.Abs((y + 0.5f) / h * 2f - 1f));
                        px[y * w + x] = new Color(1, 1, 1, a);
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
                Vector2 p0, p2;
                if (!Ends(a, out p0, out p2)) continue;
                float length = Vector2.Distance(p0, p2);
                if (length < 30f) continue;

                // the arc bows to the upper side of the straight line between its ends (sideways when
                // that line runs straight up the table), but never leaves the screen
                Vector2 line = (p2 - p0) / length;
                var bow = new Vector2(-line.y, line.x);
                if (bow.y < 0) bow = -bow;
                if (a.BowSide != 0 && Mathf.Sign(bow.x) != a.BowSide) bow = -bow;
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

                if (a.Solid)
                {
                    // a crisp band: a dark edge, then the color, then a head of the same two
                    // (the strip texture's middle is solid: sampling only it gives hard edges, not the glow's falloff)
                    flat = true;
                    for (int i = 0; i <= Steps; i++) { shift[i] = 0; half[i] = 7f; paint[i] = new Color(0.04f, 0.05f, 0.09f, 0.82f * s); }
                    Band(vh);
                    for (int i = 0; i <= Steps; i++) { shift[i] = 0; half[i] = 4.2f; paint[i] = Alpha(tint, s); }
                    Band(vh);
                    Head(vh, p1, p2, 32f, 17f, new Color(0.04f, 0.05f, 0.09f, 0.82f * s));
                    Head(vh, p1, p2, 26f, 11f, Alpha(tint, s));
                    flat = false;
                    continue;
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
                    // the glow is lumpy, and the lumps flow toward the target
                    half[i] = 17f * near[i] * (1f + 0.16f * ripple) * (1f + 0.30f * Noise(t * length / 45f - now * 3f, now * 2f + index * 2.9f));
                    float crackle = 0.84f + 0.16f * Noise(t * length / 60f - now * 2.5f, now * 7f + index);
                    paint[i] = Alpha(tint, 0.62f * s * Lead(t) * crackle * (0.8f + 0.2f * Mathf.Sin(now * 6.5f - t * 17f + 0.9f)));
                }
                Band(vh);

                // ---- three thin filaments that drift round the core, like the tendrils in a plasma globe;
                // on top of the slow drift each one shivers, a new shiver twenty times a second
                float grain = length / 55f;
                int shiver = Mathf.FloorToInt(now * 20f);
                for (int f = 0; f < 3; f++)
                {
                    for (int i = 0; i <= Steps; i++)
                    {
                        float t = along[i], taper = Taper(t, tEnd);
                        float drift = Noise(t * grain + f * 31.7f, now * 1.5f + index * 7.1f) * 0.65f
                                    + Noise(t * grain * 2.4f + f * 13.3f, now * 3.2f + index * 3.3f) * 0.35f;
                        float jolt = Hash((uint)(index * 7919 + f * 31337 + i * 613 + shiver * 1299709)) - 0.5f;
                        shift[i] = (drift * 20f + jolt * 5f) * near[i] * taper;
                        half[i] = 1.9f * near[i];
                        float flicker = 0.5f + 0.5f * Noise(t * grain * 3f + f * 5.1f, now * 6f);
                        paint[i] = Alpha(pale, s * Lead(t) * (0.30f + 0.42f * flicker));
                    }
                    Band(vh);
                }

                // ---- the core: it wavers a little and its light is never quite steady
                float unsteady = 0.86f + 0.14f * Noise(now * 11f, index * 5.7f);
                for (int i = 0; i <= Steps; i++)
                {
                    float t = along[i];
                    shift[i] = Noise(t * grain * 1.4f + 9.2f, now * 2.6f + index) * 4f * near[i] * Taper(t, tEnd);
                    half[i] = 3.8f * near[i];
                    paint[i] = Alpha(pale, 0.92f * s * Lead(t) * unsteady * (0.86f + 0.14f * Mathf.Sin(now * 6.5f - t * 17f)));
                }
                Band(vh);

                // ---- static: short jagged threads that leave the core and return to it. Each lives for
                // one tick (a fourteenth of a second), and only some ticks have one
                int threads = Mathf.Clamp((int)(length / 90f), 3, 9);
                for (int j = 0; j < threads; j++)
                {
                    int tick = Mathf.FloorToInt(now * 14f + j * 0.37f);
                    uint seed = (uint)(index * 7919 + j * 104729 + tick * 1299709 + 17);
                    if (Hash(seed) > 0.72f) continue;
                    float span = (0.10f + 0.16f * Hash(seed + 1u)) * tEnd, t0 = Hash(seed + 2u) * (tEnd - span);
                    float side = Hash(seed + 3u) < 0.5f ? -1f : 1f;
                    for (int m = 0; m < Kinks; m++)
                    {
                        float u = (float)m / (Kinks - 1), t = t0 + span * u;
                        Vector2 dir = Tangent(p0, p1, p2, t);
                        // pinned to the core at both ends, thrown furthest out in the middle, mostly to one side
                        float reachOut = Mathf.Sin(Mathf.PI * u) * (0.72f + 0.5f * Mathf.Sin(Mathf.PI * t));
                        float kink = (Hash(seed + 10u + (uint)m) - 0.5f) * 2f * 0.6f + side * 0.55f;
                        thread[m] = Bezier(p0, p1, p2, t) + new Vector2(-dir.y, dir.x) * (kink * 21f * reachOut);
                    }
                    Thread(vh, 1.6f, Alpha(Color.Lerp(tint, Color.white, 0.8f), (0.5f + 0.4f * Hash(seed + 4u)) * s));
                }

                // ---- faint rings spreading on the table where the arc lands (wider than tall: they lie flat)
                for (int ring = 0; ring < 2; ring++)
                {
                    float age = Mathf.Repeat(now * 0.85f + ring * 0.5f + index * 0.17f, 1f);
                    Ring(vh, p2, Mathf.Lerp(12f, 46f, age), 2.6f + 2f * age, Alpha(pale, 0.42f * s * (1f - age) * (1f - age)));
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

        /// <summary>Smooth noise from -1 to 1: the same place and time always give the same value, and
        /// nearby ones give nearby values (what makes the filaments drift instead of jumping).</summary>
        static float Noise(float x, float y)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            float fx = x - xi, fy = y - yi;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            float a = Corner(xi, yi), b = Corner(xi + 1, yi), c = Corner(xi, yi + 1), d = Corner(xi + 1, yi + 1);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy) * 2f - 1f;
        }

        static float Corner(int x, int y) { unchecked { return Hash((uint)(x * 374761393 + y * 668265263)); } }

        /// <summary>0 at both ends of the arc, 1 along most of it: what moves round the core stays on it at the ends.</summary>
        static float Taper(float t, float tEnd)
        {
            return Mathf.Sqrt(Mathf.Max(0f, Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / Mathf.Max(0.01f, tEnd)))));
        }

        /// <summary>The jagged line in the thread buffer as a thin soft band, fading out at both ends.</summary>
        static void Thread(VertexHelper vh, float halfWidth, Color color)
        {
            int start = vh.currentVertCount;
            for (int m = 0; m < Kinks; m++)
            {
                Vector2 dir = (thread[Mathf.Min(m + 1, Kinks - 1)] - thread[Mathf.Max(m - 1, 0)]).normalized;
                var n = new Vector2(-dir.y, dir.x) * halfWidth;
                var c = color;
                c.a *= Mathf.Sin(Mathf.PI * m / (Kinks - 1));
                vh.AddVert(thread[m] + n, c, new Vector2(StripU, 0f));
                vh.AddVert(thread[m] - n, c, new Vector2(StripU, 1f));
                if (m == 0) continue;
                int k = start + m * 2;
                vh.AddTriangle(k - 2, k - 1, k);
                vh.AddTriangle(k - 1, k + 1, k);
            }
        }

        /// <summary>One soft-edged band along the sampled arc, from the shift / half / paint buffers.</summary>
        /// <summary>While set, bands and heads sample only the solid middle of the strip (a crisp line).</summary>
        static bool flat;

        static void Band(VertexHelper vh)
        {
            int start = vh.currentVertCount;
            for (int i = 0; i <= Steps; i++)
            {
                Vector2 centre = at[i] + across[i] * shift[i], n = across[i] * half[i];
                vh.AddVert(centre + n, paint[i], new Vector2(StripU, flat ? 0.5f : 0f));
                vh.AddVert(centre - n, paint[i], new Vector2(StripU, flat ? 0.5f : 1f));
                if (i == 0) continue;
                int k = start + i * 2;
                vh.AddTriangle(k - 2, k - 1, k);
                vh.AddTriangle(k - 1, k + 1, k);
            }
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
            var edge = new Vector2(StripU, flat ? 0.5f : 0.12f);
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
