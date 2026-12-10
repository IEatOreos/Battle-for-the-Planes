// Battle for the Planes - selectable playmats (table backgrounds).
//
// Three kinds:
//   * the original code-drawn "aether night" mat (Theme.Playmat),
//   * flat images from Resources/Playmats/<name>.jpg, shown behind the UI,
//   * 3D boards: a model from Resources/Playmats/<name>/board.fbx, lit in-engine and seen by a
//     tilted perspective camera, with the card UI drawn on top.
//
// All playmat art is original (see client-unity/Assets/Resources/Playmats/CREDITS.md).
// The choice is remembered between runs (PlayerPrefs "playmat").
using UnityEngine;
using UnityEngine.UI;

namespace Planes
{
    public static class Playmats
    {
        public enum Kind { CodeDrawn, Image, Board3D }

        public class Option
        {
            public string Id, Name; public Kind Kind;
            // 3D boards: direction toward the sun (x right, y up, z far side) and its colour
            public Vector3 ToSun = new Vector3(-0.55f, 0.56f, 0.62f);
            public Color SunColor = new Color(1f, 0.95f, 0.86f);
            public Color Ambient = new Color(0.42f, 0.46f, 0.52f);
            public Option(string id, string name, Kind kind) { Id = id; Name = name; Kind = kind; }
        }

        public static readonly Option[] All =
        {
            new Option("courtyard3d", "Overgrown Courtyard (3D)", Kind.Board3D),
            new Option("suntemple3d", "Jungle Sun Temple (3D)", Kind.Board3D)
            {
                ToSun = new Vector3(-0.60f, 0.55f, 0.58f),
                SunColor = new Color(1f, 0.86f, 0.66f),
                Ambient = new Color(0.50f, 0.46f, 0.42f),
            },
            new Option("sandstone-medallion", "Sandstone Medallion", Kind.Image),
            new Option("river-valley", "River Valley", Kind.Image),
            new Option("aether", "Aether Night", Kind.CodeDrawn),
        };

        // Board camera: looks down at the board's centre from DIST metres, tilted TILT degrees toward the
        // player, framing a 16 x 9 m area (the board models are 17.6 x 9.9 m so the edges never show).
        const float TILT = 12f, DIST = 20f, HALF_W = 8f, HALF_H = 4.5f;

        static Image matImage;
        static Camera cam;
        static GameObject board, sun;
        static int current = -1;

        public static Option Current => All[Mathf.Clamp(current, 0, All.Length - 1)];

        /// <summary>Creates the background behind the UI. Call once, right after the root canvas exists.</summary>
        public static void Init(RectTransform root, Camera camera)
        {
            cam = camera;
            matImage = UIKit.Panel("Playmat", root, Color.white, Theme.Playmat);
            matImage.rectTransform.Fill();
            matImage.raycastTarget = false;
            matImage.preserveAspect = false;
            string saved = PlayerPrefs.GetString("playmat", All[0].Id);
            int idx = System.Array.FindIndex(All, o => o.Id == saved);
            Select(idx < 0 ? 0 : idx);
        }

        public static void Next() => Select((current + 1) % All.Length);

