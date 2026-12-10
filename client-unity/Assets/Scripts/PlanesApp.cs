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
        float connectStarted;
        bool launchedEngine;

        Canvas canvas;
        RectTransform root, menuLayer, gameLayer, overlayLayer, toastLayer;
        Text statusText;

        // menu
        MainMenu menu;
        string yourDeckName;

        // game
        Board board;
        JObject lastState;
        // while the decks' card art downloads, the engine's messages wait here
        ArtPreload preload;
        readonly Queue<JObject> held = new Queue<JObject>();

        void Start()
        {
            Application.runInBackground = true;
            gameObject.AddComponent<CardImages>();
            canvas = UIKit.CreateRootCanvas();
            root = (RectTransform)canvas.transform;

            Playmats.Init(root, FindAnyObjectByType<Camera>());

            menuLayer = UIKit.Rect("Menu", root).Fill();
            gameLayer = UIKit.Rect("Game", root).Fill();
            overlayLayer = UIKit.Rect("Overlay", root).Fill();
            toastLayer = UIKit.Rect("Toasts", root).Fill();

            statusText = UIKit.Label("Status", menuLayer, "Starting the rules engine...", 28, Theme.TextDim);
            statusText.rectTransform.Place(0, 0, 1400, 300);

            engine = new EngineConnection();
            connectStarted = Time.time;
        }

        void OnDestroy()
        {
            engine?.Dispose();
            EngineLauncher.Stop();
        }

        void Update()
        {
            if (screen == AppScreen.Connecting) UpdateConnecting();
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
                connectStarted = Time.time;
                UIKit.Clear(gameLayer);
                UIKit.Clear(overlayLayer);
                board = null;
                preload = null;
                held.Clear();
                engine = new EngineConnection();
                // The menu is rebuilt from scratch once the engine is back.
                menu = null;
                UIKit.Clear(menuLayer);
                menuLayer.gameObject.SetActive(true);
                statusText = UIKit.Label("Status", menuLayer, "Reconnecting...", 28, Theme.TextDim);
                statusText.rectTransform.Place(0, 0, 1400, 300);
            }
        }

        void UpdateConnecting()
        {
            if (Time.time < nextConnectTry) return;
            nextConnectTry = Time.time + 1f;
            if (engine.TryConnect())
            {
                engine.Send(new { type = "hello", protocol = "0.2", client = "Battle for the Planes Unity client" });
                engine.Send(new { type = "list_decks" });
                screen = AppScreen.Menu;
                statusText.text = "Loading decks...";
                return;
            }
            if (!launchedEngine)
            {
                launchedEngine = true;
                if (!EngineLauncher.Start())
                {
                    statusText.text = EngineLauncher.LastError;
                    return;
                }
            }
            if (!EngineLauncher.IsRunning && EngineLauncher.LastError != null)
            {
                statusText.text = EngineLauncher.LastError;
                return;
            }
            int secs = (int)(Time.time - connectStarted);
            statusText.text = "Starting the rules engine and loading 30,000+ cards... " + secs + "s\n" +
                              "(first start takes about 20-60 seconds)";
        }

        // ------------------------------------------------------------------ messages

        void Handle(JObject msg)
        {
            string type = msg.Value<string>("type");
            switch (type)
            {
                case "welcome":
                    Debug.Log("Connected: " + msg.Value<string>("server"));
                    break;
                case "decks":
                    if (menu == null) menu = new MainMenu(menuLayer, m => engine.Send(m), ShowToast);
                    menu.SetDecks((JArray)msg["decks"]);
                    break;
                case "deck":
                case "deck_saved":
                case "deck_deleted":
                case "deck_error":
                    menu?.OnMessage(msg);
                    break;
                case "game_starting":
                    yourDeckName = msg.Value<string>("yourDeck");
                    menu?.SetStartStatus("Shuffling up...");
                    ShowToast("Shuffling up: " + msg.Value<string>("yourDeck") + "  vs  " + msg.Value<string>("opponentDeck"), Theme.Brass);
                    preload = ArtPreload.Begin(toastLayer, msg["yourCards"] as JArray, msg["opponentCards"] as JArray,
                        msg.Value<string>("yourDeck"), msg.Value<string>("opponentDeck"));
                    if (preload.Done) preload = null;
                    break;
                case "game_started":
                    screen = AppScreen.Game;
                    menuLayer.gameObject.SetActive(false);
                    UIKit.Clear(gameLayer);
                    board = new Board(gameLayer, overlayLayer, engine);
                    break;
                case "state":
                    lastState = msg;
                    board?.ApplyState(msg);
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
                    if (screen != AppScreen.Game && menu != null && menu.StartingGame)
                    {
                        menu.StartFailed();
                        ShowToast(msg.Value<string>("message"), Theme.Danger);
                    }
                    break;
                case "game_over":
                    board?.ClearDecisions();
                    ShowGameOver(msg.Value<bool?>("youWon") == true, msg.Value<string>("winner"));
                    break;
            }
        }

        // ------------------------------------------------------------------ main menu
        // The menu itself (Home, Decks, About, Play and the game-mode picker) lives in MainMenu.cs.

        void ShowGameOver(bool won, string winner)
        {
            var shade = UIKit.Panel("GameOver", overlayLayer, new Color(0, 0, 0, 0.75f));
            shade.rectTransform.Fill();
            var t = UIKit.Label("Result", shade.transform, won ? "VICTORY" : "DEFEAT", 110, won ? Theme.Brass : Theme.Danger,
                TextAnchor.MiddleCenter, FontStyle.Bold);
            t.rectTransform.Place(0, 80, 1200, 160);
            var w = UIKit.Label("Winner", shade.transform, (winner ?? "?") + " wins", 30, Theme.Text);
            w.rectTransform.Place(0, -20, 1000, 50);
            menu?.RecordResult(won, yourDeckName);
            var b = UIKit.Button("Back", shade.transform, "Back to menu", () =>
            {
                UIKit.Clear(overlayLayer);
                UIKit.Clear(gameLayer);
                board = null;
                screen = AppScreen.Menu;
                menu?.Show();
            }, null, 28);
            b.GetComponent<RectTransform>().Place(0, -130, 340, 70);
        }

        public void ShowToast(string text, Color color)
        {
            if (string.IsNullOrEmpty(text)) return;
            var p = UIKit.Panel("Toast", toastLayer, new Color(0.05f, 0.05f, 0.12f, 0.92f));
            int index = toastLayer.childCount - 1;
            p.rectTransform.Place(0, 300 - index * 70, 900, 60);
            p.raycastTarget = false;
            var t = UIKit.Label("Text", p.transform, text, 20, color);
            t.rectTransform.Fill(8);
            Destroy(p.gameObject, 4f);
        }
    }
}
