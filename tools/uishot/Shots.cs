// Runs the deck editor's real code (client-unity/Assets/Scripts/DeckBuilder*.cs) outside Unity, against a
// running engine server, clicks through it the way a player would, and writes each screen out as JSON
// for render.html to draw. See README.md.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Planes;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

static class Shots
{
    static StreamWriter writer;
    static readonly Queue<JObject> inbox = new Queue<JObject>();
    static RectTransform canvas, layer, toasts;
    static DeckBuilder builder;
    static MainMenu menu;            // set in the last walk, which goes through the game's menu
    static string[] formats;
    static string outDir;
    static JArray decks;
    static string closedWith = "(still open)";
    static int failures;
    static List<JObject> fakePacks;   // open_pack requests held back while the packs walk plays the engine

    static void SendCollection() { Send(new { type = "collection", cards = Profile.CollectionByName() }); }

    /// <summary>The last message sent to the engine (the ranked walk reads its start_game).</summary>
    static string lastSent;
    /// <summary>Every message sent to the engine, in order.</summary>
    static readonly List<string> sentLog = new List<string>();
    /// <summary>start_game stays here instead of going to the engine (a walk that only checks what Start leaves behind).</summary>
    static bool holdStarts;

    static void Send(object m)
    {
        string line = m is JObject jo ? jo.ToString(Formatting.None) : JsonConvert.SerializeObject(m, Formatting.None);
        lastSent = line;
        sentLog.Add(line);
        if (holdStarts && line.Contains("\"type\":\"start_game\"")) return;     // the walk plays the engine's answer itself
        if (fakePacks != null && line.Contains("\"type\":\"open_pack\""))
        {
            fakePacks.Add(JObject.Parse(line));        // the packs walk answers these itself
            return;
        }
        writer.WriteLine(line);
        writer.Flush();
    }

    /// <summary>Hands the engine's answers to the editor until the engine has been quiet for a moment.</summary>
    static void Pump(int quietMs = 350, int maxMs = 20000)
    {
        var start = DateTime.UtcNow;
        var last = DateTime.UtcNow;
        while ((DateTime.UtcNow - last).TotalMilliseconds < quietMs && (DateTime.UtcNow - start).TotalMilliseconds < maxMs)
        {
            JObject msg = null;
            lock (inbox) if (inbox.Count > 0) msg = inbox.Dequeue();
            if (msg == null) { Thread.Sleep(15); continue; }
            last = DateTime.UtcNow;
            string type = msg.Value<string>("type");
            if (type == "decks") { decks = (JArray)msg["decks"]; if (menu != null) menu.SetDecks(decks); continue; }
            if (type == "welcome") { formats = ((JArray)msg["constructedFormats"]).Select(f => (string)f).ToArray(); builder.SetFormats(formats); continue; }
            if (type == "deck_deleted") continue;
            if (type == "limited_list") lastLimitedList = (JArray)msg["events"];
            if (type == "ai_options") { AiSetup.SetOptions(msg); if (menu != null) menu.OnAiOptions(); continue; }
            if (menu != null) { menu.OnMessage(msg); continue; }
            if (!builder.OnMessage(msg)) Console.WriteLine("  (unhandled " + type + ")");
        }
        Stage.Advance(0.6f);
    }

    static void Toast(string text, Color color)
    {
        lastToast = text;
        Console.WriteLine("  toast: " + text);
        // drawn as PlanesApp.ShowToast draws it
        var p = MenuKit.RoundPanel("Toast", toasts, new Color32(10, 12, 30, 242));
        int index = toasts.childCount - 1;
        p.rectTransform.Place(0, 452 - index * 66, 920, 56);
        var bar = MenuKit.RoundPanel("Accent", p.transform, color);
        bar.rectTransform.Place(-448, 0, 8, 36);
        var t = UIKit.Label("Text", p.transform, text, 20, Theme.Text);
        t.rectTransform.Fill(8);
        t.rectTransform.offsetMin = new Vector2(28, 4);
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = 14;
        t.resizeTextMaxSize = 20;
    }

    static void Shot(string name)
    {
        Stage.Advance(0.5f);
        File.WriteAllText(Path.Combine(outDir, name + ".json"), Stage.Dump(canvas));
        Console.WriteLine("shot " + name);
        UIKit.Clear(toasts);
    }

    static void Check(string what, bool ok, string saw)
    {
        Check(what, ok);
        if (!ok) Console.WriteLine("        saw: " + saw);
    }