        public static void Select(int index)
        {
            var opt = All[index];
            bool ok = true;
            ClearBoard();
            switch (opt.Kind)
            {
                case Kind.CodeDrawn:
                    ShowSprite(Theme.Playmat);
                    break;
                case Kind.Image:
                    var tex = Resources.Load<Texture2D>("Playmats/" + opt.Id);
                    if (tex == null) { ok = false; break; }
                    ShowSprite(Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f)));
                    break;
                case Kind.Board3D:
                    ok = ShowBoard(opt);
                    break;
            }
            if (!ok)
            {
                Debug.LogWarning("Playmat '" + opt.Id + "' is missing from Resources/Playmats; using Aether Night.");
                ClearBoard();
                ShowSprite(Theme.Playmat);
            }
            current = index;
            PlayerPrefs.SetString("playmat", opt.Id);
        }

        static void ShowSprite(Sprite s)
        {
            matImage.enabled = true;
            matImage.sprite = s;
            // fill the screen without stretching: an envelope fit on the image's own aspect
            var fitter = matImage.GetComponent<AspectRatioFitter>();
            if (fitter == null) fitter = matImage.gameObject.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fitter.aspectRatio = s.rect.width / s.rect.height;
            cam.orthographic = true;
        }

        static void ClearBoard()
        {
            if (board != null) Object.Destroy(board);
            if (sun != null) Object.Destroy(sun);
            board = null; sun = null;
            var updater = cam != null ? cam.GetComponent<BoardCamera>() : null;
            if (updater != null) Object.Destroy(updater);
        }

        static bool ShowBoard(Option opt)
        {
            string id = opt.Id;
            var prefab = Resources.Load<GameObject>("Playmats/" + id + "/board");
            if (prefab == null) return false;
            board = Object.Instantiate(prefab);
            board.name = "Playmat3D";
            NormaliseBoard(board);
            ApplyMaterials(board, "Playmats/" + id + "/");

            // light: warm sun from the upper-left (far-left) corner, soft shadows, cool fill
            sun = new GameObject("PlaymatSun");
            var l = sun.AddComponent<Light>();
            l.type = LightType.Directional;
            l.color = opt.SunColor;
            l.intensity = 1.25f;
            l.shadows = LightShadows.Soft;
            l.shadowStrength = 0.8f;
            sun.transform.rotation = Quaternion.LookRotation(-opt.ToSun.normalized);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = opt.Ambient;
            QualitySettings.shadowDistance = Mathf.Max(QualitySettings.shadowDistance, 45f);

            matImage.enabled = false;
            cam.orthographic = false;
            cam.nearClipPlane = 1f; cam.farClipPlane = 60f;
            float t = TILT * Mathf.Deg2Rad;
            cam.transform.position = new Vector3(0, DIST * Mathf.Cos(t), -DIST * Mathf.Sin(t));
            cam.transform.rotation = Quaternion.Euler(90f - TILT, 0, 0);
            cam.gameObject.AddComponent<BoardCamera>();
            return true;
        }

        /// <summary>Makes the imported model lie flat, centred, 17.6 m wide, with its ruins on the far side,
        /// whatever axis and unit conversion the FBX import applied.</summary>
        static void NormaliseBoard(GameObject go)
        {
            var floor = Find(go.transform, "Floor");
            if (floor == null) return;
            Bounds b = floor.GetComponent<Renderer>().bounds;
            if (b.size.y > b.size.z) // imported standing up
            {
                go.transform.Rotate(-90f, 0, 0, Space.World);
                b = floor.GetComponent<Renderer>().bounds;
                if (b.size.y > b.size.z) { go.transform.Rotate(180f, 0, 0, Space.World); b = floor.GetComponent<Renderer>().bounds; }
            }
            // leaves must be above the floor; if they ended up below it the model is upside down
            var leaves = Find(go.transform, "Leaves");
            if (leaves != null && leaves.GetComponent<Renderer>().bounds.center.y < floor.GetComponent<Renderer>().bounds.center.y)
                go.transform.Rotate(0, 0, 180f, Space.World);
            b = floor.GetComponent<Renderer>().bounds;
            float s = 17.6f / Mathf.Max(0.001f, b.size.x);
            go.transform.localScale *= s;
            // the ruins belong on the far side of the table
            var masonry = Find(go.transform, "Masonry");
            if (masonry != null && masonry.GetComponent<Renderer>().bounds.center.z < floor.GetComponent<Renderer>().bounds.center.z)
                go.transform.Rotate(0, 180f, 0, Space.World);
            b = floor.GetComponent<Renderer>().bounds;
            go.transform.position -= new Vector3(b.center.x, b.max.y, b.center.z);
        }

        static Transform Find(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform c in t) { var r = Find(c, name); if (r != null) return r; }
            return null;
        }

        static void ApplyMaterials(GameObject go, string dir)
        {
            var floor = MakeMaterial(dir + "floor_albedo", dir + "floor_normal", 0.12f, 1f);
            var stone = MakeMaterial(dir + "stone_albedo", dir + "stone_normal", 0.10f, 0.8f);
            var leaf = MakeMaterial(dir + "leaf_atlas", null, 0.35f, 0f);
            Material mosaic = null, water = null;
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                string n = r.gameObject.name;
                var cast = UnityEngine.Rendering.ShadowCastingMode.On;
                if (n.StartsWith("Masonry")) r.sharedMaterial = stone;
                else if (n.StartsWith("Leaves")) r.sharedMaterial = leaf;
                else if (n.StartsWith("Canopy")) { r.sharedMaterial = leaf; cast = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly; }
                else if (n.StartsWith("Mosaic"))
                {
                    if (mosaic == null) mosaic = MakeMaterial(dir + "mosaic_albedo", dir + "mosaic_normal", 0.45f, 1f);
                    r.sharedMaterial = mosaic;
                }
                else if (n.StartsWith("Water"))
                {
                    if (water == null)
                    {
                        water = MakeMaterial(null, null, 0.95f, 0f);
                        water.color = new Color(0.05f, 0.24f, 0.25f);
                    }
                    r.sharedMaterial = water;
                    cast = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                else { r.sharedMaterial = floor; if (n.StartsWith("Floor")) cast = UnityEngine.Rendering.ShadowCastingMode.Off; }
                r.shadowCastingMode = cast;
                r.receiveShadows = true;
            }
        }

        static Material MakeMaterial(string albedo, string normal, float gloss, float bump)
        {
            var shader = Shader.Find("Standard") ?? Shader.Find("Legacy Shaders/Bumped Diffuse") ?? Shader.Find("Diffuse");
            var m = new Material(shader);
            var a = albedo != null ? Resources.Load<Texture2D>(albedo) : null;
            if (a != null) m.mainTexture = a;
            if (normal != null)
            {
                var n = Resources.Load<Texture2D>(normal);
                if (n != null && m.HasProperty("_BumpMap"))
                {
                    m.SetTexture("_BumpMap", n);
                    if (m.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", bump);
                    m.EnableKeyword("_NORMALMAP");
                }
            }
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", gloss);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            return m;
        }

        /// <summary>Keeps the 16 x 9 m board area filling the screen at any window shape.</summary>
        class BoardCamera : MonoBehaviour
        {
            Camera c;
            void Awake() { c = GetComponent<Camera>(); }
            void LateUpdate()
            {
                if (c == null || c.orthographic) return;
                // cover the screen: the narrower of "fit the width" and "fit the height"
                float hfov = 2f * Mathf.Atan(HALF_W / DIST) * Mathf.Rad2Deg;
                float fromWidth = Camera.HorizontalToVerticalFieldOfView(hfov, c.aspect);
                float fromHeight = 2f * Mathf.Atan(HALF_H / DIST) * Mathf.Rad2Deg;
                c.fieldOfView = Mathf.Min(fromWidth, fromHeight);
            }
        }
    }
}
