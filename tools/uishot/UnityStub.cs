// A small stand-in for the parts of UnityEngine and UnityEngine.UI that the game's menu code uses, so
// that code can run outside Unity (see README.md). It keeps the tree of objects and their layout numbers
// exactly as Unity would, draws nothing itself, and can write the tree out as JSON for render.html.
// Only what the client needs is here; add to it when a screen uses something new.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace UnityEngine
{
    public struct Vector2Int
    {
        public int x, y;
        public Vector2Int(int x, int y) { this.x = x; this.y = y; }
    }

    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero => new Vector2(0, 0);
        public Vector2 normalized { get { float m = (float)Math.Sqrt(x * x + y * y); return m > 1e-5f ? new Vector2(x / m, y / m) : new Vector2(0, 0); } }
        public static Vector2 one => new Vector2(1, 1);
        public static Vector2 up => new Vector2(0, 1);
        public float sqrMagnitude => x * x + y * y;
        public float magnitude => (float)Math.Sqrt(x * x + y * y);
        public static Vector2 LerpUnclamped(Vector2 a, Vector2 b, float t) => a + (b - a) * t;
        public static Vector2 operator +(Vector2 a, Vector2 b) => new Vector2(a.x + b.x, a.y + b.y);
        public static Vector2 operator -(Vector2 a, Vector2 b) => new Vector2(a.x - b.x, a.y - b.y);
        public static Vector2 operator *(Vector2 a, float f) => new Vector2(a.x * f, a.y * f);
        public static Vector2 operator /(Vector2 a, float f) => new Vector2(a.x / f, a.y / f);
        public static Vector2 operator *(float f, Vector2 a) => new Vector2(a.x * f, a.y * f);
        public static Vector2 Scale(Vector2 a, Vector2 b) => new Vector2(a.x * b.x, a.y * b.y);
        public static float Distance(Vector2 a, Vector2 b) => (float)Math.Sqrt((a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y));
        public static Vector2 Lerp(Vector2 a, Vector2 b, float t) => a + (b - a) * Mathf.Clamp01(t);
        public static implicit operator Vector3(Vector2 v) => new Vector3(v.x, v.y, 0);
        public static implicit operator Vector2(Vector3 v) => new Vector2(v.x, v.y);
    }

    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public Vector3(float x, float y) { this.x = x; this.y = y; z = 0; }
        public static Vector3 Scale(Vector3 a, Vector3 b) => new Vector3(a.x * b.x, a.y * b.y, a.z * b.z);
        public static Vector3 zero => new Vector3(0, 0, 0);
        public static Vector3 one => new Vector3(1, 1, 1);
        public static Vector3 operator *(Vector3 a, float f) => new Vector3(a.x * f, a.y * f, a.z * f);
        public static Vector3 operator +(Vector3 a, Vector3 b) => new Vector3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static bool operator ==(Vector3 a, Vector3 b) => a.x == b.x && a.y == b.y && a.z == b.z;
        public static bool operator !=(Vector3 a, Vector3 b) => !(a == b);
        public override bool Equals(object o) => o is Vector3 v && v == this;
        public override int GetHashCode() => x.GetHashCode() ^ y.GetHashCode() ^ z.GetHashCode();
        public static Vector3 operator -(Vector3 a, Vector3 b) => new Vector3(a.x - b.x, a.y - b.y, a.z - b.z);
        public static Vector3 operator -(Vector3 a) => new Vector3(-a.x, -a.y, -a.z);
        public static Vector3 operator *(float f, Vector3 a) => a * f;
        public static Vector3 operator /(Vector3 a, float f) => new Vector3(a.x / f, a.y / f, a.z / f);
        public static Vector3 Cross(Vector3 a, Vector3 b) => new Vector3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
        public static float Dot(Vector3 a, Vector3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
        public float sqrMagnitude => x * x + y * y + z * z;
        public float magnitude => (float)Math.Sqrt(sqrMagnitude);
        public Vector3 normalized { get { float m = magnitude; return m > 1e-6f ? this / m : zero; } }
    }

    public struct Vector4
    {
        public float x, y, z, w;
        public Vector4(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; }
        public static Vector4 zero => new Vector4(0, 0, 0, 0);
    }

    public struct Rect
    {
        public float x, y, width, height;
        public Rect(float x, float y, float width, float height) { this.x = x; this.y = y; this.width = width; this.height = height; }
        public Vector2 size => new Vector2(width, height);
        public float xMin => x; public float yMin => y; public float xMax => x + width; public float yMax => y + height;
    }

    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a = 1f) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public static Color white => new Color(1, 1, 1, 1);
        public static Color black => new Color(0, 0, 0, 1);
        public static Color clear => new Color(0, 0, 0, 0);
        public static Color operator +(Color a, Color b) => new Color(a.r + b.r, a.g + b.g, a.b + b.b, a.a + b.a);
        public static Color operator *(Color a, float f) => new Color(a.r * f, a.g * f, a.b * f, a.a * f);
        public static Color operator *(Color a, Color b) => new Color(a.r * b.r, a.g * b.g, a.b * b.b, a.a * b.a);
        public static bool operator ==(Color a, Color b) => a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;
        public static bool operator !=(Color a, Color b) => !(a == b);
        public static void RGBToHSV(Color c, out float h, out float s, out float v)
        {
            float max = Math.Max(c.r, Math.Max(c.g, c.b)), min = Math.Min(c.r, Math.Min(c.g, c.b)), d = max - min;
            v = max; s = max <= 0 ? 0 : d / max; h = 0;
            if (d > 0)
            {
                if (max == c.r) h = ((c.g - c.b) / d) % 6;
                else if (max == c.g) h = (c.b - c.r) / d + 2;
                else h = (c.r - c.g) / d + 4;
                h /= 6; if (h < 0) h += 1;
            }
        }
        public static Color HSVToRGB(float h, float s, float v)
        {
            float c = v * s, x = c * (1 - Math.Abs((h * 6) % 2 - 1)), m = v - c; int i = (int)(h * 6) % 6;
            float r = i == 0 || i == 5 ? c : i == 1 || i == 4 ? x : 0, g = i == 1 || i == 2 ? c : i == 0 || i == 3 ? x : 0, b = i == 3 || i == 4 ? c : i == 2 || i == 5 ? x : 0;
            return new Color(r + m, g + m, b + m, 1);
        }
        public override bool Equals(object o) => o is Color c && c == this;
        public override int GetHashCode() => (r, g, b, a).GetHashCode();
        public static Color Lerp(Color a, Color b, float t)
        {
            t = Mathf.Clamp01(t);
            return new Color(a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t, a.a + (b.a - a.a) * t);
        }
    }

    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public static implicit operator Color(Color32 c) => new Color(c.r / 255f, c.g / 255f, c.b / 255f, c.a / 255f);
        public static implicit operator Color32(Color c) => new Color32(B(c.r), B(c.g), B(c.b), B(c.a));
        static byte B(float f) => (byte)Math.Round(Math.Max(0f, Math.Min(1f, f)) * 255);
    }

    public static class Mathf
    {
        public static float Clamp(float v, float a, float b) => v < a ? a : v > b ? b : v;
        public static int Clamp(int v, int a, int b) => v < a ? a : v > b ? b : v;
        public static bool Approximately(float a, float b) => Math.Abs(a - b) < 1e-5f;
        public static float Clamp01(float v) => Clamp(v, 0f, 1f);
        public static float Sin(float v) => (float)System.Math.Sin(v);
        public static float Cos(float v) => (float)System.Math.Cos(v);
        public static float Max(float a, float b) => a > b ? a : b;
        public static int Max(int a, int b) => a > b ? a : b;
        public static float Min(float a, float b) => a < b ? a : b;
        public static int Min(int a, int b) => a < b ? a : b;
        public static float Abs(float a) => Math.Abs(a);
        public static int RoundToInt(float f) => (int)Math.Round(f);
        public static float Round(float f) => (float)Math.Round(f);
        public static int CeilToInt(float f) => (int)Math.Ceiling(f);
        public static float Ceil(float f) => (float)Math.Ceiling(f);
        public static float Sign(float f) => f >= 0f ? 1f : -1f;
        public const float PI = (float)Math.PI;
        public const float Deg2Rad = PI / 180f;
        public static float Sqrt(float f) => (float)Math.Sqrt(f);
        public static float Pow(float f, float p) => (float)Math.Pow(f, p);
        public static float Atan2(float y, float x) => (float)Math.Atan2(y, x);
        public static float Floor(float f) => (float)Math.Floor(f);
        public static int FloorToInt(float f) => (int)Math.Floor(f);
        public static float MoveTowards(float a, float b, float d) => Math.Abs(b - a) <= d ? b : a + Math.Sign(b - a) * d;
        public static float Repeat(float t, float length) => t - (float)Math.Floor(t / length) * length;
        public static float Tan(float f) => (float)Math.Tan(f);
        public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
        public static float Exp(float f) => (float)Math.Exp(f);
        public static float SmoothStep(float a, float b, float t)
        {
            t = Clamp01(t);
            t = -2f * t * t * t + 3f * t * t;
            return b * t + a * (1f - t);
        }
    }

    public enum TextAnchor { UpperLeft, UpperCenter, UpperRight, MiddleLeft, MiddleCenter, MiddleRight, LowerLeft, LowerCenter, LowerRight }
    public enum FontStyle { Normal, Bold, Italic, BoldAndItalic }
    public enum HorizontalWrapMode { Wrap, Overflow }
    public enum VerticalWrapMode { Truncate, Overflow }
    public enum TextureWrapMode { Repeat, Clamp }
    public enum FilterMode { Point, Bilinear, Trilinear }
    public enum TextureFormat { RGBA32 }
    public enum SpriteMeshType { FullRect, Tight }
    public enum CameraClearFlags { SolidColor }
    public enum RenderMode { ScreenSpaceOverlay }
    public enum KeyCode { Escape, RightArrow, LeftArrow, PageDown, PageUp, LeftControl, RightControl, Z, Y, Return }

    public class RectOffset
    {
        public int left, right, top, bottom;
        public RectOffset(int l, int r, int t, int b) { left = l; right = r; top = t; bottom = b; }
    }

    public class Object
    {
        public string name = "";
        internal bool destroyed;
        public static void Destroy(Object o, float delay = 0f)
        {
            if (ReferenceEquals(o, null) || delay > 0f) return;        // delayed destruction (toasts) never comes in a still picture
            if (o is Component c) { if (c is Transform) DestroyGo(c.gameObject); else { c.destroyed = true; c.gameObject.components.Remove(c); } }
            else if (o is GameObject g) DestroyGo(g);
            else o.destroyed = true;
        }
        static void DestroyGo(GameObject g)
        {
            if (g.destroyed) return;
            foreach (var ch in g.transform.children.ToArray()) DestroyGo(ch.gameObject);
            g.transform.SetParent(null, false);
            g.destroyed = true;
            foreach (var c in g.components) c.destroyed = true;
        }
        public static T FindAnyObjectByType<T>() where T : Object => null;
        public static bool operator ==(Object a, Object b)
        {
            bool an = ReferenceEquals(a, null) || a.destroyed, bn = ReferenceEquals(b, null) || b.destroyed;
            if (an || bn) return an && bn;
            return ReferenceEquals(a, b);
        }
        public static bool operator !=(Object a, Object b) => !(a == b);
        public static implicit operator bool(Object o) => !ReferenceEquals(o, null) && !o.destroyed;
        public override bool Equals(object o) => ReferenceEquals(this, o);
        public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
    }

    public class GameObject : Object
    {
        internal readonly List<Component> components = new List<Component>();
        public Transform transform;
        public int layer;
        public bool activeSelf = true;
        public GameObject gameObject => this;

        public GameObject(string name, params Type[] types)
        {
            this.name = name;
            foreach (var t in types) Add(t);
            if (transform == null) Add(typeof(Transform));
        }
        public GameObject() : this("GameObject") { }

        Component Add(Type t)
        {
            var c = (Component)Activator.CreateInstance(t);
            c.gameObject = this;
            c.name = name;
            if (c is Transform tr)
            {
                if (transform != null) throw new InvalidOperationException("two transforms");
                transform = tr;
            }
            components.Add(c);
            if (c is MonoBehaviour mb) Stage.Awaken(mb);
            return c;
        }
        public T AddComponent<T>() where T : Component
        {
            if (transform == null) Add(typeof(RectTransform));
            return (T)Add(typeof(T));
        }
        public Component AddComponent(Type t) => Add(t);
        public T GetComponent<T>() where T : class => components.OfType<T>().FirstOrDefault();
        public List<T> GetComponents<T>() where T : class => components.OfType<T>().ToList();
        public T GetComponentInChildren<T>() where T : class
        {
            var own = GetComponent<T>();
            if (own != null) return own;
            foreach (var ch in transform.children)
            {
                if (!ch.gameObject.activeSelf) continue;
                var f = ch.gameObject.GetComponentInChildren<T>();
                if (f != null) return f;
            }
            return null;
        }
        public T GetComponentInParent<T>() where T : class
        {
            for (var t = transform; t != null; t = t.parent)
            {
                var f = t.gameObject.GetComponent<T>();
                if (f != null) return f;
            }
            return null;
        }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class => GetComponentsInChildren<T>();
        public T[] GetComponentsInChildren<T>() where T : class
        {
            var list = new List<T>(GetComponents<T>());
            foreach (var ch in transform.children) list.AddRange(ch.gameObject.GetComponentsInChildren<T>());
            return list.ToArray();
        }
        public void SetActive(bool on) { activeSelf = on; }
        public bool activeInHierarchy
        {
            get
            {
                for (var t = transform; t != null; t = t.parent) if (!t.gameObject.activeSelf) return false;
                return true;
            }
        }
    }

    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform => gameObject.transform;
        public T GetComponent<T>() where T : class => gameObject.GetComponent<T>();
        public T GetComponentInChildren<T>() where T : class => gameObject.GetComponentInChildren<T>();
        public T GetComponentInParent<T>() where T : class => gameObject.GetComponentInParent<T>();
        public T[] GetComponentsInChildren<T>() where T : class => gameObject.GetComponentsInChildren<T>();
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class => gameObject.GetComponentsInChildren<T>();
    }

    public class Behaviour : Component { public bool enabled = true; }

    public class MonoBehaviour : Behaviour
    {
        public Coroutine StartCoroutine(IEnumerator e) => null;
    }
    public class Coroutine { }

    public class Transform : Component, IEnumerable
    {
        internal readonly List<Transform> children = new List<Transform>();
        Transform parentT;
        public Vector3 localScale = Vector3.one;
        public Vector3 localEulerAngles = Vector3.zero;

        public Transform parent => parentT;
        public void SetParent(Transform p, bool worldPositionStays = true)
        {
            if (parentT != null) parentT.children.Remove(this);
            parentT = p;
            if (p != null) p.children.Add(this);
        }
        public int childCount => children.Count;
        public Transform GetChild(int i) => children[i];
        public Transform Find(string n) => children.FirstOrDefault(c => c.name == n);
        public bool IsChildOf(Transform p) { for (var t = this; t != null; t = t.parentT) if (t == p) return true; return false; }
        public void SetAsLastSibling() { if (parentT != null) { parentT.children.Remove(this); parentT.children.Add(this); } }
        public void SetAsFirstSibling() { if (parentT != null) { parentT.children.Remove(this); parentT.children.Insert(0, this); } }
        public void SetSiblingIndex(int i) { if (parentT != null) { parentT.children.Remove(this); parentT.children.Insert(System.Math.Max(0, System.Math.Min(i, parentT.children.Count)), this); } }
        public int GetSiblingIndex() { return parentT != null ? parentT.children.IndexOf(this) : 0; }
        public void Rotate(float x, float y, float z) { localEulerAngles = new Vector3(localEulerAngles.x + x, localEulerAngles.y + y, localEulerAngles.z + z); }
        public IEnumerator GetEnumerator() => children.GetEnumerator();

        // world space = the 1920 x 1080 canvas, origin bottom left (rotation is ignored here: nothing reads positions under a turned object)
        internal virtual Vector2 PivotInParent() => Vector2.zero;       // this pivot, measured from the parent's pivot
        internal Vector2 WorldScale()
        {
            var s = new Vector2(localScale.x, localScale.y);
            return parentT == null ? s : Vector2.Scale(parentT.WorldScale(), s);
        }
        public Vector3 position
        {
            get
            {
                if (parentT == null) return PivotInParent();
                Vector2 pp = parentT.position;
                return pp + Vector2.Scale(parentT.WorldScale(), PivotInParent());
            }
        }
        public Vector3 localPosition { get => PivotInParent(); set { } }
        public Vector3 TransformPoint(Vector3 local)
        {
            var s = WorldScale();
            Vector2 p = position;
            return new Vector3(p.x + local.x * s.x, p.y + local.y * s.y, 0);
        }
        public Vector3 InverseTransformPoint(Vector3 world)
        {
            Vector2 d = (Vector2)world - (Vector2)position;
            var s = WorldScale();
            return new Vector3(d.x / s.x, d.y / s.y, 0);
        }
    }

    public class RectTransform : Transform
    {
        public Vector2 anchorMin = new Vector2(0.5f, 0.5f), anchorMax = new Vector2(0.5f, 0.5f), pivot = new Vector2(0.5f, 0.5f);
        public Vector2 anchoredPosition = Vector2.zero, sizeDelta = new Vector2(100, 100);

        public Vector2 offsetMin
        {
            get => anchoredPosition - Vector2.Scale(sizeDelta, pivot);
            set
            {
                Vector2 offset = value - (anchoredPosition - Vector2.Scale(sizeDelta, pivot));
                sizeDelta -= offset;
                anchoredPosition += Vector2.Scale(offset, Vector2.one - pivot);
            }
        }
        public Vector2 offsetMax
        {
            get => anchoredPosition + Vector2.Scale(sizeDelta, Vector2.one - pivot);
            set
            {
                Vector2 offset = value - (anchoredPosition + Vector2.Scale(sizeDelta, Vector2.one - pivot));
                sizeDelta += offset;
                anchoredPosition += Vector2.Scale(offset, pivot);
            }
        }

        internal Vector2 ParentSize()
        {
            var p = parent as RectTransform;
            return p == null ? Stage.Size : p.Size();
        }
        internal Vector2 Size()
        {
            var ps = ParentSize();
            return new Vector2(Math.Max(0, (anchorMax.x - anchorMin.x) * ps.x + sizeDelta.x), Math.Max(0, (anchorMax.y - anchorMin.y) * ps.y + sizeDelta.y));
        }
        /// <summary>Bottom-left corner, measured from the parent's bottom-left corner.</summary>
        internal Vector2 Corner()
        {
            var ps = ParentSize();
            return new Vector2(anchorMin.x * ps.x + offsetMin.x, anchorMin.y * ps.y + offsetMin.y);
        }
        internal override Vector2 PivotInParent()
        {
            var ps = ParentSize();
            var size = Size();
            var corner = Corner();
            var pp = parent as RectTransform;
            Vector2 parentPivot = pp == null ? Vector2.zero : Vector2.Scale(pp.pivot, ps);
            return new Vector2(corner.x + pivot.x * size.x, corner.y + pivot.y * size.y) - parentPivot;
        }
        public Rect rect
        {
            get { var s = Size(); return new Rect(-pivot.x * s.x, -pivot.y * s.y, s.x, s.y); }
        }
    }

    public class Texture : Object
    {
        public int width, height;
        public TextureWrapMode wrapMode = TextureWrapMode.Clamp;
        public FilterMode filterMode;
        public int anisoLevel;
        internal string file;            // a picture on disk (served to render.html), or null for one made in code
        internal string dataUrl;
    }

    public class Texture2D : Texture
    {
        byte[] pixels;
        public Texture2D(int w, int h, TextureFormat f = TextureFormat.RGBA32, bool mip = false) { width = w; height = h; pixels = new byte[w * h * 4]; }
        public void SetPixel(int x, int y, Color c)
        {
            int i = ((height - 1 - y) * width + x) * 4;            // Unity counts rows from the bottom
            pixels[i] = B(c.r); pixels[i + 1] = B(c.g); pixels[i + 2] = B(c.b); pixels[i + 3] = B(c.a);
        }
        static byte B(float f) => (byte)Math.Round(Mathf.Clamp01(f) * 255);
        public void Apply(bool mips, bool readOnly) { }
        /// <summary>Pictures loaded here are never read back pixel by pixel (MenuKit's mana sheet falls back to its pips).</summary>
        public bool isReadable => false;
        public Color[] GetPixels(int x, int y, int w, int h) => new Color[w * h];
        public void SetPixels(Color[] colors)
        {
            for (int i = 0; i < colors.Length && i < width * height; i++) SetPixel(i % width, i / width, colors[i]);
        }
        public void Apply() { dataUrl = "data:image/png;base64," + Convert.ToBase64String(Png.Encode(width, height, pixels)); }
        /// <summary>A PNG read from disk (Forge's avatars): kept as it is and drawn from a data URL.</summary>
        /// <summary>Where pictures read with LoadImage are written for render.html (the shots folder).</summary>
        public static string LoadedDir;
        public bool LoadImage(byte[] data, bool markNonReadable) => LoadImage(data);
        public bool LoadImage(byte[] data)
        {
            if (data == null || data.Length < 24 || data[1] != 'P' || data[2] != 'N' || data[3] != 'G') return false;
            width = (data[16] << 24) | (data[17] << 16) | (data[18] << 8) | data[19];
            height = (data[20] << 24) | (data[21] << 16) | (data[22] << 8) | data[23];
            pixels = null;
            if (LoadedDir != null)
            {
                // a big picture: written once beside the shots, so each screen refers to it instead of carrying it
                string fileName = "loaded-" + (uint)BitConverter.ToInt32(System.Security.Cryptography.MD5.Create().ComputeHash(data), 0) + ".png";
                string full = Path.Combine(LoadedDir, fileName);
                if (!File.Exists(full)) File.WriteAllBytes(full, data);
                file = "/shots/" + fileName;
            }
            else dataUrl = "data:image/png;base64," + Convert.ToBase64String(data);
            return true;
        }
        internal static Texture2D FromFile(string path, string url)
        {
            int w = 0, h = 0;
            using (var f = File.OpenRead(path))
            {
                var head = new byte[32];
                f.Read(head, 0, 32);
                if (head[1] == 'P' && head[2] == 'N' && head[3] == 'G')
                {
                    w = (head[16] << 24) | (head[17] << 16) | (head[18] << 8) | head[19];
                    h = (head[20] << 24) | (head[21] << 16) | (head[22] << 8) | head[23];
                }
                else Jpeg.Size(path, out w, out h);
            }
            return new Texture2D(1, 1) { width = w, height = h, file = url, pixels = null };
        }
    }

    static class Jpeg
    {
        public static void Size(string path, out int w, out int h)
        {
            w = h = 0;
            var d = File.ReadAllBytes(path);
            int i = 2;
            while (i + 9 < d.Length)
            {
                if (d[i] != 0xFF) { i++; continue; }
                int marker = d[i + 1], len = (d[i + 2] << 8) | d[i + 3];
                if (marker >= 0xC0 && marker <= 0xC3) { h = (d[i + 5] << 8) | d[i + 6]; w = (d[i + 7] << 8) | d[i + 8]; return; }
                i += 2 + len;
            }
        }
    }

    static class Png
    {
        static readonly uint[] table = MakeTable();
        static uint[] MakeTable()
        {
            var t = new uint[256];
            for (uint n = 0; n < 256; n++) { uint c = n; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1; t[n] = c; }
            return t;
        }
        static uint Crc(byte[] d, int off, int len) { uint c = 0xFFFFFFFF; for (int i = 0; i < len; i++) c = table[(c ^ d[off + i]) & 0xFF] ^ (c >> 8); return c ^ 0xFFFFFFFF; }
        static void Chunk(Stream s, string type, byte[] data)
        {
            var buf = new byte[4 + data.Length];
            Encoding.ASCII.GetBytes(type, 0, 4, buf, 0);
            Buffer.BlockCopy(data, 0, buf, 4, data.Length);
            s.Write(BE((uint)data.Length), 0, 4); s.Write(buf, 0, buf.Length); s.Write(BE(Crc(buf, 0, buf.Length)), 0, 4);
        }
        static byte[] BE(uint v) => new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v };
        public static byte[] Encode(int w, int h, byte[] rgba)
        {
            var raw = new MemoryStream();
            for (int y = 0; y < h; y++) { raw.WriteByte(0); raw.Write(rgba, y * w * 4, w * 4); }
            var rawBytes = raw.ToArray();
            var z = new MemoryStream();
            z.WriteByte(0x78); z.WriteByte(0x9C);
            using (var def = new DeflateStream(z, CompressionLevel.Optimal, true)) def.Write(rawBytes, 0, rawBytes.Length);
            uint a = 1, b = 0;
            foreach (byte by in rawBytes) { a = (a + by) % 65521; b = (b + a) % 65521; }
            z.Write(BE((b << 16) | a), 0, 4);
            var o = new MemoryStream();
            o.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, 0, 8);
            var ihdr = new MemoryStream();
            ihdr.Write(BE((uint)w), 0, 4); ihdr.Write(BE((uint)h), 0, 4); ihdr.Write(new byte[] { 8, 6, 0, 0, 0 }, 0, 5);
            Chunk(o, "IHDR", ihdr.ToArray()); Chunk(o, "IDAT", z.ToArray()); Chunk(o, "IEND", new byte[0]);
            return o.ToArray();
        }
    }

    public class Sprite : Object
    {
        public Texture2D texture;
        public Vector4 border;
        public float pixelsPerUnit = 100;
        public Rect rect => texture != null ? new Rect(0, 0, texture.width, texture.height) : new Rect(0, 0, 1, 1);
        public static Sprite Create(Texture2D tex, Rect rect, Vector2 pivot, float ppu = 100, uint extrude = 0, SpriteMeshType mesh = SpriteMeshType.Tight, Vector4 border = default(Vector4))
        {
            return new Sprite { texture = tex, border = border, pixelsPerUnit = ppu, name = tex != null ? tex.name : "" };
        }
    }

    public class Font : Object { internal string file; }
    public struct TextGenerationSettings { public int fontSize; public bool resizeTextForBestFit; }
    public class TextGenerator
    {
        // the same rough guess as Text.preferredWidth: half the font size per character
        public float GetPreferredWidth(string s, TextGenerationSettings settings) => (s ?? "").Length * settings.fontSize * 0.5f;
    }
    public class Shader : Object { public bool isSupported => false; }   // no shaders here: plates keep their plain colour
    public class Material : Object
    {
        public Material(Shader s) { }
        public void SetFloat(string name, float value) { }
    }
    public class TextAsset : Object { public string text = ""; }
    public static class ColorUtility
    {
        public static bool TryParseHtmlString(string s, out Color c)
        {
            c = new Color(1, 1, 1, 1);
            if (string.IsNullOrEmpty(s) || s[0] != '#' || (s.Length != 7 && s.Length != 9)) return false;
            try
            {
                Func<int, float> at = i => Convert.ToInt32(s.Substring(i, 2), 16) / 255f;
                c = new Color(at(1), at(3), at(5), s.Length == 9 ? at(7) : 1f);
                return true;
            }
            catch { return false; }
        }
    }

    public class AsyncOperation { }

    public static class Resources
    {
        public static int Unloads;
        public static AsyncOperation UnloadUnusedAssets() { Unloads++; return null; }
        public static void UnloadAsset(Object asset) { }
        /// <summary>Folder that holds the game's Resources (client-unity/Assets/Resources), and its web address for render.html.</summary>
        public static string Root = ".", Url = "";
        public static T Load<T>(string path) where T : Object
        {
            if (typeof(T) == typeof(Texture2D))
            {
                foreach (string ext in new[] { ".png", ".jpg" })
                {
                    string f = Path.Combine(Root, path + ext);
                    if (File.Exists(f)) { var t = Texture2D.FromFile(f, Url + path + ext); t.name = Path.GetFileName(path); return t as T; }
                }
                return null;
            }
            if (typeof(T) == typeof(TextAsset))
            {
                foreach (string ext in new[] { ".json", ".txt" })
                {
                    string f = Path.Combine(Root, path + ext);
                    if (File.Exists(f)) return new TextAsset { name = Path.GetFileName(path), text = File.ReadAllText(f) } as T;
                }
                return null;
            }
            if (typeof(T) == typeof(Font))
            {
                string f = Path.Combine(Root, path + ".ttf");
                return File.Exists(f) ? new Font { name = Path.GetFileName(path), file = Url + path + ".ttf" } as T : null;
            }
            return null;
        }
        public static T GetBuiltinResource<T>(string path) where T : Object => typeof(T) == typeof(Font) ? new Font { name = "sans-serif" } as T : null;
    }

    public static class PlayerPrefs
    {
        static readonly Dictionary<string, object> values = new Dictionary<string, object>();
        public static int GetInt(string k, int d = 0) => values.TryGetValue(k, out var v) && v is int i ? i : d;
        public static void SetInt(string k, int v) { values[k] = v; }
        public static string GetString(string k, string d = "") => values.TryGetValue(k, out var v) && v is string s ? s : d;
        public static void SetString(string k, string v) { values[k] = v; }
        public static void DeleteKey(string k) { values.Remove(k); }
        public static void DeleteAll() { values.Clear(); }
        public static void Save() { }
    }

    public static class AudioListener { public static float volume = 1f; }

    public static class Time
    {
        public static float unscaledTime, time, unscaledDeltaTime = 1f / 60f, deltaTime = 1f / 60f;
        public static int frameCount;
    }

    public static class Input
    {
        public static bool GetKeyDown(KeyCode k) => false;
        public static bool GetKey(KeyCode k) => false;
        public static Vector3 mousePosition;
    }

    public static class RectTransformUtility
    {
        public static bool ScreenPointToLocalPointInRectangle(RectTransform rect, Vector2 screen, Camera cam, out Vector2 local) { local = Vector2.zero; return false; }
    }

    public static class GUIUtility { public static string systemCopyBuffer = ""; }

    public static class Debug
    {
        public static void Log(object o) { Console.WriteLine("[log] " + o); }
        public static void LogWarning(object o) { Console.WriteLine("[warn] " + o); }
    }

    public static class Random
    {
        static readonly System.Random dice = new System.Random(7);
        public static float value => (float)dice.NextDouble();
        public static float Range(float a, float b) => a + (b - a) * (float)dice.NextDouble();
        public static int Range(int a, int b) => b > a ? dice.Next(a, b) : a;
    }

    public static class Application
    {
        public static bool runInBackground;
        public static bool isPlaying = true;
        public static string persistentDataPath = ".", dataPath = ".";
        public static string version = "0.1", unityVersion = "uishot";
        public static bool isEditor = false;
        public static int targetFrameRate = -1;
        public static void Quit() { }
        public static void OpenURL(string url) { }
    }

    public enum FullScreenMode { ExclusiveFullScreen, FullScreenWindow, MaximizedWindow, Windowed }
    public static class Screen
    {
        public static bool fullScreen = true;
        public static void SetResolution(int w, int h, FullScreenMode mode) { fullScreen = mode != FullScreenMode.Windowed; }
    }
    public class Display { public int systemWidth = 1920, systemHeight = 1080; public static Display main = new Display(); }
    public static class QualitySettings { public static int vSyncCount = 1; }

    public class Camera : Behaviour { public CameraClearFlags clearFlags; public Color backgroundColor; public bool orthographic; }
    public class Canvas : Behaviour { public RenderMode renderMode; public static void ForceUpdateCanvases() { } }
    public class CanvasGroup : Behaviour { public float alpha = 1f; public bool blocksRaycasts = true, interactable = true; }

    /// <summary>The stand-in's own stage: the canvas size, the objects that tick, and writing the tree out.</summary>
    public static class Stage
    {
        public static Vector2 Size = new Vector2(1920, 1080);
        static readonly List<MonoBehaviour> alive = new List<MonoBehaviour>();

        internal static void Awaken(MonoBehaviour mb)
        {
            alive.Add(mb);
            Call(mb, "Awake");
        }

        static void Call(object o, string method)
        {
            var m = o.GetType().GetMethod(method, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic, null, Type.EmptyTypes, null);
            if (m != null) m.Invoke(o, null);
        }

        static readonly HashSet<MonoBehaviour> started = new HashSet<MonoBehaviour>();

        /// <summary>Lets time pass: every living script gets its Start (once), Update and LateUpdate calls, as in Unity.</summary>
        public static void Advance(float seconds, float step = 1f / 30f)
        {
            for (float t = 0; t < seconds; t += step)
            {
                Time.unscaledTime += step; Time.time += step; Time.unscaledDeltaTime = step; Time.deltaTime = step;
                foreach (var mb in alive.ToArray())
                {
                    if (mb.destroyed) { alive.Remove(mb); continue; }
                    if (!mb.enabled || !mb.gameObject.activeInHierarchy) continue;
                    if (started.Add(mb)) Call(mb, "Start");
                    if (!mb.destroyed) Call(mb, "Update");
                }
                foreach (var mb in alive.ToArray())
                    if (!mb.destroyed && mb.enabled && mb.gameObject.activeInHierarchy) Call(mb, "LateUpdate");
            }
        }

        static string F(float f) => f.ToString("0.###", CultureInfo.InvariantCulture);
        static string Q(string s)
        {
            var sb = new StringBuilder("\"");
            foreach (char c in s ?? "")
            {
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c == '\n') sb.Append("\\n");
                else if (c < 32) sb.Append(' ');
                else sb.Append(c);
            }
            return sb.Append('"').ToString();
        }
        static string C(Color c) => "[" + F(c.r) + "," + F(c.g) + "," + F(c.b) + "," + F(c.a) + "]";
        static string Tex(Texture t) => t == null ? "null" : Q(t.file ?? t.dataUrl ?? "");

        /// <summary>The whole tree under root as JSON, for render.html.</summary>
        public static string Dump(Transform root)
        {
            var sb = new StringBuilder();
            Node(root, sb);
            return sb.ToString();
        }

        static void Node(Transform t, StringBuilder sb)
        {
            var rt = t as RectTransform;
            Vector2 corner = rt != null ? rt.Corner() : Vector2.zero, size = rt != null ? rt.Size() : Vector2.zero;
            Vector2 pivot = rt != null ? rt.pivot : new Vector2(0.5f, 0.5f);
            var go = t.gameObject;
            sb.Append("{\"n\":").Append(Q(t.name)).Append(",\"r\":[").Append(F(corner.x)).Append(',').Append(F(corner.y)).Append(',').Append(F(size.x)).Append(',').Append(F(size.y)).Append(']');
            sb.Append(",\"p\":[").Append(F(pivot.x)).Append(',').Append(F(pivot.y)).Append(']');
            if (t.localScale.x != 1 || t.localScale.y != 1) sb.Append(",\"s\":[").Append(F(t.localScale.x)).Append(',').Append(F(t.localScale.y)).Append(']');
            if (t.localEulerAngles.z != 0) sb.Append(",\"rot\":").Append(F(t.localEulerAngles.z));
            if (go.GetComponent<UI.RectMask2D>() != null) sb.Append(",\"clip\":1");
            else if (go.GetComponent<UI.Mask>() != null)
            {
                // a Mask clips to its graphic: the round windows of portraits and avatars clip to a circle
                var maskImg = go.GetComponent<UI.Image>();
                sb.Append(",\"clip\":").Append(maskImg != null && maskImg.sprite != null && maskImg.sprite == Planes.Theme.Round ? 2 : 1);
            }
            var cg = go.GetComponent<CanvasGroup>();
            if (cg != null && cg.alpha < 1) sb.Append(",\"alpha\":").Append(F(cg.alpha));
            var sel = go.GetComponent<UI.Selectable>();
            if (sel != null && !sel.interactable) sb.Append(",\"off\":").Append(C(sel.colors.disabledColor));
            else if (sel != null && sel.transition == UI.Selectable.Transition.ColorTint) sb.Append(",\"tint\":").Append(C(sel.colors.normalColor));
            var sh = go.GetComponent<UI.Shadow>();
            if (sh != null) sb.Append(",\"shadow\":{\"c\":").Append(C(sh.effectColor)).Append(",\"d\":[").Append(F(sh.effectDistance.x)).Append(',').Append(F(sh.effectDistance.y)).Append("],\"o\":").Append(sh is UI.Outline ? "1" : "0").Append('}');
            var g = go.GetComponent<UI.Graphic>();
            if (g != null && g.enabled)
            {
                if (g is UI.Image img)
                {
                    sb.Append(",\"g\":{\"t\":\"img\",\"c\":").Append(C(img.color));
                    if (img.sprite != null)
                    {
                        var b = img.sprite.border;
                        sb.Append(",\"src\":").Append(Tex(img.sprite.texture)).Append(",\"ppu\":").Append(F(img.sprite.pixelsPerUnit));
                        if (img.type == UI.Image.Type.Sliced) sb.Append(",\"b\":[").Append(F(b.x)).Append(',').Append(F(b.y)).Append(',').Append(F(b.z)).Append(',').Append(F(b.w)).Append("],\"fill\":").Append(img.fillCenter ? "1" : "0");
                        if (img.preserveAspect) sb.Append(",\"keep\":1");
                    }
                    sb.Append('}');
                }
                else if (g is UI.RawImage raw && !g.HasOwnMesh)
                {
                    sb.Append(",\"g\":{\"t\":\"raw\",\"c\":").Append(C(raw.color)).Append(",\"src\":").Append(Tex(raw.texture));
                    sb.Append(",\"uv\":[").Append(F(raw.uvRect.x)).Append(',').Append(F(raw.uvRect.y)).Append(',').Append(F(raw.uvRect.width)).Append(',').Append(F(raw.uvRect.height)).Append(']');
                    if (raw.texture != null && raw.texture.wrapMode == TextureWrapMode.Repeat) sb.Append(",\"rep\":1");
                    sb.Append('}');
                }
                else if (g.HasOwnMesh)
                {
                    // a graphic that builds its own mesh: its triangles, positions from its pivot, y up
                    var vh = g.Mesh();
                    var tex = g.mainTexture;
                    sb.Append(",\"g\":{\"t\":\"mesh\",\"c\":").Append(C(g.color)).Append(",\"src\":").Append(tex == null || tex.file == null && tex.dataUrl == null ? "null" : Tex(tex));
                    sb.Append(",\"v\":[");
                    for (int vi = 0; vi < vh.verts.Count; vi++)
                    {
                        var v = vh.verts[vi];
                        if (vi > 0) sb.Append(',');
                        sb.Append(F(v.position.x)).Append(',').Append(F(v.position.y)).Append(',').Append(F(v.uv0.x)).Append(',').Append(F(v.uv0.y)).Append(',')
                          .Append(v.color.r).Append(',').Append(v.color.g).Append(',').Append(v.color.b).Append(',').Append(v.color.a);
                    }
                    sb.Append("],\"i\":[").Append(string.Join(",", vh.indices)).Append("]}");
                }
                else if (g is UI.Text tx)
                {
                    sb.Append(",\"g\":{\"t\":\"text\",\"c\":").Append(C(tx.color)).Append(",\"text\":").Append(Q(tx.text));
                    sb.Append(",\"font\":").Append(Q(tx.font != null ? tx.font.name : "sans-serif")).Append(",\"size\":").Append(tx.fontSize);
                    sb.Append(",\"al\":").Append((int)tx.alignment).Append(",\"st\":").Append((int)tx.fontStyle);
                    if (tx.supportRichText) sb.Append(",\"rich\":1");
                    if (tx.horizontalOverflow == HorizontalWrapMode.Overflow) sb.Append(",\"ho\":1");
                    if (tx.verticalOverflow == VerticalWrapMode.Overflow) sb.Append(",\"vo\":1");
                    if (tx.resizeTextForBestFit) sb.Append(",\"fit\":[").Append(tx.resizeTextMinSize).Append(',').Append(tx.resizeTextMaxSize).Append(']');
                    sb.Append('}');
                }
            }
            bool any = false;
            foreach (var ch in t.children)
            {
                if (!ch.gameObject.activeSelf) continue;
                sb.Append(any ? "," : ",\"k\":[");
                any = true;
                Node(ch, sb);
            }
            if (any) sb.Append(']');
            sb.Append('}');
        }
    }
}

