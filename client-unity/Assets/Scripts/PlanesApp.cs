// Battle for the Planes - the whole client: starts the engine, shows the main menu (MainMenu.cs),
// draws the table from the engine's "state" messages, and answers its questions.
//
// You do not need to add this to a scene: it creates itself when you press Play in Unity.
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Planes
{
    public class PlanesApp : MonoBehaviour
    {
        /// <summary>The line under the busy ring while the rules engine starts.</summary>
        const string LaunchLine = "Battle for the Planes";

        public const string Disclaimer =
            "Battle for the Planes is unofficial Fan Content permitted under the Fan Content Policy. " +
            "Not approved/endorsed by Wizards. Portions of the materials used are property of Wizards of the Coast. " +
            "©Wizards of the Coast LLC.";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoStart()
        {
            if (FindAnyObjectByType<PlanesApp>() == null)
                new GameObject("Battle for the Planes").AddComponent<PlanesApp>();
        }

        enum AppScreen { Connecting, Menu, Game }

        EngineConnection engine;
        AppScreen screen = AppScreen.Connecting;
        float nextConnectTry;
        bool launchedEngine;
        bool reconnecting;      // the title screen says "Reconnecting..." instead of the game's name

        Canvas canvas;
        RectTransform root, menuLayer, gameLayer, overlayLayer, loadingLayer, toastLayer;
        Text statusText;

        // menu
        MainMenu menu;
        string yourDeckName;
        string[] constructedFormats;      // the 60-card formats the engine offers

        // game
        Board board;
        JObject lastState;
        // while the decks' card art downloads, the engine's messages wait here
        ArtPreload preload;
        // the profile: quests, achievements and rewards follow the game (Meta/MatchTracker.cs)
        MatchTracker tracker;
        readonly Queue<JObject> held = new Queue<JObject>();

        void Start()
        {
            Application.runInBackground = true;
            Settings.Apply();
            gameObject.AddComponent<CardImages>();
            Profile.Notify = ShowToast;
            Profile.Load();
            Profile.CollectionChanged += SendCollection;
            canvas = UIKit.CreateRootCanvas();
            root = (RectTransform)canvas.transform;

            Playmats.Init(root, FindAnyObjectByType<Camera>());

            menuLayer = UIKit.Rect("Menu", root).Fill();
            gameLayer = UIKit.Rect("Game", root).Fill();
            overlayLayer = UIKit.Rect("Overlay", root).Fill();
            loadingLayer = UIKit.Rect("Loading", root).Fill();
            toastLayer = UIKit.Rect("Toasts", root).Fill();

            ShowSplash(LaunchLine);

            engine = new EngineConnection();
        }

        void OnDestroy()
        {
            engine?.Dispose();
            EngineLauncher.Stop();
        }

        void Update()
        {
            if (screen == AppScreen.Connecting) UpdateConnecting();
            if (AiSetup.TrimDue()) Resources.UnloadUnusedAssets();   // portraits no page shows any more
            JObject msg;
            int handled = 0;
            if (preload != null && preload.Done) preload = null;
            while (handled < 200 && preload == null && held.Count > 0) { handled++; Handle(held.Dequeue()); }
            while (handled++ < 200 && (msg = engine.Poll()) != null)
            {
                if (preload != null) held.Enqueue(msg); // the game waits behind the loading screen
                else Handle(msg);
            }
            if (screen != AppScreen.Connecting && !engine.Connected)
            {
                ShowToast("Lost connection to the rules engine. Reconnecting...", Theme.Danger);
                screen = AppScreen.Connecting;
                reconnecting = true;
                UIKit.Clear(gameLayer);
                UIKit.Clear(overlayLayer);
                board = null;
                preload = null;
                held.Clear();
                engine = new EngineConnection();
                // The menu is rebuilt from scratch once the engine is back.
                menu = null;
                UIKit.Clear(loadingLayer);
                menuLayer.gameObject.SetActive(true);
                ShowSplash("Reconnecting...");
            }
        }

        void UpdateConnecting()
        {
            if (Time.time < nextConnectTry) return;
            nextConnectTry = Time.time + 1f;
            if (engine.TryConnect())
            {
                engine.Send(new { type = "hello", protocol = "0.3", client = "Battle for the Planes Unity client" });
                engine.Send(new { type = "collection", cards = Profile.CollectionByName() });   // the deck editor offers only cards earned so far
                engine.Send(new { type = "ai_options" });       // the AI's difficulties and portraits (AI Opponent page)
                engine.Send(new { type = "list_decks" });
                CardImages.Ask = m => engine.Send(m);
                screen = AppScreen.Menu;
                reconnecting = false;
                SetStatus("Loading decks...", false);
                return;
            }
            if (!launchedEngine)
            {
                launchedEngine = true;
                if (!EngineLauncher.Start())
                {
                    SetStatus(EngineLauncher.LastError, true);
                    return;
                }
            }
            if (!EngineLauncher.IsRunning && EngineLauncher.LastError != null)
            {
                SetStatus(EngineLauncher.LastError, true);
                return;
            }
            // the busy ring turns while the engine loads its cards; the line under it names the game
            SetStatus(reconnecting ? "Reconnecting..." : LaunchLine, false);
        }

        /// <summary>Tells the engine which cards the player has earned (it limits the deck editor to them).</summary>
        void SendCollection()
        {
            if (engine == null || screen == AppScreen.Connecting) return;
            engine.Send(new { type = "collection", cards = Profile.CollectionByName() });
        }

        void SetStatus(string text, bool problem)
        {
            if (statusText == null) return;
            statusText.text = text;
            statusText.color = problem ? Theme.Ember : Theme.Brass;
            // a problem is a sentence or two in the body font; otherwise the line is a title (the game's name)
            statusText.font = problem ? Theme.Font : Theme.FontTitle;
            statusText.fontSize = problem ? 23 : 34;
        }

        // ------------------------------------------------------------------ messages

        void Handle(JObject msg)
        {
            string type = msg.Value<string>("type");
            switch (type)
            {
                case "welcome":
                    Debug.Log("Connected: " + msg.Value<string>("server"));
                    if (msg["constructedFormats"] is JArray formats) constructedFormats = formats.Select(f => (string)f).ToArray();
                    break;
                case "ai_options":
                    AiSetup.SetOptions(msg);
                    menu?.OnAiOptions();
                    break;
                case "decks":
                    if (menu == null)
                    {
                        menu = new MainMenu(menuLayer, m => engine.Send(m), ShowToast);
                        menu.SetFormats(constructedFormats);
                        CardImages.Instance?.ResumeDownloadAll();   // "download all" carries on where it stopped
                    }
                    menu.SetDecks((JArray)msg["decks"]);
                    break;
                case "deck":
                case "deck_saved":
                case "deck_deleted":
                case "deck_error":
                case "editor":          // the deck editor: the deck as the engine holds it
                case "cards":           // ... a page of the card collection
                case "printings":
                case "sets":
                case "editor_text":
                case "pack_sets":       // packs: the sets, an opened pack, a set's size for the collection book
                case "pack":
                case "set_info":
                    menu?.OnMessage(msg);
                    break;
                case "card_pictures":   // every card, for "download all card pictures"
                    CardImages.Instance?.OnAllCards(msg);
                    break;
                case "game_starting":
                    yourDeckName = msg.Value<string>("yourDeck");
                    AiSetup.GameAvatar = msg.Value<int?>("opponentAvatar") ?? AiSetup.GameAvatar;
                    menu?.SetStartStatus("Shuffling up...");
                    string who = msg.Value<string>("opponentName");
                    if (!string.IsNullOrEmpty(who) && msg.Value<string>("opponentProfile") != null)
                        who += "   ·   " + AiSetup.Label(msg.Value<string>("opponentProfile")) + " difficulty";
                    if (!Settings.WaitForArt)
                        ShowToast("Shuffling up: " + MainMenu.DisplayName(msg.Value<string>("yourDeck")) + "  vs  " +
                            MainMenu.DisplayName(msg.Value<string>("opponentDeck")) + (string.IsNullOrEmpty(who) ? "" : "  (" + who.Replace("   ·   ", ", ") + ")"), Theme.Brass);
                    else
                    {
                        // the loading screen shows the match; the table is set up behind it
                        preload = ArtPreload.Begin(loadingLayer, msg["yourCards"] as JArray, msg["opponentCards"] as JArray,
                            msg.Value<string>("yourDeck"), msg.Value<string>("opponentDeck"), who);
                        if (preload.Done) preload = null;
                    }
                    break;
                case "game_started":
                    screen = AppScreen.Game;
                    menuLayer.gameObject.SetActive(false);
                    MenuWallpapers.EndVisit(); // the menu picks a new picture when it opens again
                    UIKit.Clear(gameLayer);
                    board = new Board(gameLayer, overlayLayer, engine, ShowToast);
                    tracker = new MatchTracker(System.DateTime.Now.Ticks.ToString());
                    break;
                case "state":
                    lastState = msg;
                    board?.ApplyState(msg);
                    tracker?.OnState(msg);
                    break;
                case "event":
                    board?.OnEvent(msg);
                    break;
                case "request":
                    board?.ShowRequest(msg);
                    break;
                case "message":
                    ShowToast(msg.Value<string>("text"), msg.Value<string>("level") == "error" ? Theme.Danger : Theme.Text);
                    break;
                case "error":
                    Debug.LogWarning("Engine error: " + msg.Value<string>("message"));
                    if (screen != AppScreen.Game && menu != null && menu.BuilderOpen) menu.OnMessage(msg);
                    else if (screen != AppScreen.Game && menu != null && menu.StartingGame)
                    {
                        menu.StartFailed();
                        ShowToast(msg.Value<string>("message"), Theme.Danger);
                    }
                    break;
                case "game_over":
                    board?.ClearDecisions();
                    bool won = msg.Value<bool?>("youWon") == true;
                    var rewards = tracker != null ? tracker.End(won) : new GameRewards();
                    tracker = null;
                    ShowGameOver(won, msg.Value<string>("winner"), rewards);
                    break;
            }
        }

        // ------------------------------------------------------------------ title screen
        // Shown while the rules engine starts (and again if the connection drops).

        void ShowSplash(string status)
        {
            UIKit.Clear(menuLayer);
            MenuWallpapers.BeginVisit();
            Backdrop.Create(menuLayer, "home", 0.46f, true);

            // layers, bottom to top: the glow (effect), the emblem (art, slot "launch/emblem"), then the text
            var glow = UIKit.Panel("EmblemGlow", menuLayer, new Color(Theme.Aether.r, Theme.Aether.g, Theme.Aether.b, 0.24f), Skin.Sprite("glow"));
            glow.raycastTarget = false;
            glow.rectTransform.Place(0, 150, 900, 900);
            var emblem = UIKit.Panel("Emblem", menuLayer, Color.white, ArtSlots.Sprite("launch/emblem") ?? Skin.Sprite("emblem"));
            emblem.raycastTarget = false;
            emblem.preserveAspect = true;
            emblem.rectTransform.Place(0, 150, 500, 500);

            var tag = UIKit.Label("Tagline", menuLayer, "A free, fan-made Commander game", 24, Theme.Aether, TextAnchor.MiddleCenter, FontStyle.Italic);
            tag.rectTransform.Place(0, -132, 1200, 34);
            MenuKit.Shadowed(tag);
            MenuKit.Divider(menuLayer, 0, -170, 560);

            var spinner = UIKit.Panel("Spinner", menuLayer, Color.white, Skin.Sprite("orb_ring"));
            spinner.raycastTarget = false;
            spinner.rectTransform.Place(0, -228, 56, 56);
            spinner.gameObject.AddComponent<Spin>();
            statusText = UIKit.Title("Status", menuLayer, status, 34, Theme.Brass, TextAnchor.UpperCenter);
            statusText.rectTransform.Place(0, -340, 1400, 130);
            MenuKit.Shadowed(statusText, 0.9f);

            var legal = UIKit.Label("Legal", menuLayer, Disclaimer, 14, new Color(1, 1, 1, 0.55f));
            legal.rectTransform.Place(0, -500, 1700, 40);
        }

        // ------------------------------------------------------------------ main menu
        // The menu itself (Home, Decks, About, Play and the game-mode picker) lives in MainMenu.cs.

        void ShowGameOver(bool won, string winner, GameRewards rewards)
        {
            menu?.RecordResult(won, yourDeckName);
            UIKit.Clear(loadingLayer);
            var screenRoot = UIKit.Rect("GameOver", overlayLayer).Fill();
            Backdrop.Create(screenRoot, won ? "victory" : "defeat", won ? 0.30f : 0.46f);
            var accent = won ? Theme.Brass : Theme.Danger;

            var glow = UIKit.Panel("Glow", screenRoot, new Color(accent.r, accent.g, accent.b, 0.20f), Skin.Sprite("glow"));
            glow.raycastTarget = false;
            glow.rectTransform.Place(0, 120, 1500, 620);
            var t = UIKit.Title("Result", screenRoot, won ? "VICTORY" : "DEFEAT", 132, accent);
            t.rectTransform.Place(0, 120, 1500, 170);
            var outline = t.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0, 0, 0, 0.8f);
            outline.effectDistance = new Vector2(3, -3);
            MenuKit.Divider(screenRoot, 0, 14, 640);
            var w = UIKit.Label("Winner", screenRoot, (winner ?? "?") + " wins the game", 30, Theme.Text);
            w.rectTransform.Place(0, -34, 1200, 46);
            MenuKit.Shadowed(w);
            int wins = PlayerPrefs.GetInt("planes.wins"), losses = PlayerPrefs.GetInt("planes.losses");
            string deck = string.IsNullOrEmpty(yourDeckName) ? "" : MainMenu.DisplayName(yourDeckName) + "   ·   ";
            var rec = UIKit.Label("Record", screenRoot, deck + "Your record: " + wins + (wins == 1 ? " win, " : " wins, ") + losses + (losses == 1 ? " loss" : " losses"), 22, Theme.TextDim);
            rec.rectTransform.Place(0, -84, 1400, 34);
            MenuKit.Shadowed(rec);

            // what the game earned: coins, Mastery XP, a new level
            if (rewards != null && rewards.Lines.Count > 0)
            {
                var earned = UIKit.Label("Earned", screenRoot, string.Join("     ", rewards.Lines), 26, Theme.Brass);
                earned.rectTransform.Place(0, -128, 1400, 40);
                MenuKit.Shadowed(earned);
            }

            var again = MenuKit.Btn("Again", screenRoot, "Play again", () => LeaveGame(true), 28, null, true);
            again.GetComponent<RectTransform>().Place(-190, -200, 340, 78);
            var back = MenuKit.Btn("Back", screenRoot, "Back to menu", () => LeaveGame(false), 26);
            back.GetComponent<RectTransform>().Place(190, -200, 340, 78);
            MenuKit.FadeIn(screenRoot, 0.45f, 0f);
        }

        void LeaveGame(bool playAgain)
        {
            UIKit.Clear(overlayLayer);
            UIKit.Clear(gameLayer);
            board = null;
            screen = AppScreen.Menu;
            if (menu == null) return;
            menu.Show();
            if (playAgain) menu.OpenPlay();
        }

        public void ShowToast(string text, Color color)
        {
            if (string.IsNullOrEmpty(text)) return;
            var p = MenuKit.RoundPanel("Toast", toastLayer, new Color32(10, 12, 30, 242));
            int index = toastLayer.childCount - 1;
            p.rectTransform.Place(0, 452 - index * 66, 920, 56);
            p.raycastTarget = false;
            var bar = MenuKit.RoundPanel("Accent", p.transform, color);
            bar.raycastTarget = false;
            bar.rectTransform.Place(-448, 0, 8, 36);
            var t = UIKit.Label("Text", p.transform, text, 20, Theme.Text);
            t.rectTransform.Fill(8);
            t.rectTransform.offsetMin = new Vector2(28, 4);
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = 14;
            t.resizeTextMaxSize = 20;
            MenuKit.FadeIn(p, 0.18f, -12f);
            Destroy(p.gameObject, 4f);
        }
    }

    /// <summary>Turns its object steadily (the busy ring on the title screen).</summary>
    public class Spin : MonoBehaviour
    {
        public float DegreesPerSecond = -140f;
        void Update() { transform.Rotate(0, 0, DegreesPerSecond * Time.unscaledDeltaTime); }
    }
}
