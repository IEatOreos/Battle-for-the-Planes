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
        bool ladderLoaded;
        bool reconnecting;      // the title screen says "Reconnecting..." instead of the game's name
        float waitSince = -1f;  // the first start's busy ring: when it began, and the wait sounds played (56, 57)
        int waitPulses;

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

        static PlanesApp live;

        /// <summary>The loading screen (the match side by side) is still up: the table's own first view waits for it to
        /// go, so the two never show at once (the opening hand, OpeningHand.cs).</summary>
        public static bool LoadingShown { get { return live != null && live.loadingLayer != null && live.loadingLayer.childCount > 0; } }
        /// <summary>Review sandbox only: a recorder listening for the engine's answers to its checks ("debug_library").</summary>
        public static System.Action<JObject> DebugReply;

        void Start()
        {
            Application.runInBackground = true;
            Settings.Apply();
            gameObject.AddComponent<CardImages>();
            Profile.Notify = Notify;
            Profile.Load();
            Profile.CollectionChanged += SendCollection;
            // AI vs AI (WatchControls.cs): its speed buttons talk to the engine, its Stop leaves the game
            Watch.Send = m => { if (engine != null) engine.Send(m); };
            Watch.Leave = () => LeaveGame(false);
            canvas = UIKit.CreateRootCanvas();
            root = (RectTransform)canvas.transform;

            Playmats.Init(root, FindAnyObjectByType<Camera>());

            menuLayer = UIKit.Rect("Menu", root).Fill();
            gameLayer = UIKit.Rect("Game", root).Fill();
            overlayLayer = UIKit.Rect("Overlay", root).Fill();
            loadingLayer = UIKit.Rect("Loading", root).Fill();
            live = this;
            toastLayer = UIKit.Rect("Toasts", root).Fill();

            ShowSplash(LaunchLine);

            engine = new EngineConnection();
        }

        void OnDestroy()
        {
            RankedBots.SaveIfChanged();     // the ladder's last few hours, when they weren't saved yet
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
            if (launchedEngine && !ladderLoaded)
            {
                // while the engine loads its cards: the ranked ladder catches up on the games played since last time
                // (about a second the very first time, a moment after that), so no menu waits for it later
                ladderLoaded = true;
                try { RankedBots.Load(); }
                catch (System.Exception e) { Debug.LogWarning("The ranked ladder could not be loaded: " + e.Message); }
            }
            if (!reconnecting && waitPulses < 2)
            {
                if (waitSince < 0f) waitSince = Time.unscaledTime;
                MainMenu.LoadWaitSound(Time.unscaledTime - waitSince, ref waitPulses);
            }
            if (Time.time < nextConnectTry) return;
            nextConnectTry = Time.time + 1f;
            if (engine.TryConnect())
            {
                engine.Send(new { type = "hello", protocol = "0.4", client = "Battle for the Planes Unity client" });
                engine.Send(new { type = "collection", cards = Profile.CollectionByName(), printings = Profile.ShownPrintings() });   // the deck editor offers only cards earned so far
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
            engine.Send(new { type = "collection", cards = Profile.CollectionByName(), printings = Profile.ShownPrintings() });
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
                case "debug_library":   // review sandbox only: the engine's answer to a recorder's library check
                    if (DebugReply != null) DebugReply(msg);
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
                case "editor_save_failed":  // ... a save that wrote nothing (the editor keeps the draft and says so)
                case "pack_sets":       // packs: the sets, an opened pack, a set's size for the collection book
                case "pack":
                case "set_info":
                case "limited":         // the limited events: a run, the list of runs, what can be played, a refusal
                case "limited_list":
                case "limited_options":
                case "limited_error":
                case "limited_dropped":
                    menu?.OnMessage(msg);
                    break;
                case "card_pictures":   // every card, for "download all card pictures"
                    CardImages.Instance?.OnAllCards(msg);
                    break;
                case "game_starting":
                    yourDeckName = msg.Value<string>("yourDeck");
                    // an event's game: the result goes back to the event (EventGame)
                    EventGame.Clear();
                    if (!string.IsNullOrEmpty(msg.Value<string>("limited")))
                    {
                        EventGame.RunId = msg.Value<string>("limited");
                        EventGame.Game = msg.Value<int?>("limitedGame") ?? -1;
                    }
                    else if (EventGame.GauntletPending && msg.Value<bool?>("watching") != true) EventGame.Gauntlet = true;
                    else EventGame.ReturnTo = null;
                    EventGame.GauntletPending = false;
                    AiSetup.GameAvatar = msg.Value<int?>("opponentAvatar") ?? AiSetup.GameAvatar;
                    Watch.Active = msg.Value<bool?>("watching") == true;
                    Watch.SeatAvatar = msg.Value<int?>("playerAvatar") ?? -1;
                    menu?.SetStartStatus("Shuffling up...");
                    string who = msg.Value<string>("opponentName");
                    // ranked: the opponents are ranked players, shown with their rank (their skill stays hidden)
                    // a format queue's or a draft event's opponent is one of the same player-like bots (Casual)
                    if (Watch.Active || (Ranked.Current == null && (RankedBots.Match == null || !RankedBots.Match.Casual))) RankedBots.Match = null;
                    bool rankedBots = !Watch.Active && RankedBots.Match != null && !RankedBots.Match.Recorded;
                    if (rankedBots && !RankedBots.Match.Casual) RankedBots.NoteDecks(msg);
                    if (rankedBots && !string.IsNullOrEmpty(who)) who = RankedBots.Describe(who);
                    else if (!string.IsNullOrEmpty(who) && (msg.Value<string>("opponentSkill") ?? msg.Value<string>("opponentProfile")) != null)
                    {
                        who += "   ·   " + AiSetup.LabelOf(msg, "opponent") + " difficulty";
                        // a personality is part of who the AI is: "Normal difficulty · Gambler"
                        string oppStyle = msg.Value<string>("opponentStyle");
                        if (AiSetup.IsPersonality(oppStyle)) who += "   ·   " + AiSetup.StyleLabel(oppStyle);
                    }
                    // four-player Commander: the three AIs and their decks
                    var opponents = msg["opponents"] as JArray;
                    AiSetup.SetGameOpponents(opponents);
                    string theirDeck = msg.Value<string>("opponentDeck");
                    if (opponents != null && opponents.Count > 1)
                    {
                        theirDeck = opponents.Count == 3 ? "Three opponents" : opponents.Count + " opponents";
                        who = string.Join("   ·   ", opponents.OfType<JObject>().Select(o => rankedBots
                            ? RankedBots.Describe(o.Value<string>("name")) + ": " + MainMenu.DisplayName(o.Value<string>("deck"))
                            : o.Value<string>("name") + ": " + MainMenu.DisplayName(o.Value<string>("deck")) + " (" + AiSetup.LabelOf(o, "") + ")"));
                    }
                    if (Watch.Active)
                        who = "AI vs AI:  " + msg.Value<string>("playerName") + " (" + AiSetup.LabelOf(msg, "player") + ")  vs  " +
                              msg.Value<string>("opponentName") + " (" + AiSetup.LabelOf(msg, "opponent") + ")";
                    if (!Settings.WaitForArt)
                        ShowToast("Shuffling up: " + MainMenu.DisplayName(msg.Value<string>("yourDeck")) + "  vs  " +
                            MainMenu.DisplayName(theirDeck) + (string.IsNullOrEmpty(who) ? "" : "  (" + who.Replace("   ·   ", ", ") + ")"), Theme.Brass);
                    else
                    {
                        // the loading screen shows the match; the table is set up behind it
                        preload = ArtPreload.Begin(loadingLayer, msg["yourCards"] as JArray, msg["opponentCards"] as JArray,
                            msg.Value<string>("yourDeck"), theirDeck, who);
                        if (!Watch.Active) BattleAudio.Play("Entry/Versus", BattleAudio.Banner);   // the match, side by side
                        if (preload.Done) preload = null;
                    }
                    break;
                case "game_started":
                    BattleAudio.StopAll();
                    resultShown = false;
                    FlushNotices();
                    screen = AppScreen.Game;
                    menuLayer.gameObject.SetActive(false);
                    MenuWallpapers.EndVisit(); // the menu picks a new picture when it opens again
                    UIKit.Clear(gameLayer);
                    board = new Board(gameLayer, overlayLayer, engine, ShowToast);
                    // an AI vs AI game is only watched: it earns nothing and counts on no record
                    tracker = Watch.Active ? null : new MatchTracker(System.DateTime.Now.Ticks.ToString()) { Ladder = Ranked.Current };
                    Ranked.Current = null;
                    menu?.OnGameStarted();     // Recently Played and your recent decks: only games that really started
                    break;
                case "state":
                    lastState = msg;
                    board?.ApplyState(msg);
                    tracker?.OnState(msg);
                    break;
                case "event":
                    board?.OnEvent(msg);
                    tracker?.OnEvent(msg);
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
                case "watch_speed":         // AI vs AI: the speed the engine plays at now
                    board?.OnWatchSpeed(msg.Value<int?>("speed") ?? 1);
                    break;
                case "watch_stopped":       // AI vs AI: stopped part way; its log is written anyway
                    Watch.LogFolder = msg.Value<string>("logFolder") ?? Watch.LogFolder;
                    ShowToast("Stopped watching. The game so far is saved in the AI vs AI logs.", Theme.Brass);
                    break;
                case "game_over" when msg.Value<bool?>("watching") == true:
                {
                    float wait;
                    if (board != null && !board.OnGameOver(msg.Value<string>("winner"), false, out wait)) break;   // a second copy
                    board?.ClearDecisions();
                    ShowWatchOver(msg);
                    break;
                }
                case "game_over":
                {
                    bool won = msg.Value<bool?>("youWon") == true;
                    string winner = msg.Value<string>("winner");
                    // more than two players: knocked out while the others play on, or the table's last one standing
                    int seats = msg.Value<int?>("players") ?? 2;
                    string resultLine = msg.Value<bool?>("eliminated") == true
                        ? "You were knocked out in " + Ordinal(msg.Value<int?>("place") ?? seats) + " place of " + seats
                        : seats > 2 && won ? "You are the last one standing of " + seats : null;
                    float wait = 0f;
                    if (board != null && !board.OnGameOver(winner, won, out wait, msg.Value<bool?>("eliminated") == true)) break;   // a second copy of the result
                    board?.ClearDecisions();
                    int place = msg.Value<bool?>("eliminated") == true ? msg.Value<int?>("place") ?? seats : won ? 1 : 2;
                    // what the game earned is settled now, once, whatever happens to the result screen later; the
                    // notices it raises wait until the result has settled (9.7), errors don't
                    holdNotices = true;
                    var rewards = tracker != null ? tracker.End(won, place, seats) : new GameRewards();
                    tracker = null;
                    menu?.RecordResult(won, yourDeckName);
                    // an event's game: its run counts the result (the engine keeps a limited run's record; the Gauntlet's is the profile's)
                    if (EventGame.RunId != null)
                    {
                        engine.Send(new { type = "limited_result", id = EventGame.RunId, game = EventGame.Game, won });
                    }
                    else if (EventGame.Gauntlet)
                    {
                        int stage = Profile.GauntletLive != null ? Profile.GauntletLive.Stage : 0;
                        var lines = Profile.GauntletResult(won);
                        if (rewards == null) rewards = new GameRewards();
                        rewards.Lines.AddRange(lines);
                        resultLine = won ? (stage + 1 >= Profile.GauntletStages.Length ? "You beat the whole Gauntlet!" : "Stage " + (stage + 1) + " beaten: " + Profile.GauntletStageName(stage + 1) + " is next")
                                         : "The Gauntlet run ends at stage " + (stage + 1);
                    }
                    EventGame.Clear();
                    // on a win the last blow lands and the opponent's portrait bursts before the title comes up; on a
                    // loss with blows still landing on you, the board says when the last one has landed (9.7)
                    if (wait < 0f && board != null)
                    {
                        var shownFor = board;
                        board.ResultReady = () => { if (board == shownFor && screen == AppScreen.Game) ShowGameOver(won, winner, rewards, resultLine); };
                    }
                    else if (wait > 0f)
                    {
                        var shownFor = board;
                        Later.Do(gameObject, wait, () => { if (board == shownFor && screen == AppScreen.Game) ShowGameOver(won, winner, rewards, resultLine); });
                    }
                    else ShowGameOver(won, winner, rewards, resultLine);
                    break;
                }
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

        static string Ordinal(int n)
        {
            return n + (n % 100 >= 11 && n % 100 <= 13 ? "th" : n % 10 == 1 ? "st" : n % 10 == 2 ? "nd" : n % 10 == 3 ? "rd" : "th");
        }

        /// <param name="resultLine">What the line under the title says instead of "X wins the game" (null: that).</param>
        void ShowGameOver(bool won, string winner, GameRewards rewards, string resultLine = null)
        {
            if (resultShown) return;        // once a game
            resultShown = true;
            UIKit.Clear(loadingLayer);
            var screenRoot = UIKit.Rect("GameOver", overlayLayer).Fill();
            Backdrop.Create(screenRoot, won ? "victory" : "defeat", won ? 0.30f : 0.46f);
            var accent = won ? Theme.Brass : Theme.Danger;

            var glow = UIKit.Panel("Glow", screenRoot, new Color(accent.r, accent.g, accent.b, 0.20f), Skin.Sprite("glow"));
            glow.raycastTarget = false;
            glow.rectTransform.Place(0, 120, 1500, 620);
            var t = UIKit.Title("Result", screenRoot, won ? "VICTORY" : "DEFEAT", 132, accent);
            if (won) BattleAudio.Play("Result/Victory", BattleAudio.Banner);   // the title flares (a defeat has no sound yet)
            // tall enough for the font's own line (Cinzel at 132 needs about 178): a shorter box truncated the
            // whole line away, so neither title showed (9.7)
            t.rectTransform.Place(0, 120, 1500, 230);
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            var outline = t.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0, 0, 0, 0.8f);
            outline.effectDistance = new Vector2(3, -3);
            MenuKit.Divider(screenRoot, 0, 14, 640);
            string winnerLine = resultLine ?? (won ? "You win the game" : (winner ?? "?") + " wins the game");
            var w = UIKit.Label("Winner", screenRoot, winnerLine, 30, Theme.Text);
            w.rectTransform.Place(0, -34, 1200, 46);
            MenuKit.Shadowed(w);
            int wins = PlayerPrefs.GetInt("planes.wins"), losses = PlayerPrefs.GetInt("planes.losses");
            string deck = string.IsNullOrEmpty(yourDeckName) ? "" : MainMenu.DisplayName(yourDeckName) + "   ·   ";
            bool earnedAny = rewards != null && rewards.Lines.Count > 0;
            // a soft dark band behind the small lines: the victory picture is bright there (9.14)
            var recBand = UIKit.Sliced("RecordBand", screenRoot, "shadow", new Color(0, 0, 0, 0.8f));
            recBand.raycastTarget = false;
            var rec = UIKit.Label("Record", screenRoot, deck + "Your record: " + wins + (wins == 1 ? " win, " : " wins, ") + losses + (losses == 1 ? " loss" : " losses"), 22, Theme.Text);
            recBand.rectTransform.Place(0, earnedAny ? -106 : -84, Mathf.Clamp(rec.preferredWidth + 260f, 620f, 1400f), earnedAny ? 118 : 74);
            rec.rectTransform.Place(0, -84, 1400, 34);
            MenuKit.Shadowed(rec);

            // what the game earned: coins, Mastery XP, a new level. It comes up a moment after the title, with the
            // coins' sound, and leaving the screen claims it.
            if (earnedAny)
            {
                var earned = UIKit.Label("Earned", screenRoot, string.Join("     ", rewards.Lines), 26, Theme.Brass);
                earned.rectTransform.Place(0, -128, 1400, 40);
                MenuKit.Shadowed(earned);
                earned.gameObject.SetActive(false);
                Later.Do(screenRoot.gameObject, RewardsAfterTitle, () =>
                {
                    if (earned == null) return;
                    earned.gameObject.SetActive(true);
                    MenuKit.FadeIn(earned, 0.3f, 10f);
                    BattleAudio.Play("Result/Coins", BattleAudio.Ui);
                });
            }

            // a ranked game: the BP it moved and where the ladder stands now (Meta/Ranked.cs)
            float buttonsY = -200;
            var rank = rewards != null ? rewards.Rank : null;
            if (rank != null)
            {
                var emblem = RankArt.EmblemFor("RankEmblem", screenRoot, rank.StepAfter, 84);
                emblem.anchoredPosition = new Vector2(0, -196);
                var line = UIKit.Label("RankChange", screenRoot, rank.Line, 24,
                    rank.Won ? (Color)RankArt.UnrankedOrange : Theme.TextDim, TextAnchor.MiddleCenter, FontStyle.Bold);
                line.rectTransform.Place(0, -258, 1400, 36);
                MenuKit.Shadowed(line, 0.9f);
                buttonsY = -330;
            }

            var again = MenuKit.Btn("Again", screenRoot, "Play again", () => { LeaveGame(true); ResultLeft(earnedAny); }, 28, null, true);
            again.GetComponent<RectTransform>().Place(-190, buttonsY, 340, 78);
            var back = MenuKit.Btn("Back", screenRoot, "Back to menu", () => { LeaveGame(false); ResultLeft(earnedAny); }, 26);
            back.GetComponent<RectTransform>().Place(190, buttonsY, 340, 78);
            MenuKit.FadeIn(screenRoot, 0.45f, 0f);
            // the notices the game earned (a level, an achievement...) come once the result has settled: after the
            // earned line, at the top of the screen, clear of the title and the buttons
            Later.Do(screenRoot.gameObject, RewardsAfterTitle + 1.2f, FlushNotices);
        }

        /// <summary>A game's result has been shown (it shows once a game).</summary>
        bool resultShown;
        /// <summary>Notices the game earned wait here from its end until its result has settled (9.7).</summary>
        bool holdNotices;
        readonly System.Collections.Generic.List<KeyValuePair<string, Color>> heldNotices = new System.Collections.Generic.List<KeyValuePair<string, Color>>();

        /// <summary>A notice from the profile (a level, an achievement, a quest): held while a game's result settles.</summary>
        void Notify(string text, Color color)
        {
            if (holdNotices && color != Theme.Danger) { heldNotices.Add(new KeyValuePair<string, Color>(text, color)); return; }
            ShowToast(text, color);
        }

        /// <summary>The held notices show now, once each (also when the result is left early).</summary>
        void FlushNotices()
        {
            holdNotices = false;
            var list = new System.Collections.Generic.List<KeyValuePair<string, Color>>(heldNotices);
            heldNotices.Clear();
            foreach (var n in list) ShowToast(n.Key, n.Value);
        }

        /// <summary>How long after the result's title what the game earned comes up (with Result/Coins).</summary>
        const float RewardsAfterTitle = 1.2f;

        /// <summary>The result screen was left: what it earned is claimed (Result/Claim), and the way back to the
        /// menu sounds (Result/LeaveResult), after the claim when there was one.</summary>
        static void ResultLeft(bool claimed)
        {
            if (claimed) BattleAudio.Play("Result/Claim", BattleAudio.Ui);
            BattleAudio.Later("Result/LeaveResult", claimed ? 0.5f : 0f, BattleAudio.Ui);
        }

        /// <summary>The end of an AI vs AI game: who won, its log, and the next game (by itself with "keep going").</summary>
        void ShowWatchOver(JObject msg)
        {
            Watch.GamesThisRun++;
            Watch.LastLog = msg.Value<string>("log");
            Watch.LogFolder = msg.Value<string>("logFolder") ?? Watch.LogFolder;
            string winner = msg.Value<string>("winner");
            int turns = msg.Value<int?>("turns") ?? 0;
            UIKit.Clear(loadingLayer);
            var screenRoot = UIKit.Rect("WatchOver", overlayLayer).Fill();
            var shade = UIKit.Panel("Shade", screenRoot, new Color(0.01f, 0.01f, 0.04f, 0.72f));
            shade.rectTransform.Fill();
            var t = UIKit.Title("Result", screenRoot, "GAME OVER", 96, Theme.Brass);
            t.rectTransform.Place(0, 150, 1500, 130);
            var outline = t.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0, 0, 0, 0.8f);
            outline.effectDistance = new Vector2(3, -3);
            MenuKit.Divider(screenRoot, 0, 70, 640);
            var w = UIKit.Label("Winner", screenRoot, string.IsNullOrEmpty(winner) ? "A draw" : winner + " wins on turn " + turns, 32, Theme.Text);
            w.rectTransform.Place(0, 24, 1200, 46);
            MenuKit.Shadowed(w);
            string logName = string.IsNullOrEmpty(Watch.LastLog) ? "" : System.IO.Path.GetFileName(Watch.LastLog);
            var sub = UIKit.Label("Log", screenRoot, "Game " + Watch.GamesThisRun + " of this run" +
                (logName.Length > 0 ? "   ·   log saved:  " + logName : ""), 19, Theme.TextDim);
            sub.rectTransform.Place(0, -24, 1600, 30);
            MenuKit.Shadowed(sub);

            var again = MenuKit.Btn("WatchAgain", screenRoot, "Watch another", WatchAnother, 26, null, true);
            again.GetComponent<RectTransform>().Place(-380, -150, 340, 74);
            var open = MenuKit.Btn("OpenLog", screenRoot, "Open the log", () => Watch.OpenLogs(Watch.LastLog), 24);
            open.GetComponent<RectTransform>().Place(0, -150, 340, 74);
            var back = MenuKit.Btn("Back", screenRoot, "Back to menu", () => LeaveGame(false), 24);
            back.GetComponent<RectTransform>().Place(380, -150, 340, 74);

            if (Watch.AutoNext)
            {
                // keep going: the next game starts by itself unless the player stays
                float at = Time.unscaledTime + 6f;
                var count = UIKit.Label("Countdown", screenRoot, "", 22, Theme.Aether);
                count.rectTransform.Place(-120, -236, 700, 34);
                MenuKit.Shadowed(count);
                Button stay = null;
                stay = MenuKit.Btn("Stay", screenRoot, "Stay here", () =>
                {
                    at = -1;
                    count.text = "Keep going is paused for this result.";
                    if (stay != null) stay.gameObject.SetActive(false);
                }, 18);
                stay.GetComponent<RectTransform>().Place(330, -236, 180, 44);
                screenRoot.gameObject.AddComponent<Ticker>().Tick = () =>
                {
                    if (at < 0) return;
                    float left = at - Time.unscaledTime;
                    if (left <= 0) { at = -1; WatchAnother(); return; }
                    count.text = "Keep going: the next game starts in " + Mathf.CeilToInt(left) + "...";
                };
            }
            MenuKit.FadeIn(screenRoot, 0.35f, 0f);
        }

        /// <summary>Another AI vs AI game, set up like the last one.</summary>
        void WatchAnother()
        {
            LeaveGame(false);
            menu?.BeginWatch();
        }

        void LeaveGame(bool playAgain)
        {
            BattleAudio.StopAll();      // the battle's sounds end with it (a result left early stops waiting too)
            FlushNotices();             // anything the game earned is still told, once
            Watch.Active = false;
            UIKit.Clear(overlayLayer);
            UIKit.Clear(gameLayer);
            board = null;
            screen = AppScreen.Menu;
            if (menu == null) return;
            menu.Show();
            // an event's game: back to the event's window, whichever button was pressed
            string backTo = EventGame.ReturnTo;
            EventGame.ReturnTo = null;
            if (!string.IsNullOrEmpty(backTo)) { menu.ReopenEvent(backTo); return; }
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