namespace UnityEngine.Events
{
    public delegate void UnityAction();
    public delegate void UnityAction<T>(T arg);

    public class UnityEvent
    {
        readonly List<UnityAction> calls = new List<UnityAction>();
        public void AddListener(UnityAction a) { calls.Add(a); }
        public void RemoveAllListeners() { calls.Clear(); }
        public void Invoke() { foreach (var c in calls.ToArray()) c(); }
    }

    public class UnityEvent<T>
    {
        readonly List<UnityAction<T>> calls = new List<UnityAction<T>>();
        public void AddListener(UnityAction<T> a) { calls.Add(a); }
        public void Invoke(T arg) { foreach (var c in calls.ToArray()) c(arg); }
    }
}

namespace UnityEngine.EventSystems
{
    using UnityEngine.Events;

    public class BaseEventData { }
    public class PointerEventData : BaseEventData
    {
        public enum InputButton { Left, Right, Middle }
        public InputButton button;
        public Vector2 scrollDelta, position;
    }
    public interface IPointerClickHandler { void OnPointerClick(PointerEventData e); }
    public interface IPointerEnterHandler { void OnPointerEnter(PointerEventData e); }
    public interface IPointerExitHandler { void OnPointerExit(PointerEventData e); }
    public interface IScrollHandler { void OnScroll(PointerEventData e); }
    public interface IPointerDownHandler { void OnPointerDown(PointerEventData e); }
    public interface IPointerUpHandler { void OnPointerUp(PointerEventData e); }
    public interface ISelectHandler { void OnSelect(BaseEventData e); }
    public interface IDeselectHandler { void OnDeselect(BaseEventData e); }
    public enum EventTriggerType { PointerEnter, PointerExit, PointerClick, Scroll }

