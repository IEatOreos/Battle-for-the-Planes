// Battle for the Planes - the settings controls and the battlefield gallery. Both are shown in two
// places: the main menu (Settings page, battle setup) and the pause menu during a game.
using System;
using UnityEngine;
using UnityEngine.UI;

namespace Planes
{
    public static class SettingsView
    {
        const float SectionW = 800, RowW = 720;

        /// <summary>Builds the settings into <paramref name="parent"/> (about 1660 x 800, centred on its middle).
        /// rebuild is called when the whole view should be drawn again; chooseBattlefield opens the gallery.</summary>
        public static void Build(RectTransform parent, Action<string, Color> toast, Action rebuild, Action chooseBattlefield, bool inGame)
        {
            // ---------------------------------------------------------------- display and sound
            var display = Section(parent, "Display and sound", -420, 204, 392);
            const float Step = 62;
            float y = 120;
            PutRow(MenuKit.Toggle("VSync", display, Hint("Smooth frames (V-Sync)", "Matches your monitor so the picture never tears."),
                Settings.VSync, v => { Settings.VSync = v; rebuild(); }, RowW), y);
            y -= Step;
            MenuKit.RowLabel(display, "Frame rate limit", Settings.VSync ? "Used when V-Sync is off." : "Lower it to keep a laptop cool and quiet.", -RowW / 2, y, 300);
            var fps = MenuKit.Segmented("FrameRate", display, Settings.FrameRateNames, Settings.FrameRate, i => Settings.FrameRate = i, 400, 46, 18);
            fps.anchoredPosition = new Vector2(RowW / 2 - 200, y);
            y -= Step;
            if (Application.isEditor)
            {
                var note = UIKit.Label("EditorNote", display,
                    "Full screen is available in the finished game. Inside the Unity editor the game fills the Game window: " +
                    "pick \"Play Maximized\" above it for the full view.", 17, Theme.TextDim, TextAnchor.MiddleLeft, FontStyle.Italic);
                note.rectTransform.Place(0, y - 4, RowW, 54);
            }
            else
            {
                PutRow(MenuKit.Toggle("Fullscreen", display, Hint("Full screen", "Off shows the game in a window."),
                    Settings.Fullscreen, v => Settings.Fullscreen = v, RowW), y);
            }

            y -= Step;
            PutRow(MenuKit.Toggle("ArtPieces", display, Hint("Board pieces", "Cards on the battlefield show the top of the card. Off shows whole cards."),
                Settings.ArtPieces, v => Settings.ArtPieces = v, RowW), y);

            // every sound of the game: menus, packs and battles (Off mutes them all)
            y -= Step;
            MenuKit.RowLabel(display, "Sound effects", "Menus, packs and battles. Off mutes them.", -RowW / 2, y, 300);
            var sound = MenuKit.Segmented("SoundVolume", display, Settings.SoundNames, Settings.SoundVolume, i => Settings.SoundVolume = i, 400, 46, 18);
            sound.anchoredPosition = new Vector2(RowW / 2 - 200, y);

            // ---------------------------------------------------------------- battlefield
            var field = Section(parent, "Battlefield", 420, 204, 392);
            var current = Playmats.Current;
            var thumb = MenuKit.Art("Thumb", field);
            thumb.rectTransform.Place(-240, 72, 240, 135);
            MenuKit.Cover(thumb, Playmats.Thumbnail(current));
            MenuKit.Frame(thumb.transform);
            var name = UIKit.Title("Name", field, current.Name, 24, Theme.Text, TextAnchor.MiddleLeft);
            name.rectTransform.Place(130, 120, 460, 34);
            var blurb = UIKit.Label("Blurb", field, current.Blurb, 18, Theme.TextDim, TextAnchor.UpperLeft);
            blurb.rectTransform.Place(130, 76, 460, 48);
            var choose = MenuKit.Btn("Choose", field, "Choose battlefield", chooseBattlefield, 20);
            choose.GetComponent<RectTransform>().Place(20, 18, 240, 48);
            PutRow(MenuKit.Toggle("Shadows", field, Hint("Shadows on 3D battlefields", "Ruins, plants and props cast shadows across the board."),
                Settings.BoardShadows, v => Settings.BoardShadows = v, RowW), -52);
            PutRow(MenuKit.Toggle("Ambience", field, Hint("Battlefield ambience", "Animate mana currents, particles, orrery rings and changing light."),
                Settings.Ambience, v => Settings.Ambience = v, RowW), -128);

            // ---------------------------------------------------------------- gameplay
            var play = Section(parent, "Gameplay", -420, -200, 388);
            y = 100;
            MenuKit.RowLabel(play, "Card movement", "How quickly cards glide across the table.", -RowW / 2, y, 330);
            var speed = MenuKit.Segmented("CardSpeed", play, Settings.SpeedNames, Settings.CardSpeed, i => Settings.CardSpeed = i, 360, 46, 18);
            speed.anchoredPosition = new Vector2(RowW / 2 - 180, y);
            y -= 52;
            PutRow(MenuKit.Toggle("ConfirmConcede", play, Hint("Ask before conceding", "Shows an \"are you sure?\" before you give up a game."),
                Settings.ConfirmConcede, v => Settings.ConfirmConcede = v, RowW), y);
            y -= 52;
            PutRow(MenuKit.Toggle("WaitForArt", play, Hint("Load card art before each game", "A short loading screen, so cards never appear blank."),
                Settings.WaitForArt, v => Settings.WaitForArt = v, RowW), y);
            y -= 52;
            PutRow(MenuKit.Toggle("ShowLog", play, Hint("Show the game log", "The running list of what happened, beside the table."),
                Settings.ShowLog, v => Settings.ShowLog = v, RowW), y);
            y -= 52;
            PutRow(MenuKit.Toggle("ReducedMotion", play, Hint("Reduced motion", "Pack openings fade straight to the dealt cards. Menu lights and the Play menu snap instead of easing."),
                Settings.ReducedMotion, v => Settings.ReducedMotion = v, RowW), y);
            y -= 52;
            PutRow(MenuKit.Toggle("QuickPacks", play, Hint("Quick pack openings", "Pack openings play at double speed. Skip still jumps straight to the cards."),
                Settings.QuickPacks, v => Settings.QuickPacks = v, RowW), y);

            // ---------------------------------------------------------------- data
            var data = Section(parent, "Saved data", 420, -200, 388);
            y = 100;
            var images = CardImages.Instance;
            int files = 0;
            float mb = images != null ? images.CacheMegabytes(out files) : 0f;
            var artLabel = MenuKit.RowLabel(data, "Card pictures on this PC", ArtHint(files, mb), -RowW / 2, y, 420);
            Button getAll = null, clear = null;
            getAll = MenuKit.Btn("GetAllArt", data, images != null && images.DownloadingAll ? "Stop" : "Get all", () =>
            {
                if (images == null) return;
                if (images.DownloadingAll)
                {
                    images.StopDownloadAll();
                    toast("Stopped. The pictures saved so far stay on this PC.", Theme.Aether);
                }
                else
                {
                    images.DownloadAll();
                    toast("Downloading every card picture in the background. You can keep playing.", Theme.Aether);
                }
                rebuild();
            }, 20);
            getAll.GetComponent<RectTransform>().Place(RowW / 2 - 230, y, 140, 48);
            getAll.interactable = images != null && (images.DownloadingAll || CardImages.Ask != null);
            clear = MenuKit.Btn("ClearArt", data, "Clear", () =>
            {
                if (images != null && images.DownloadingAll) images.StopDownloadAll();
                int n = images != null ? images.ClearCache() : 0;
                toast("Removed " + n + " saved card pictures.", Theme.Aether);
                rebuild();
            }, 20);
            clear.GetComponent<RectTransform>().Place(RowW / 2 - 70, y, 140, 48);
            clear.interactable = files > 0;
            // while "get all" runs, its progress updates on this row
            float nextTick = 0;
            bool wasRunning = images != null && images.DownloadingAll;
            artLabel.gameObject.AddComponent<Ticker>().Tick = () =>
            {
                if (images == null || Time.unscaledTime < nextTick) return;
                nextTick = Time.unscaledTime + 0.5f;
                if (images.DownloadingAll) artLabel.text = "Card pictures on this PC\n<size=16><color=#A0A2C0>" + AllHint(images) + "</color></size>";
                else if (wasRunning) rebuild();     // finished: show the new totals
                wasRunning = images.DownloadingAll;
            };
            y -= 76;
            int wins = PlayerPrefs.GetInt("planes.wins"), losses = PlayerPrefs.GetInt("planes.losses");
            MenuKit.RowLabel(data, "Your record against the AI", wins + (wins == 1 ? " win, " : " wins, ") + losses + (losses == 1 ? " loss." : " losses."), -RowW / 2, y, 500);
            var reset = MenuKit.Btn("ResetRecord", data, "Reset", () =>
            {
                PlayerPrefs.DeleteKey("planes.wins");
                PlayerPrefs.DeleteKey("planes.losses");
                PlayerPrefs.DeleteKey("planes.lastGame");
                PlayerPrefs.Save();
                toast("Your record is back to zero.", Theme.Aether);
                rebuild();
            }, 20);
            reset.GetComponent<RectTransform>().Place(RowW / 2 - 90, y, 180, 48);
            reset.interactable = !inGame && wins + losses > 0;
            y -= 76;
            MenuKit.RowLabel(data, "All settings", "Put every option on this page back the way it started.", -RowW / 2, y, 500);
            var defaults = MenuKit.Btn("Defaults", data, "Restore", () =>
            {
                Settings.ResetToDefaults();
                toast("Settings restored.", Theme.Aether);
                rebuild();
            }, 20);
            defaults.GetComponent<RectTransform>().Place(RowW / 2 - 90, y, 180, 48);
            y -= 70;
            var where = UIKit.Label("Where", data, "Decks you make are saved by the rules engine in the game folder.", 16, Theme.TextDim, TextAnchor.MiddleLeft, FontStyle.Italic);
            where.rectTransform.Place(0, y, RowW, 30);
        }

