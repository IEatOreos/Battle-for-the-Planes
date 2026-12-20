// Battle for the Planes - the table the cards lie on.
//
// The playmat (flat picture or 3D board) lies on a 16 x 9 m table seen by a tilted perspective
// camera. Cards are UI widgets on a world-space canvas lying flat on that table, so they keep the
// board's own layout code and glide animations but are seen in the same perspective as the board.
// A second camera draws only the cards (layer CardLayer) after the board, so a column or brazier
// at the edge of a 3D board never cuts through a card. Each card casts a soft shadow away from
// the playmat's sun, further the higher it is lifted (hand cards hover above the table).
using UnityEngine;
using UnityEngine.UI;

namespace Planes
{
    public static class TableView
    {
        /// <summary>Unity's built-in "UI" layer; only the card camera draws it.</summary>
        public const int CardLayer = 5;

        // camera: looks at the table centre from Dist metres, tilted Tilt degrees toward the near side
        // (straight down, then leaning back so it looks a little toward the far side); no sideways tilt
        public const float WideTilt = 12f, WideDist = 20f;
        const float HALF_W = 8f, HALF_H = 4.5f;
        /// <summary>The camera's tilt off straight overhead (degrees) and its distance from the table centre
        /// (metres). Nearer means stronger perspective: the far row looks smaller than the near one.</summary>
        public static float Tilt = WideTilt, Dist = WideDist;
        /// <summary>Canvas units per metre: the 1920-unit wide layout spans the 16 m table.</summary>
        public const float UnitsPerMetre = 1920f / 16f;

        /// <summary>How far the camera is zoomed in on the middle of the table: 1 shows the whole 16 x 9 m
        /// (the wide view, for games of three or more), more shows less of it, larger (two-player games).</summary>
        public static float Zoom = 1f;

        static Camera main, cards;
        static Sprite shadowSprite;

        public static Camera CardCamera => cards;

        /// <summary>Turns the app's camera into the table camera and adds the card camera.</summary>
        public static void Setup(Camera camera)
        {
            // the game creates its own camera ("Camera", see UIKit.CreateRootCanvas); prefer it over a
            // scene's default "Main Camera", and switch any other camera off so only the table view draws
            foreach (var c in Camera.allCameras)
                if (c.name == "Camera" && c.transform.parent == null) camera = c;
            if (camera == null) camera = Camera.main;
            if (camera == null) return;
            main = camera;
            foreach (var c in Camera.allCameras)
                if (c != main && c != cards) c.enabled = false;
            main.orthographic = false;
            main.nearClipPlane = 1f;
            main.farClipPlane = 60f;
            Aim(main.transform);
            main.cullingMask &= ~(1 << CardLayer);
            if (main.GetComponent<TableCamera>() == null) main.gameObject.AddComponent<TableCamera>();

            if (cards == null)
            {
                var go = new GameObject("CardCamera");
                go.transform.SetParent(main.transform, false);
                cards = go.AddComponent<Camera>();
                cards.clearFlags = CameraClearFlags.Depth;
                cards.cullingMask = 1 << CardLayer;
                cards.depth = main.depth + 1;
                cards.nearClipPlane = 1f;
                cards.farClipPlane = 60f;
            }
        }

        static void Aim(Transform t)
        {
            float a = Tilt * Mathf.Deg2Rad;
            t.position = new Vector3(0, Dist * Mathf.Cos(a), -Dist * Mathf.Sin(a));
            t.rotation = Quaternion.Euler(90f - Tilt, 0, 0);
        }

        /// <summary>Where a point of the table (canvas units, x right, y toward the far side) lands on a
        /// 1920 x 1080 screen (centred units, y up), for the current camera. Works without a camera, so
        /// layouts can be worked out before the first frame.</summary>
        public static Vector2 ToScreen(Vector2 table)
        {
            float a = Tilt * Mathf.Deg2Rad, z = Mathf.Max(1f, Zoom);
            // the camera's frame: right = x; up and forward in the y-z plane of the world
            var p = new Vector3(table.x, 0.03f * UnitsPerMetre, table.y) / UnitsPerMetre;
            var cam = new Vector3(0, Dist * Mathf.Cos(a), -Dist * Mathf.Sin(a));
            var fwd = new Vector3(0, -Mathf.Cos(a), Mathf.Sin(a));
            var up = new Vector3(0, Mathf.Sin(a), Mathf.Cos(a));
            var d = p - cam;
            float depth = Vector3.Dot(d, fwd);
            if (depth <= 0.01f) return Vector2.zero;
            // the 1920 x 1080 reference screen shows the zoomed 9 m height at Dist
            float k = 540f * Dist * z / HALF_H;
            return new Vector2(d.x, Vector3.Dot(d, up)) * (k / depth);
        }