    public class EventTrigger : MonoBehaviour
    {
        public class TriggerEvent : UnityEvent<BaseEventData> { }
        public class Entry { public EventTriggerType eventID; public TriggerEvent callback = new TriggerEvent(); }
        public List<Entry> triggers = new List<Entry>();
    }

    public class EventSystem : MonoBehaviour
    {
        public static EventSystem current;
        public GameObject currentSelectedGameObject;
        public void SetSelectedGameObject(GameObject g) { currentSelectedGameObject = g; }
    }
    public class StandaloneInputModule : MonoBehaviour { }
}

namespace UnityEngine.UI
{
    using UnityEngine.Events;
    using UnityEngine.EventSystems;

    public class Graphic : MonoBehaviour
    {
        public Color color = Color.white;
        public bool raycastTarget = true;
        public Material material;
        public RectTransform rectTransform => (RectTransform)transform;
        /// <summary>The white picture Unity draws an untextured graphic with (render.html fills with plain colour).</summary>
        protected static Texture2D s_WhiteTexture = new Texture2D(1, 1);
        public virtual Texture mainTexture => null;
        public void SetVerticesDirty() { }
        /// <summary>Graphics that build their own mesh (FlatSheet) override this; Stage.Dump asks them for it.</summary>
        protected virtual void OnPopulateMesh(VertexHelper vh) { vh.Clear(); }
        internal bool HasOwnMesh => GetType().GetMethod("OnPopulateMesh", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).DeclaringType != typeof(Graphic);
        internal VertexHelper Mesh() { var vh = new VertexHelper(); OnPopulateMesh(vh); return vh; }
    }

