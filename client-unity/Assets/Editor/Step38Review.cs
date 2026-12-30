// Battle for the Planes - the Step 3.8 deck editor review in Unity (handoff Unity-review.md), on the disposable review
// sandbox only (ReviewSandbox.cs): Tools > Battle for the Planes > Review sandbox >
//   Step 3.8 - 1. Seed the sandbox       wildcards, a collection and the review decks (Stompy, Riverlight, Pile test,
//                                         Batch test, Partners), Play on Riverlight. Only in the sandbox.
//   Step 3.8 - 2. Run the checks         D2-D9 against the real editor and the sandbox's engine, with answers held back,
//                                         repeated and reordered on purpose; results in Temp/Step38/checks.txt.
//   Step 3.8 - 3. Record the route       the review route at normal speed, 1920 x 1080 at 60 fps, UI sounds on (the game
//                                         has no music), as Temp/Step38/Step-3.8-Unity.mp4. The input is scripted
//                                         (a drawn pointer shows where it goes); everything else is the game.
//   Step 3.8 - 4. Stills                 720p and 1080p stills (the longest pile, the partner header, reduced motion).
// The recording runs in real time with the editor held to 60 fps: each rendered frame fills the 60th-of-a-second
// slots since the last one, and the sound track mixes the very samples the game played, at the moment it played them,
// at the volume of its voice and the sound setting.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using Unity.Collections;
using UnityEditor;
using UnityEditor.Media;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace Planes.EditorTools
{
    public static class Step38Review
    {
        public static string OutDir => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Temp", "Step38"));

        // ================================================================== menu

        [MenuItem("Tools/Battle for the Planes/Review sandbox/Step 3.8 - 1. Seed the sandbox")]
        public static void Seed() { Start("seed", Seeding()); }

        [MenuItem("Tools/Battle for the Planes/Review sandbox/Step 3.8 - 2. Run the checks")]
        public static void Checks() { Start("checks", Step38Checks.Run()); }

        [MenuItem("Tools/Battle for the Planes/Review sandbox/Step 3.8 - 3. Record the route (1080p, 60 fps)")]
        public static void Record() { Start("record", Step38Route.Run(false)); }

        [MenuItem("Tools/Battle for the Planes/Review sandbox/Step 3.8 - 3b. Record the route with reduced motion")]
        public static void RecordCalm() { Start("record-calm", Step38Route.Run(true)); }

        [MenuItem("Tools/Battle for the Planes/Review sandbox/Step 3.8 - 4. Stills (720p and 1080p)")]
        public static void Stills() { Start("stills", Step38Route.Stills()); }

        const string KeyAuto = "planes.step38.auto";

        /// <summary>Plays in a fresh sandbox, waits for the menu, seeds it, then runs what was asked: "checks",
        /// "record", "record-calm", "stills" or "all" (checks, stills, then both recordings).</summary>
        static void Auto(string what)
        {
            SessionState.SetString(KeyAuto, what);
            ReviewSandbox.PlayInSandbox();
        }

        [MenuItem("Tools/Battle for the Planes/Review sandbox/Step 3.8 - Play, seed and run everything")]
        public static void AutoAll() { Auto("all"); }

        [MenuItem("Tools/Battle for the Planes/Review sandbox/Step 3.8 - Play, seed and run the checks")]
        public static void AutoChecks() { Auto("checks"); }

        [MenuItem("Tools/Battle for the Planes/Review sandbox/Step 3.8 - Play, seed and record")]
        public static void AutoRecord() { Auto("record"); }

        [InitializeOnLoadMethod]
        static void Watch()
        {
            EditorApplication.update -= AutoTick;
            EditorApplication.update += AutoTick;
        }

        static float readySince = -1f;

        static void AutoTick()
        {
            string what = SessionState.GetString(KeyAuto, "");
            if (what == "" || !EditorApplication.isPlaying || Runner.Busy) { if (!EditorApplication.isPlaying) readySince = -1f; return; }
            var menu = Drive.Menu;
            bool ready = menu != null && Drive.Get(menu, "decks") != null;
            if (!ready) { readySince = -1f; return; }
            if (readySince < 0) { readySince = Time.realtimeSinceStartup; return; }
            if (Time.realtimeSinceStartup - readySince < 3f) return;
            SessionState.EraseString(KeyAuto);
            var profileFile = typeof(Profile).GetProperty("FilePath", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null) as string;
            if (profileFile == null || !profileFile.Contains("PlanesReviewSandbox")) { Debug.LogError("Step38: not in the sandbox (" + profileFile + "): nothing run."); return; }
            Directory.CreateDirectory(OutDir);
            Runner.Go("auto " + what, Sequence(what));
        }

        static IEnumerator Sequence(string what)
        {
            yield return Seeding();
            yield return Drive.Wait(1f);
            if (what == "checks" || what == "all") yield return Step38Checks.Run();
            if (what == "stills" || what == "all") yield return Step38Route.Stills();
            if (what == "record" || what == "all") yield return Step38Route.Run(false);
            if (what == "record-calm" || what == "all") yield return Step38Route.Run(true);
            File.WriteAllText(Path.Combine(OutDir, "auto-done.txt"), what + " " + DateTime.Now.ToString("HH:mm:ss"));
        }

        static void Start(string what, IEnumerator job)
        {
            if (!EditorApplication.isPlaying) { Debug.LogError("Step38: press Tools > Battle for the Planes > Review sandbox > Play in a disposable sandbox first."); return; }
            var file = typeof(Profile).GetProperty("FilePath", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null) as string;
            if (!ReviewSandbox.Active || file == null || !file.Contains("PlanesReviewSandbox"))
            {
                Debug.LogError("Step38: this runs on the disposable review sandbox only (" + ReviewSandbox.Describe() + ").");
                return;
            }
            Directory.CreateDirectory(OutDir);
            Runner.Go(what, job);
        }

        // ================================================================== the sandbox's player, decks and collection

        public static readonly string[] Stompy =
        {
            "1 Llanowar Elves", "4 Elvish Mystic", "4 Pelt Collector", "4 Collected Company", "4 Steel Leaf Champion",
            "4 Experiment One", "4 Avatar of the Resolute", "3 Aspect of Hydra", "2 Blossoming Defense", "3 Vines of Vastwood",
            "4 Ambush Viper", "4 Strangleroot Geist", "1 Arbor Elf", "18 Forest", "", "Sideboard", "2 Natural State", "3 Thrun, the Last Troll",
        };

        public static readonly string[] Riverlight =
        {
            "4 Lightning Bolt", "4 Goblin Guide", "4 Monastery Swiftspear", "4 Lava Spike", "4 Rift Bolt", "4 Skewer the Critics",
            "4 Light Up the Stage", "4 Eidolon of the Great Revel", "4 Skullcrack", "4 Searing Blaze", "20 Mountain",
        };

        public static readonly string[] PileOnes =
        {
            "Llanowar Elves", "Elvish Mystic", "Arbor Elf", "Experiment One", "Pelt Collector", "Noble Hierarch", "Birds of Paradise",
            "Avacyn's Pilgrim", "Joraga Treespeaker", "Young Wolf", "Steppe Lynx", "Champion of the Parish", "Thraben Inspector",
            "Goblin Guide", "Monastery Swiftspear", "Grim Lavamancer", "Delver of Secrets", "Faerie Miscreant", "Ignoble Hierarch",
            "Kird Ape", "Figure of Destiny", "Student of Warfare", "Soldier of the Pantheon", "Elite Vanguard", "Savannah Lions",
            "Glistener Elf", "Signal Pest", "Jackal Pup",
        };

        public static readonly string[] BatchUnowned =
        {
            "Giant Growth", "Rampant Growth", "Naturalize", "Grizzly Bears", "Centaur Courser", "Elvish Visionary", "Nettle Sentinel",
            "Wild Growth", "Utopia Sprawl", "Llanowar Visionary", "Harmonize", "Sylvan Scrying",
        };

        public static readonly string[] Partners = { "Commander", "1 Tymna the Weaver", "1 Thrasios, Triton Hero", "", "Deck", "1 Sol Ring", "40 Island", "40 Plains", "17 Swamp" };

        /// <summary>The copies the sandbox player owns: every card of the review decks except the copies the review
        /// crafts (Stompy is short of 1 Elvish Mystic, 2 Pelt Collector and 2 Collected Company; the batch deck owns none).</summary>
        static Dictionary<string, int> Owned()
        {
            var own = new Dictionary<string, int>();
            Action<string, int> give = (n, c) => own[n] = Math.Max(own.TryGetValue(n, out var had) ? had : 0, c);
            foreach (var line in Stompy.Concat(Riverlight))
            {
                var p = ParseLine(line);
                if (p.Key != null) give(p.Key, p.Value);
            }
            own["Llanowar Elves"] = 4;
            own["Elvish Mystic"] = 3;
            own["Pelt Collector"] = 2;
            own["Collected Company"] = 2;
            foreach (var n in PileOnes) give(n, n == "Goblin Guide" ? 4 : 1);
            foreach (var n in new[] { "Tymna the Weaver", "Thrasios, Triton Hero", "Sol Ring", "Kraum, Ludevic's Opus", "Ghalta, Primal Hunger" }) give(n, 1);
            own.Remove("Forest"); own.Remove("Mountain");
            return own;
        }

        static KeyValuePair<string, int> ParseLine(string line)
        {
            int sp = line.IndexOf(' ');
            if (sp <= 0 || !int.TryParse(line.Substring(0, sp), out var n)) return new KeyValuePair<string, int>(null, 0);
            return new KeyValuePair<string, int>(line.Substring(sp + 1), n);
        }

        /// <summary>The review's starting wallet (common, uncommon, rare, mythic), as in the study.</summary>
        public static void Wallet(int c, int u, int r, int m)
        {
            var d = Profile.Data;
            d.Wildcards["C"] = c; d.Wildcards["U"] = u; d.Wildcards["R"] = r; d.Wildcards["M"] = m;
            Profile.Save();
        }

        public static void SetCollection(Dictionary<string, int> own)
        {
            var d = Profile.Data;
            d.Collection.Clear();
            foreach (var kv in own) d.Collection["|" + kv.Key] = kv.Value;
            Profile.Save();
            RaiseCollectionChanged();
        }

        public static void RaiseCollectionChanged()
        {
            var f = typeof(Profile).GetField("CollectionChanged", BindingFlags.NonPublic | BindingFlags.Static);
            (f != null ? f.GetValue(null) as Action : null)?.Invoke();
        }

        static IEnumerator Seeding()
        {
            var log = new List<string>();
            Profile.Data.StarterDeck = "review sandbox";        // no starter picker: the review brings its own decks
            Wallet(5, 3, 5, 1);
            SetCollection(Owned());
            log.Add("wallet C5 U3 R5 M1, " + Profile.Data.Collection.Count + " card names owned");
            yield return new WaitForSecondsRealtime(1f);
            var made = new Dictionary<string, string>();
            foreach (var d in new[]
            {
                new { Name = "Riverlight", Kind = "constructed", Format = "Modern", Lines = Riverlight },
                new { Name = "Stompy", Kind = "constructed", Format = "Modern", Lines = Stompy },
                new { Name = "Pile test", Kind = "constructed", Format = "Freeform", Lines = PileOnes.Select(n => (n == "Goblin Guide" ? "2 " : "1 ") + n).Concat(new[] { "31 Mountain" }).ToArray() },
                new { Name = "Batch test", Kind = "constructed", Format = "Freeform", Lines = BatchUnowned.Select(n => "1 " + n).Concat(new[] { "48 Forest" }).ToArray() },
                new { Name = "Partners", Kind = "commander", Format = (string)null, Lines = Partners },
            })
            {
                string id = null;
                yield return Drive.NewDeckSaved(d.Name, d.Kind, d.Format, string.Join("\n", d.Lines), x => id = x);
                made[d.Name] = id;
                log.Add(d.Name + " -> " + (id ?? "NOT SAVED"));
            }
            if (made.TryGetValue("Riverlight", out var river) && river != null)
            {
                PlayerPrefs.SetString("planes.playDeck", river);
                PlayerPrefs.Save();
            }
            File.WriteAllLines(Path.Combine(OutDir, "seed.txt"), log);
            Debug.Log("Step38 seed:\n" + string.Join("\n", log));
        }
    }

    // ====================================================================== the coroutine host

    public sealed class Runner : MonoBehaviour
    {
        static Runner live;
        public static bool Busy => live != null;

        public static void Go(string what, IEnumerator job)
        {
            if (live != null) { Debug.LogError("Step38: " + live.name + " is still running."); return; }
            var go = new GameObject("Step38 " + what);
            live = go.AddComponent<Runner>();
            live.StartCoroutine(live.Wrap(what, job));
        }

        static string logPath;

        static void Logged(string text, string stack, LogType type)
        {
            lock (typeof(Runner)) try
            {
                if (logPath != null) File.AppendAllText(logPath, DateTime.Now.ToString("HH:mm:ss.fff") + " " + type + " " + text
                    + (type == LogType.Exception || type == LogType.Error ? "\n" + stack : "") + "\n");
            }
            catch (Exception) { }
        }

        void OnDestroy() { Application.logMessageReceivedThreaded -= Logged; }

        IEnumerator Wrap(string what, IEnumerator job)
        {
            logPath = Path.Combine(Step38Review.OutDir, "console.txt");
            Application.logMessageReceivedThreaded -= Logged;
            Application.logMessageReceivedThreaded += Logged;
            Debug.Log("Step38: " + what + " started");
            var stack = new Stack<IEnumerator>();
            stack.Push(job);
            while (stack.Count > 0)
            {
                object current;
                try
                {
                    if (!stack.Peek().MoveNext()) { stack.Pop(); continue; }
                    current = stack.Peek().Current;
                }
                catch (Exception e)
                {
                    Debug.LogError("Step38: " + what + " failed: " + e);
                    break;
                }
                if (current is IEnumerator nested) stack.Push(nested);
                else yield return current;
            }
            if (Recorder.Live != null) Recorder.Live.End();      // a recording cut short is still closed properly
            Drive.Release();
            Debug.Log("Step38: " + what + " finished");
            live = null;
            Destroy(gameObject);
        }
    }

    // ====================================================================== driving the real screens

    public static class Drive
    {
        const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        public static MainMenu Menu => typeof(MainMenu).GetField("current", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null) as MainMenu;
        public static DeckBuilder Builder => Menu != null ? Get(Menu, "builder") as DeckBuilder : null;

        public static object Get(object o, string name)
        {
            var f = o.GetType().GetField(name, All);
            if (f == null) throw new MissingFieldException(o.GetType().Name, name);
            return f.GetValue(o);
        }

        public static void Set(object o, string name, object value)
        {
            var f = o.GetType().GetField(name, All);
            if (f == null) throw new MissingFieldException(o.GetType().Name, name);
            f.SetValue(o, value);
        }

        public static object Call(object o, string name, params object[] args)
        {
            var m = o.GetType().GetMethods(All).FirstOrDefault(x => x.Name == name && x.GetParameters().Length == args.Length
                        && x.GetParameters().Select((p, i) => args[i] == null || p.ParameterType.IsInstanceOfType(args[i]) || p.ParameterType.IsValueType).All(ok => ok));
            if (m == null) throw new MissingMethodException(o.GetType().Name, name);
            return m.Invoke(o, args);
        }

        // ---------------------------------------------------------------- what went to the engine and came back

        public static readonly List<JObject> Sent = new List<JObject>();
        public static readonly List<string> Traced = new List<string>();
        public static readonly List<JObject> Held = new List<JObject>();
        /// <summary>Which incoming messages the checks keep back (null: none).</summary>
        public static Func<JObject, bool> Hold;
        static Action<object> menuSend;

        public static void Listen()
        {
            Traced.Clear();
            DeckBuilder.Trace = s => Traced.Add(s);
            DeckBuilder.Intercept = (b, m) =>
            {
                if (Hold == null || !Hold(m)) return false;
                Held.Add(m);
                return true;
            };
        }

        /// <summary>The builder's own send, wrapped so the checks see what it asks for.</summary>
        public static void Wrap(DeckBuilder b)
        {
            var f = typeof(DeckBuilder).GetField("send", All);
            var inner = (Action<object>)f.GetValue(b);
            if (inner.Target is SendTap) return;
            var tap = new SendTap { Inner = inner };
            f.SetValue(b, (Action<object>)tap.Send);
        }

        sealed class SendTap
        {
            public Action<object> Inner;
            public void Send(object m)
            {
                var j = m as JObject ?? JObject.FromObject(m);
                Sent.Add(j);
                Inner(m);
            }
        }

        public static void Release()
        {
            DeckBuilder.Trace = null;
            DeckBuilder.Intercept = null;
            DeckBuilder.PointerPosition = () => Input.mousePosition;
            Board.PointerPosition = () => Input.mousePosition;
            Hold = null;
            Held.Clear();
            Pointer.Hide();
            Time.captureDeltaTime = 0;
            InputOn(true);
        }

        public static void Raw(object m)
        {
            if (menuSend == null) menuSend = (Action<object>)Get(Menu, "send");
            menuSend(m);
        }

        public static int Count(string traced) { return Traced.Count(t => t == traced); }
        public static int CountStart(string prefix) { return Traced.Count(t => t.StartsWith(prefix)); }

        // ---------------------------------------------------------------- waiting

        public static IEnumerator Until(Func<bool> done, float seconds = 15f, string what = null)
        {
            float t0 = Time.realtimeSinceStartup;
            while (!done())
            {
                if (Time.realtimeSinceStartup - t0 > seconds) { Debug.LogWarning("Step38: gave up waiting" + (what != null ? " for " + what : "")); yield break; }
                yield return null;
            }
        }

        /// <summary>Game seconds (with a fixed capture step, one 60th a frame).</summary>
        public static IEnumerator Wait(float seconds)
        {
            float t0 = Time.unscaledTime;
            while (Time.unscaledTime - t0 < seconds - 0.0005f) yield return null;
        }

        // ---------------------------------------------------------------- decks

        /// <summary>Makes a deck through the editor itself (a pasted list), saves it and closes; id gets its id.</summary>
        public static IEnumerator NewDeckSaved(string name, string kind, string format, string text, Action<string> id)
        {
            var menu = Menu;
            var b = (DeckBuilder)Call(menu, "NewBuilder");
            b.OpenNew(kind, format, name, text);
            Wrap(b);
            yield return Until(() => (bool)Get(b, "opened"), 30f, "the new deck " + name);
            Call(b, "ClosePopups");                      // notes from the list, if any
            int before = Sent.Count;
            Call(b, "SendSave", null, false);
            yield return Until(() => Get(b, "savedId") != null, 20f, "saving " + name);
            id((string)Get(b, "savedId"));
            Call(b, "Close");
            yield return Wait(0.5f);
        }

        public static IEnumerator OpenDeck(string id)
        {
            var menu = Menu;
            if (id == null) throw new InvalidOperationException("Step38: no deck to open");
            Call(menu, "OpenBuilder", id);
            var b = Builder;
            Wrap(b);
            yield return Until(() => b != null && (bool)Get(b, "opened"), 30f, "opening " + id);
            yield return Until(() => !b.GridLocked && Get(b, "results") != null, 20f, "the first page");
            yield return Wait(0.3f);
        }

        public static string DeckId(string name)
        {
            var decks = Get(Menu, "decks") as JArray;
            var mine = decks?.OfType<JObject>().Where(x => x.Value<string>("name") == name).ToList() ?? new List<JObject>();
            var d = mine.FirstOrDefault(x => x.Value<string>("source") == "custom") ?? mine.FirstOrDefault();
            if (d == null) Debug.LogWarning("Step38: no deck named " + name + " in the menu's list (" + (decks == null ? "no list" : decks.Count + " decks") + ")");
            return d?.Value<string>("id");
        }

        // ---------------------------------------------------------------- input

        static PointerEventData Ped(PointerEventData.InputButton button = PointerEventData.InputButton.Left)
        {
            var p = new PointerEventData(EventSystem.current) { button = button, position = Pointer.Position, clickCount = 1 };
            return p;
        }

        static readonly List<GameObject> hovered = new List<GameObject>();

        static readonly FieldInfo currentModule = typeof(EventSystem).GetField("m_CurrentInputModule", All);

        /// <summary>The real mouse stops reaching the game while a route runs (only the drawn pointer acts). Switching the
        /// input module off is not enough: the event system keeps running the module it had in use, so a real mouse over
        /// the Game view still sent enter and exit to the cards (Step 4.8). It has to let go of it too.</summary>
        public static void InputOn(bool on)
        {
            var es = EventSystem.current;
            if (es == null) return;
            foreach (var m in es.GetComponents<BaseInputModule>())
            {
                if (!on && m == es.currentInputModule) m.DeactivateModule();     // exits whatever the real mouse was on
                m.enabled = on;
            }
            if (!on) currentModule.SetValue(es, null);
        }

        /// <summary>The recorders' input before Step 4.8, to show what it did: the module is off, but still in use.</summary>
        public static void InputLeaking()
        {
            InputOn(false);
            var es = EventSystem.current;
            if (es != null) currentModule.SetValue(es, es.GetComponents<BaseInputModule>().FirstOrDefault());
        }

        /// <summary>Whether Unity's own input module runs now, and if so whether it is meant to.</summary>
        public static string InputState()
        {
            var es = EventSystem.current;
            var m = es != null ? es.currentInputModule : null;
            return m == null ? "shut out" : m.enabled ? "on" : "leaking";
        }

        /// <summary>Moves the drawn pointer onto a control over a time, then sends enter and exit as Unity would
        /// (to the control and its parents).</summary>
        public static IEnumerator MoveTo(Component target, float seconds, Vector2 nudge = default(Vector2))
        {
            return MoveTo(() => target, seconds, nudge);
        }

        /// <summary>The same, finding the control again each frame (the editor rebuilds its panel on every answer).</summary>
        public static IEnumerator MoveTo(Func<Component> find, float seconds, Vector2 nudge = default(Vector2))
        {
            Vector2 from = Pointer.Position;
            float t0 = Time.unscaledTime;
            while (true)
            {
                var target = find();
                if (target == null) { Debug.LogWarning("Step38: nothing to move to"); yield break; }
                var rt = target.transform as RectTransform;
                Vector2 to = RectTransformUtility.WorldToScreenPoint(null, rt.TransformPoint(rt.rect.center)) + nudge;
                float k = seconds <= 0 ? 1f : Mathf.Clamp01((Time.unscaledTime - t0) / seconds);
                float e = k * k * (3f - 2f * k);
                Pointer.Position = Vector2.Lerp(from, to, Settings.ReducedMotion ? (k >= 1f ? 1f : 0f) : e);
                if (k >= 1f) { Hover(target.gameObject); yield break; }
                yield return null;
            }
        }

        public static IEnumerator Click(Func<Component> find, PointerEventData.InputButton button = PointerEventData.InputButton.Left, float hold = 0.08f)
        {
            var target = find();
            if (target == null) { Debug.LogWarning("Step38: nothing to click"); yield break; }
            yield return Click(target, button, hold);
        }

        /// <summary>The scripted pointer comes onto something. <paramref name="moving"/>: it was moved there, as a person's is
        /// (false: it lay still and the thing came to it, which opens no card preview, 9.12).</summary>
        public static void Hover(GameObject go, bool moving = true)
        {
            var chain = new List<GameObject>();
            for (var t = go != null ? go.transform : null; t != null; t = t.parent) chain.Add(t.gameObject);
            var ped = Ped();
            if (moving) ped.delta = new Vector2(3f, 0f);
            foreach (var old in hovered.ToList())
                if (old == null || !chain.Contains(old)) { if (old != null) ExecuteEvents.Execute(old, ped, ExecuteEvents.pointerExitHandler); hovered.Remove(old); }
            for (int i = chain.Count - 1; i >= 0; i--)
                if (!hovered.Contains(chain[i])) { ExecuteEvents.Execute(chain[i], ped, ExecuteEvents.pointerEnterHandler); hovered.Add(chain[i]); }
        }

        public static void Unhover() { Hover(null); }

        /// <summary>A press and release on a control (down, a short hold, up, click), as a person's click.</summary>
        public static IEnumerator Click(Component target, PointerEventData.InputButton button = PointerEventData.InputButton.Left, float hold = 0.08f)
        {
            if (target == null) yield break;
            var go = target.gameObject;
            var ped = Ped(button);
            ped.pointerPressRaycast = new RaycastResult { gameObject = go };
            var down = ExecuteEvents.ExecuteHierarchy(go, ped, ExecuteEvents.pointerDownHandler);
            var click = ExecuteEvents.GetEventHandler<IPointerClickHandler>(go);
            if (down == null) down = click;
            ped.pointerPress = down;
            ped.rawPointerPress = go;
            yield return Wait(hold);
            if (down != null) ExecuteEvents.Execute(down, ped, ExecuteEvents.pointerUpHandler);
            if (click != null && (down == click || down == null)) ExecuteEvents.Execute(click, ped, ExecuteEvents.pointerClickHandler);
            else if (click == null && go != null) Debug.LogWarning("Step38: " + go.name + " takes no click");
        }

        /// <summary>Types into a text box one letter at a time (each letter is a change the box reports).</summary>
        public static IEnumerator Type(InputField box, string text, float gap)
        {
            EventSystem.current.SetSelectedGameObject(box.gameObject, Ped());
            foreach (char c in text)
            {
                box.text += c;
                yield return Wait(gap);
            }
        }
    }

    // ====================================================================== the drawn pointer

    public static class Pointer
    {
        static Canvas canvas;
        static RectTransform arrow;
        static Vector2 position = new Vector2(980, 560);

        public static Vector2 Position
        {
            get { return position; }
            set
            {
                position = value;
                if (arrow != null) arrow.position = new Vector3(value.x, value.y, 0);
            }
        }

        public static void Show()
        {
            if (canvas == null)
            {
                var go = new GameObject("Step38 pointer");
                canvas = go.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 32760;
                var img = new GameObject("Arrow").AddComponent<RawImage>();
                img.texture = ArrowTexture();
                img.raycastTarget = false;
                arrow = img.rectTransform;
                arrow.SetParent(canvas.transform, false);
                arrow.pivot = new Vector2(0.06f, 0.94f);
                arrow.sizeDelta = new Vector2(30, 40) * (Screen.height / 1080f);
            }
            canvas.gameObject.SetActive(true);
            Position = position;
            DeckBuilder.PointerPosition = () => position;
            Board.PointerPosition = () => position;
        }

        public static void Hide()
        {
            if (canvas != null) UnityEngine.Object.Destroy(canvas.gameObject);
            canvas = null;
            arrow = null;
            Board.PointerPosition = () => Input.mousePosition;
        }

        /// <summary>A plain white arrow with a dark edge (drawn here: the project has no cursor art).</summary>
        static Texture2D ArrowTexture()
        {
            const int w = 48, h = 64;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color32[w * h];
            Vector2 a = new Vector2(2, h - 2), b = new Vector2(2, h - 54), c = new Vector2(38, h - 40);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    float d = Inside(p, a, b, c);
                    px[y * w + x] = d > 2.2f ? new Color32(255, 255, 255, 255) : d > 0f ? new Color32(10, 12, 20, 255) : new Color32(0, 0, 0, 0);
                }
            t.SetPixels32(px);
            t.Apply();
            return t;
        }

        /// <summary>Distance inside a triangle (negative outside).</summary>
        static float Inside(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float Edge(Vector2 u, Vector2 v, Vector2 inner)
            {
                var n = new Vector2(v.y - u.y, u.x - v.x).normalized;
                if (Vector2.Dot(inner - u, n) < 0) n = -n;
                return Vector2.Dot(p - u, n);
            }
            return Mathf.Min(Edge(a, b, c), Mathf.Min(Edge(b, c, a), Edge(c, a, b)));
        }
    }
}
