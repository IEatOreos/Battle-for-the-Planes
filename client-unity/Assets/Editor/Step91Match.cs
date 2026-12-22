// Battle for the Planes - the Step 9.1 Full Match capture (handoff to-claude/2026-12-21-step-9-1-full-match-review.md), on
// the disposable review sandbox only (ReviewSandbox.cs). It changes nothing in the game: it makes review decks in the
// sandbox's own engine folder, gives the sandbox player those cards and one ranked standing (labelled FIXTURE), and then
// plays three real games against the Forge AI through the game's own controls, recording short clips of the moments the
// brief asks for at native 1920 x 1080, 60 fps, with the game's own sound taken from the AudioListener (Recorder41).
//
//   Game 1  Bot Match, our red deck against a blue AI deck (Easy): setup into the opening hand, the first land, the
//           first time an opposing spell waits while we hold priority (the action button), a target choice, our first
//           attack, our first block, and the winning turn through the result screen and Back to menu.
//   Game 2  Constructed Ranked, a deck of lands against a ranked bot: one mulligan, then the AI's final hit, the defeat
//           screen with the BP change and Back to menu.
//   Game 3  Four-player Commander: the names and seats, our priority on another seat's turn, and an attack split between
//           two defenders (the defender switched by clicking a portrait), then a concession.
//
// Tools > Battle for the Planes > Review sandbox > Step 9.1 - Play and record full matches
// Command line: Unity.exe -projectPath ... -executeMethod Planes.EditorTools.Step91Match.Launch [-step91only duel|loss|four]
// Output: %TEMP%/PlanesReviewSandbox/Step91 (outside the project: Unity empties its Temp folder).
//
// Input is SCRIPTED: the drawn pointer moves to each control and the tool sends it the pointer events Unity would (enter,
// down, up, click, begin drag, drag, end drag), as Steps 3.8, 4.1 and 4.6 did. The engine's own questions that have a
// window (Decisions.cs) are answered with the game's "let the game decide" answer. Every action is logged with its time.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace Planes.EditorTools
{
    public static class Step91Match
    {
        public static string Only
        {
            get
            {
                var a = Environment.GetCommandLineArgs();
                int i = Array.IndexOf(a, "-step91only");
                return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
            }
        }

        public static string OutDir => Path.Combine(Path.GetTempPath(), "PlanesReviewSandbox", "Step91" + (Only != null ? "-" + Only : ""));
        const string KeyAuto = "planes.step91.auto", KeyQuit = "planes.step91.quit";

        [MenuItem("Tools/Battle for the Planes/Review sandbox/Step 9.1 - Play and record full matches")]
        public static void AutoAll()
        {
            SessionState.SetString(KeyAuto, "all");
            ReviewSandbox.PlayInSandbox();
        }

        public static void Launch()
        {
            SessionState.SetString(KeyQuit, "1");
            SessionState.SetFloat("planes.step91.launched", (float)EditorApplication.timeSinceStartup);
            double at = EditorApplication.timeSinceStartup + 12.0;
            EditorApplication.CallbackFunction wait = null;
            wait = () =>
            {
                if (EditorApplication.timeSinceStartup < at || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
                EditorApplication.update -= wait;
                AutoAll();
            };
            EditorApplication.update += wait;
        }

        static bool InSandbox()
        {
            var file = typeof(Profile).GetProperty("FilePath", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null) as string;
            return EditorApplication.isPlaying && ReviewSandbox.Active && file != null && file.Contains("PlanesReviewSandbox");
        }

        [InitializeOnLoadMethod]
        static void Watch()
        {
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        static float readySince = -1f;

        static void Tick()
        {
            if (SessionState.GetString(KeyQuit, "") == "done" && !EditorApplication.isPlayingOrWillChangePlaymode && !ReviewSandbox.Active
                && !EditorApplication.isCompiling)
            {
                SessionState.EraseString(KeyQuit);
                Debug.Log("Step91: done, product name \"" + PlayerSettings.productName + "\"; quitting.");
                AssetDatabase.SaveAssets();
                EditorApplication.Exit(0);
                return;
            }
            // a command-line run never hangs: after 140 minutes everything is put back and the editor quits
            if (SessionState.GetString(KeyQuit, "") == "1" && EditorApplication.timeSinceStartup - SessionState.GetFloat("planes.step91.launched", 0f) > 8400.0)
            {
                Debug.LogError("Step91: still running after 140 minutes: putting everything back and quitting.");
                try { File.AppendAllText(Path.Combine(OutDir, "progress.txt"), "WATCHDOG: stopped after 140 minutes\n"); } catch (Exception) { }
                SessionState.SetString(KeyQuit, "done");
                if (ReviewSandbox.Active) ReviewSandbox.PutBack();
                return;
            }
            if (SessionState.GetString(KeyAuto, "") == "" || !EditorApplication.isPlaying || Runner.Busy) { if (!EditorApplication.isPlaying) readySince = -1f; return; }
            var menu = Drive.Menu;
            bool ready = menu != null && Drive.Get(menu, "decks") != null;
            if (!ready) { readySince = -1f; return; }
            if (readySince < 0) { readySince = Time.realtimeSinceStartup; return; }
            if (Time.realtimeSinceStartup - readySince < 3f) return;
            SessionState.EraseString(KeyAuto);
            if (!InSandbox()) { Debug.LogError("Step91: not in the sandbox (" + ReviewSandbox.Describe() + "): nothing run."); return; }
            Directory.CreateDirectory(OutDir);
            Runner.Go("step91 auto", Everything());
        }

        static IEnumerator Everything()
        {
            foreach (var f in Directory.GetFiles(OutDir, "*", SearchOption.AllDirectories)) try { File.Delete(f); } catch (Exception) { }
            Directory.CreateDirectory(Path.Combine(OutDir, "stills"));
            File.WriteAllText(Path.Combine(OutDir, "sandbox.txt"), ReviewSandbox.Describe() + "\ncommit: " + Commit() + "\nengine jar: " +
                (File.Exists(Path.Combine(ReviewSandbox.Root, "planes-server.jar")) ? "the sandbox's copy of " + ReviewSandbox.JarDrop : "server/target") +
                "\nstarted " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            Profile.Data.StarterDeck = "review sandbox";
            Settings.ReducedMotion = false;
            Settings.SoundVolume = Settings.SoundNames.Length - 1;
            yield return M.Safe("seed", M.Seed());
            string only = Only;
            if (only == null || only == "duel") yield return M.Safe("duel", M.Duel());
            if (only == null || only == "block") yield return M.Safe("block", M.BlockGame());
            if (only == null || only == "loss") yield return M.Safe("loss", M.Loss());
            if (only == null || only == "four") yield return M.Safe("four", M.Four());
            File.WriteAllLines(Path.Combine(OutDir, "results.txt"), M.Results);
            File.WriteAllText(Path.Combine(OutDir, "auto-done.txt"), "all " + DateTime.Now.ToString("HH:mm:ss"));
            if (SessionState.GetString(KeyQuit, "") == "1")
            {
                SessionState.SetString(KeyQuit, "done");
                EditorApplication.delayCall += ReviewSandbox.PutBack;
            }
        }

        public static string Commit()
        {
            try
            {
                string head = File.ReadAllText(Path.Combine(Application.dataPath, "..", "..", ".git", "HEAD")).Trim();
                if (!head.StartsWith("ref: ")) return head;
                string rf = head.Substring(5);
                string loose = Path.Combine(Application.dataPath, "..", "..", ".git", rf);
                return rf + " " + (File.Exists(loose) ? File.ReadAllText(loose).Trim() : "(packed)");
            }
            catch (Exception e) { return "unknown (" + e.Message + ")"; }
        }
    }

    // ====================================================================== the games

    static class M
    {
        public static readonly List<string> Results = new List<string>();
        static float t0 = -1f, clipStart;
        static Recorder41 rec;
        static string clipName;
        static readonly List<string> clipLog = new List<string>();
        const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // the review decks (made in the sandbox engine's own folder)
        static readonly string[] Red =
        {
            "20 Mountain", "4 Raging Goblin", "4 Monastery Swiftspear", "4 Valley Dasher", "4 Goblin Piker", "4 Shock", "4 Lightning Bolt", "4 Lava Spike",
            "4 Lightning Strike", "4 Searing Spear", "4 Lava Axe",
        };
        static readonly string[] Blue =
        {
            "12 Island", "12 Forest", "4 Cloudkin Seer", "4 Elvish Visionary", "4 Man-o'-War", "4 Grizzly Bears", "4 Centaur Courser",
            "4 Coral Merfolk", "4 Opt", "4 Think Twice", "4 Llanowar Elves",
        };
        static readonly string[] Lands = { "60 Mountain" };
        static readonly string[] CommanderOnes =
        {
            "Raging Goblin", "Jackal Pup", "Monastery Swiftspear", "Goblin Piker", "Gray Ogre", "Hill Giant", "Valley Dasher", "Goblin Guide",
            "Bloodrock Cyclops", "Earth Elemental", "Fire Elemental", "Goblin Raider", "Borderland Marauder", "Furnace Whelp", "Hulking Goblin",
            "Ember Hauler", "Shivan Dragon", "Lightning Elemental", "Ash Zealot", "Torch Fiend", "Goblin Roughrider", "Bloodmark Mentor",
            "Sol Ring", "Arcane Signet",
        };
        static readonly HashSet<string> Burn = new HashSet<string> { "Shock", "Lightning Bolt", "Lava Spike", "Lightning Strike", "Searing Spear", "Lava Axe" };
        static readonly Dictionary<string, string> deckIds = new Dictionary<string, string>();

        // ---------------------------------------------------------------- logging

        static string T => (Time.realtimeSinceStartup - t0).ToString("0000.00");

        public static void Note(string what)
        {
            if (t0 < 0) t0 = Time.realtimeSinceStartup;
            string clip = rec != null ? "  [" + clipName + " " + (Time.unscaledTime - clipStart).ToString("00.00") + "]" : "";
            string line = T + clip + "  " + what;
            if (rec != null) clipLog.Add((Time.unscaledTime - clipStart).ToString("00.00") + "  " + what);
            try { File.AppendAllText(Path.Combine(Step91Match.OutDir, "progress.txt"), line + "\n"); } catch (Exception) { }
        }

        static void Check(bool ok, string what)
        {
            string line = (ok ? "PASS " : "FAIL ") + what;
            Results.Add(line);
            Note(line);
        }

        static void Missing(string what) { Results.Add("NOT CAPTURED  " + what); Note("NOT CAPTURED " + what); }

        static void Timeline(string line)
        {
            try { File.AppendAllText(Path.Combine(Step91Match.OutDir, "timeline.txt"), T + (rec != null ? "  [" + clipName + " " + (Time.unscaledTime - clipStart).ToString("00.00") + "]" : "") + "  " + line + "\n"); }
            catch (Exception) { }
        }

        static string Still(string name)
        {
            string file = Screen.height + "-" + name + ".png";
            string path = Path.Combine(Step91Match.OutDir, "stills", file);
            if (rec != null) rec.StillNext(path);
            else ScreenCapture.CaptureScreenshot(path);
            Note("still " + file);
            return file;
        }

        static IEnumerator StillWritten()
        {
            yield return null;
            if (rec != null) yield return Drive.Until(() => rec.PendingStills == 0, 3f, "the still on disk");
            else yield return Drive.Wait(0.4f);
        }

        // ---------------------------------------------------------------- clips

        static IEnumerator Size(int w, int h)
        {
            if (Screen.width == w && Screen.height == h) yield break;
            Step38Route.GameView(w, h);
            yield return Drive.Wait(1.5f);
            Note("Game view " + Screen.width + "x" + Screen.height);
        }

        static IEnumerator Begin(string name)
        {
            if (rec != null) yield break;
            yield return Size(1920, 1080);
            clipLog.Clear();
            clipName = name;
            rec = new GameObject("Step91 recorder").AddComponent<Recorder41>();
            rec.Begin(Path.Combine(Step91Match.OutDir, name + ".mp4"));
            clipStart = Time.unscaledTime;
            Note("recording " + name + ".mp4 at " + Screen.width + "x" + Screen.height + ", sound " + Settings.SoundNames[Settings.SoundVolume] +
                 ", reduced motion " + (Settings.ReducedMotion ? "on" : "off"));
        }

        static IEnumerator End(bool keep = true)
        {
            if (rec == null) yield break;
            yield return StillWritten();
            rec.End();
            string name = clipName;
            var lines = new List<string>(clipLog);
            lines.Add("");
            lines.Add("stopped: " + rec.Frames + " frames at 60 fps (" + rec.Unique + " rendered), track " + rec.Summary);
            lines.Add("");
            lines.Add("sound onsets in the recorded track (seconds, peak dBFS):");
            lines.AddRange(rec.Onsets());
            Note("stopped " + name + ": " + rec.Frames + " frames (" + (rec.Frames / 60f).ToString("0.0") + " s)" + (keep ? "" : ", discarded"));
            rec = null;
            string mp4 = Path.Combine(Step91Match.OutDir, name + ".mp4");
            if (keep) File.WriteAllLines(Path.Combine(Step91Match.OutDir, name + ".txt"), lines);
            else try { File.Delete(mp4); } catch (Exception) { }
            yield return Drive.Wait(0.3f);
        }

        /// <summary>Runs one game; an exception ends that game only (logged), leaves the game and the next one runs.</summary>
        public static IEnumerator Safe(string name, IEnumerator job)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(job);
            while (stack.Count > 0)
            {
                object cur;
                try
                {
                    if (!stack.Peek().MoveNext()) { stack.Pop(); continue; }
                    cur = stack.Peek().Current;
                }
                catch (Exception e)
                {
                    Results.Add("FAIL " + name + "  stopped: " + e.GetType().Name + ": " + e.Message);
                    Debug.LogError("Step91: " + name + " stopped: " + e);
                    Note("STOPPED: " + e);
                    break;
                }
                if (cur is IEnumerator nested) stack.Push(nested);
                else yield return cur;
            }
            if (rec != null) { try { rec.End(); } catch (Exception) { } rec = null; }
            yield return Tidy(name);
        }

        /// <summary>Back to the menu from wherever a game was left: concede a game still going, leave the result screen.</summary>
        static IEnumerator Tidy(string name)
        {
            float until = Time.realtimeSinceStartup + 60f;
            while (Time.realtimeSinceStartup < until)
            {
                if (ResultScreen() != null)
                {
                    var back = Find<Button>(ResultScreen(), "Back");
                    if (back != null) back.onClick.Invoke();
                    yield return Drive.Wait(3f);
                    continue;
                }
                var b = B;
                if (b != null)
                {
                    Note("tidy " + name + ": conceding the game left open");
                    Drive.Call(b, "Concede");
                    yield return Drive.Wait(4f);
                    continue;
                }
                break;
            }
            if (Drive.Menu != null) try { Drive.Call(Drive.Menu, "CloseOverlay"); } catch (Exception) { }
            yield return Drive.Wait(1.5f);
        }

        // ---------------------------------------------------------------- the game's parts

        static PlanesApp App => Object.FindAnyObjectByType<PlanesApp>();
        static Board B { get { var a = App; return a != null ? Drive.Get(a, "board") as Board : null; } }
        static JObject St { get { var b = B; return b != null ? Drive.Get(b, "state") as JObject : null; } }
        static string ModeNow { get { var b = B; return b != null ? Drive.Get(b, "mode").ToString() : "None"; } }
        static int You { get { var b = B; return b != null ? (int)Drive.Get(b, "youId") : -1; } }
        static Dictionary<int, CardWidget> Widgets => (Dictionary<int, CardWidget>)Drive.Get(B, "widgets");
        static Dictionary<int, PlayerAvatar> Avatars => (Dictionary<int, PlayerAvatar>)Drive.Get(B, "avatars");
        static Button Btn(string field) { var b = B; return b != null ? Drive.Get(b, field) as Button : null; }
        static object Decisions => Drive.Get(B, "decisions");
        static bool DecisionOpen { get { var b = B; return b != null && (bool)Decisions.GetType().GetProperty("IsOpen").GetValue(Decisions); } }

        static RectTransform ResultScreen()
        {
            var go = GameObject.Find("GameOver");
            return go != null ? go.transform as RectTransform : null;
        }

        static T Find<T>(Transform under, string name) where T : Component
        {
            if (under == null) return null;
            T found = null;
            foreach (var t in under.GetComponentsInChildren<T>(true)) if (t.gameObject.name == name && t.gameObject.activeInHierarchy) found = t;
            return found;
        }

        static JObject Game(JObject st) => st["game"] as JObject;
        static JArray Players(JObject st) => Game(st)["players"] as JArray;
        static JObject Me(JObject st) => Players(st).OfType<JObject>().FirstOrDefault(p => p.Value<bool>("isYou"));
        static List<JObject> Opps(JObject st) => Players(st).OfType<JObject>().Where(p => !p.Value<bool>("isYou")).ToList();
        static JObject PlayerById(JObject st, int? id) => Players(st).OfType<JObject>().FirstOrDefault(p => p.Value<int>("id") == id);
        static List<JObject> Zone(JObject p, string z) => p == null ? new List<JObject>() : ((p["zones"] as JObject)?[z] as JArray ?? new JArray()).OfType<JObject>().ToList();
        static JArray Stack(JObject st) => Game(st)["stack"] as JArray ?? new JArray();
        static bool OurTurn(JObject st) => Game(st).Value<int?>("activePlayerId") == You;
        static string Phase(JObject st) => Game(st).Value<string>("phase") ?? "";
        static int Turn(JObject st) => Game(st).Value<int?>("turn") ?? 0;
        static JObject Prompt(JObject st) => st["prompt"] as JObject;
        static bool OkOn(JObject st) => Prompt(st)?["ok"]?.Value<bool>("enabled") == true;
        static bool CancelOn(JObject st) => Prompt(st)?["cancel"]?.Value<bool>("enabled") == true;
        static string OkLabel(JObject st) => Prompt(st)?["ok"]?.Value<string>("label") ?? "";
        static string Message(JObject st) => Prompt(st)?.Value<string>("message") ?? "";
        static bool Priority(JObject st) => Message(st).StartsWith("Priority:");
        static bool Living(JObject p) => p.Value<bool?>("hasLost") != true;
        /// <summary>A triggered or activated ability (its card is not itself on the stack), not a spell.</summary>
        static bool IsAbility(JObject item) => (item["sourceCard"] as JObject)?.Value<string>("zone") != "Stack";
        static bool OppAbilityWaiting(JObject st) => Stack(st).OfType<JObject>().Any(i => i.Value<int?>("controllerId") != You && IsAbility(i));
        static bool triggerSeen;

        static string ButtonText(Button b)
        {
            if (b == null || !b.gameObject.activeInHierarchy) return "-";
            var t = b.GetComponentsInChildren<Text>().Where(x => x.enabled && !string.IsNullOrEmpty(x.text)).Select(x => x.text).ToList();
            return t.Count == 0 ? "?" : string.Join("|", t);
        }

        /// <summary>What the turn buttons show now (the label the player reads, and the line under it).</summary>
        static string Buttons()
        {
            var b = B;
            if (b == null) return "";
            var sub = Drive.Get(b, "okSubtitle") as Text;
            var modeSub = Drive.Get(b, "modeSubtitle") as Text;
            string s = "button \"" + ButtonText(Btn("okButton")) + "\"";
            if (sub != null && sub.gameObject.activeInHierarchy && sub.text.Length > 0) s += " sub \"" + sub.text + "\"";
            if (Btn("passButton") != null && Btn("passButton").gameObject.activeInHierarchy) s += " +pass-until-turn";
            if (Btn("cancelButton") != null && Btn("cancelButton").gameObject.activeInHierarchy) s += " second \"" + ButtonText(Btn("cancelButton")) + "\"";
            if (Btn("topPill") != null && Btn("topPill").gameObject.activeInHierarchy) s += " top \"" + ButtonText(Btn("topPill")) + "\"";
            if (Btn("bottomPill") != null && Btn("bottomPill").gameObject.activeInHierarchy) s += " bottom \"" + ButtonText(Btn("bottomPill")) + "\"";
            if (modeSub != null && modeSub.gameObject.activeInHierarchy && modeSub.text.Length > 0) s += " modesub \"" + modeSub.text + "\"";
            var wait = Drive.Get(b, "waitText") as Text;
            if (wait != null && wait.gameObject.activeInHierarchy) s += " wait \"" + wait.text + "\"";
            var stackText = Drive.Get(b, "stackText") as Text;
            var sign = Drive.Get(b, "stackSign") as RectTransform;
            if (sign != null && sign.gameObject.activeInHierarchy && stackText != null) s += " stacksign \"" + stackText.text.Replace("\n", " / ") + "\"";
            return s;
        }

        static string Describe(JObject st)
        {
            var g = Game(st);
            var active = PlayerById(st, g.Value<int?>("activePlayerId"));
            var pri = Players(st).OfType<JObject>().Where(p => p.Value<bool?>("hasPriority") == true).Select(p => p.Value<string>("name")).ToList();
            var stack = Stack(st);
            string top = stack.Count == 0 ? "empty" : stack.Count + " (" + string.Join("; ", stack.OfType<JObject>().Select(i =>
                (i.Value<string>("text") ?? "?").Split('\n')[0] + " by " + (PlayerById(st, i.Value<int?>("controllerId"))?.Value<string>("name") ?? "?"))) + ")";
            string lifes = string.Join(", ", Players(st).OfType<JObject>().Select(p => p.Value<string>("name") + " " + p.Value<int?>("life")));
            return "turn " + Turn(st) + " " + Phase(st) + ", active " + (active?.Value<string>("name") ?? "?") + ", priority " + (pri.Count == 0 ? "-" : string.Join("+", pri)) +
                   ", stack " + top + ", mode " + ModeNow + ", prompt \"" + Message(st).Split('\n')[0] + "\" ok " + (OkOn(st) ? "\"" + OkLabel(st) + "\"" : "off") +
                   (CancelOn(st) ? " cancel \"" + Prompt(st)["cancel"].Value<string>("label") + "\"" : "") + ", life " + lifes;
        }

        static JObject lastLogged;
        static string lastShown = "";

        static void LogState()
        {
            var st = St;
            if (st == null || st == lastLogged) return;
            lastLogged = st;
            string shown = Describe(st) + "  ||  " + Buttons();
            if (shown == lastShown) return;
            lastShown = shown;
            Timeline(shown);
        }

        // ---------------------------------------------------------------- pointer

        static Vector2 CardScreen(CardWidget w)
        {
            var cam = TableView.CardCamera;
            return cam != null && w != null ? (Vector2)cam.WorldToScreenPoint(w.transform.position) : Pointer.Position;
        }

        static Vector2 UiScreen(Component c)
        {
            var rt = c.transform as RectTransform;
            return RectTransformUtility.WorldToScreenPoint(null, rt.TransformPoint(rt.rect.center));
        }

        static IEnumerator MoveTo(Func<Vector2> to, float seconds)
        {
            Vector2 from = Pointer.Position;
            float s0 = Time.unscaledTime;
            while (true)
            {
                float k = seconds <= 0 ? 1f : Mathf.Clamp01((Time.unscaledTime - s0) / seconds);
                float e = k * k * (3f - 2f * k);
                Pointer.Position = Vector2.Lerp(from, to(), e);
                if (k >= 1f) yield break;
                yield return null;
            }
        }

        static IEnumerator ClickCard(CardWidget w, float move = 0.45f, float dwell = 0.15f)
        {
            if (w == null) yield break;
            int id = w.Id;
            yield return MoveTo(() => CardScreen(Live(id) ?? w), move);
            w = Live(id) ?? w;
            Drive.Hover(w.gameObject);
            yield return Drive.Wait(dwell);
            Note("SCRIPTED click card " + Name(w));
            yield return Drive.Click(w);
        }

        static IEnumerator ClickUi(Button b, string what, float move = 0.4f, float dwell = 0.12f, JObject expect = null)
        {
            if (b == null || !b.gameObject.activeInHierarchy) { Note("no control for " + what); yield break; }
            yield return MoveTo(() => UiScreen(b), move);
            Drive.Hover(b.gameObject);
            yield return Drive.Wait(dwell);
            // the game moved on while the pointer travelled: the click would answer a question nobody asked yet
            if (expect != null && St != expect) { Note("not clicked: " + what + " (the game moved on before the click)"); yield break; }
            if (!b.gameObject.activeInHierarchy || !b.interactable) { Note("not clicked: " + what + " (the control went away)"); yield break; }
            Note("SCRIPTED click " + what + " (\"" + ButtonText(b) + "\")");
            yield return Drive.Click(b);
        }

        static IEnumerator ClickAvatar(int playerId, string what, float move = 0.45f)
        {
            PlayerAvatar av;
            if (!Avatars.TryGetValue(playerId, out av)) { Note("no portrait for " + what); yield break; }
            var btn = av.Root.GetComponentsInChildren<Button>(true).FirstOrDefault();
            if (btn == null) { Note("portrait without a button: " + what); yield break; }
            yield return MoveTo(() => UiScreen(btn), move);
            Drive.Hover(btn.gameObject);
            yield return Drive.Wait(0.2f);
            Note("SCRIPTED click portrait " + what);
            yield return Drive.Click(btn);
        }

        static CardWidget Live(int id) { CardWidget w; return B != null && Widgets.TryGetValue(id, out w) && w != null ? w : null; }
        static string Name(CardWidget w) => w?.Data?.Value<string>("name") ?? "?";

        /// <summary>Picks a card up and carries it: down, begin drag, a drag every frame along the way, then end drag
        /// over <paramref name="dropOn"/> (null: over nothing) and up, as Unity's input module sends them.</summary>
        static IEnumerator Drag(CardWidget w, Func<Vector2> to, float seconds, GameObject dropOn = null, float hoverFirst = 0f,
                                Func<Vector2> back = null, float hold = 0f)
        {
            if (w == null) yield break;
            int id = w.Id;
            yield return MoveTo(() => CardScreen(Live(id) ?? w), 0.45f);
            w = Live(id) ?? w;
            Drive.Hover(w.gameObject);
            if (hoverFirst > 0) { Note("SCRIPTED hover " + Name(w)); yield return Drive.Wait(hoverFirst); }
            Vector2 from = Pointer.Position;
            var ped = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left, position = from, pressPosition = from, clickCount = 1 };
            ExecuteEvents.Execute(w.gameObject, ped, ExecuteEvents.pointerDownHandler);
            yield return Drive.Wait(0.06f);
            ExecuteEvents.Execute(w.gameObject, ped, ExecuteEvents.beginDragHandler);
            Note("SCRIPTED pick up " + Name(w));
            yield return Carry(w, ped, from, to, seconds);
            if (hold > 0) yield return Drive.Wait(hold);
            if (back != null)
            {
                Note("SCRIPTED carry " + Name(w) + " back");
                yield return Carry(w, ped, Pointer.Position, back, seconds);
            }
            ped.pointerCurrentRaycast = new RaycastResult { gameObject = dropOn };
            ExecuteEvents.Execute(w.gameObject, ped, ExecuteEvents.endDragHandler);
            ExecuteEvents.Execute(w.gameObject, ped, ExecuteEvents.pointerUpHandler);
            Note("SCRIPTED release " + Name(w) + (dropOn != null ? " on " + dropOn.name : ""));
            Drive.Unhover();
        }

        static IEnumerator Carry(CardWidget w, PointerEventData ped, Vector2 from, Func<Vector2> to, float seconds)
        {
            float s0 = Time.unscaledTime;
            Vector2 last = from;
            while (true)
            {
                float k = Mathf.Clamp01((Time.unscaledTime - s0) / Mathf.Max(0.01f, seconds));
                float e = k * k * (3f - 2f * k);
                var p = Vector2.Lerp(from, to(), e);
                ped.delta = p - last;
                ped.position = p;
                last = p;
                Pointer.Position = p;
                if (w != null) ExecuteEvents.Execute(w.gameObject, ped, ExecuteEvents.dragHandler);
                if (k >= 1f) yield break;
                yield return null;
            }
        }

        static Vector2 TableMiddle() => new Vector2(Screen.width * 0.47f, Screen.height * 0.50f);

        /// <summary>The pointer leaves the cards (no preview over the table) for a still.</summary>
        static IEnumerator Park()
        {
            Drive.Unhover();
            yield return MoveTo(() => new Vector2(Screen.width * 0.80f, Screen.height * 0.60f), 0.4f);
            yield return Drive.Wait(0.5f);
        }

        // ---------------------------------------------------------------- seeding

        public static IEnumerator Seed()
        {
            yield return Size(1920, 1080);
            Note("sandbox: " + ReviewSandbox.Describe());
            var own = new Dictionary<string, int>();
            foreach (var line in Red.Concat(Blue))
            {
                int sp = line.IndexOf(' ');
                string n = line.Substring(sp + 1);
                if (n == "Mountain" || n == "Island" || n == "Forest") continue;
                own[n] = 4;
            }
            foreach (var n in CommanderOnes) own[n] = Math.Max(1, own.TryGetValue(n, out var had) ? had : 0);
            own["Neheb, the Worthy"] = 1;
            Step38Review.SetCollection(own);
            Note("FIXTURE collection: the sandbox player owns the review decks' cards (" + own.Count + " names)");
            // one ranked standing, so a loss can take BP away (Bronze; a new ladder starts at 0 and a loss can't go lower)
            var rs = Ranked.State(Ranked.Constructed);
            rs.Placed = true;
            rs.Bp = 4 * Ranked.BpPerTier + 30;      // Silver Tier 4 and 30 BP into it: a Bronze loss costs nothing
            Profile.Save();
            Note("FIXTURE ranked: Constructed placed with " + rs.Bp + " BP (step " + Ranked.StepOf(rs.Bp) + ")");
            yield return Drive.Wait(1f);
            var cmd = new List<string> { "Commander", "1 Neheb, the Worthy", "", "Deck" };
            cmd.AddRange(CommanderOnes.Select(n => "1 " + n));
            cmd.Add((99 - CommanderOnes.Length) + " Mountain");
            foreach (var d in new[]
            {
                new { Name = "Review Red", Kind = "constructed", Format = "Freeform", Lines = Red },
                new { Name = "Review Blue", Kind = "constructed", Format = "Freeform", Lines = Blue },
                new { Name = "Review Lands", Kind = "constructed", Format = "Standard", Lines = Lands },
                new { Name = "Review Neheb", Kind = "commander", Format = (string)null, Lines = cmd.ToArray() },
            })
            {
                string id = null;
                yield return Drive.NewDeckSaved(d.Name, d.Kind, d.Format, string.Join("\n", d.Lines), x => id = x);
                deckIds[d.Name] = id;
                Note("FIXTURE deck " + d.Name + " -> " + (id ?? "NOT SAVED"));
            }
            yield return Drive.Wait(2f);
            var decks = Drive.Get(Drive.Menu, "decks") as JArray;
            foreach (var n in deckIds.Keys.ToList())
            {
                var d = decks?.OfType<JObject>().FirstOrDefault(x => x.Value<string>("id") == deckIds[n]);
                Note("deck " + n + ": " + (d == null ? "not in the menu's list" : "cards " + d.Value<int?>("count") + ", problem \"" + d.Value<string>("problem") + "\", kind " + d.Value<string>("kind")));
            }
            Drive.InputOn(false);
            Pointer.Show();
            Pointer.Position = new Vector2(Screen.width * 0.6f, Screen.height * 0.4f);
        }

        // ---------------------------------------------------------------- starting a game

        static IEnumerator StartFromSetup(string deck, string ladder, bool four, int oppMode, string oppDeck, string aiSkill, string clip)
        {
            var menu = Drive.Menu;
            try { Drive.Call(menu, "CloseOverlay"); } catch (Exception) { }
            yield return Drive.Wait(1f);
            PlayerPrefs.SetString("planes.playDeck", deckIds.TryGetValue(deck, out var id) ? id : "");
            PlayerPrefs.SetInt("planes.oppMode", oppMode);
            if (oppDeck != null) PlayerPrefs.SetString("planes.oppDeck", deckIds[oppDeck]);
            if (aiSkill != null) PlayerPrefs.SetString("planes.ai.profile", aiSkill);
            PlayerPrefs.Save();
            Ranked.Pending = ladder;
            Drive.Set(menu, "fourPlayer", four);
            Drive.Set(menu, "playFormat", null);
            Drive.Set(menu, "playFormatQueue", null);
            Note("FIXTURE setup: deck " + deck + ", ladder " + (ladder ?? "none") + ", four-player " + four + ", AI deck " + (oppDeck ?? "the engine's choice") +
                 ", AI skill " + (aiSkill ?? "unchanged") + " (set as the Play menu would)");
            Drive.Call(menu, "OpenBattleSetup");
            yield return Drive.Wait(2.5f);
            if (clip != null) yield return Begin(clip);
            Still(clip != null ? clip + "-setup" : "setup-" + deck.Replace(' ', '-'));
            Button start = null;
            foreach (var b in Object.FindObjectsByType<Button>(FindObjectsInactive.Exclude)) if (b.name == "Start") start = b;
            Check(start != null && start.interactable, "battle setup offers Start for " + deck);
            var status = Object.FindObjectsByType<Text>(FindObjectsInactive.Exclude).Where(t => t.name.Contains("Status")).Select(t => t.text).Where(s => s.Length > 0);
            Note("setup status lines: " + string.Join(" / ", status));
            yield return Drive.Wait(1.2f);
            yield return ClickUi(start, "Start", 0.7f, 0.4f);
            float until = Time.realtimeSinceStartup + 150f;
            while (B == null && Time.realtimeSinceStartup < until) yield return null;
            Check(B != null, "the game began after Start (" + (Time.realtimeSinceStartup - (until - 150f)).ToString("0.0") + " s)");
            Note("game_started");
        }

        // ---------------------------------------------------------------- the player's side, played automatically

        sealed class Plan
        {
            public string Label;
            public bool Cast = true, Attack = true, Mulligan;
            public bool BurnFace = true, KeepOneBack, Blocks;
            public Func<bool> HoldBurn;
            public Func<JObject, IEnumerator> Hook;
            public Func<bool> Finished;
            public int GiveUpTurn = 60;
        }

        static JObject acted;
        static readonly Dictionary<int, int> noAttackTries = new Dictionary<int, int>();
        static float actedAt;
        static readonly HashSet<string> tried = new HashSet<string>();
        static bool mulliganed;

        static bool WhoStarts(JObject st) => Message(st).IndexOf("Who would you like to start", StringComparison.OrdinalIgnoreCase) >= 0
                                             || Message(st).IndexOf("won the coin toss", StringComparison.OrdinalIgnoreCase) >= 0;
        static bool Pending(JObject st) => DecisionOpen || ModeNow != "None" || OkOn(st) || CancelOn(st) || WhoStarts(st)
                                           || Players(st).OfType<JObject>().Any(p => p.Value<bool?>("selectable") == true)
                                           || Zone(Me(st), "Hand").Any(c => c.Value<bool?>("selectable") == true) || Discarding(st);
        static bool Discarding(JObject st) => !Priority(st) && (Message(st).StartsWith("Cleanup", StringComparison.OrdinalIgnoreCase)
                                              || Message(st).IndexOf("discard", StringComparison.OrdinalIgnoreCase) >= 0) && Zone(Me(st), "Hand").Count > 0;

        /// <summary>Plays until the result screen is up (or the plan says the game has done its job).</summary>
        static IEnumerator Play(Plan plan)
        {
            acted = null;
            tried.Clear();
            noAttackTries.Clear();
            mulliganed = false;
            lastLogged = null;
            lastShown = "";
            float started = Time.realtimeSinceStartup;
            while (true)
            {
                if (ResultScreen() != null) { Note("result screen up"); yield break; }
                if (plan.Finished != null && plan.Finished()) yield break;
                if (Time.realtimeSinceStartup - started > 3000f) { Note("the game took over 50 minutes: stopping it"); yield break; }
                var b = B;
                var st = St;
                if (b == null || st == null) { yield return null; continue; }
                LogState();
                if (Turn(st) >= plan.GiveUpTurn) { Note("turn " + Turn(st) + ": giving the game up"); Drive.Call(b, "Concede"); yield return Drive.Wait(3f); continue; }
                if (plan.Hook != null)
                {
                    var h = plan.Hook(st);
                    if (h != null) { yield return h; acted = null; continue; }
                }
                if (!Pending(st)) { yield return null; continue; }
                if (st == acted && Time.realtimeSinceStartup - actedAt < 10f) { yield return null; continue; }
                acted = st;
                actedAt = Time.realtimeSinceStartup;
                yield return Act(st, plan);
                yield return null;
            }
        }

        static IEnumerator Act(JObject st, Plan plan)
        {
            if (DecisionOpen)
            {
                yield return Drive.Wait(0.8f);
                Note("engine question answered with the game's own default (\"let the game decide\")");
                Drive.Call(Decisions, "SendAuto");
                yield break;
            }
            string mode = ModeNow;
            string msg = Message(st);
            if (mode == "None" && !DecisionOpen && WhoStarts(st) || (mode == "None" && !OkOn(st) && !CancelOn(st) && Players(st).OfType<JObject>().Any(p => p.Value<bool?>("selectable") == true)))
            {
                Note("who starts: " + msg.Replace("\n", " / "));
                yield return ClickAvatar(You, "ours (we go first)");
                yield break;
            }
            // the hand is over its limit in the cleanup step (or another choice among our hand cards): one of them is clicked
            var pickable = Zone(Me(st), "Hand").Where(c => c.Value<bool?>("selectable") == true).ToList();
            if (pickable.Count == 0 && Discarding(st)) pickable = Zone(Me(st), "Hand");
            if (mode == "None" && pickable.Count > 0 && !Priority(st))
            {
                var pickCard = pickable.LastOrDefault(c => c.Value<bool?>("isLand") == true) ?? pickable.Last();
                Note("hand choice (\"" + msg.Split('\n')[0] + "\"): " + pickCard.Value<string>("name"));
                var w = Live(pickCard.Value<int>("id"));
                if (w != null) yield return ClickCard(w, 0.4f, 0.2f);
                yield return Drive.Wait(0.4f);
                var after = St;
                if (after != null && OkOn(after) && !Priority(after) && Zone(Me(after), "Hand").Any(c => c.Value<bool?>("selectable") == true))
                    yield return ClickUi(Btn("okButton"), "confirm the hand choice", 0.4f, 0.12f);
                yield break;
            }
            if (mode == "Attack")
            {
                var mine = Zone(Me(st), "Battlefield").Where(c => c.Value<bool?>("isCreature") == true && c.Value<bool?>("actionable") == true).ToList();
                // the sturdiest creature stays home to block while the AI has creatures of its own
                if (plan.KeepOneBack && mine.Count > 1 && Opps(st).SelectMany(p => Zone(p, "Battlefield")).Any(c => c.Value<bool?>("isCreature") == true))
                    mine = mine.OrderBy(c => c.Value<int?>("toughness") ?? 0).Take(mine.Count - 1).ToList();
                // a creature that must attack (Valley Dasher) turns "No Attacks" down: after two refusals everything attacks
                int refused;
                noAttackTries.TryGetValue(Turn(st), out refused);
                bool forced = !plan.Attack && refused >= 2;
                if (forced) Note("No Attacks was refused twice this turn (a creature must attack): attacking with every creature");
                if ((plan.Attack || forced) && mine.Count > 0)
                {
                    foreach (var c in mine) { var w = Live(c.Value<int>("id")); if (w != null) { yield return ClickCard(w, 0.3f, 0.1f); yield return Drive.Wait(0.25f); } }
                    yield return Drive.Wait(0.4f);
                    yield return ClickUi(Btn("bottomPill"), "confirm attackers");
                }
                else
                {
                    noAttackTries[Turn(st)] = refused + 1;
                    yield return ClickUi(Btn("topPill"), "no attacks", 0.4f, 0.12f, st);
                }
                yield break;
            }
            if (mode == "Block") { yield return BlockOrNot(st, plan); yield break; }
            if (mode == "Target") { yield return ChooseTarget(st, plan.BurnFace); yield break; }
            string ok = OkLabel(st);
            if (OkOn(st) && ok.StartsWith("Keep", StringComparison.OrdinalIgnoreCase))
            {
                if (plan.Mulligan && !mulliganed) { mulliganed = true; yield return ClickUi(Btn("cancelButton"), "mulligan", 0.4f, 0.12f, st); }
                else yield return ClickUi(Btn("okButton"), "keep", 0.4f, 0.12f, st);
                yield break;
            }
            if (OkOn(st) && ok == "Auto") { yield return ClickUi(Btn("okButton"), "pay automatically", 0.25f, 0.12f, st); yield break; }
            if (Priority(st) && OkOn(st))
            {
                if (OurTurn(st) && (Phase(st) == "MAIN1" || Phase(st) == "MAIN2") && Stack(st).Count == 0 && plan.Cast)
                {
                    bool played = false;
                    yield return TryPlay(st, plan, x => played = x);
                    if (played) yield break;
                }
                yield return ClickUi(Btn("okButton"), "the turn button", 0.3f, 0.12f, st);
                yield break;
            }
            if (OkOn(st)) { yield return ClickUi(Btn("okButton"), "OK", 0.4f, 0.12f, st); yield break; }
            if (CancelOn(st)) { yield return ClickUi(Btn("cancelButton"), "the second button", 0.4f, 0.12f, st); yield break; }
        }

        static IEnumerator TryPlay(JObject st, Plan plan, Action<bool> played)
        {
            var me = Me(st);
            bool hold = plan.HoldBurn != null && plan.HoldBurn();
            var hand = Zone(me, "Hand").Where(c => c.Value<bool?>("actionable") == true && !tried.Contains(Turn(st) + ":" + c.Value<int>("id"))
                                                   && !(hold && Burn.Contains(c.Value<string>("name")))).ToList();
            var pick = hand.FirstOrDefault(c => c.Value<bool?>("isLand") == true)
                       ?? hand.FirstOrDefault(c => c.Value<bool?>("isCreature") == true)
                       ?? hand.FirstOrDefault(c => !Burn.Contains(c.Value<string>("name")))
                       ?? hand.FirstOrDefault();
            if (pick != null)
            {
                tried.Add(Turn(st) + ":" + pick.Value<int>("id"));
                var w = Live(pick.Value<int>("id"));
                if (w != null && St == st)
                {
                    yield return Drag(w, TableMiddle, 0.5f);
                    yield return WaitChange(st, 4f);
                    played(true);
                    yield break;
                }
            }
            var cmd = Zone(me, "Command").FirstOrDefault(c => c.Value<bool?>("actionable") == true && !tried.Contains(Turn(st) + ":" + c.Value<int>("id")));
            if (cmd != null)
            {
                tried.Add(Turn(st) + ":" + cmd.Value<int>("id"));
                var w = Live(cmd.Value<int>("id"));
                if (w != null) { yield return ClickCard(w); yield return WaitChange(st, 4f); played(true); yield break; }
            }
            played(false);
        }

        /// <summary>Blocks only when the plan allows and the life is low: each attacker gets one of our free creatures.</summary>
        static IEnumerator BlockOrNot(JObject st, Plan plan)
        {
            var me = Me(st);
            if (plan.Blocks)
            {
                var attackers = Opps(st).SelectMany(p => Zone(p, "Battlefield")).Where(c => c.Value<bool?>("attacking") == true)
                                        .OrderByDescending(c => c.Value<int?>("power") ?? 0).ToList();
                var free = Zone(me, "Battlefield").Where(c => c.Value<bool?>("isCreature") == true && c.Value<bool?>("actionable") == true).ToList();
                int incoming = attackers.Sum(c => c.Value<int?>("power") ?? 0);
                bool low = me.Value<int>("life") - incoming <= 6;
                int made = 0;
                foreach (var a in attackers)
                {
                    // a block that kills the attacker or survives it, or any block when the hit would leave us low
                    var b = free.FirstOrDefault(c => (c.Value<int?>("toughness") ?? 0) > (a.Value<int?>("power") ?? 0) || (c.Value<int?>("power") ?? 0) >= (a.Value<int?>("toughness") ?? 99))
                            ?? (low ? free.FirstOrDefault() : null);
                    if (b == null) continue;
                    free.Remove(b);
                    var bw = Live(b.Value<int>("id"));
                    var aw = Live(a.Value<int>("id"));
                    if (bw == null || aw == null) continue;
                    yield return Drag(bw, () => CardScreen(aw), 0.5f, aw.gameObject);
                    yield return Drive.Wait(0.3f);
                    made++;
                }
                if (made > 0) { yield return Drive.Wait(0.4f); yield return ClickUi(Btn("bottomPill"), "confirm " + made + " block(s)"); yield break; }
            }
            yield return ClickUi(Btn("bottomPill"), "no blocks", 0.4f, 0.12f, st);
        }

        static IEnumerator WaitChange(JObject st, float seconds)
        {
            yield return Drive.Until(() => St != st || B == null, seconds);
        }

        static IEnumerator ChooseTarget(JObject st, bool face)
        {
            var opps = Opps(st).Where(p => p.Value<bool?>("selectable") == true).ToList();
            var cards = Opps(st).SelectMany(p => Zone(p, "Battlefield")).Where(c => c.Value<bool?>("selectable") == true).ToList();
            if (face && opps.Count > 0) yield return ClickAvatar(opps[0].Value<int>("id"), "target " + opps[0].Value<string>("name"));
            else if (cards.Count > 0) { var w = Live(cards[0].Value<int>("id")); if (w != null) yield return ClickCard(w); }
            else if (opps.Count > 0) yield return ClickAvatar(opps[0].Value<int>("id"), "target " + opps[0].Value<string>("name"));
            else
            {
                var any = Players(st).OfType<JObject>().SelectMany(p => Zone(p, "Battlefield")).FirstOrDefault(c => c.Value<bool?>("selectable") == true);
                if (any != null) { var w = Live(any.Value<int>("id")); if (w != null) yield return ClickCard(w); }
                else if (Me(st).Value<bool?>("selectable") == true) yield return ClickAvatar(You, "target ourselves (nothing else allowed)");
            }
            yield return Drive.Wait(0.5f);
            var submit = Btn("bottomPill");
            if (submit != null && submit.gameObject.activeInHierarchy && submit.interactable) yield return ClickUi(submit, "submit the target");
            else if (Btn("topPill") != null && Btn("topPill").gameObject.activeInHierarchy) yield return ClickUi(Btn("topPill"), "cancel the spell");
        }

        // ---------------------------------------------------------------- result screen and the way back

        static IEnumerator ResultAndBack(string label)
        {
            yield return Drive.Until(() => ResultScreen() != null, 25f, "the result screen");
            var rs = ResultScreen();
            Check(rs != null, label + ": the result screen came up");
            if (rs == null) yield break;
            yield return Drive.Wait(0.8f);
            Still(label + "-result-title");
            yield return Drive.Wait(3.2f);
            Still(label + "-result-earned");
            var texts = rs.GetComponentsInChildren<Text>().Where(t => t.enabled && t.gameObject.activeInHierarchy && t.text.Trim().Length > 0)
                          .Select(t => t.name + ": " + t.text.Replace("\n", " / ")).ToList();
            Note("result screen text: " + string.Join("  ||  ", texts));
            yield return Drive.Wait(1.2f);
            var back = Find<Button>(rs, "Back");
            Check(back != null, label + ": Back to menu is offered");
            yield return ClickUi(back, "Back to menu", 0.8f, 0.4f);
            yield return Drive.Until(() => ResultScreen() == null && B == null && Drive.Menu != null, 20f, "the menu");
            yield return Drive.Wait(2.5f);
            var menu = Drive.Menu;
            string page = menu != null ? Drive.Get(menu, "page").ToString() : "none";
            bool setup = menu != null && (bool)Drive.Get(menu, "setupOpen");
            bool blade = menu != null && (bool)Drive.Get(menu, "bladeOpen");
            Note("returned to the menu: page " + page + (setup ? ", battle setup open" : "") + (blade ? ", Play menu open" : ""));
            Results.Add("INFO " + label + ": Back to menu returned to page " + page + (setup ? " with battle setup open" : "") + (blade ? " with the Play menu open" : ""));
            Still(label + "-menu-return");
            yield return Drive.Wait(1.5f);
        }

        // ---------------------------------------------------------------- game 1: the duel

        public static IEnumerator Duel()
        {
            Note("=== game 1: Bot Match, Review Red against Review Blue (Easy)");
            triggerSeen = false;
            bool land = false, button = false, target = false, attack = false, block = false;
            bool winRec = false;
            int buttonTurn = -1;
            yield return StartFromSetup("Review Red", null, false, 2, "Review Blue", "apprentice", "Step-9.1-Duel-Setup");
            // the setup clip runs on into the opening hand
            float firstUntil = Time.realtimeSinceStartup + 120f;
            bool firstShot = false;
            while (Time.realtimeSinceStartup < firstUntil && !(St != null && OkOn(St) && OkLabel(St).StartsWith("Keep") && !DecisionOpen))
            {
                LogState();
                var s0 = St;
                if (s0 != null && DecisionOpen)
                {
                    Note("first decision: an engine question");
                    yield return Drive.Wait(1.5f);
                    if (!firstShot) { firstShot = true; Still("duel-first-decision"); yield return StillWritten(); }
                    Note("engine question answered with the game's own default");
                    Drive.Call(Decisions, "SendAuto");
                    yield return Drive.Wait(0.5f);
                    continue;
                }
                if (s0 != null && WhoStarts(s0))
                {
                    Note("first decision: who goes first");
                    yield return Drive.Wait(1.5f);
                    if (!firstShot) { firstShot = true; Still("duel-first-decision"); yield return StillWritten(); }
                    yield return ClickAvatar(You, "ours (we go first)");
                    yield return WaitChange(s0, 6f);
                    continue;
                }
                yield return null;
            }
            yield return Drive.Wait(1.2f);
            Still("duel-opening-hand");
            Note("opening hand: " + string.Join(", ", Zone(Me(St), "Hand").Select(c => c.Value<string>("name") + " {" + c.Value<string>("manaCost") + "}")));
            LogState();
            // look along the hand, one card at a time, as a player reads the costs
            foreach (var c in Zone(Me(St), "Hand").Take(7))
            {
                var w = Live(c.Value<int>("id"));
                if (w == null) continue;
                yield return MoveTo(() => CardScreen(w), 0.3f);
                Drive.Hover(w.gameObject);
                yield return Drive.Wait(0.45f);
            }
            Drive.Unhover();
            yield return Drive.Wait(0.6f);
            yield return ClickUi(Btn("okButton"), "keep", 0.5f, 0.3f);
            yield return Drive.Wait(2.5f);
            yield return End();

            var plan = new Plan { Label = "duel", BurnFace = true, KeepOneBack = true, Blocks = true };
            plan.HoldBurn = () => !target && St != null && Turn(St) < 8;
            plan.Hook = st =>
            {
                if (rec == null && !land && OurTurn(st) && Phase(st) == "MAIN1" && Priority(st) && OkOn(st) && Stack(st).Count == 0
                    && Zone(Me(st), "Hand").Any(c => c.Value<bool?>("isLand") == true && c.Value<bool?>("actionable") == true))
                { land = true; return FirstLand(st); }
                if (!button && Priority(st) && OkOn(st) && Stack(st).Count > 0 && Stack(st).OfType<JObject>().Any(i => i.Value<int?>("controllerId") != You))
                { button = true; buttonTurn = Turn(st); return ActionButton(st, "Step-9.1-ActionButton", "action-button"); }
                if (button && !triggerSeen && Priority(st) && OkOn(st) && OppAbilityWaiting(st))
                { triggerSeen = true; return ActionButton(st, "Step-9.1-ActionButton-Trigger", "action-button-trigger"); }
                if (rec == null && !target && OurTurn(st) && (Phase(st) == "MAIN1" || Phase(st) == "MAIN2") && Priority(st) && OkOn(st) && Stack(st).Count == 0
                    && Zone(Me(st), "Hand").Any(c => (c.Value<string>("name") == "Shock" || c.Value<string>("name") == "Lightning Bolt") && c.Value<bool?>("actionable") == true)
                    && (Opps(st).SelectMany(p => Zone(p, "Battlefield")).Any(c => c.Value<bool?>("isCreature") == true) || Turn(st) >= 9))
                { target = true; return TargetChoice(st); }
                if (rec == null && !attack && ModeNow == "Attack" && Zone(Me(st), "Battlefield").Any(c => c.Value<bool?>("isCreature") == true && c.Value<bool?>("actionable") == true))
                { attack = true; return FirstAttack(st); }
                if (rec == null && !block && ModeNow == "Block" && Zone(Me(st), "Battlefield").Any(c => c.Value<bool?>("isCreature") == true && c.Value<bool?>("actionable") == true))
                { block = true; return FirstBlock(st, "Step-9.1-Duel-Block", "duel-block"); }
                // the winning turn: from the start of each of our turns once the AI is low, kept only if the game ends in it
                var opp = Opps(st).FirstOrDefault();
                if (!winRec && rec == null && OurTurn(st) && opp != null && opp.Value<int>("life") <= 9 && (Phase(st) == "UPKEEP" || Phase(st) == "DRAW" || Phase(st) == "MAIN1"))
                { winRec = true; return Begin("Step-9.1-Duel-Result"); }
                if (winRec && rec != null && clipName == "Step-9.1-Duel-Result" && !OurTurn(st) && ResultScreen() == null && Game(st).Value<bool?>("gameOver") != true)
                { winRec = false; return End(false); }
                return null;
            };
            yield return Play(plan);
            if (rec == null) yield return Begin("Step-9.1-Duel-Result");      // the game ended where no clip was running: the result at least
            yield return ResultAndBack("duel");
            yield return End();
            if (!land) Missing("duel: the first land (no land was ever playable in our first main phase)");
            if (!button) Missing("duel: an opposing spell waiting while we held priority");
            if (!triggerSeen) Missing("duel: an opposing triggered ability waiting while we held priority");
            if (!target) Missing("duel: a target choice");
            if (!attack) Missing("duel: our first attack");
            if (!block) Missing("duel: a block (we never had a creature able to block an attack)");
        }

        static IEnumerator FirstLand(JObject st)
        {
            yield return Begin("Step-9.1-Duel-FirstLand");
            yield return Drive.Wait(0.8f);
            var landCard = Zone(Me(st), "Hand").First(c => c.Value<bool?>("isLand") == true && c.Value<bool?>("actionable") == true);
            var w = Live(landCard.Value<int>("id"));
            Still("duel-first-land-before");
            // hover, pick up, cross into the table (the threshold), drop
            yield return Drag(w, TableMiddle, 1.2f, null, 1.0f);
            yield return WaitChange(st, 4f);
            yield return Drive.Wait(1.5f);
            Still("duel-first-land-after");
            // a cancelled drag: a spell carried over the table and back into the hand
            var spell = Zone(Me(St), "Hand").FirstOrDefault(c => c.Value<bool?>("isLand") != true);
            if (spell != null)
            {
                var sw = Live(spell.Value<int>("id"));
                Vector2 home = CardScreen(sw);
                Note("cancelled drag: " + spell.Value<string>("name"));
                yield return Drag(sw, TableMiddle, 0.9f, null, 0.6f, () => home, 0.6f);
                yield return Drive.Wait(1.5f);
            }
            else Missing("duel: a cancelled drag (no spell in hand)");
            yield return End();
        }

        static IEnumerator ActionButton(JObject st, string clip, string tag)
        {
            bool wasRecording = rec != null;
            if (wasRecording) yield return End(clipName != "Step-9.1-Duel-Result");
            if (OppAbilityWaiting(st)) triggerSeen = true;
            Note("ACTION BUTTON (" + tag + "): an opposing item waits and we hold priority: " + Describe(st) + "  ||  " + Buttons());
            Results.Add("INFO " + tag + " with an opposing item waiting: " + Buttons() + "  (" + Describe(st) + ")");
            // the native 720p still first (the engine waits for us)
            yield return Size(1280, 720);
            yield return Drive.Wait(1.0f);
            Still(tag + "-opposing-item");
            yield return StillWritten();
            Note("at 1280x720: " + Buttons());
            yield return Size(1920, 1080);
            yield return Begin(clip);
            yield return Drive.Wait(1.2f);
            Still(tag + "-opposing-item");
            // the item waiting: hover its card on the stack
            var top = Stack(St).OfType<JObject>().FirstOrDefault();
            var stackWidgets = (Dictionary<int, CardWidget>)Drive.Get(B, "stackWidgets");
            CardWidget sw;
            if (top != null && stackWidgets.TryGetValue(top.Value<int>("id"), out sw) && sw != null)
            {
                yield return MoveTo(() => CardScreen(sw), 0.6f);
                Drive.Hover(sw.gameObject);
                Note("SCRIPTED hover the stack: " + Buttons());
                yield return Drive.Wait(1.6f);
                Still(tag + "-stack-hover");
                Drive.Unhover();
            }
            yield return Drive.Wait(0.6f);
            // pass priority with the button as it is, then follow the stack down to empty
            float until = Time.realtimeSinceStartup + 45f;
            int passes = 0;
            JObject seen = null;
            bool emptySeen = false;
            while (Time.realtimeSinceStartup < until && ResultScreen() != null == false)
            {
                var s = St;
                LogState();
                if (s == null) break;
                if (s != seen && Priority(s) && OkOn(s) && ModeNow == "None" && !DecisionOpen)
                {
                    seen = s;
                    if (Stack(s).Count == 0)
                    {
                        Note("stack empty, our priority: " + Describe(s) + "  ||  " + Buttons());
                        Results.Add("INFO " + tag + " with the stack empty again: " + Buttons() + "  (" + Describe(s) + ")");
                        yield return Drive.Wait(1.5f);
                        Still(tag + "-stack-empty");
                        emptySeen = true;
                        break;
                    }
                    Note("priority with " + Stack(s).Count + " waiting: " + Buttons());
                    if (OppAbilityWaiting(s) && !triggerSeen) triggerSeen = true;
                    if (passes > 0)
                    {
                        Results.Add("INFO " + tag + " later in the same exchange: " + Buttons() + "  (" + Describe(s) + ")");
                        yield return Drive.Wait(1.0f);
                        Still(tag + "-waiting-" + passes);
                    }
                    yield return ClickUi(Btn("okButton"), "pass with \"" + ButtonText(Btn("okButton")) + "\" showing", 0.4f, 0.4f);
                    passes++;
                    continue;
                }
                if (s != seen && Pending(s) && (ModeNow != "None" || DecisionOpen || !Priority(s)))
                {
                    // something else asks (a trigger's target, a block): answered as usual, still on camera
                    seen = s;
                    yield return Act(s, new Plan());
                    continue;
                }
                // the opponent's own turn moves on with nothing asked of us: the phase track shows where it goes
                if (Stack(s).Count == 0 && !emptySeen)
                {
                    emptySeen = true;
                    Note("stack empty, the game moves on: " + Describe(s) + "  ||  " + Buttons());
                    Results.Add("INFO " + tag + " after the stack emptied (no priority for us): " + Buttons() + "  (" + Describe(s) + ")");
                    until = Math.Min(until, Time.realtimeSinceStartup + 5f);
                }
                yield return null;
            }
            yield return Drive.Wait(2f);
            Still(tag + "-after");
            yield return End();
        }

        static IEnumerator TargetChoice(JObject st)
        {
            yield return Begin("Step-9.1-Duel-Target");
            yield return Drive.Wait(0.8f);
            var burn = Zone(Me(st), "Hand").First(c => (c.Value<string>("name") == "Shock" || c.Value<string>("name") == "Lightning Bolt") && c.Value<bool?>("actionable") == true);
            var w = Live(burn.Value<int>("id"));
            yield return Drag(w, TableMiddle, 0.9f, null, 0.8f);
            yield return Drive.Until(() => ModeNow == "Target", 6f, "the target prompt");
            yield return Drive.Wait(1.0f);
            var s = St;
            Note("target prompt: " + Describe(s) + "  ||  " + Buttons());
            Still("duel-target-prompt");
            var creature = Opps(s).SelectMany(p => Zone(p, "Battlefield")).Where(c => c.Value<bool?>("selectable") == true && c.Value<bool?>("isCreature") == true)
                                  .OrderByDescending(c => c.Value<int?>("power") ?? 0).FirstOrDefault();
            if (creature != null)
            {
                var cw = Live(creature.Value<int>("id"));
                yield return MoveTo(() => CardScreen(cw), 0.7f);
                Drive.Hover(cw.gameObject);
                yield return Drive.Wait(0.9f);
                Still("duel-target-hover");
                yield return ClickCard(cw, 0.1f, 0.1f);
            }
            else
            {
                var opp = Opps(s).FirstOrDefault(p => p.Value<bool?>("selectable") == true);
                if (opp != null) yield return ClickAvatar(opp.Value<int>("id"), "target " + opp.Value<string>("name"), 0.7f);
            }
            yield return Drive.Wait(0.9f);
            Still("duel-target-chosen");
            yield return ClickUi(Btn("bottomPill"), "submit the target", 0.5f, 0.3f);
            // pay and resolve (our own spell waits for the AI's answer first)
            float until = Time.realtimeSinceStartup + 20f;
            JObject seen = null;
            while (Time.realtimeSinceStartup < until)
            {
                var x = St;
                LogState();
                if (x != null && x != seen && Pending(x))
                {
                    seen = x;
                    if (Priority(x) && Stack(x).Count > 0) { Note("our spell waits, our priority: " + Buttons()); yield return Drive.Wait(1.0f); Still("duel-target-own-spell-waiting"); }
                    if (Priority(x) && Stack(x).Count == 0) break;
                    yield return Act(x, new Plan { Cast = false });
                }
                yield return null;
            }
            yield return Drive.Wait(2f);
            yield return End();
        }

        static IEnumerator FirstAttack(JObject st)
        {
            yield return Begin("Step-9.1-Duel-Attack");
            yield return Drive.Wait(1.0f);
            Still("duel-attack-prompt");
            var mine = Zone(Me(st), "Battlefield").Where(c => c.Value<bool?>("isCreature") == true && c.Value<bool?>("actionable") == true).ToList();
            foreach (var c in mine.Take(3))
            {
                var w = Live(c.Value<int>("id"));
                if (w == null) continue;
                yield return ClickCard(w, 0.6f, 0.3f);
                yield return Drive.Wait(0.7f);
            }
            Note("attackers chosen: " + Buttons());
            yield return Park();
            Still("duel-attackers-chosen");
            yield return Drive.Wait(0.6f);
            yield return ClickUi(Btn("bottomPill"), "confirm attackers", 0.6f, 0.3f);
            yield return Follow("combat", 25f);
            yield return Drive.Wait(1.5f);
            Still("duel-attack-after");
            yield return End();
        }

        static IEnumerator FirstBlock(JObject st, string clip, string tag)
        {
            yield return Begin(clip);
            yield return Drive.Wait(1.2f);
            Still(tag + "-prompt");
            var attackers = Opps(st).SelectMany(p => Zone(p, "Battlefield")).Where(c => c.Value<bool?>("attacking") == true).ToList();
            var blocker = Zone(Me(st), "Battlefield").Where(c => c.Value<bool?>("isCreature") == true && c.Value<bool?>("actionable") == true)
                                                     .OrderByDescending(c => c.Value<int?>("toughness") ?? 0).FirstOrDefault();
            var att = attackers.FirstOrDefault();
            if (att != null && blocker != null)
            {
                var bw = Live(blocker.Value<int>("id"));
                var aw = Live(att.Value<int>("id"));
                Note("block: drag " + blocker.Value<string>("name") + " onto " + att.Value<string>("name"));
                yield return Drag(bw, () => CardScreen(aw), 1.1f, aw != null ? aw.gameObject : null, 0.5f);
                yield return Drive.Wait(1.0f);
                Note("block assigned: " + Buttons());
                yield return Park();
                Still(tag + "-assigned");
                yield return ClickUi(Btn("bottomPill"), "confirm blockers", 0.6f, 0.3f);
            }
            else yield return ClickUi(Btn("bottomPill"), "no blocks");
            yield return Follow(tag, 25f);
            yield return Drive.Wait(1.5f);
            Still(tag + "-after");
            yield return End();
        }

        /// <summary>Plays on (as Act would) until combat is over: the phase leaves combat, or the time runs out.</summary>
        static IEnumerator Follow(string what, float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            JObject seen = null;
            float combatLeft = -1f;
            while (Time.realtimeSinceStartup < until && ResultScreen() == null)
            {
                var s = St;
                LogState();
                if (s == null) break;
                bool combat = Phase(s).StartsWith("COMBAT");
                if (!combat && combatLeft < 0) combatLeft = Time.realtimeSinceStartup;
                if (combatLeft > 0 && Time.realtimeSinceStartup - combatLeft > 1.5f) break;
                if (s != seen && Pending(s)) { seen = s; yield return Drive.Wait(0.4f); yield return Act(s, new Plan { Cast = false }); }
                yield return null;
            }
            Note(what + " followed to " + (St != null ? Describe(St) : "the end"));
        }

        // ---------------------------------------------------------------- game 1b: holding back, so the AI attacks into us

        public static IEnumerator BlockGame()
        {
            Note("=== game 1b: Bot Match, Review Red against Review Blue (Easy); we cast creatures only and never attack by choice");
            bool blocked = false;
            bool trig = false;
            yield return StartFromSetup("Review Red", null, false, 2, "Review Blue", "apprentice", null);
            var plan = new Plan { Label = "block", Attack = false, HoldBurn = () => true };
            plan.Finished = () => blocked && (trig || (St != null && Turn(St) > 16));
            plan.Hook = st =>
            {
                if (!trig && Priority(st) && OkOn(st) && OppAbilityWaiting(st))
                { trig = true; return ActionButton(st, "Step-9.1-ActionButton-Trigger", "action-button-trigger"); }
                if (rec == null && !blocked && ModeNow == "Block" && Zone(Me(st), "Battlefield").Any(c => c.Value<bool?>("isCreature") == true && c.Value<bool?>("actionable") == true))
                { blocked = true; return FirstBlock(st, "Step-9.1-Duel-Block", "duel-block"); }
                return null;
            };
            yield return Play(plan);
            if (!blocked) Missing("block game: a block (no attack came at us while we had a creature free)");
            if (!trig) Missing("block game: an opposing triggered ability");
            if (B != null && ResultScreen() == null)
            {
                Note("conceding the block game (its part of the review is recorded)");
                Drive.Call(B, "Concede");
            }
            yield return ResultAndBack("block-concede");
        }

        // ---------------------------------------------------------------- game 2: a ranked defeat

        public static IEnumerator Loss()
        {
            Note("=== game 2: Constructed Ranked, Review Lands against a ranked bot");
            bool mull = false, lossRec = false;
            yield return StartFromSetup("Review Lands", Ranked.Constructed, false, 0, null, null, null);
            var plan = new Plan { Label = "loss", Attack = false, Cast = true, GiveUpTurn = 45 };
            plan.Hook = st =>
            {
                if (!mull && OkOn(st) && OkLabel(st).StartsWith("Keep")) { mull = true; return Mulligan(st); }
                var me = Me(st);
                if (!lossRec && rec == null && !OurTurn(st) && me != null && me.Value<int>("life") <= 8)
                { lossRec = true; return Begin("Step-9.1-Ranked-Loss"); }
                if (lossRec && rec != null && OurTurn(st) && Game(st).Value<bool?>("gameOver") != true && ResultScreen() == null)
                { lossRec = false; return End(false); }
                return null;
            };
            yield return Play(plan);
            if (rec == null) yield return Begin("Step-9.1-Ranked-Loss");
            yield return ResultAndBack("ranked-loss");
            yield return End();
            if (!mull) Missing("loss: the mulligan");
        }

        static IEnumerator Mulligan(JObject st)
        {
            yield return Begin("Step-9.1-Mulligan");
            yield return Drive.Wait(1.5f);
            Still("mulligan-first-hand");
            yield return ClickUi(Btn("cancelButton"), "Mulligan", 0.7f, 0.4f);
            float until = Time.realtimeSinceStartup + 30f;
            JObject seen = st;
            int shots = 0;
            while (Time.realtimeSinceStartup < until)
            {
                var s = St;
                LogState();
                if (s != null && s != seen && (OkOn(s) || CancelOn(s) || DecisionOpen))
                {
                    seen = s;
                    yield return Drive.Wait(1.5f);
                    Note("after the mulligan: " + Buttons() + "  " + Describe(s));
                    Still("mulligan-step-" + (++shots));
                    yield return StillWritten();
                    if (DecisionOpen) { Note("engine question answered with the game's own default"); Drive.Call(Decisions, "SendAuto"); continue; }
                    if (OkOn(s) && OkLabel(s).StartsWith("Keep")) { yield return ClickUi(Btn("okButton"), "Keep", 0.6f, 0.4f, s); continue; }
                    if (Message(s).StartsWith("Return", StringComparison.OrdinalIgnoreCase))
                    {
                        // the card to put on the bottom: the last card of the hand, then its OK (or the game's own Auto)
                        var hand = Zone(Me(s), "Hand");
                        var w = hand.Count > 0 ? Live(hand[hand.Count - 1].Value<int>("id")) : null;
                        if (w != null) { yield return ClickCard(w, 0.6f, 0.5f); yield return Drive.Wait(1.0f); Still("mulligan-bottom-picked"); }
                        var after = St;
                        if (after != null && OkOn(after)) yield return ClickUi(Btn("okButton"), "confirm the bottom card", 0.6f, 0.3f);
                        else if (after != null && CancelOn(after)) yield return ClickUi(Btn("cancelButton"), "Auto", 0.6f, 0.3f);
                        continue;
                    }
                    if (Priority(s) || ModeNow != "None") break;
                    if (OkOn(s)) yield return ClickUi(Btn("okButton"), "OK", 0.6f, 0.3f, s);
                    else if (CancelOn(s)) yield return ClickUi(Btn("cancelButton"), "the second button", 0.6f, 0.3f, s);
                }
                if (s != null && Priority(s)) break;
                yield return null;
            }
            yield return Drive.Wait(2f);
            yield return End();
        }

        // ---------------------------------------------------------------- game 3: four-player Commander

        public static IEnumerator Four()
        {
            Note("=== game 3: Four-Player Commander, Review Neheb against three AIs (their own decks)");
            bool names = false, otherPriority = false, split = false, fourBlock = false;
            int splitTurn = -1;
            yield return StartFromSetup("Review Neheb", null, true, 0, null, null, null);
            var plan = new Plan { Label = "four", Attack = false, Cast = true, BurnFace = false, GiveUpTurn = 40 };
            // done once the split attack is recorded and a block too (or eight turns after the split without one)
            plan.Finished = () => split && (fourBlock || (St != null && Turn(St) > splitTurn + 8));
            plan.Hook = st =>
            {
                if (!names && Players(st).Count >= 4 && Turn(st) >= 1 && !OkLabel(st).StartsWith("Keep") && !DecisionOpen)
                { names = true; return FourNames(st); }
                if (!otherPriority && rec == null && !OurTurn(st) && Priority(st) && OkOn(st) && Stack(st).Count > 0)
                { otherPriority = true; return FourPriority(st); }
                if (!split && rec == null && ModeNow == "Attack" && Opps(st).Count(Living) >= 2)
                {
                    int able = Zone(Me(st), "Battlefield").Count(c => c.Value<bool?>("isCreature") == true && c.Value<bool?>("actionable") == true);
                    if (able >= 2 || (able >= 1 && Turn(st) >= 18)) { split = true; splitTurn = Turn(st); return FourAttack(st); }
                }
                if (!fourBlock && rec == null && ModeNow == "Block" && Zone(Me(st), "Battlefield").Any(c => c.Value<bool?>("isCreature") == true && c.Value<bool?>("actionable") == true))
                { fourBlock = true; return FirstBlock(st, "Step-9.1-Four-Block", "four-block"); }
                return null;
            };
            yield return Play(plan);
            if (!otherPriority) Missing("four: our priority on another seat's turn with a spell waiting");
            if (!split) Missing("four: an attack split between two defenders");
            if (!fourBlock) Missing("four: a block (no attack came at us while we had a creature free)");
            // the game has done its job: concede, leave the result
            if (B != null && ResultScreen() == null)
            {
                Note("conceding the four-player game (its part of the review is recorded)");
                Drive.Call(B, "Concede");
            }
            yield return ResultAndBack("four-concede");
        }

        static IEnumerator FourNames(JObject st)
        {
            yield return Size(1920, 1080);
            yield return Drive.Wait(1.0f);
            Note("four-player table: " + string.Join(", ", Players(st).OfType<JObject>().Select(p => p.Value<string>("name") + (p.Value<bool>("isYou") ? " (you)" : "") + " id " + p.Value<int>("id"))) +
                 "; " + Describe(st));
            Still("four-names");
        }

        static IEnumerator FourPriority(JObject st)
        {
            yield return Begin("Step-9.1-Four-Priority");
            yield return Drive.Wait(1.5f);
            Note("four-player: our priority on another seat's turn: " + Describe(St) + "  ||  " + Buttons());
            Results.Add("INFO four-player action button with another seat's spell waiting: " + Buttons() + "  (" + Describe(St) + ")");
            Still("four-other-seat-priority");
            var top = Stack(St).OfType<JObject>().FirstOrDefault();
            var stackWidgets = (Dictionary<int, CardWidget>)Drive.Get(B, "stackWidgets");
            CardWidget sw;
            if (top != null && stackWidgets.TryGetValue(top.Value<int>("id"), out sw) && sw != null)
            {
                yield return MoveTo(() => CardScreen(sw), 0.6f);
                Drive.Hover(sw.gameObject);
                yield return Drive.Wait(1.4f);
                Drive.Unhover();
            }
            yield return ClickUi(Btn("okButton"), "pass", 0.5f, 0.4f);
            // the seats after us answer in turn: the priority glow moves on
            float until = Time.realtimeSinceStartup + 7f;
            while (Time.realtimeSinceStartup < until) { LogState(); yield return null; }
            Still("four-priority-after-pass");
            yield return End();
        }

        static IEnumerator FourAttack(JObject st)
        {
            yield return Begin("Step-9.1-Four-Attack");
            yield return Drive.Wait(1.2f);
            Note("four-player attack prompt: " + Buttons() + " banner: " + (Drive.Get(B, "bannerText") as Text)?.text);
            Still("four-attack-prompt");
            var able = Zone(Me(st), "Battlefield").Where(c => c.Value<bool?>("isCreature") == true && c.Value<bool?>("actionable") == true).ToList();
            var opps = Opps(st).Where(Living).ToList();
            var first = opps.FirstOrDefault(p => p.Value<bool?>("chosen") == true) ?? opps[0];
            var second = opps.First(p => p.Value<int>("id") != first.Value<int>("id"));
            // the first creature attacks the defender the game picked
            var w1 = Live(able[0].Value<int>("id"));
            yield return ClickCard(w1, 0.6f, 0.3f);
            yield return Drive.Wait(1.0f);
            Note("first attacker at " + first.Value<string>("name") + ": " + (Drive.Get(B, "bannerText") as Text)?.text);
            // switch the defender with a click on another portrait
            yield return ClickAvatar(second.Value<int>("id"), "switch the defender to " + second.Value<string>("name"), 0.8f);
            yield return Drive.Wait(1.2f);
            Note("defender switched: " + (Drive.Get(B, "bannerText") as Text)?.text);
            yield return Park();
            Still("four-defender-switched");
            if (able.Count > 1)
            {
                var w2 = Live(able[1].Value<int>("id"));
                yield return ClickCard(w2, 0.6f, 0.3f);
                yield return Drive.Wait(1.2f);
            }
            Note("attackers split: " + Buttons());
            yield return Park();
            Still("four-attack-split");
            yield return End();
            // the native 720p still of the busiest moment (the engine waits for the confirmation)
            yield return Size(1280, 720);
            yield return Drive.Wait(1.2f);
            Still("four-attack-split");
            yield return StillWritten();
            yield return Size(1920, 1080);
            yield return Begin("Step-9.1-Four-Attack-Confirm");
            yield return Drive.Wait(1.0f);
            yield return ClickUi(Btn("bottomPill"), "confirm attackers", 0.6f, 0.3f);
            yield return Follow("four-player combat", 40f);
            yield return Drive.Wait(1.5f);
            Still("four-attack-after");
            yield return End();
        }
    }
}