    public struct UIVertex
    {
        public Vector3 position;
        public Color32 color;
        public Vector4 uv0;
        public static UIVertex simpleVert => new UIVertex { color = new Color32(255, 255, 255, 255) };
    }

    public class VertexHelper
    {
        internal readonly List<UIVertex> verts = new List<UIVertex>();
        internal readonly List<int> indices = new List<int>();
        public int currentVertCount => verts.Count;
        public void Clear() { verts.Clear(); indices.Clear(); }
        public void AddVert(UIVertex v) { verts.Add(v); }
        public void AddTriangle(int a, int b, int c) { indices.Add(a); indices.Add(b); indices.Add(c); }
        public void PopulateUIVertex(ref UIVertex v, int i) { v = verts[i]; }
        public void SetUIVertex(UIVertex v, int i) { verts[i] = v; }
    }
    public class MaskableGraphic : Graphic { }
    /// <summary>Changes a graphic's mesh after it is built (never called here: the pictures use rectangles).</summary>
    public abstract class BaseMeshEffect : MonoBehaviour
    {
        public bool IsActive() => enabled && gameObject.activeInHierarchy;
        public abstract void ModifyMesh(VertexHelper vh);
    }

    public class Image : MaskableGraphic
    {
        public enum Type { Simple, Sliced, Tiled, Filled }
        public enum FillMethod { Horizontal, Vertical, Radial90, Radial180, Radial360 }
        public Sprite sprite;
        public Type type;
        public FillMethod fillMethod = FillMethod.Radial360;
        public float fillAmount = 1f;
        public bool fillClockwise = true;
        public int fillOrigin;
        public bool fillCenter = true, preserveAspect;
        public float pixelsPerUnitMultiplier = 1f;
    }

