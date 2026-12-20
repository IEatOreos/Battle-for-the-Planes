// Battle for the Planes - the "Menu background" window: how the main menu picks its wallpaper
// (Random, Rotating or Static), how often it rotates, which folder the pictures come from, and a list
// of every picture in that folder (clicking one makes it the Static picture). See MenuWallpapers.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace Planes
{
    public class WallpaperPicker : MonoBehaviour
    {
        RectTransform win, side, content;
        ScrollRect scroll;
        RawImage preview;
        Text previewNote, caption;
        Action onClose;
        string filter = "";
        string optionsShape;
        readonly List<Row> rows = new List<Row>();

        struct Row { public string Path, Search; public Button Button; }

        static readonly Color RowColor = new Color32(30, 35, 72, 235);
        static readonly Color RowOn = new Color32(26, 120, 112, 255);

        /// <summary>Opens the window over <paramref name="parent"/> (a full-screen layer). onClose runs after it closes.</summary>
        public static WallpaperPicker Open(RectTransform parent, Action onClose)
        {
            var root = UIKit.Rect("MenuBackground", parent).Fill();
            var p = root.gameObject.AddComponent<WallpaperPicker>();
            p.onClose = onClose;
            MenuKit.Veil(root, p.Close, 0.62f);
            p.Build(root);
            return p;
        }

        public void Close()
        {
            if (this == null) return;
            Destroy(gameObject);
            if (onClose != null) onClose();
        }

        void OnEnable() { MenuWallpapers.Changed += Refresh; }
        void OnDisable() { MenuWallpapers.Changed -= Refresh; }

        void Build(RectTransform root)
        {
            win = MenuKit.Window("Window", root);
            win.Place(0, 0, 1500, 900);
            MenuKit.FadeIn(win, 0.18f, 10f);
            MenuKit.Heading(win, "Menu background", -690, 386, 900, 40);
            var close = MenuKit.IconBtn("Close", win, "close", Close, 48);
            close.GetComponent<RectTransform>().Place(686, 386, 48, 48);
            MenuKit.Divider(win, 0, 340, 1400);

            // ---------------------------------------------------------------- left: every picture
            var search = MenuKit.Input("Search", win, "Search " + MenuWallpapers.Count + " pictures: card, artist or set", 20);
            search.GetComponent<RectTransform>().Place(-390, 292, 620, 52);
            search.onValueChanged.AddListener(v => { filter = (v ?? "").Trim(); ApplyFilter(); });
            content = UIKit.ScrollList("List", win, out scroll);
            content.parent.parent.GetComponent<RectTransform>().Place(-390, -76, 620, 676);
            FillList();

            // ---------------------------------------------------------------- right: the picture and the options
            var pic = UIKit.Panel("Preview", win, new Color32(8, 10, 24, 255));
            pic.raycastTarget = false;
            pic.rectTransform.Place(330, 128, 640, 400);
            preview = MenuKit.Art("Art", pic.transform);
            preview.rectTransform.Fill();
            MenuKit.Frame(pic.transform);
            previewNote = UIKit.Label("Note", pic.transform, "", 20, Theme.TextDim, TextAnchor.MiddleCenter, FontStyle.Italic);
            previewNote.rectTransform.Fill(30);
            caption = UIKit.Label("Caption", win, "", 18, Theme.Text, TextAnchor.MiddleCenter);
            caption.supportRichText = true;
            caption.rectTransform.Place(330, -96, 700, 30);

            side = UIKit.Rect("Options", win);
            side.Place(330, -270, 720, 300);

            var done = MenuKit.Btn("Done", win, "Done", Close, 24, null, true);
            done.GetComponent<RectTransform>().Place(330, -398, 260, 62);

            Refresh();
            ScrollToCurrent();
        }

        // ---------------------------------------------------------------- the options under the picture

        void BuildOptions()
        {
            UIKit.Clear(side);
            const float W = 720;
            var mode = MenuWallpapers.CurrentMode;
            float y = 110;

            MenuKit.RowLabel(side, "Background", null, -W / 2, y, 260);
            var seg = MenuKit.Segmented("Mode", side, MenuWallpapers.ModeNames, (int)mode,
                i => MenuWallpapers.CurrentMode = (MenuWallpapers.Mode)i, 440, 46, 19);
            seg.anchoredPosition = new Vector2(W / 2 - 220, y);
            y -= 62;

            switch (mode)
            {
                case MenuWallpapers.Mode.Random:
                {
                    var hint = UIKit.Label("Hint", side, "A new picture each time you open the menu.", 18, Theme.TextDim, TextAnchor.MiddleLeft, FontStyle.Italic);
                    hint.rectTransform.Place(-W / 2 + 250, y, 500, 46);
                    var another = MenuKit.Btn("Another", side, "Show another", MenuWallpapers.Next, 19);
                    another.GetComponent<RectTransform>().Place(W / 2 - 100, y, 200, 46);
                    another.interactable = MenuWallpapers.Count > 1;
                    break;
                }
                case MenuWallpapers.Mode.Rotating:
                {
                    MenuKit.RowLabel(side, "Change every", null, -W / 2, y, 260);
                    var every = MenuKit.Segmented("Every", side, MenuWallpapers.EveryNames, MenuWallpapers.Every,
                        i => MenuWallpapers.Every = i, 440, 46, 18);
                    every.anchoredPosition = new Vector2(W / 2 - 220, y);
                    break;
                }
                default:
                {
                    var hint = UIKit.Label("Hint", side, "Always this picture. Click another in the list to change it.", 18, Theme.TextDim, TextAnchor.MiddleLeft, FontStyle.Italic);
                    hint.rectTransform.Place(0, y, W, 46);
                    break;
                }
            }
            y -= 66;

            // the folder
            var folder = MenuKit.Input("Folder", side, MenuWallpapers.DefaultFolder, 17);
            folder.text = MenuWallpapers.Folder;
            folder.GetComponent<RectTransform>().Place(-80, y, 560, 48);
            folder.onEndEdit.AddListener(v =>
            {
                if (string.Equals((v ?? "").Trim().Trim('"'), MenuWallpapers.Folder, StringComparison.OrdinalIgnoreCase)) return;
                MenuWallpapers.Folder = v;
                FillList();
                Refresh();
            });
            var reset = MenuKit.Btn("DefaultFolder", side, "Default", () =>
            {
                MenuWallpapers.Folder = "";
                FillList();
                Refresh();
            }, 18);
            reset.GetComponent<RectTransform>().Place(W / 2 - 70, y, 140, 48);
            reset.interactable = !string.Equals(MenuWallpapers.Folder, MenuWallpapers.DefaultFolder, StringComparison.OrdinalIgnoreCase);
            y -= 44;

            int n = MenuWallpapers.Count;
            string status = n > 0
                ? "Pictures folder: " + n + (n == 1 ? " picture." : " pictures.") + " They stay on your PC; the game only reads them."
                : MenuWallpapers.Problem + ". The menu shows the game's own backgrounds instead.";
            var st = UIKit.Label("Status", side, status, 16, n > 0 ? Theme.TextDim : Theme.Ember, TextAnchor.MiddleLeft, FontStyle.Italic);
            st.rectTransform.Place(0, y, W, 30);
        }

        // ---------------------------------------------------------------- the list

        void FillList()
        {
            UIKit.Clear(content);
            rows.Clear();
            foreach (var path in MenuWallpapers.Files)
            {
                string p = path;
                MenuWallpapers.Describe(p, out var card, out var artist, out var set);
                string sub = artist.Length > 0 ? artist + (set.Length > 0 ? "  ·  " + set : "") : set;
                var b = MenuKit.Flat(MenuKit.Btn("Pic", content, "", () => MenuWallpapers.Choose(p), 19, RowColor));
                var t = b.GetComponentInChildren<Text>();
                t.alignment = TextAnchor.MiddleLeft;
                t.font = Theme.Font; // the card name is bold through rich text, the line under it is not
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                t.verticalOverflow = VerticalWrapMode.Overflow;
                t.rectTransform.Fill(0);
                t.rectTransform.offsetMin = new Vector2(16, 0);
                t.rectTransform.offsetMax = new Vector2(-12, 0);
                t.text = "<b>" + card + "</b>" + (sub.Length > 0 ? "\n<size=15><color=#A0A2C0>" + sub + "</color></size>" : "");
                t.lineSpacing = 0.9f;
                UIKit.Height(b, 56);
                MenuKit.PassScroll(b, scroll);
                rows.Add(new Row { Path = p, Search = Path.GetFileNameWithoutExtension(p).ToLowerInvariant(), Button = b });
            }
            if (rows.Count == 0)
            {
                var none = UIKit.Label("None", content, "No pictures here.\n\nPut .jpg or .png files in the folder on the right.", 19, Theme.TextDim);
                UIKit.Height(none, 160);
            }
            ApplyFilter();
        }

        void ApplyFilter()
        {
            string f = filter.ToLowerInvariant();
            foreach (var r in rows) r.Button.gameObject.SetActive(f.Length == 0 || r.Search.Contains(f));
        }

        void PaintRows()
        {
            string on = MenuWallpapers.LoadingFile ?? MenuWallpapers.CurrentFile;
            foreach (var r in rows)
            {
                bool sel = on != null && string.Equals(Path.GetFileName(r.Path), on, StringComparison.OrdinalIgnoreCase);
                r.Button.GetComponent<Image>().color = sel ? RowOn : RowColor;
            }
        }

        void ScrollToCurrent()
        {
            string on = MenuWallpapers.CurrentFile;
            int index = rows.FindIndex(r => Path.GetFileName(r.Path) == on);
            if (index < 0 || rows.Count < 2) return;
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            scroll.verticalNormalizedPosition = Mathf.Clamp01(1f - (float)index / (rows.Count - 1));
        }

        // ---------------------------------------------------------------- keeping up with changes

        void Refresh()
        {
            if (this == null || side == null) return;
            // rebuild the options only when they change, so a new picture never interrupts typing a folder
            string shape = MenuWallpapers.CurrentMode + "|" + MenuWallpapers.Every + "|" + MenuWallpapers.Folder + "|" + MenuWallpapers.Count;
            if (shape != optionsShape) { optionsShape = shape; BuildOptions(); }
            PaintRows();
            var tex = MenuWallpapers.Current;
            if (MenuWallpapers.Count == 0)
            {
                preview.color = new Color(1, 1, 1, 0);
                previewNote.text = "No pictures found.";
                caption.text = "";
                return;
            }
            if (tex != null) MenuKit.Cover(preview, tex);
            previewNote.text = MenuWallpapers.Loading ? (tex == null ? "Loading..." : "") : (tex == null ? "Open the main menu to see a picture." : "");
            string file = MenuWallpapers.LoadingFile ?? MenuWallpapers.CurrentFile;
            caption.text = MenuWallpapers.Credit(file) + (MenuWallpapers.Loading ? "  <color=#A0A2C0><i>loading...</i></color>" : "");
        }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.Escape)) Close();
        }
    }
}
