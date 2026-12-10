// Battle for the Planes - selectable playmats (the table the cards are played on).
//
// Every playmat lies on the same 16 x 9 m table seen by the tilted table camera (TableView), so
// cards sit on all of them in the same perspective:
//   * the original code-drawn "aether night" mat (Theme.Playmat) and flat images from
//     Resources/Playmats/<name>.jpg are shown on a flat quad lying on the table,
//   * 3D boards are models from Resources/Playmats/<name>/board.fbx, lit by a matching sun.
//
// All playmat art is original (see client-unity/Assets/Resources/Playmats/CREDITS.md).
// The choice is remembered between runs (PlayerPrefs "playmat").
using UnityEngine;

namespace Planes
{
    public static class Playmats
    {
        public enum Kind { CodeDrawn, Image, Board3D }

        public class Option
        {
            public string Id, Name; public Kind Kind;
            // direction toward the sun (x right, y up, z far side), its colour, and the fill light
            public Vector3 ToSun = new Vector3(-0.55f, 0.56f, 0.62f);
            public Color SunColor = new Color(1f, 0.95f, 0.86f);
            public float SunIntensity = 1.1f;
            public Color Ambient = new Color(0.42f, 0.46f, 0.52f);
            // multiplied into card art so cards pick up the table's light
            public Color CardTint = new Color(0.97f, 0.96f, 0.93f);
            public Option(string id, string name, Kind kind) { Id = id; Name = name; Kind = kind; }
        }

        public static readonly Option[] All =
        {
            new Option("courtyard3d", "Overgrown Courtyard (3D)", Kind.Board3D) { CardTint = new Color(0.95f, 0.95f, 0.91f) },
            new Option("suntemple3d", "Jungle Sun Temple (3D)", Kind.Board3D)
            {
                ToSun = new Vector3(-0.60f, 0.55f, 0.58f),
                // pale sandstone: a softer sun and fill so it doesn't wash out (Unity has no tone mapping here)
                SunColor = new Color(1f, 0.88f, 0.70f),
                SunIntensity = 0.78f,
                Ambient = new Color(0.30f, 0.28f, 0.26f),
                CardTint = new Color(1f, 0.94f, 0.85f),
            },
            new Option("sandstone-medallion", "Sandstone Medallion", Kind.Image) { CardTint = new Color(1f, 0.95f, 0.88f) },
            new Option("river-valley", "River Valley", Kind.Image) { CardTint = new Color(0.97f, 0.97f, 0.93f) },
            new Option("aether", "Aether Night", Kind.CodeDrawn) { ToSun = new Vector3(-0.3f, 0.8f, 0.5f), CardTint = new Color(0.92f, 0.93f, 1f) },
        };

        static GameObject board, sun, flat;
        static int current = -1;

        public static Option Current => All[Mathf.Clamp(current, 0, All.Length - 1)];
        public static event System.Action Changed;

        /// <summary>Sets up the table camera and the saved playmat. Call once at start-up.</summary>
        public static void Init(RectTransform root, Camera camera)
        {
            TableView.Setup(camera);
            string saved = PlayerPrefs.GetString("playmat", All[0].Id);
            int idx = System.Array.FindIndex(All, o => o.Id == saved);
            Select(idx < 0 ? 0 : idx);
        }

        public static void Next() => Select((current + 1) % All.Length);

        public static void Select(int index)
        {
            var opt = All[index];
            ClearBoard();
            bool ok;
            switch (opt.Kind)
            {
                case Kind.Image:
                    ok = ShowFlat(Resources.Load<Texture2D>("Playmats/" + opt.Id));
                    break;
                case Kind.Board3D:
                    ok = ShowBoard(opt);
                    break;
                default:
                    ok = ShowFlat(Theme.Playmat.texture);
                    break;
            }
            if (!ok)
            {
                Debug.LogWarning("Playmat '" + opt.Id + "' is missing from Resources/Playmats; using Aether Night.");
                ClearBoard();
                ShowFlat(Theme.Playmat.texture);
            }
            current = index;
            PlayerPrefs.SetString("playmat", opt.Id);
            Changed?.Invoke();
        }

        /// <summary>A flat picture lying on the table, unlit so its colours stay as painted.</summary>
        static bool ShowFlat(Texture tex)
        {
            if (tex == null) return false;
            flat = GameObject.CreatePrimitive(PrimitiveType.Quad);
            flat.name = "PlaymatFlat";
            Object.Destroy(flat.GetComponent<Collider>());
            flat.transform.rotation = Quaternion.Euler(90f, 0, 0);      // face up
            // the picture spans the 16 x 9 m view; stretch 10% so the tilted view never sees its edge
            flat.transform.localScale = new Vector3(16f * 1.1f, 9f * 1.1f, 1f);
            var shader = Shader.Find("Unlit/Texture") ?? Shader.Find("Standard");
            var m = new Material(shader) { mainTexture = tex };
            flat.GetComponent<Renderer>().sharedMaterial = m;
            flat.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return true;
        }

        static void ClearBoard()
        {
            if (board != null) Object.Destroy(board);
            if (sun != null) Object.Destroy(sun);
            if (flat != null) Object.Destroy(flat);
            board = null; sun = null; flat = null;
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

            sun = new GameObject("PlaymatSun");
            var l = sun.AddComponent<Light>();
            l.type = LightType.Directional;
            l.color = opt.SunColor;
            l.intensity = opt.SunIntensity;
            l.shadows = LightShadows.Soft;
            l.shadowStrength = 0.8f;
            l.cullingMask = ~(1 << TableView.CardLayer);
            sun.transform.rotation = Quaternion.LookRotation(-opt.ToSun.normalized);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = opt.Ambient;
            QualitySettings.shadowDistance = Mathf.Max(QualitySettings.shadowDistance, 45f);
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
    }
}