        static string ArtHint(int files, float mb)
        {
            var images = CardImages.Instance;
            if (images != null && images.DownloadingAll) return AllHint(images);
            return files == 0 ? "None yet. They download as you play. Get all: about 3 GB."
                : files.ToString("N0") + " saved, " + (mb >= 1024 ? (mb / 1024).ToString("0.0") + " GB" : mb.ToString("0") + " MB") +
                  ". Get all: about 3 GB.";
        }

        static string AllHint(CardImages images)
        {
            if (images.AllTotal == 0) return "Getting the list of every card...";
            int min = images.AllMinutesLeft();
            return "Getting all: " + images.AllDone.ToString("N0") + " of " + images.AllTotal.ToString("N0") +
                   (min < 0 ? "" : min <= 1 ? ", about a minute left" : ", about " + (min >= 90 ? (min / 60f).ToString("0.#") + " hours" : min + " min") + " left") + ".";
        }

        static string Hint(string label, string hint)
        {
            return label + "\n<size=16><color=#A0A2C0>" + hint + "</color></size>";
        }

        static void PutRow(RectTransform row, float y)
        {
            row.Place(0, y, row.sizeDelta.x, row.sizeDelta.y);
        }

        static RectTransform Section(Transform parent, string title, float x, float y, float h)
        {
            var win = MenuKit.Window(title, parent, 0.96f);
            win.Place(x, y, SectionW, h);
            var t = UIKit.Title("Title", win, title, 24, Theme.Brass, TextAnchor.MiddleLeft);
            t.rectTransform.Place(0, h / 2 - 40, RowW, 36);
            MenuKit.Divider(win, 0, h / 2 - 64, RowW);
            // rows are placed relative to a point just under the title
            var body = UIKit.Rect("Body", win);
            body.Place(0, -30, SectionW, h - 60);
            return body;
        }

