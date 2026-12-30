// Battle for the Planes - the foil pack of the pack opening. It is drawn one of two ways: as a shallow 3D pouch
// (PackPouch3D.cs: a mesh with its own camera, drawn into the opening overlay through two transparent render
// textures), or, where that cannot run, as the same sheet drawn flat into the Canvas (FlatPackWrap, below).
// Both share:
//   PackFront   the picture printed on the front of a set's pack, and the outline it is cut to
//   PouchSheet  the front (or back) sheet as a grid. The front's two halves meet at a seam at U 0.5 whose
//               vertices are doubled, with matching UVs. The tear starts at the top of the seam: a fold line runs
//               from the tip of the tear up and outward, and everything above it rolls over a small cylinder
//               toward the viewer, so the two halves part in a V, peel outward and down, and show their silver
//               inside. The crimped seals at the top and bottom tenth carry shallow ridges.
//   PouchPose   where the pouch is and what it is doing this frame (the opening's timeline sets it).
//
// Art: Resources/Art/pack/<SET>.png when the set has its own wrapper (mapped whole, transparent edges kept),
// otherwise Resources/Art/pack/wrapper, otherwise a plain foil pack in the set's tint, drawn here (Foil): a set
// never wears another set's wrapper. (The prepared local fronts in client-unity/Builds/PackReference/Prepared are Star Trek's; they are
// Git-ignored, for development only, and off: see PreparedForEverySet.)
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace Planes
{
    /// <summary>The front of one set's pack: its thumbnail, its print and its outline. One per set, made once, so
    /// the variant chosen for the carousel is the one that tears.</summary>
    public sealed class PackFront
    {
        public const float SlotW = 300f, SlotH = 520f;   // the pack's slot at the 1920 x 1080 reference

        /// <summary>Use the prepared local fronts (when they are on this PC) for every set without its own art. Off:
        /// they are Star Trek fronts, and would name the wrong set (Step 4.7). Only for trying the foil out.</summary>
        public static readonly bool PreparedForEverySet = false;

        public readonly string Set;
        public readonly int Variant;       // 1 or 2 for the prepared fronts, 0 for anything else
        public readonly Texture Menu;      // the static thumbnail for the Store and the carousel (null: placeholder)
        public readonly Texture Print;     // the print on the pouch's front (null: plain foil in Tint)
        public readonly bool Shaped;       // the prepared and plain fronts: a crimped 266 x 518 silhouette inside the slot
        public bool Plain { get; private set; }     // no art yet: plain foil, drawn here (the strip writes the set's code on it)
        public readonly Color Tint;
        public readonly Texture Back;      // the back print ("pack/<SET>/back", then "pack/back"; null: dark foil)
        public readonly Texture Inside;    // the inside of the foil ("pack/inside"; null: plain silver)

        /// <summary>The closed silhouette's bounding size at the reference (the UVs span exactly this).</summary>
        public float Width { get { return Shaped ? 266f : SlotW; } }
        public float Height { get { return Shaped ? 518f : SlotH; } }

        // The prepared fronts' outline, measured from their menu pictures: the crimped seals are the full 266
        // wide, the body between them is 259.4, with a shallow notch of 254.4 where each seal meets the body.
        // Pairs of (V from the bottom, half width).
        static readonly float[] Outline =
        {
            0.000f, 124f, 0.004f, 132.6f, 0.054f, 132.7f, 0.064f, 131.2f, 0.072f, 129.8f, 0.079f, 128.6f, 0.087f, 127.6f,
            0.097f, 127.3f, 0.103f, 127.6f, 0.110f, 128.6f, 0.120f, 129.5f, 0.140f, 129.7f,
            0.855f, 129.7f, 0.865f, 128.9f, 0.874f, 127.7f, 0.884f, 127.1f, 0.894f, 128.0f, 0.901f, 129.0f,
            0.911f, 130.6f, 0.917f, 131.6f, 0.925f, 132.7f, 0.994f, 132.9f, 1.000f, 124f,
        };

        /// <summary>V values where the outline bends (the sheet puts a row of vertices on each).</summary>
        public IEnumerable<float> OutlineBreaks()
        {
            if (!Shaped) yield break;
            for (int i = 0; i < Outline.Length; i += 2) yield return Outline[i];
        }

        /// <summary>Half the outline's width at a height (V from the bottom, 0..1), in reference units.</summary>
        public float HalfWidth(float v)
        {
            if (!Shaped) return SlotW / 2f;
            v = Mathf.Clamp01(v);
            for (int i = 2; i < Outline.Length; i += 2)
            {
                if (v > Outline[i]) continue;
                float v0 = Outline[i - 2], v1 = Outline[i];
                float k = v1 > v0 ? (v - v0) / (v1 - v0) : 1f;
                return Mathf.Lerp(Outline[i - 1], Outline[i + 1], k);
            }
            return Outline[Outline.Length - 1];
        }

        PackFront(string set, int variant, Texture menu, Texture print, bool shaped, Color tint)
        {
            Set = set; Variant = variant; Menu = menu; Print = print; Shaped = shaped; Tint = tint;
            Back = ArtSlots.Texture("pack/" + set + "/back") ?? ArtSlots.Texture("pack/back");
            Inside = ArtSlots.Texture("pack/inside");
        }

        static readonly Dictionary<string, PackFront> made = new Dictionary<string, PackFront>();
        static readonly Dictionary<string, Texture2D> local = new Dictionary<string, Texture2D>();

        /// <summary>The front for a set (made the first time it is asked for, then the same one every time).</summary>
        public static PackFront For(string set)
        {
            set = set ?? "";
            PackFront f;
            if (made.TryGetValue(set, out f)) return f;
            var tint = ArtSlots.TintFor(set, 0.55f, 0.55f);
            var own = ArtSlots.Texture("pack/" + set);
            var ownPrint = ArtSlots.Texture("pack/" + set + "/print");   // the artist's print, on the prepared layout
            if (ownPrint != null) f = new PackFront(set, 0, own ?? ownPrint, ownPrint, true, tint);
            else if (own != null) f = new PackFront(set, 0, own, own, false, tint);
            else
            {
                int variant = 1 + (Stable(set) & 1);       // chosen once per set, so both prepared fronts get used
                var menu = PreparedForEverySet ? Prepared(variant, "Menu") : null;
                var print = PreparedForEverySet ? Prepared(variant, "UV") : null;
                if (menu != null && print != null) f = new PackFront(set, variant, menu, print, true, tint);
                else
                {
                    var wrapper = ArtSlots.Texture("pack/wrapper");
                    if (wrapper != null) f = new PackFront(set, 0, wrapper, wrapper, false, tint);
                    else f = new PackFront(set, 0, Foil(tint, true), Foil(tint, false), true, tint) { Plain = true };
                }
            }
            made[set] = f;
            return f;
        }

        // ---- plain foil: a pack without art. The light and the folds are worked out once and tinted per set

        const int FoilW = 450, FoilH = 780;
        static readonly float[][] foilShade = new float[2][], foilLight = new float[2][], foilAlpha = new float[2][];

        /// <summary>A plain foil front in a color. <paramref name="menu"/>: its picture in the 300 x 520 slot, crimped
        /// outline and all; otherwise the print, which spans exactly the outline (the pouch cuts it).</summary>
        static Texture2D Foil(Color tint, bool menu)
        {
            int k = menu ? 0 : 1;
            if (foilShade[k] == null) FoilMap(k, menu);
            float[] shade = foilShade[k], light = foilLight[k], alpha = foilAlpha[k];
            var px = new Color32[FoilW * FoilH];
            for (int i = 0; i < px.Length; i++)
            {
                float l = light[i], s = shade[i];
                float r = tint.r * s, g = tint.g * s, b = tint.b * s;
                px[i] = new Color(r + (1f - r) * l, g + (0.97f - g) * l, b + (0.92f - b) * l, alpha[i]);
            }
            var t = new Texture2D(FoilW, FoilH, TextureFormat.RGBA32, true)
            {
                name = menu ? "PlainFoilMenu" : "PlainFoil", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4,
            };
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }

        static void FoilMap(int k, bool menu)
        {
            var shade = foilShade[k] = new float[FoilW * FoilH];
            var light = foilLight[k] = new float[FoilW * FoilH];
            var alpha = foilAlpha[k] = new float[FoilW * FoilH];
            for (int y = 0; y < FoilH; y++)
            {
                float v = (y + 0.5f) / FoilH;                   // from the bottom, as the outline
                if (menu) v = (v * SlotH - 1f) / 518f;
                float half = 0f;
                float at = Mathf.Clamp01(v);
                for (int i = 2; i < Outline.Length; i += 2)
                    if (at <= Outline[i]) { half = Mathf.Lerp(Outline[i - 1], Outline[i + 1], (at - Outline[i - 2]) / (Outline[i] - Outline[i - 2])); break; }
                // the crimped seals at the top and bottom, and the crease where each meets the body
                float seal = 1f - Step(0.090f, 0.104f, v) + Step(0.890f, 0.904f, v);
                float crease = 0.20f * (Bell(v, 0.097f, 0.007f) + Bell(v, 0.893f, 0.007f));
                for (int x = 0; x < FoilW; x++)
                {
                    float p = menu ? (x + 0.5f) / FoilW * SlotW - SlotW / 2f : ((x + 0.5f) / FoilW - 0.5f) * 266f;
                    float u = Mathf.Clamp(p / half, -1f, 1f), side = Mathf.Abs(u);
                    // the body: rounded across, lighter at the top, with a few soft folds; the seals: upright ridges
                    float body = 0.92f - 0.42f * side * side * side + 0.12f * (v - 0.5f)
                               + 0.05f * Mathf.Sin(u * 7f + v * 9f) * Mathf.Sin(v * 13f - u * 4f) + 0.035f * Mathf.Sin(u * 17f - v * 23f);
                    float ridge = Mathf.Sin(p * 2f * Mathf.PI / 5.2f);                  // the same on the strip and on the pouch
                    float crimp = 0.80f - 0.16f * side * side * side * side + 0.13f * ridge;
                    float shine = 0.32f * Bell(u, -0.52f + 0.10f * (v - 0.5f), 0.13f) + 0.10f * Bell(u, 0.70f, 0.09f)
                                + 0.08f * Bell(u + 0.7f * (v - 0.5f), 0.15f, 0.24f) * (1f - seal);
                    int n = y * FoilW + x;
                    shade[n] = Mathf.Max(0f, Mathf.Lerp(body, crimp, seal) - crease);
                    light[n] = (shine * (1f - 0.55f * seal) + 0.10f * Mathf.Max(0f, ridge) * seal) * (menu ? 1f : 0.5f);   // the pouch adds its own light
                    alpha[n] = !menu ? 1f : v < 0f || v > 1f ? 0f : Mathf.Clamp01((half - Mathf.Abs(p)) * FoilW / SlotW + 0.5f);
                }
            }
        }

        static float Bell(float x, float at, float width) { x = (x - at) / width; return Mathf.Exp(-x * x); }
        static float Step(float a, float b, float x) { x = Mathf.Clamp01((x - a) / (b - a)); return x * x * (3f - 2f * x); }

        static int Stable(string s)
        {
            unchecked
            {
                int h = 23;
                foreach (char c in s) h = h * 31 + c;
                return h & 0x7fffffff;
            }
        }

        /// <summary>The folder of the prepared local fronts (next to Assets, Git-ignored). Absent in a build.</summary>
        public static string PreparedFolder
        {
            get
            {
                try { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Builds", "PackReference", "Prepared")); }
                catch (Exception) { return null; }
            }
        }

        /// <summary>StarTrek-front-&lt;n&gt;-&lt;kind&gt;.png from the prepared folder: clamped, trilinear, with
        /// mipmaps, uncompressed, at its own size. Null when the file is not on this PC.</summary>
        static Texture2D Prepared(int variant, string kind)
        {
            string folder = PreparedFolder;
            if (string.IsNullOrEmpty(folder)) return null;
            string path = Path.Combine(folder, "StarTrek-front-" + variant + "-" + kind + ".png");
            Texture2D t;
            if (local.TryGetValue(path, out t)) return t;
            t = null;
            try
            {
                if (File.Exists(path))
                {
                    t = new Texture2D(2, 2, TextureFormat.RGBA32, true);
                    if (t.LoadImage(File.ReadAllBytes(path)))
                    {
                        t.name = Path.GetFileNameWithoutExtension(path);
                        t.wrapMode = TextureWrapMode.Clamp;
                        t.filterMode = FilterMode.Trilinear;
                        t.anisoLevel = 4;
                        t.Apply(true, false);
                    }
                    else t = null;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("Pack front " + path + " could not be read: " + e.Message);
                t = null;
            }
            local[path] = t;
            return t;
        }
    }

    /// <summary>Where the pouch is and what it is doing, in the opening overlay's units (1920 x 1080, centred).</summary>
    public struct PouchPose
    {
        public Vector2 Center;     // middle of the 300 x 520 slot
        public float Scale;        // 1 = the slot's 520 high
        public float Yaw, Roll;    // degrees: turn toward edge-on (around Y), lean (around Z)
        public float Tear;         // 0 closed .. 1 the halves peeled right down
        public float GlintAt;      // the warm highlight's place along the upper crimp (U)
        public float Glint;        // and its strength, 0..1
        public float Backlight;    // warm light from behind, on the edges, 0..1
        public float Alpha;
        public bool ShowBack;      // draw the back sheet (it hides behind the stack once the front is open)
        public float Squash;       // narrower by this much (0.02 = 2%), as something inside pushes on it
        public float Stretch;      // taller by this much
        public float Swell;        // the body puffs out this much more than at rest (0.5 = half again)
        public float Seam;         // light along the top seam before it tears, 0..1
        public float SheenAt;      // a reflection sweeping across the foil: its place across the pack (U)
        public float Sheen;        // and its strength, 0..1
    }

    /// <summary>A way of drawing the pouch (3D or flat).</summary>
    public interface IPackWrap
    {
        void Show(PouchPose pose);
        void Dispose();
    }

    /// <summary>The pouch's front or back sheet as a grid of two halves, and its tear.</summary>
    public sealed class PouchSheet
    {
        public const float Bulge = 9f;            // how far the body puffs out, reference units
        public const float CrimpLow = 0.09f, CrimpHigh = 0.91f, RidgePitch = 0.015f;

        public readonly int Rows, Cols;           // grid lines along the height, and across one half (seam .. edge)
        public readonly float Width, Height;
        public readonly bool Back;
        public readonly float[] RowV;
        public readonly Vector3[] Rest, Pos, Nrm;
        public readonly Vector2[] Uv;
        public readonly int[] Tris;

        public int Index(int half, int row, int col) { return (half * Rows + row) * Cols + col; }

        /// <param name="fine">The 3D pouch: rows close enough for ridged seals. The flat one is coarser.</param>
        public PouchSheet(PackFront front, bool back, bool fine)
        {
            Back = back;
            Width = front.Width;
            Height = front.Height;
            Cols = fine ? 11 : 9;
            var vs = new List<float>();
            float crimpStep = fine ? RidgePitch / 4f : 0.03f, bodyStep = fine ? 0.02f : 0.03f;
            for (float v = 0; v < CrimpLow; v += crimpStep) vs.Add(v);
            for (float v = CrimpLow; v < CrimpHigh; v += bodyStep) vs.Add(v);
            for (float v = CrimpHigh; v < 1f; v += crimpStep) vs.Add(v);
            vs.Add(1f);
            vs.AddRange(front.OutlineBreaks());
            vs.Sort();
            var rows = new List<float>();
            foreach (var v in vs) if (rows.Count == 0 || v - rows[rows.Count - 1] > 0.0012f) rows.Add(v);
            rows[rows.Count - 1] = 1f;
            RowV = rows.ToArray();
            Rows = RowV.Length;

            int n = 2 * Rows * Cols;
            Rest = new Vector3[n]; Pos = new Vector3[n]; Nrm = new Vector3[n]; Uv = new Vector2[n];
            for (int h = 0; h < 2; h++)
            {
                float side = h == 0 ? -1f : 1f;
                for (int r = 0; r < Rows; r++)
                {
                    float v = RowV[r], hw = front.HalfWidth(v);
                    for (int c = 0; c < Cols; c++)
                    {
                        float k = c / (Cols - 1f);
                        float x = side * hw * k, y = (v - 0.5f) * Height;
                        float puff = Bulge * Mathf.Pow(Mathf.Max(0f, 1f - k * k), 0.7f) * Body(v);
                        float ridge = fine && !front.Plain ? Ridge(v) : 0f;      // plain foil has its upright ridges in its print
                        float z = back ? puff * 0.85f + ridge * 0.6f + 0.5f : -(puff + ridge) - 0.5f;
                        int i = Index(h, r, c);
                        Rest[i] = new Vector3(x, y, z);
                        Uv[i] = new Vector2(0.5f + x / Width, v);   // the print spans the bounding rectangle once
                    }
                }
            }
            var tris = new List<int>();
            for (int h = 0; h < 2; h++)
                for (int r = 0; r < Rows - 1; r++)
                    for (int c = 0; c < Cols - 1; c++)
                    {
                        int a = Index(h, r, c), b = Index(h, r, c + 1), d = Index(h, r + 1, c), e = Index(h, r + 1, c + 1);
                        if (h == 1) { tris.Add(a); tris.Add(d); tris.Add(e); tris.Add(a); tris.Add(e); tris.Add(b); }
                        else { tris.Add(a); tris.Add(e); tris.Add(d); tris.Add(a); tris.Add(b); tris.Add(e); }
                    }
            Tris = tris.ToArray();
            Deform(0f, 0f);
        }

        /// <summary>The body puffs out between the seals; the seals are flat.</summary>
        static float Body(float v)
        {
            return Mathf.SmoothStep(0f, 1f, (v - CrimpLow) / 0.11f) * Mathf.SmoothStep(0f, 1f, (CrimpHigh - v) / 0.11f);
        }

        /// <summary>The seals' ridges, lined up with the printed crimps.</summary>
        static float Ridge(float v)
        {
            if (v > CrimpLow && v < CrimpHigh) return 0f;
            float s = Mathf.Sin(v / RidgePitch * Mathf.PI);
            return 1.1f * s * s;
        }

        /// <summary>Moves the sheet to a point of its tear (0 closed .. 1 peeled right down; the back never tears)
        /// and works out its normals. Normals point out of the printed side (the front) or the outside (the back).</summary>
        public void Deform(float tear, float seed, float swell = 0f)
        {
            tear = Mathf.Clamp01(tear);
            if (Back || tear <= 0f)
            {
                Array.Copy(Rest, Pos, Rest.Length);
                if (swell != 0f)
                    for (int i = 0; i < Pos.Length; i++) Pos[i].z *= 1f + swell;   // the body bulges out on both sheets
            }
            else
            {
                float depth = Mathf.Lerp(-0.04f, 0.82f, tear) * Height;   // where the fold line crosses the seam, from the top
                float radius = Mathf.Lerp(12f, 62f, tear);
                float ay = Height / 2f - depth;
                float crinkle = 3.2f * Mathf.Clamp01(tear * 3f);
                for (int h = 0; h < 2; h++)
                {
                    float side = h == 0 ? -1f : 1f;
                    var n2 = new Vector2(-side * 0.766f, 0.643f);   // toward the free corner: up and in, to the seam
                    for (int r = 0; r < Rows; r++)
                        for (int c = 0; c < Cols; c++)
                        {
                            int i = Index(h, r, c);
                            var p = Rest[i];
                            float s = p.x * n2.x + (p.y - ay) * n2.y;
                            // a ragged edge: the seam lets go a little ahead of the fold
                            if (c == 0) s += 4f * tear;
                            if (s <= 0f) { Pos[i] = p; continue; }
                            float puff = -p.z;                       // the print's height above the sheet's middle
                            float fx = p.x - n2.x * s, fy = p.y - n2.y * s;   // the foot on the fold line
                            float x, y, z;
                            if (s < Mathf.PI * radius)
                            {
                                float th = s / radius, rr = radius - puff;
                                x = fx + n2.x * rr * Mathf.Sin(th);
                                y = fy + n2.y * rr * Mathf.Sin(th);
                                z = -radius + rr * Mathf.Cos(th);
                            }
                            else
                            {
                                float past = s - Mathf.PI * radius;
                                x = fx - n2.x * past;
                                y = fy - n2.y * past;
                                z = -2f * radius + puff;
                            }
                            float free = Mathf.Clamp01(s / 50f);
                            z += crinkle * free * Mathf.Sin(p.x * 0.11f + seed) * Mathf.Sin(p.y * 0.083f + seed * 1.7f);
                            Pos[i] = new Vector3(x, y, z);
                        }
                }
            }
            Normals();
        }

        void Normals()
        {
            for (int h = 0; h < 2; h++)
            {
                float side = h == 0 ? -1f : 1f;
                for (int r = 0; r < Rows; r++)
                    for (int c = 0; c < Cols; c++)
                    {
                        var dr = Pos[Index(h, Mathf.Min(r + 1, Rows - 1), c)] - Pos[Index(h, Mathf.Max(r - 1, 0), c)];
                        var dc = Pos[Index(h, r, Mathf.Min(c + 1, Cols - 1))] - Pos[Index(h, r, Mathf.Max(c - 1, 0))];
                        var n = Vector3.Cross(dr, dc) * (Back ? -side : side);
                        float m = n.magnitude;
                        Nrm[Index(h, r, c)] = m > 1e-6f ? n / m : new Vector3(0, 0, Back ? 1f : -1f);
                    }
            }
            // where the seam is still closed the two copies share one normal, so the light shows no line there
            for (int r = 0; r < Rows; r++)
            {
                int a = Index(0, r, 0), b = Index(1, r, 0);
                if ((Pos[a] - Pos[b]).sqrMagnitude > 0.01f) continue;
                var n = Nrm[a] + Nrm[b];
                float m = n.magnitude;
                if (m > 1e-6f) Nrm[a] = Nrm[b] = n / m;
            }
        }

        /// <summary>Turns a point of the sheet by the pose (yaw, then roll), in units of the 520-high slot.</summary>
        public static Vector3 Turn(Vector3 p, float yawDeg, float rollDeg)
        {
            float a = yawDeg * Mathf.PI / 180f, b = rollDeg * Mathf.PI / 180f;
            float ca = Mathf.Cos(a), sa = Mathf.Sin(a), cb = Mathf.Cos(b), sb = Mathf.Sin(b);
            float x = p.x * ca + p.z * sa, z = -p.x * sa + p.z * ca, y = p.y;
            return new Vector3(x * cb - y * sb, x * sb + y * cb, z);
        }
    }

    /// <summary>The flat fallback: the same sheet drawn into the Canvas as a UI mesh, with a light perspective so
    /// the tip toward edge-on still reads. Print-side triangles go to one graphic, the silver inside to another
    /// above it, each sorted back to front.</summary>
    public sealed class FlatPackWrap : IPackWrap
    {
        const float Eye = 3000f;
        readonly PouchSheet sheet;
        readonly FlatSheet print, inside;
        readonly Image glint, seam;
        readonly Text code;
        bool gone;

        public FlatPackWrap(RectTransform host, PackFront front)
        {
            sheet = new PouchSheet(front, false, false);
            print = FlatSheet.Make("FoilPrint", host, sheet, front.Print, front.Print != null ? Color.white : front.Tint, false);
            inside = FlatSheet.Make("FoilInside", host, sheet, null, new Color32(184, 190, 202, 255), true);
            glint = UIKit.Panel("Glint", host, new Color(1f, 0.8f, 0.45f, 0f), Skin.Sprite("glow"));
            glint.raycastTarget = false;
            glint.rectTransform.sizeDelta = new Vector2(90, 46);
            seam = UIKit.Panel("SeamLight", host, new Color(1f, 0.9f, 0.62f, 0f), ArtSlots.Sprite("pack/seam_light") ?? Skin.Sprite("glow"));
            seam.raycastTarget = false;
            seam.rectTransform.sizeDelta = new Vector2(sheet.Width * 0.95f, 18f);
            if (front.Print == null || front.Plain)
            {
                code = UIKit.Title("Code", host, PackProducts.SetOf(front.Set), 56, new Color(1, 1, 1, 0.9f));
                code.rectTransform.sizeDelta = new Vector2(300, 90);
                MenuKit.Shadowed(code, 1f);
            }
        }

        public void Show(PouchPose pose)
        {
            if (gone) return;
            print.Pose = inside.Pose = pose;
            sheet.Deform(pose.Tear, 1.3f, pose.Swell);
            print.Refresh();
            inside.Refresh();
            // the warm highlight rides along the upper crimp
            var at = Project(new Vector3((pose.GlintAt - 0.5f) * sheet.Width, sheet.Height * 0.455f, -1f), pose);
            glint.rectTransform.anchoredPosition = at;
            glint.rectTransform.localScale = Vector3.one * pose.Scale;
            glint.color = new Color(1f, 0.8f, 0.45f, Mathf.Clamp01(pose.Glint) * pose.Alpha);
            // the line where the top will split, lit from inside just before it does
            seam.rectTransform.anchoredPosition = Project(new Vector3(0f, sheet.Height * 0.405f, -2f), pose);
            seam.rectTransform.localScale = new Vector3(pose.Scale * Mathf.Cos(pose.Yaw * Mathf.PI / 180f), pose.Scale, 1f);
            seam.rectTransform.localEulerAngles = new Vector3(0f, 0f, pose.Roll);
            seam.color = new Color(1f, 0.9f, 0.62f, Mathf.Clamp01(pose.Seam) * pose.Alpha * (1f - Mathf.Clamp01(pose.Tear * 5f)));
            if (code != null)
            {
                code.rectTransform.anchoredPosition = pose.Center;
                code.rectTransform.localScale = new Vector3(pose.Scale * Mathf.Cos(pose.Yaw * Mathf.PI / 180f), pose.Scale, 1f);
                code.color = new Color(1, 1, 1, 0.9f * pose.Alpha * (1f - Mathf.Clamp01(pose.Tear * 4f)));
            }
        }

        /// <summary>A point of the sheet, posed and seen from the eye, in the host's units.</summary>
        public static Vector2 Project(Vector3 p, PouchPose pose)
        {
            p = new Vector3(p.x * (1f - pose.Squash), p.y * (1f + pose.Stretch), p.z);
            var q = PouchSheet.Turn(p, pose.Yaw, pose.Roll) * pose.Scale;
            float f = Eye / (Eye + q.z);
            return new Vector2(q.x * f, q.y * f) + pose.Center;
        }

        public void Dispose()
        {
            if (gone) return;
            gone = true;
            if (print != null) UnityEngine.Object.Destroy(print.gameObject);
            if (inside != null) UnityEngine.Object.Destroy(inside.gameObject);
            if (glint != null) UnityEngine.Object.Destroy(glint.gameObject);
            if (seam != null) UnityEngine.Object.Destroy(seam.gameObject);
            if (code != null) UnityEngine.Object.Destroy(code.gameObject);
        }
    }

    /// <summary>One side of the flat sheet (the print or the silver inside) as a UI mesh.</summary>
    public class FlatSheet : MaskableGraphic
    {
        public PouchSheet Sheet;
        public Texture Picture;
        public Color Base = Color.white;
        public bool Inside;
        public PouchPose Pose;
        static readonly Vector3 Light = new Vector3(0.3f, 0.5f, -1f);

        public static FlatSheet Make(string name, RectTransform host, PouchSheet sheet, Texture picture, Color color, bool inside)
        {
            var rt = UIKit.Rect(name, host).Fill();
            var g = rt.gameObject.AddComponent<FlatSheet>();
            g.Sheet = sheet;
            g.Picture = picture;
            g.Base = color;
            g.Inside = inside;
            g.raycastTarget = false;
            return g;
        }

        public override Texture mainTexture { get { return !Inside && Picture != null ? Picture : s_WhiteTexture; } }

        public void Refresh() { SetVerticesDirty(); }

        struct Tri { public int A, B, C; public float Depth; }
        readonly List<Tri> order = new List<Tri>();

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (Sheet == null || Pose.Alpha <= 0f || Pose.Scale <= 0f) return;
            int n = Sheet.Pos.Length;
            var screen = new Vector2[n];
            var depth = new float[n];
            var facing = new float[n];
            var shade = new float[n];
            var light = Light.normalized;
            for (int i = 0; i < n; i++)
            {
                var q = PouchSheet.Turn(Sheet.Pos[i], Pose.Yaw, Pose.Roll) * Pose.Scale;
                float f = 3000f / (3000f + q.z);
                screen[i] = new Vector2(q.x * f, q.y * f) + Pose.Center;
                depth[i] = q.z;
                var nn = PouchSheet.Turn(Sheet.Nrm[i], Pose.Yaw, Pose.Roll);
                facing[i] = nn.z;
                if (Inside) nn = nn * -1f;
                shade[i] = Mathf.Clamp01(Vector3.Dot(nn, light));
            }
            order.Clear();
            var t = Sheet.Tris;
            for (int k = 0; k < t.Length; k += 3)
            {
                float face = facing[t[k]] + facing[t[k + 1]] + facing[t[k + 2]];
                bool printSide = face < 0f;      // the print looks toward the eye
                if (printSide == Inside) continue;
                order.Add(new Tri { A = t[k], B = t[k + 1], C = t[k + 2], Depth = depth[t[k]] + depth[t[k + 1]] + depth[t[k + 2]] });
            }
            order.Sort((x, y) => y.Depth.CompareTo(x.Depth));   // far first
            var tint = Base * color;
            tint.a *= Pose.Alpha;
            foreach (var tri in order)
            {
                int start = vh.currentVertCount;
                Vert(vh, tri.A, screen, shade, tint);
                Vert(vh, tri.B, screen, shade, tint);
                Vert(vh, tri.C, screen, shade, tint);
                vh.AddTriangle(start, start + 1, start + 2);
            }
        }

        void Vert(VertexHelper vh, int i, Vector2[] screen, float[] shade, Color tint)
        {
            float k = Inside ? 0.5f + 0.55f * shade[i] : 0.8f + 0.2f * shade[i];
            var v = UIVertex.simpleVert;
            v.position = new Vector3(screen[i].x, screen[i].y, 0f);
            v.color = new Color(tint.r * k, tint.g * k, tint.b * k, tint.a);
            v.uv0 = new Vector4(Sheet.Uv[i].x, Sheet.Uv[i].y, 0f, 0f);
            vh.AddVert(v);
        }
    }
}
