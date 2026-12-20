// Battle for the Planes - AI vs AI: two Forge AIs play each other and you watch. A testing ground for finding
// the cards the AI plays badly.
//
//   Watch       what the watched game needs to know between screens: the setup it started with (to watch
//               another), the speed, "keep going" (the next game starts by itself), where the logs are.
//   WatchBar    the speed buttons on the table, in the corner where Next sits in a normal game:
//               Pause, 1x, 2x, 4x. Keys: Space pauses and resumes, 1, 2 and 4 (or 3) pick a speed.
//
// The setup window is in MainMenuWatch.cs. The engine side is watch_game / watch_speed / watch_stop
// (protocol/README.md); the engine writes a log of every game (who cast what, what each AI still held at the
// end, Forge's notes about cards its AI has no logic for) to %APPDATA%\BattleForThePlanes\engine\Forge\ai-vs-ai.
using System;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Planes
{
    public static class Watch
    {
        const string PrefSpeed = "planes.watch.speed", PrefAuto = "planes.watch.auto";
        public static readonly int[] Speeds = { 0, 1, 2, 4 };

        /// <summary>The game on the table is AI vs AI (set from game_starting, cleared when it is left).</summary>
        public static bool Active;
        /// <summary>The watch_game message of the last game, to watch another the same way.</summary>
        public static JObject LastStart;
        /// <summary>Sends a message to the engine (set by PlanesApp).</summary>
        public static Action<object> Send;
        /// <summary>Leaves the game for the menu (set by PlanesApp).</summary>
        public static Action Leave;
        /// <summary>The portrait on the bottom seat this game (-1: the commander's art).</summary>
        public static int SeatAvatar = -1;
        /// <summary>Where the engine writes its logs, and the last game's own log (from game_over).</summary>
        public static string LogFolder, LastLog;
        /// <summary>Games watched since the menu, for the result screen.</summary>
        public static int GamesThisRun;

        static int speed = -1;

        /// <summary>The speed now (0 = paused). Kept between games and sessions; a pause is not kept.</summary>
        public static int Speed
        {
            get
            {
                if (speed < 0) speed = Valid(PlayerPrefs.GetInt(PrefSpeed, 1));
                return speed;
            }
        }

        public static int Valid(int s) { return Array.IndexOf(Speeds, s) >= 0 ? s : 1; }

        /// <summary>The speed a new game starts at: the last speed watched, never paused.</summary>
        public static int StartSpeed { get { int s = Valid(PlayerPrefs.GetInt(PrefSpeed, 1)); return s == 0 ? 1 : s; } }

        /// <summary>Asks the engine for a new speed (0 pauses).</summary>
        public static void SetSpeed(int s)
        {
            s = Valid(s);
            speed = s;
            if (s > 0) { PlayerPrefs.SetInt(PrefSpeed, s); PlayerPrefs.Save(); }
            if (Send != null) Send(new { type = "watch_speed", speed = s });
        }

        /// <summary>The engine says what speed it plays at (state and watch_speed messages).</summary>
        public static void Heard(int s) { speed = Valid(s); }

        /// <summary>Start the next game by itself when one ends.</summary>
        public static bool AutoNext
        {
            get { return PlayerPrefs.GetInt(PrefAuto, 0) == 1; }
            set { PlayerPrefs.SetInt(PrefAuto, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        /// <summary>Stops the game being watched and goes back to the menu. The engine logs it as stopped.</summary>
        public static void Stop()
        {
            if (Send != null) Send(new { type = "watch_stop" });
            Active = false;
            if (Leave != null) Leave();
        }

        /// <summary>Opens the folder with the game logs in the file browser.</summary>
        public static void OpenLogs(string file = null)
        {
            string path = !string.IsNullOrEmpty(file) ? file : LogFolder;
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                if (string.IsNullOrEmpty(file)) System.IO.Directory.CreateDirectory(path);
                Application.OpenURL("file:///" + path.Replace('\\', '/').TrimStart('/'));
            }
            catch (Exception ex) { Debug.LogWarning("Could not open " + path + ": " + ex.Message); }
        }

        public static string SpeedLabel(int s) { return s == 0 ? "Paused" : s + "x"; }
    }

    /// <summary>The speed buttons on the table during an AI vs AI game.</summary>
    public class WatchBar
    {
        public readonly RectTransform Root;
        readonly Button[] buttons = new Button[Watch.Speeds.Length];
        readonly Text title;
        int lastPlaying = 1;      // the speed Pause goes back to
        int held = -1;            // the speed to restore when the game menu closes (-1: none held)

        static readonly Color Off = new Color32(30, 34, 66, 235), On = new Color32(28, 150, 138, 255), PausedOn = new Color32(214, 110, 32, 255);

        public WatchBar(RectTransform parent, Vector2 at)
        {
            Root = UIKit.Rect("WatchBar", parent);
            Root.Place(at.x, at.y + 4, 300, 104);
            var back = MenuKit.RoundPanel("Back", Root, new Color32(8, 10, 24, 215));
            back.rectTransform.Fill();
            back.raycastTarget = true;     // clicks on the bar never reach the table under it
            title = UIKit.Label("Title", Root, "", 15, Theme.Brass, TextAnchor.MiddleCenter, FontStyle.Bold);
            title.rectTransform.Place(0, 32, 280, 26);
            title.supportRichText = true;
            MenuKit.Shadowed(title);
            float w = 64, gap = 6, left = -(Watch.Speeds.Length * w + (Watch.Speeds.Length - 1) * gap) / 2 + w / 2;
            for (int i = 0; i < Watch.Speeds.Length; i++)
            {
                int s = Watch.Speeds[i];
                var b = MenuKit.Btn("Speed" + s, Root, s == 0 ? "Pause" : s + "x", () => Pick(s), s == 0 ? 16 : 20, Off);
                b.GetComponent<RectTransform>().Place(left + i * (w + gap), -14, w, 44);
                buttons[i] = b;
            }
            Root.gameObject.AddComponent<WatchKeys>().Bar = this;
            Show(Watch.Speed);
        }

        /// <summary>A click (or key) on a speed. Pause while paused resumes.</summary>
        public void Pick(int s)
        {
            // a clicked button keeps the focus, and Space would press it again: let it go
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            held = -1;
            if (s == 0 && Watch.Speed == 0) s = lastPlaying;
            Watch.SetSpeed(s);
            Show(s);
        }

        public void TogglePause() { Pick(Watch.Speed == 0 ? lastPlaying : 0); }

        /// <summary>Paints the buttons for a speed (what the engine says it plays at).</summary>
        public void Show(int s)
        {
            if (s > 0) lastPlaying = s;
            for (int i = 0; i < buttons.Length; i++)
            {
                bool on = Watch.Speeds[i] == s;
                buttons[i].GetComponent<Image>().color = on ? (s == 0 ? PausedOn : On) : Off;
                var t = buttons[i].GetComponentInChildren<Text>();
                t.color = on ? Color.white : Theme.TextDim;
                if (Watch.Speeds[i] == 0) t.text = s == 0 ? "Play" : "Pause";
            }
            title.text = "WATCHING AI vs AI   <color=" + (s == 0 ? "#F08A3A" : "#78E4D8") + ">" +
                         (s == 0 ? "paused" : s + "x speed") + "</color>";
        }

        /// <summary>The game menu opened: pause the game until it closes.</summary>
        public void Hold()
        {
            if (held >= 0) return;
            held = Watch.Speed;
            if (held != 0) { Watch.SetSpeed(0); Show(0); }
        }

        /// <summary>The game menu closed: carry on at the speed from before.</summary>
        public void Release()
        {
            if (held < 0) return;
            int s = held;
            held = -1;
            if (s != 0) { Watch.SetSpeed(s); Show(s); }
        }
    }

    /// <summary>Space pauses and resumes an AI vs AI game; 1, 2 and 4 (or 3) pick a speed.</summary>
    public class WatchKeys : MonoBehaviour
    {
        public WatchBar Bar;

        void Update()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Bar == null) return;
            if (Input.GetKeyDown(KeyCode.Space)) Bar.TogglePause();
            else if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1)) Bar.Pick(1);
            else if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2)) Bar.Pick(2);
            else if (Input.GetKeyDown(KeyCode.Alpha3) || Input.GetKeyDown(KeyCode.Alpha4)
                     || Input.GetKeyDown(KeyCode.Keypad3) || Input.GetKeyDown(KeyCode.Keypad4)) Bar.Pick(4);
#endif
        }
    }
}