        // =================================================================== battlefield gallery

        /// <summary>A grid of every battlefield; clicking one makes it the table's board at once.
        /// Returns the grid (its size is set); onPick runs after a choice.</summary>
        public static RectTransform Gallery(Transform parent, int columns, float cellW, Action onPick)
        {
            var all = Playmats.All;
            // Both picker windows reserve two rows above the description.
            if (all.Length > columns * 2)
            {
                int wider = (all.Length + 1) / 2;
                cellW = (cellW + 22f) * columns / wider - 22f;
                columns = wider;
            }
            int rows = (all.Length + columns - 1) / columns;
            float picH = Mathf.Round(cellW * 9f / 16f), cellH = picH + 40, gap = 22;
            var root = UIKit.Rect("Battlefields", parent);
            root.sizeDelta = new Vector2(columns * cellW + (columns - 1) * gap, rows * cellH + (rows - 1) * gap);
            var halos = new Image[all.Length];
            var names = new Text[all.Length];
            Action paint = () =>
            {
                for (int i = 0; i < all.Length; i++)
                {
                    bool on = i == Playmats.CurrentIndex;
                    halos[i].gameObject.SetActive(on);
                    names[i].color = on ? Theme.Brass : Theme.Text;
                }
            };
            for (int i = 0; i < all.Length; i++)
            {
                int index = i;
                var opt = all[i];
                int col = i % columns, row = i / columns;
                var cell = UIKit.Rect("Field" + opt.Id, root);
                cell.Place(-root.sizeDelta.x / 2 + cellW / 2 + col * (cellW + gap),
                           root.sizeDelta.y / 2 - cellH / 2 - row * (cellH + gap), cellW, cellH);
                var hit = cell.gameObject.AddComponent<Image>();
                hit.color = new Color(0, 0, 0, 0.001f);
                var btn = cell.gameObject.AddComponent<Button>();
                btn.transition = Selectable.Transition.None;
                cell.gameObject.AddComponent<HoverPop>();

                var pic = UIKit.Panel("Picture", cell, new Color32(8, 10, 24, 255));
                pic.raycastTarget = false;
                pic.rectTransform.Place(0, 20, cellW, picH);
                halos[i] = MenuKit.Halo(pic.transform, Theme.Aether, 22);
                var art = MenuKit.Art("Art", pic.transform);
                art.rectTransform.Fill();
                MenuKit.Cover(art, Playmats.Thumbnail(opt));
                MenuKit.Frame(pic.transform);
                if (opt.Kind == Playmats.Kind.Board3D) MenuKit.Badge(pic.transform, "3D", new Color32(12, 16, 36, 230), Theme.Aether, cellW / 2 - 30, picH / 2 - 20, 44);
                names[i] = UIKit.Label("Name", cell, opt.Name, cellW > 220 ? 20 : cellW < 150 ? 13 : 17, Theme.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
                names[i].resizeTextMaxSize = names[i].fontSize;
                names[i].resizeTextMinSize = 10;
                names[i].resizeTextForBestFit = true;
                names[i].rectTransform.Place(0, -cellH / 2 + 14, cellW + 16, 28);

                btn.onClick.AddListener(() =>
                {
                    Playmats.Select(index);
                    paint();
                    if (onPick != null) onPick();
                });
            }
            paint();
            return root;
        }
    }
}