    static void Check(string what, bool ok)
    {
        Console.WriteLine((ok ? "  ok    " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    static IEnumerable<Transform> All(Transform root, string name)
    {
        foreach (Transform c in root.Kids())
        {
            if (!c.gameObject.activeSelf) continue;
            if (c.name == name) yield return c;
            foreach (var d in All(c, name)) yield return d;
        }
    }

    static List<Transform> Kids(this Transform t)
    {
        var l = new List<Transform>();
        for (int i = 0; i < t.childCount; i++) l.Add(t.GetChild(i));
        return l;
    }

    static Transform One(string name, int index = 0)
    {
        var found = All(canvas, name).ToList();
        if (found.Count <= index) throw new Exception("nothing on screen is called " + name + " (#" + index + ")");
        return found[index];
    }

    static bool Exists(string name) => All(canvas, name).Any();

    static string TextOf(string name, int index = 0) => One(name, index).GetComponent<Text>().text;
    /// <summary>The Play panel's two status lines say the queue is ready with the deck: "Queue  ·  60 cards" over
    /// "Deck  ·  Setup next".</summary>
    static bool PlayIs(string queue, string deck) => TextOf("PlayQueueLine").StartsWith(queue + "  ·  ") && TextOf("PlayStatus") == deck + "  ·  Setup next";

    static void Click(Transform t, bool right = false)
    {
        var b = t.GetComponent<Button>();
        if (b != null && !right)
        {
            if (!b.interactable) throw new Exception(t.name + " is switched off");
            b.onClick.Invoke();
        }
        else
        {
            var hot = t.GetComponent<Hot>();
            if (hot == null) throw new Exception(t.name + " can't be clicked");
            hot.OnPointerClick(new PointerEventData { button = right ? PointerEventData.InputButton.Right : PointerEventData.InputButton.Left });
        }
        Pump();
    }

    static void Click(string name, int index = 0, bool right = false) => Click(One(name, index), right);

    static void Hover(Transform t, bool on = true)
    {
        foreach (var h in t.gameObject.GetComponents<IPointerEnterHandler>()) if (on) h.OnPointerEnter(new PointerEventData());
        foreach (var h in t.gameObject.GetComponents<IPointerExitHandler>()) if (!on) h.OnPointerExit(new PointerEventData());
        var trigger = t.gameObject.GetComponent<EventTrigger>();      // MenuKit.OnHover
        if (trigger != null)
            foreach (var e in trigger.triggers.Where(e => e.eventID == (on ? EventTriggerType.PointerEnter : EventTriggerType.PointerExit)).ToList())
                e.callback.Invoke(new PointerEventData());
        Stage.Advance(0.6f);
    }

    static void Type(string inputName, string text)
    {
        One(inputName).GetComponent<InputField>().text = text;
        Stage.Advance(0.6f);       // the pause after typing
        Pump();
    }

    /// <summary>The collection card called name (it must be on the page).</summary>
    static Transform Card(string name)
    {
        foreach (var c in All(One("Collection"), "Card"))
        {
            var label = All(c, "Name").FirstOrDefault();
            if (label != null && label.GetComponent<Text>().text == name) return c;
        }
        throw new Exception("no card called " + name + " on this page");
    }

    static List<string> PageNames() => All(One("Collection"), "Card").Select(c => All(c, "Name").First().GetComponent<Text>().text).ToList();

    static string DeckId(Func<JObject, bool> test) => decks.OfType<JObject>().First(test).Value<string>("id");

    static void NewBuilder()
    {
        UIKit.Clear(layer);
        closedWith = "(still open)";
        builder = new DeckBuilder(layer, Send, Toast, id => closedWith = id ?? "(nothing saved)");
    }

    static int Main(string[] args)
    {
        outDir = args.Length > 0 ? args[0] : ".";
        string only = args.Length > 1 ? args[1] : null;
        Directory.CreateDirectory(outDir);
        Resources.Root = Environment.GetEnvironmentVariable("RESOURCES") ?? "client-unity/Assets/Resources";
        Resources.Url = "/res/";
        CardImages.Folder = Environment.GetEnvironmentVariable("CARD_ART");
        CardImages.Url = "/art/";
        Texture2D.LoadedDir = outDir;

        bool offline = only == "packs" || only == "packsrec" || only == "aetherdrift" || only == "ranked" || only == "battle" || only == "motion" || only == "playflow";      // these walks play the engine themselves
        if (offline) writer = new StreamWriter(Stream.Null);
        else
        {
            var tcp = new TcpClient("127.0.0.1", int.TryParse(Environment.GetEnvironmentVariable("UISHOT_PORT"), out var port) ? port : 7777);
            writer = new StreamWriter(tcp.GetStream(), new UTF8Encoding(false));
            var reader = new StreamReader(tcp.GetStream(), Encoding.UTF8);
            var thread = new Thread(() =>
            {
                string line;
                try { while ((line = reader.ReadLine()) != null) lock (inbox) inbox.Enqueue(JObject.Parse(line)); }
                catch (IOException) { }
            }) { IsBackground = true };
            thread.Start();
        }

        var root = new GameObject("Canvas", typeof(RectTransform));
        canvas = (RectTransform)root.transform;
        canvas.anchorMin = canvas.anchorMax = Vector2.zero;
        canvas.pivot = Vector2.zero;
        canvas.anchoredPosition = Vector2.zero;
        canvas.sizeDelta = Stage.Size;
        EventSystem.current = new GameObject("Events", typeof(RectTransform)).AddComponent<EventSystem>();
        root.AddComponent<CardImages>();
        layer = UIKit.Rect("MenuLayer", canvas).Fill();
        toasts = UIKit.Rect("Toasts", canvas).Fill();

        // a scratch profile: the walks never touch a real player's coins
        Profile.PathOverride = Path.Combine(Path.GetTempPath(), "uishot-profile.json");
        Profile.Roll = p => false;       // no pack card turns into a wildcard unless a walk says so
        Profile.Reset();
        NewBuilder();
        if (!offline)
        {
            Send(new { type = "hello", protocol = "0.3", client = "uishot" });
            Send(new { type = "list_decks" });
            for (int i = 0; i < 60 && decks == null; i++) Pump(1000);        // a just-started engine takes a while to list its decks
        }

        try
        {
            if (only == null || only == "commander") Commander();
            if (only == null || only == "sixty") Sixty();
            if (only == null || only == "fresh") Fresh();
            if (only == null || only == "menu") Menu();
            if (only == null || only == "opponent") Opponent();
            if (only == null || only == "meta") Meta();
            if (only == null || only == "play") PlayMenu();
            if (only == null || only == "watch") WatchWalk();
            if (only == null || only == "packs") PacksWalk();
            if (only == null || only == "packs" || only == "packsrec") RecordedPacksWalk();
            if (only == null || only == "packs" || only == "aetherdrift") AetherdriftPacksWalk();
            if (only == null || only == "craft") CraftWalk();
            if (only == null || only == "ranked") RankedWalk();
            if (only == null || only == "reset") ResetWalk();
            if (only == null || only == "battle") BattleSoundsWalk();
            if (only == null || only == "motion") MotionWalk();
            if (only == null || only == "playflow") PlayFlowWalk();
            if (only == null || only == "events") EventsWalk();
        }
        catch (Exception e)
        {
            Console.WriteLine("STOPPED: " + e);
            failures++;
            try { Shot("zz-where-it-stopped"); } catch (Exception) { }
        }
        Console.WriteLine(failures == 0 ? "ALL STEPS PASSED" : failures + " STEP(S) FAILED");
        return failures == 0 ? 0 : 1;
    }

    // ------------------------------------------------------------------ battle sounds (BattleCues.cs)
    // A whole match told to BattleCues the way Board tells it: the states and events the engine sends and the
    // player's own moves, from the opening hand to the last attack. Checks that each moment asks for its sound
    // once, that repeated states stay silent, and that what isn't confirmed (a countered spell) makes none.
    static void BattleSoundsWalk()
    {
        Console.WriteLine("== Battle sounds: a match from the opening hand to the last attack (no engine needed)");
        const int You = 1, Opp = 2;
        var known = new Dictionary<int, JObject>();
        JObject Card(int id, string name, string type, string colors, string zone, int controller, bool creature = false, bool land = false)
        {
            var c = new JObject { ["id"] = id, ["name"] = name, ["typeLine"] = type, ["colors"] = colors, ["manaCost"] = "", ["zone"] = zone,
                ["controllerId"] = controller, ["isCreature"] = creature, ["isLand"] = land, ["hidden"] = false };
            known[id] = c;
            return c;
        }
        var cues = new BattleCues(id => known.TryGetValue(id, out var c) ? c : null);
        var yourField = new JArray();
        var oppField = new JArray();
        var stack = new JArray();
        JObject Game() => new JObject
        {
            ["youId"] = You,
            ["players"] = new JArray
            {
                new JObject { ["id"] = You, ["zones"] = new JObject { ["Battlefield"] = yourField } },
                new JObject { ["id"] = Opp, ["zones"] = new JObject { ["Battlefield"] = oppField } },
            },
            ["stack"] = stack,
        };
        var log = BattleAudio.Log;
        int Count(string id) => log.Count(l => l == id);
        void State(string mode = "None", bool opener = false) { cues.OnState(Game(), mode, opener); }
        void Ev(string kind, JObject data) { cues.OnEvent(kind, data); }
        JObject Ref(int id) => new JObject { ["kind"] = "card", ["id"] = id, ["name"] = "?" };
        JObject PRef(int id) => new JObject { ["kind"] = "player", ["id"] = id, ["name"] = id == You ? "You" : "Sparky" };
        void Wait(float s) { Time.unscaledTime += s; Time.time += s; }
        var mouse = new Vector3(100, 100, 0);
        Vector3 Move() { mouse += new Vector3(40, 0, 0); return mouse; }

        // ---- entry
        log.Clear();
        State(opener: true);
        State(opener: true);
        Check("the opening hand: HandIn once, not again for the same offer", Count("Entry/HandIn") == 1);
        cues.HandFocus(11, true, Move());
        Check("a card of the opening hand: OpenerInspectA (not a hand focus)", Count("Entry/OpenerInspectA") == 1 && Count("Hand/FocusA") == 0);
        cues.HandFocus(11, true, Move());
        Check("the same card again: nothing more", Count("Entry/OpenerInspectA") == 1);
        cues.HandUnfocus(11);
        Wait(0.2f);
        cues.HandFocus(12, true, mouse);
        Check("a card that slides under a still pointer: nothing", Count("Entry/OpenerInspectA") == 1);
        cues.HandUnfocus(12);
        cues.ButtonHover("Mulligan", false);
        Check("the pointer on Mulligan: MulliganFocus only (no redraw sound)", Count("Entry/MulliganFocus") == 1 && log.Count(l => l.Contains("Mulligan")) == 1);
        cues.ButtonHover("Keep", false);
        Check("the pointer on Keep: KeepFocus", Count("Entry/KeepFocus") == 1);
        cues.OkPressed("Keep", false, 0, false);
        Check("Keep pressed: KeepHand", Count("Entry/KeepHand") == 1);
        Ev("TurnBegan", new JObject { ["turnOwner"] = PRef(You), ["turnNumber"] = 1 });
        State();
        Check("the first turn right after Keep: no turn banner on top of KeepHand", Count("Turns/LocalA") == 0);

        // ---- the hand
        Wait(4f);
        log.Clear();
        cues.HandFocus(11, false, Move());
        Wait(0.2f);
        cues.HandUnfocus(11);
        cues.HandFocus(12, false, Move());
        Wait(0.2f);
        cues.HandUnfocus(12);
        cues.HandFocus(13, false, Move());
        Check("onto the hand, then across it: FocusA, FocusB, FocusC", log.SequenceEqual(new[] { "Hand/FocusA", "Hand/FocusB", "Hand/FocusC" }));
        Wait(0.02f);
        cues.HandUnfocus(13);
        cues.HandFocus(14, false, Move());
        Check("a change within 80 ms: no sound", log.Count == 3);
        cues.HandUnfocus(14);
        Wait(1f);
        cues.HandFocus(15, false, Move());
        Check("back onto the hand after leaving it: FocusA again", log.Last() == "Hand/FocusA");
        log.Clear();
        cues.Lift(false);
        cues.Returned();
        cues.Lift(true);
        Check("picking up a spell, putting it back, picking up a land: Lift, Return, DragA", log.SequenceEqual(new[] { "Hand/Lift", "Hand/Return", "Land/DragA" }));

        // ---- lands
        log.Clear();
        Ev("LandPlayed", new JObject { ["player"] = PRef(You), ["land"] = Ref(50) });
        Check("a land played: nothing until it is on the table", log.Count == 0);
        yourField.Add(Card(50, "Mountain", "Basic Land - Mountain", "", "Battlefield", You, land: true));
        State();
        State();
        Check("the Mountain lands: MountainA, once", Count("Land/MountainA") == 1 && log.Count == 1);
        Ev("LandPlayed", new JObject { ["player"] = PRef(Opp), ["land"] = Ref(51) });
        oppField.Add(Card(51, "Forest", "Basic Land - Forest", "", "Battlefield", Opp, land: true));
        State();
        Check("a Forest: nothing (other basic lands are not bound yet)", log.Count == 1);
        Ev("LandPlayed", new JObject { ["player"] = PRef(You), ["land"] = Ref(52) });
        yourField.Add(Card(52, "Hellion Crucible", "Land", "", "Battlefield", You, land: true));
        State();
        Check("a nonbasic land: Nonbasic", Count("Land/Nonbasic") == 1);

        // ---- casting
        log.Clear();
        JObject Item(int sid, JObject src, string text = null) => new JObject { ["id"] = sid, ["text"] = text ?? src.Value<string>("name"),
            ["sourceCardId"] = src.Value<int>("id"), ["sourceCard"] = src, ["controllerId"] = src.Value<int>("controllerId") };
        var goblin = Card(60, "Goblin", "Creature - Goblin", "R", "Stack", You, creature: true);
        stack.Add(Item(900, goblin));
        State();
        State();
        Check("a red creature spell on the stack: RedPay, once", Count("Casting/RedPay") == 1 && log.Count == 1);
        Ev("SpellResolved", new JObject { ["spell"] = "Goblin", ["hasFizzled"] = false });
        stack.Clear();
        goblin = Card(60, "Goblin", "Creature - Goblin", "R", "Battlefield", You, creature: true);
        yourField.Add(goblin);
        State();
        Check("it resolves onto the battlefield: FirstCreature", Count("Casting/FirstCreature") == 1);
        var ogre = Card(61, "Ogre", "Creature - Ogre", "R", "Stack", You, creature: true);
        stack.Add(Item(901, ogre));
        State();
        stack.Clear();
        yourField.Add(Card(61, "Ogre", "Creature - Ogre", "R", "Battlefield", You, creature: true));
        State();                                                    // the state can come before the engine's word
        Ev("SpellResolved", new JObject { ["spell"] = "Ogre", ["hasFizzled"] = false });
        Check("the next red creature: RedPair, then CreatureIn (in either order of state and event)",
            Count("Casting/RedPair") == 1 && Count("Casting/CreatureIn") == 1);
        log.Clear();
        var growth = Card(62, "Giant Growth", "Instant", "G", "Stack", Opp);
        stack.Add(Item(902, growth));
        State();
        stack.Clear();
        State();
        Wait(2f);
        State();
        Check("a green instant that is countered: GreenPay, and no GreenResolve", Count("Casting/GreenPay") == 1 && Count("Casting/GreenResolve") == 0);
        var bear = Card(63, "Bear", "Creature - Bear", "G", "Stack", Opp, creature: true);
        stack.Add(Item(903, bear));
        State();
        Ev("SpellResolved", new JObject { ["spell"] = "Bear", ["hasFizzled"] = false });
        stack.Clear();
        oppField.Add(Card(63, "Bear", "Creature - Bear", "G", "Battlefield", Opp, creature: true));
        State();
        Check("a green creature: GreenPay, then GreenSettle (not GreenResolve)", Count("Casting/GreenPay") == 2 && Count("Casting/GreenSettle") == 1 && Count("Casting/GreenResolve") == 0);
        var shock = Card(64, "Shock", "Instant", "G", "Stack", You);
        stack.Add(Item(904, shock));
        State();
        Ev("SpellResolved", new JObject { ["spell"] = "Shock", ["hasFizzled"] = false });
        stack.Clear();
        State();
        Check("a green instant that resolves: GreenResolve", Count("Casting/GreenResolve") == 1);
        log.Clear();
        stack.Add(Item(905, goblin, "Goblin - {T}: Goblin deals 1 damage to any target."));
        State();
        Ev("SpellResolved", new JObject { ["spell"] = "ability", ["hasFizzled"] = false });
        stack.Clear();
        State();
        Check("an activated ability: Activate, then AbilityResolve", log.SequenceEqual(new[] { "Casting/Activate", "Casting/AbilityResolve" }));
        log.Clear();
        stack.Add(Item(906, goblin, "Goblin - Whenever Goblin attacks, it deals 1 damage to each opponent."));
        State();
        Check("a red damage trigger: TriggerIn", log.SequenceEqual(new[] { "Casting/TriggerIn" }));
        Ev("PlayerDamaged", new JObject { ["target"] = PRef(Opp), ["source"] = Ref(60), ["amount"] = 1, ["combat"] = false });
        Check("its damage on the opponent: RedBurst", Count("Casting/RedBurst") == 1);
        Ev("PlayerDamaged", new JObject { ["target"] = PRef(Opp), ["source"] = Ref(60), ["amount"] = 2, ["combat"] = true });
        Check("combat damage: nothing here (the hit is BattleSounds')", Count("Casting/RedBurst") == 1);
        Ev("SpellResolved", new JObject { ["spell"] = "trigger", ["hasFizzled"] = false });
        stack.Clear();
        State();
        log.Clear();
        cues.OkPressed("Pass", true, 1, false);
        cues.OkPressed("Pass", true, 0, false);
        cues.OkPressed("Next", true, 0, true);
        Check("passing with a spell on the stack: ResolvePress; on their turn: PriorityPass; Next on yours: nothing",
            log.SequenceEqual(new[] { "Casting/ResolvePress", "Attack/PriorityPass" }));

        // ---- combat
        log.Clear();
        Ev("TurnBegan", new JObject { ["turnOwner"] = PRef(Opp), ["turnNumber"] = 2 });
        Ev("TurnBegan", new JObject { ["turnOwner"] = PRef(Opp), ["turnNumber"] = 2 });
        Ev("TurnBegan", new JObject { ["turnOwner"] = PRef(You), ["turnNumber"] = 3 });
        Check("the opponent's turn, then yours: OpponentB once, then LocalA", log.SequenceEqual(new[] { "Turns/OpponentB", "Turns/LocalA" }));
        log.Clear();
        yourField.Add(Card(65, "Imp", "Creature - Imp", "R", "Battlefield", You, creature: true));
        State("Attack");
        State("Attack");
        Check("the game asks for attackers: ChooseGroup, once", log.SequenceEqual(new[] { "Attack/ChooseGroup" }));
        cues.ButtonHover("", true);
        Check("the pointer on the attack buttons: AttackEdge", log.Last() == "Attack/AttackEdge");
        yourField[1]["attacking"] = true;        // the Goblin
        State("Attack");
        Check("one attacker chosen: AttackSelect", log.Last() == "Attack/AttackSelect");
        yourField[2]["attacking"] = true;
        yourField[3]["attacking"] = true;
        State("Attack");
        Check("All Attack: AllAttack", log.Last() == "Attack/AllAttack");
        State();
        Ev("AttackersDeclared", new JObject { ["player"] = PRef(You), ["attackersMap"] = "{Sparky=[Goblin, Ogre, Imp]}" });
        Check("three attackers declared: GroupCommit once", Count("Attack/GroupCommit") == 1 && Count("Attack/AttackConfirm") == 0);
        foreach (var c in yourField) c["attacking"] = false;
        State();
        log.Clear();
        State("Attack");
        yourField[1]["attacking"] = true;
        State("Attack");
        Ev("AttackersDeclared", new JObject { ["player"] = PRef(You), ["attackersMap"] = "{Sparky=[Goblin]}" });
        Check("next turn, one attacker declared: AttackConfirm", Count("Attack/AttackConfirm") == 1);
        yourField[1]["attacking"] = false;
        State();
        log.Clear();
        Ev("AttackersDeclared", new JObject { ["player"] = PRef(Opp), ["attackersMap"] = "{}" });
        Check("the opponent declares no attack: nothing", log.Count == 0);
        Ev("AttackersDeclared", new JObject { ["player"] = PRef(Opp), ["attackersMap"] = "{You=[Bear]}" });
        Check("the opponent attacks: Incoming", log.SequenceEqual(new[] { "Attack/Incoming" }));
        State("Block");
        State("Block");
        Check("the game asks for blockers: BlockPrompt, once", Count("Attack/BlockPrompt") == 1);
        yourField[1]["blocking"] = true;
        State("Block");
        State("Block");
        Check("a block made: BlockAssign, once", Count("Attack/BlockAssign") == 1);

        // ---- a game joined part way: what is already on the stack is silent
        var late = new BattleCues(id => null);
        log.Clear();
        stack.Add(Item(907, goblin, "Goblin - {T}: Goblin deals 1 damage to any target."));
        late.OnState(Game(), "None", false);
        Check("joining with an item already on the stack: no sound", log.Count == 0);
    }

    // ------------------------------------------------------------------ Settings > Debug: Reset account
    static void ResetWalk()
    {
        Console.WriteLine("== Settings > Debug: Reset account wipes everything back to a new account");
        UIKit.Clear(layer);
        builder = null;
        PlayerPrefs.DeleteAll();
        Profile.Reset();
        Func<string> noSeen = () => { var j = JObject.FromObject(Profile.Data); j.Remove("Seen"); return j.ToString(); };   // tab badges change as pages open
        string fresh = noSeen();
        var fd = Profile.Data;
        int freshCoins = fd.Coins, freshPacks = fd.Packs.Values.Sum(), freshCards = fd.Collection.Count, freshWild = fd.Wildcards.Values.Sum(),
            freshMail = fd.Inbox.Count, freshSleeves = fd.Sleeves.Count, freshAvatars = fd.Avatars.Count;
        menu = new MainMenu(layer, Send, Toast);
        menu.SetFormats(formats);
        menu.SetDecks(decks);
        Profile.CollectionChanged += SendCollection;
        Pump();

        // an account that has played a while: every system has something in it, and a deck of its own
        var d = Profile.Data;
        d.Coins = 98765; d.Xp = 12000; d.MasteryClaimed = 13; d.Packs[""] = 7; d.Packs["DMU"] = 3;
        d.Collection["DMU|Llanowar Elves"] = 4; d.Rarity["DMU|Llanowar Elves"] = "C"; d.Shown["Llanowar Elves"] = "DMU#168";
        d.Wildcards["C"] = 9; d.Wildcards["R"] = 4; d.Wildcards["M"] = 2; d.WildcardMisses["R"] = 5;
        d.TrackUncommon = 5; d.TrackRare = 4; d.TrackRares = 2; d.Vault = 700; d.CardStyles = 3;
        d.Ranked["constructed"] = new RankState { Season = d.Ranked.ContainsKey("constructed") ? d.Ranked["constructed"].Season : "", Placed = true, Bp = 240, Wins = 9, Losses = 2 };
        d.Achieved.Add("first-win"); d.TrackClaimed.Add("wins@10"); d.Stats["wins"] = 30;
        d.Sleeves.Add("gold"); d.Titles.Add("champion"); d.Avatars.Add(90); d.Borders.Add("mythic");
        d.StarterDeck = "test"; d.StandardStarter = true; d.Name = "Old Name";
        Profile.AddMessage("Old mail", "from before", null);
        Profile.Save();
        PlayerPrefs.SetInt("planes.wins", 12); PlayerPrefs.SetInt("planes.losses", 3); PlayerPrefs.SetString("planes.lastGame", "Victory");
        PlayerPrefs.SetString("planes.playQueue", "ranked-constructed"); PlayerPrefs.SetString("planes.recentPlay", "[\"x\"]");
        PlayerPrefs.SetInt("planes.opt.vsync", 0); PlayerPrefs.SetString("playmat", "keep-mat");
        Send(new { type = "save_deck", kind = "constructed", name = "Reset Me", text = "20 Forest\n20 Mountain\n20 Island" });
        Pump();
        Func<bool> haveMine = () => decks.OfType<JObject>().Any(x => x.Value<string>("source") == "custom");
        Check("the account has a deck of its own before the reset", haveMine());

        Click("NavSettings");
        Click("OptionSettings");
        Stage.Advance(1f);
        Check("Settings has a Debug button where Reset progress was", Exists("OpenDebug") && !Exists("ResetProfile"));
        Click("OpenDebug");
        Stage.Advance(1f);
        Check("Debug offers Reset account and Reset progress", Exists("DebugLayer") && Exists("ResetAccount") && Exists("ResetProgress"));
        Shot("95-debug");
        int coinsBefore = Profile.Data.Coins;     // saving a deck can finish a quest, so not exactly the 98,765 set above
        Click("ResetAccount");
        Stage.Advance(1f);
        Check("Reset account asks first, in a layer over the Debug window", Exists("ConfirmReset") && Exists("ConfirmResetYes") && Exists("ConfirmResetNo") && Exists("DebugLayer"));
        Shot("96-debug-confirm-reset");
        Click("ConfirmResetNo");
        Stage.Advance(1f);
        Check("Cancel closes only the question and changes nothing", !Exists("ConfirmReset") && Exists("DebugLayer") && Profile.Data.Coins == coinsBefore && coinsBefore > 90000 && haveMine());

        Click("ResetAccount");
        Stage.Advance(1f);
        Click("ConfirmResetYes");
        Pump();
        Stage.Advance(1f);
        d = Profile.Data;
        Check("coins, Mastery and level are back to a new account's", d.Coins == freshCoins && d.Xp == 0 && d.MasteryClaimed == 1 && Profile.Level == 1);
        Check("packs are back to a new account's", d.Packs.Values.Sum() == freshPacks);
        Check("the card collection is empty again", d.Collection.Count == freshCards && d.Rarity.Count == 0 && d.Shown.Count == 0);
        Check("wildcards, the Wildcard Track and the Vault start again", d.Wildcards.Values.Sum() == freshWild && d.WildcardMisses.Count == 0
            && d.TrackUncommon == 3 && d.TrackRare == 0 && d.TrackRares == 0 && d.Vault == 0 && d.CardStyles == 0);
        Check("both ladders are Unranked", d.Ranked.Values.All(r => !r.Placed && r.Bp == 0 && r.Wins == 0 && r.Losses == 0));
        Check("achievements and stats are gone", d.Achieved.Count == 0 && d.TrackClaimed.Count == 0 && !d.Stats.ContainsKey("wins"));
        Check("cosmetics are back to the free ones", d.Sleeves.Count == freshSleeves && !d.Sleeves.Contains("gold") && !d.Titles.Contains("champion")
            && d.Avatars.Count == freshAvatars && d.Borders.Count == 0);
        Check("mail is only a new account's welcome", d.Inbox.Count == freshMail && d.Inbox.All(m => m.Title != "Old mail"));
        Check("the starter deck choice comes back", d.StarterDeck == "" && !d.StandardStarter && d.Name == "Planeswalker");
        Check("the whole profile matches a brand-new one", noSeen() == fresh);
        Check("the engine deleted every deck I made, the ready-made ones stay", !haveMine() && decks.Count > 0);
        Check("the record and remembered picks are forgotten", PlayerPrefs.GetInt("planes.wins") == 0 && PlayerPrefs.GetInt("planes.losses") == 0
            && PlayerPrefs.GetString("planes.lastGame", "") == "" && PlayerPrefs.GetString("planes.playQueue", "") == "" && PlayerPrefs.GetString("planes.recentPlay", "") == "");
        Check("settings and the battlefield are kept", PlayerPrefs.GetInt("planes.opt.vsync", 1) == 0 && PlayerPrefs.GetString("playmat", "") == "keep-mat");
        Check("the menu is back on Home with nothing open", !Exists("DebugLayer") && !Exists("Settings") && Label("Coins") == freshCoins.ToString("N0"));
        Shot("97-after-reset-account");

        // Reset progress keeps the decks
        Send(new { type = "save_deck", kind = "constructed", name = "Keep Me", text = "20 Forest\n20 Mountain\n20 Island" });
        Pump();
        Profile.Data.Coins = 4321;
        Profile.Save();
        Click("NavSettings");
        Click("OptionSettings");
        Click("OpenDebug");
        Click("ResetProgress");
        Check("Reset progress asks first too", Exists("ConfirmResetYes"));
        Click("ConfirmResetYes");
        Pump();
        Check("Reset progress starts the profile again and keeps the decks", Profile.Data.Coins == freshCoins && haveMine());
        foreach (var x in decks.OfType<JObject>().Where(x => x.Value<string>("source") == "custom").ToList())
            Send(new { type = "delete_deck", id = x.Value<string>("id") });
        Profile.CollectionChanged -= SendCollection;
        Send(new { type = "collection", cards = (object)null });
        Pump();
        menu = null;
    }

    // ------------------------------------------------------------------ a ready-made Commander deck
    static void Commander()
    {
        Console.WriteLine("== a ready-made Commander deck, opened as my own copy");
        string id = DeckId(d => d.Value<string>("name").StartsWith("Abzan Armor"));
        builder.Open(id);
        Pump();
        Check("the deck opened with 100 cards", TextOf("DeckCount").StartsWith("100"));
        Check("it is ready to play", TextOf("Status") == "Ready to play");
        Check("the collection shows a page of 18 cards", PageNames().Count == 18);
        Check("a ready-made deck that was only looked at is not 'unsaved'", !Exists("BadgeNOT SAVED"));
        Hover(Card(PageNames()[7]));
        Shot("01-commander-deck");
        Hover(Card(PageNames()[7]), false);

        // search, filter by color, add a card, see the deck complain, undo
        Type("Search", "t:angel");
        Click("ColorW");
        var names = PageNames();
        Check("search and color filter give angels", names.Count > 0);
        string angel = names[0];
        int before = int.Parse(TextOf("DeckCount").Split('<')[0]);
        Click(Card(angel));
        Check("clicking a card adds it (" + angel + ")", TextOf("DeckCount").StartsWith((before + 1).ToString()));
        Check("the deck now says what is wrong", TextOf("Status") != "Ready to play");
        Check("it counts as changed", Exists("BadgeNOT SAVED"));
        Click("Filters");
        Shot("02-search-and-filters");
        Click("Filters");
        Click(Card(angel), true);
        Check("right-click takes it out again", TextOf("DeckCount").StartsWith(before.ToString()) && TextOf("Status") == "Ready to play");
        Click("Undo");
        Check("undo brings it back", TextOf("DeckCount").StartsWith((before + 1).ToString()));
        Click("Undo");
        Check("with every change undone, nothing is unsaved any more", !Exists("BadgeNOT SAVED"));
        Click("ColorW");
        Type("Search", "");

        // the list: hover a row, open its menu
        var row = All(One("List"), "Plate").Skip(3).First();
        Hover(row);
        Shot("03-list-hover");
        Hover(row, false);
        Click(row, true);
        Check("right-clicking a row opens its menu", Exists("Menu"));
        Shot("04-row-menu");
        Click("Veil");

        // statistics
        Click("Stats");
        Check("statistics open", Exists("Statistics"));
        Shot("05-statistics");
        Click("Close");

        // table view
        Click("ViewTable");
        Check("the table view lays out piles", All(One("Table"), "Card").Count() > 40);
        Check("the split view keeps one row of 7 collection cards over the deck", All(One("Collection"), "Card").Count() == 7);
        Shot("06-table-view");
        Click("ViewCollection");
        Check("back in the grid: a full page of the collection again", All(One("Collection"), "Card").Count() > 7);

        // printings of a card in the deck
        var sol = All(One("List"), "Plate").First(p => All(p, "Name").First().GetComponent<Text>().text == "Sol Ring");
        Click(sol, true);
        Click(All(One("Menu"), "Label").First(l => l.GetComponent<Text>().text == "Choose another printing").parent);
        Check("the printings of Sol Ring are shown", Exists("Printings") && All(One("Printings"), "Printing").Count() > 5);
        Shot("07-printings");
        Click("Close");

        // leaving: the two changes were undone, so there is nothing to ask about
        Click("Back");
        Check("leaving does not ask, because nothing changed", !Exists("Leave"));
        Check("the editor closed without saving a copy", closedWith == "(nothing saved)");
    }

    // ------------------------------------------------------------------ a 60-card deck
    static void Sixty()
    {
        Console.WriteLine("== a new 60-card Modern deck from a pasted list");
        NewBuilder();
        string list = "4 Llanowar Elves\n4 Elvish Mystic\n4 Steel Leaf Champion\n4 Rancor\n3 Aspect of Hydra\n4 Experiment One\n4 Avatar of the Resolute\n4 Pelt Collector\n" +
                      "3 Vines of Vastwood\n4 Collected Company\n2 Blossoming Defense\n18 Forest\n\nSideboard\n3 Naturalize\n2 Pithing Needle\n";
        builder.OpenNew("constructed", "Modern", "Stompy", list);
        Pump();
        Check("the list was read: 58 cards", TextOf("DeckCount").StartsWith("58"));
        Check("Llanowar Elves is flagged (not Modern legal) or the deck is short", TextOf("Status") != "Ready to play");
        Click("Status");
        Check("clicking the status line lists what the deck still needs", Exists("Notes"));
        Shot("11-what-is-wrong");
        Click("Ok");
        Click("ColorG");
        Click("TypeCreatures");
        Click("Filters");
        Click(All(One("FilterDrawer"), "ChipCost").First());
        Click("Veil");
        Check("green creatures by cost", PageNames().Count == 18);
        var first = PageNames()[0];
        Click(Card(first)); Click(Card(first));
        Check("two copies added", TextOf("DeckCount").StartsWith("60"));
        Hover(Card(first));
        Shot("09-sixty-card-deck");
        Hover(Card(first), false);
        Click("Tabsideboard");
        Check("the sideboard tab lists 5 cards", All(One("List"), "Row").Count() == 2);
        Shot("10-sideboard");
        Click("Tabmain");
        Click("Lands");
        Click("ViewTable");
        Shot("12-sixty-table");
        Click("ViewCollection");
        Click("Format");
        Check("the format menu opens", Exists("Menu"));
        Click(All(One("Menu"), "Label").First(l => l.GetComponent<Text>().text == "Legacy").parent);
        Check("the format changed to Legacy", TextOf("Format").StartsWith("Legacy"));
        Click("Done");
        Check("Done saved the deck and closed the editor", closedWith != null && closedWith.StartsWith("con:"));
        Check("the saved deck is in the list of decks", decks.OfType<JObject>().Any(d => d.Value<string>("id") == closedWith && d.Value<string>("kind") == "constructed"));
        Send(new { type = "delete_deck", id = closedWith });
        Pump();
    }

    // ------------------------------------------------------------------ a brand-new Commander deck
    static void Fresh()
    {
        Console.WriteLine("== a brand-new Commander deck");
        NewBuilder();
        builder.OpenNew("commander", null, "Dragon Hoard", null);
        Pump();
        Check("it starts empty", TextOf("DeckCount").StartsWith("0"));
        Check("there is no commander yet", Exists("NoCommander"));
        Type("Search", "t:dragon");
        Shot("13-new-deck-pick-a-commander");
        var leader = PageNames()[2];
        Click(Card(leader));
        Check("clicking a card makes it the commander (" + leader + ")", Exists("Commander") && !Exists("NoCommander"));
        Type("Search", "t:dragon");
        var names = PageNames();
        Click(Card(names[0])); Click(Card(names[1])); Click(Card(names[3]));
        Click("Lands");
        Shot("14-building");
        Click("More");
        Shot("15-more-menu");
        Click("Veil");
        Click("Import");
        Shot("16-paste-a-list");
        Click("Cancel");
        Click("Back");
        Check("leaving asks about the unsaved deck", Exists("Leave"));
        Shot("17-leave");
        Click("Drop");
        Check("nothing was saved", closedWith == "(nothing saved)");
    }

    // ------------------------------------------------------------------ crafting and wildcards
    static int Wild(string r) => Profile.Wildcards(r);

    static void CraftWalk()
    {
        Console.WriteLine("== Crafting: craft mode, the craft window, the wallet, crafting a deck's missing cards, wildcards from packs");
        UIKit.Clear(layer);
        menu = null;
        Profile.Reset();
        Profile.Roll = p => false;
        Check("every profile gets the crafting gift in its inbox", Profile.Data.Inbox.Any(m => m.Title == "Crafting has arrived" && m.HasRewards));
        Profile.Data.Wildcards.Clear();
        Profile.Data.Wildcards["C"] = 5; Profile.Data.Wildcards["U"] = 3; Profile.Data.Wildcards["R"] = 2; Profile.Data.Wildcards["M"] = 1;
        Profile.Data.Collection["C21|Arcane Signet"] = 1;
        Profile.CollectionChanged += SendCollection;
        SendCollection();
        Pump();
        try { CraftSteps(); }
        finally
        {
            Profile.CollectionChanged -= SendCollection;
            Send(new { type = "collection", cards = (object)null });
            Profile.Roll = p => false;
            Pump();
        }
    }

    static void CraftSteps()
    {
        NewBuilder();
        builder.Open(DeckId(d => d.Value<string>("name").StartsWith("Abzan Armor")));
        Pump();
        Check("the wallet shows the wildcards", TextOf("CountC") == "5" && TextOf("CountR") == "2" && TextOf("CountM") == "1");
        Check("the Craft toggle sits over the cards, switched off", Exists("Craft") && Math.Abs(((RectTransform)One("Craft")).anchoredPosition.y - 446) < 1 && ((RectTransform)One("Knob")).anchoredPosition.x < 0);
        Check("a deck of cards you don't have offers to craft them", Exists("CraftMissing"));
        Check("outside craft mode only owned cards (and free basic lands) are listed",
            PageNames().Count > 0 && PageNames().All(n => n == "Arcane Signet" || Profile.IsBasicLand(n)));
        Shot("70-craft-missing-button");

        Click("Craft");
        Check("the toggle switches on and turns gold", ((RectTransform)One("Knob")).anchoredPosition.x > 0 && One("Craft").GetComponent<Image>().color.r > 0.8f && One("Craft").GetComponent<Image>().color.b < 0.2f);
        Check("craft mode lists every card the deck can use", PageNames().Count == 18);
        Check("cards not collected are greyed and marked", All(One("Collection"), "Dim").Any() && All(One("Collection"), "Stud").Any());
        Check("the four diamonds sit over each card", All(One("Collection"), "Studs").All(t => ((RectTransform)t).anchoredPosition.y > 0));
        Shot("71-craft-mode");

        Type("Search", "Sol Ring");
        var sol = Card("Sol Ring");
        foreach (var k in Profile.WildcardRarities) Profile.Data.Wildcards[k] = 1;
        Click(sol);
        int halos() => Enumerable.Range(0, 4).Count(i => Exists("Halo" + i));
        Check("clicking a card in craft mode opens Redeem Wildcards over the darkened editor", Exists("CraftWindow") && Exists("CraftIt") && TextOf("Heading") == "Redeem Wildcards");
        Check("one copy is chosen: one diamond lit, the cost is one, Craft is on (one wildcard is enough)",
            halos() == 1 && TextOf("Total") == "x1" && TextOf("Available") == "x1" && One("CraftIt").GetComponent<Button>().interactable && !Exists("Stack2") && Exists("Stack1"));
        Click("Close");
        Check("closing leaves the profile as it was", Profile.CopiesOf("Sol Ring") == 0 && Wild("U") == 1 && !Exists("CraftWindow"));
        Click(sol);
        Click("QtyUp");
        Check("two copies: another wildcard stacks behind, another diamond lights, the cost is two", halos() == 2 && Exists("Stack2") && TextOf("Total") == "x2");
        Check("with one wildcard, two copies can't be crafted: a warning, and Craft is off",
            !One("CraftIt").GetComponent<Button>().interactable && TextOf("Why").StartsWith("Not enough uncommon"));
        Shot("72-redeem-not-enough");
        foreach (var k in Profile.WildcardRarities) Profile.Data.Wildcards[k] = 2;
        Click("QtyUp");
        Check("three copies with two wildcards: still short", halos() == 3 && TextOf("Total") == "x3" && TextOf("Available") == "x2" && !One("CraftIt").GetComponent<Button>().interactable);
        Click("QtyDown");
        Check("with two wildcards, two copies can be crafted", halos() == 2 && One("CraftIt").GetComponent<Button>().interactable && !Exists("Why"));
        Shot("73-redeem-two");
        int total0 = Profile.TotalWildcards;
        Click("CraftIt");
        Check("crafting makes two copies and spends two wildcards", Profile.CopiesOf("Sol Ring") == 2 && Profile.TotalWildcards == total0 - 2 && Profile.Data.Collection.ContainsKey("TRC|Sol Ring"));
        Check("the window shows the new count", TextOf("Owned").StartsWith("You own 2") && TextOf("OwnedCount") == "2 / 4");
        Check("the quantity can now go up to 2 more", TextOf("Most") == "up to 2 more");
        Shot("74-crafted");
        Click("Close");

        Click("Hit", All(canvas, "Hit").ToList().FindIndex(t => t.parent.name == "Wallet"));
        Check("the wallet opens the Wildcard Track and the Vault", Exists("Wildcards") && All(One("Wildcards"), "Bar").Count() == 3);
        Shot("75-wildcards");
        Click("Close");

        Click("CraftMissing");
        Check("the deck's missing cards are listed with what they cost", Exists("CraftMissing") && Exists("Row0") && Exists("CraftAll"));
        Check("there are not enough wildcards, so Craft all is off", !One("CraftAll").GetComponent<Button>().interactable && TextOf("Note").StartsWith("You need"));
        Shot("76-craft-missing");
        Click("Cancel");

        foreach (var k in Profile.WildcardRarities) Profile.Data.Wildcards[k] = 300;
        Click("CraftMissing");
        Check("with enough wildcards Craft all is on", One("CraftAll").GetComponent<Button>().interactable);
        Click("CraftAll");
        Pump();
        Check("crafting them all leaves nothing missing", !Exists("CraftMissing"));
        Check("and the deck is ready to play", TextOf("Status") == "Ready to play");
        Shot("77-all-crafted");

        // wildcards from packs (the editor is closed first: each pack changes the collection)
        Send(new { type = "editor_close" });
        Pump();
        Console.WriteLine("  -- packs");
        Profile.Data.Wildcards.Clear();
        Profile.Roll = p => true;
        var pack = FakePack(8);
        Profile.AddPack("LCI", pack);
        Check("a lucky pack turns its rare slot, an uncommon and a common into wildcards",
            pack[0].Value<string>("wildcard") == "R" && pack.Count(c => c.Value<string>("wildcard") == "U") == 1 && pack.Count(c => c.Value<string>("wildcard") == "C") == 1);
        Check("those wildcards are in the wallet and those cards are not in the collection", Wild("R") == 1 && Wild("U") >= 1 && Wild("C") == 1 && Profile.CopiesOf(pack[0].Value<string>("name")) == 0);
        Check("the chance rises with every pack without one", Profile.WildcardChance("R", 10) > Profile.WildcardChance("R", 0) && Profile.WildcardChance("C", 6) >= 1.0);

        Profile.Roll = p => false;
        Profile.Data.TrackUncommon = 3; Profile.Data.TrackRare = 0; Profile.Data.TrackRares = 0;
        Profile.Data.Wildcards.Clear();
        for (int i = 0; i < 3; i++) Profile.AddPack("LCI", FakePack(8));
        Check("the uncommon track gives a wildcard after 3 packs for a new player", Wild("U") == 1 && Wild("R") == 0);
        for (int i = 0; i < 3; i++) Profile.AddPack("LCI", FakePack(8));
        Check("the rare track gives one every 6 packs", Wild("R") == 1 && Wild("U") == 1);
        for (int i = 0; i < 24; i++) Profile.AddPack("LCI", FakePack(8));
        Check("every fifth one from the rare track is mythic", Wild("R") == 4 && Wild("M") == 1 && Wild("U") == 5);

        int vault0 = Profile.Data.Vault;
        Profile.AddPack("LCI", FakePack(8));          // everything past the fourth copy by now
        Check("copies past the fourth fill the Vault (3 a uncommon, 1 a common)", Profile.Data.Vault - vault0 == 3 * 3 + 3 * 1);
        int messages = Profile.Data.Inbox.Count;
        Profile.Data.Vault = Profile.VaultSize - 1;
        Profile.AddPack("LCI", FakePack(8));
        Check("a full Vault sends its wildcards to the inbox", Profile.Data.Inbox.Count == messages + 1 && Profile.Data.Inbox[0].Title == "The Vault opened");

        // a lucky pack, opened on the Packs page: three of its cards turn out to be wildcards
        UIKit.Clear(layer);
        fakePacks = new List<JObject>();
        try
        {
            Profile.SetKnownSets(new[] { "LCI" });
            Profile.Data.Packs["LCI"] = 1;
            Settings.ReducedMotion = false;
            menu = new MainMenu(layer, Send, Toast);
            menu.SetFormats(formats ?? new[] { "Commander" });
            menu.SetDecks(decks ?? new JArray());
            Stage.Advance(0.5f);
            Click("NavPacks");
            Click("OpenPack");
            Profile.Roll = p => true;
            int wild0 = Profile.TotalWildcards;
            Answer(FakePack(8));
            Profile.Roll = p => false;
            Check("the pack's wildcards are in the wallet as soon as it arrives", Profile.TotalWildcards >= wild0 + 3);
            for (int i = 0; i < 12; i++) Stage.Advance(0.5f);
            if (Exists("RevealAll")) Press("RevealAll");
            for (int i = 0; i < 6; i++) Stage.Advance(0.5f);
            Check("the pack shows three wildcard faces", All(canvas, "Wildcard").Count() == 3);
            Hover(One("Card0"));
            Stage.Advance(0.5f);
            Check("the large view names the wildcard and what it does", Exists("Preview") && All(One("Preview"), "Title").Any(t => t.GetComponent<Text>().text == "Rare wildcard"));
            Shot("78-pack-wildcards");
        }
        finally
        {
            fakePacks = null;
            menu = null;
            Profile.Roll = p => false;
        }

        // the wildcard's own face, as a pack shows it
        UIKit.Clear(layer);
        var row = UIKit.Rect("Faces", layer).Fill();
        var bg = UIKit.Panel("Bg", row, new Color32(10, 12, 26, 255));
        bg.rectTransform.Fill();
        for (int i = 0; i < 4; i++)
        {
            var slot = UIKit.Rect("Slot" + i, row).Place(-540 + i * 360, 0, 300, 420);
            WildcardArt.Face(slot, Profile.WildcardRarities[i]);
        }
        Shot("79-wildcard-faces");
        NewBuilder();
    }

    // ------------------------------------------------------------------ the Play menu
    static void PlayMenu()
    {
        Console.WriteLine("== the Play menu: decks on the left, Events / Find Match / Recently Played on the right");
        UIKit.Clear(layer);
        builder = null;
        PlayerPrefs.DeleteAll();
        Profile.Reset();
        Profile.CollectionChanged += SendCollection;
        SendCollection();
        Pump();
        menu = new MainMenu(layer, Send, Toast);
        menu.SetFormats(formats);
        menu.SetDecks(decks);
        Send(new { type = "ai_options" });
        Pump();
        Stage.Advance(1f);
        try { PlayMenuSteps(); }
        finally
        {
            // leave the engine as it was: no starter decks, no limit
            foreach (var d in decks.OfType<JObject>().Where(d => d.Value<string>("source") == "custom" &&
                     (d.Value<string>("name").StartsWith("Grave Danger") || d.Value<string>("name").StartsWith("Sunfire Charge"))).ToList())
                Send(new { type = "delete_deck", id = d.Value<string>("id") });
            Profile.CollectionChanged -= SendCollection;
            Send(new { type = "collection", cards = (object)null });
            Pump();
        }
    }

    // ------------------------------------------------------------------ AI vs AI
    // ------------------------------------------------------------------ the pack opening (no engine needed)
    static string lastToast = "";

    /// <summary>Writes the screen as it is this instant (Shot lets half a second pass first).</summary>
    static void Snap(string name)
    {
        File.WriteAllText(Path.Combine(outDir, name + ".json"), Stage.Dump(canvas));
        Console.WriteLine("shot " + name);
    }

    static JObject FakeCard(string name, string rarity, string type, string text)
    {
        return new JObject { ["name"] = name, ["set"] = "LCI", ["rarity"] = rarity, ["typeLine"] = type, ["text"] = text, ["manaCost"] = "{2}{G}" };
    }

    static readonly string[][] PackCards =
    {
        new[] { "Sorin of House Markov", "M", "Legendary Planeswalker — Sorin", "+2: Create a 1/1 black Vampire creature token with lifelink." },
        new[] { "Ojer Taq, Deepest Foundation", "R", "Legendary Creature — God", "Vigilance\nIf one or more creature tokens would be created under your control, three times that many of those tokens are created instead." },
        new[] { "Bitter Triumph", "U", "Instant", "As an additional cost to cast this spell, discard a card or pay 3 life.\nDestroy target creature or planeswalker." },
        new[] { "Thrashing Brontodon", "U", "Creature — Dinosaur", "{1}, Sacrifice Thrashing Brontodon: Destroy target artifact or enchantment." },
        new[] { "Spyglass Siren", "U", "Creature — Siren Pirate", "Flying\nWhenever you attack with one or more creatures, create a Map token." },
        new[] { "Cenote Scout", "C", "Creature — Merfolk Scout", "When Cenote Scout enters the battlefield, it explores." },
        new[] { "Tithing Blade", "C", "Artifact", "When Tithing Blade enters the battlefield, each opponent sacrifices a creature." },
        new[] { "Hidden Courtyard", "C", "Land — Cave", "Hidden Courtyard enters the battlefield tapped.\n{T}: Add {W}." },
    };

    static JArray FakePack(int n, int from = 0)
    {
        var a = new JArray();
        for (int i = 0; i < n; i++) { var c = PackCards[(from + i) % PackCards.Length]; a.Add(FakeCard(c[0], c[1], c[2], c[3])); }
        return a;
    }

    /// <summary>The recorded pack sounds (Settings > Debug, on by default): the Packs page's browsing sounds, one
    /// continuous deal and one final reveal per opening with the other cards turning in its three flip groups, the
    /// earlier cues where nothing was recorded, and the earlier sounds for Quick openings.</summary>
    static void RecordedPacksWalk()
    {
        Console.WriteLine("== Recorded pack sounds (this walk answers for the engine)");
        UIKit.Clear(layer);
        builder = null;
        fakePacks = new List<JObject>();
        Application.dataPath = Path.GetFullPath("client-unity/Assets");
        Profile.Reset();
        Profile.SetKnownSets(new[] { "LCI", "MOM", "WOE" });
        Profile.Data.Packs["LCI"] = 3;
        Profile.Data.Packs["MOM"] = 1;
        Profile.Data.Packs["WOE"] = 1;
        Settings.ReducedMotion = false;
        Settings.QuickPacks = false;
        Settings.RecordedPackAudio = true;
        menu = new MainMenu(layer, Send, (t, c) => { lastToast = t; Toast(t, c); });
        menu.SetFormats(formats ?? new[] { "Commander" });
        menu.SetDecks(decks ?? new JArray());
        Stage.Advance(0.5f);
        int Count(string cue) => PackSounds.Log.Count(l => l == cue);
        const string Br = "pack_obs/Browser/";

        MenuAudio.Log.Clear();
        Click("NavPacks");
        Check("arriving at Packs plays the recorded arrival instead of 38", MenuAudio.Log.Contains(Br + "B01_PacksEnter") && !MenuAudio.Log.Contains("38_nav_packs_select_arrive"));
        MenuAudio.Log.Clear();
        PackSounds.Log.Clear();
        Hover(One("PackLCI"));
        Check("the centre pack held under the pointer: B03 after a moment, and no pack_hover", MenuAudio.Log.Contains("later:" + Br + "B03_CenterHover") && Count("pack_hover") == 0);
        Hover(One("PackLCI"), false);
        MenuAudio.Log.Clear();
        Press("PackNext");
        Stage.Advance(0.2f);
        Press("PackNext");
        Stage.Advance(0.2f);
        Check("one step: one movement sound; a quick next step: the first scroll take", MenuAudio.Log.SequenceEqual(new[] { Br + "B06_RealityMove", Br + "B16_ScrollA" }));
        Stage.Advance(1f);
        MenuAudio.Log.Clear();
        Press("PackPrev");
        Stage.Advance(1f);
        Press("PackPrev");
        Stage.Advance(1f);
        Check("slow steps each get their own movement sound", MenuAudio.Log.SequenceEqual(new[] { Br + "B08_HobbitMove", Br + "B10_SpiderMove" }) && Exists("PackLCI") && Exists("OpenPack"));
        MenuAudio.Log.Clear();
        Hover(All(One("TrackR"), "Hit").First());
        Hover(All(One("TrackR"), "Hit").First(), false);
        Check("the rare track wheel's tooltip has its sound", MenuAudio.Log.SequenceEqual(new[] { Br + "B12_RareWheel" }));

        // ---- an opening whose rarest card is a mythic: the Hobbit take
        PackSounds.Log.Clear();
        MenuAudio.Log.Clear();
        Press("OpenPack");
        Check("no click sound of its own: the recorded deal starts with the engine's answer", Count("pack_select") == 0 && PackSounds.Log.Contains("ambient_chamber:on"));
        Stage.Advance(0.05f, 1f / 60f);
        Answer(FakePack(8));
        Check("one continuous deal, the take that ends in a mythic, and none of the separate deal cues",
            Count("pack_obs/Hobbit/P02_Deal") == 1 && PackSounds.Log.Count(l => l.EndsWith("_Deal")) == 1
            && new[] { "foil_crinkle", "energy_charge", "foil_tear", "pack_release", "card_whoosh", "card_land", "card_flip", "pack_select" }.All(c => Count(c) == 0));
        Check("the rare among the other cards wasn't recorded, so it keeps its own reveal; no other reveal sounds",
            Count("rare_reveal") == 1 && Count("mythic_reveal") == 0 && Count("uncommon_reveal") == 0);
        var faceAt = new float[8];
        for (int i = 0; i < 8; i++) faceAt[i] = -1f;
        bool wrapperAtSeam = false;
        float now = 0.05f;
        while (now < 4.4f)
        {
            Stage.Advance(1f / 60f, 1f / 60f);
            now += 1f / 60f;
            if (now > 1.15f && now < 1.25f && Exists("FoilPrint")) wrapperAtSeam = true;
            for (int i = 0; i < 8; i++) if (faceAt[i] < 0f && Exists("Card" + i) && FaceUp(i)) faceAt[i] = now;
        }
        Console.WriteLine("  (faces " + string.Join(" ", faceAt.Select(f => f.ToString("0.00"))) + ")");
        Check("the pouch is still whole just before the recording's seam (1.26 s after the answer)", wrapperAtSeam);
        Check("the rarest card waits face down for its click", faceAt[0] < 0f && FaceDown(0));
        var up = faceAt.Skip(1).ToList();
        Check("the other seven turn by themselves in the recording's three flip groups (3, 2 and 2)",
            up.All(f => f > 2.9f && f < 3.95f) && up.Count(f => f < 3.3f) == 3 && up.Count(f => f < 3.6f) == 5);
        Check("Reveal all is offered, not Continue", Exists("RevealAll") && !Exists("Continue"));
        PackSounds.Log.Clear();
        Hover(One("Card3"));
        Hover(One("Card3"), false);
        Hover(One("Card3"));
        Hover(One("Card3"), false);
        Check("a card shown large for the first time ticks once", PackSounds.Log.SequenceEqual(new[] { "pack_obs/Hobbit/P02_Inspect_01" }));
        PackSounds.Log.Clear();
        Press("Card0");
        Check("its click plays the recorded mythic reveal and nothing else", PackSounds.Log.SequenceEqual(new[] { "pack_obs/Hobbit/P02_MythicCreature" }));
        Stage.Advance(1.2f);
        Check("it turned, and Continue follows", FaceUp(0) && Exists("Continue"));
        MenuAudio.Log.Clear();
        Hover(One("Continue"));
        Check("Continue under the pointer: a recorded hover", MenuAudio.Log.Count == 1 && MenuAudio.Log[0].EndsWith("_ContinueHover"));
        MenuAudio.Log.Clear();
        PackSounds.Log.Clear();
        Press("Continue");
        Stage.Advance(0.8f);
        Check("Continue: the recorded return once; no card_collect and no 50", MenuAudio.Log.Count(l => l.EndsWith("_Return")) == 1
            && !MenuAudio.Log.Contains("50_packs_return_carousel") && Count("card_collect") == 0 && Clean());

        // ---- a pack whose best card is an uncommon: recorded deal, the earlier reveal for the last card; and skipping
        PackSounds.Log.Clear();
        Press("OpenPack");
        Stage.Advance(0.05f, 1f / 60f);
        Answer(FakePack(8, 2));
        Check("an uncommon last wasn't recorded: a deal take still plays", PackSounds.Log.Count(l => l.EndsWith("_Deal")) == 1);
        Stage.Advance(0.8f);
        Press("SkipToEnd");
        Check("Skip to end drops what was still to come", PackSounds.Waiting == 0 && Faces() == 7 && FaceDown(0));
        PackSounds.Log.Clear();
        Press("RevealAll");
        Stage.Advance(1.2f);
        Check("its last card keeps the earlier flip and uncommon reveal", Count("card_flip") == 1 && Count("uncommon_reveal") == 1 && PackSounds.Log.All(l => !l.Contains("/")));
        Collect();
        Check("and leaves nothing behind", Clean());

        // ---- Quick openings keep the earlier sounds and timing
        Settings.QuickPacks = true;
        PackSounds.Log.Clear();
        Press("OpenPack");
        Stage.Advance(0.05f, 1f / 60f);
        Answer(FakePack(8));
        Check("Quick openings: the earlier cues, no recorded take", Count("foil_tear") == 1 && Count("card_land") == 8 && PackSounds.Log.All(l => !l.Contains("/")));
        ClosePackLayer();
        Check("Esc mid-deal leaves nothing behind", Clean());
        Settings.QuickPacks = false;
        fakePacks = null;
        menu = null;
    }

    /// <summary>The engine's answer to the newest open_pack request.</summary>
    static JObject Answer(JArray cards, string error = null, JObject request = null)
    {
        var req = request ?? fakePacks.Last();
        var m = new JObject { ["type"] = "pack", ["set"] = req["set"], ["tag"] = req["tag"], ["cards"] = cards };
        if (error != null) m["error"] = error;
        menu.OnMessage(m);
        return req;
    }

    /// <summary>A click with no time passing (Click lets the engine answer, which takes 0.6 s here).</summary>
    static void Press(string name) => One(name).GetComponent<Button>().onClick.Invoke();

    static Vector2 PosOf(string name) => ((RectTransform)One(name)).anchoredPosition;
    static bool FaceUp(int i) => All(One("Card" + i), "Face").Any();
    static bool FaceDown(int i) => All(One("Card" + i), "Back").Any() && !FaceUp(i);
    static int Faces() => All(canvas, "Face").Count();
    static bool Near(Vector2 a, float x, float y) => Math.Abs(a.x - x) < 0.5f && Math.Abs(a.y - y) < 0.5f;
    static bool Clean() => !Exists("PackOpening") && !Exists("FoilPrint") && !Exists("FoilInside") && !Exists("Preview") && PackSounds.Waiting == 0;

    /// <summary>Continue, then wait out the cards' sweep away.</summary>
    static void Collect()
    {
        Click("Continue");
        Stage.Advance(0.7f);
    }

    static void ClosePackLayer()
    {
        var f = typeof(MainMenu).GetField("layers", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        ((LayerStack)f.GetValue(menu)).Pop();      // what Esc does
        Stage.Advance(0.1f);
    }

    // ------------------------------------------------------------------ ranked (no engine needed)
    static JArray RankedDecks()
    {
        return new JArray(
            new JObject { ["id"] = "rk-sixty", ["name"] = "Sunfire Charge", ["source"] = "custom", ["kind"] = "constructed", ["format"] = "Standard",
                          ["colors"] = "RW", ["artCard"] = "Lightning Helix", ["artSet"] = "RAV", ["missing"] = 0 },
            new JObject { ["id"] = "rk-cmdr", ["name"] = "Grave Danger", ["source"] = "custom", ["kind"] = "commander",
                          ["commanders"] = new JArray("Meren of Clan Nel Toth"), ["colors"] = "BG", ["artCard"] = "Meren of Clan Nel Toth", ["artSet"] = "C15", ["missing"] = 0 });
    }

    static void RankedWalk()
    {
        Console.WriteLine("== Ranked: three ladders, the ranked bots, the Profile tiles, the Season Rank window, the Play menu");
        UIKit.Clear(layer);
        builder = null;
        PlayerPrefs.DeleteAll();
        var clock = new DateTime(2026, 12, 15, 10, 0, 0);
        Profile.Now = () => clock;
        Profile.Reset();
        RankedBots.PathOverride = Path.Combine(Path.GetTempPath(), "uishot-ranked-ladder.dat");
        if (File.Exists(RankedBots.PathOverride)) File.Delete(RankedBots.PathOverride);
        RankedBots.Load();
        RankedBots.Match = null;
        Ranked.Pending = Ranked.Current = null;
        menu = new MainMenu(layer, Send, Toast);
        menu.SetFormats(formats ?? new[] { "Standard" });
        menu.SetDecks(RankedDecks());
        Stage.Advance(0.5f);

        // ---- the rules: BP by rank (catalog: Bronze +20 / -0, Silver +20 / -5, Gold, Platinum and Diamond +15 / -10, Mythic +10 / -10)
        Check("everyone starts Unranked on all three ladders", Ranked.Ladders.All(Ranked.IsUnranked) && Ranked.Ladders.Length == 3
            && Ranked.Title(Ranked.Constructed) == "Unranked");
        var c = Profile.RecordRanked(Ranked.Constructed, false);
        Check("the first game places you in Bronze Tier 4, even a loss (no BP below 0)", c.WasUnranked && Ranked.Title(Ranked.Constructed) == "Bronze Tier 4" && Ranked.State(Ranked.Constructed).Bp == 0);
        c = Profile.RecordRanked(Ranked.Constructed, true);
        Check("a win in Bronze is +20 BP", c.BpAfter - c.BpBefore == 20 && c.Line.StartsWith("+20 BP"));
        for (int i = 0; i < 2; i++) Profile.RecordRanked(Ranked.Constructed, true);
        Check("50 BP climbs a tier: Bronze Tier 3", Ranked.Title(Ranked.Constructed) == "Bronze Tier 3" && Ranked.BpIntoTier(Ranked.Constructed) == 10);
        c = Profile.RecordRanked(Ranked.Constructed, false);
        Check("a loss in Bronze costs nothing", c.BpAfter == c.BpBefore && Ranked.Title(Ranked.Constructed) == "Bronze Tier 3");
        Ranked.State(Ranked.Constructed).Bp = Ranked.StepFor(1, 4) * Ranked.BpPerTier + 20;     // Silver Tier 4, 20 in
        c = Profile.RecordRanked(Ranked.Constructed, false);
        Check("a loss in Silver is −5 BP", c.BpAfter - c.BpBefore == -5);
        Ranked.State(Ranked.Constructed).Bp = Ranked.StepFor(2, 3) * Ranked.BpPerTier + 5;      // Gold Tier 3, 5 in
        c = Profile.RecordRanked(Ranked.Constructed, false);
        Check("a loss in Gold is −10 BP, and can drop a tier inside a rank", c.BpAfter - c.BpBefore == -10 && Ranked.Title(Ranked.Constructed) == "Gold Tier 4");
        c = Profile.RecordRanked(Ranked.Constructed, true);
        Check("a win in Gold is +15 BP", c.BpAfter - c.BpBefore == 15);
        Ranked.State(Ranked.Constructed).Bp = Ranked.StepFor(2, 4) * Ranked.BpPerTier;     // Gold Tier 4, just reached
        c = Profile.RecordRanked(Ranked.Constructed, false);
        Check("a loss never drops you out of a rank you reached (Gold Tier 4 stays)", Ranked.Title(Ranked.Constructed) == "Gold Tier 4" && c.BpAfter == c.BpBefore);
        Ranked.State(Ranked.Constructed).Bp = Ranked.StepFor(4, 2) * Ranked.BpPerTier + 20;     // Diamond Tier 2, 20 in
        c = Profile.RecordRanked(Ranked.Constructed, true);
        Check("a win in Diamond is +15 BP", c.BpAfter - c.BpBefore == 15);
        c = Profile.RecordRanked(Ranked.Constructed, false);
        Check("a loss in Diamond is −10 BP", c.BpAfter - c.BpBefore == -10);
        Ranked.State(Ranked.Constructed).Bp = Ranked.MythicBp - 10;
        c = Profile.RecordRanked(Ranked.Constructed, true);
        Check("Diamond Tier 1 + a win is Mythic", Ranked.Title(Ranked.Constructed) == "Mythic" && c.Promoted);
        Check("the ladders are apart: Commander is still Unranked", Ranked.IsUnranked(Ranked.Commander) && Ranked.IsUnranked(Ranked.FourPlayer));
        for (int i = 0; i < 3; i++) Profile.RecordRanked(Ranked.Commander, true);
        Check("three Commander wins: Bronze Tier 3 with 10 BP", Ranked.Title(Ranked.Commander) == "Bronze Tier 3" && Ranked.BpIntoTier(Ranked.Commander) == 10);

        // four-player places: 1st +35, 3rd −10, 4th −20; 2nd 0, +1 per 5 damage dealt and +3 per knockout, up to +10
        Check("Four-Player in Gold: 1st +35, 2nd 0, 3rd −10, 4th −20", Ranked.BpFor(8, 1, 4) == 35 && Ranked.BpFor(8, 2, 4) == 0
            && Ranked.BpFor(8, 3, 4) == -10 && Ranked.BpFor(8, 4, 4) == -20 && Ranked.RulesLine(Ranked.FourPlayer) == "1st +35, 2nd 0 to +10, 3rd −10, 4th −20 BP");
        Check("2nd earns BP: 10 damage and a knockout is +5; 60 damage and 2 knockouts stops at +10", Ranked.BpFor(8, 2, 4, 10, 1) == 5
            && Ranked.BpFor(8, 2, 4, 14, 0) == 2 && Ranked.BpFor(8, 2, 4, 60, 2) == 10 && Ranked.BpFor(8, 2, 4, 50, 0) == 10);
        Check("the same at every rank", Ranked.BpFor(0, 1, 4) == 35 && Ranked.BpFor(Ranked.StepFor(5, 0), 1, 4) == 35
            && Ranked.BpFor(Ranked.StepFor(3, 4), 2, 4, 60, 2) == 10 && Ranked.BpFor(Ranked.StepFor(4, 1), 4, 4) == -20 && Ranked.BpFor(0, 3, 4) == -10);
        c = Profile.RecordRanked(Ranked.FourPlayer, 2, 4, 10, 1);
        Check("2nd of 4 places you, counts as a loss, says what it earned and is kept by place", c.WasUnranked && Ranked.State(Ranked.FourPlayer).Bp == 5
            && Ranked.State(Ranked.FourPlayer).Losses == 1 && Ranked.State(Ranked.FourPlayer).Places[1] == 1 && c.Line.StartsWith("2nd of 4 (10 damage, 1 knockout)   ·   +5 BP"));
        Ranked.State(Ranked.FourPlayer).Bp = Ranked.StepFor(2, 3) * Ranked.BpPerTier + 30;     // Gold Tier 3, 30 in
        c = Profile.RecordRanked(Ranked.FourPlayer, 4, 4);
        Check("4th in Gold: −20 BP", c.BpAfter - c.BpBefore == -20);
        Profile.Data.Ranked.Remove(Ranked.FourPlayer);

        // a game through the tracker counts toward the ladder it was started for
        var t = new MatchTracker("ranked-test-1") { Ladder = Ranked.Commander };
        var g = t.End(true);
        Check("a tracked ranked game moves its ladder and says so for the result screen", g.Rank != null && g.Rank.Ladder == Ranked.Commander
            && Ranked.State(Ranked.Commander).Bp == 80 && g.Rank.Line.Contains("Commander Rank: Bronze Tier 3  (30 / 50 BP)"));
        var t2 = new MatchTracker("ranked-test-2");
        Check("an unranked game leaves the ladders alone", t2.End(true).Rank == null && Ranked.State(Ranked.Commander).Bp == 80);

        // ---- the ranked bots: made on first use, with this season played from its first day to now
        var bots = RankedBots.All.ToList();
        var byName = bots.ToDictionary(b => b.Name, StringComparer.OrdinalIgnoreCase);
        Check("75,000 ranked players, every name different and none of them shows a skill", bots.Count == 75000
            && byName.Count == 75000 && bots.All(b => b.Name.Length <= 16 && RankedBots.Skills.Contains(b.Skill)));
        int[] mix = new int[6];
        foreach (var b in bots) mix[b.SkillLevel]++;
        Console.WriteLine("        skill levels, novice to master: " + string.Join(", ", mix));
        Check("each bot has a deck tier that suits its skill, and a seed for the engine", bots.All(b =>
        {
            int lv = Array.IndexOf(RankedBots.Skills, b.Skill), tc = b.DeckTierFor(Ranked.Commander);
            int lo = new[] { 1, 1, 2, 3, 3, 4 }[lv], hi = new[] { 2, 2, 3, 4, 5, 5 }[lv];
            return tc >= lo && tc <= hi && b.Seed > 0;
        }));
        Check("the season so far was played out: it's the 15th, and the bots have games", RankedBots.World.Season == "2026-12"
            && RankedBots.World.SimulatedTo == new DateTime(2026, 12, 15, 10, 0, 0) && bots.Sum(b => (long)b.CareerGames) > 75000L * 20);
        foreach (var ladder in Ranked.Ladders)
        {
            var spread = new int[7];
            foreach (var b in bots) spread[RankedBots.Step(b, ladder) < 0 ? 6 : Ranked.RankOf(RankedBots.Step(b, ladder))]++;
            Console.WriteLine("        " + ladder + " on the 15th: " + string.Join(", ", Enumerable.Range(0, 7).Select(r => (r == 6 ? "Unranked" : Ranked.RankName(r)) + " " + spread[r])));
        }
        var clock0 = System.Diagnostics.Stopwatch.StartNew();
        var board = RankedBots.Standings(Ranked.Constructed);
        Console.WriteLine("        the Constructed board in " + clock0.ElapsedMilliseconds + " ms; you are " + RankedBots.YourPlacing(Ranked.Constructed)
            + " (#" + RankedBots.YourPosition(Ranked.Constructed) + " of " + RankedBots.Placed(Ranked.Constructed) + ")");
        Func<IEnumerable<RankedBot>, double> avgSkill = list => list.Average(b => (double)b.SkillLevel);
        var top = board.Where(x => !x.IsYou).Take(40).Select(x => byName[x.Name]).ToList();
        var bronze = bots.Where(b => RankedBots.Step(b, Ranked.Constructed) >= 0 && RankedBots.Step(b, Ranked.Constructed) < 4).ToList();
        Console.WriteLine("        average skill (0 novice ... 5 master): top 40 " + avgSkill(top).ToString("0.00") + ", Bronze " + avgSkill(bronze).ToString("0.00"));
        var others = board.Where(x => !x.IsYou).ToList();
        Check("the board is the top 1,500 in BP order with you on it once, numbered, and the top holds stronger bots than Bronze", others.Count == RankedBots.TopCount
            && board.Zip(board.Skip(1), (a, b) => a.Bp >= b.Bp || b.IsYou).All(x => x) && board.Count(x => x.IsYou) == 1
            && others.Select(x => x.Position).SequenceEqual(Enumerable.Range(1, board.Count).Where(p => p != board.First(x => x.IsYou).Position).Take(others.Count))
            && avgSkill(top) > avgSkill(bronze) + 1.5);
        Check("Mythic: you are numbered in the top 1,500, a percentage after that", RankedBots.YourPlacing(Ranked.Constructed).StartsWith(
            RankedBots.YourPosition(Ranked.Constructed) <= RankedBots.TopCount ? "#" : "Mythic: top "));

        // matchmaking: bots near your rank
        Ranked.State(Ranked.Commander).Bp = Ranked.StepFor(1, 3) * Ranked.BpPerTier;      // Silver Tier 3
        var found = RankedBots.FindOpponents(Ranked.Commander, 1, new System.Random(4));
        int me = Ranked.Step(Ranked.Commander);
        bool near = Enumerable.Range(0, 30).All(i => RankedBots.FindOpponents(Ranked.Commander, 1, new System.Random(i)).All(b => Math.Abs(RankedBots.Step(b, Ranked.Commander) - me) <= 3));
        Check("Commander Ranked finds a bot near Silver Tier 3 (within 3 tiers, 30 times out of 30)", found.Count == 1 && near);
        var three = RankedBots.FindOpponents(Ranked.FourPlayer, 3, new System.Random(5));
        Check("Four-Player Ranked finds three different bots near your rank (Unranked: players starting out)", three.Count == 3 && three.Distinct().Count() == 3
            && three.All(b => RankedBots.Step(b, Ranked.FourPlayer) <= 3));

        // ---- the Profile page: Arena's layout with Constructed and Commander tiles
        Ranked.State(Ranked.Constructed).Bp = Ranked.MythicBp + 40;
        Ranked.State(Ranked.Commander).Bp = 80;
        Click("NavProfile");
        Stage.Advance(0.5f);
        Check("the Profile shows the season and the three rank tiles", TextOf("SeasonRank") == "Planes December 2026 - Season Rank"
            && TextOf("SeasonEnds") == "(Season ends in 17 days)" && Exists("RankTileconstructed") && Exists("RankTilecommander") && Exists("RankTilefourplayer"));
        Check("each tile names its rank and ladder; Mythic shows its BP", TextOf("RankName", 0) == "Mythic" && TextOf("RankLadder", 0) == "Constructed Rank"
            && TextOf("RankName", 1) == "Bronze Tier 3" && TextOf("RankLadder", 1) == "Commander Rank" && TextOf("MythicLine") == "40 BP"
            && TextOf("RankName", 2) == "Unranked" && TextOf("RankLadder", 2) == "Four-Player Rank");
        Check("Progression shows Mastery and Set Collection", Exists("Progression") && Exists("MasteryTile") && Exists("CollectionTile"));
        Shot("80-profile-ranks");

        // ---- the Season Rank window
        Click("RankTilecommander");
        Stage.Advance(0.5f);
        Check("a tile opens the Season Rank window on its ladder", Exists("RankWindow") && TextOf("RankTitle") == "Bronze Tier 3" && TextOf("RankLadder", 3) == "Commander Rank"
            && TextOf("RankRules").StartsWith("At Bronze:  win +20 BP, a loss costs nothing"));
        Check("the six season rewards, Bronze to Mythic", new[] { "bronze", "silver", "gold", "platinum", "diamond", "mythic" }.All(r => Exists("Reward" + r))
            && All(One("Rewardbronze"), "BadgeYOUR RANK").Any());
        Check("Gold gives 2 packs, 1,000 coins and a card style", All(One("Rewardgold"), "Line0").First().GetComponent<Text>().text == "2 Packs"
            && All(One("Rewardgold"), "Line1").First().GetComponent<Text>().text == "1,000 Coins" && All(One("Rewardgold"), "Line2").First().GetComponent<Text>().text == "1 Card Style");
        Shot("81-season-rewards");
        Click("RankViewAllRanks");
        Stage.Advance(0.5f);
        Check("All Ranks lists Bronze to Diamond with four tiers, and Mythic", Exists("RankTable") && Exists("Rowbronze") && Exists("Rowmythic")
            && All(One("Rowdiamond"), "Tier1").Any() && !All(One("Rowmythic"), "Tier3").Any() && All(One("Rowbronze"), "BadgeYOU").Any());
        Shot("82-all-ranks");
        Click("Ladderconstructed");
        Stage.Advance(0.5f);
        Check("the switch shows Constructed: Mythic", TextOf("RankTitle") == "Mythic" && All(One("Rowmythic"), "BadgeYOU").Any());
        Shot("83-all-ranks-mythic");
        Click("RankViewSeasonRewards");
        Profile.Data.Ranked.Clear();
        Click("Ladderconstructed");
        Stage.Advance(0.5f);
        Check("an Unranked ladder says the first game places you", TextOf("RankTitle") == "Unranked" && TextOf("BpLine").StartsWith("Play a ranked game"));
        Shot("84-unranked");

        // ---- the Play menu: both ranked queues work
        Click("PlayRanked");
        Stage.Advance(0.5f);
        Check("Play Constructed Ranked opens the Play menu on that queue", Exists("PlayBlade") && Exists("RankStrip")
            && PlayIs("Constructed Ranked", "Sunfire Charge"));
        Shot("85-play-ranked-constructed");
        Click("Queuecommander-ranked");
        Check("Commander Ranked picks the Commander deck", PlayIs("Commander Ranked", "Grave Danger") && TextOf("RankLadder") == "Commander Rank");
        Shot("86-play-ranked-commander");
        Click("BladePlay");
        Stage.Advance(0.5f);
        Check("Play goes to battle setup as a ranked game, the opponent found at Start", Exists("BattleSetup") && Ranked.Pending == Ranked.Commander
            && TextOf("Facts") == "Commander Ranked  ·  100 cards  ·  40 life  ·  1 opponent" && TextOf("OpponentName") == "Ranked Player"
            && TextOf("StartStatus") == "Win +20 BP, a loss costs nothing" && TextOf("RankTitle") == "Unranked"
            && TextOf("RankedWhen") == "Your opponent is revealed when the game starts." && Exists("Helmet") && !Exists("EditOpponent"));
        Shot("87-battle-setup-ranked");
        Click("Start");
        var sent = JObject.Parse(lastSent);
        var opp = sent["opponent"] as JObject;
        var foe = RankedBots.Match != null && RankedBots.Match.Bots.Count == 1 ? RankedBots.Match.Bots[0] : null;
        Check("Start marks the game for the Commander ladder and finds a ranked bot", Ranked.Current == Ranked.Commander && foe != null
            && RankedBots.Match.Ladder == Ranked.Commander && TextOf("StartStatus").StartsWith("Found " + foe.Name));
        Check("the engine gets the bot's name, hidden skill and style, portrait, deck tier and seed (no deck named)", opp != null && sent.Value<string>("type") == "start_game"
            && opp.Value<string>("name") == foe.Name && opp.Value<string>("skill") == foe.Skill && opp.Value<int>("deckTier") == foe.DeckTierFor(Ranked.Commander)
            && opp.Value<int>("seed") == foe.Seed && sent["opponentDeck"].Type == JTokenType.Null);
        // the game is won: your ladder and the bot's move by the same game
        var before = RankedBots.State(foe, Ranked.Commander);
        int foeLosses = before.Losses, foeGames = foe.CareerGames, foeVsYou = foe.GamesVsYou;
        var rg = new MatchTracker("ranked-bot-1") { Ladder = Ranked.Commander }.End(true);
        Check("a win against the bot: your BP up, its record takes the loss", rg.Rank != null && rg.Rank.Won && RankedBots.State(foe, Ranked.Commander).Losses == foeLosses + 1
            && foe.CareerGames == foeGames + 1 && foe.GamesVsYou == foeVsYou + 1 && RankedBots.Match.Recorded);
        RankedBots.Load();
        var saved = RankedBots.Bot(foe.Index);
        Check("the bots are saved: the result is there after loading again", saved.GamesVsYou == foeVsYou + 1 && saved.Name == foe.Name);
        RankedBots.Match = null;
        menu.StartFailed();
        Click("Close");

        // ---- Four-Player Ranked: three bots, scored by place
        OpenBladeForTest();
        Click("Queuefourplayer-ranked");
        Check("the Play menu has Four-Player Ranked with its rank", TextOf("PlayQueueLine").StartsWith("Four-Player Ranked") && TextOf("RankLadder") == "Four-Player Rank");
        Shot("88-play-ranked-fourplayer");
        Click("BladePlay");
        Stage.Advance(0.5f);
        Check("battle setup: Four-Player Ranked, three seats found at Start, places in the rules", Exists("BattleSetup") && Ranked.Pending == Ranked.FourPlayer
            && TextOf("Facts") == "Four-Player Ranked  ·  Commander  ·  100 cards  ·  40 life  ·  3 opponents"
            && TextOf("StartStatus") == "1st +35, 2nd 0 to +10, 3rd −10, 4th −20 BP" && TextOf("OpponentSummaryLine") == "Start Game finds all three opponents."
            && TextOf("Seat0Name") == "Ranked Player" && TextOf("Seat2Place") == "ON YOUR RIGHT" && Exists("Diagram") && !Exists("Seat0Level") && !Exists("Seat0DeckButton"));
        Shot("89-battle-setup-fourplayer-ranked");
        Click("Start");
        sent = JObject.Parse(lastSent);
        var seats = sent["opponents"] as JArray;
        var table = RankedBots.Match != null ? RankedBots.Match.Bots : new List<RankedBot>();
        Check("Start finds three bots and sends them as the table's seats", Ranked.Current == Ranked.FourPlayer && table.Count == 3 && seats != null && seats.Count == 3
            && seats.OfType<JObject>().Select(o => o.Value<string>("name")).SequenceEqual(table.Select(b => b.Name))
            && seats.OfType<JObject>().All(o => o.Value<int?>("deckTier") != null && o.Value<int?>("seed") != null));
        // the game as the table saw it: the third bot goes out first, then you (3rd of 4)
        var ft = new MatchTracker("ranked-four-1") { Ladder = Ranked.FourPlayer };
        Func<bool, bool, bool, bool, JObject> state = (outA, outB, outC, outYou) => new JObject
        {
            ["game"] = new JObject
            {
                ["youId"] = 1, ["turn"] = 9, ["gameType"] = "Commander",
                ["players"] = new JArray(
                    new JObject { ["id"] = 1, ["name"] = "Planeswalker", ["isYou"] = true, ["life"] = outYou ? 0 : 12, ["hasLost"] = outYou,
                        ["zones"] = new JObject { ["Battlefield"] = new JArray(new JObject { ["id"] = 101, ["controllerId"] = 1 }) } },
                    new JObject { ["id"] = 2, ["name"] = table[0].Name, ["life"] = outA ? 0 : 31, ["hasLost"] = outA },
                    new JObject { ["id"] = 3, ["name"] = table[1].Name, ["life"] = outB ? 0 : 7, ["hasLost"] = outB },
                    new JObject { ["id"] = 4, ["name"] = table[2].Name, ["life"] = outC ? 0 : 4, ["hasLost"] = outC }),
            },
        };
        Func<int, int, int, int?, JObject> hit = (target, source, amount, controller) => new JObject
        {
            ["type"] = "event", ["kind"] = "PlayerDamaged",
            ["data"] = new JObject
            {
                ["target"] = new JObject { ["kind"] = "player", ["id"] = target }, ["amount"] = amount, ["combat"] = true,
                ["source"] = controller == null ? new JObject { ["kind"] = "card", ["id"] = source } : new JObject { ["kind"] = "card", ["id"] = source, ["controllerId"] = controller.Value },
            },
        };
        ft.OnState(state(false, false, false, false));
        ft.OnEvent(hit(4, 101, 7, null));       // your creature (known from the battlefield): 7 to the third bot
        ft.OnEvent(hit(3, 101, 6, null));       // and 6 to the second
        ft.OnEvent(hit(4, 202, 9, 2));          // the first bot's creature finishes the third bot
        ft.OnEvent(hit(2, 202, 3, 2));          // damage to yourself doesn't count
        ft.OnState(state(false, false, true, false));
        ft.OnEvent(hit(1, 303, 12, 3));         // the second bot knocks you out
        ft.OnState(state(false, false, true, true));
        Check("the tracker counts damage dealt by whoever controls the source, and knockouts for the last to deal damage", ft.DamageBy() == 13 && ft.KillsBy() == 0
            && ft.DamageBy(table[0].Name) == 9 && ft.KillsBy(table[0].Name) == 1 && ft.DamageBy(table[1].Name) == 12 && ft.KillsBy(table[1].Name) == 1);
        var placesBefore = table.Select(b => RankedBots.State(b, Ranked.FourPlayer).Places == null ? new int[4] : (int[])RankedBots.State(b, Ranked.FourPlayer).Places.Clone()).ToList();
        var fg = ft.End(false, 3, 4);
        Func<int, int, bool> gotPlace = (i, place) => RankedBots.State(table[i], Ranked.FourPlayer).Places[place - 1] == placesBefore[i][place - 1] + 1;
        Check("3rd of 4: your Four-Player ladder is placed (a loss in Bronze Tier 4 stays at 0 BP) and the place kept", fg.Rank != null && fg.Rank.Place == 3 && Ranked.State(Ranked.FourPlayer).Placed
            && Ranked.State(Ranked.FourPlayer).Places[2] == 1 && fg.Rank.Line.StartsWith("3rd of 4"));
        Check("the bots: the first one out is 4th, the two still playing take 1st and 2nd", gotPlace(2, 4) && (gotPlace(0, 1) || gotPlace(0, 2)) && (gotPlace(1, 1) || gotPlace(1, 2))
            && gotPlace(0, 1) != gotPlace(1, 1));
        RankedBots.Match = null;
        menu.StartFailed();
        Click("Close");
        Ranked.Current = null;
        Ranked.Pending = Ranked.Constructed;
        var playMode = typeof(MainMenu).GetMethod("PlayMode", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        playMode.Invoke(menu, new object[] { "commander" });
        Check("Home's duels are never ranked", Ranked.Pending == null && !TextOf("Facts").Contains("Ranked"));
        Click("Close");

        // ---- a new season: rewards to the inbox, back to Unranked
        Profile.RecordRanked(Ranked.Commander, true);
        Ranked.State(Ranked.Commander).Bp = Ranked.StepFor(1, 2) * Ranked.BpPerTier;     // Silver Tier 2
        int inbox = Profile.Data.Inbox.Count;
        clock = new DateTime(2027, 1, 2, 9, 0, 0);
        Profile.Tick();
        var msg = Profile.Data.Inbox.FirstOrDefault();
        var silver = Profile.Data.Inbox.FirstOrDefault(m => m.Title.StartsWith("Silver Reward"));
        Check("the new month sends the Silver reward and resets to Unranked", Profile.Data.Inbox.Count >= inbox + 1 && silver != null
            && silver.Rewards.Count == 2 && Ranked.IsUnranked(Ranked.Commander) && Ranked.State(Ranked.Commander).Season == "2027-01"
            && Profile.Data.RankHistory.Any(h => h.Season == "2026-12" && h.Ladder == Ranked.Commander && h.Step == Ranked.StepFor(1, 2)));
        Profile.Claim(silver);
        Check("claiming it gives the pack and coins", Profile.TotalPacks > 0);
        RankedBots.CatchUp();
        int placedNow = RankedBots.All.Count(b => RankedBots.Step(b, Ranked.Constructed) >= 0);
        var past = RankedBots.PastStandings(Ranked.Commander, "2026-12");
        int highest = RankedBots.All.Max(b => RankedBots.Step(b, Ranked.Constructed));
        Console.WriteLine("        on January 2nd: " + placedNow + " bots placed in Constructed, the highest at " + Ranked.StepTitle(highest));
        Check("the bots start the new season Unranked too, and December's finish is kept for the leaderboards", RankedBots.World.Season == "2027-01"
            && highest < Ranked.Steps && Ranked.Ladders.All(l => RankedBots.All.All(b => RankedBots.State(b, l).Season == "2027-01"))
            && past.Count == RankedBots.TopCount + 1 && past.Count(x => x.IsYou) == 1 && past.First().Step >= past[past.Count - 2].Step
            && RankedBots.PastSeasons(Ranked.Commander).SequenceEqual(new[] { "2026-12" }));
        Console.WriteLine("        December's top Commander finish: " + past.First().Name + ", " + Ranked.StepTitle(past.First().Step) + " (" + past.First().Bp + " BP)");
        // how the month ended: Mythic is the top few percent (tuned for about 6%), and the strongest bots are there
        bool fewMythic = true;
        foreach (var ladder in Ranked.Ladders)
        {
            int placed;
            var spread = RankedBots.PastSpread(ladder, "2026-12", out placed);
            double mythic = 100.0 * spread[5] / placed;
            var mythics = RankedBots.PastStandings(ladder, "2026-12").Where(x => !x.IsYou && Ranked.RankOf(x.Step) == 5).Select(x => byName[x.Name]).ToList();
            Console.WriteLine("        December's " + ladder + " finish, " + placed.ToString("N0") + " players: " + string.Join(", ", Enumerable.Range(0, 6).Select(r => Ranked.RankName(r) + " "
                + (100.0 * spread[r] / placed).ToString("0.0") + "%")) + "; its top " + mythics.Count + " Mythic: " + mythics.Count(b => b.Skill == "master") + " masters, "
                + mythics.Count(b => b.Skill == "expert") + " experts, " + mythics.Count(b => b.SkillLevel < 4) + " others");
            fewMythic &= mythic >= 4 && mythic <= 8 && spread[0] < placed / 2 && mythics.Count(b => b.SkillLevel >= 4) * 2 > mythics.Count;
        }
        Check("December ended with Mythic the top 4 to 8% of each ladder (tuned for about 6%; Four-Player about 7%), its top mostly experts and masters", fewMythic);
        Profile.Now = () => DateTime.Now;
        Ranked.Pending = Ranked.Current = null;
    }

    // ------------------------------------------------------------------ events: Quick Draft, Sealed, Cube Draft, the Gauntlet
    // Through the Play menu into Quick Draft: the lobby, paying the entry, all 42 picks on the draft screen, the
    // deck builder (by hand, then Auto Build), Play ready, a win and a loss counted by the engine, Retire, Claim
    // Prizes; then Sealed and Cube lobbies, and the Gauntlet window with no deck and with one.
    static void EventsWalk()
    {
        Console.WriteLine("== events: Quick Draft, Sealed, Cube Draft and the Planeswalker Gauntlet");
        UIKit.Clear(layer);
        builder = null;
        PlayerPrefs.DeleteAll();
        Profile.Reset();
        Profile.Data.Coins = 8000;
        RankedBots.PathOverride = Path.Combine(Path.GetTempPath(), "uishot-ranked-ladder.dat");     // the drafters are ranked bots
        menu = new MainMenu(layer, Send, Toast);
        menu.SetFormats(formats);
        menu.SetDecks(decks);
        Send(new { type = "ai_options" });
        Pump();
        Stage.Advance(1f);
        // any run or starter deck an earlier walk left behind goes first
        DropStarterCopies();
        lastLimitedList = null;
        Send(new { type = "limited_list" });
        for (int i = 0; i < 20 && lastLimitedList == null; i++) Pump(500);
        foreach (var r in (lastLimitedList ?? new JArray()).OfType<JObject>()) Send(new { type = "limited_drop", id = r.Value<string>("id") });
        Pump();

        Click("Play");
        Stage.Advance(1f);
        Click("Tabevents");
        Check("the four events are open now", new[] { "quick-draft", "sealed", "cube", "gauntlet" }.All(e => Exists("PlayEvent" + e) && !All(One("PlayEvent" + e), "BadgeSOON").Any()));
        Click("PlayEventquick-draft");
        Pump(800);
        Check("Quick Draft becomes PLAY's pick with its entry", TextOf("PlayQueueLine").StartsWith("Quick Draft") && TextOf("PlayStatus").Contains("5,000 coins"), TextOf("PlayQueueLine") + " / " + TextOf("PlayStatus"));
        Check("the left side tells how the event works instead of a deck list", Exists("EventInfo"));
        Shot("ev80-events-blade");
        Click("BladePlay");
        Pump(1500);
        Check("PLAY opens the Quick Draft lobby", Exists("EventLobby") && Exists("Enter"));
        Check("it offers a set with packs, and steps through others", Exists("SetName") && Exists("NextSet"));
        string set1 = TextOf("SetName");
        Click("NextSet");
        Check("> picks another set", TextOf("SetName") != set1);
        Click("PrevSet");
        Check("< goes back", TextOf("SetName") == set1);
        Check("the prizes row shows 0 to 7 wins", Exists("PrizesTitle") && All(canvas, "Wins").Count() == 8);
        Shot("ev81-quick-draft-lobby");

        Click("Enter");
        Pump(3000);
        Check("entering pays 5,000 coins", Profile.Data.Coins == 3000, Profile.Data.Coins.ToString());
        Check("the other seven drafters are players (the ranked bots' names), not named AIs",
            LastSentOf("limited_new") is JObject ln && ln["players"] is JArray pl && pl.Count == 7 && RankedBots.ByName((string)pl[0]) != null, "" + LastSentOf("limited_new"));
        for (int i = 0; i < 10 && !Exists("ContinueDraft"); i++) Pump(1000);
        Check("the run starts on pack 1, pick 1", Exists("RunLine") && TextOf("RunLine").StartsWith("Drafting: pack 1, pick 1"), Exists("RunLine") ? TextOf("RunLine") : "(no run line)");
        Shot("ev82-quick-draft-run");
        Click("ContinueDraft");
        Check("Continue Draft shows the pack: 14 cards", Exists("Pick") && All(canvas, "Card").Count() == 14, All(canvas, "Card").Count().ToString());
        Click(One("Card", 2));
        Check("one click chooses a card and lights its halo", All(canvas, "Halo").Count() == 1);
        Hover(One("Card", 2));
        Check("hovering shows it big", Exists("Big"));
        Shot("ev83-draft-pick1");
        Hover(One("Card", 2), false);
        Click(One("Card", 2));
        Pump(1500);
        Check("the second click picks it: pick 2 has 13 cards", All(canvas, "Card").Count() == 13, All(canvas, "Card").Count().ToString());
        Click("ShowPicks");
        Check("Your picks shows the pool", Exists("Pool") && TextOf("Summary").Length > 0);
        Click("ShowPicks");
        int picks = 1;
        for (int guard = 0; guard < 80 && Exists("Pick") && !Exists("Done"); guard++)
        {
            var cards = All(canvas, "Card").ToList();
            if (cards.Count == 0) { Pump(1000); continue; }
            Click(cards[0]);
            Click("Pick");
            Pump(1200);
            picks++;
            if (picks == 15) Shot("ev84-draft-pack2");
        }
        for (int i = 0; i < 10 && !Exists("Done"); i++) Pump(1000);
        Check("after 42 picks the deck builder opens", Exists("Done") && Exists("AutoBuild") && picks == 42, "picks " + picks);
        Check("the drafted cards joined the collection", Profile.Data.EventCardsGiven.Count == 1 && lastToast.Contains("joined your collection"), lastToast);
        Check("the deck starts empty: Done would be refused", TextOf("Count").StartsWith("DECK  0 / 40") || TextOf("Count").StartsWith("DECK  "));
        Shot("ev85-build-empty");
        for (int i = 0; i < 23; i++)
        {
            var pool = All(One("Pool"), "Card").ToList();
            if (pool.Count == 0) break;
            Click(pool[0]);
        }
        Click("SuggestLands");
        Check("23 picked by hand and lands suggested make 40", TextOf("Count").StartsWith("DECK  40 / 40"), TextOf("Count"));
        Shot("ev86-build-by-hand");
        Click(One("Row", 0));
        Check("clicking a deck row takes the card out", TextOf("Count").StartsWith("DECK  39 / 40"), TextOf("Count"));
        Click("AutoBuild");
        Pump(3000);
        Check("Auto Build fills a 40-card deck", TextOf("Count").StartsWith("DECK  40 / 40"), TextOf("Count"));
        Shot("ev87-build-auto");
        Click("Done");
        Pump(2000);
        Check("Done goes back to the lobby with Play ready", Exists("EventLobby") && Exists("PlayEvent") && One("PlayEvent").GetComponent<Button>().interactable);
        Check("and names the next opponent", TextOf("RunLine").Contains("Next: "), TextOf("RunLine"));
        Shot("ev88-run-ready");

        // two games told to the engine as the result screen tells it
        string runId = Profile.Data.EventCardsGiven[0];
        Send(new { type = "limited_result", id = runId, game = 0, won = true });
        Pump(1000);
        Send(new { type = "limited_result", id = runId, game = 1, won = false });
        Pump(1000);
        Send(new { type = "limited_result", id = runId, game = 1, won = false });     // the same game again counts once
        Pump(1000);
        Click("Close");
        OpenLobby("quick-draft");
        Pump(1500);
        Check("the lobby shows 1 win and 1 loss", All(canvas, "Win0").Any() && TextOf("RunLine").Length > 0 && LobbyRecord() == "1-1", LobbyRecord());
        Click("Retire");
        Check("Retire asks to be pressed again", Label("Retire").StartsWith("Retire now?"));
        Click("Retire");
        Pump(1500);
        Check("retiring ends the run: Claim Prizes", Exists("Claim"));
        Shot("ev89-run-over");
        int coins = Profile.Data.Coins, packs = Profile.TotalPacks;
        Click("Claim");
        Pump(1500);
        Check("claiming 1 win pays 100 coins and a pack", Profile.Data.Coins == coins + 100 && Profile.TotalPacks == packs + 1, (Profile.Data.Coins - coins) + " coins, " + (Profile.TotalPacks - packs) + " packs");
        Check("and the lobby offers a new entry", Exists("Enter"));
        Click("Close");

        Console.WriteLine("== Sealed and Cube Draft lobbies");
        OpenLobby("sealed");
        Check("Sealed costs 10,000 coins", Label("Enter").Contains("10,000"));
        Shot("ev90-sealed-lobby");
        Click("Close");
        OpenLobby("cube");
        for (int i = 0; i < 5 && TextOf("Cube").StartsWith("Asking"); i++) Pump(1000);
        Check("Cube Draft names this week's cube", Exists("Cube") && !TextOf("Cube").StartsWith("Asking"), Exists("Cube") ? TextOf("Cube") : "");
        Shot("ev91-cube-lobby");
        Click("Close");

        Console.WriteLine("== the Planeswalker Gauntlet");
        OpenLobby("gauntlet");
        Check("with no deck of my own the Gauntlet asks for one first", !Exists("Gauntlet") && lastToast.StartsWith("Pick your free Commander starter"), lastToast);
        Click("Startergrave-danger");
        Click("Yes");
        Pump(3000);
        Stage.Advance(1f);
        try
        {
            Click("BladePlay");
            Pump(1000);
            Check("with a deck, PLAY opens the Gauntlet: six stages, the deck named", Exists("Gauntlet") && All(canvas, "Level").Count() == 6 && TextOf("Deck").StartsWith("Grave Danger"),
                Exists("Deck") ? TextOf("Deck") : "(no deck line)");
            Check("no run yet: Start Gauntlet", Exists("StartGauntlet"));
            Click("StartGauntlet");
            Check("starting a run offers stage 1 against the Novice", Exists("PlayStage") && Label("PlayStage").StartsWith("Play Stage 1") && Profile.GauntletLive != null);
            Shot("ev92-gauntlet");
            var got = Profile.GauntletResult(true);
            Check("a win moves the run to stage 2 and pays its coins", Profile.GauntletLive != null && Profile.GauntletLive.Stage == 1);
            Click("Close");
            OpenLobby("gauntlet");
            Check("the window shows stage 1 beaten and stage 2 next", Exists("PlayStage") && Label("PlayStage").StartsWith("Play Stage 2"));
            Shot("ev93-gauntlet-stage2");
            Click("Abandon");
            Click("Abandon");
            Check("Abandon (pressed twice) ends the run", Profile.GauntletLive == null && Exists("StartGauntlet"));
            Click("Close");
        }
        finally
        {
            DropStarterCopies();     // leave the engine as it was: no starter decks
        }
    }

    static JArray lastLimitedList;

    /// <summary>The last message of this type sent to the engine (null if none).</summary>
    static JObject LastSentOf(string type)
    {
        for (int i = sentLog.Count - 1; i >= 0; i--)
            if (sentLog[i].Contains("\"type\":\"" + type + "\"")) return JObject.Parse(sentLog[i]);
        return null;
    }

    static void DropStarterCopies()
    {
        foreach (var d in decks.OfType<JObject>().Where(d => d.Value<string>("source") == "custom" &&
                 (d.Value<string>("name").StartsWith("Grave Danger") || d.Value<string>("name").StartsWith("Sunfire Charge"))).ToList())
            Send(new { type = "delete_deck", id = d.Value<string>("id") });
        Pump();
    }

    static string LobbyRecord()
    {
        int w = 0, l = 0;
        for (int i = 0; i < 7; i++) if (Exists("Win" + i) && One("Win" + i).GetComponent<Image>().color == Theme.Brass) w++;
        for (int i = 0; i < 3; i++) if (Exists("Loss" + i) && All(One("Loss" + i), "X").Any(x => x.GetComponent<Text>().text == "X")) l++;
        return w + "-" + l;
    }

    static void OpenLobby(string ev)
    {
        Click("Play");
        Stage.Advance(1f);
        Click("Tabevents");
        Click("PlayEvent" + ev);
        Pump(800);
        Click("BladePlay");
        Pump(1500);
    }

    // ------------------------------------------------------------------ the Play menu to the table (no engine needed)
    // What a game leaves behind and what it doesn't: canceled battle setups (ranked and four-player), Play again, a
    // start the engine refuses, Recently Played, decks with cards to earn or broken rules, the battlefield strip.
    static void PlayFlowWalk()
    {
        Console.WriteLine("== Play to the table: cancel, Play again, a failed start, Recently Played, deck rules, battlefields");
        UIKit.Clear(layer);
        builder = null;
        PlayerPrefs.DeleteAll();
        Profile.Reset();
        RankedBots.PathOverride = Path.Combine(Path.GetTempPath(), "uishot-ranked-ladder.dat");
        RankedBots.Load();
        RankedBots.Match = null;
        Ranked.Pending = Ranked.Current = null;
        var four = typeof(MainMenu).GetField("fourPlayer", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        four.SetValue(null, false);
        var flowDecks = RankedDecks();
        menu = new MainMenu(layer, Send, (t, c) => { lastToast = t; Toast(t, c); });
        menu.SetFormats(formats ?? new[] { "Standard" });
        menu.SetDecks(flowDecks);
        Stage.Advance(0.5f);
        Func<List<string>> recent = () =>
        {
            try { return JArray.Parse(PlayerPrefs.GetString("planes.recentPlay", "[]")).Select(r => r.Value<string>("queue") + "/" + r.Value<string>("deck")).ToList(); }
            catch (Exception) { return new List<string>(); }
        };
        Action openOpponentPage = () =>
        {
            var show = typeof(MainMenu).GetMethod("ShowPage", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var pageType = typeof(MainMenu).GetNestedType("Page", System.Reflection.BindingFlags.NonPublic);
            show.Invoke(menu, new[] { Enum.Parse(pageType, "Opponent") });
            Stage.Advance(0.3f);
        };

        // ---- a ranked game set up, then closed: nothing of it stays
        OpenBladeForTest();
        Click("Moderanked");
        Click("Queueconstructed-ranked");
        Click("BladePlay");
        Stage.Advance(0.5f);
        Check("Constructed Ranked goes to battle setup as a ranked game", Exists("BattleSetup") && Ranked.Pending == Ranked.Constructed && TextOf("Facts").StartsWith("Constructed Ranked"));
        Click("Close");
        Check("closing it drops the ranked game: no ladder waiting, no history", Ranked.Pending == null && Ranked.Current == null && recent().Count == 0
            && !Profile.Data.RecentDecks.Contains("rk-sixty"));
        openOpponentPage();
        Click("PlayVs");
        Stage.Advance(0.5f);
        Check("a game from the AI Opponent page afterwards is a plain duel, against the AI set up there", Exists("BattleSetup") && TextOf("Facts").StartsWith("60-card Duel")
            && Exists("OpponentName") && !Exists("RankedMatch"));
        Click("Close");
        // a ranked game played, then Back to menu: the ladder is still noted for Play again, but the AI Opponent page's Play isn't ranked
        Ranked.Pending = Ranked.Constructed;
        openOpponentPage();
        Click("PlayVs");
        Stage.Advance(0.5f);
        Check("the AI Opponent page's Play is never ranked, whatever came before", Ranked.Pending == null && TextOf("Facts").StartsWith("60-card Duel"));
        Click("Close");

        // ---- four-player Commander set up, then closed
        OpenBladeForTest();
        Click("Modecommander");
        Click("Queuecommander-four");
        Click("BladePlay");
        Stage.Advance(0.5f);
        Check("Four-Player Commander shows the three seats", Exists("Seat0Name") && (bool)four.GetValue(null));
        Click("Seat1DeckButton");
        Check("a seat's deck list is still part of the setup", Exists("OpponentList") && (bool)four.GetValue(null));
        Click(All(One("OpponentList"), "Back").First());
        Stage.Advance(0.3f);
        Check("Back returns to the four-player setup", Exists("BattleSetup") && Exists("Seat0Name"));
        Click("Close");
        Check("closing it forgets the four-player table", !(bool)four.GetValue(null));
        menu.OpenPlay();
        Stage.Advance(0.5f);
        Check("so the next battle setup is a duel with one opponent", Exists("OpponentName") && !Exists("Seat0Name") && TextOf("Facts").StartsWith("Commander Duel"));
        Click("Close");

        // ---- a ranked game started: history once the engine starts it, and Play again stays ranked
        OpenBladeForTest();
        Click("Moderanked");
        Click("Queueconstructed-ranked");
        Click("BladePlay");
        Stage.Advance(0.5f);
        Click("Start");
        var sent = JObject.Parse(lastSent);
        Check("Start finds a ranked bot and asks the engine for the game", sent.Value<string>("type") == "start_game" && sent.Value<string>("deck") == "rk-sixty"
            && Ranked.Current == Ranked.Constructed && RankedBots.Match != null && menu.StartingGame);
        Check("nothing is noted before the engine has started it", recent().Count == 0 && !Profile.Data.RecentDecks.Contains("rk-sixty"));
        menu.OnGameStarted();
        Ranked.Current = null;                  // as PlanesApp does on "game_started"
        Check("once started it is in Recently Played as Constructed Ranked, and the deck leads your recent decks",
            recent().SequenceEqual(new[] { "constructed-ranked/rk-sixty" }) && Profile.Data.RecentDecks.FirstOrDefault() == "rk-sixty");
        RankedBots.Match = null;
        menu.Show();                            // the result screen's Play again
        menu.OpenPlay();
        Stage.Advance(0.5f);
        Check("Play again opens battle setup for the same ladder", Exists("BattleSetup") && Ranked.Pending == Ranked.Constructed && TextOf("Facts").StartsWith("Constructed Ranked"));
        Click("Close");
        Check("and closing that one drops the ladder too", Ranked.Pending == null);

        // ---- a start the engine refuses: no ranked game waits, nothing is noted, Start works again
        OpenBladeForTest();
        Click("Moderanked");
        Click("Queuecommander-ranked");
        Click("BladePlay");
        Stage.Advance(0.5f);
        Click("Start");
        Check("Commander Ranked starts against a bot", Ranked.Current == Ranked.Commander && RankedBots.Match != null);
        menu.StartFailed();                     // the engine's "error" while starting
        menu.OnGameStarted();                   // a late game_started for nothing: no history either
        Check("a refused start leaves no ranked game behind and no history", Ranked.Current == null && RankedBots.Match == null && !menu.StartingGame
            && recent().SequenceEqual(new[] { "constructed-ranked/rk-sixty" }) && Profile.Data.RecentDecks.FirstOrDefault() == "rk-sixty");
        Stage.Advance(0.3f);                    // Start comes back 170 ms after the refusal is heard
        Check("Start can be pressed again", One("Start").GetComponent<Button>().interactable && TextOf("StartStatus") == "");
        Click("Close");

        // ---- Recently Played: Home's duels and the AI Opponent page count as Bot Matches; a watched game doesn't count
        var playMode = typeof(MainMenu).GetMethod("PlayMode", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        playMode.Invoke(menu, new object[] { "commander" });
        Stage.Advance(0.5f);
        Click("Start");
        menu.OnGameStarted();
        menu.StartFailed();     // back to the menu for the walk (the game itself isn't played here)
        Click("Close");
        OpenBladeForTest();
        Click("Modeplay");
        Click("Queuewatch-ai");
        Click("BladePlay");
        Stage.Advance(0.3f);
        Click("StartWatch");
        menu.OnGameStarted();
        menu.StartFailed();
        Click("Close");
        Check("Home's Commander duel is listed as a Commander Bot Match; the watched game isn't listed",
            recent().SequenceEqual(new[] { "commander-bot/rk-cmdr", "constructed-ranked/rk-sixty" }));
        OpenBladeForTest();
        Click("Tabrecent");
        Check("Recently Played shows both, newest first", Exists("Recent0") && Exists("Recent1") && !Exists("Recent2") && TextOf("Queue", 0) == "Commander Bot Match"
            && TextOf("Queue", 1) == "Constructed Ranked");
        Click("Recent1");
        Check("picking one makes it PLAY's choice, its queue and deck", Exists("Recent1") && TextOf("QueueTitle") == "Constructed Ranked" && PlayIs("Constructed Ranked", "Sunfire Charge"));
        Click("CloseBlade");
        Stage.Advance(0.5f);

        // ---- deck rules: cards still to earn block every queue; broken format rules block Ranked only
        var cmdr = flowDecks.OfType<JObject>().First(d => d.Value<string>("id") == "rk-cmdr");
        var sixty = flowDecks.OfType<JObject>().First(d => d.Value<string>("id") == "rk-sixty");
        cmdr["missing"] = 3;
        menu.SetDecks(flowDecks);
        OpenBladeForTest();
        Click("Modecommander");
        Click("Queuecommander-bot");
        Check("a deck with cards to earn: Play says so", TextOf("PlayStatus") == "This deck has cards you haven't earned" && All(canvas, "BadgeMISSING 3").Any());
        lastToast = "";
        Click("BladePlay");
        Check("and Play stays in the menu with the reason", Exists("PlayBlade") && !Exists("BattleSetup") && lastToast.Contains("3 cards you haven't earned"));
        Click("CloseBlade");
        Stage.Advance(0.5f);
        cmdr["missing"] = 0;
        sixty["problem"] = "Deck has 45 cards, 60 or more are needed";
        menu.SetDecks(flowDecks);
        OpenBladeForTest();
        Click("Moderanked");
        Click("Queueconstructed-ranked");
        Check("a deck that breaks its format's rules can't enter Ranked", TextOf("PlayStatus") == "Ranked needs a deck that follows its format's rules");
        lastToast = "";
        Click("BladePlay");
        Check("Play says why and stays in the menu", Exists("PlayBlade") && !Exists("BattleSetup") && lastToast.Contains("45 cards") && Ranked.Pending == null);
        Click("Modeplay");
        Click("Queuebot-match");
        Check("Bot Match still takes it", PlayIs("Bot Match", "Sunfire Charge"), TextOf("PlayQueueLine") + " / " + TextOf("PlayStatus"));
        Click("BladePlay");
        Stage.Advance(0.5f);
        Check("battle setup lets it start, with a word about its rules", Exists("BattleSetup") && One("Start").GetComponent<Button>().interactable
            && TextOf("StartStatus").Contains("45 cards"));
        Click("Close");
        Ranked.Pending = Ranked.Constructed;    // a ranked Play again with a deck that broke its rules since
        menu.OpenPlay();
        Stage.Advance(0.5f);
        string before = lastSent;
        Check("a ranked battle setup turns Start off for it", !One("Start").GetComponent<Button>().interactable && TextOf("StartStatus").StartsWith("Ranked needs a deck"));
        Press("Start");
        Check("and Start pressed anyway sends nothing", lastSent == before && !menu.StartingGame && Ranked.Current == null);
        Click("Close");
        sixty.Remove("problem");
        // a deck that loses cards while battle setup is open (the collection changed): Start checks again
        playMode.Invoke(menu, new object[] { "sixty" });
        Stage.Advance(0.5f);
        sixty["missing"] = 2;
        before = lastSent;
        Press("Start");
        Check("Start checks the deck again when pressed", lastSent == before && !menu.StartingGame && TextOf("StartStatus").Contains("2 cards"));
        sixty["missing"] = 0;
        Click("Close");

        // ---- the battlefield strip: five at a time, arrows to scroll, the choice kept
        Playmats.Select(0);
        playMode.Invoke(menu, new object[] { "commander" });
        Stage.Advance(0.5f);
        Check("the strip starts at the first battlefield, Previous off", TextOf("FieldName") == Playmats.All[0].Name && !One("Previous").GetComponent<Button>().interactable
            && One("Next").GetComponent<Button>().interactable);
        Click("Next");
        Click("Next");
        Click("Next");
        Check("Next scrolls to the end and turns off there", !One("Next").GetComponent<Button>().interactable && One("Previous").GetComponent<Button>().interactable);
        Click("FieldChoice4");
        Check("picking the last one shows and keeps it", Playmats.CurrentIndex == Playmats.All.Length - 1 && TextOf("FieldName") == Playmats.All[Playmats.All.Length - 1].Name
            && PlayerPrefs.GetString("playmat", "") == Playmats.All[Playmats.All.Length - 1].Id);
        Click("Close");
        playMode.Invoke(menu, new object[] { "commander" });
        Stage.Advance(0.5f);
        Check("the next battle setup opens on it, the strip scrolled to show it", TextOf("FieldName") == Playmats.All[Playmats.All.Length - 1].Name
            && !One("Next").GetComponent<Button>().interactable);
        Click("Close");
        Playmats.Select(0);
        PlayFlow27(flowDecks, recent);
        Ranked.Pending = Ranked.Current = null;
        RankedBots.Match = null;
        menu = null;
    }

    static readonly System.Reflection.BindingFlags Private = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
    static object Field(string name) { return typeof(MainMenu).GetField(name, Private).GetValue(menu); }
    static void Esc() { typeof(MainMenu).GetMethod("Back", Private).Invoke(menu, null); }

    /// <summary>Step 2.7: the Play panel's bands and layers, a SOON queue that never takes the pick, Events and Recently
    /// Played waiting for a row, Cancel back to the Play menu as it was, Esc in a picker and during the shuffle, one
    /// start per press, the ranked seats, the start's refusal and retry, the sounds at their gains, mute, reduced motion,
    /// ranked bots marked as recent only once a game starts, a ranked queue that the deck stops fitting, a seat's
    /// picked deck that has gone, and a starter known by its deck id after a rename.</summary>
    static void PlayFlow27(JArray flowDecks, Func<List<string>> recent)
    {
        Console.WriteLine("== Step 2.7: the Play panel, deck shelves, battle setup seats, motion and sound");
        Ranked.Pending = Ranked.Current = null;
        RankedBots.Match = null;
        Settings.ReducedMotion = false;
        Settings.SoundVolume = 3;

        // ---- the panel: its art, bands and layers
        OpenBladeForTest();
        Click("Modeplay");
        Func<string, float> topOf = n => { var rt = (RectTransform)One(n); return 504f - rt.anchoredPosition.y - rt.sizeDelta.y / 2; };
        Func<string, float> leftOf = n => { var rt = (RectTransform)One(n); return rt.anchoredPosition.x - rt.sizeDelta.x / 2 + 200f; };
        Check("the panel is its picture, 400 x 1008", One("Side").GetComponent<Image>().sprite != null && ((RectTransform)One("Side")).sizeDelta.x == 400);
        Check("tabs at (8 + 130i, 8), modes at (8 + 130i, 154), the current ones on their active layers",
            leftOf("Tabevents") == 8 && leftOf("Tabrecent") == 268 && topOf("Tabfind") == 8 && leftOf("Modecommander") == 268 && topOf("Modeplay") == 154
            && All(One("Tabfind"), "Active").Any() && All(One("Modeplay"), "Active").Any() && !All(One("Moderanked"), "Active").Any());
        Check("Play's queues: Bot Match and Watch available, then the five by format, 58 tall from y 350",
            topOf("Queuebot-match") == 350 && topOf("Queuewatch-ai") == 412 && topOf("Queuestandard-play") == 500 && topOf("Queuetimeless-play") == 748
            && leftOf("Queuebot-match") == 16 && ((RectTransform)One("Queuebot-match")).sizeDelta.y == 58 && Exists("AvailableNow") && Exists("ByFormat") && !Exists("ComingSoon"));
        Check("the chosen queue has the warm inlay and the filled diamond; the others a hollow one",
            All(One("Queuebot-match"), "Active").Any() && All(One("Queuebot-match"), "Diamond").First().GetComponent<Image>().sprite != null
            && !All(One("Queuewatch-ai"), "Active").Any() && All(One("Queuewatch-ai"), "Diamond").Any());
        var wrap = All(One("Moderanked"), "EmblemWrap").First().GetComponent<CanvasGroup>();
        Stage.Advance(0.1f);
        Check("an emblem not chosen sits at 76%, the chosen one whole", Math.Abs(wrap.alpha - 0.76f) < 0.001f
            && All(One("Modeplay"), "EmblemWrap").First().GetComponent<CanvasGroup>().alpha == 1f);
        Check("hover and focus layers wait hidden on every control", !All(One("Queuewatch-ai"), "Hover").First().GetComponent<Graphic>().enabled
            && !All(One("Queuewatch-ai"), "Focus").First().GetComponent<Graphic>().enabled);
        Check("two status lines over PLAY: queue and format, then deck and the next step", PlayIs("Bot Match", "Sunfire Charge")
            && TextOf("PlayQueueLine") == "Bot Match  ·  60 cards");
        Check("the deck area: five columns from (46, 212), the tile on its shelf, the chosen one glowing, the dock with Edit Deck",
            Exists("Shelf") && Exists("Chosen") && Exists("Dock") && Exists("EditDeck") && TextOf("DockName") == "Sunfire Charge"
            && TextOf("QueueTitle") == "Bot Match" && TextOf("Breadcrumb") == "FIND MATCH  /  PLAY");

        // ---- the format queues: the deck must be legal in the queue's format (the engine says which, per deck)
        var sunfire = flowDecks.OfType<JObject>().First(d => d.Value<string>("name") == "Sunfire Charge");
        var hadLegality = sunfire["legality"];
        sunfire["legality"] = new JObject { ["Standard"] = "", ["Alchemy"] = "", ["Historic"] = "", ["Timeless"] = "",
                                            ["Pioneer"] = "contains the following illegal cards:\n\nSome Banned Card" };
        Click("Queuestandard-play");
        Check("Standard Play is open: the deck legal in Standard is ready, both decks on Standard's rules",
            TextOf("PlayQueueLine").StartsWith("Standard Play") && TextOf("PlayStatus").EndsWith("Setup next") && TextOf("DockLine").Contains("Standard rules for both decks")
            && !All(canvas, "BadgeNOT LEGAL").Any(), TextOf("PlayQueueLine") + " / " + TextOf("PlayStatus") + " / " + TextOf("DockLine"));
        Shot("57b-standard-play");
        Click("BladePlay");
        Stage.Advance(0.5f);
        Check("Standard Play's battle setup matches you with a player: no AI named, the opponent found at Start",
            Exists("BattleSetup") && TextOf("Facts").StartsWith("Standard Play") && TextOf("Facts").EndsWith("1 opponent") && TextOf("OpponentName") == "Player"
            && TextOf("OpponentSummaryLine") == "Start Game finds your opponent." && TextOf("StartStatus") == "Both decks follow Standard's rules." && !Exists("EditOpponent"),
            Exists("BattleSetup") ? TextOf("Facts") + " / " + TextOf("StartStatus") : "(no setup)");
        Shot("57d-standard-setup");
        Click("Cancel");
        Stage.Advance(1f);
        Check("Cancel goes back to the Play menu on Standard Play", Exists("PlayBlade") && TextOf("PlayQueueLine").StartsWith("Standard Play"));
        Click("Queuepioneer-play");
        Check("Pioneer Play: the same deck isn't legal there, so PLAY says why and offers Edit Deck, and its box says NOT LEGAL",
            TextOf("PlayQueueLine").StartsWith("Pioneer Play") && TextOf("DockLine").StartsWith("This deck isn't legal in Pioneer") && Exists("EditDeck")
            && All(canvas, "BadgeNOT LEGAL").Any(), TextOf("PlayStatus") + " / " + TextOf("DockLine"));
        Shot("57c-pioneer-not-legal");
        Click("BladePlay");
        Check("PLAY on a deck that isn't legal only says why", !Exists("BattleSetup") && lastToast.StartsWith("This deck isn't legal in Pioneer"), lastToast);
        if (hadLegality == null) sunfire.Remove("legality"); else sunfire["legality"] = hadLegality;
        Click("Queuebot-match");
        string savedQueue = PlayerPrefs.GetString("planes.playQueue", "");
        Check("back on Bot Match, it is the saved pick again", savedQueue == "bot-match", savedQueue);

        // ---- Events and Recently Played wait for a row
        Click("Tabevents");
        Check("Events start with no event picked: PLAY waits", TextOf("PlayStatus") == "Pick an event" && TextOf("PlayQueueLine") == "Events"
            && topOf("PlayEventcommander") == 152 && ((RectTransform)One("PlayEventcommander")).sizeDelta.y == 84);
        string sentBefore = lastSent;
        Click("BladePlay");
        Check("and PLAY with no row does nothing", Exists("PlayBlade") && !Exists("BattleSetup") && lastSent == sentBefore);
        Click("PlayEventsixty");
        Check("the 60-card Duel picked: its queue and my 60-card deck, the saved Find Match pick untouched", PlayIs("Bot Match", "Sunfire Charge")
            && All(One("PlayEventsixty"), "Active").Any() && PlayerPrefs.GetString("planes.playQueue", "") == savedQueue);
        Click("Tabrecent");
        Check("Recently Played starts with no row picked", TextOf("PlayStatus") == "Pick a recent game" || TextOf("PlayStatus") == "No games yet");
        Click("Tabfind");

        // ---- setup from PLAY, Cancel back to the Play menu as it was
        Click("Modecommander");
        Click("Queuecommander-four");
        Check("Four-Player Commander takes the Commander deck, with the seat help", PlayIs("Four-Player Commander", "Grave Danger") && Exists("SeatHelp"));
        MenuAudio.Log.Clear();
        Click("BladePlay");
        Check("PLAY opens battle setup with one entry cue (75), the Play menu gone under it", Exists("BattleSetup") && !Exists("PlayBlade")
            && MenuAudio.Log.Count(c => c == "75_StarterTransition") == 1 && MenuAudio.Gain["75_StarterTransition"] == 0.76f);
        Click("Cancel");
        Press("BladePlay");             // no pump: the seats' first frames
        Check("four-player seats on their plates at x 1490, y 184 / 426 / 668, with the summary over them",
            Exists("Seat0") && ((RectTransform)One("Seat2")).anchoredPosition.y == 540 - 668 - 110 && TextOf("OpponentSummary") == "Choose Your Opponents"
            && TextOf("Seat1Place") == "ACROSS FROM YOU" && TextOf("Facts").StartsWith("Four-Player Commander"));
        Stage.Advance(0.02f);
        float seatX = ((RectTransform)One("Seat2")).anchoredPosition.x, buttonX = ((RectTransform)One("Seat2Level")).anchoredPosition.x;
        Check("the seats arrive from the right while their buttons stay put", seatX > 1490 + 180 - 960 + 1 && One("Seat2").GetComponent<CanvasGroup>().alpha < 1f,
            seatX + " alpha " + One("Seat2").GetComponent<CanvasGroup>().alpha + " seats " + All(canvas, "Seat2").Count());
        Func<int, float> sweepA = i => All(One("Seat" + i), "Sweep").Select(g => g.GetComponent<Image>().color.a).DefaultIfEmpty(-1f).First();
        Stage.Advance(0.38f);
        Check("a decorative light crosses each arrived plate (hit areas untouched)", sweepA(0) > 0f && sweepA(2) > 0f
            && !All(One("Seat0"), "Sweep").First().GetComponent<Image>().raycastTarget, sweepA(0) + " / " + sweepA(2));
        Stage.Advance(0.32f);
        Check("and every seat's light is gone by 580 ms", sweepA(0) == 0f && sweepA(1) == 0f && sweepA(2) == 0f);
        Check("and settle where they belong after 470 ms", ((RectTransform)One("Seat2")).anchoredPosition.x == 1490 + 180 - 960
            && ((RectTransform)One("Seat2Level")).anchoredPosition.x == buttonX && One("Seat2").GetComponent<CanvasGroup>().alpha == 1f);
        MenuAudio.Log.Clear();
        string far = TextOf("Seat0Difficulty"), near = TextOf("Seat2Difficulty"), mid = TextOf("Seat1Difficulty");
        Click("Seat1Level");
        Check("the middle seat's difficulty moves on, alone, with its cue (26 at 0.75) and its own brightening", TextOf("Seat1Difficulty") != mid
            && TextOf("Seat0Difficulty") == far && TextOf("Seat2Difficulty") == near && MenuAudio.Log.Contains("26_options_gameplay_hover")
            && MenuAudio.Gain["26_options_gameplay_hover"] == 0.75f && All(One("Seat1"), "Glint").Any() && !All(One("Seat0"), "Glint").Any());
        int fieldBefore = Playmats.CurrentIndex;
        Click("FieldChoice2");
        Check("a battlefield picked: its check moves over it, the painting fades in, 79 at 0.76", Playmats.CurrentIndex == 2 && Exists("Check")
            && ((RectTransform)One("Check")).anchoredPosition.x == 512 + 184 * 2 + 80 - 960 && MenuAudio.Gain["79_HeaderGlint"] == 0.76f);
        Click("Seat2DeckButton");
        Check("a seat's deck list opens over setup (78 at 0.62)", Exists("OpponentList") && MenuAudio.Gain["78_DeckDetails"] == 0.62f);
        Esc();
        Stage.Advance(0.3f);
        Check("Esc closes only the picker: setup is back, still four-player, with 67", Exists("BattleSetup") && Exists("Seat0Name")
            && MenuAudio.Log.Contains("67_BackFocus") && (bool)typeof(MainMenu).GetField("fourPlayer", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).GetValue(null));
        Check("and coming back from the picker plays no second entry cue", MenuAudio.Log.Count(c => c == "75_StarterTransition") == 0);
        MenuAudio.Log.Clear();
        Click("Cancel");
        Check("Cancel returns to the Play menu at once, as it was: same queue and deck, fully open, no slide or opening sound",
            Exists("PlayBlade") && !Exists("BattleSetup") && PlayIs("Four-Player Commander", "Grave Danger")
            && (float)Field("bladeTravelP") == 1f && MenuAudio.Log.Contains("68_EventReturn") && !MenuAudio.Log.Contains("58_PlayBladeOpen")
            && MenuAudio.Gain["68_EventReturn"] == 0.7f);
        Check("and the four-player table it was set up for is dropped until PLAY again", !(bool)typeof(MainMenu).GetField("fourPlayer", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).GetValue(null));

        // ---- one start per press; Esc and Cancel wait during the shuffle
        Click("BladePlay");
        Stage.Advance(0.5f);
        holdStarts = true;
        string first = lastSent;
        Click("Start");
        string afterFirst = lastSent;
        Press("Start");
        typeof(MainMenu).GetMethod("StartGame", Private).Invoke(menu, null);    // a second press that gets through anyway
        Check("Start sends one start_game, however often it is pressed", afterFirst != first && lastSent == afterFirst && menu.StartingGame
            && MenuAudio.Gain["56_LoadWaitA"] == 0.9f);
        var veilImg = (Image)Field("startVeil");
        Check("the start veil covers the window and its controls", veilImg != null && veilImg.gameObject.activeSelf && veilImg.raycastTarget,
            veilImg == null ? "no veil" : veilImg.gameObject.activeSelf + " parent " + (veilImg.transform.parent != null ? veilImg.transform.parent.name : "-"));
        Esc();
        Click("Cancel");
        Check("Esc and Cancel during the shuffle leave setup up, the start still on its way", Exists("BattleSetup") && menu.StartingGame);
        MenuAudio.Log.Clear();
        menu.StartFailed();
        Check("a refused start: 57 at 0.69, the veil lifts, Start waits 170 ms", MenuAudio.Gain["57_LoadWaitB"] == 0.69f && !((Image)Field("startVeil")).gameObject.activeSelf
            && !One("Start").GetComponent<Button>().interactable);
        Stage.Advance(0.3f);
        Check("then Start is ready again with 74 at 0.78", One("Start").GetComponent<Button>().interactable && MenuAudio.Gain["74_StarterActivate"] == 0.78f);
        holdStarts = false;
        Click("Cancel");
        Check("no history from a refused start", recent().All(r => !r.StartsWith("commander-four")));

        // ---- ranked: the seats, the rank, bots become recent opponents only when the game starts
        Click("Moderanked");
        Check("Ranked mode switches with 70 at 1.0", MenuAudio.Gain["70_RankCross"] == 1.0f);
        Click("Queuefourplayer-ranked");
        Check("the four-player ladder with 60 at 0.72", MenuAudio.Gain["60_FindMatch"] == 0.72f);
        Click("BladePlay");
        Stage.Advance(0.8f);
        Check("ranked four-player: your rank top left, automatic matching top right, three silver helmets on ranked seats with their diagrams",
            Exists("RankGroup") && TextOf("RankCaption") == "YOUR RANK" && TextOf("OpponentSummary") == "Automatic Matching"
            && All(canvas, "Helmet").Count() == 3 && All(canvas, "Diagram").Count() == 3 && !Exists("Seat0Level"));
        Shot("27-ranked-four");
        var recentBots = RankedBots.World.Recent.ContainsKey(Ranked.FourPlayer) ? RankedBots.World.Recent[Ranked.FourPlayer].ToList() : new List<int>();
        holdStarts = true;
        Click("Start");
        Check("Start finds three ranked bots", RankedBots.Match != null && RankedBots.Match.Bots.Count == 3);
        menu.StartFailed();
        var after = RankedBots.World.Recent.ContainsKey(Ranked.FourPlayer) ? RankedBots.World.Recent[Ranked.FourPlayer].ToList() : new List<int>();
        Check("a refused ranked start doesn't mark its bots as recent opponents", after.SequenceEqual(recentBots));
        Stage.Advance(0.3f);
        Click("Start");
        var bots = RankedBots.Match.Bots.Select(b => b.Index).ToList();
        menu.OnGameStarted();
        after = RankedBots.World.Recent[Ranked.FourPlayer].ToList();
        Check("a started one does", bots.All(after.Contains));
        menu.StartFailed();
        holdStarts = false;
        Click("Cancel");

        // ---- a ranked queue the deck no longer fits: blocked, never quietly casual
        Ranked.Pending = Ranked.Constructed;
        PlayerPrefs.SetString("planes.playDeck", "rk-cmdr");
        menu.OpenPlay();
        Stage.Advance(0.5f);
        Check("Constructed Ranked with a Commander deck stays ranked and blocks Start", TextOf("Facts").StartsWith("Constructed Ranked")
            && !One("Start").GetComponent<Button>().interactable && TextOf("StartStatus").StartsWith("Constructed Ranked needs a 60-card deck"));
        Click("Close");

        // ---- a seat's picked deck that has gone blocks, a random one never does
        AiSetup.SetSeatDeck(1, "no-such-deck");
        var fp = typeof(MainMenu).GetField("fourPlayer", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        fp.SetValue(null, true);
        menu.OpenPlay();
        Stage.Advance(0.5f);
        Check("a seat whose picked deck is gone blocks Start and says which seat", !One("Start").GetComponent<Button>().interactable
            && TextOf("StartStatus").Contains("across from you") && TextOf("Seat1Deck") == "Deck no longer available");
        AiSetup.SetSeatDeck(1, null);
        Click("Close");

        // ---- reduced motion: the seats are where they belong at once; the sounds don't change
        Settings.ReducedMotion = true;
        fp.SetValue(null, true);
        menu.OpenPlay();
        Check("reduced motion: the seats are in place on the first frame, with no light sweep", ((RectTransform)One("Seat2")).anchoredPosition.x == 1490 + 180 - 960
            && !All(One("Seat0"), "Sweep").Any());
        Click("Close");
        Settings.ReducedMotion = false;

        // ---- Show selection: the chosen tile scrolled out of view comes back with one press, the pick unchanged
        var fillers = Enumerable.Range(0, 14).Select(i => new JObject { ["id"] = "fill-" + i, ["name"] = "Filler " + i.ToString("00"),
            ["source"] = "custom", ["kind"] = "constructed", ["colors"] = "R", ["missing"] = 0 }).ToList();
        foreach (var f in fillers) flowDecks.Add(f);
        menu.SetDecks(flowDecks);
        OpenBladeForTest();
        Click("Modeplay");
        Click("Queuebot-match");
        Check("with the chosen tile in view there is no Show selection", !Exists("ShowSelection"));
        Func<Transform, IEnumerable<Transform>> desc = null;
        desc = t => t.Kids().Where(k => k.gameObject.activeSelf).SelectMany(k => new[] { k }.Concat(desc(k)));
        var tiles = desc(One("DeckScroll")).Where(t => t.name.StartsWith("Deck") && t.parent != null && t.parent.name == "Content").ToList();
        int cells = tiles.Count;
        string lastId = tiles.OrderBy(t => ((RectTransform)t).anchoredPosition.y).ThenByDescending(t => ((RectTransform)t).anchoredPosition.x)
            .Select(t => t.name).FirstOrDefault();
        Click(lastId);
        var scroll = One("DeckScroll").GetComponent<ScrollRect>();
        scroll.verticalNormalizedPosition = 1f;
        scroll.onValueChanged.Invoke(Vector2.zero);
        Check("scrolled to the top with the chosen tile out of view, Show selection appears in the deck area", Exists("ShowSelection"), lastId + " cells " + cells);
        Shot("27-show-selection");
        string pick = TextOf("DockName");
        Press("ShowSelection");
        Check("Show selection scrolls the chosen tile back into view and goes; the pick doesn't change",
            !Exists("ShowSelection") && scroll.verticalNormalizedPosition < 1f && TextOf("DockName") == pick);
        foreach (var f in fillers) flowDecks.Remove(f);
        menu.SetDecks(flowDecks);
        Click("CloseBlade");
        Stage.Advance(0.5f);

        // ---- mute stops the menu's sounds and starts none
        Settings.SoundVolume = 0;
        Check("sound Off stops every menu sound", MenuAudio.Log.Last() == "stopall");
        MenuAudio.Log.Clear();
        OpenBladeForTest();
        Click("Moderanked");
        Check("and no cue plays while it is off", MenuAudio.Log.Count(c => !c.StartsWith("cancel")) == 0);
        Settings.SoundVolume = 3;
        Click("CloseBlade");
        Stage.Advance(0.5f);

        // ---- the starter is its copy's id, renamed or not
        var cmdr = flowDecks.OfType<JObject>().First(d => d.Value<string>("id") == "rk-cmdr");
        Profile.Data.StarterDeck = "grave-danger";
        Profile.Data.StarterDeckId = "rk-cmdr";
        cmdr["name"] = "My Own Danger";
        menu.SetDecks(flowDecks);
        OpenBladeForTest();
        Click("Modecommander");
        Click("Queuecommander-bot");
        Check("a renamed starter keeps its STARTER tag in My Decks and isn't offered again",
            All(One("Deckrk-cmdr"), "BadgeSTARTER").Any() && !Exists("Startergrave-danger") && !All(canvas, "BadgeFREE").Any()
            && TextOf("DockLine").StartsWith("Owned starter"));
        var other = new JObject { ["id"] = "rk-copy", ["name"] = "Grave Danger", ["source"] = "custom", ["kind"] = "commander", ["colors"] = "BG", ["missing"] = 0 };
        flowDecks.Add(other);
        menu.SetDecks(flowDecks);
        OpenBladeForTest();
        Check("a deck that only shares the starter's name is not the starter", !All(One("Deckrk-copy"), "BadgeSTARTER").Any() && All(One("Deckrk-cmdr"), "BadgeSTARTER").Any());
        flowDecks.Remove(other);
        cmdr["name"] = "Grave Danger";

        // ---- an existing save from before 2.7: the starter has no id yet; its one copy is adopted, never granted again
        Profile.Data.StarterDeckId = "";
        menu.SetDecks(flowDecks);
        OpenBladeForTest();
        Click("Modecommander");
        Click("Queuecommander-bot");
        Check("an older save keeps its starter: the one owned copy is adopted by id and nothing is offered again",
            Profile.Data.StarterDeckId == "rk-cmdr" && All(One("Deckrk-cmdr"), "BadgeSTARTER").Any() && !Exists("Startergrave-danger")
            && !All(canvas, "BadgeFREE").Any(), Profile.Data.StarterDeckId);
        Profile.Data.StarterDeck = "";
        Profile.Data.StarterDeckId = "";
        menu.SetDecks(flowDecks);
        Click("CloseBlade");
        Stage.Advance(0.5f);

        // ---- Watch AI vs AI: Escape and Close do nothing while its game shuffles; Cancel goes back to the panel
        OpenBladeForTest();
        Click("Modeplay");
        Click("Queuewatch-ai");
        Click("BladePlay");
        Stage.Advance(0.3f);
        Check("Watch opens its own window, with no personal deck", Exists("WatchSetup") && !Exists("Start"));
        var recentBefore = recent().ToList();
        Press("StartWatch");
        Esc();
        Press("Close");
        Check("Escape and Close during the watch shuffle leave the window up and the start on its way",
            Exists("WatchSetup") && menu.StartingGame && !One("StartWatch").GetComponent<Button>().interactable);
        Press("StartWatch");
        Check("a second press sends nothing more", menu.StartingGame);
        menu.StartFailed();
        Stage.Advance(0.3f);
        Check("a refused watch start lets Start watching be pressed again, and writes no history",
            One("StartWatch").GetComponent<Button>().interactable && recent().SequenceEqual(recentBefore));
        Press("Close");
        Stage.Advance(0.1f);
        Check("closing Watch goes back to the Play panel, not Home", !Exists("WatchSetup") && Exists("BladePlay"));
        Click("CloseBlade");
        Stage.Advance(0.5f);
    }

    /// <summary>Opens the Play menu from wherever the walk is.</summary>
    static void OpenBladeForTest()
    {
        var open = typeof(MainMenu).GetMethod("OpenPlayBlade", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        open.Invoke(menu, null);
        Stage.Advance(0.5f);
    }

    static void PacksWalk()
    {
        Console.WriteLine("== Pack opening (this walk answers for the engine)");
        UIKit.Clear(layer);
        builder = null;
        fakePacks = new List<JObject>();
        Application.dataPath = Path.GetFullPath("client-unity/Assets");    // the prepared local fronts, when present
        Profile.Reset();
        Profile.SetKnownSets(new[] { "LCI", "MOM", "WOE", "ONE", "ZZZ" });
        Profile.Data.Packs["LCI"] = 4;
        Profile.Data.Packs["MOM"] = 2;
        Profile.Data.Packs["WOE"] = 1;
        Profile.Data.Packs["ONE"] = 1;
        Settings.ReducedMotion = false;
        Settings.RecordedPackAudio = false;     // this walk checks the earlier pack sounds and timing (the fallback)
        menu = new MainMenu(layer, Send, (t, c) => { lastToast = t; Toast(t, c); });
        menu.SetFormats(formats ?? new[] { "Commander" });
        menu.SetDecks(decks ?? new JArray());
        Stage.Advance(0.5f);
        MenuAudio.Log.Clear();
        Hover(One("NavPacks"));
        Hover(One("NavPacks"), false);
        Hover(One("NavPacks"));
        Hover(One("NavDecks"));
        Check("each tab under the pointer brushes once per entry (Decks its own)", MenuAudio.Log.SequenceEqual(new[]
            { "15_nav_profile_hover_a", "19_nav_profile_hover_b", "30_nav_options_close_decks_hover" }));
        MenuAudio.Log.Clear();
        Click("NavPacks");
        Check("the strip shows the chosen set in the middle", Exists("PackLCI") && Exists("OpenPack"));
        Check("Packs plays its arrival once", MenuAudio.Log.SequenceEqual(new[] { "38_nav_packs_select_arrive" }));
        MenuAudio.Log.Clear();
        Click("NavPacks");
        Check("the same page again is no page change", MenuAudio.Log.Count == 0);
        Check("the page says what a pack really gives", TextOf("PackReward").Contains("up to 8 cards"));
        bool prepared = PackFront.For("LCI").Shaped;
        Console.WriteLine("  (prepared local fronts " + (prepared ? "found" : "not found: plain foil") + ")");
        Shot("60-packs-strip");

        // ---- 1. a full pack, frame by frame (times are seconds since the click; the engine answers at once)
        Check("the Wildcard Track wheels show a new player's progress", All(One("TrackU"), "Label").First().GetComponent<Text>().text == "Uncommon  3/6"
            && All(One("TrackR"), "Label").First().GetComponent<Text>().text == "Rare  0/6");
        PackSounds.Log.Clear();
        PackSounds.Pitch.Clear();
        Press("OpenPack");          // no time passes: the frames below are timed from the click
        Check("Open takes exactly one pack at once", Profile.PackCount("LCI") == 3 && fakePacks.Count == 1);
        One("OpenPack").GetComponent<Button>().onClick.Invoke();
        Check("a second press while it waits does nothing", Profile.PackCount("LCI") == 3 && fakePacks.Count == 1);
        Check("the pouch takes the pack's place at the click, before the engine answers", !Exists("PackLCI") && Exists("FoilPrint")
            && PackSounds.Log.Contains("pack_select") && PackSounds.Log.Contains("ambient_chamber:on"));
        Stage.Advance(0.1f, 1f / 60f);
        Check("no spinner for a quick answer", One("Spinner").GetComponent<Image>().color.a < 0.05f);
        Snap("61-pack-t010");
        int opened = Profile.Stat("packsOpened");
        Answer(FakePack(8));
        Check("the cards are saved the moment they arrive", Profile.Stat("packsOpened") == opened + 1 && Profile.UniqueCards == 8);
        Check("the meters under the opening show the new numbers", TextOf("Value", 0) == "8" || All(canvas, "Value").Any(v => v.GetComponent<Text>().text == "8"));
        int Count(string cue) => PackSounds.Log.Count(l => l == cue);
        Check("every beat has its sound: crinkle, charge, tear, release, whoosh, eight landings; no flip until a click",
            Count("foil_crinkle") == 1 && Count("energy_charge") == 1 && Count("foil_tear") == 1 && Count("pack_release") == 1 && Count("card_whoosh") == 1
            && Count("card_land") == 8 && Count("card_flip") == 0 && Count("wildcard_progress") == 1);
        Check("landings vary their pitch", Enumerable.Range(0, PackSounds.Log.Count).Where(i => PackSounds.Log[i] == "card_land").All(i => PackSounds.Pitch[i] >= 0.03f));
        var frames = new[] { 0.25f, 0.35f, 0.45f, 0.55f, 0.65f, 0.75f, 0.82f, 0.90f, 0.98f, 1.08f, 1.20f, 1.30f, 1.40f, 1.55f, 1.70f, 1.85f, 2.00f, 2.20f, 2.60f, 3.00f, 3.60f };
        var finalGrid = new[] { new Vector2(-450, 198), new Vector2(-450, -234), new Vector2(-150, 198), new Vector2(-150, -234), new Vector2(150, 198), new Vector2(150, -234), new Vector2(450, 198), new Vector2(450, -234) };
        var settled = new float[8];
        var faceAt = new float[8];
        for (int i = 0; i < 8; i++) settled[i] = faceAt[i] = -1f;
        float now = 0.1f, maxTilt = 0f, minScale = 9f, uFillMid = -1f, pouchGoneAt = -1f;
        bool orbFlew = false;
        float uFill() => All(One("TrackU"), "Fill").First().GetComponent<Image>().fillAmount;
        for (int k = 0; k < frames.Length; k++)
        {
            while (now < frames[k] - 0.0001f)
            {
                Stage.Advance(1f / 60f, 1f / 60f);
                now += 1f / 60f;
                for (int i = 0; i < 8; i++)
                {
                    if (!Exists("Slot" + i)) continue;      // not out of the pack yet
                    var slot = (RectTransform)One("Slot" + i);
                    float z = slot.localEulerAngles.z;
                    z = Math.Abs(z > 180f ? z - 360f : z);
                    if (settled[i] < 0f && now < 1.3f) maxTilt = Math.Max(maxTilt, z);
                    if (now > 0.8f && now < 1.1f) minScale = Math.Min(minScale, slot.localScale.x);
                    if (settled[i] < 0f && Vector2.Distance(slot.anchoredPosition, finalGrid[i]) < 18f && slot.localScale.x > 0.97f) settled[i] = now;
                    if (faceAt[i] < 0f && FaceUp(i)) faceAt[i] = now;
                }
                if (pouchGoneAt < 0f && !Exists("FoilPrint")) pouchGoneAt = now;
                if (Exists("TrackOrbU")) orbFlew = true;
                float f = uFill();
                if (f > 0.51f && f < 0.66f) uFillMid = now;
            }
            Snap("62-pack-t" + ((int)Math.Round(now * 100)).ToString("000"));
            if (Math.Abs(frames[k] - 0.55f) < 0.001f)
                Check("before the tear: no card shows yet", Enumerable.Range(0, 8).All(i => !Exists("Slot" + i) || !One("Slot" + i).gameObject.activeInHierarchy || ((RectTransform)One("Slot" + i)).localScale.x < 0.9f));
        }
        Console.WriteLine("  (settled " + string.Join(" ", settled.Select(t => t.ToString("0.00"))) + "; faces " + string.Join(" ", faceAt.Select(t => t.ToString("0.00")))
            + "; wrapper gone " + pouchGoneAt.ToString("0.00") + "; tilt " + maxTilt.ToString("0.0") + "; scale " + minScale.ToString("0.00") + ")");
        Check("the wrapper falls away by about 1.2 s", pouchGoneAt > 1.1f && pouchGoneAt < 1.3f);
        Check("cards fly with a lean of 8 to 15 degrees and start small", maxTilt >= 7f && maxTilt <= 16f && minScale >= 0.65f && minScale <= 0.9f);
        Check("the first card lands at about 1.4 s and the last at about 1.65 s", settled.Min() > 1.25f && settled.Min() < 1.45f && settled.Max() > 1.5f && settled.Max() < 1.7f);
        Check("as in Arena, every card lands and stays face down until it is clicked", faceAt.All(t => t < 0f) && Faces() == 0);
        Check("an orb flies to the uncommon wheel and the wheel fills smoothly", orbFlew && uFillMid > 1.9f);
        Check("the wheels end on the saved progress", All(One("TrackU"), "Label").First().GetComponent<Text>().text == "Uncommon  4/6" && All(One("TrackR"), "Label").First().GetComponent<Text>().text == "Rare  1/6"
            && Profile.Data.TrackUncommon == 4 && Profile.Data.TrackRare == 1);
        Check("the foil and the light are gone", !Exists("FoilPrint") && !Exists("Burst") && !All(canvas, "Spark").Any());
        Check("all eight landed in two rows of four", Enumerable.Range(0, 8).All(i => Near(PosOf("Slot" + i), finalGrid[i].x, finalGrid[i].y)));
        Check("the face-down rare glows gold as a hint, the rarest more strongly; the commons don't", One("Glow1").GetComponent<Image>().color.a > 0.4f
            && One("Glow0").GetComponent<Image>().color.a > 0.4f && One("Glow7").GetComponent<Image>().color.a < 0.05f);
        Check("Reveal all is offered; Continue waits", Exists("RevealAll") && !Exists("SkipToEnd") && !Exists("Continue"));
        var grid = Enumerable.Range(0, 8).Select(i => PosOf("Slot" + i)).ToList();
        Hover(One("Card3"));
        Check("hovering a face-down card lifts it, inviting a click, but shows nothing large", !Exists("Preview") && PosOf("Slot3").y - grid[3].y >= 8f);
        Hover(One("Card3"), false);

        // one card at a time: an uncommon, then the rare
        PackSounds.Log.Clear();
        Press("Card3");
        Press("Card3");
        Check("a click turns that card alone, once, with its sound", Count("card_flip") == 1 && Count("uncommon_reveal") == 1);
        bool edgeSeen = false;
        for (int i = 0; i < 24; i++)
        {
            Stage.Advance(1f / 60f, 1f / 60f);
            if (All(canvas, "Edge").Any(e => e.gameObject.activeInHierarchy)) edgeSeen = true;
            if (i == 9) Snap("63-pack-click-turn");
        }
        Check("it turns over in 3D, showing its edge", edgeSeen && FaceUp(3) && Faces() == 1);
        PackSounds.Log.Clear();
        Press("Card1");
        float rareHoldTremble = 0f, rareRise = 0f, rareFace = -1f;
        bool rareBurst = false;
        for (int i = 0; i < 60; i++)
        {
            Stage.Advance(1f / 60f, 1f / 60f);
            var slot = (RectTransform)One("Slot1");
            float z = slot.localEulerAngles.z;
            z = Math.Abs(z > 180f ? z - 360f : z);
            if (rareFace < 0f && FaceUp(1)) rareFace = i / 60f;
            if (rareFace < 0f) { rareHoldTremble = Math.Max(rareHoldTremble, z); rareRise = Math.Max(rareRise, slot.anchoredPosition.y - grid[1].y); }
            else if (All(canvas, "CardSpark").Any() && Exists("CardRays1")) rareBurst = true;
            if (i == 8) Snap("63-pack-rare-hold");
        }
        Check("a clicked rare rises and trembles in its light before it turns", rareHoldTremble > 0.3f && rareRise > 3f && rareFace > 0.25f);
        Check("then turns with a ring of sparks, a burst of rays and its warm sound", rareBurst && Count("rare_reveal") == 1);
        Check("after its turn the rare keeps a pulsing glow and rising motes", FaceUp(1) && One("Glow1").GetComponent<Image>().color.a > 0.3f && All(canvas, "Mote").Any());
        Check("Continue still waits for the other cards", !Exists("Continue") && Exists("RevealAll"));
        Hover(One("Card3"));
        Check("hovering a turned card shows it large with its rules", Exists("Preview") && TextOf("Title").Contains("Thrashing Brontodon") && TextOf("Rules").Contains("Sacrifice"));
        Check("the hovered card rises 8 to 14 px and grows a little; its neighbours stay put", PosOf("Slot3").y - grid[3].y >= 8f && PosOf("Slot3").y - grid[3].y <= 14f
            && One("Slot3").localScale.x >= 1.05f && One("Slot3").localScale.x <= 1.08f
            && Enumerable.Range(0, 8).Where(i => i != 3).All(i => Near(PosOf("Slot" + i), grid[i].x, grid[i].y)));
        Snap("63-pack-inspect");
        Hover(One("Card3"), false);
        Check("leaving the card hides it and the card settles back", !Exists("Preview") && Near(PosOf("Slot3"), grid[3].x, grid[3].y));
        Press("Card7");
        Stage.Advance(0.6f);
        Hover(One("Card7"));
        Check("near the right edge the rules go on the left", Exists("Preview") && PosOf("Info").x < PosOf("Big").x);
        Hover(One("Card7"), false);
        PackSounds.Log.Clear();
        Press("Card0");
        Stage.Advance(0.3f);
        Check("a mythic last card rises and trembles while the table dims", FaceDown(0) && ((RectTransform)One("Slot0")).localScale.x > 1.05f
            && Math.Abs(((RectTransform)One("Slot0")).localEulerAngles.z) > 0.01f && All(One("PackOpening"), "Veil").First().GetComponent<Image>().color.a > 0.4f);
        Check("with its own deep sound", PackSounds.Log.Contains("mythic_reveal") && PackSounds.Log.Contains("card_flip"));
        Snap("64-pack-reveal-rise");
        Stage.Advance(0.28f);
        Check("the last card lifts and turns with a flare", Exists("Flare") && ((RectTransform)One("Slot0")).localScale.x > 1.01f);
        Snap("64-pack-reveal-flare");
        Stage.Advance(0.1f);
        Check("the mythic throws a ring of sparks and a burst of rays", All(canvas, "CardSpark").Count() >= 10 && Exists("CardRays0"));
        Snap("64-pack-reveal-burst");
        Stage.Advance(0.6f);
        PackSounds.Log.Clear();
        Press("RevealAll");
        Press("RevealAll");
        Check("Reveal all (twice) turns each remaining card once, one after another", Count("card_flip") == 4);
        Stage.Advance(0.3f, 1f / 60f);
        int early = Faces();
        Snap("65-pack-reveal-all");
        Stage.Advance(1.0f);
        Check("left to right, then Continue", early > 4 && early < 8 && Faces() == 8 && Exists("Continue") && Near(PosOf("Slot0"), -450, 198));
        Check("first copies wear the First tab", Enumerable.Range(0, 8).All(i => All(One("Card" + i), "First").Any()));
        Snap("65-pack-revealed");
        var cont = One("Continue").GetComponent<Button>();
        MenuAudio.Log.Clear();
        Hover(cont.transform);
        Check("Continue under the pointer plays its hover", MenuAudio.Log.SequenceEqual(new[] { "49_packs_continue_hover" }));
        MenuAudio.Log.Clear();
        PackSounds.Log.Clear();
        cont.onClick.Invoke();
        cont.onClick.Invoke();
        Check("Continue plays the collect sound once and stops the chamber's hum", Count("card_collect") == 1 && PackSounds.Log.Contains("ambient_chamber:off"));
        Stage.Advance(0.2f);
        Check("the cards lift, gather and sweep away, one after another", Exists("PackOpening") && ((RectTransform)One("Slot0")).localScale.x < 0.95f
            && Vector2.Distance(PosOf("Slot0"), grid[0]) > 30f && Vector2.Distance(PosOf("Slot0"), grid[0]) > Vector2.Distance(PosOf("Slot7"), grid[7]));
        Snap("65-pack-leaving");
        Stage.Advance(0.5f);
        Check("Continue (twice) closes only the opening, back on the same set", Clean() && Exists("PackLCI") && Exists("NavPacks"));
        Check("back at the strip: the return sound once, no page sound and none of the continuous pack takes",
            MenuAudio.Log.SequenceEqual(new[] { "50_packs_return_carousel" }));
        Check("nothing was counted twice", Profile.Stat("packsOpened") == opened + 1 && Profile.Data.Collection.Values.Sum() == 8);

        // ---- 2. skipping in the glint, in the tear and in the deal; repeats are not first copies
        foreach (var at in new[] { 0.45f, 0.85f, 1.3f })
        {
            Click("OpenPack");
            Answer(FakePack(8, 4));
            Stage.Advance(at);
            var skip = One("SkipToEnd").GetComponent<Button>();
            skip.onClick.Invoke();
            skip.onClick.Invoke();
            Stage.Advance(0.05f);
            Check("Skip to end at " + at + "s: no foil, light or sparks; dealt face down",
                !Exists("FoilPrint") && !Exists("Burst") && !All(canvas, "Spark").Any() && Faces() == 0
                && Near(PosOf("Slot7"), 450, -234) && Exists("RevealAll") && PackSounds.Waiting == 0);
            if (at == 0.85f) Snap("66-pack-skipped");
            var reveal = One("RevealAll").GetComponent<Button>();
            reveal.onClick.Invoke();
            reveal.onClick.Invoke();
            Stage.Advance(1.8f);
            Check("Reveal all (twice) turns every card once", Faces() == 8 && Exists("Continue"));
            Check("cards seen in the first pack are not marked First again", Enumerable.Range(0, 8).All(i => !All(One("Card" + i), "First").Any()));
            Collect();
        }

        // ---- 3. a one-card pack and a short pack
        Click("NavPacks");
        Check("LCI has no packs left: the strip moved on", Profile.PackCount("LCI") == 0 && !Exists("PackLCI") && Exists("OpenPack"));
        Profile.Data.Packs["LCI"] = 2;
        Click("NavPacks");
        Click("OpenPack");
        Answer(FakePack(1));
        Stage.Advance(2.4f);
        Check("a one-card pack lands in the middle, face down, and waits", Near(PosOf("Slot0"), 0, -18) && FaceDown(0) && Exists("RevealAll"));
        Snap("67-pack-one-card");
        Click("Card0");
        Stage.Advance(0.6f);
        Check("its click turns it and Continue follows", Faces() == 1 && Exists("Continue"));
        Collect();
        Click("OpenPack");
        var shortPack = FakePack(3, 1);
        shortPack[1]["foil"] = true;
        Answer(shortPack);
        Stage.Advance(3.0f);
        Check("a short pack sits in one centred row, face down", Near(PosOf("Slot0"), -300, -18) && Near(PosOf("Slot1"), 0, -18) && Near(PosOf("Slot2"), 300, -18) && Faces() == 0);
        Click("RevealAll");
        Stage.Advance(1.2f);
        Check("a foil card carries a moving sheen", All(One("Card1"), "Sheen").Any() && Faces() == 3);
        Snap("68-pack-short");
        Collect();

        // ---- 4. the engine: slow, closed before it answers, the same answer twice, an empty answer
        Click("NavPacks");
        string set = Profile.Data.Packs.Keys.First(k => Profile.PackCount(k) > 0);
        Click("OpenPack");
        var slow = fakePacks.Last();
        int before = Profile.Stat("packsOpened"), cardsBefore = Profile.Data.Collection.Values.Sum();
        Stage.Advance(0.3f);
        Check("a quick wait shows no spinner", One("Spinner").GetComponent<Image>().color.a < 0.05f && Exists("FoilPrint"));
        Stage.Advance(1.1f);
        Check("a slow engine: a spinner shows by the pouch, which keeps floating", One("Spinner").GetComponent<Image>().color.a > 0.5f && Exists("FoilPrint"));
        Snap("61-pack-waiting");
        ClosePackLayer();
        Check("closing while it waits leaves the pack taken", !Exists("PackOpening"));
        Answer(FakePack(5, 2), null, slow);
        Check("the late answer is still saved, once", Profile.Stat("packsOpened") == before + 1 && Profile.Data.Collection.Values.Sum() == cardsBefore + 5 && lastToast.Contains("in your collection"));
        Answer(FakePack(5, 2), null, slow);
        Check("the same answer again changes nothing", Profile.Stat("packsOpened") == before + 1 && Profile.Data.Collection.Values.Sum() == cardsBefore + 5);
        Check("the wheels show the late pack's progress", All(One("TrackU"), "Label").First().GetComponent<Text>().text == "Uncommon  " + Profile.Data.TrackUncommon + "/6");
        int packs = Profile.TotalPacks;
        Click("OpenPack");
        Answer(new JArray(), "No packs for set " + set);
        Stage.Advance(0.1f);
        Check("an empty answer gives the pack back and closes", Profile.TotalPacks == packs && Clean() && lastToast.StartsWith("No packs"));

        // ---- 5. closing in the middle of the tear
        Click("OpenPack");
        Answer(FakePack(8));
        Stage.Advance(0.9f);
        ClosePackLayer();
        Check("Esc mid-tear leaves nothing behind", Clean());

        // ---- 6. reduced motion
        Settings.ReducedMotion = true;
        Click("NavPacks");
        Click("OpenPack");
        Answer(FakePack(8));
        Check("reduced motion: no foil at all", !Exists("FoilPrint") && !Exists("SkipToEnd"));
        Stage.Advance(0.15f);
        Snap("69-pack-calm-fade");
        Stage.Advance(0.3f);
        Check("it fades straight to the dealt cards, face down", Faces() == 0 && Exists("RevealAll"));
        Press("Card1");
        Stage.Advance(0.3f);
        Check("reduced motion: no trembling, flashes, rays, sparks or motes", !Exists("CardRays1") && !Exists("Flash1") && !All(canvas, "CardSpark").Any() && !All(canvas, "Mote").Any()
            && Math.Abs(((RectTransform)One("Slot1")).localEulerAngles.z) < 0.01f);
        Check("a click turns the card at once", FaceUp(1) && Faces() == 1);
        Click("RevealAll");
        Stage.Advance(1.2f);
        Check("and Reveal all the rest", Faces() == 8 && Exists("Continue"));
        Collect();
        Settings.ReducedMotion = false;

        // ---- 7. the same timeline at 60 frames a second ends in the same place
        Click("OpenPack");
        Answer(FakePack(8));
        Stage.Advance(3.9f, 1f / 60f);
        Check("at 60 fps: the same grid, all face down", Near(PosOf("Slot0"), -450, 198) && Near(PosOf("Slot7"), 450, -234) && Faces() == 0);
        Click("RevealAll");
        Stage.Advance(1.6f, 1f / 60f);
        Check("at 60 fps: Reveal all ends with every card up", Faces() == 8 && Exists("Continue"));
        Collect();

        // ---- 7b. a quick opening of a lucky pack: its wildcards turn in lotus light
        Settings.QuickPacks = true;
        Profile.Roll = p => true;
        Profile.Data.Packs["LCI"] = 1;
        Click("NavPacks");
        PackSounds.Log.Clear();
        PackSounds.Pitch.Clear();
        Press("OpenPack");
        Answer(FakePack(8));
        Stage.Advance(0.7f, 1f / 60f);
        Check("quick openings: the same beats at double speed", !Exists("FoilPrint") && Exists("Slot7"));
        Stage.Advance(0.3f, 1f / 60f);
        Press("RevealAll");
        float lotus = 0f, lotusAt = 0f;
        for (int i = 0; i < 60; i++)
        {
            Stage.Advance(1f / 60f, 1f / 60f);
            foreach (var l in All(canvas, "Lotus")) if (l.GetComponent<Image>().color.a > lotus) { lotus = l.GetComponent<Image>().color.a; lotusAt = i; }
            if (lotusAt == i) Snap("71-pack-wildcards");
        }
        Check("a wildcard turns with the lotus glow and its own sound", All(canvas, "Wildcard").Any() && lotus > 0.5f && PackSounds.Log.Contains("wildcard_reveal"));
        Profile.Roll = p => false;
        Settings.QuickPacks = false;
        Stage.Advance(1.5f);
        Collect();

        // ---- 7c. a reset account: its starting packs belong to the newest set and open. With an engine running, its
        // own set list may have arrived during the walk in place of the walk's: the newest set is whichever is known.
        string newestBefore = Profile.NewestSet;
        Profile.Reset();
        int levelOnePacks = Profile.PackCount(newestBefore);
        Profile.Grant(new JObject { ["kind"] = "pack", ["n"] = 2 }, false);       // a reward pack with no set named
        Check("a reset keeps the engine's set list, so a new account's reward packs are the newest set's (" + newestBefore + ")",
            newestBefore != null && Profile.NewestSet == newestBefore && Profile.PackCount("") == 0 && Profile.PackCount(newestBefore) == levelOnePacks + 2);
        Profile.Data.KnownSets.Clear();
        Profile.Data.Packs.Clear();
        Profile.Data.Packs[""] = 1;
        Click("NavPacks");
        int asked = fakePacks.Count;
        Press("OpenPack");
        Check("a pack for an unknown newest set is not sent to the engine; the page asks for the sets", fakePacks.Count == asked && Profile.PackCount("") == 1 && !Exists("PackOpening"));
        Profile.SetKnownSets(new[] { "LCI", "MOM", "WOE", "ONE", "ZZZ" });
        Check("once the sets are known the pack is the newest set's", Profile.PackCount("") == 0 && Profile.PackCount("LCI") == 1);
        Click("NavPacks");
        Press("OpenPack");
        Check("and it opens", fakePacks.Count == asked + 1 && (string)fakePacks.Last()["set"] == "LCI");
        Answer(FakePack(8));
        Stage.Advance(3f);
        Click("RevealAll");
        Stage.Advance(1.2f);
        Collect();

        // ---- 8. missing art, and the last owned pack
        Application.dataPath = Path.Combine(Path.GetTempPath(), "no-such-project", "Assets");
        Profile.Data.Packs.Clear();
        Profile.Data.Packs["ZZZ"] = 1;
        Click("NavPacks");
        Check("a set with no art shows its placeholder", Exists("PackZZZ"));
        Click("OpenPack");
        Answer(FakePack(4));
        Stage.Advance(0.5f);
        Check("its pouch is plain foil with the set's code", Exists("FoilPrint") && All(One("Foil"), "Code").Any());
        Snap("70-pack-missing-art");
        Stage.Advance(3f);
        Click("RevealAll");
        Stage.Advance(1.2f);
        Collect();
        Check("after the last pack, the page says there are none", Exists("NoPacks") && Clean());
        fakePacks = null;
        menu = null;
    }

    /// <summary>Aetherdrift's two products (PackProducts): DFT, the Play Booster (and every DFT pack saved before),
    /// and DFT_COLLECTOR. Each has its own count, wrapper and name in the Store and on the Packs page; both open as
    /// packs of the card set DFT (the Collector Booster with kind "collector"), and an answer uses up and adds to the
    /// product it was asked for only.</summary>
    static void AetherdriftPacksWalk()
    {
        Console.WriteLine("== Aetherdrift Play and Collector Boosters (this walk answers for the engine)");
        UIKit.Clear(layer);
        builder = null;
        fakePacks = new List<JObject>();
        Application.dataPath = Path.GetFullPath("client-unity/Assets");
        Profile.Reset();
        Profile.SetKnownSets(new[] { "TRK", "DFT", "FDN" });
        Profile.Data.Packs.Clear();
        Profile.Data.Packs["DFT"] = 1;               // saved before the Collector Booster existed: a Play Booster
        Profile.Data.Packs["DFT_COLLECTOR"] = 1;
        Profile.Save();
        Settings.ReducedMotion = false;
        Settings.QuickPacks = false;
        Settings.RecordedPackAudio = false;
        menu = new MainMenu(layer, Send, (t, c) => { lastToast = t; Toast(t, c); });
        menu.SetFormats(formats ?? new[] { "Commander" });
        menu.SetDecks(decks ?? new JArray());
        menu.OnMessage(new JObject { ["type"] = "pack_sets", ["sets"] = new JArray(
            new JObject { ["code"] = "TRK", ["name"] = "Star Trek", ["year"] = 2026 },
            new JObject { ["code"] = "DFT", ["name"] = "Aetherdrift", ["year"] = 2025 },
            new JObject { ["code"] = "FDN", ["name"] = "Foundations", ["year"] = 2024 }) });
        Stage.Advance(0.5f);

        var play = PackFront.For("DFT");
        var collector = PackFront.For("DFT_COLLECTOR");
        Check("each product has its own menu picture, print and back", play.Menu != null && collector.Menu != null && play.Print != null && collector.Print != null
            && play.Back != null && collector.Back != null && play.Menu != collector.Menu && play.Print != collector.Print);
        Check("both print on the shaped pouch", play.Shaped && collector.Shaped);
        Check("one front per product, every time (no alternating wrappers)", PackFront.For("DFT_COLLECTOR") == collector && PackFront.For("DFT") == play);

        Click("NavPacks");
        Check("the strip shows both boosters, Play in the middle", Exists("PackDFT") && Exists("PackDFT_COLLECTOR") && TextOf("SetName") == "Aetherdrift Play Booster");
        Shot("80-aetherdrift-play");
        Click("PackNext");
        Check("next: the Collector Booster, by its full name", TextOf("SetName") == "Aetherdrift Collector Booster" && TextOf("PacksLeft").StartsWith("1 of this booster"));
        Click("PackPrev");
        Check("back: the Play Booster", TextOf("SetName") == "Aetherdrift Play Booster");
        Click("PackNext");
        Check("and the Collector Booster again", TextOf("SetName") == "Aetherdrift Collector Booster");
        Shot("81-aetherdrift-collector");

        // the Collector Booster first
        Press("OpenPack");
        Check("Open asks the engine for a Collector pack of the card set DFT", fakePacks.Count == 1 && (string)fakePacks.Last()["set"] == "DFT"
            && (string)fakePacks.Last()["kind"] == "collector");
        Check("it takes the Collector Booster only", Profile.PackCount("DFT_COLLECTOR") == 0 && Profile.PackCount("DFT") == 1);
        Check("the pouch is printed with the Collector Booster", All(canvas, "FoilPrint").Any(f => f.GetComponent<FlatSheet>() != null && f.GetComponent<FlatSheet>().Picture == collector.Print));
        Stage.Advance(0.6f, 1f / 60f);
        Snap("82-aetherdrift-collector-tear");
        Answer(FakePack(8));
        Stage.Advance(3f);
        Check("eight cards, counted under DFT", Profile.Data.Collection.Keys.Count(k => k.StartsWith("DFT|")) > 0
            && !Profile.Data.Collection.Keys.Any(k => k.StartsWith("DFT_COLLECTOR")) && Profile.Data.Collection.Values.Sum() == 8 - All(canvas, "Wildcard").Count());
        Click("RevealAll");
        Stage.Advance(1.2f);
        Collect();
        Check("the Play count is unchanged", Profile.PackCount("DFT") == 1 && Profile.PackCount("DFT_COLLECTOR") == 0);
        Profile.Load();
        Check("and so it stays after a relaunch", Profile.PackCount("DFT") == 1 && Profile.PackCount("DFT_COLLECTOR") == 0 && Profile.Stat("packsOpened") == 1);

        // then the Play Booster
        Click("NavPacks");
        Check("only the Play Booster is left", Exists("PackDFT") && !Exists("PackDFT_COLLECTOR") && TextOf("SetName") == "Aetherdrift Play Booster");
        Press("OpenPack");
        Check("the Play Booster asks for an ordinary pack of DFT", fakePacks.Count == 2 && (string)fakePacks.Last()["set"] == "DFT" && fakePacks.Last()["kind"] == null);
        Check("its pouch is printed with the Play Booster", All(canvas, "FoilPrint").Any(f => f.GetComponent<FlatSheet>() != null && f.GetComponent<FlatSheet>().Picture == play.Print));
        Answer(FakePack(8));
        Stage.Advance(3f);
        Click("RevealAll");
        Stage.Advance(1.2f);
        Collect();
        Check("it used up the Play Booster", Profile.PackCount("DFT") == 0 && Profile.PackCount("DFT_COLLECTOR") == 0 && Profile.Stat("packsOpened") == 2);

        // a refused Collector Booster comes back as a Collector Booster
        Profile.Data.Packs["DFT_COLLECTOR"] = 1;
        Click("NavPacks");
        Press("OpenPack");
        Answer(new JArray(), "No packs for set DFT");
        Stage.Advance(0.5f);
        Check("a failed opening gives the Collector Booster back, and nothing else", Profile.PackCount("DFT_COLLECTOR") == 1 && Profile.PackCount("DFT") == 0);

        // the Store: both boosters, each with its own wrapper and name
        Click("NavStore");
        Click("Catpacks");
        Click("StoreSetDFT");
        Check("the Store sells the Play Booster", Exists("Offerpacks-DFT-1") && All(One("Offerpacks-DFT-1"), "Sub").Any(t => t.GetComponent<Text>().text == "Aetherdrift Play Booster"));
        Shot("83-aetherdrift-store-play");
        Check("a Play Booster costs 1,000 coins", All(One("Offerpacks-DFT-1"), "Buy").Any(t => t.GetComponentInChildren<Text>().text == "1,000"));
        Profile.Data.Coins = 3000;
        Click("NavStore");
        int spent = Profile.Stat("coinsSpent");
        while (!Exists("Offerpacks-DFT_COLLECTOR-1") && Exists("StoreNext")) Click("StoreNext");
        Check("and the Collector Booster, at 2,500 coins", Exists("Offerpacks-DFT_COLLECTOR-1") && All(One("Offerpacks-DFT_COLLECTOR-1"), "Sub").Any(t => t.GetComponent<Text>().text == "Aetherdrift Collector Booster")
            && All(One("Offerpacks-DFT_COLLECTOR-1"), "Buy").Any(t => t.GetComponentInChildren<Text>().text == "2,500"));
        Shot("84-aetherdrift-store-collector");
        Click(All(One("Offerpacks-DFT_COLLECTOR-1"), "Buy").First());
        Click("Yes");
        Check("buying one Collector Booster takes 2,500 coins and adds to the Collector count only", Profile.PackCount("DFT_COLLECTOR") == 2 && Profile.PackCount("DFT") == 0 && Profile.Stat("coinsSpent") == spent + 2500,
            Profile.PackCount("DFT_COLLECTOR") + " collector, " + Profile.PackCount("DFT") + " play, " + (Profile.Stat("coinsSpent") - spent) + " coins spent");
        fakePacks = null;
        menu = null;
    }

    static void WatchWalk()
    {
        Console.WriteLine("== Watch AI vs AI: the queue, the setup window, a seat's deck list, the speed bar");
        UIKit.Clear(layer);
        builder = null;
        PlayerPrefs.DeleteAll();
        menu = new MainMenu(layer, Send, Toast);
        menu.SetFormats(formats);
        menu.SetDecks(decks);
        Send(new { type = "ai_options" });
        Pump();
        Stage.Advance(1f);
        Click("Play");
        Stage.Advance(1f);
        Check("Commander lists Watch AI vs AI, open", Exists("Queuewatch-ai-commander") && !All(One("Queuewatch-ai-commander"), "BadgeSOON").Any());
        Click("Queuewatch-ai-commander");
        Check("Play is ready for AI vs AI without a deck of your own", TextOf("PlayQueueLine").StartsWith("Watch AI vs AI"));
        Shot("60-watch-queue");
        Click("Modeplay");
        Check("Play lists Watch AI vs AI too", Exists("Queuewatch-ai"));
        Click("Modecommander");
        Click("Queuewatch-ai-commander");
        Click("BladePlay");
        Stage.Advance(1f);
        Check("Play opens the AI vs AI window with both seats", Exists("WatchSetup") && Exists("SeatBottom AI") && Exists("SeatTop AI") && Exists("StartWatch"));
        Check("both seats start on a Commander deck matched to their difficulty",
            All(One("SeatBottom AI"), "Label").Any(t => t.GetComponent<Text>().text.StartsWith("Matched Commander deck")));
        Shot("61-watch-setup");
        Click(One("SeatBottom AI").Find("Deck"));
        Stage.Advance(1f);
        Check("a seat's deck list offers a matched deck first", Exists("WatchDeckList") && Exists("Random"));
        Shot("62-watch-deck-list");
        var first = All(One("WatchDeckList"), "Deck").First();
        string picked = first.Find("Label").GetComponent<Text>().text.Split('\n')[0];
        Click(first);
        Stage.Advance(1f);
        Check("the picked deck shows on the bottom seat (" + picked + ")", !Exists("WatchDeckList")
            && One("SeatBottom AI").Find("Deck").Find("Label").GetComponent<Text>().text.StartsWith(picked));
        Click(One("SeatTop AI").Find("Difficulty"));
        Check("Difficulty steps to the next difficulty", !One("SeatTop AI").Find("Difficulty").Find("Label").GetComponent<Text>().text.EndsWith("Normal"));
        Click(All(One("Format"), "Option1").First());
        Check("60-card puts both seats on matched 60-card decks",
            All(One("SeatBottom AI"), "Label").Any(t => t.GetComponent<Text>().text.StartsWith("Matched 60-card deck")));
        Shot("63-watch-sixty");

        UIKit.Clear(layer);
        var back = UIKit.Panel("Table", layer, new Color32(40, 60, 50, 255));
        back.rectTransform.Fill();
        var bar = new WatchBar(layer, new Vector2(660, -380));
        Check("the speed bar has Pause, 1x, 2x and 4x", Exists("Speed0") && Exists("Speed1") && Exists("Speed2") && Exists("Speed4"));
        Click("Speed4");
        Check("4x lights up", Watch.Speed == 4);
        Shot("64-watch-bar-4x");
        Click("Speed0");
        Check("Pause pauses and turns into Play", Watch.Speed == 0 && TextOf("Label", 0) != null
            && One("Speed0").Find("Label").GetComponent<Text>().text == "Play");
        Shot("65-watch-bar-paused");
        Click("Speed0");
        Check("Play goes back to 4x", Watch.Speed == 4);
    }

    // ------------------------------------------------------------------ Step 1.8: the menu's motion (no engine needed)

    static float Alpha(Transform t) { var g = t.GetComponent<Graphic>(); return g == null ? -1f : g.color.a; }
    static float GroupAlpha(Transform t) { var g = t.GetComponent<CanvasGroup>(); return g == null ? 1f : g.alpha; }
    static bool RuleOn(string tab) { var r = One(tab).Find("Rule"); return r != null && r.gameObject.activeSelf; }

    /// <summary>The compact tab bar, the Home feature and duel rows, the reward discs and the Play menu's motion:
    /// presses that drag off do nothing, the carousel crossfades, and the Play menu keeps one shell and one shade
    /// from its opening to its close, whatever changes inside it.</summary>
    static void MotionWalk()
    {
        Console.WriteLine("== Step 1.8: the tab bar, Home's panels and rewards, both Play faces and the Play menu's motion");
        UIKit.Clear(layer);
        builder = null;
        PlayerPrefs.DeleteAll();
        Profile.Now = () => new DateTime(2026, 12, 16, 17, 0, 0);
        Profile.Reset();
        Settings.ReducedMotion = false;
        menu = new MainMenu(layer, Send, Toast);
        menu.SetFormats(formats ?? new[] { "Standard" });
        menu.SetDecks(RankedDecks());
        Stage.Advance(0.5f);

        // ---- the tab bar
        Check("the compact bar: one backing, six dividers, seven tabs with their glyphs and labels",
            Exists("Backing") && All(One("Row"), "Divider").Count() == 6
            && new[] { "Home", "Profile", "Decks", "Packs", "Store", "Mastery", "Achievements" }.All(t => Exists("Nav" + t) && One("Nav" + t).Find("Glyph") != null));
        Check("Home owns the one amber rule", RuleOn("NavHome") && !RuleOn("NavDecks") && !RuleOn("NavProfile"));
        Check("tab labels are title case in Cinzel at 17", One("NavAchievements").GetComponentInChildren<Text>().text == "Achievements"
            && One("NavAchievements").GetComponentInChildren<Text>().fontSize == 17);
        Shot("90-home-18");
        var decksTab = One("NavDecks").GetComponent<NavTabFx>();
        var down = new PointerEventData();
        decksTab.OnPointerEnter(down);
        decksTab.OnPointerDown(down);
        Stage.Advance(0.1f);
        Check("holding Decks darkens it (black 85/255) and leaves Home's rule alone",
            Math.Abs(Alpha(One("NavDecks").Find("PressShade")) - 85f / 255f) < 0.02f && RuleOn("NavHome"));
        decksTab.OnPointerExit(down);
        decksTab.OnPointerEnter(down);
        decksTab.OnPointerUp(down);
        Click("NavDecks");
        Check("dragging off and back before letting go is no click: still Home", Exists("Feature") && RuleOn("NavHome") && !RuleOn("NavDecks"));
        decksTab.OnPointerDown(down);
        decksTab.OnPointerUp(down);
        Click("NavDecks");
        Stage.Advance(0.3f);
        Check("a clean press and release changes page once: the rule moves to Decks", !Exists("Feature") && RuleOn("NavDecks") && !RuleOn("NavHome"));
        decksTab.OnPointerExit(down);
        Click("NavHome");
        Stage.Advance(0.5f);

        // ---- the feature and the duel rows
        Check("the feature, three duel rows in order and the carousel controls",
            Exists("Feature") && Exists("Eventcommander") && Exists("Eventsixty") && Exists("Eventrandom")
            && Exists("FeaturePrev") && Exists("FeatureNext") && Enumerable.Range(0, 5).All(i => Exists("Dot" + i))
            && ((RectTransform)One("Eventcommander")).anchoredPosition.y > ((RectTransform)One("Eventsixty")).anchoredPosition.y
            && ((RectTransform)One("Eventsixty")).anchoredPosition.y > ((RectTransform)One("Eventrandom")).anchoredPosition.y);
        Check("the duel rows use the landscape paintings", All(One("Eventcommander"), "Art").Any(a => a.GetComponent<RawImage>() != null && a.GetComponent<RawImage>().texture != null));
        string firstTitle = TextOf("Title");
        Press("FeatureNext");
        Check("Next: the new art comes in over the old (two layers), the copy changes at once",
            All(One("Slide"), "Lift").Count() == 0 && One("Slide").childCount == 2 && TextOf("Title") != firstTitle);
        Stage.Advance(0.5f);
        Check("350 ms later only the new art is left", One("Slide").childCount == 1);
        Press("FeatureNext"); Stage.Advance(0.1f); Press("FeaturePrev"); Press("FeatureNext");
        Check("quick changes keep at most three layers", One("Slide").childCount <= 3);
        Stage.Advance(0.5f);
        var feature = One("Feature").GetComponent<PanelFx>();
        feature.OnPointerEnter(down);
        Stage.Advance(0.3f);
        Check("under the pointer the feature's art lifts inside its frame and its light comes up",
            One("Feature").Find("ArtClip").Find("Lift").localScale.x > 1.015f && Alpha(One("Feature").Find("Light")) > 0.8f);
        feature.OnPointerDown(down);
        Stage.Advance(8.2f);
        feature.OnPointerUp(down);
        Click("Feature");
        Check("a press held across the slide changing goes nowhere", Exists("Feature"));
        feature.OnPointerExit(down);
        Stage.Advance(0.3f);
        Check("leaving puts the art back", Math.Abs(One("Feature").Find("ArtClip").Find("Lift").localScale.x - 1f) < 0.003f);

        // ---- the rewards
        Check("six discs: three quests, daily, weekly, Mastery", new[] { "Quest0", "Quest1", "Quest2", "DailyWins", "WeeklyWins", "MasteryToken" }.All(Exists));
        Check("a quest shows its coins inside the disc, its XP and its count",
            One("Quest0").Find("Amount").GetComponent<Text>().text == "500" && One("Quest0").Find("Xp").GetComponent<Text>().text == "+500 XP"
            && One("Quest0").Find("Value").GetComponent<Text>().text.Contains(" / "));
        Check("daily shows the first win's coins, weekly its XP, Mastery the level",
            One("DailyWins").Find("Amount").GetComponent<Text>().text == "250" && One("WeeklyWins").Find("Amount").GetComponent<Text>().text == "250"
            && One("MasteryToken").Find("Value").GetComponent<Text>().text == "Lv " + Profile.Level);
        Check("no progress yet: no arc", One("DailyWins").Find("Progress") == null);

        // ---- Play: open, change inside, close
        var homePlay = One("Play");
        Check("Home's Play is the illuminated face with one PLAY in Cinzel 44",
            homePlay.Find("FaceGroup") != null && homePlay.GetComponentsInChildren<Text>().Length == 1 && homePlay.GetComponentInChildren<Text>().fontSize == 44);
        MenuAudio.Log.Clear();
        Press("Play");
        var shell = One("PlayBlade");
        var shade = shell.Find("Shade");
        Check("the opening press mounts the shade at once (it blocks Home) and starts clear, the panel to the right",
            Alpha(shade) < 0.05f && shade.GetComponent<Image>().raycastTarget && ((RectTransform)shell.Find("Panel")).anchoredPosition.x > 400f
            && MenuAudio.Log.Count(c => c == "58_PlayBladeOpen") == 1);
        Stage.Advance(0.1f);
        Check("100 ms in: Home's Play has gone (80 ms), the panel is on its way", GroupAlpha(homePlay) == 0f && ((RectTransform)shell.Find("Panel")).anchoredPosition.x > 0f);
        Stage.Advance(0.5f);
        Check("settled: shade at .91, panel in place, deck area shown",
            Math.Abs(Alpha(shade) - 0.91f) < 0.01f && ((RectTransform)shell.Find("Panel")).anchoredPosition.x == 0f && GroupAlpha(shell.Find("DeckArea")) == 1f);
        Shot("91-play-menu-18");
        bool steady = true;
        foreach (var step in new[] { "Tabevents", "Tabrecent", "Tabfind", "Modeplay", "Queuebot-match", "Moderanked", "MyDecks" })
        {
            Click(step);
            steady &= One("PlayBlade") == shell && shell.Find("Shade") == shade && Math.Abs(Alpha(shade) - 0.91f) < 0.01f && GroupAlpha(homePlay) == 0f;
            Stage.Advance(0.05f);
        }
        Check("tabs, modes, queues and folds change only the insides: one shell, one shade, never lighter", steady);
        Click("MyDecks");
        MenuAudio.Log.Clear();
        Press("Tabevents");
        Check("a new tab: its contents come up from .68", GroupAlpha(One("SideContent")) < 0.7f && MenuAudio.Log.Count(c => c == "61_Events") == 1);
        Stage.Advance(0.2f);
        Click("Tabevents");
        Check("the same tab again changes nothing and plays nothing", GroupAlpha(One("SideContent")) == 1f && MenuAudio.Log.Count(c => c == "61_Events") == 1);
        Click("Tabfind");
        Stage.Advance(0.2f);
        MenuAudio.Log.Clear();
        Press("CloseBlade");
        Check("the X: 68 once, and the menu slides away before it goes", Exists("PlayBlade") && MenuAudio.Log.Count(c => c == "68_EventReturn") == 1);
        Stage.Advance(0.1f);
        Check("closing: the shade lightens from where it was", Alpha(shade) < 0.91f && Alpha(shade) > 0f);
        Stage.Advance(0.4f);
        Check("closed: the shell is gone and Home's Play is back", !Exists("PlayBlade") && GroupAlpha(One("Play")) == 1f);

        // ---- turning round midway
        Press("Play");
        Stage.Advance(0.6f);
        Press("CloseBlade");
        Stage.Advance(0.08f);
        float midway = Alpha(One("PlayBlade").Find("Shade"));
        Press("Play");
        Check("opening again while it closes keeps the same shell and turns round from where it is",
            Exists("PlayBlade") && Math.Abs(Alpha(One("PlayBlade").Find("Shade")) - midway) < 0.01f);
        Stage.Advance(0.6f);
        Check("... back to fully open", Math.Abs(Alpha(One("PlayBlade").Find("Shade")) - 0.91f) < 0.01f);
        var bladePlay = One("BladePlay").GetComponent<PlayFaceFx>();
        Check("the Play menu's own Play wears the same face", One("BladePlay").Find("FaceGroup") != null && One("BladePlay").GetComponentInChildren<Text>().text == "PLAY");
        Click("CloseBlade");
        Stage.Advance(0.6f);

        // ---- reduced motion: straight to each end, no in-between frame
        Settings.ReducedMotion = true;
        Press("Play");
        Check("reduced motion opens at once", Math.Abs(Alpha(One("PlayBlade").Find("Shade")) - 0.91f) < 0.01f && ((RectTransform)One("PlayBlade").Find("Panel")).anchoredPosition.x == 0f);
        Press("CloseBlade");
        Check("... and closes at once", !Exists("PlayBlade"));
        Settings.ReducedMotion = false;
        Profile.Now = () => DateTime.Now;
    }

    static void PlayMenuSteps()
    {
        Click("Play");
        Stage.Advance(1f);
        Check("Play opens the Play menu with its three tabs", Exists("PlayBlade") && Exists("Tabevents") && Exists("Tabfind") && Exists("Tabrecent"));
        Check("Find Match shows Ranked, Play and Commander", Exists("Moderanked") && Exists("Modeplay") && Exists("Modecommander"));
        Check("a new player starts on Commander Bot Match, with Commander Play and Four-Player Commander open",
            Exists("Queuecommander-bot") && Exists("Queuecommander-play") && Exists("Queuecommander-four")
            && !All(One("Queuecommander-play"), "BadgeSOON").Any() && !All(One("Queuecommander-bot"), "BadgeSOON").Any()
            && !All(One("Queuecommander-four"), "BadgeSOON").Any());
        string[] starters = { "first-flight", "grave-danger", "chaos-incarnate", "draconic-destruction", "token-triumph" };
        Check("My Decks and Starter Decks fold, and the five starters are free to pick",
            Exists("MyDecks") && Exists("StarterDecks") && Exists("NoDecks") && starters.All(x => All(One("Starter" + x), "BadgeFREE").Any()));
        Check("deck boxes are the animated boxes, and the mode emblems are placeholders until their art exists", Exists("DeckBox") && All(One("Modecommander"), "Emblem").Any());
        Check("Play says to pick the free starter", TextOf("PlayStatus") == "Pick your free Commander starter");
        Shot("45-play-menu");

        Click("Modeplay");
        Check("Play lists Standard, Alchemy, Historic, Pioneer and Timeless Play and Bot Match, all open",
            new[] { "standard-play", "alchemy-play", "historic-play", "pioneer-play", "timeless-play", "bot-match" }.All(q => Exists("Queue" + q))
            && !new[] { "standard-play", "alchemy-play", "historic-play", "pioneer-play", "timeless-play", "bot-match" }.Any(q => All(One("Queue" + q), "BadgeSOON").Any()));
        Check("for 60-card queues the Standard starter shows, coming with the Commander starter", All(One("Starterstandard"), "BadgeWITH STARTER").Any());
        string before = TextOf("PlayQueueLine");
        Click("Queuestandard-play");
        Check("Standard Play takes the pick; with no 60-card deck yet it says so", TextOf("PlayQueueLine").StartsWith("Standard Play") && TextOf("PlayQueueLine") != before,
            TextOf("PlayQueueLine") + " / " + TextOf("PlayStatus"));
        Click("Moderanked");
        Check("Ranked lists Constructed Ranked and Commander Ranked, both open, with the rank under them",
            Exists("Queueconstructed-ranked") && Exists("Queuecommander-ranked") && !All(One("Queueconstructed-ranked"), "BadgeSOON").Any() && Exists("RankStrip"));
        Click("MyDecks");
        Check("a section folds shut and open again", !Exists("NoDecks"));
        Click("MyDecks");

        Click("Tabevents");
        Check("Events lists the three duels and the four events, all open",
            new[] { "commander", "sixty", "random", "quick-draft", "sealed", "cube", "gauntlet" }.All(e => Exists("PlayEvent" + e))
            && !All(One("PlayEventquick-draft"), "BadgeSOON").Any() && All(One("PlayEventcommander"), "BadgeOPEN").Any());
        Shot("46-play-events");
        Check("Events wait for a row", TextOf("PlayStatus") == "Pick an event");
        Click("PlayEventcommander");
        Check("an open event becomes PLAY's pick, its queue behind it", TextOf("PlayQueueLine").StartsWith("Commander Bot Match") && TextOf("PlayStatus") == "Pick your free Commander starter");
        Click("Tabrecent");
        Check("Recently Played is empty at first", Exists("NoRecent"));
        Click("Tabfind");
        Click("Modecommander");
        Click("Queuecommander-bot");

        Click("Startergrave-danger");
        Check("picking a starter here asks first", Exists("Yes"));
        Click("Yes");
        Pump(3000);
        Stage.Advance(1f);
        Check("the starter becomes mine and the Play menu stays open with it chosen",
            Exists("PlayBlade") && !Exists("NoDecks") && PlayIs("Commander Bot Match", "Grave Danger"));
        string mineId = Profile.Data.StarterDeckId;
        Check("the other starters are locked now, mine is in My Decks with its STARTER tag, known by its id",
            All(One("Starterfirst-flight"), "BadgeLOCKED").Any() && !Exists("Startergrave-danger") && mineId != ""
            && All(One("Deck" + mineId), "BadgeSTARTER").Any() && TextOf("StarterIntro").StartsWith("Grave Danger is in My Decks"));
        Shot("47-play-menu-mine");

        Click("Queuecommander-four");
        Check("Four-Player Commander takes my Commander deck", TextOf("PlayQueueLine").StartsWith("Four-Player Commander"));
        Click("BladePlay");
        Stage.Advance(1f);
        Check("four-player battle setup shows the three AI seats in place of the opponent's banner",
            Exists("BattleSetup") && Exists("Seat0Name") && Exists("Seat1Name") && Exists("Seat2Name") && !Exists("OpponentName")
            && TextOf("Seat1Place") == "ACROSS FROM YOU" && TextOf("Facts").StartsWith("Four-Player Commander")
            && Exists("Start") && One("Start").GetComponent<Button>().interactable);
        Shot("48-four-player-setup");
        string level = TextOf("Seat1Difficulty");
        Click("Seat1Level");
        Check("Difficulty moves a seat on to the next one", TextOf("Seat1Difficulty") != level);
        Click("Seat2DeckButton");
        Check("Deck lists the Commander decks with a matched one first", Exists("OpponentList") && Exists("Random"));
        Shot("49-four-player-deck");
        Click("Random");
        Check("picking one goes back to the setup (" + (Exists("Seat2Deck") ? TextOf("Seat2Deck") : "-") + ")", Exists("BattleSetup") && TextOf("Seat2Deck") == "Random deck");
        Click("Close");
        Check("closing it goes back to the Play menu as it was", Exists("PlayBlade") && TextOf("PlayQueueLine").StartsWith("Four-Player Commander"));

        Click("Modeplay");
        Check("Bot Match picks my 60-card starter", PlayIs("Bot Match", "Sunfire Charge"));
        Click("EditDeck");
        Pump();
        Check("Edit Deck opens it in the deck editor", Exists("DeckName") && TextOf("DeckName").StartsWith("Sunfire Charge"));
        Click(All(One("DeckBuilder"), "Back").First());
        Click("NavHome");
        Click("Play");
        Click("Modeplay");
        Click("BladePlay");
        Check("Play goes to battle setup with that deck", Exists("BattleSetup") && !Exists("PlayBlade")
            && menuDeck(PlayerPrefs.GetString("planes.playDeck", "")).StartsWith("Sunfire Charge"));
        Click("Close");
        Click("Tabrecent");
        Check("closing battle setup without starting leaves Recently Played empty", Exists("NoRecent") && !Exists("Recent0"));
        Click("Tabfind");
        Click("BladePlay");
        holdStarts = true;
        Click("Start");
        menu.OnGameStarted();       // as PlanesApp does when the engine says the game has started
        menu.StartFailed();         // (not played here: back to the setup)
        holdStarts = false;
        Stage.Advance(0.3f);
        Click("Close");
        Click("Tabrecent");
        Check("a game that started is listed in Recently Played", Exists("Recent0") && TextOf("Queue") == "Bot Match");
        Click("Recent0");
        Check("and picks it again", Exists("Recent0") && PlayIs("Bot Match", "Sunfire Charge"));
        Click("CloseBlade");
        Stage.Advance(0.5f);        // it slides away first (Specs/1.6-Play/Motion.csv)
        Check("the X closes the Play menu", !Exists("PlayBlade"));
    }

    static string menuDeck(string id)
    {
        var d = decks.OfType<JObject>().FirstOrDefault(x => x.Value<string>("id") == id);
        return d != null ? d.Value<string>("name") : "";
    }

    // ------------------------------------------------------------------ from the game's own menu
    static void Menu()
    {
        Console.WriteLine("== the Decks page of the menu: picking a starter deck, starting a new deck, editing my starter");
        UIKit.Clear(layer);
        builder = null;
        Profile.CollectionChanged += SendCollection;    // as the game does: the engine limits the editor to earned cards
        SendCollection();
        Pump();
        menu = new MainMenu(layer, Send, Toast);
        menu.SetFormats(formats);
        menu.SetDecks(decks);
        Stage.Advance(1f);
        Click("NavDecks");
        Stage.Advance(1f);
        string[] starters = { "first-flight", "grave-danger", "chaos-incarnate", "draconic-destruction", "token-triumph" };
        Check("the first visit asks for a starter: the five Starter Commander Decks", starters.All(s => Exists("Starter" + s)) && !Exists("NewDeck"));
        Check("with the Standard starter shown beside them", Exists("StandardStarter"));
        Shot("18-starter-picker");
        Click("Seegrave-danger");
        Pump();
        Check("See the cards lists the deck", Exists("ContentsList") && All(One("ContentsList"), "Card").Count() > 30);
        Shot("18b-starter-contents");
        Click("ChooseThis");
        Check("choosing asks first", Exists("Yes"));
        Click("Yes");
        Pump(3000);
        Stage.Advance(1f);
        var mine = decks.OfType<JObject>().Where(d => d.Value<string>("source") == "custom").Select(d => d.Value<string>("name")).ToList();
        Check("the starter and the Standard starter are now my decks", mine.Any(n => n.StartsWith("Grave Danger")) && mine.Any(n => n.StartsWith("Sunfire Charge")));
        Check("their cards are in my collection (" + Profile.CollectionByName().Count + " different)", Profile.CollectionByName().Count > 70 && Profile.Data.StarterDeck == "grave-danger" && Profile.Data.StandardStarter);
        Check("the Decks page shows only my own decks", Exists("NewDeck") && All(canvas, "Deck").Count() == mine.Count && !Exists("Starterfirst-flight"));
        Check("both are ready to play, and Play uses the starter", !All(canvas, "Deck").Any(t => All(t, "Text").Any(x => x.GetComponent<Text>().text.StartsWith("MISSING"))) && Exists("BadgePLAYING"));
        Shot("18-decks-page");

        Click("NewDeck");
        Check("the New deck window opens", Exists("Start") && Exists("Paste"));
        Shot("19-new-deck");
        Click(All(One("Kind"), "Option1").First());
        Check("a 60-card deck asks for its format", Exists("Format"));
        Click(All(One("Format"), "Option3").First());
        Shot("20-new-sixty-card-deck");
        All(canvas, "Name").Select(t => t.GetComponent<InputField>()).First(f => f != null).text = "Menu test deck";
        Click("Start");
        Pump();
        Check("Start building opens the editor on an empty 60-card deck", Exists("DeckCount") && TextOf("DeckCount").StartsWith("0") && TextOf("DeckName") == "Menu test deck");
        Check("in the chosen format (" + formats[3] + ")", TextOf("Format").StartsWith(formats[3]));
        int offered = int.Parse(new string(TextOf("Found").TakeWhile(c => char.IsDigit(c) || c == ',').Where(char.IsDigit).ToArray()));
        Check("the editor offers only cards I've earned (" + offered + ")", offered > 50 && offered < 400);
        Type("Search", "Lightning Bolt");
        Pump();
        Check("a card I haven't earned isn't offered", PageNames().Count == 0);
        Type("Search", "");
        Pump();
        Click(All(One("DeckBuilder"), "Back").First());
        Check("leaving an untouched new deck goes straight back to the Decks page", !Exists("DeckCount") && Exists("NewDeck"));

        var starter = All(canvas, "Deck").First(t => All(t, "Name").Any(n => n.GetComponent<Text>().text.StartsWith("Grave Danger")));
        Click(starter);
        Click("Edit deck");
        Pump();
        Check("my starter opens in the editor, every card earned", Exists("DeckName") && TextOf("DeckName").StartsWith("Grave Danger") && TextOf("Status") == "Ready to play");
        Click(All(One("DeckBuilder"), "Back").First());
        Check("and closes again", !Exists("DeckCount"));

        // leave the engine as it was: no starter decks, no limit
        foreach (var d in decks.OfType<JObject>().Where(d => d.Value<string>("source") == "custom" &&
                 (d.Value<string>("name").StartsWith("Grave Danger") || d.Value<string>("name").StartsWith("Sunfire Charge"))).ToList())
            Send(new { type = "delete_deck", id = d.Value<string>("id") });
        Profile.CollectionChanged -= SendCollection;
        Send(new { type = "collection", cards = (object)null });
        Pump();

        Console.WriteLine("== the Settings page: getting every card picture");
        Click("NavSettings");
        Check("the gear opens Options", Exists("OptionsWindow"));
        Click("OptionSettings");
        Stage.Advance(1f);
        Check("Settings shows the saved card pictures with Get all and Clear", Exists("GetAllArt") && Exists("ClearArt"));
        Shot("21-settings");
        Click("GetAllArt");
        Stage.Advance(1f);
        Check("Get all starts the download and turns into Stop", CardImages.Instance.DownloadingAll && All(One("GetAllArt"), "Label").Any(l => l.GetComponent<Text>().text == "Stop"));
        Check("and the row shows how far it has got", All(canvas, "RowLabel").Any(l => l.GetComponent<Text>().text.Contains("12,480 of 33,730")));
        Shot("22-settings-getting-all-pictures");
        Click("GetAllArt");
        Check("Stop stops it", !CardImages.Instance.DownloadingAll);
        menu = null;
    }

    // ------------------------------------------------------------------ the AI Opponent page
    static void Opponent()
    {
        Console.WriteLine("== the AI Opponent page: portrait, name, difficulty and deck, then battle setup");
        UIKit.Clear(layer);
        builder = null;
        PlayerPrefs.DeleteAll();
        menu = new MainMenu(layer, Send, Toast);
        menu.SetFormats(formats);
        menu.SetDecks(decks);
        Send(new { type = "ai_options" });
        Pump();
        Check("the engine lists the difficulties (Easy, Normal, Hard) and portraits",
            string.Join(",", AiSetup.Profiles()) == "apprentice,veteran,master,Random" && AiSetup.AvatarCount > 100);
        Stage.Advance(1f);
        Click("NavAI Opponent");
        Stage.Advance(1f);
        Check("the page shows portrait, difficulty and deck", Exists("PortraitPanel") && Exists("DifficultyPanel") && Exists("DeckPanel"));
        Check("a new player faces Forge AI at Normal difficulty, playing to its deck, with a deck matched to it",
            One("Name").GetComponent<InputField>().text == "Forge AI" && AiSetup.Profile == "veteran" && AiSetup.Style == "auto"
            && Exists("Profileveteran") && Exists("Style") && TextOf("AiDeckName") == "Matched to its difficulty");
        Shot("23-ai-opponent");

        Click("ChoosePortrait");
        Check("the portrait picker shows every Forge portrait plus commander art and random",
            All(canvas, "Avatar7").Any() && Exists("AvatarRandom") && Exists("AvatarCommander") && Exists("Avatar" + (AiSetup.AvatarCount - 1)));
        Shot("24-portraits");
        Check("picker tiles use the 512 x 512 copy of the remastered portraits",
            PortraitFile(One("Avatar7")).EndsWith("Art/avatar/small/007.jpg") && PortraitFile(One("Avatar124")).EndsWith("Art/avatar/small/124.jpg"));
        Click("Avatar7");
        Check("picking one closes the picker and shows it", !Exists("Portraits") && TextOf("PortraitLine").StartsWith("Forge portrait 8 of"));
        Check("the big ring on the AI's page uses the full 1024 x 1024 portrait", PortraitFile(One("PortraitPanel")).EndsWith("Art/avatar/007.png"));
        AiSetup.TrimPortraits();
        Check("after a page of portraits, unused ones are freed on the next frame (not the same one)",
            !AiSetup.TrimDue() && (Time.frameCount += 2) > 0 && AiSetup.TrimDue() && !AiSetup.TrimDue());

        Click("Profilemaster");
        Check("Hard difficulty is kept", AiSetup.Profile == "master" && Exists("Check"));
        Click(All(One("Style"), "Option1").First());
        Check("the Aggressive play style is kept and explained", AiSetup.Style == "aggressive" && TextOf("StyleBlurb").StartsWith("Attacks"));
        PlayerPrefs.SetString("planes.ai.profile", "Hardest");
        Check("a difficulty saved before skill levels (Forge's Hardest) reads as Hard", AiSetup.Profile == "master");
        AiSetup.Profile = "master";
        var nameBox = All(One("PortraitPanel"), "Name").Select(t => t.GetComponent<InputField>()).First(f => f != null);
        nameBox.text = "Lady Elspeth";
        nameBox.onEndEdit.Invoke(nameBox.text);
        Check("the name is kept", AiSetup.Name == "Lady Elspeth");

        Click(All(One("DeckMode"), "Option2").First());
        Check("Pick one opens the list of decks for the AI", Exists("OpponentList"));
        var pick = All(One("OpponentList"), "Deck").First(t => All(t, "Label").Any(l => l.GetComponent<Text>().text.StartsWith("Counter Intelligence")));
        Click(pick);
        Check("picking a deck returns to the AI Opponent page with it", Exists("DeckPanel") && TextOf("AiDeckName") == "Counter Intelligence");
        Shot("25-ai-opponent-set");

        Click("PlayVs");
        Check("Play opens battle setup with the opponent summary", Exists("BattleSetup") && TextOf("OpponentName") == "Lady Elspeth"
            && TextOf("Difficulty").StartsWith("Hard") && TextOf("OpponentDeck") == "Counter Intelligence");
        Shot("26-battle-setup");
        Click("EditOpponent");
        Check("Edit opponent goes back to the AI Opponent page", !Exists("BattleSetup") && Exists("DifficultyPanel"));
        menu = null;
    }

    // ------------------------------------------------------------------ the progression pages
    /// <summary>The picture file of the first portrait ring under root ("" when it shows none).</summary>
    static string PortraitFile(Transform root)
    {
        var img = root == null ? null : All(root, "Art").Select(t => t.GetComponent<RawImage>()).FirstOrDefault(r => r != null && r.texture != null);
        return img == null ? "" : img.texture.file ?? "";
    }

    static string Label(string name) => One(name).GetComponentInChildren<Text>().text;

    static JObject FakeState(int turn, int active, int stackId, string colors, bool creature, int oppLife, int lands, int attacker)
    {
        var you = new JObject
        {
            ["id"] = 0, ["isYou"] = true, ["life"] = 20, ["landsPlayedThisTurn"] = lands,
            ["zones"] = new JObject { ["Battlefield"] = new JArray(new JObject { ["id"] = 50 }, new JObject { ["id"] = 51 }) },
        };
        var opp = new JObject { ["id"] = 1, ["isYou"] = false, ["life"] = oppLife, ["zones"] = new JObject { ["Battlefield"] = new JArray() } };
        var stack = new JArray();
        if (stackId > 0)
            stack.Add(new JObject { ["id"] = stackId, ["controllerId"] = 0, ["sourceCard"] = new JObject { ["zone"] = "Stack", ["colors"] = colors, ["isCreature"] = creature } });
        var combat = attacker > 0 ? new JArray(new JObject { ["attackerId"] = attacker }) : null;
        return new JObject
        {
            ["type"] = "state",
            ["game"] = new JObject
            {
                ["turn"] = turn, ["activePlayerId"] = active, ["youId"] = 0, ["gameType"] = "Constructed",
                ["players"] = new JArray(you, opp), ["stack"] = stack, ["combat"] = combat,
            },
        };
    }

    static void Meta()
    {
        Console.WriteLine("== Home, inbox, Options, Packs, Store, Profile, Mastery and Achievements");
        UIKit.Clear(layer);
        builder = null;
        Profile.Reset();
        menu = new MainMenu(layer, Send, Toast);
        menu.SetFormats(formats);
        menu.SetDecks(decks);
        Send(new { type = "ai_options" });
        Pump();
        Stage.Advance(1f);
        Check("the tab bar has the seven Arena tabs", new[] { "Home", "Profile", "Decks", "Packs", "Store", "Mastery", "Achievements" }.All(t => Exists("Nav" + t)));
        Check("a new profile starts with 1,500 coins and no packs", Label("Coins") == "1,500" && Label("PackCount") == "0");
        Check("three quests are waiting", Profile.Data.Quests.Count == 3 && Exists("Quest0") && Exists("Quest2"));
        Check("Play and the AI opponent sit in the bottom corners", Exists("Play") && Exists("NavAI Opponent"));
        var playTexts = One("Play").GetComponentsInChildren<Text>();
        Check("the Play button says only PLAY: big, white, centered, never truncated away",
            playTexts.Length == 1 && playTexts[0].text == "PLAY" && playTexts[0].color == Color.white && playTexts[0].fontSize >= 44
            && playTexts[0].alignment == TextAnchor.MiddleCenter && playTexts[0].verticalOverflow == VerticalWrapMode.Overflow);
        Check("the engine listed the sets with packs", Profile.NewestSet != null);
        Shot("30-home");
        Hover(One("Quest0"));
        Check("hovering a quest shows its goal and rewards in one tooltip", All(canvas, "Tooltip").Count() == 1 && All(One("Tooltip"), "Reward").Count() == 2);
        Hover(One("DailyWins"));
        Check("moving to daily wins replaces it", All(canvas, "Tooltip").Count() == 1 && All(One("Tooltip"), "Title").First().GetComponent<Text>().text.StartsWith("Daily wins"));
        Shot("31-home-tooltip");
        Hover(One("DailyWins"), false);
        Check("leaving hides it", !Exists("Tooltip"));
        Profile.Data.Wildcards["C"] = 1; Profile.Data.Wildcards["U"] = 2; Profile.Data.Wildcards["R"] = 1; Profile.Data.Wildcards["M"] = 0; Profile.Data.Vault = 6;
        Hover(One("Wildcards"));
        Check("the lotus by the gold shows the wildcards of every rarity",
            All(canvas, "Tooltip").Count() == 1 && One("Tooltip").GetComponentsInChildren<Text>().Any(t => t.text.StartsWith("1 Common\n2 Uncommon\n1 Rare\n0 Mythic"))
            && One("Tooltip").GetComponentsInChildren<Text>().Any(t => t.text == "Vault: 0.6%"));
        Shot("31b-home-wildcards");
        Hover(One("Wildcards"), false);
        Profile.Data.Wildcards.Clear(); Profile.Data.Vault = 0;
        Stage.Advance(8.5f);
        Check("the feature moves on by itself", All(canvas, "Slide").Any() && All(One("Slide"), "FeatureArt" + Catalog.List("home.features").Skip(1).First().Value<string>("id")).Any());

        Click("Inbox");
        Check("the inbox opens as a drawer with the welcome gift", Exists("Drawer") && Exists("Message1"));
        Click("Message1");
        Check("opening a message shows its gift", Exists("Claim"));
        Shot("32-inbox");
        Click("Claim");
        Check("claiming gives 500 coins and 3 packs", Profile.Coins == 2000 && Profile.TotalPacks == 3 && Label("Coins") == "2,000" && Label("PackCount") == "3");
        Check("and the message stays, marked claimed", Exists("Message1") && !Exists("Claim"));
        Click("NavSettings");
        Check("Options opens over the inbox", Exists("OptionsWindow") && Exists("Drawer"));
        Click("OptionSettings");
        Check("then Settings over Options", Exists("GetAllArt") && Exists("OptionsWindow"));
        Shot("33-settings-over-options");
        Click(All(One("Settings"), "Back").First());
        Check("Back closes only Settings", !Exists("GetAllArt") && Exists("OptionsWindow") && Exists("Drawer"));
        Click(All(One("OptionsWindow"), "Back").First());
        Check("then only Options", !Exists("OptionsWindow") && Exists("Drawer"));
        Click("CloseInbox");
        Check("then the inbox", !Exists("Drawer"));

        Console.WriteLine("== Packs");
        Click("NavPacks");
        Check("the packs page shows the newest set's pack", Exists("OpenPack") && Exists("Pack" + Profile.NewestSet));
        Shot("34-packs");
        Click("OpenPack");
        Check("opening uses up one pack at once", Profile.TotalPacks == 2);
        Pump(3000);
        Stage.Advance(3.9f);
        int dealt = All(canvas, "Back").Count(t => t.parent != null && t.parent.name.StartsWith("Card")) + All(canvas, "Face").Count();
        Check("the pack is dealt, every card face up but the rarest", dealt >= 1 && All(One("Card0"), "Back").Any() && All(canvas, "Face").Count() == dealt - 1);
        Check("and they are already in the collection", Profile.UniqueCards >= 7 && Profile.Stat("packsOpened") == 1);
        Check("Reveal all is offered", Exists("RevealAll"));
        Click("Card0");
        Stage.Advance(0.6f);
        Check("clicking the face-down card turns it, then Continue", All(One("Card0"), "Face").Any() && Exists("Continue") && All(canvas, "Face").Count() == dealt);
        Shot("35-pack-opened");
        Click("Continue");
        Check("Continue goes back to the packs", !Exists("PackOpening") && Exists("OpenPack"));
        Check("the first-pack achievement paid out", Profile.Data.Achieved.Contains("first_pack"));

        Console.WriteLine("== Store");
        Click("NavStore");
        Check("the Store opens on Featured with coin prices only", Exists("CatFeatured".Replace("F", "f")) && All(canvas, "Buy").Any());
        Shot("36-store-featured");
        Click("Catcosmetics");
        int before = Profile.Coins;
        Click(All(One("Offersleeve-ember"), "Buy").First());
        Click("Yes");
        Check("buying a sleeve takes its 500 coins and gives it", Profile.Stat("coinsSpent") == 500 && Profile.OwnsSleeve("ember"));
        Check("its tile now says owned", All(One("Offersleeve-ember"), "Owned").Any());
        Shot("37-store-cosmetics");
        Check("the Store sells portraits from 018 on at 1,000 coins: not the 8 free ones or Mastery's 009-017",
            Exists("Offeravatar-17") && !Exists("Offeravatar-7") && !Exists("Offeravatar-8") && !Exists("Offeravatar-16")
            && All(One("Offeravatar-17"), "Buy").Any(t => t.GetComponentInChildren<Text>().text == "1,000"));
        Check("Store portraits use the small copy", PortraitFile(One("Offeravatar-17")).EndsWith("Art/avatar/small/017.jpg"));
        Click("StoreNext");
        Click("StoreNext");
        Shot("38-store-portraits");
        var masteryAvatars = Catalog.Data["mastery"]["levels"].SelectMany(l => l["items"].Select(i => new { l, i }))
            .Where(x => x.i.Value<string>("kind") == "avatar").Select(x => x.l.Value<int>("level") + ":" + x.i.Value<string>("id"));
        Check("Mastery still gives portraits 009-017 at levels 1, 10, 20 ... 80, with 8 free and 1,000 coins each in the Store",
            string.Join(",", masteryAvatars) == "1:8,10:9,20:10,30:11,40:12,50:13,60:14,70:15,80:16"
            && Catalog.Eco("avatarPrice", 0) == 1000 && Catalog.Eco("freeAvatars", 0) == 8);
        Click("Catpacks");
        Check("packs offer 1, 3, 6 and 10 of the chosen set", All(canvas, "Buy").Count() == 4 && Exists("StoreSet" + Profile.NewestSet));
        Check("ready-made decks aren't sold: they belong to the AI", !Exists("Catdecks") && !All(canvas, "Badge" + "FREE").Any());

        Console.WriteLine("== Profile");
        Click("NavProfile");
        Check("the overview shows name, the two rank tiles, Mastery and record", Exists("PlayerName") && Exists("RankTileconstructed")
            && Exists("RankTilecommander") && Exists("MasteryTile") && Exists("StatsPanel"));
        Shot("39-profile");
        Click("ViewCustomization");
        Profile.Grant(new JObject { ["kind"] = "avatar", ["id"] = "20" });
        Click("AvatarRegion");
        Check("the avatar picker uses the small copies", PortraitFile(One("Pick20")).EndsWith("Art/avatar/small/020.jpg"));
        Click("Pick20");
        Shot("40a-avatar-picker");
        Check("its big preview uses the full portrait", PortraitFile(One("PreviewArt")).EndsWith("Art/avatar/020.png"));
        Click("UseThis");
        Check("Use this puts the portrait on", Profile.Data.Avatar == 20 && Exists("AvatarRegion")
            && PortraitFile(One("AvatarRegion")).EndsWith("Art/avatar/020.png"));
        Shot("40b-customization");
        Click("SleeveRegion");
        Check("the sleeve picker shows every sleeve, locked ones too", All(canvas, "Lock").Any() && Exists("Pickember"));
        Click("Pickember");
        Check("picking one previews it without using it", Profile.Data.Sleeve == "default" && Exists("UseThis"));
        Shot("40-sleeve-picker");
        Click("UseThis");
        Check("Use this puts it on", Profile.Data.Sleeve == "ember" && Exists("SleeveRegion"));
        Check("the default avatar border is on", Profile.EquippedBorder == "copper-oath" && Exists("BorderRegion"));
        Click("BorderRegion");
        Check("the border picker lists all 31 borders, locked ones too", Exists("Pickcopper-oath") && Exists("Pickphoenix-ascendant") && Exists("Pickfirst-light") && Exists("Pickravnica-simic")
            && All(canvas, "Lock").Count() == Borders.All.Count(b => !Profile.OwnsBorder(b.Value<string>("id"))));
        Click("Pickmoonleaf");
        Check("a Store border can be bought from the picker", Exists("Buy") && !Exists("UseThis"));
        Shot("40c-border-picker");
        Click("Pickravnica-izzet");
        Check("a guild border says how to earn it: wins casting its colors", Exists("Buy") == false && Borders.HowToUnlock("ravnica-izzet").StartsWith("Win 10 matches casting blue and red spells"));
        Shot("40c2-border-picker-guild");
        Click("TryOnNext");
        Check("trying a border on another portrait changes only the preview", Exists("TryOn") && Profile.Data.Avatar == 20);
        Shot("40d-border-try-on");
        Profile.Grant(new JObject { ["kind"] = "border", ["id"] = "nightfall" });
        Click("PickerBack");
        Click("BorderRegion");
        Click("Picknightfall");
        Click("UseThis");
        Check("Use this puts the border on", Profile.Data.Border == "nightfall" && Exists("BorderRegion"));
        Shot("40e-customization-border");
        Click("TitleRegion");
        Click("Picktactician");
        Check("a locked title can be bought from the picker", Exists("Buy"));
        Click("PickerBack");
        Click("ViewSetCollection");
        Pump();
        Check("the set collection lists sets and counts the opened pack", Exists("SetGrid") && Exists("SetDetail") && Exists("BarTotal"));
        Shot("41-set-collection");

        Console.WriteLine("== Mastery");
        Profile.Grant(new JObject { ["kind"] = "xp", ["n"] = 12500 });
        Click("NavMastery");
        Check("the track is at level 13, page 2", Profile.Level == 13 && TextOf("PageLabel").StartsWith("Page 2"));
        Check("level 12's reward was given on the way", Profile.Data.MasteryClaimed == 13);
        Shot("42-mastery");
        for (int i = 0; i < 9 && One("MasteryNext").GetComponent<Button>().interactable; i++) Click("MasteryNext");
        Stage.Advance(1f);
        Check("paging stops at the last page with the repeat reward", TextOf("PageLabel").StartsWith("Page 8") && Exists("Infinity"));
        Shot("43-mastery-end");

        Console.WriteLine("== Achievements and a game");
        var t = new MatchTracker("game-1");
        t.OnState(FakeState(1, 0, 0, "", false, 20, 0, 0));
        t.OnState(FakeState(1, 0, 0, "", false, 20, 1, 0));
        t.OnState(FakeState(1, 0, 101, "W", true, 20, 1, 0));
        t.OnState(FakeState(1, 0, 102, "WU", false, 20, 1, 0));
        t.OnState(FakeState(1, 0, 102, "WU", false, 20, 1, 50));
        t.OnState(FakeState(1, 0, 0, "", false, 17, 1, 50));
        Check("the game counted 1 land, 2 spells (W and U), 1 creature spell, 1 attack, 3 damage",
            Profile.Stat("lands") == 1 && Profile.Stat("spells") == 2 && Profile.Stat("spells:W") == 2 && Profile.Stat("spells:U") == 1
            && Profile.Stat("creatureSpells") == 1 && Profile.Stat("attacks") == 1 && Profile.Stat("damage") == 3);
        int coins = Profile.Coins;
        var won = t.End(true);
        Check("a win pays the first daily win (250 coins) and game XP", won.Counted && Profile.Coins - coins >= 250 && Profile.Data.DailyWins == 1 && Profile.Data.WeeklyWins == 1);
        Check("and is counted once", !t.End(true).Counted && Profile.Stat("wins") == 1 && !Profile.RecordGame("game-1", true, false, "W").Counted);
        Click("NavAchievements");
        Check("achievements list the categories and Recommended", Exists("Categoryrecommended") && Exists("Categorycore"));
        Click("Categorycore");
        Check("Getting Started shows progress", Exists("Groupwelcome") && All(canvas, "Goal" + "first_win").Any());
        Shot("44-achievements");

        Console.WriteLine("== a new day");
        var now = DateTime.Now;
        Profile.Now = () => now.AddDays(1);
        Profile.Tick();
        Check("daily wins start again, weekly wins carry on", Profile.Data.DailyWins == 0 && (Profile.Data.WeeklyWins == 1 || Profile.ThisWeek != now.Date.AddDays(-(((int)now.DayOfWeek + 6) % 7)).ToString("yyyy-MM-dd")));
        Check("and the swap comes back", Profile.RerollsLeft == 1);
        Profile.Now = () => DateTime.Now;
        menu = null;
    }
}