        /// <summary>Creates the world-space canvas the cards lie on. It belongs to <paramref name="owner"/>:
        /// it is hidden and destroyed with it. Returns the cards layer; shadows is drawn beneath it.</summary>
        public static RectTransform CreateCardCanvas(Transform owner, out RectTransform shadows)
        {
            var go = new GameObject("TableCards", typeof(RectTransform));
            go.layer = CardLayer;
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = cards != null ? cards : main;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = 2f;          // crisp text on cards near the camera
            scaler.referencePixelsPerUnit = 100f;
            go.AddComponent<GraphicRaycaster>();

            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(1920, 1080);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.localScale = Vector3.one / UnitsPerMetre;
            rt.rotation = Quaternion.Euler(90f, 0, 0);       // lying on the table, face up, layout "up" = far side
            rt.position = new Vector3(0, 0.03f, 0);          // just above the floor

            shadows = UIKit.Rect("Shadows", rt).Fill();
            var cardsLayer = UIKit.Rect("Cards", rt).Fill();
            SetLayer(go);

            var link = UIKit.Rect("TableLink", owner).gameObject.AddComponent<TableLink>();
            link.Target = go;
            return cardsLayer;
        }

        public static void SetLayer(GameObject go)
        {
            go.layer = CardLayer;
            foreach (Transform c in go.transform) SetLayer(c.gameObject);
        }

        /// <summary>Where a card's shadow falls, in canvas units, for a card lifted <paramref name="lift"/> metres.</summary>
        public static Vector2 ShadowOffset(float lift)
        {
            var s = Playmats.Current.ToSun.normalized;
            float h = 0.03f + lift;                          // cards have a little thickness even when resting
            return new Vector2(-s.x, -s.z) / Mathf.Max(0.2f, s.y) * h * UnitsPerMetre;
        }

        /// <summary>A soft-edged rounded rectangle used for card shadows (9-sliced).</summary>
        public static Sprite ShadowSprite
        {
            get
            {
                if (shadowSprite != null) return shadowSprite;
                const int size = 64, blur = 20, corner = 6;
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[size * size];
                float inner = size / 2f - blur;
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        // distance outside a rounded square, then a smooth fall-off
                        float dx = Mathf.Max(0, Mathf.Abs(x + 0.5f - size / 2f) - (inner - corner));
                        float dy = Mathf.Max(0, Mathf.Abs(y + 0.5f - size / 2f) - (inner - corner));
                        float d = Mathf.Sqrt(dx * dx + dy * dy) - corner;
                        float a = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((d + 4f) / blur));
                        px[y * size + x] = new Color32(0, 0, 0, (byte)(a * 255));
                    }
                tex.SetPixels32(px);
                tex.Apply();
                shadowSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                    SpriteMeshType.FullRect, new Vector4(blur + 4, blur + 4, blur + 4, blur + 4));
                return shadowSprite;
            }
        }

        /// <summary>Keeps the table camera covering the 16 x 9 m view at any window shape.</summary>
        class TableCamera : MonoBehaviour
        {
            Camera c;
            void Awake() { c = GetComponent<Camera>(); }
            void LateUpdate()
            {
                if (c == null || c.orthographic) return;
                Aim(transform);
                // keep the whole 16 x 9 m play area on screen at any window shape (the wider of "fit the
                // width" and "fit the height"), like the UI canvas's Expand mode, so cards and panels line up
                // (zoomed in, the same view cropped to its middle: the same perspective, only larger)
                float z = Mathf.Max(1f, Zoom);
                float hfov = 2f * Mathf.Atan(HALF_W / z / Dist) * Mathf.Rad2Deg;
                float fromWidth = Camera.HorizontalToVerticalFieldOfView(hfov, c.aspect);
                float fromHeight = 2f * Mathf.Atan(HALF_H / z / Dist) * Mathf.Rad2Deg;
                c.fieldOfView = Mathf.Max(fromWidth, fromHeight);
                if (cards != null) cards.fieldOfView = c.fieldOfView;
            }
        }
    }

    /// <summary>Ties the table's card canvas to a UI layer: hidden while it is hidden, destroyed with it
    /// (so clearing the game screen also clears the cards on the table).</summary>
    public class TableLink : MonoBehaviour
    {
        public GameObject Target;
        void OnEnable() { if (Target != null) Target.SetActive(true); }
        void OnDisable() { if (Target != null) Target.SetActive(false); }
        void OnDestroy()
        {
            if (Target != null) Destroy(Target);
            // the game is over: the menus see the whole board again
            TableView.Zoom = 1f;
            TableView.Tilt = TableView.WideTilt;
            TableView.Dist = TableView.WideDist;
        }
    }
}
