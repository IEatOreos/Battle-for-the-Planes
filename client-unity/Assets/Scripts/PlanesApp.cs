// Battle for the Planes - the whole client: starts the engine, shows the main menu (deck pick),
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
        JArray decks;
        string chosenDeck, chosenOpponent;
        Text deckLabel, opponentLabel;

        // game
        Board board;
        JObject lastState;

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
            while (handled++ < 200 && (msg = engine.Poll()) != null) Handle(msg);
            if (screen != AppScreen.Connecting && !engine.Connected)
            {
                ShowToast("Lost connection to the rules engine. Reconnecting...", Theme.Danger);
                screen = AppScreen.Connecting;
                connectStarted = Time.time;
                UIKit.Clear(gameLayer);
                UIKit.Clear(overlayLayer);
                board = null;
                engine = new EngineConnection();
            }
        }

        void UpdateConnecting()
        {
            if (Time.time < nextConnectTry) return;
            nextConnectTry = Time.time + 1f;
            if (engine.TryConnect())
            {
                engine.Send(new { type = "hello", protocol = "0.1", client = "Battle for the Planes Unity client" });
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
                    decks = (JArray)msg["decks"];
                    BuildMenu();
                    break;
                case "game_starting":
                    ShowToast("Shuffling up: " + msg.Value<string>("yourDeck") + "  vs  " + msg.Value<string>("opponentDeck"), Theme.Brass);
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
                    break;
                case "game_over":
                    ShowGameOver(msg.Value<bool?>("youWon") == true, msg.Value<string>("winner"));
                    break;
            }
        }

        // ------------------------------------------------------------------ main menu

        void BuildMenu()
        {
            UIKit.Clear(menuLayer);
            menuLayer.gameObject.SetActive(true);

            var title = UIKit.Label("Title", menuLayer, "BATTLE FOR THE PLANES", 72, Theme.Brass, TextAnchor.MiddleCenter, FontStyle.Bold);
            title.rectTransform.Place(0, 400, 1600, 110);
            title.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.8f);
            var sub = UIKit.Label("Subtitle", menuLayer, "Commander  •  You vs the AI", 28, Theme.Aether);
            sub.rectTransform.Place(0, 330, 1000, 40);

            // deck list
            var list = UIKit.ScrollList("Decks", menuLayer, out _);
            ((RectTransform)list.parent.parent).Place(-330, -20, 760, 560);
            var listTitle = UIKit.Label("DeckTitle", menuLayer, "Pick your deck (Commander precons)", 24, Theme.Text);
            listTitle.rectTransform.Place(-330, 285, 760, 34);
            foreach (var d in decks)
            {
                string name = d.Value<string>("name");
                var cmd = string.Join(", ", d["commanders"].Select(c => (string)c));
                var b = UIKit.Button("Deck", list, name + "\n<size=16><color=#A0A0BE>" + cmd + "</color></size>", () =>
                {
                    chosenDeck = name;
                    deckLabel.text = "Your deck: " + name;
                }, null, 20);
                b.GetComponentInChildren<Text>().supportRichText = true;
                UIKit.Height(b, 62);
            }

            var side = UIKit.Panel("Side", menuLayer, Theme.Panel);
            side.rectTransform.Place(420, -20, 620, 560);
            deckLabel = UIKit.Label("DeckLabel", side.transform, "Your deck: random", 24, Theme.Text);
            deckLabel.rectTransform.Place(0, 200, 580, 90);
            opponentLabel = UIKit.Label("OppLabel", side.transform, "Opponent deck: random", 24, Theme.TextDim);
            opponentLabel.rectTransform.Place(0, 100, 580, 90);
            var oppRandom = UIKit.Button("OppRandom", side.transform, "Opponent: random deck", () =>
            {
                chosenOpponent = null;
                opponentLabel.text = "Opponent deck: random";
            });
            oppRandom.GetComponent<RectTransform>().Place(0, 20, 420, 56);
            var oppSame = UIKit.Button("OppPick", side.transform, "Opponent: same as mine", () =>
            {
                chosenOpponent = chosenDeck;
                opponentLabel.text = "Opponent deck: " + (chosenDeck ?? "random");
            });
            oppSame.GetComponent<RectTransform>().Place(0, -50, 420, 56);
            Button playmatBtn = null;
            playmatBtn = UIKit.Button("Playmat", side.transform, "Playmat: " + Playmats.Current.Name, () =>
            {
                Playmats.Next();
                UIKit.SetButtonText(playmatBtn, "Playmat: " + Playmats.Current.Name);
            }, null, 20);
            playmatBtn.GetComponent<RectTransform>().Place(0, -108, 420, 44);
            var start = UIKit.Button("Start", side.transform, "START GAME", StartGame, (Color)new Color32(30, 110, 100, 255), 34);
            start.GetComponent<RectTransform>().Place(0, -180, 420, 90);

            var footer = UIKit.Label("Disclaimer", menuLayer, Disclaimer +
                "\nCard images courtesy of Scryfall (scryfall.com). Rules engine: Forge (GPL-3.0). This game is free and always will be.",
                16, Theme.TextDim);
            footer.rectTransform.Place(0, -470, 1700, 80);
        }

        void StartGame()
        {
            engine.Send(new { type = "start_game", deck = chosenDeck, opponentDeck = chosenOpponent });
            statusText = UIKit.Label("Status", menuLayer, "Starting game...", 26, Theme.Aether);
            statusText.rectTransform.Place(420, -330, 600, 40);
        }

        void ShowGameOver(bool won, string winner)
        {
            var shade = UIKit.Panel("GameOver", overlayLayer, new Color(0, 0, 0, 0.75f));
            shade.rectTransform.Fill();
            var t = UIKit.Label("Result", shade.transform, won ? "VICTORY" : "DEFEAT", 110, won ? Theme.Brass : Theme.Danger,
                TextAnchor.MiddleCenter, FontStyle.Bold);
            t.rectTransform.Place(0, 80, 1200, 160);
            var w = UIKit.Label("Winner", shade.transform, (winner ?? "?") + " wins", 30, Theme.Text);
            w.rectTransform.Place(0, -20, 1000, 50);
            var b = UIKit.Button("Back", shade.transform, "Back to menu", () =>
            {
                UIKit.Clear(overlayLayer);
                UIKit.Clear(gameLayer);
                board = null;
                screen = AppScreen.Menu;
                BuildMenu();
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