    public class RawImage : MaskableGraphic
    {
        public Texture texture;
        public Rect uvRect = new Rect(0, 0, 1, 1);
        public override Texture mainTexture => texture;
    }

    public class Text : MaskableGraphic
    {
        public float lineSpacing = 1f;
        public string text = "";
        public Font font;
        public int fontSize = 14, resizeTextMinSize = 10, resizeTextMaxSize = 40;
        public TextAnchor alignment;
        public FontStyle fontStyle;
        public HorizontalWrapMode horizontalOverflow;
        public VerticalWrapMode verticalOverflow;
        public bool supportRichText = true, resizeTextForBestFit;
        public float preferredWidth => (text ?? "").Length * fontSize * 0.5f;   // a rough guess: no font measuring here
        public float pixelsPerUnit => 1f;
        public TextGenerator cachedTextGeneratorForLayout { get; } = new TextGenerator();
        public TextGenerationSettings GetGenerationSettings(Vector2 extents) => new TextGenerationSettings { fontSize = fontSize };
    }

    public struct ColorBlock
    {
        public Color normalColor, highlightedColor, selectedColor, pressedColor, disabledColor;
        public float fadeDuration, colorMultiplier;
    }

    public class Selectable : MonoBehaviour
    {
        public enum Transition { None, ColorTint }
        public bool interactable = true;
        public Transition transition = Transition.ColorTint;
        public Graphic targetGraphic;
        public ColorBlock colors = new ColorBlock { normalColor = Color.white, highlightedColor = Color.white, selectedColor = Color.white, pressedColor = new Color(0.78f, 0.78f, 0.78f, 1), disabledColor = new Color(0.78f, 0.78f, 0.78f, 0.5f) };
        public bool IsInteractable() => interactable;
        public virtual void Select() { if (EventSystem.current != null) EventSystem.current.currentSelectedGameObject = gameObject; }
    }

