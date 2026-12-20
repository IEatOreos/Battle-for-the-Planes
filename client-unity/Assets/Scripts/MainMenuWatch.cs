// Battle for the Planes - the AI vs AI setup window: two Forge AIs play each other while you watch.
// Opened from the Play menu (Find Match: "Watch AI vs AI" under Play and under Commander).
//
// Each seat gets a deck (any deck: yours, a ready-made one, or a random one each game) and a difficulty.
// The game starts at the chosen speed and can be paused or sped up on the table (WatchControls.cs). With
// "keep going" on, the next game starts by itself a few seconds after one ends, so a run of games plays
// unattended; every game is logged by the engine.
using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Planes
{
    public partial class MainMenu
    {
        const string PrefWatchKind = "planes.watch.kind", PrefWatchDeck = "planes.watch.deck", PrefWatchOpp = "planes.watch.oppDeck",
                     PrefWatchProfile = "planes.watch.profile", PrefWatchOppProfile = "planes.watch.oppProfile";
        public const string WatchBottomName = "Bottom AI", WatchTopName = "Top AI";

        static bool WatchSixty { get { return PlayerPrefs.GetString(PrefWatchKind, "commander") == "constructed"; } }

        /// <summary>A seat's deck: a deck id that fits the format, or null for one that suits the seat's difficulty each game.</summary>
        string WatchDeck(string pref, bool sixty)
        {
            string id = PlayerPrefs.GetString(pref, "");
            var d = Find(id);
            return d != null && IsConstructed(d) == sixty ? id : null;
        }

        static string WatchProfile(string pref)
        {
            string p = PlayerPrefs.GetString(pref, "Default");
            return AiSetup.Offer(AiSetup.Known(p));
        }

        /// <summary>Opens the AI vs AI window. "sixty": start on 60-card decks (else Commander).</summary>
        void OpenWatchSetup(bool? sixty = null)
        {
            if (decks == null || StartingGame) return;
            if (sixty.HasValue) PlayerPrefs.SetString(PrefWatchKind, sixty.Value ? "constructed" : "commander");
            bladeOpen = false;
            ClearOverlay();
            if (tip != null) tip.Hide();
            if (backdrop != null) backdrop.Show("battle", 0.30f);
            MenuUnderSetup(false);
            MenuKit.Veil(overlay, CloseOverlay, 0.66f);
            var win = MenuKit.Window("WatchSetup", overlay);
            win.Place(0, 0, 1180, 820);
            MenuKit.FadeIn(win, 0.18f, 10f);
            watchOpen = true;
            BuildWatchSetup(win);
        }

        void BuildWatchSetup(RectTransform win)
        {
            UIKit.Clear(win);
            bool sixty = WatchSixty;
            MenuKit.Heading(win, "Watch AI vs AI", -520, 362, 760, 40);
            var close = MenuKit.Btn("Close", win, "Close", CloseOverlay, 18);
            close.GetComponent<RectTransform>().Place(500, 362, 120, 44);
            var blurb = UIKit.Label("Blurb", win,
                "Two Forge AIs play each other while you watch. Pause, or play at 1x, 2x or 4x, any time during the game. " +
                "Every game is saved to a log: what each AI cast, the cards it held and never played, and the cards Forge says its AI has no logic for.",
                18, Theme.TextDim, TextAnchor.UpperLeft);
            blurb.rectTransform.Place(0, 290, 1080, 70);
            MenuKit.Divider(win, 0, 246, 1080);

            // format
            MenuKit.RowLabel(win, "Format", null, -540, 196, 300);
            var fmt = MenuKit.Segmented("Format", win, new[] { "Commander", "60-card" }, sixty ? 1 : 0, i =>
            {
                PlayerPrefs.SetString(PrefWatchKind, i == 1 ? "constructed" : "commander");
                PlayerPrefs.Save();
                BuildWatchSetup(win);
            }, 380, 46, 19);
            fmt.anchoredPosition = new Vector2(-40, 196);

            // the two seats
            WatchSeat(win, "Bottom seat", WatchBottomName, PrefWatchDeck, PrefWatchProfile, -280, sixty);
            WatchSeat(win, "Top seat", WatchTopName, PrefWatchOpp, PrefWatchOppProfile, 280, sixty);

            // speed and keep going
            MenuKit.RowLabel(win, "Start at", null, -540, -170, 300);
            int start = Watch.StartSpeed;
            int[] speeds = { 1, 2, 4 };
            var sp = MenuKit.Segmented("Speed", win, new[] { "1x", "2x", "4x" }, Array.IndexOf(speeds, start), i =>
            {
                PlayerPrefs.SetInt("planes.watch.speed", speeds[i]);
                PlayerPrefs.Save();
            }, 300, 46, 19);
            sp.anchoredPosition = new Vector2(-80, -170);
            var keep = MenuKit.Toggle("KeepGoing", win, "Keep going\n<size=15><color=#A0A2C0>the next game starts by itself when one ends</color></size>",
                Watch.AutoNext, v => Watch.AutoNext = v, 420);
            keep.anchoredPosition = new Vector2(330, -170);

            MenuKit.Divider(win, 0, -224, 1080);
            var logs = MenuKit.Btn("Logs", win, "Open the game logs", () => Watch.OpenLogs(), 18);
            logs.GetComponent<RectTransform>().Place(-380, -312, 300, 58);
            startStatus = UIKit.Label("StartStatus", win, "", 18, Theme.Aether, TextAnchor.MiddleCenter);
            startStatus.rectTransform.Place(200, -256, 560, 28);
            startBtn = MenuKit.Btn("StartWatch", win, "Start watching", StartWatching, 26, MenuKit.Teal, true);
            startBtn.GetComponent<RectTransform>().Place(200, -312, 360, 70);
        }

        void WatchSeat(RectTransform win, string label, string name, string deckPref, string profilePref, float x, bool sixty)
        {
            var box = MenuKit.RoundPanel("Seat" + name, win, new Color32(18, 21, 46, 235));
            box.rectTransform.Place(x, 16, 520, 250);
            var title = UIKit.Label("Label", box.transform, label + "   <size=15><color=#A0A2C0>" + name + "</color></size>", 22, Theme.Brass, TextAnchor.MiddleLeft, FontStyle.Bold);
            title.supportRichText = true;
            title.rectTransform.Place(0, 96, 470, 34);

            string id = WatchDeck(deckPref, sixty);
            var d = Find(id);
            string deckText = d != null ? DisplayName(d.Value<string>("name")) + "\n<size=15><color=#A0A2C0>" + Subtitle(d) + "</color></size>"
                                        : (sixty ? "Matched 60-card deck" : "Matched Commander deck") + "\n<size=15><color=#A0A2C0>suits the seat's difficulty, a different one each game</color></size>";
            var deckBtn = MenuKit.Btn("Deck", box.transform, deckText, () => PickWatchDeck(win, deckPref, sixty), 20);
            deckBtn.GetComponent<RectTransform>().Place(0, 22, 470, 78);

            string profile = WatchProfile(profilePref);
            var diff = MenuKit.Btn("Difficulty", box.transform, "Difficulty:  " + AiSetup.Label(profile), () =>
            {
                var all = AiSetup.Profiles();
                int i = all.IndexOf(profile);
                PlayerPrefs.SetString(profilePref, all[(i + 1) % all.Count]);
                PlayerPrefs.Save();
                BuildWatchSetup(win);
            }, 19);
            diff.GetComponent<RectTransform>().Place(0, -66, 470, 54);
            var hint = UIKit.Label("Hint", box.transform, AiSetup.Blurb(profile) + "  (click to change)", 14, Theme.TextDim, TextAnchor.UpperCenter);
            hint.rectTransform.Place(0, -110, 470, 36);
        }

        /// <summary>The list of decks for one seat: Random first, then every deck of the format.</summary>
        void PickWatchDeck(RectTransform setupWin, string pref, bool sixty)
        {
            var veil = MenuKit.Veil(overlay, null, 0.72f);
            var win = MenuKit.Window("WatchDeckList", overlay);
            win.Place(0, 0, 800, 920);
            MenuKit.FadeIn(win, 0.18f, 10f);
            Action back = () =>
            {
                UnityEngine.Object.Destroy(veil.gameObject);
                UnityEngine.Object.Destroy(win.gameObject);
                BuildWatchSetup(setupWin);
            };
            MenuKit.Heading(win, "Pick a deck", -350, 404, 560, 34);
            var close = MenuKit.Btn("Back", win, "Back", back, 18);
            close.GetComponent<RectTransform>().Place(300, 404, 120, 44);
            var box = MenuKit.Input("Search", win, "Search name or commander", 20);
            box.GetComponent<RectTransform>().Place(0, 340, 720, 50);
            ScrollRect unused;
            var list = UIKit.ScrollList("Decks", win, out unused);
            ((RectTransform)list.parent.parent).Place(0, -56, 720, 720);
            Action<string, string> choose = (id, _) =>
            {
                PlayerPrefs.SetString(pref, id ?? "");
                PlayerPrefs.Save();
                back();
            };
            Action<string> fill = q =>
            {
                UIKit.Clear(list);
                q = (q ?? "").Trim().ToLowerInvariant();
                if (q.Length == 0)
                {
                    var r = MenuKit.Btn("Random", list, "Matched deck\n<size=15><color=#A0A2C0>suits the seat's difficulty, a different one each game</color></size>", () => choose(null, null), 20);
                    UnityEngine.Object.Destroy(r.GetComponent<HoverPop>());
                    UIKit.Height(r, 62);
                }
                foreach (var d in decks.OfType<JObject>().OrderBy(x => IsMine(x) ? 0 : 1))
                {
                    if (IsConstructed(d) != sixty) continue;
                    string hay = (d.Value<string>("name") + " " + Subtitle(d)).ToLowerInvariant();
                    if (q.Length > 0 && !hay.Contains(q)) continue;
                    string id = d.Value<string>("id");
                    var b = MenuKit.Btn("Deck", list, DisplayName(d.Value<string>("name")) +
                        "\n<size=15><color=#A0A2C0>" + Subtitle(d) + (IsMine(d) ? "  ·  mine" : "") + "</color></size>", () => choose(id, null), 20);
                    UnityEngine.Object.Destroy(b.GetComponent<HoverPop>());
                    UIKit.Height(b, 62);
                }
            };
            box.onValueChanged.AddListener(v => fill(v));
            fill("");
        }

        /// <summary>Starts an AI vs AI game with the window's choices.</summary>
        void StartWatching()
        {
            bool sixty = WatchSixty;
            var msg = new JObject
            {
                ["type"] = "watch_game",
                ["kind"] = sixty ? "constructed" : "commander",
                ["deck"] = WatchDeck(PrefWatchDeck, sixty),
                ["opponentDeck"] = WatchDeck(PrefWatchOpp, sixty),
                ["player"] = new JObject { ["name"] = WatchBottomName, ["skill"] = WatchProfile(PrefWatchProfile), ["style"] = AiSetup.AutoStyle },
                ["opponent"] = new JObject { ["name"] = WatchTopName, ["skill"] = WatchProfile(PrefWatchOppProfile), ["style"] = AiSetup.AutoStyle },
            };
            Watch.GamesThisRun = 0;
            Watch.Heard(Watch.StartSpeed);   // the window's "Start at"
            BeginWatch(msg);
        }

        /// <summary>Sends a watch_game (a new one, or the last one again): each seat gets a random portrait.</summary>
        public void BeginWatch(JObject msg = null)
        {
            msg = (JObject)(msg ?? Watch.LastStart)?.DeepClone();
            if (msg == null || StartingGame) return;
            int n = AiSetup.AvatarCount;
            int a = n > 0 ? UnityEngine.Random.Range(0, n) : AiSetup.CommanderArt;
            int b = n > 1 ? (a + 1 + UnityEngine.Random.Range(0, n - 1)) % n : a;
            ((JObject)msg["player"])["avatar"] = a;
            ((JObject)msg["opponent"])["avatar"] = b;
            msg["speed"] = Watch.Speed > 0 ? Watch.Speed : Watch.StartSpeed;
            Watch.LastStart = msg;
            StartingGame = true;
            if (startBtn != null) startBtn.interactable = false;
            SetStartStatus("Shuffling up...");
            send(msg);
        }
    }
}
