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

        // camera: looks at the table centre from DIST metres, tilted TILT degrees toward the near side
        const float TILT = 12f, DIST = 20f, HALF_W = 8f, HALF_H = 4.5f;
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
            float t = TILT * Mathf.Deg2Rad;
            main.transform.position = new Vector3(0, DIST * Mathf.Cos(t), -DIST * Mathf.Sin(t));
            main.transform.rotation = Quaternion.Euler(90f - TILT, 0, 0);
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
                // keep the whole 16 x 9 m play area on screen at any window shape (the wider of "fit the
                // width" and "fit the height"), like the UI canvas's Expand mode, so cards and panels line up
                // (zoomed in, the same view cropped to its middle: the same perspective, only larger)
                float z = Mathf.Max(1f, Zoom);
                float hfov = 2f * Mathf.Atan(HALF_W / z / DIST) * Mathf.Rad2Deg;
                float fromWidth = Camera.HorizontalToVerticalFieldOfView(hfov, c.aspect);
                float fromHeight = 2f * Mathf.Atan(HALF_H / z / DIST) * Mathf.Rad2Deg;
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
            TableView.Zoom = 1f;         // the game is over: the menus see the whole board again
        }
    }
}