    public class Button : Selectable
    {
        public class ButtonClickedEvent : UnityEvent { }
        public ButtonClickedEvent onClick = new ButtonClickedEvent();
    }

    public class InputField : Selectable
    {
        public enum LineType { SingleLine, MultiLineSubmit, MultiLineNewline }
        public class OnChangeEvent : UnityEvent<string> { }
        public class SubmitEvent : UnityEvent<string> { }
        public Text textComponent;
        public Graphic placeholder;
        public LineType lineType;
        public Color caretColor, selectionColor;
        public bool customCaretColor;
        public int characterLimit;
        public OnChangeEvent onValueChanged = new OnChangeEvent();
        public SubmitEvent onSubmit = new SubmitEvent(), onEndEdit = new SubmitEvent();
        string value = "";
        public string text
        {
            get => value;
            set
            {
                this.value = value ?? "";
                if (textComponent != null) textComponent.text = this.value;
                if (placeholder != null) placeholder.enabled = this.value.Length == 0;
                onValueChanged.Invoke(this.value);
            }
        }
        public void ActivateInputField() { }
    }

    public class ScrollRect : MonoBehaviour
    {
        public enum MovementType { Unrestricted, Elastic, Clamped }
        public void StopMovement() { }
        public bool horizontal = true, vertical = true;
        public float scrollSensitivity;
        public MovementType movementType;
        public RectTransform viewport, content;
        public void OnScroll(PointerEventData e) { }
        public float verticalNormalizedPosition = 1f;
        public UnityEvent<Vector2> onValueChanged = new UnityEvent<Vector2>();
    }

