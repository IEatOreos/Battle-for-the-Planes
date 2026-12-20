// Battle for the Planes - the pieces the pack opening is built from that are not the opening's timeline:
//   PackFx            additive light for glows, and the stand-in pictures drawn in code until the artist's fx/
//                     art exists (fog, vignette, ring, ember, the travelling flip highlight)
//   CardPerspective   the perspective of a card turning in 3D: the near edge grows, the far edge shrinks
//   PackIdle          a pack on the Packs page that floats, sways, tilts toward the cursor and catches the light
// Every picture is asked for by its art slot first (docs/art-slots.md, "Pack opening"), so the artist's files
// replace the stand-ins without code changes.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Planes
{
    public static class PackFx
    {
        static Material additive;
        static bool triedAdditive;
        static readonly Dictionary<string, Sprite> drawn = new Dictionary<string, Sprite>();
        static Texture2D fog, band;

        /// <summary>Makes a glow add light to what is under it (where the shader exists).</summary>
        public static T Light<T>(T g) where T : Graphic
        {
            if (!triedAdditive)
            {
                triedAdditive = true;
                var sh = Resources.Load<Shader>("Shaders/UIAdditive");
                if (sh != null && sh.isSupported) additive = new Material(sh) { name = "UIAdditive" };
            }
            if (additive != null && g != null) g.material = additive;
            return g;
        }

        /// <summary>An fx picture: the artist's file for the slot, else the stand-in drawn here.</summary>
        public static Sprite Sprite(string slot)
        {
            var own = ArtSlots.Sprite(slot);
            if (own != null) return own;
            Sprite s;
            if (drawn.TryGetValue(slot, out s)) return s;
            switch (slot)
            {
                case "fx/vignette": s = Radial(128, r => Mathf.SmoothStep(0f, 1f, (r - 0.45f) / 0.55f)); break;
                case "fx/ring": s = Radial(128, r => Mathf.Exp(-Mathf.Pow((r - 0.86f) / 0.05f, 2f))); break;
                case "fx/ember": s = Ember(); break;
                case "fx/flare": s = Radial(128, r => Mathf.Pow(Mathf.Clamp01(1f - r), 2.4f)); break;
                default: s = Skin.Sprite("glow"); break;       // fx/dust, fx/mote, fx/spark, track/orb
            }
            drawn[slot] = s;
            return s;
        }

        static Sprite Radial(int size, System.Func<float, float> alpha)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(alpha(Mathf.Sqrt(dx * dx + dy * dy)))));
                }
            t.Apply();
            return UnityEngine.Sprite.Create(t, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        }

        /// <summary>A small glowing ember, longer than it is wide.</summary>
        static Sprite Ember()
        {
            const int w = 24, h = 48;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float dx = ((x + 0.5f) / w - 0.5f) * 2f, dy = ((y + 0.5f) / h - 0.4f) * 2f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy * (dy > 0 ? 0.35f : 1.4f));
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(Mathf.Pow(Mathf.Clamp01(1f - r), 1.8f))));
                }
            t.Apply();
            return UnityEngine.Sprite.Create(t, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
        }

        /// <summary>Soft drifting fog that tiles ("fx/fog", or smooth noise drawn here), for a scrolling RawImage.</summary>
        public static Texture Fog()
        {
            var own = ArtSlots.Texture("fx/fog");
            if (own != null) { own.wrapMode = TextureWrapMode.Repeat; return own; }
            if (fog != null) return fog;
            const int w = 128, h = 64;
            var dice = new System.Random(11);
            var grid = new float[9, 5];
            for (int i = 0; i < 8; i++) for (int j = 0; j < 4; j++) grid[i, j] = (float)dice.NextDouble();
            for (int j = 0; j < 4; j++) grid[8, j] = grid[0, j];
            for (int i = 0; i <= 8; i++) grid[i, 4] = grid[i, 0];
            fog = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat };
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float gx = x / 16f, gy = y / 16f;
                    int ix = (int)gx, iy = (int)gy;
                    float fx = Mathf.SmoothStep(0f, 1f, gx - ix), fy = Mathf.SmoothStep(0f, 1f, gy - iy);
                    float v = Mathf.Lerp(Mathf.Lerp(grid[ix, iy], grid[ix + 1, iy], fx), Mathf.Lerp(grid[ix, iy + 1], grid[ix + 1, iy + 1], fx), fy);
                    fog.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01((v - 0.3f) * 1.4f)));
                }
            fog.Apply();
            return fog;
        }

        /// <summary>A diagonal band of light with clear edges, slid across a card with uvRect while it turns
        /// ("card/flip_sheen" when the artist's file exists).</summary>
        public static Texture Band(string slot = "card/flip_sheen")
        {
            var own = ArtSlots.Texture(slot);
            if (own != null) { own.wrapMode = TextureWrapMode.Clamp; return own; }
            if (band != null) return band;
            const int s = 96;
            band = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float d = ((x + 0.5f) / s - 0.5f) + 0.3f * ((y + 0.5f) / s - 0.5f);
                    float a = Mathf.Exp(-d * d / 0.006f) * 0.9f;
                    band.SetPixel(x, y, new Color(1f, 0.98f, 0.92f, Mathf.Clamp01(a)));
                }
            band.Apply();
            return band;
        }

        /// <summary>A light that eases from 0 to 1 and back over [a, b], peaking at peak.</summary>
        public static float Bump(float t, float a, float peak, float b)
        {
            if (t <= a || t >= b) return 0f;
            return t < peak ? Ease((t - a) / (peak - a)) : 1f - Ease((t - peak) / (b - peak));
        }

        public static float Ease(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        /// <summary>Fast out of the start, long slow arrival (for things thrown into place).</summary>
        /// <summary>The object's component of this kind, added if it has none (no ?? here: a missing component is
        /// a "fake null" in the editor, which ?? does not see).</summary>
        public static T Ensure<T>(GameObject g) where T : Component
        {
            var c = g.GetComponent<T>();
            if (c == null) c = g.AddComponent<T>();
            return c;
        }

        public static float Throw(float x)
        {
            x = Mathf.Clamp01(x);
            float a = Mathf.Pow(x, 1.25f);
            return 1f - (1f - a) * (1f - a) * (1f - a);
        }
    }

    /// <summary>A card turning in 3D, for one of its graphics: with the card's turn at Angle degrees (this side's
    /// own turn from facing the eye, -90..90), the edge coming toward the eye grows and the far edge shrinks.
    /// The narrowing itself is the card body's scale; this adds only the perspective.</summary>
    public sealed class CardPerspective : BaseMeshEffect
    {
        const float Eye = 1700f;
        public RectTransform Body;
        public float Angle;

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive() || Body == null || Mathf.Abs(Angle) < 0.05f) return;
            float s = Mathf.Sin(Angle * Mathf.Deg2Rad);
            var own = transform;
            var v = new UIVertex();
            for (int i = 0; i < vh.currentVertCount; i++)
            {
                vh.PopulateUIVertex(ref v, i);
                Vector3 p = Body.InverseTransformPoint(own.TransformPoint(v.position));
                float toward = -p.x * s;
                float k = Eye / Mathf.Max(200f, Eye - toward);
                p.x *= k;
                p.y *= k;
                v.position = own.InverseTransformPoint(Body.TransformPoint(p));
                vh.SetUIVertex(v, i);
            }
        }

        /// <summary>Gives every graphic under a card side the effect; returns them so the turn can update them.</summary>
        public static List<CardPerspective> Add(GameObject side, RectTransform body)
        {
            var list = new List<CardPerspective>();
            foreach (var g in side.GetComponentsInChildren<Graphic>(true))
            {
                var p = PackFx.Ensure<CardPerspective>(g.gameObject);
                p.Body = body;
                list.Add(p);
            }
            return list;
        }

        /// <summary>Sets the turn on all of a side's graphics and has them rebuilt.</summary>
        public static void Set(List<CardPerspective> list, float angle)
        {
            foreach (var p in list)
            {
                if (p == null || Mathf.Abs(p.Angle - angle) < 0.01f) continue;
                p.Angle = angle;
                var g = p.GetComponent<Graphic>();
                if (g != null) g.SetVerticesDirty();
            }
        }
    }

    /// <summary>A pack on the Packs page, alive before it is opened: it floats a few pixels on a slow cycle, sways
    /// a degree or two, and (the chosen one) tilts toward the cursor and grows a little under it, easing back
    /// when the cursor leaves. A highlight sweeps across its foil every few seconds.</summary>
    public sealed class PackIdle : MonoBehaviour
    {
        public bool Hoverable;
        /// <summary>No pack_hover of its own (the Packs page plays the recorded hover instead).</summary>
        public bool Silent;
        public float Phase;
        public RectTransform Sheen;          // inside the pack picture, which masks it to the pack's shape
        public float SheenWidth = 300f;
        float hover, hoverTarget, sheenNext = 1.2f;
        Vector2 tilt, home;
        bool placed;

        /// <summary>Where it is drawn now, relative to where it was laid out (the opening starts from here).</summary>
        public Vector2 Offset { get; private set; }
        public Vector3 Euler { get; private set; }
        public float Grow { get; private set; }

        public void Enter()
        {
            if (!Hoverable) return;
            hoverTarget = 1f;
            if (!Silent) PackSounds.Now("pack_hover");
        }

        public void Exit() { hoverTarget = 0f; }

        void Update()
        {
            var rt = (RectTransform)transform;
            if (!placed) { home = rt.anchoredPosition; placed = true; }
            float dt = Time.unscaledDeltaTime, t = Time.unscaledTime + Phase;
            hover = Mathf.MoveTowards(hover, hoverTarget, dt / (hoverTarget > hover ? 0.15f : 0.2f));
            float h = PackFx.Ease(hover);
            float amp = Hoverable ? 1f : 0.6f;
            float bob = 4.5f * amp * Mathf.Sin(t * Mathf.PI * 2f / 4f);
            var idle = new Vector2(2f * amp * Mathf.Sin(t * Mathf.PI * 2f / 4.6f), 2f * amp * Mathf.Sin(t * Mathf.PI * 2f / 5.3f + 1f));
            var follow = Vector2.zero;
            if (Hoverable && h > 0f)
            {
                Vector2 local;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, Input.mousePosition, null, out local))
                {
                    var half = rt.rect.size * 0.5f;
                    float nx = Mathf.Clamp(local.x / Mathf.Max(1f, half.x), -1f, 1f), ny = Mathf.Clamp(local.y / Mathf.Max(1f, half.y), -1f, 1f);
                    follow = new Vector2(-5f * ny, 5f * nx);
                }
            }
            tilt = Vector2.Lerp(tilt, idle + follow * h, 1f - Mathf.Exp(-dt * 12f));
            Offset = new Vector2(0f, bob + 6f * h);
            Euler = new Vector3(tilt.x, tilt.y, 0f);
            Grow = 1f + 0.04f * h;
            rt.anchoredPosition = home + Offset;
            rt.localEulerAngles = Euler;
            rt.localScale = Vector3.one * Grow;

            // the moving reflection: one quick pass every 4 to 7 seconds (sooner under the cursor)
            if (Sheen != null)
            {
                sheenNext -= dt * (1f + 1.5f * h);
                float pass = sheenNext < 0f ? -sheenNext / 0.9f : -1f;
                if (pass > 1f) { sheenNext = 4f + 3f * Mathf.Abs(Mathf.Sin(t * 12.9898f)); pass = -1f; }
                var img = Sheen.GetComponent<Graphic>();
                bool on = pass >= 0f;
                if (img != null) img.color = new Color(1f, 1f, 1f, on ? 0.55f * Mathf.Sin(pass * Mathf.PI) : 0f);
                Sheen.anchoredPosition = new Vector2(Mathf.Lerp(-0.8f, 0.8f, Mathf.Max(0f, pass)) * SheenWidth, 0f);
            }
        }
    }
}