    public class RectMask2D : MonoBehaviour { }
    public static class LayoutRebuilder { public static void ForceRebuildLayoutImmediate(RectTransform rt) { } }
    public class Mask : MonoBehaviour { public bool showMaskGraphic = true; }   // clips to its rectangle, or to a circle for Theme.Round
    public class Shadow : MonoBehaviour { public Color effectColor = new Color(0, 0, 0, 0.5f); public Vector2 effectDistance = new Vector2(1, -1); }
    public class Outline : Shadow { }

    public class CanvasScaler : MonoBehaviour
    {
        public enum ScaleMode { ConstantPixelSize, ScaleWithScreenSize }
        public enum ScreenMatchMode { MatchWidthOrHeight, Expand, Shrink }
        public ScaleMode uiScaleMode;
        public Vector2 referenceResolution;
        public ScreenMatchMode screenMatchMode;
    }
    public class GraphicRaycaster : MonoBehaviour { }

    public class LayoutGroup : MonoBehaviour { public RectOffset padding; public TextAnchor childAlignment; }
    /// <summary>Stacks its children top to bottom at their LayoutElement height (or their own height), stretched
    /// across when childControlWidth is set; with a ContentSizeFitter beside it, it grows its own height to fit.</summary>
    public class VerticalLayoutGroup : LayoutGroup
    {
        public float spacing; public bool childForceExpandHeight, childForceExpandWidth, childControlHeight, childControlWidth;
        void Update() { Arrange(); }
        public void Arrange()
        {
            var rt = (RectTransform)transform;
            var pad = padding ?? new RectOffset(0, 0, 0, 0);
            float width = rt.rect.width, y = pad.top;
            int n = 0;
            for (int i = 0; i < rt.childCount; i++)
            {
                var k = (RectTransform)rt.GetChild(i);
                if (!k.gameObject.activeSelf) continue;
                var le = k.GetComponent<LayoutElement>();
                float h = le != null && le.preferredHeight > 0 ? le.preferredHeight : le != null && le.minHeight > 0 ? le.minHeight : k.sizeDelta.y;
                float w = childControlWidth ? width - pad.left - pad.right : k.sizeDelta.x;
                if (n++ > 0) y += spacing;
                k.anchorMin = k.anchorMax = new Vector2(0, 1);
                k.pivot = new Vector2(0.5f, 0.5f);
                k.sizeDelta = new Vector2(w, h);
                k.anchoredPosition = new Vector2(pad.left + w / 2, -(y + h / 2));
                y += h;
            }
            var fit = GetComponent<ContentSizeFitter>();
            if (fit != null && fit.verticalFit == ContentSizeFitter.FitMode.PreferredSize)
                rt.sizeDelta = new Vector2(rt.sizeDelta.x, y + pad.bottom);
        }
    }
    /// <summary>Lays its children out in rows of equal cells, as Unity's does with a flexible column count;
    /// with a ContentSizeFitter beside it, it also grows its own height to fit.</summary>
    public class GridLayoutGroup : LayoutGroup
    {
        public Vector2 cellSize, spacing;
        void Update() { Arrange(); }
        public void Arrange()
        {
            var rt = (RectTransform)transform;
            var pad = padding ?? new RectOffset(0, 0, 0, 0);
            float width = rt.rect.width;
            var kids = new List<RectTransform>();
            for (int i = 0; i < rt.childCount; i++)
            {
                var c = rt.GetChild(i);
                if (c.gameObject.activeSelf) kids.Add((RectTransform)c);
            }
            int cols = System.Math.Max(1, (int)System.Math.Floor((width - pad.left - pad.right + spacing.x + 0.001f) / (cellSize.x + spacing.x)));
            int used = System.Math.Min(cols, System.Math.Max(1, kids.Count));
            int rows = (kids.Count + cols - 1) / cols;
            float usedW = used * cellSize.x + (used - 1) * spacing.x;
            int align = (int)childAlignment % 3;
            float x0 = align == 1 ? (width - usedW) / 2 : align == 2 ? width - pad.right - usedW : pad.left;
            for (int i = 0; i < kids.Count; i++)
            {
                int col = i % cols, row = i / cols;
                var k = kids[i];
                k.anchorMin = k.anchorMax = new Vector2(0, 1);
                k.pivot = new Vector2(0.5f, 0.5f);
                k.sizeDelta = cellSize;
                k.anchoredPosition = new Vector2(x0 + col * (cellSize.x + spacing.x) + cellSize.x / 2, -(pad.top + row * (cellSize.y + spacing.y) + cellSize.y / 2));
            }
            var fit = GetComponent<ContentSizeFitter>();
            if (fit != null && fit.verticalFit == ContentSizeFitter.FitMode.PreferredSize)
                rt.sizeDelta = new Vector2(rt.sizeDelta.x, pad.top + pad.bottom + rows * cellSize.y + System.Math.Max(0, rows - 1) * spacing.y);
        }
    }
    public class ContentSizeFitter : MonoBehaviour { public enum FitMode { Unconstrained, MinSize, PreferredSize } public FitMode verticalFit, horizontalFit; }
    public class LayoutElement : MonoBehaviour { public float preferredHeight, minHeight, preferredWidth, minWidth; }
}
