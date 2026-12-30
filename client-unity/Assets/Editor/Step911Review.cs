// Battle for the Planes - the Step 9.10 / 9.11 Full Match evidence (handoff to-claude/2026-12-22-step-9-10-full-match-
// implementation.md and its gameplay motion supplement), on the disposable review sandbox only (ReviewSandbox.cs).
//
// It plays real games against the Forge AI through the game's own controls and records the evidence routes A to I at
// native 1920 x 1080, 60 fps, with the game's own sound taken from the AudioListener (Recorder41), with native 1280 x 720
// stills at the same decisions. Most table situations are FIXTURES: the sandbox engine (test hooks on) lays the table out
// from Forge's own game-state text ("debug_state", BridgeGuiGame.debugState), the way Forge's developer mode loads a
// saved state, so each moment comes up the same way every run. Every fixture is written to the log in full.
//
//   A  opening      going second, inspection, a paid redraw (seven new cards, Keep 6), another redraw, a quick double
//                   click, choosing the bottom cards, waiting; a one-return keep (6 in hand, 54 in the library)
//   B  land         the OS cursor (or the scripted pointer, labelled) over a Mountain, pick up, pause, cross, retreat,
//                   cross again, back to the hand; a fast play; a refused drag; a direct play; a spell lifted
//   C  cast         the one-click hint, legal and illegal hover, Cancel, a cast through payment with Prowess above it,
//                   the stack panel and its inspection row, Pass priority 2 -> 1 -> empty, divided targets with Submit,
//                   an opposing spell and an opposing trigger
//   D  block        drag, Cancel, click to reassign, the shield link through priority, a spell during the block; a
//                   clash matrix for the one-impact rule (cue trace with source, target, step and amount)
//   E  four seats   defender tags, a portrait switch, deselect, Cancel, crowding, two players with one name, both hits;
//                   a free mulligan; a block if an AI attacks us
//   F  endings      a creature win, a spell win, a ranked loss with three blows, reduced motion, an early exit
//   G  returns      Back to menu from a game launched from Home; Play again through setup to Cancel
//   H  battlefield  flying (gain and loss at the 30-life line, a token given flight, a flier losing its abilities, an
//                   opponent's flier, a face-down card), tap, untap, vigilance, a flying attack, draws, turns, deaths
//   I  stress       reduced motion over flight, a block and a loss; a dense board
//
// Tools > Battle for the Planes > Review sandbox > Step 9.11 - Record the Full Match evidence
// Command line: Unity.exe -projectPath ... -executeMethod Planes.EditorTools.Step911Review.Launch [-step911only <route>]
// Output: %TEMP%/PlanesReviewSandbox/Step911 (outside the project: Unity empties its Temp folder).
//
// Input: SCRIPTED (the drawn pointer and Unity pointer events, as in 9.1) unless a line says OS-CURSOR: the Windows
// cursor moved with SetCursorPos and read by Unity's own input module (hover only: no button is ever pressed with it,
// since another window may lie over the game's). The real cursor is put back where it was afterwards.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace Planes.EditorTools
{
    public static class Step911Review
    {
        public static string Only
        {
            get
            {
                var a = Environment.GetCommandLineArgs();
                int i = Array.IndexOf(a, "-step911only");
                return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
            }
        }

        public static string OutDir => Path.Combine(Path.GetTempPath(), "PlanesReviewSandbox", "Step911" + (Only != null ? "-" + Only : ""));
        const string KeyAuto = "planes.step911.auto", KeyQuit = "planes.step911.quit";

        [MenuItem("Tools/Battle for the Planes/Review sandbox/Step 9.11 - Record the Full Match evidence")]
        public static void AutoAll()
        {
            SessionState.SetString(KeyAuto, "all");
            ReviewSandbox.PlayInSandbox();
        }

        public static void Launch()
        {
            SessionState.SetString(KeyQuit, "1");
            SessionState.SetFloat("planes.step911.launched", (float)EditorApplication.timeSinceStartup);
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
                Debug.Log("Step911: done, product name \"" + PlayerSettings.productName + "\"; quitting.");
                AssetDatabase.SaveAssets();
                EditorApplication.Exit(0);
                return;
            }
            // a command-line run never hangs: after 150 minutes everything is put back and the editor quits
            if (SessionState.GetString(KeyQuit, "") == "1" && EditorApplication.timeSinceStartup - SessionState.GetFloat("planes.step911.launched", 0f) > 9000.0)
            {
                Debug.LogError("Step911: still running after 150 minutes: putting everything back and quitting.");
                try { File.AppendAllText(Path.Combine(OutDir, "progress.txt"), "WATCHDOG: stopped after 150 minutes\n"); } catch (Exception) { }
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
            if (!InSandbox()) { Debug.LogError("Step911: not in the sandbox (" + ReviewSandbox.Describe() + "): nothing run."); return; }
            Directory.CreateDirectory(OutDir);
            Runner.Go("step911 auto", Everything());
        }

        /// <summary>Whether this route runs: all of them, or those named in -step911only (comma separated).</summary>
        static bool Want(string route) { var o = Only; return o == null || o.Split(',').Contains(route); }

        static IEnumerator Everything()
        {
            foreach (var f in Directory.GetFiles(OutDir, "*", SearchOption.AllDirectories)) try { File.Delete(f); } catch (Exception) { }
            Directory.CreateDirectory(Path.Combine(OutDir, "stills"));
            File.WriteAllText(Path.Combine(OutDir, "sandbox.txt"), ReviewSandbox.Describe() + "\ncommit: " + Step91Match.Commit() + "\nengine jar: " +
                (File.Exists(Path.Combine(ReviewSandbox.Root, "planes-server.jar")) ? "the sandbox's copy of " + ReviewSandbox.JarDrop : "server/target") +
                "\nstarted " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            Profile.Data.StarterDeck = "review sandbox";
            Settings.ReducedMotion = false;
            Settings.SoundVolume = Settings.SoundNames.Length - 1;
            R911.Hook();
            yield return R911.Safe("seed", R911.Seed());
            string only = Only;
            // Step 9.14 (the 9.13 review, Step914Routes.cs). The defeats first: the run's first finished game earns a notice
            if (Want("defeat914")) yield return R911.Safe("defeat914", R911.Defeat914());
            if (Want("opening914")) yield return R911.Safe("opening914", R911.Opening914());
            if (Want("swing914")) yield return R911.Safe("swing914", R911.Swing914());
            if (Want("labels914")) yield return R911.Safe("labels914", R911.Labels914());
            if (Want("parked914")) yield return R911.Safe("parked914", R911.Parked914());
            if (only != null && Want("mouse914")) yield return R911.Safe("mouse914", R911.Mouse914());
            if (Want("table")) yield return R911.Safe("table", R911.TableGame());
            if (Want("clash")) yield return R911.Safe("clash", R911.ClashGame());
            if (Want("flight")) yield return R911.Safe("flight", R911.FlightGame());
            if (Want("opening")) yield return R911.Safe("opening", R911.OpeningGame());
            if (Want("creaturewin")) yield return R911.Safe("creaturewin", R911.CreatureWin());
            if (Want("spellwin")) yield return R911.Safe("spellwin", R911.SpellWin());
            if (Want("loss")) yield return R911.Safe("loss", R911.RankedLoss());
            if (Want("reduced")) yield return R911.Safe("reduced", R911.ReducedGame());
            if (Want("four")) yield return R911.Safe("four", R911.Four());
            // Step 9.12 (the 9.11 review's corrections and missing evidence, Step912Routes.cs)
            if (Want("deaths")) yield return R911.Safe("deaths", R911.Deaths912());
            if (Want("opening912")) yield return R911.Safe("opening912", R911.Opening912());
            if (Want("links")) yield return R911.Safe("links", R911.Links912());
            if (Want("four912")) yield return R911.Safe("four912", R911.Four912());
            if (Want("turn")) yield return R911.Safe("turn", R911.Turn912());
            R911.Unhook();
            R911.WriteResults();
            File.WriteAllText(Path.Combine(OutDir, "auto-done.txt"), "all " + DateTime.Now.ToString("HH:mm:ss"));
            if (SessionState.GetString(KeyQuit, "") == "1")
            {
                SessionState.SetString(KeyQuit, "done");
                EditorApplication.delayCall += ReviewSandbox.PutBack;
            }
        }
    }

    // ====================================================================== the games

    static partial class R911
    {
        static readonly List<string> Results = new List<string>();
        static float t0 = -1f, clipStart;
        static Recorder41 rec;
        static string clipName;
        static readonly List<string> clipLog = new List<string>();
        static readonly Dictionary<string, string> deckIds = new Dictionary<string, string>();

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
        static readonly string[] CommanderOnes =
        {
            "Raging Goblin", "Jackal Pup", "Monastery Swiftspear", "Goblin Piker", "Gray Ogre", "Hill Giant", "Valley Dasher", "Goblin Guide",
            "Bloodrock Cyclops", "Earth Elemental", "Fire Elemental", "Goblin Raider", "Borderland Marauder", "Furnace Whelp", "Hulking Goblin",
            "Ember Hauler", "Shivan Dragon", "Lightning Elemental", "Ash Zealot", "Torch Fiend", "Goblin Roughrider", "Bloodmark Mentor",
            "Sol Ring", "Arcane Signet",
        };

        // ---------------------------------------------------------------- logging

        static string T => (Time.realtimeSinceStartup - t0).ToString("0000.00");
        static string ClipAt => rec != null ? (Time.unscaledTime - clipStart).ToString("00.000") : "";

        public static void Note(string what)
        {
            if (t0 < 0) t0 = Time.realtimeSinceStartup;
            string clip = rec != null ? "  [" + clipName + " " + ClipAt + "]" : "";
            string line = T + clip + "  " + what;
            if (rec != null)
            {
                clipLog.Add(ClipAt + "  " + what);
                rec.Mark(what);
            }
            try { File.AppendAllText(Path.Combine(Step911Review.OutDir, "progress.txt"), line + "\n"); } catch (Exception) { }
        }

        static void Check(bool ok, string what)
        {
            string line = (ok ? "PASS " : "FAIL ") + what + (rec != null ? "   [" + clipName + " " + ClipAt + " s]" : "");
            Results.Add(line);
            Note(line);
        }

        static void Info(string what) { Results.Add("INFO " + what + (rec != null ? "   [" + clipName + " " + ClipAt + " s]" : "")); Note("INFO " + what); }
        static void Untested(string what) { Results.Add("UNTESTED " + what); Note("UNTESTED " + what); }
        static void Unsupported(string what) { Results.Add("UNSUPPORTED " + what); Note("UNSUPPORTED " + what); }

        public static void WriteResults()
        {
            File.WriteAllLines(Path.Combine(Step911Review.OutDir, "results.txt"), Results);
        }

        static void Timeline(string line)
        {
            try { File.AppendAllText(Path.Combine(Step911Review.OutDir, "timeline.txt"), T + (rec != null ? "  [" + clipName + " " + ClipAt + "]" : "") + "  " + line + "\n"); }
            catch (Exception) { }
        }

        // ---- the cue trace: every battle sound and impact that starts, with its time
        static readonly List<string> cues = new List<string>();
        static float cueMark;
        static readonly System.Action<string, float> onCue = (id, gain) => { cues.Add(id); if (id == "Attack/SwingA") swings.Add(gain); Note("CUE " + id + " gain " + gain.ToString("0.00")); };
        static readonly System.Action<string, int, string> onHit = (clip, amount, why) => { cues.Add("HIT " + clip); hitWhys.Add(why ?? "?"); Note("CUE impact " + clip + " for " + amount + " damage (" + (why ?? "unnamed") + ")"); };
        static readonly List<string> hitWhys = new List<string>();
        static readonly List<float> swings = new List<float>();        // the gain of each swing's whoosh

        public static void Hook() { BattleAudio.Traced = onCue; BattleSounds.Traced = onHit; }
        public static void Unhook() { BattleAudio.Traced = null; BattleSounds.Traced = null; }

        /// <summary>Starts counting cues from now (see CuesSince).</summary>
        static int MarkCues() { cueMark = Time.realtimeSinceStartup; return cues.Count; }
        static List<string> CuesSince(int mark) => cues.Skip(mark).ToList();
        static int Count(List<string> list, string id) => list.Count(c => c == id);

        static string Still(string name)
        {
            string file = Screen.height + "-" + name + ".png";
            string path = Path.Combine(Step911Review.OutDir, "stills", file);
            if (rec != null) rec.StillNext(path);
            else ScreenCapture.CaptureScreenshot(path);
            Note("still " + file);
            return file;
        }

        /// <summary>A still, waited for on disk before anything else moves (the pointer leaving would change it).</summary>
        static IEnumerator Snap(string name)
        {
            Still(name);
            yield return StillWritten();
        }

        static IEnumerator StillWritten()
        {
            yield return null;
            if (rec != null) yield return Drive.Until(() => rec.PendingStills == 0, 3f, "the still on disk");
            else yield return Drive.Wait(0.5f);
        }

        /// <summary>A still now and, without the clip, the same decision at native 1280 x 720 (the game waits for us).</summary>
        static IEnumerator Both(string name)
        {
            Still(name);
            yield return StillWritten();
            bool was = rec != null;
            string wasName = clipName;
            if (was) { Note("pausing the clip for the 720p still"); yield return End(); }
            yield return Size(1280, 720);
            yield return Drive.Wait(1.0f);
            Still(name);
            yield return StillWritten();
            yield return Size(1920, 1080);
            yield return Drive.Wait(0.6f);
            if (was)
            {
                // the clip goes on under a numbered name: Name, Name-2, Name-3...
                var m = System.Text.RegularExpressions.Regex.Match(wasName, @"^(.*)-(\d+)$");
                string next = m.Success ? m.Groups[1].Value + "-" + (int.Parse(m.Groups[2].Value) + 1) : wasName + "-2";
                yield return Begin(next);
            }
        }

        // ---------------------------------------------------------------- clips

        static IEnumerator Size(int w, int h)
        {
            if (Screen.width == w && Screen.height == h) yield break;
            Step38Route.GameView(w, h);
            yield return Drive.Wait(1.5f);
            Note("Game view " + Screen.width + "x" + Screen.height);
        }

        static IEnumerator Begin(string name, int w = 1920, int h = 1080)
        {
            if (rec != null) yield break;
            yield return Size(w, h);
            clipLog.Clear();
            clipName = name;
            rec = new GameObject("Step911 recorder").AddComponent<Recorder41>();
            rec.Begin(Path.Combine(Step911Review.OutDir, name + ".mp4"));
            clipStart = Time.unscaledTime;
            Note("recording " + name + ".mp4 at " + Screen.width + "x" + Screen.height + ", sound " + Settings.SoundNames[Settings.SoundVolume] +
                 ", reduced motion " + (Settings.ReducedMotion ? "on" : "off") + ", card speed " + Settings.CardSpeed);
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
            var timebase = rec.Ledger;
            Note("stopped " + name + ": " + rec.Frames + " frames (" + (rec.Frames / 60f).ToString("0.0") + " s)" + (keep ? "" : ", discarded"));
            rec = null;
            string mp4 = Path.Combine(Step911Review.OutDir, name + ".mp4");
            if (keep)
            {
                File.WriteAllLines(Path.Combine(Step911Review.OutDir, name + ".txt"), lines);
                File.WriteAllLines(Path.Combine(Step911Review.OutDir, name + "-timebase.csv"), timebase);
            }
            else try { File.Delete(mp4); } catch (Exception) { }
            yield return Drive.Wait(0.3f);
        }

        /// <summary>Runs one game; an exception ends that game only (logged), leaves the game and the next one runs.</summary>
        public static IEnumerator Safe(string name, IEnumerator job)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(job);
            // a route that hangs (a wait with no way out) must not hold the rest of the run
            float limit = Time.realtimeSinceStartup + 30f * 60f;
            while (stack.Count > 0)
            {
                if (Time.realtimeSinceStartup > limit)
                {
                    Results.Add("FAIL " + name + "  stopped: still running after 30 minutes");
                    Note("STOPPED: " + name + " still running after 30 minutes: " + (St != null ? Describe(St) : "no state"));
                    break;
                }
                object cur;
                try
                {
                    if (!stack.Peek().MoveNext()) { stack.Pop(); continue; }
                    cur = stack.Peek().Current;
                }
                catch (Exception e)
                {
                    Results.Add("FAIL " + name + "  stopped: " + e.GetType().Name + ": " + e.Message);
                    Debug.LogError("Step911: " + name + " stopped: " + e);
                    Note("STOPPED: " + e);
                    break;
                }
                if (cur is IEnumerator nested) stack.Push(nested);
                else yield return cur;
            }
            if (rec != null) { try { rec.End(); } catch (Exception) { } rec = null; }
            OsRelease();
            Settings.ReducedMotion = false;
            Settings.SoundVolume = Settings.SoundNames.Length - 1;
            WriteResults();
            yield return Tidy(name);
        }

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
                if (b != null && DecisionOpen)
                {
                    // a question from the engine holds the game: answer it, or the concession waits behind it
                    Note("tidy " + name + ": answering the open question first");
                    Drive.Call(Decisions, "SendAuto");
                    yield return Drive.Wait(1f);
                    continue;
                }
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
        static Dictionary<int, CardWidget> StackWidgets => (Dictionary<int, CardWidget>)Drive.Get(B, "stackWidgets");
        static Dictionary<int, PlayerAvatar> Avatars => (Dictionary<int, PlayerAvatar>)Drive.Get(B, "avatars");
        static Button Btn(string field) { var b = B; return b != null ? Drive.Get(b, field) as Button : null; }
        static object Decisions => Drive.Get(B, "decisions");
        /// <summary>Answers the open question: the two-player coin toss ("play or draw?", a yes/no) with Play when we
        /// go first and Draw when not; anything else with the game's own default.</summary>
        static void AnswerOpen(bool weGoFirst)
        {
            bool playOrDraw = St != null && Message(St).IndexOf("play or draw", StringComparison.OrdinalIgnoreCase) >= 0;
            if (playOrDraw)
            {
                Note("coin toss won: answering play or draw with " + (weGoFirst ? "Play" : "Draw"));
                Drive.Call(Decisions, "SendValue", (object)new JValue(weGoFirst));
            }
            else { Note("engine question answered with the game's own default"); Drive.Call(Decisions, "SendAuto"); }
        }

        static bool DecisionOpen { get { var b = B; return b != null && (bool)Decisions.GetType().GetProperty("IsOpen").GetValue(Decisions); } }
        static OpeningHand Opening => B != null ? Drive.Get(B, "opening") as OpeningHand : null;
        static bool OpeningShown => Opening != null && Opening.Shown;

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
        static int Lib(JObject p) => p?["zoneSizes"]?.Value<int>("library") ?? -1;

        static string ButtonText(Button b)
        {
            if (b == null || !b.gameObject.activeInHierarchy) return "-";
            var t = b.GetComponentsInChildren<Text>().Where(x => x.enabled && !string.IsNullOrEmpty(x.text)).Select(x => x.text).ToList();
            return t.Count == 0 ? "?" : string.Join("|", t);
        }

        static string TextOf(string field)
        {
            var t = B != null ? Drive.Get(B, field) as Text : null;
            return t != null && t.gameObject.activeInHierarchy ? t.text.Replace("\n", " / ") : "";
        }

        /// <summary>What the corner controls, the help box, the hint and the stack panel show now.</summary>
        static string Buttons()
        {
            var b = B;
            if (b == null) return "";
            string s = "button \"" + ButtonText(Btn("okButton")) + "\"";
            string sub = TextOf("okSubtitle");
            if (sub.Length > 0) s += " sub \"" + sub + "\"";
            if (Btn("passButton") != null && Btn("passButton").gameObject.activeInHierarchy) s += " +pass-until-turn";
            if (Btn("cancelButton") != null && Btn("cancelButton").gameObject.activeInHierarchy) s += " second \"" + ButtonText(Btn("cancelButton")) + "\"";
            if (Btn("topPill") != null && Btn("topPill").gameObject.activeInHierarchy) s += " top \"" + ButtonText(Btn("topPill")) + "\"";
            if (Btn("bottomPill") != null && Btn("bottomPill").gameObject.activeInHierarchy) s += " bottom \"" + ButtonText(Btn("bottomPill")) + "\"" + (Btn("bottomPill").interactable ? "" : " (off)");
            string modeSub = TextOf("modeSubtitle");
            if (modeSub.Length > 0) s += " modesub \"" + modeSub + "\"";
            var help = Drive.Get(b, "helpBox") as RectTransform;
            if (help != null && help.gameObject.activeInHierarchy) s += " help \"" + TextOf("helpTitle") + " / " + TextOf("helpBody") + "\"";
            var hint = Drive.Get(b, "hintBox") as RectTransform;
            if (hint != null && hint.gameObject.activeInHierarchy) s += " hint \"CLICK TO CHOOSE / " + TextOf("hintName") + "\"";
            var banner = Drive.Get(b, "banner") as RectTransform;
            if (banner != null && banner.gameObject.activeInHierarchy) s += " banner \"" + TextOf("bannerText") + "\"";
            var wait = TextOf("waitText");
            if (wait.Length > 0) s += " wait \"" + wait + "\"";
            var panel = Drive.Get(b, "stackPanel") as RectTransform;
            if (panel != null && panel.gameObject.activeInHierarchy)
                s += " stack [" + string.Join(" | ", new[] { "stackTopHead", "stackTopKind", "stackTopName", "stackTopText", "stackLowHead", "stackLowKind", "stackLowName", "stackLowText" }
                    .Select(TextOf).Where(x => x.Length > 0)) + "]";
            if (OpeningShown) s += " opening \"" + OpeningText() + "\"";
            return s;
        }

        static string OpeningText()
        {
            var root = Opening?.Root;
            if (root == null) return "";
            var parts = root.GetComponentsInChildren<Text>(false).Where(t => t.enabled && t.text.Length > 0 && t.transform.parent == root || t.name == "Text" && t.GetComponentInParent<Button>() != null)
                            .Select(t => t.text.Replace("\n", " ")).Distinct();
            return string.Join(" / ", parts);
        }

        static string Describe(JObject st)
        {
            var g = Game(st);
            var active = PlayerById(st, g.Value<int?>("activePlayerId"));
            var pri = Players(st).OfType<JObject>().Where(p => p.Value<bool?>("hasPriority") == true).Select(p => p.Value<string>("name")).ToList();
            var stack = Stack(st);
            string top = stack.Count == 0 ? "empty" : stack.Count + " (" + string.Join("; ", stack.OfType<JObject>().Select(i =>
                "#" + i.Value<int>("id") + " " + i.Value<string>("kind") + " " + (i.Value<string>("text") ?? "?").Split('\n')[0] + " by " + (PlayerById(st, i.Value<int?>("controllerId"))?.Value<string>("name") ?? "?") +
                " targets " + string.Join(",", (i["targets"] as JArray ?? new JArray()).OfType<JObject>().Select(t => t.Value<string>("kind") + ":" + t.Value<int?>("id") + ":" + t.Value<string>("name"))))) + ")";
            string lifes = string.Join(", ", Players(st).OfType<JObject>().Select(p => p.Value<string>("name") + " " + p.Value<int?>("life") + (p.Value<bool?>("hasLost") == true ? " OUT" : "")));
            return "turn " + Turn(st) + " " + Phase(st) + ", active " + (active?.Value<string>("name") ?? "?") + ", priority " + (pri.Count == 0 ? "-" : string.Join("+", pri)) +
                   ", stack " + top + ", mode " + ModeNow + ", prompt \"" + Message(st).Split('\n')[0] + "\" ok " + (OkOn(st) ? "\"" + OkLabel(st) + "\"" : "off") +
                   (CancelOn(st) ? " cancel \"" + Prompt(st)["cancel"].Value<string>("label") + "\"" : "") + " limits " + Prompt(st)?.Value<int?>("selectMin") + "-" + Prompt(st)?.Value<int?>("selectMax") +
                   ", life " + lifes;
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

        /// <summary>Every creature on the battlefield: id, name, controller, flying, tapped, attacking, blocking, P/T.</summary>
        static string Field(JObject st)
        {
            return string.Join("; ", Players(st).OfType<JObject>().SelectMany(p => Zone(p, "Battlefield").Where(c => c.Value<bool?>("isCreature") == true)
                .Select(c => "#" + c.Value<int>("id") + " " + c.Value<string>("name") + " (" + p.Value<string>("name") + ") " + c.Value<int?>("power") + "/" + c.Value<int?>("toughness") +
                             (c.Value<bool?>("flying") == true ? " FLYING" : " grounded") + (c.Value<bool?>("tapped") == true ? " tapped" : "") +
                             (c.Value<bool?>("attacking") == true ? " attacking" : "") + (c.Value<bool?>("blocking") == true ? " blocking" : "") +
                             (c.Value<bool?>("faceDown") == true ? " face-down" : "") + (c.Value<bool?>("token") == true ? " token" : ""))));
        }

        // ---------------------------------------------------------------- pointer (scripted)

        static Vector2 CardScreen(CardWidget w)
        {
            var cam = TableView.CardCamera;
            return cam != null && w != null ? (Vector2)cam.WorldToScreenPoint(w.transform.position) : Pointer.Position;
        }

        /// <summary>A point on the part of a hand card that shows above the screen's bottom edge (its upper middle).</summary>
        static Vector2 HandCardScreen(CardWidget w)
        {
            var cam = TableView.CardCamera;
            if (cam == null || w == null) return Pointer.Position;
            var rt = (RectTransform)w.transform;
            var r = rt.rect;
            Vector2 p = cam.WorldToScreenPoint(rt.TransformPoint(new Vector3(r.center.x, r.yMin + r.height * 0.8f, 0)));
            return new Vector2(p.x, Mathf.Clamp(p.y, 12f, Screen.height - 12f));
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
            Note("SCRIPTED click card " + Name(w) + " #" + w.Id);
            yield return Drive.Click(w);
        }

        static IEnumerator HoverCard(CardWidget w, float move, float dwell, string what)
        {
            if (w == null) yield break;
            int id = w.Id;
            yield return MoveTo(() => CardScreen(Live(id) ?? w), move);
            w = Live(id) ?? w;
            Drive.Hover(w.gameObject);
            Note("SCRIPTED hover " + what + " " + Name(w) + " #" + w.Id + ": " + Buttons());
            yield return Drive.Wait(dwell);
        }

        static IEnumerator ClickUi(Button b, string what, float move = 0.4f, float dwell = 0.12f, JObject expect = null)
        {
            if (b == null || !b.gameObject.activeInHierarchy) { Note("no control for " + what); yield break; }
            yield return MoveTo(() => UiScreen(b), move);
            Drive.Hover(b.gameObject);
            yield return Drive.Wait(dwell);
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
            yield return Drive.Wait(0.25f);
            Note("SCRIPTED click portrait " + what);
            yield return Drive.Click(btn);
        }

        static IEnumerator HoverAvatar(int playerId, float dwell, string what)
        {
            PlayerAvatar av;
            if (!Avatars.TryGetValue(playerId, out av)) yield break;
            var btn = av.Root.GetComponentsInChildren<Button>(true).FirstOrDefault();
            if (btn == null) yield break;
            yield return MoveTo(() => UiScreen(btn), 0.5f);
            Drive.Hover(btn.gameObject);
            Note("SCRIPTED hover portrait " + what + ": " + Buttons());
            yield return Drive.Wait(dwell);
        }

        static CardWidget Live(int id) { CardWidget w; return B != null && Widgets.TryGetValue(id, out w) && w != null ? w : null; }
        static string Name(CardWidget w) => w?.Data?.Value<string>("name") ?? "?";
        static CardWidget Mine(JObject st, string name, string zone = "Battlefield") =>
            Zone(Me(st), zone).Where(c => c.Value<string>("name") == name).Select(c => Live(c.Value<int>("id"))).FirstOrDefault(w => w != null);
        static CardWidget Theirs(JObject st, string name) =>
            Opps(st).SelectMany(p => Zone(p, "Battlefield")).Where(c => c.Value<string>("name") == name).Select(c => Live(c.Value<int>("id"))).FirstOrDefault(w => w != null);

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
            Note("SCRIPTED pick up " + Name(w) + " #" + w.Id);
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

        static Vector2 TableMiddle() => new Vector2(Screen.width * 0.47f, Screen.height * 0.52f);

        static IEnumerator Park()
        {
            Drive.Unhover();
            yield return MoveTo(() => new Vector2(Screen.width * 0.80f, Screen.height * 0.62f), 0.4f);
            yield return Drive.Wait(0.5f);
        }

        // ---------------------------------------------------------------- the OS cursor

        [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
        struct POINT { public int X, Y; }
        static bool osOn;
        static POINT osHome;
        static Vector2 a0, m0;
        static float sx, sy;

        /// <summary>Hands the game to the Windows cursor: Unity's own input module reads it. False when Unity does not
        /// follow it (another window in front): then the route runs SCRIPTED and says so.</summary>
        static IEnumerator OsBegin(Action<bool> ok)
        {
            if (Step911Review.Only != null && !Step911Review.Only.Split(',').Any(r => r == "table" || r == "mouse914")) { ok(false); yield break; }
            GetCursorPos(out osHome);
            var gvType = typeof(Editor).Assembly.GetType("UnityEditor.GameView");
            var gv = gvType != null ? EditorWindow.GetWindow(gvType, false, null, false) : null;
            if (gv == null) { ok(false); yield break; }
            gv.Focus();
            Drive.Unhover();
            Drive.InputOn(true);
            Pointer.Hide();
            float ppp = EditorGUIUtility.pixelsPerPoint;
            var win = gv.position;
            a0 = new Vector2(win.x + win.width * 0.4f, win.y + win.height * 0.4f) * ppp;
            var a1 = new Vector2(win.x + win.width * 0.6f, win.y + win.height * 0.6f) * ppp;
            SetCursorPos((int)a0.x, (int)a0.y);
            yield return Drive.Wait(0.3f);
            m0 = Input.mousePosition;
            SetCursorPos((int)a1.x, (int)a1.y);
            yield return Drive.Wait(0.3f);
            Vector2 m1 = Input.mousePosition;
            sx = (m1.x - m0.x) / (a1.x - a0.x);
            sy = (m1.y - m0.y) / (a1.y - a0.y);
            Note("OS-CURSOR: map " + a0 + " -> " + m0 + ", " + a1 + " -> " + m1 + " (scale " + sx.ToString("0.000") + ", " + sy.ToString("0.000") + ")");
            osOn = Mathf.Abs(sx) > 0.05f && Mathf.Abs(sy) > 0.05f;
            if (!osOn) { Note("OS-CURSOR: Unity did not follow the Windows cursor; this part runs SCRIPTED"); OsRelease(); }
            ok(osOn);
        }

        /// <summary>The Windows cursor back where it was, its button up, and the game back to the scripted pointer.</summary>
        static void OsRelease()
        {
            if (osOn || osHome.X != 0 || osHome.Y != 0) SetCursorPos(osHome.X, osHome.Y);
            osOn = false;
            Drive.InputOn(false);
            Pointer.Show();
        }

        static Vector2 OsAt(Vector2 unityScreen) => new Vector2(a0.x + (unityScreen.x - m0.x) / sx, a0.y + (unityScreen.y - m0.y) / sy);

        /// <summary>Moves the Windows cursor to a point of the game's screen in steps, one a frame.</summary>
        static IEnumerator OsMove(Func<Vector2> unityScreen, float seconds, string what)
        {
            POINT cur;
            GetCursorPos(out cur);
            Vector2 from = new Vector2(cur.X, cur.Y);
            float s0 = Time.unscaledTime;
            while (true)
            {
                float k = seconds <= 0 ? 1f : Mathf.Clamp01((Time.unscaledTime - s0) / seconds);
                float e = k * k * (3f - 2f * k);
                var p = Vector2.Lerp(from, OsAt(unityScreen()), e);
                SetCursorPos((int)p.x, (int)p.y);
                if (k >= 1f) break;
                yield return null;
            }
            yield return null;
            if (what != null) Note("OS-CURSOR move to " + what + " (Unity mouse " + Input.mousePosition + ")");
        }

        /// <summary>The screen point (Unity's) of the top edge of the hand: above it a carried card is over the table.</summary>
        static float HandEdgeY()
        {
            var lt = Drive.Get(B, "L");
            float handTop = (float)lt.GetType().GetField("HandTop").GetValue(lt);
            return TableView.ToScreen(new Vector2(0, handTop)).y / 1080f * Screen.height + Screen.height / 2f;
        }

        // ---------------------------------------------------------------- fixtures

        static string Many(string card, int n) => string.Join(";", Enumerable.Repeat(card, n));

        /// <summary>Lays the table out from Forge's game-state text (sandbox test hook) and waits for the new state.</summary>
        static IEnumerator Fixture(string name, string text)
        {
            // only at a quiet moment: our priority with nothing on the stack and no choice open (a fixture applied in the
            // middle of a choice re-asks that choice about the new table)
            int wantYou = FixtureLife(text, "humanlife"), wantAi = FixtureLife(text, "ailife");
            for (int attempt = 1; attempt <= 3; attempt++)
            {
                // a quiet moment that lasts: right after a pass the last state can still read "our priority" for a moment,
                // and the engine refuses a fixture sent then
                Func<JObject, bool> quiet = s => s != null && Priority(s) && OkOn(s) && Stack(s).Count == 0 && ModeNow == "None" && !DecisionOpen && Phase(s) != "";
                for (int tries = 0; tries < 10; tries++)
                {
                    yield return PassUntil(quiet, 40f, "a quiet moment for the fixture");
                    var held = St;
                    yield return Drive.Wait(0.7f);
                    if (St == held && quiet(St)) break;
                }
                var st0 = St;
                Note("FIXTURE " + name + (attempt > 1 ? " (attempt " + attempt + ")" : "") + " (Forge game-state text, applied by the sandbox engine's test hook):\n    " + text.Trim().Replace("\n", "\n    "));
                var engine = Drive.Get(B, "engine");
                Drive.Call(engine, "Send", (object)new { type = "debug_state", text });
                yield return Drive.Until(() => St != st0, 8f, "the fixture's state");
                yield return Drive.Wait(2.2f);
                LogState();
                Note("after the fixture: " + Describe(St) + "\n    field: " + Field(St));
                string Lives(JObject s) => s == null ? "" : string.Join(",", Players(s).OfType<JObject>().Select(p => p.Value<int?>("life") + "/" + p.Value<bool?>("hasLost")));
                bool took = St != null && (((wantYou < 0 || Me(St)?.Value<int?>("life") == wantYou)
                                            && (wantAi < 0 || Opps(St).OfType<JObject>().Any(p => p.Value<int?>("life") == wantAi)))
                                           || (wantYou >= 0 && Lives(St) != Lives(st0)) || B == null);
                if (took) yield break;
                Note("the fixture did not take (the lives are not the fixture's); trying again at the next quiet moment");
            }
        }

        static int FixtureLife(string text, string key)
        {
            foreach (var line in text.Split('\n'))
                if (line.StartsWith(key + "=") && int.TryParse(line.Substring(key.Length + 1).Trim(), out int v)) return v;
            return -1;
        }

        static string Base(int turn, string active, string phase, int youLife, int aiLife) =>
            "turn=" + turn + "\nactiveplayer=" + active + "\nactivephase=" + phase + "\nremovesummoningsickness=true\nhumanlife=" + youLife + "\nailife=" + aiLife +
            "\nhumanlibrary=" + Many("Mountain", 24) + "\nailibrary=" + Many("Forest", 24) + "\n";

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
            var rs = Ranked.State(Ranked.Constructed);
            rs.Placed = true;
            rs.Bp = 4 * Ranked.BpPerTier + 30;
            Profile.Save();
            Note("FIXTURE ranked: Constructed placed with " + rs.Bp + " BP (Silver Tier 4, 30 BP: a loss can take BP away)");
            yield return Drive.Wait(1f);
            var cmd = new List<string> { "Commander", "1 Neheb, the Worthy", "", "Deck" };
            cmd.AddRange(CommanderOnes.Select(n => "1 " + n));
            cmd.Add((99 - CommanderOnes.Length) + " Mountain");
            foreach (var d in new[]
            {
                new { Name = "Review Red", Kind = "constructed", Format = "Freeform", Lines = Red },
                new { Name = "Review Blue", Kind = "constructed", Format = "Freeform", Lines = Blue },
                new { Name = "Review Neheb", Kind = "commander", Format = (string)null, Lines = cmd.ToArray() },
            })
            {
                string id = null;
                yield return Drive.NewDeckSaved(d.Name, d.Kind, d.Format, string.Join("\n", d.Lines), x => id = x);
                deckIds[d.Name] = id;
                Note("FIXTURE deck " + d.Name + " -> " + (id ?? "NOT SAVED"));
            }
            yield return Drive.Wait(2f);
            Drive.InputOn(false);
            Pointer.Show();
            Pointer.Position = new Vector2(Screen.width * 0.6f, Screen.height * 0.4f);
        }

        // ---------------------------------------------------------------- starting a game

        static IEnumerator ShowPage(string page)
        {
            var menu = Drive.Menu;
            var pageType = typeof(MainMenu).GetNestedType("Page", BindingFlags.NonPublic);
            Drive.Call(menu, "ShowPage", Enum.Parse(pageType, page));
            yield return Drive.Wait(1.5f);
            Note("menu page " + Drive.Get(menu, "page"));
        }

        static IEnumerator StartFromSetup(string deck, string ladder, bool four, int oppMode, string oppDeck, string aiSkill, string clip, string fromPage = null)
        {
            // nothing of an earlier game left open (a result still on its way, a board not yet gone)
            yield return Drive.Wait(2f);
            yield return Tidy("before " + deck);
            var menu = Drive.Menu;
            try { Drive.Call(menu, "CloseOverlay"); } catch (Exception) { }
            yield return Drive.Wait(1f);
            if (fromPage != null) yield return ShowPage(fromPage);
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
                 ", AI skill " + (aiSkill ?? "unchanged") + ", from page " + Drive.Get(menu, "page") + " (set as the Play menu would)");
            Drive.Call(menu, "OpenBattleSetup");
            yield return Drive.Wait(2.5f);
            if (clip != null) yield return Begin(clip);
            Button start = null;
            foreach (var b in Object.FindObjectsByType<Button>(FindObjectsInactive.Exclude)) if (b.name == "Start") start = b;
            Check(start != null && start.interactable, "battle setup offers Start for " + deck);
            yield return Drive.Wait(1.0f);
            yield return ClickUi(start, "Start", 0.7f, 0.4f);
            float until = Time.realtimeSinceStartup + 150f;
            while (B == null && Time.realtimeSinceStartup < until) yield return null;
            Check(B != null, "the game began after Start (" + (Time.realtimeSinceStartup - (until - 150f)).ToString("0.0") + " s)");
            Note("game_started");
        }

        static bool WhoStarts(JObject st) => Message(st).IndexOf("Who would you like to start", StringComparison.OrdinalIgnoreCase) >= 0
                                             || Message(st).IndexOf("won the coin toss", StringComparison.OrdinalIgnoreCase) >= 0;

        static Button OpeningButton(string name) => Opening?.Root != null ? Find<Button>(Opening.Root, name) : null;

        /// <summary>Through the coin toss and the opening hand to our first priority, keeping 7 (or as asked).</summary>
        static IEnumerator ToFirstPriority(bool weGoFirst = true)
        {
            float until = Time.realtimeSinceStartup + 120f;
            JObject seen = null;
            while (Time.realtimeSinceStartup < until)
            {
                var st = St;
                LogState();
                if (st != null && Phase(st) != "" && Priority(st) && OkOn(st) && !OpeningShown && !DecisionOpen) yield break;
                if (st != null && st != seen)
                {
                    if (DecisionOpen) { seen = st; yield return Drive.Wait(0.8f); AnswerOpen(weGoFirst); continue; }
                    if (WhoStarts(st)) { seen = st; yield return Drive.Wait(0.6f); yield return ClickAvatar(weGoFirst ? You : Opps(st)[0].Value<int>("id"), weGoFirst ? "ours (we go first)" : "the AI's (it goes first)"); continue; }
                    if (OpeningShown && OpeningButton("Keep") != null && OpeningButton("Keep").interactable) { seen = st; yield return Drive.Wait(0.8f); yield return ClickUi(OpeningButton("Keep"), "Keep", 0.4f, 0.2f); continue; }
                    if (Priority(st) && OkOn(st) && !OurTurn(st)) { seen = st; yield return ClickUi(Btn("okButton"), "pass (the AI's turn)", 0.3f, 0.1f, st); continue; }
                }
                yield return null;
            }
            Note("no first priority within two minutes: " + (St != null ? Describe(St) : "no state"));
        }

        /// <summary>Waits for our priority (any phase): passes nothing; answers engine questions with Auto.</summary>
        static IEnumerator UntilOurPriority(float seconds, Func<JObject, bool> also = null)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until)
            {
                var st = St;
                LogState();
                if (st != null && Priority(st) && OkOn(st) && ModeNow == "None" && !DecisionOpen && (also == null || also(st))) yield break;
                if (DecisionOpen) { yield return Drive.Wait(0.6f); Drive.Call(Decisions, "SendAuto"); Note("engine question answered with Auto"); }
                yield return null;
            }
        }

        static IEnumerator Pass(string why)
        {
            var st = St;
            yield return ClickUi(Btn("okButton"), why, 0.35f, 0.15f, st);
            yield return Drive.Until(() => St != st || B == null, 6f);
        }

        /// <summary>Passes priority until the condition holds (or time runs out), answering questions with the defaults.</summary>
        static IEnumerator PassUntil(Func<JObject, bool> done, float seconds, string what) { return PassUntil(done, seconds, what, false); }

        static IEnumerator PassUntil(Func<JObject, bool> done, float seconds, string what, bool attackAll)
        {
            float until = Time.realtimeSinceStartup + seconds;
            JObject seen = null;
            while (Time.realtimeSinceStartup < until && ResultScreen() == null)
            {
                var st = St;
                LogState();
                if (st == null) { yield return null; continue; }
                if (done(st)) yield break;
                if (st != seen)
                {
                    if (DecisionOpen) { seen = st; yield return Drive.Wait(0.6f); Drive.Call(Decisions, "SendAuto"); Note("engine question answered with Auto"); continue; }
                    if (ModeNow == "Block") { seen = st; yield return ClickUi(Btn("bottomPill"), "no blocks", 0.35f, 0.15f, st); continue; }
                    if (ModeNow == "Attack" && attackAll)
                    {
                        seen = st;
                        foreach (var c in Zone(Me(st), "Battlefield").Where(c => c.Value<bool?>("isCreature") == true && c.Value<bool?>("actionable") == true && c.Value<bool?>("attacking") != true))
                        { var w = Live(c.Value<int>("id")); if (w != null) { yield return ClickCard(w, 0.3f, 0.1f); yield return Drive.Wait(0.2f); } }
                        yield return Drive.Wait(0.3f);
                        yield return ClickUi(Btn("bottomPill"), "confirm attackers", 0.35f, 0.15f);
                        continue;
                    }
                    if (ModeNow == "Attack") { seen = st; yield return ClickUi(Btn("topPill"), ButtonText(Btn("topPill")), 0.35f, 0.15f, st); continue; }
                    // an attack question the table doesn't show as one (left over from a fixture): its OK answers it
                    if (ModeNow == "None" && Message(st).StartsWith("Select creatures to attack") && OkOn(st))
                    { seen = st; yield return ClickUi(Btn("okButton"), "OK (no attackers)", 0.35f, 0.15f, st); continue; }
                    if (Priority(st) && OkOn(st)) { seen = st; yield return ClickUi(Btn("okButton"), "pass", 0.3f, 0.12f, st); continue; }
                    if (OkOn(st) && OkLabel(st) == "Auto") { seen = st; yield return ClickUi(Btn("okButton"), "pay automatically", 0.3f, 0.12f, st); continue; }
                }
                yield return null;
            }
            Note(what + ": stopped waiting (" + (St != null ? Describe(St) : "no state") + ")");
        }

        // ================================================================== route A: the opening hand

        public static IEnumerator OpeningGame()
        {
            Note("=== A: the opening hand (Bot Match, Review Red against Review Blue, Easy). We let the AI go first, inspect, redraw twice, double-click Keep, choose the bottom cards");
            yield return StartFromSetup("Review Red", null, false, 2, "Review Blue", "apprentice", "Step-9.11-A-Opening");
            // the coin toss: the AI goes first (we go second)
            float until = Time.realtimeSinceStartup + 120f;
            while (Time.realtimeSinceStartup < until && !OpeningShown)
            {
                var st = St;
                LogState();
                if (st != null && WhoStarts(st)) { yield return Drive.Wait(1.0f); yield return ClickAvatar(Opps(st)[0].Value<int>("id"), "the AI's: it goes first"); yield return Drive.Until(() => St != st, 6f); }
                else if (st != null && DecisionOpen) { yield return Drive.Wait(0.8f); Drive.Call(Decisions, "SendAuto"); }
                yield return null;
            }
            Check(OpeningShown, "A: the opening hand shows centred over the dimmed table");
            yield return Drive.Wait(1.2f);
            var s = St;
            var hand = Zone(Me(s), "Hand");
            Note("A: hand " + string.Join(", ", hand.Select(c => "#" + c.Value<int>("id") + " " + c.Value<string>("name") + " {" + c.Value<string>("manaCost") + "}")) + ", library " + Lib(Me(s)) + "; " + Buttons());
            Check(OpeningText().Contains("goes first") && !OpeningText().StartsWith("You go first"), "A: going second: the heading names the AI as first (\"" + OpeningText() + "\")");
            Check(hand.Count == 7 && OpeningButton("Keep") != null && ButtonText(OpeningButton("Keep")).Contains("7"), "A: seven cards and Keep 7 (" + ButtonText(OpeningButton("Keep")) + ")");
            yield return Both("A-opening-keep7");
            // inspection: three cards held up in turn
            var cards = Opening.Root.GetComponentsInChildren<Image>(true).Where(i => i.name == "Face").ToList();
            foreach (var face in cards.Take(3))
            {
                yield return MoveTo(() => UiScreen(face), 0.35f);
                Drive.Hover(face.gameObject);
                yield return Drive.Wait(0.7f);
            }
            yield return Snap("A-opening-inspect");
            Drive.Unhover();
            yield return Drive.Wait(0.4f);
            // a paid redraw: seven new cards and Keep 6
            var before = St;
            yield return ClickUi(OpeningButton("Mulligan"), "Mulligan", 0.5f, 0.3f);
            yield return Drive.Until(() => St != before && OpeningButton("Keep") != null && OpeningButton("Keep").interactable, 10f, "the redraw");
            yield return Drive.Wait(1.2f);
            s = St;
            hand = Zone(Me(s), "Hand");
            Note("A: after the first redraw: " + string.Join(", ", hand.Select(c => "#" + c.Value<int>("id") + " " + c.Value<string>("name"))) + ", library " + Lib(Me(s)) + ", keepBottom " + Prompt(s)?.Value<int?>("keepBottom") + "; " + Buttons());
            Check(hand.Count == 7, "A: a paid redraw shows seven new cards (" + hand.Count + ")");
            Check(ButtonText(OpeningButton("Keep")).Contains("6"), "A: the button says Keep 6 (" + ButtonText(OpeningButton("Keep")) + ")");
            yield return Both("A-opening-keep6");
            // another redraw before keeping: no selection asked first
            before = St;
            yield return ClickUi(OpeningButton("Mulligan"), "Mulligan again", 0.5f, 0.3f);
            yield return Drive.Until(() => St != before && OpeningButton("Keep") != null && OpeningButton("Keep").interactable, 10f, "the second redraw");
            yield return Drive.Wait(1.2f);
            s = St;
            hand = Zone(Me(s), "Hand");
            Check(hand.Count == 7 && ButtonText(OpeningButton("Keep")).Contains("5"), "A: a second redraw: seven cards again and Keep 5, nothing chosen first (" + hand.Count + ", " + ButtonText(OpeningButton("Keep")) + ")");
            yield return Snap("A-opening-keep5");
            // a quick double click on Keep: one keep only
            var keep = OpeningButton("Keep");
            yield return MoveTo(() => UiScreen(keep), 0.5f);
            Drive.Hover(keep.gameObject);
            yield return Drive.Wait(0.3f);
            Note("SCRIPTED double click Keep (two pointer clicks 40 ms apart, each as Unity's input module sends it)");
            var dc = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left, position = Pointer.Position, clickCount = 1 };
            ExecuteEvents.Execute(keep.gameObject, dc, ExecuteEvents.pointerClickHandler);
            yield return Drive.Wait(0.04f);
            dc.clickCount = 2;
            ExecuteEvents.Execute(keep.gameObject, dc, ExecuteEvents.pointerClickHandler);
            yield return Drive.Until(() => St != null && Message(St).StartsWith("Return"), 8f, "the bottom choice");
            yield return Drive.Wait(1.0f);
            s = St;
            Note("A: after Keep: " + Describe(s) + "  ||  " + Buttons());
            Check(Message(s).StartsWith("Return 2"), "A: only after Keep: choose 2 cards for the bottom (\"" + Message(s).Split('\n')[0] + "\")");
            Check(OpeningButton("Confirm") != null && !OpeningButton("Confirm").interactable, "A: Confirm is off until two cards are chosen");
            yield return Both("A-opening-bottom-none");
            // choose two, take one back, choose another
            var faces = Opening.Root.GetComponentsInChildren<Button>(true).Where(b => b.name == "Face").ToList();
            if (faces.Count >= 3)
            {
                foreach (var f in new[] { faces[faces.Count - 1], faces[faces.Count - 2], faces[faces.Count - 2], faces[0] })
                {
                    var stx = St;
                    yield return ClickUi(f, "a card for the bottom", 0.4f, 0.2f);
                    yield return Drive.Until(() => St != stx, 4f);
                    yield return Drive.Wait(0.5f);
                    Note("chosen now: " + Buttons());
                }
            }
            s = St;
            var chosen = Zone(Me(s), "Hand").Where(c => c.Value<bool?>("chosen") == true).Select(c => "#" + c.Value<int>("id") + " " + c.Value<string>("name")).ToList();
            Check(chosen.Count == 2 && OkOn(s) && OpeningButton("Confirm") != null && OpeningButton("Confirm").interactable,
                  "A: two cards chosen (" + string.Join(", ", chosen) + "), Confirm 2 cards on");
            yield return Both("A-opening-bottom-chosen");
            yield return ClickUi(OpeningButton("Confirm"), "Confirm", 0.5f, 0.3f);
            // waiting for the other player, then the first turn (the AI's): our hand and library before any draw
            yield return Drive.Until(() => St != null && Phase(St) != "", 30f, "the first turn");
            s = St;
            Note("A: the first turn begins: " + Describe(s) + "; our hand " + Zone(Me(s), "Hand").Count + ", library " + Lib(Me(s)));
            Check(Zone(Me(s), "Hand").Count == 5 && Lib(Me(s)) == 55, "A: two redraws, two to the bottom: 5 in hand, 55 in the library before any draw (" + Zone(Me(s), "Hand").Count + ", " + Lib(Me(s)) + ")");
            Check(!OpeningShown, "A: the opening hand leaves with the first turn");
            yield return Drive.Wait(2.0f);
            yield return End();
            // the game has done its job
            if (B != null) { Note("conceding the opening game"); Drive.Call(B, "Concede"); }
            yield return Drive.Until(() => ResultScreen() != null, 15f);
            var back = Find<Button>(ResultScreen(), "Back");
            if (back != null) yield return ClickUi(back, "Back to menu");
            yield return Drive.Wait(2f);
        }

        /// <summary>A keep with one card owed: Keep 6, one to the bottom: 6 in hand and 54 in the library.</summary>
        static IEnumerator OneMulligan(string label)
        {
            float until = Time.realtimeSinceStartup + 120f;
            while (Time.realtimeSinceStartup < until && !OpeningShown)
            {
                var st = St;
                LogState();
                if (st != null && DecisionOpen) { yield return Drive.Wait(0.6f); AnswerOpen(true); }
                else if (st != null && WhoStarts(st)) { yield return Drive.Wait(0.6f); yield return ClickAvatar(You, "ours (we go first)"); yield return Drive.Until(() => St != st, 6f); }
                yield return null;
            }
            yield return Drive.Wait(1.0f);
            var before = St;
            yield return ClickUi(OpeningButton("Mulligan"), "Mulligan", 0.4f, 0.2f);
            yield return Drive.Until(() => St != before && OpeningButton("Keep") != null && OpeningButton("Keep").interactable, 10f, "the redraw");
            yield return Drive.Wait(0.8f);
            Check(Zone(Me(St), "Hand").Count == 7 && ButtonText(OpeningButton("Keep")).Contains("6"), label + ": one paid redraw: seven cards and Keep 6");
            yield return ClickUi(OpeningButton("Keep"), "Keep 6", 0.4f, 0.2f);
            yield return Drive.Until(() => St != null && Message(St).StartsWith("Return"), 8f, "the bottom choice");
            yield return Drive.Wait(0.8f);
            var face = Opening.Root.GetComponentsInChildren<Button>(true).LastOrDefault(b => b.name == "Face");
            var s0 = St;
            yield return ClickUi(face, "a card for the bottom", 0.4f, 0.2f);
            yield return Drive.Until(() => St != s0, 4f);
            yield return Drive.Wait(0.4f);
            yield return Snap(label + "-bottom-chosen");
            yield return ClickUi(OpeningButton("Confirm"), "Confirm 1 card", 0.4f, 0.2f);
            yield return Drive.Until(() => St != null && Phase(St) != "", 30f, "the first turn");
            var s = St;
            Check(Zone(Me(s), "Hand").Count == 6 && Lib(Me(s)) == 54, label + ": one return: 6 in hand and 54 in the library before any draw (" + Zone(Me(s), "Hand").Count + ", " + Lib(Me(s)) + ")");
        }

        // ================================================================== the table game: routes B, C, D (visual)

        public static IEnumerator TableGame()
        {
            Note("=== B, C, D: a Bot Match (Review Red against Review Blue, Easy) laid out by fixtures");
            yield return StartFromSetup("Review Red", null, false, 2, "Review Blue", "apprentice", null);
            yield return ToFirstPriority(true);
            yield return LandRoute();
            yield return CastRoute();
            yield return OpposingRoute();
            yield return BlockRoute();
        }

        // ---- B: land play and its sounds

        static IEnumerator LandRoute()
        {
            Note("=== B: land play");
            yield return Fixture("B land", Base(3, "human", "MAIN1", 20, 20) +
                "humanhand=Mountain;Mountain;Lightning Strike;Raging Goblin\nhumanbattlefield=Mountain;Mountain\nhumanlandsplayed=0\naibattlefield=Forest;Forest\n");
            yield return UntilOurPriority(8f);
            yield return Begin("Step-9.11-B-Land");
            yield return Drive.Wait(0.8f);
            var st = St;
            var land = Mine(st, "Mountain", "Hand");
            var spell = Mine(st, "Lightning Strike", "Hand");
            bool os = false;
            yield return OsBegin(x => os = x);
            Info("B: input " + (os ? "OS-CURSOR (the Windows cursor and button, read by Unity's input module)" : "SCRIPTED (Unity did not follow the Windows cursor)"));
            float edge = HandEdgeY();
            Note("B: the hand's top edge at screen y " + edge.ToString("0") + " (" + Screen.height + " high)");
            int mark = MarkCues();
            // OS-CURSOR hover only: the Windows cursor is moved onto the Mountain and read by the game (no button is
            // ever pressed with it: another window may lie over the game's, and a click would land there)
            if (os && land != null)
            {
                int probe = land.Id;
                yield return OsMove(() => HandCardScreen(Live(probe) ?? land) + new Vector2(-260, 30), 0.4f, "beside the hand");
                yield return Drive.Wait(0.5f);
                mark = MarkCues();
                yield return OsMove(() => HandCardScreen(Live(probe) ?? land), 0.6f, "the Mountain (hover)");
                yield return Drive.Wait(1.0f);
                int hovered = (int)Drive.Get(B, "hoverCard");
                var hc = CuesSince(mark);
                Info("B: OS-CURSOR hover on the Mountain: the board's hovered card #" + hovered + " (Mountain #" + probe + "), cues " + string.Join(", ", hc));
                Check(hovered == probe && Count(hc, "Hand/FocusA") + Count(hc, "Hand/FocusB") + Count(hc, "Hand/FocusC") == 1,
                      "B: OS-CURSOR live hover: the game sees the cursor on the Mountain and plays one focus sound");
                yield return Snap("B-land-hover");
                yield return StillWritten();
                yield return OsMove(() => HandCardScreen(Live(probe) ?? land) + new Vector2(0, 220), 0.4f, "off the hand");
                yield return Drive.Wait(0.4f);
                OsRelease();
            }
            else Untested("B: OS-CURSOR live hover (the game did not follow the Windows cursor)");
            // the drag itself: SCRIPTED pointer events (down, begin drag, a drag event every frame, end drag, up)
            {
                var w = Mine(St, "Mountain", "Hand");
                int lid = w.Id;
                Vector2 homePt = CardScreen(w);
                yield return MoveTo(() => HandCardScreen(Live(lid) ?? w), 0.4f);
                Drive.Hover(w.gameObject);
                yield return Drive.Wait(0.6f);
                int lift = MarkCues();
                Vector2 from = Pointer.Position;
                var ped = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left, position = from, pressPosition = from, clickCount = 1 };
                ExecuteEvents.Execute(w.gameObject, ped, ExecuteEvents.pointerDownHandler);
                yield return Drive.Wait(0.06f);
                ExecuteEvents.Execute(w.gameObject, ped, ExecuteEvents.beginDragHandler);
                Note("SCRIPTED pick up the Mountain");
                float x = from.x;
                yield return Carry(w, ped, Pointer.Position, () => new Vector2(x, edge - 30), 0.6f);
                Note("SCRIPTED paused just below the hand's edge");
                yield return Drive.Wait(0.7f);
                Info("B: picked up, paused below the edge: cues " + string.Join(", ", CuesSince(lift)));
                yield return Carry(w, ped, Pointer.Position, () => new Vector2(x, edge + 70), 0.35f);
                Note("SCRIPTED across the edge (over the table)");
                yield return Drive.Wait(0.6f);
                yield return Snap("B-land-crossed");
                yield return Carry(w, ped, Pointer.Position, () => new Vector2(x, edge - 40), 0.35f);
                Note("SCRIPTED back below the edge");
                yield return Drive.Wait(0.4f);
                yield return Carry(w, ped, Pointer.Position, () => new Vector2(x + 6, edge + 5), 0.12f);
                yield return Carry(w, ped, Pointer.Position, () => new Vector2(x + 6, edge - 5), 0.12f);
                yield return Carry(w, ped, Pointer.Position, () => new Vector2(x + 6, edge + 5), 0.12f);
                Note("SCRIPTED jitter on the edge");
                yield return Carry(w, ped, Pointer.Position, () => new Vector2(x, edge + 80), 0.35f);
                Note("SCRIPTED across the edge again");
                yield return Drive.Wait(0.5f);
                yield return Carry(w, ped, Pointer.Position, () => homePt, 0.6f);
                ped.pointerCurrentRaycast = new RaycastResult { gameObject = null };
                ExecuteEvents.Execute(w.gameObject, ped, ExecuteEvents.endDragHandler);
                ExecuteEvents.Execute(w.gameObject, ped, ExecuteEvents.pointerUpHandler);
                Note("SCRIPTED release in the hand (cancel)");
                Drive.Unhover();
                yield return Drive.Wait(1.6f);
                var cc = CuesSince(lift);
                Info("B: cancelled land drag: cues " + string.Join(", ", cc));
                Check(Count(cc, "Land/LandPickup") == 1 && Count(cc, "Land/LandCross") == 1 && Count(cc, "Hand/Return") == 1
                      && Count(cc, "Land/MountainShort") == 0 && Count(cc, "Land/MountainA") == 0 && Count(cc, "Land/DragA") == 0,
                      "B: SCRIPTED cancel: one pickup, one swish at the first crossing (none on retreat, jitter or recross), one return, no landing");
                Check(Zone(Me(St), "Hand").Count(c => c.Value<string>("name") == "Mountain") == 2, "B: the cancelled Mountain is back in the hand");
                // a fast successful play
                int fast = MarkCues();
                yield return Drag(Mine(St, "Mountain", "Hand"), TableMiddle, 0.22f);
                yield return Drive.Wait(2.0f);
                var pc = CuesSince(fast);
                Info("B: fast land play: cues " + string.Join(", ", pc));
                Check(Count(pc, "Land/LandPickup") == 1 && Count(pc, "Land/LandCross") == 1 && Count(pc, "Land/MountainShort") == 1
                      && Zone(Me(St), "Battlefield").Count(c => c.Value<string>("name") == "Mountain") == 3,
                      "B: SCRIPTED fast play: one pickup, one swish, one short Mountain landing once the land is on the battlefield");
                yield return Snap("B-land-played");
                // a refused drag: the second land this turn can't be played
                int refused = MarkCues();
                var second = Mine(St, "Mountain", "Hand");
                if (second != null)
                {
                    yield return Drag(second, TableMiddle, 0.5f, null, 0.3f, null, 0.4f);
                    yield return Drive.Wait(1.4f);
                    var rc = CuesSince(refused);
                    Info("B: refused land drag: cues " + string.Join(", ", rc));
                    Check(Count(rc, "Land/LandCross") == 0 && Count(rc, "Land/MountainShort") == 0 && Count(rc, "Hand/Return") == 1,
                          "B: SCRIPTED refused drag (no second land this turn): no swish, no landing, one return");
                    yield return Snap("B-land-refused");
                }
                // a spell lifted and put back: its own lift sound, untouched
                int sp = MarkCues();
                var sw = Mine(St, "Lightning Strike", "Hand");
                if (sw != null)
                {
                    Vector2 spHome = CardScreen(sw);
                    yield return Drag(sw, () => new Vector2(spHome.x, edge + 90), 0.5f, null, 0.2f, () => spHome, 0.3f);
                    yield return Drive.Wait(1.2f);
                    var sc = CuesSince(sp);
                    Info("B: spell lift: cues " + string.Join(", ", sc));
                    Check(Count(sc, "Hand/Lift") == 1 && Count(sc, "Land/LandCross") == 0 && Count(sc, "Land/LandPickup") == 0 && Count(sc, "Hand/Return") == 1,
                          "B: SCRIPTED spell lift keeps Hand/Lift and its return, no land sounds");
                }
            }
            // a direct play: a click on a land in hand, no drag (a new turn's land)
            yield return End();
            yield return Fixture("B direct play", Base(4, "human", "MAIN1", 20, 20) + "humanhand=Mountain;Lightning Strike\nhumanbattlefield=Mountain;Mountain\nhumanlandsplayed=0\naibattlefield=Forest\n");
            yield return UntilOurPriority(8f);
            yield return Begin("Step-9.11-B-DirectPlay");
            int direct = MarkCues();
            yield return ClickCard(Mine(St, "Mountain", "Hand"), 0.5f, 0.3f);
            yield return Drive.Wait(2.0f);
            var dc = CuesSince(direct);
            Info("B: direct play (a click): cues " + string.Join(", ", dc));
            Check(Count(dc, "Land/LandCross") == 0 && Count(dc, "Land/MountainShort") == 1, "B: SCRIPTED direct play: no swish, one landing");
            // muted: the same landing makes no sound in the recorded track (the listener's volume)
            Settings.SoundVolume = 0;
            Settings.Apply();
            Note("sound set to " + Settings.SoundNames[Settings.SoundVolume] + " (listener volume " + AudioListener.volume + ")");
            yield return End();
            yield return Fixture("B muted", Base(5, "human", "MAIN1", 20, 20) + "humanhand=Mountain\nhumanbattlefield=Mountain\nhumanlandsplayed=0\naibattlefield=Forest\n");
            yield return UntilOurPriority(8f);
            yield return Begin("Step-9.11-B-Muted");
            yield return Drag(Mine(St, "Mountain", "Hand"), TableMiddle, 0.3f);
            yield return Drive.Wait(2.0f);
            yield return End();
            Settings.SoundVolume = Settings.SoundNames.Length - 1;
            Settings.Apply();
            Info("B: the muted land play's track summary is in Step-9.11-B-Muted.txt (expected silent)");
        }

        // ---- C: one-click target, Cancel, payment, Prowess over Bolt, the stack panel, Pass priority, divided targets

        static IEnumerator CastRoute()
        {
            Note("=== C: casting and the stack");
            yield return Fixture("C cast", Base(5, "human", "MAIN1", 20, 20) +
                "humanhand=Lightning Bolt;Forked Bolt\nhumanbattlefield=" + Many("Mountain", 4) + ";Monastery Swiftspear\naibattlefield=Llanowar Elves;Forest;Forest\n");
            yield return UntilOurPriority(8f);
            yield return Begin("Step-9.11-C-Cast");
            yield return Drive.Wait(0.8f);
            var st = St;
            var bolt = Mine(st, "Lightning Bolt", "Hand");
            var elves = Theirs(st, "Llanowar Elves");
            var mountain = Mine(st, "Mountain");
            int aiId = Opps(st)[0].Value<int>("id");
            // Bolt onto the table: the target prompt
            yield return Drag(bolt, TableMiddle, 0.7f, null, 0.4f);
            yield return Drive.Until(() => ModeNow == "Target", 6f, "the target prompt");
            yield return Drive.Wait(0.9f);
            var tp = St;
            Note("C: target prompt: " + Describe(tp) + "  ||  " + Buttons());
            Check(Prompt(tp)?.Value<int?>("selectMin") == 1 && Prompt(tp)?.Value<int?>("selectMax") == 1, "C: the engine's limits for Bolt are 1 to 1 (a one-click choice)");
            Check(Buttons().Contains("hint \"CLICK TO CHOOSE") && !Buttons().Contains("Submit"), "C: no Submit 0; the click-to-choose hint stands in its place");
            Check(Buttons().Contains("help \"Choose a target"), "C: \"Choose a target\" with the restriction in the help box by the controls");
            var banner = Drive.Get(B, "banner") as RectTransform;
            Check(banner == null || !banner.gameObject.activeInHierarchy, "C: nothing across the middle of the table");
            var dropped = Live(bolt.Id);
            Check(dropped == null || dropped.Hidden, "C: the spell's own dropped card is hidden: one casting preview, on the right");
            yield return Both("C-target-prompt");
            // legal hover, illegal hover, exit, the portrait, then Cancel
            yield return HoverCard(elves, 0.6f, 1.1f, "legal");
            Check(TextOf("hintName").Contains("Llanowar Elves"), "C: hover on a legal creature names it in the hint (\"" + TextOf("hintName") + "\")");
            var preview = Drive.Get(B, "previewPanel") as RectTransform;
            Check(preview != null && preview.gameObject.activeInHierarchy && preview.anchoredPosition.x < CardOverlayX(elves), "C: the target's preview opens on the far side from the spell (left of it)");
            yield return Snap("C-target-hover-legal");
            yield return HoverCard(mountain, 0.6f, 0.9f, "illegal (our Mountain)");
            Check(!TextOf("hintName").Contains("Mountain"), "C: an illegal card is not named (\"" + TextOf("hintName") + "\")");
            Drive.Unhover();
            yield return MoveTo(() => new Vector2(Screen.width * 0.3f, Screen.height * 0.55f), 0.4f);
            yield return Drive.Wait(0.6f);
            Check(TextOf("hintName").Contains("a target"), "C: on exit the hint goes back to \"a target\"");
            yield return HoverAvatar(aiId, 1.0f, "the AI (legal player target)");
            Check(TextOf("hintName").Contains(Opps(St)[0].Value<string>("name")), "C: hover on the AI's portrait names it");
            yield return Snap("C-target-hover-player");
            Drive.Unhover();
            var cs = St;
            yield return ClickUi(Btn("topPill"), "Cancel", 0.6f, 0.3f);
            yield return Drive.Until(() => ModeNow == "None" && St != cs, 6f, "the cancel");
            yield return Drive.Wait(1.2f);
            Check(Zone(Me(St), "Hand").Any(c => c.Value<string>("name") == "Lightning Bolt"), "C: Cancel puts Bolt back in the hand, nothing paid");
            Check(Live(bolt.Id) != null && !Live(bolt.Id).Hidden, "C: the hidden copy shows again in the hand after Cancel");
            // cast again: click the Elves, pay, Prowess above Bolt
            bolt = Mine(St, "Lightning Bolt", "Hand");
            yield return Drag(bolt, TableMiddle, 0.6f, null, 0.2f);
            yield return Drive.Until(() => ModeNow == "Target", 6f, "the target prompt again");
            yield return Drive.Wait(0.6f);
            yield return HoverCard(Theirs(St, "Llanowar Elves"), 0.5f, 0.6f, "legal");
            yield return ClickCard(Theirs(St, "Llanowar Elves"), 0.1f, 0.1f);
            Note("C: after the click: " + Buttons());
            yield return Drive.Until(() => St != null && Stack(St).Count >= 2 && Priority(St) && OkOn(St), 10f, "Prowess above Bolt");
            yield return Drive.Wait(1.2f);
            var two = St;
            Note("C: two on the stack: " + Describe(two) + "  ||  " + Buttons());
            Check(ButtonText(Btn("okButton")).Contains("Pass priority") && TextOf("okSubtitle") == "2 on stack", "C: Pass priority / 2 on stack (\"" + ButtonText(Btn("okButton")) + "\" / \"" + TextOf("okSubtitle") + "\")");
            Check(TextOf("stackTopHead").Contains("RESOLVES NEXT") && TextOf("stackTopKind") == "TRIGGER" && TextOf("stackTopName").Contains("Monastery Swiftspear"),
                  "C: the stack panel: Prowess (Swiftspear's trigger) resolves next, in gold");
            Check(TextOf("stackLowHead").Contains("2 OF 2") && TextOf("stackLowHead").Contains("Lightning Bolt"), "C: the second row names Bolt (2 of 2)");
            var arrowsNow = ArrowsList();
            Info("C: arrows now: " + arrowsNow);
            Check(arrowsNow.Contains("Lightning Bolt  →  Llanowar Elves"), "C: Bolt's arrow from its exposed edge, with the label while Prowess covers it");
            yield return Both("C-prowess-over-bolt");
            // inspect: the top face, then Bolt's exposed edge, then the second row; leave
            var top = StackWidgets[Stack(St)[0].Value<int>("id")];
            yield return HoverCard(top, 0.6f, 1.2f, "the top of the stack");
            yield return Snap("C-stack-hover-top");
            int boltSid = Stack(St).OfType<JObject>().First(i => i.Value<string>("kind") == "spell").Value<int>("id");
            var low = StackWidgets[boltSid];
            yield return MoveTo(() => CardScreen(low) + new Vector2(Screen.height * 0.035f, Screen.height * 0.05f), 0.5f);
            Drive.Hover(low.gameObject);
            yield return Drive.Wait(1.4f);
            Note("C: inspecting Bolt's exposed edge: " + Buttons());
            Check(TextOf("stackLowHead").Contains("INSPECTING") && TextOf("stackLowName").Contains("Lightning Bolt") && TextOf("stackLowText").Contains("Llanowar Elves")
                  && TextOf("stackTopName").Contains("Monastery Swiftspear"), "C: Bolt's exposed edge opens its row in blue with its target; the gold top stays Prowess");
            Check(!ArrowsList().Contains("→"), "C: no duplicate label while the row is open");
            yield return Snap("C-stack-inspect-bolt");
            Drive.Unhover();
            var row = Drive.Get(B, "stackLowerHit") as RectTransform;
            if (row != null)
            {
                yield return MoveTo(() => UiScreen(row), 0.5f);
                Drive.Hover(row.gameObject);
                yield return Drive.Wait(1.0f);
                Check(TextOf("stackLowHead").Contains("INSPECTING"), "C: the second row is reachable on its own (hover opens it)");
                Drive.Unhover();
                yield return Drive.Wait(0.5f);
                Check(!TextOf("stackLowHead").Contains("INSPECTING"), "C: leaving the row closes it");
            }
            Check(St == two && Stack(St).Count == 2, "C: inspecting sent nothing (the stack and state are unchanged)");
            // pass: Prowess resolves, one on stack; pass: Bolt resolves
            yield return Pass("Pass priority (2 on stack)");
            yield return Drive.Until(() => St != null && Stack(St).Count == 1 && Priority(St) && OkOn(St), 8f, "one on the stack");
            yield return Drive.Wait(1.0f);
            Note("C: one left: " + Describe(St) + "  ||  " + Buttons());
            Check(TextOf("okSubtitle") == "1 on stack", "C: after one pass: 1 on stack");
            Check(!ArrowsList().Contains("→") && ArrowsList().Contains("Llanowar Elves"), "C: Bolt is on top now: its arrow full strength, no label");
            yield return Snap("C-bolt-alone");
            yield return Pass("Pass priority (1 on stack)");
            yield return Drive.Until(() => St != null && Stack(St).Count == 0 && Priority(St) && OkOn(St), 8f, "the stack empty");
            yield return Drive.Wait(1.5f);
            Note("C: stack empty: " + Describe(St) + "  ||  " + Buttons());
            Check(!ButtonText(Btn("okButton")).Contains("Pass priority") && TextOf("okSubtitle").StartsWith("To "), "C: the phase destination is back at zero (\"" + TextOf("okSubtitle") + "\")");
            Check(Theirs(St, "Llanowar Elves") == null, "C: the Elves left the battlefield (toward the AI's graveyard)");
            yield return Snap("C-stack-empty");
            // divided targets: Forked Bolt keeps a counted Submit
            var fb = Mine(St, "Forked Bolt", "Hand");
            yield return Drag(fb, TableMiddle, 0.6f, null, 0.3f);
            yield return Drive.Until(() => ModeNow == "Target", 6f, "Forked Bolt's targets");
            yield return Drive.Wait(0.8f);
            Note("C: Forked Bolt prompt: " + Describe(St) + "  ||  " + Buttons());
            Check(Buttons().Contains("Submit") && !Buttons().Contains("CLICK TO CHOOSE"), "C: one or two targets: the counted Submit stays (no hint)");
            yield return ClickAvatar(Opps(St)[0].Value<int>("id"), "the AI as the first target");
            yield return Drive.Wait(0.8f);
            Note("C: one chosen: " + Buttons());
            Check(Buttons().Contains("Submit 1"), "C: Submit 1 after one target");
            yield return Snap("C-divided-submit1");
            yield return ClickUi(Btn("bottomPill"), "Submit 1", 0.4f, 0.2f);
            yield return PassUntil(s => Stack(s).Count == 0 && Priority(s) && OkOn(s), 15f, "Forked Bolt resolves");
            yield return Drive.Wait(1.0f);
            yield return End();
        }

        static float CardOverlayX(CardWidget w)
        {
            var b = B;
            var overlay = Drive.Get(b, "overlay") as RectTransform;
            Vector2 local;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(overlay, CardScreen(w), null, out local);
            return local.x;
        }

        /// <summary>The arrows the table draws now: kind, ends and labels (from the arrow layer).</summary>
        static string ArrowsList()
        {
            var layer = Drive.Get(B, "arrows") as ArrowLayer;
            if (layer == null) return "(no arrow layer)";
            var list = Drive.Get(layer, "arrows") as System.Collections.IList;
            var parts = new List<string>();
            // what the layer would draw now: its mesh, built the way the canvas builds it
            var vh = new VertexHelper();
            var populate = typeof(ArrowLayer).GetMethod("OnPopulateMesh", BindingFlags.NonPublic | BindingFlags.Instance, null, new[] { typeof(VertexHelper) }, null);
            try { populate.Invoke(layer, new object[] { vh }); } catch (Exception e) { parts.Add("(mesh: " + e.GetType().Name + ")"); }
            var cr = layer.canvasRenderer;
            parts.Add("{layer active " + layer.gameObject.activeInHierarchy + ", enabled " + layer.enabled + ", rect " + layer.rectTransform.rect.size + ", sibling " +
                      layer.transform.GetSiblingIndex() + "/" + layer.transform.parent.childCount + ", alpha " + cr.GetAlpha() + ", cull " + cr.cull + ", mesh verts " + vh.currentVertCount +
                      ", canvas " + (layer.canvas != null ? layer.canvas.name + " " + layer.canvas.renderMode : "none") + "}");
            vh.Dispose();
            foreach (var o in list)
            {
                var a = (ArrowLayer.Arrow)o;
                Vector2? f = a.From != null ? a.From() : null, t = a.To != null ? a.To() : null;
                parts.Add("[" + ColorUtility.ToHtmlStringRGB(a.Color) + " s" + a.Strength.ToString("0.00") + " from " + f + " to " + t + (a.ToBox != null ? " box " + a.ToBox() : "") +
                          (a.Label != null ? " \"" + a.Label + "\"" : "") + "]");
            }
            // the names of the targets (for a quick read)
            var st = St;
            if (st != null)
                foreach (var it in Stack(st).OfType<JObject>())
                    foreach (var t in (it["targets"] as JArray ?? new JArray()).OfType<JObject>()) parts.Add("target " + t.Value<string>("name"));
            return string.Join(" ", parts);
        }

        // ---- C: an opposing spell, then its trigger (Man-o'-War cast by the AI)

        static IEnumerator OpposingRoute()
        {
            Note("=== C: an opposing spell and an opposing trigger");
            yield return Fixture("C opposing", Base(6, "ai", "UPKEEP", 20, 20) +
                "aihand=Man-o'-War\naibattlefield=" + Many("Island", 3) + ";" + Many("Forest", 2) + "\nhumanbattlefield=Goblin Piker;" + Many("Mountain", 3) + "\n");
            yield return Begin("Step-9.11-C-Opposing");
            bool spell = false, trig = false;
            float until = Time.realtimeSinceStartup + 40f;
            JObject seen = null;
            while (Time.realtimeSinceStartup < until && !(spell && trig))
            {
                var s = St;
                LogState();
                if (s != null && s != seen && Priority(s) && OkOn(s) && ModeNow == "None" && !DecisionOpen)
                {
                    seen = s;
                    var opp = Stack(s).OfType<JObject>().FirstOrDefault(i => i.Value<int?>("controllerId") != You);
                    if (opp != null && opp.Value<string>("kind") == "spell" && !spell)
                    {
                        spell = true;
                        yield return Drive.Wait(1.0f);
                        Note("C: opposing spell waits: " + Describe(St) + "  ||  " + Buttons());
                        Check(ButtonText(Btn("okButton")).Contains("Pass priority") && TextOf("okSubtitle") == "1 on stack" && TextOf("stackTopKind") == "SPELL",
                              "C: an opposing spell on the AI's turn: Pass priority / 1 on stack, the panel says SPELL");
                        yield return Both("C-opposing-spell");
                    }
                    else if (opp != null && opp.Value<string>("kind") == "trigger" && !trig)
                    {
                        trig = true;
                        yield return Drive.Wait(1.0f);
                        Note("C: opposing trigger waits: " + Describe(St) + "  ||  " + Buttons());
                        Check(TextOf("stackTopKind") == "TRIGGER" && TextOf("stackTopText").Contains("Goblin Piker") && TextOf("stackTopText").Contains("yours"),
                              "C: the trigger in gold names its target with whose it is (\"" + TextOf("stackTopText") + "\")");
                        yield return Both("C-opposing-trigger");
                        var w = StackWidgets[opp.Value<int>("id")];
                        yield return HoverCard(w, 0.5f, 1.3f, "the trigger's face");
                        yield return Snap("C-opposing-trigger-hover");
                        Drive.Unhover();
                    }
                    yield return Pass("pass");
                    continue;
                }
                if (s != null && s != seen && (DecisionOpen || ModeNow != "None"))
                {
                    seen = s;
                    if (DecisionOpen) { Drive.Call(Decisions, "SendAuto"); continue; }
                    if (ModeNow == "Block") { yield return ClickUi(Btn("bottomPill"), "no blocks", 0.3f, 0.1f, s); continue; }
                    if (ModeNow == "Attack") { yield return ClickUi(Btn("topPill"), "no attacks", 0.3f, 0.1f, s); continue; }
                }
                yield return null;
            }
            if (!spell) Untested("C: the AI did not cast Man-o'-War (no opposing spell)");
            if (!trig) Untested("C: no opposing trigger reached us");
            yield return Drive.Wait(1.5f);
            Info("C: after the trigger: " + Field(St));
            yield return End();
        }

        // ---- D: a block with two attackers: drag, Cancel, click to reassign, link through priority, a spell during it

        static IEnumerator BlockRoute()
        {
            Note("=== D: blocking (two attackers)");
            yield return Fixture("D block", Base(7, "ai", "COMBAT_DECLARE_ATTACKERS", 20, 20) +
                "aibattlefield=Grizzly Bears|Attacking;Centaur Courser|Attacking;" + Many("Forest", 4) + "\n" +
                "humanbattlefield=Goblin Piker;Raging Goblin;" + Many("Mountain", 3) + "\nhumanhand=Shock\n");
            yield return PassUntil(s => ModeNow == "Block", 15f, "the block prompt");
            yield return Begin("Step-9.11-D-Block");
            yield return Drive.Wait(1.0f);
            var st = St;
            Note("D: block prompt: " + Describe(st) + "  ||  " + Buttons() + "\n    field: " + Field(st));
            Check(Buttons().Contains("help \"Choose blockers / Drag or click to assign a block.\""), "D: the block prompt sits in the help box above the buttons");
            var banner = Drive.Get(B, "banner") as RectTransform;
            Check(banner == null || !banner.gameObject.activeInHierarchy, "D: nothing crosses the cards in the middle");
            var piker = Mine(st, "Goblin Piker");
            var bears = Theirs(st, "Grizzly Bears");
            var courser = Theirs(st, "Centaur Courser");
            yield return Drag(piker, () => CardScreen(bears), 1.0f, bears.gameObject, 0.4f);
            yield return Drive.Until(() => St != st && Zone(Me(St), "Battlefield").Any(c => c.Value<bool?>("blocking") == true), 5f, "the block");
            yield return Drive.Wait(1.0f);
            Note("D: assigned by drag: " + Buttons() + "\n    arrows " + ArrowsList());
            yield return Park();
            yield return Both("D-block-assigned");
            // Cancel, then click to reassign (two attackers: the blocker, then its attacker)
            var s1 = St;
            yield return ClickUi(Btn("topPill"), "Cancel Blocks", 0.5f, 0.3f);
            yield return Drive.Until(() => St != s1 && !Zone(Me(St), "Battlefield").Any(c => c.Value<bool?>("blocking") == true), 5f, "the cancel");
            yield return Drive.Wait(0.8f);
            Check(!Zone(Me(St), "Battlefield").Any(c => c.Value<bool?>("blocking") == true) && !ArrowsList().Contains("6EAAFF"), "D: Cancel Blocks takes the block and its link away");
            yield return Park();
            yield return Both("D-block-cancelled");
            yield return ClickCard(Mine(St, "Goblin Piker"), 0.5f, 0.2f);
            yield return Drive.Wait(0.5f);
            yield return ClickCard(Theirs(St, "Grizzly Bears"), 0.5f, 0.2f);
            yield return Drive.Until(() => Zone(Me(St), "Battlefield").Any(c => c.Value<bool?>("blocking") == true), 5f, "the click block");
            yield return Drive.Wait(1.0f);
            Note("D: assigned by click: " + Buttons() + "\n    arrows " + ArrowsList());
            yield return Park();
            yield return Both("D-block-reassigned");
            var s2 = St;
            yield return ClickUi(Btn("bottomPill"), "confirm 1 blocker", 0.5f, 0.3f);
            yield return Drive.Until(() => St != s2 && Priority(St) && OkOn(St), 8f, "priority after blocks");
            yield return Drive.Wait(1.0f);
            Note("D: after confirmation: " + Describe(St) + "  ||  " + Buttons() + "\n    arrows " + ArrowsList());
            Check(ArrowsList().Contains("[6EAAFF"), "D: the shield link stays through confirmation and our priority");
            yield return Both("D-block-priority");
            // a spell during the block: Shock on the unblocked Courser (both links visible at once)
            var shock = Mine(St, "Shock", "Hand");
            if (shock != null)
            {
                yield return Drag(shock, TableMiddle, 0.6f, null, 0.3f);
                yield return Drive.Until(() => ModeNow == "Target", 6f);
                yield return Drive.Wait(0.5f);
                yield return HoverCard(Theirs(St, "Centaur Courser"), 0.5f, 0.6f, "legal");
                yield return Snap("D-block-spell-aim");
                yield return ClickCard(Theirs(St, "Centaur Courser"), 0.1f, 0.1f);
                yield return Drive.Until(() => St != null && Stack(St).Count > 0 && Priority(St) && OkOn(St), 8f);
                yield return Drive.Wait(1.0f);
                Note("D: Shock waits with the block: " + Buttons() + "\n    arrows " + ArrowsList());
                Check(ArrowsList().Contains("[6EAAFF") && ArrowsList().Contains("target Centaur Courser"), "D: the block's link and the spell's arrow both show");
                yield return Park();
                yield return Both("D-block-spell-waiting");
                yield return Pass("Pass priority (Shock)");
                yield return Drive.Until(() => St != null && Stack(St).Count == 0 && Priority(St) && OkOn(St), 8f);
                yield return Drive.Wait(1.2f);
                Note("D: after Shock: " + Field(St) + "\n    arrows " + ArrowsList());
                Check(ArrowsList().Contains("[6EAAFF"), "D: the surviving block's link is rebuilt after the response");
            }
            // damage: Piker and Bears trade (one impact), the Courser's blow on us
            int mark = MarkCues();
            yield return Pass("pass to damage");
            yield return Drive.Wait(3.5f);
            var dc = CuesSince(mark);
            Info("D: damage cues " + string.Join(", ", dc) + "; field " + Field(St));
            yield return Snap("D-block-after");
            yield return End();
        }

        // ================================================================== route D audio: the clash matrix

        public static IEnumerator ClashGame()
        {
            Note("=== D audio: one impact per clash (fixture: six blocks of different kinds and one unblocked attacker)");
            yield return StartFromSetup("Review Red", null, false, 2, "Review Blue", "apprentice", null);
            yield return ToFirstPriority(true);
            yield return Fixture("D clash matrix", Base(6, "ai", "COMBAT_DECLARE_ATTACKERS", 30, 20) +
                "aibattlefield=Grizzly Bears|Attacking;Raging Goblin|Attacking;Goblin Piker|Attacking;Grizzly Bears|Attacking;Raging Goblin|Attacking;Fencing Ace|Attacking;Hill Giant|Attacking;" + Many("Forest", 3) + "\n" +
                "humanbattlefield=Raging Goblin;Grizzly Bears;Craw Wurm;Wall of Wood;Kor Firewalker;Hill Giant;" + Many("Mountain", 2) + "\n");
            yield return PassUntil(s => ModeNow == "Block", 15f, "the block prompt");
            yield return Drive.Wait(0.8f);
            var st = St;
            var att = Opps(st)[0];
            var attackers = Zone(att, "Battlefield").Where(c => c.Value<bool?>("attacking") == true).ToList();
            var ours = Zone(Me(st), "Battlefield").Where(c => c.Value<bool?>("isCreature") == true).ToList();
            Func<string, int, int> aId = (n, k) => attackers.Where(c => c.Value<string>("name") == n).Skip(k).First().Value<int>("id");
            Func<string, int> oId = n => ours.First(c => c.Value<string>("name") == n).Value<int>("id");
            var pairs = new[]
            {
                new { A = aId("Grizzly Bears", 0), B = oId("Raging Goblin"), What = "2/2 attacker vs 1/1 blocker (reciprocal)" },
                new { A = aId("Raging Goblin", 0), B = oId("Grizzly Bears"), What = "1/1 attacker vs 2/2 blocker (the other direction)" },
                new { A = aId("Goblin Piker", 0), B = oId("Craw Wurm"), What = "2 then a heavy 6 return" },
                new { A = aId("Grizzly Bears", 1), B = oId("Wall of Wood"), What = "one-sided (a 0/3 wall)" },
                new { A = aId("Raging Goblin", 1), B = oId("Kor Firewalker"), What = "the red Goblin's damage fully prevented (protection from red)" },
                new { A = aId("Fencing Ace", 0), B = oId("Hill Giant"), What = "double strike: first-strike step one-sided, regular step reciprocal" },
            };
            foreach (var p in pairs) Note("D audio pair: attacker #" + p.A + " blocked by #" + p.B + ": " + p.What);
            Note("D audio: Hill Giant #" + aId("Hill Giant", 0) + " unblocked (a separate blow on us)");
            foreach (var p in pairs)
            {
                Drive.Call(B, "AssignBlock", p.A, p.B);
                yield return Drive.Wait(0.35f);
            }
            Note("SCRIPTED six blocks assigned through the board's own block action (attacker, then blocker)");
            yield return Drive.Until(() => Zone(Me(St), "Battlefield").Count(c => c.Value<bool?>("blocking") == true) == 6, 8f, "six blocks");
            yield return Begin("Step-9.11-D-Clash");
            yield return Drive.Wait(0.8f);
            yield return Snap("D-clash-assigned");
            var s2 = St;
            yield return ClickUi(Btn("bottomPill"), "confirm 6 blockers", 0.5f, 0.3f);
            yield return Drive.Until(() => St != s2 && Priority(St) && OkOn(St), 8f);
            int mark = MarkCues();
            int whyMark = hitWhys.Count;
            float t = Time.realtimeSinceStartup;
            yield return PassUntil(s => !Phase(s).StartsWith("COMBAT") || Phase(s) == "COMBAT_END", 25f, "combat damage");
            yield return Drive.Wait(2.5f);
            var dc = CuesSince(mark);
            Info("D audio: impact cues in order: " + string.Join(", ", dc.Where(c => c.StartsWith("HIT"))) + "; for: " + string.Join("; ", hitWhys.Skip(whyMark)));
            Check(hitWhys.Skip(whyMark).Distinct().Count() == hitWhys.Count - whyMark, "D audio: each impact stands for a different clash or blow (no pair sounded twice)");
            int hits = dc.Count(c => c.StartsWith("HIT"));
            // expected: first-strike step: Ace -> Giant (1); regular: 5 pairs (Bears/Goblin, Goblin/Bears, Piker/Wurm heavy,
            // Bears -> Wall, Firewalker -> Goblin), Ace/Giant reciprocal (1), the unblocked Giant on us (1) = 8
            Check(hits == 8, "D audio: 8 impacts for 7 blows that land in pairs and alone (" + hits + "): one per clash per step, distinct pairs and the unblocked hit apart");
            Check(dc.Count(c => c == "HIT HeavyBlock6") == 1, "D audio: the heavy return (Craw Wurm's 6) picks the heavy tier once, at the first contact");
            Info("D audio: after combat: " + Field(St) + "; lives " + string.Join(", ", Players(St).OfType<JObject>().Select(p => p.Value<string>("name") + " " + p.Value<int>("life"))));
            yield return Snap("D-clash-after");
            yield return End();
        }

        // ================================================================== route H: flying, tapping, turns

        public static IEnumerator FlightGame()
        {
            Note("=== H: battlefield states (Bot Match, fixtures)");
            yield return StartFromSetup("Review Red", null, false, 2, "Review Blue", "apprentice", null);
            yield return ToFirstPriority(true);
            yield return FlightRoute("Step-9.11-H-Flight", "H");
        }

        static IEnumerator FlightRoute(string clip, string tag)
        {
            yield return Fixture(tag + " flight", Base(8, "human", "MAIN1", 27, 20) +
                "humanbattlefield=Serra Ascendant;Serra Angel;Grizzly Bears;T:r_1_1_goblin;T:r_1_1_goblin;" + Many("Plains", 5) + ";" + Many("Island", 3) + ";" + Many("Mountain", 2) + "\n" +
                "humanhand=Revitalize;Jump;Turn to Frog;Shock\n" +
                "aibattlefield=Cloudkin Seer;Giant Spider;Exalted Angel|FaceDown;" + Many("Forest", 3) + "\n");
            yield return UntilOurPriority(8f);
            yield return Begin(clip);
            yield return Drive.Wait(1.5f);
            var st = St;
            Note(tag + ": at 27 life: " + Field(st));
            var asc = Mine(st, "Serra Ascendant");
            if (asc == null || Mine(st, "Serra Angel") == null) { Untested(tag + ": the flight fixture did not lay out (see the engine log)"); yield return End(); yield break; }
            Check(asc != null && asc.Data.Value<bool?>("flying") != true, tag + ": Serra Ascendant at 27 life is a grounded 1/1 (" + asc?.Data.Value<int?>("power") + "/" + asc?.Data.Value<int?>("toughness") + ")");
            var angel = Mine(st, "Serra Angel");
            Check(angel != null && angel.Data.Value<bool?>("flying") == true, tag + ": Serra Angel flies (the engine's flag)");
            Check(Theirs(st, "Cloudkin Seer")?.Data.Value<bool?>("flying") == true, tag + ": the opponent's Cloudkin Seer flies");
            var fd = Opps(st).SelectMany(p => Zone(p, "Battlefield")).FirstOrDefault(c => c.Value<bool?>("faceDown") == true);
            Check(fd != null && fd.Value<bool?>("flying") != true && fd.Value<string>("name") == "Face-down creature", tag + ": the face-down card stays grounded and unnamed (its other face hidden)");
            Info(tag + ": wing marks: " + string.Join(", ", Widgets.Values.Where(w => w != null && w.Data != null && w.Data.Value<string>("zone") == "Battlefield" && w.Data.Value<bool?>("isCreature") == true)
                .Select(w => Name(w) + (w.transform.Find("Flying") != null && w.transform.Find("Flying").gameObject.activeSelf ? " wing" : " -"))));
            yield return Both(tag + "-flight-rest");
            // a pointer held still on the Angel beside the grounded Bears for two drift cycles: the preview stays put
            int hovers = 0;
            System.Action<CardWidget, bool> count = (w, on) => hovers++;
            var angelW = Mine(St, "Serra Angel");
            var oldHover = angelW.Hovered;
            angelW.Hovered = (w, on) => { hovers++; oldHover(w, on); };
            yield return HoverCard(angelW, 0.6f, 6.5f, "held still on the flier (two drift cycles)");
            Check(hovers == 1, tag + ": SCRIPTED hover held for 6.5 s: one enter, no flicker of focus (" + hovers + " hover events)");
            yield return Snap(tag + "-flight-hover");
            Drive.Unhover();
            angelW.Hovered = oldHover;
            // gain 3: 27 -> 30, Ascendant takes flight
            yield return Cast("Revitalize", null);
            yield return Drive.Until(() => Me(St).Value<int>("life") >= 30, 10f, "life 30");
            yield return Drive.Wait(1.2f);
            Note(tag + ": at " + Me(St).Value<int>("life") + " life: " + Field(St));
            Check(Mine(St, "Serra Ascendant")?.Data.Value<bool?>("flying") == true && Mine(St, "Serra Ascendant")?.Data.Value<int?>("power") == 6, tag + ": at 30 life Serra Ascendant is a 6/6 flier");
            yield return Snap(tag + "-flight-gained");
            // Jump on one of two identical Goblin tokens: they part, one aloft
            var tokens = Zone(Me(St), "Battlefield").Where(c => c.Value<bool?>("token") == true).ToList();
            if (tokens.Count >= 2)
            {
                yield return Cast("Jump", Live(tokens[0].Value<int>("id")));
                yield return Drive.Wait(1.5f);
                var tk = Zone(Me(St), "Battlefield").Where(c => c.Value<bool?>("token") == true).ToList();
                Note(tag + ": tokens: " + string.Join(", ", tk.Select(c => "#" + c.Value<int>("id") + (c.Value<bool?>("flying") == true ? " flying" : " grounded"))));
                Check(tk.Count(c => c.Value<bool?>("flying") == true) == 1, tag + ": two identical tokens, flight given to one: they stand apart, one flies");
                yield return Snap(tag + "-flight-token");
            }
            // Turn to Frog on Serra Angel: it loses flying and comes down
            yield return Cast("Turn to Frog", Mine(St, "Serra Angel"));
            yield return Drive.Wait(1.5f);
            var frog = Zone(Me(St), "Battlefield").FirstOrDefault(c => c.Value<int>("id") == angel.Id);
            Check(frog != null && frog.Value<bool?>("flying") != true, tag + ": the Angel turned into a Frog: no flying, lowered");
            yield return Snap(tag + "-flight-lost");
            // Shock ourselves: 30 -> 28, Ascendant lands
            yield return Cast("Shock", null, true);
            yield return Drive.Until(() => Me(St).Value<int>("life") < 30, 10f, "life below 30");
            yield return Drive.Wait(1.2f);
            Note(tag + ": at " + Me(St).Value<int>("life") + " life: " + Field(St));
            Check(Mine(St, "Serra Ascendant")?.Data.Value<bool?>("flying") != true, tag + ": below 30 life Serra Ascendant is grounded again");
            yield return Snap(tag + "-flight-landed");
            yield return End();
            // combat: Serra Angel's vigilance is gone (Frog); the Ascendant is grounded: attack with Bears and the flying token
            yield return Begin(clip + "-Combat");
            yield return PassUntil(s => ModeNow == "Attack", 12f, "the attack prompt");
            yield return Drive.Wait(0.8f);
            var flier = Zone(Me(St), "Battlefield").FirstOrDefault(c => c.Value<bool?>("token") == true && c.Value<bool?>("flying") == true);
            var bears = Mine(St, "Grizzly Bears");
            if (flier != null) yield return ClickCard(Live(flier.Value<int>("id")), 0.5f, 0.2f);
            if (bears != null) yield return ClickCard(bears, 0.5f, 0.2f);
            yield return Drive.Wait(0.8f);
            Check(Buttons().Contains("help \"Choose attackers"), tag + ": the attack prompt is in the help box, clear of the cards");
            yield return Park();
            yield return Both(tag + "-attack-chosen");
            var sa = St;
            yield return ClickUi(Btn("bottomPill"), "confirm attackers", 0.5f, 0.3f);
            yield return PassUntil(s => Phase(s) == "MAIN2" || Phase(s) == "END_OF_TURN", 20f, "combat");
            yield return Drive.Wait(1.5f);
            Note(tag + ": after combat: " + Field(St));
            Check(Zone(Me(St), "Battlefield").Where(c => c.Value<string>("name") == "Grizzly Bears").All(c => c.Value<bool?>("tapped") == true), tag + ": the Bears tapped to attack");
            yield return Snap(tag + "-after-attack");
            // the turn passes: the AI's turn (sweep), then ours again (untap, draw)
            yield return PassUntil(s => !OurTurn(s), 20f, "the AI's turn");
            Note(tag + ": the AI's turn begins: " + Describe(St));
            yield return Drive.Wait(1.0f);
            yield return Snap(tag + "-turn-ai");
            yield return PassUntil(s => OurTurn(s) && (Phase(s) == "MAIN1" || Phase(s) == "UPKEEP" || Phase(s) == "DRAW"), 60f, "our next turn");
            yield return Drive.Wait(1.5f);
            Note(tag + ": our turn again: " + Field(St));
            Check(!Zone(Me(St), "Battlefield").Any(c => c.Value<bool?>("tapped") == true), tag + ": everything untapped at the start of our turn");
            yield return Snap(tag + "-turn-ours");
            yield return End();
        }

        /// <summary>Casts a card from our hand by dragging it onto the table, choosing <paramref name="target"/> (a card), or
        /// ourselves when <paramref name="self"/>; Auto pays.</summary>
        static IEnumerator Cast(string name, CardWidget target, bool self = false)
        {
            var w = Mine(St, name, "Hand");
            if (w == null) { Note("no " + name + " in hand"); yield break; }
            var st = St;
            yield return Drag(w, TableMiddle, 0.6f, null, 0.2f);
            yield return Drive.Until(() => St != st, 5f);
            yield return Drive.Wait(0.6f);
            if (ModeNow == "Target")
            {
                if (self) yield return ClickAvatar(You, "ourselves");
                else if (target != null) yield return ClickCard(target, 0.4f, 0.2f);
            }
            yield return PassUntil(s => Stack(s).Count == 0 && Priority(s) && OkOn(s) && ModeNow == "None", 15f, name + " resolves");
        }

        // ================================================================== route F and G: endings and returns

        public static IEnumerator CreatureWin()
        {
            Note("=== F/G: a creature's winning blow, in a game launched from Home; then Back to menu");
            yield return StartFromSetup("Review Red", null, false, 2, "Review Blue", "apprentice", null, "Home");
            // the 60-card one-return keep on the way (A)
            yield return OneMulligan("A one-return keep");
            yield return ToFirstPriority(true);
            yield return Fixture("F creature win", Base(9, "human", "MAIN1", 20, 2) + "humanbattlefield=Grizzly Bears;" + Many("Mountain", 2) + "\naibattlefield=" + Many("Forest", 2) + "\n");
            yield return UntilOurPriority(8f);
            yield return Begin("Step-9.11-F-CreatureWin");
            yield return PassUntil(s => ModeNow == "Attack", 10f, "the attack prompt");
            yield return ClickCard(Mine(St, "Grizzly Bears"), 0.5f, 0.2f);
            yield return Drive.Wait(0.5f);
            var s1 = St;
            yield return ClickUi(Btn("bottomPill"), "confirm the attacker", 0.5f, 0.3f);
            float confirmed = Time.realtimeSinceStartup;
            yield return PassUntil(s => Game(s).Value<bool?>("gameOver") == true, 40f, "the winning blow", true);
            yield return Drive.Until(() => ResultScreen() != null, 10f, "the result");
            Info("F: the result came up " + (Time.realtimeSinceStartup - confirmed).ToString("0.00") + " s after confirming the attack");
            yield return ResultChecks("F-creature-win", true);
            yield return BackTo("F-creature-win", "Home");
            yield return End();
        }

        public static IEnumerator SpellWin()
        {
            Note("=== F/G/C: a spell win through Prowess (the covered spell's arrow to a portrait), then Play again to Cancel");
            yield return StartFromSetup("Review Red", null, false, 2, "Review Blue", "apprentice", null);
            yield return ToFirstPriority(true);
            yield return Fixture("F spell win", Base(9, "human", "MAIN1", 20, 3) + "humanhand=Lightning Strike\nhumanbattlefield=Monastery Swiftspear;" + Many("Mountain", 2) + "\naibattlefield=" + Many("Forest", 2) + "\n");
            yield return UntilOurPriority(8f);
            yield return Begin("Step-9.11-F-SpellWin");
            var strike = Mine(St, "Lightning Strike", "Hand");
            yield return Drag(strike, TableMiddle, 0.6f, null, 0.3f);
            yield return Drive.Until(() => ModeNow == "Target", 6f);
            yield return Drive.Wait(0.6f);
            int ai = Opps(St)[0].Value<int>("id");
            yield return HoverAvatar(ai, 0.8f, "the AI");
            yield return ClickAvatar(ai, "target the AI");
            yield return Drive.Until(() => St != null && Stack(St).Count >= 2 && Priority(St) && OkOn(St), 8f);
            yield return Drive.Wait(1.2f);
            Note("F: Prowess over Lightning Strike: " + Buttons() + "\n    arrows " + ArrowsList());
            Check(ArrowsList().Contains("Lightning Strike  →  Forge AI") || ArrowsList().Contains("→"), "C: the covered Strike's arrow to the portrait carries its label");
            yield return Both("F-spell-covered");
            yield return Pass("Pass priority (2)");
            yield return Drive.Until(() => St != null && Stack(St).Count == 1 && Priority(St) && OkOn(St), 8f);
            yield return Drive.Wait(1.0f);
            yield return Snap("F-spell-alone");
            float passed = Time.realtimeSinceStartup;
            yield return Pass("Pass priority (1)");
            yield return Drive.Until(() => ResultScreen() != null, 15f, "the result");
            Info("F: the spell win's result came up " + (Time.realtimeSinceStartup - passed).ToString("0.00") + " s after the last pass");
            yield return ResultChecks("F-spell-win", true);
            // Play again: setup, queue, deck, then Cancel
            var again = Find<Button>(ResultScreen(), "Again");
            Check(again != null, "G: Play again is offered");
            yield return ClickUi(again, "Play again", 0.6f, 0.3f);
            yield return Drive.Until(() => ResultScreen() == null && B == null, 10f);
            yield return Drive.Wait(2.5f);
            var menu = Drive.Menu;
            bool setup = menu != null && (bool)Drive.Get(menu, "setupOpen");
            Info("G: Play again opened " + (setup ? "battle setup" : "no setup") + " over page " + Drive.Get(menu, "page") + "; deck " + PlayerPrefs.GetString("planes.playDeck"));
            Check(setup, "G: Play again opens battle setup");
            yield return Snap("G-play-again-setup");
            var cancel = Object.FindObjectsByType<Button>(FindObjectsInactive.Exclude).FirstOrDefault(b => b.name == "Cancel" || b.name == "Back" || b.name == "Close");
            if (cancel != null)
            {
                yield return ClickUi(cancel, "Cancel the setup", 0.6f, 0.3f);
                yield return Drive.Wait(2.0f);
                Info("G: after Cancel: page " + Drive.Get(menu, "page") + ", setup open " + Drive.Get(menu, "setupOpen"));
                yield return Snap("G-play-again-cancelled");
            }
            else Untested("G: no Cancel control found on the setup");
            yield return End();
        }

        static IEnumerator ResultChecks(string label, bool won)
        {
            var rs = ResultScreen();
            Check(rs != null, label + ": the result screen came up");
            if (rs == null) yield break;
            var title = rs.GetComponentsInChildren<Text>(true).FirstOrDefault(t => t.name == "Result");
            yield return Drive.Wait(0.6f);
            if (title != null)
            {
                Canvas.ForceUpdateCanvases();
                var gen = title.cachedTextGenerator;
                Info(label + ": title \"" + title.text + "\" rect " + title.rectTransform.rect.size + ", preferred height " + title.preferredHeight.ToString("0") +
                     ", rendered characters " + gen.characterCountVisible + ", vertices " + gen.vertexCount + ", overflow " + title.verticalOverflow);
                Check(gen.characterCountVisible >= title.text.Length && gen.vertexCount > 0, label + ": the " + title.text + " title renders (all " + title.text.Length + " letters drawn)");
            }
            var winner = rs.GetComponentsInChildren<Text>(true).FirstOrDefault(t => t.name == "Winner");
            if (won) Check(winner != null && winner.text == "You win the game", label + ": the line reads \"You win the game\" (\"" + winner?.text + "\")");
            yield return Snap(label + "-result-title");
            yield return StillWritten();
            yield return Drive.Wait(1.4f);
            var earned = rs.GetComponentsInChildren<Text>(true).FirstOrDefault(t => t.name == "Earned");
            Info(label + ": earned line " + (earned != null && earned.gameObject.activeInHierarchy ? "\"" + earned.text + "\"" : "none"));
            yield return Drive.Wait(1.8f);
            Info(label + ": toasts now: " + string.Join(" | ", Object.FindObjectsByType<Text>(FindObjectsInactive.Exclude).Where(t => t.transform.parent != null && t.transform.parent.name == "Toast").Select(t => t.text)));
            yield return Snap(label + "-result-earned");
            yield return StillWritten();
            // the result at native 1280 x 720 too: the clip pauses meanwhile (a still taken from the clip would be 1080p, 9.11)
            yield return Both(label + "-result");
        }

        static IEnumerator BackTo(string label, string expectPage)
        {
            var rs = ResultScreen();
            var back = Find<Button>(rs, "Back");
            yield return ClickUi(back, "Back to menu", 0.6f, 0.3f);
            yield return Drive.Until(() => ResultScreen() == null && B == null && Drive.Menu != null, 20f, "the menu");
            yield return Drive.Wait(2.5f);
            var menu = Drive.Menu;
            string page = menu != null ? Drive.Get(menu, "page").ToString() : "none";
            Check(page == expectPage, label + ": Back to menu returns to " + expectPage + " (" + page + ")");
            yield return Snap(label + "-menu-return");
            yield return StillWritten();
        }

        // ---- F: a ranked loss with three independent blows

        public static IEnumerator RankedLoss()
        {
            Note("=== F: a ranked loss with three blows (fixture), the result 350 ms after the last contact");
            int wins = PlayerPrefs.GetInt("planes.wins"), losses = PlayerPrefs.GetInt("planes.losses");
            int bp = Ranked.State(Ranked.Constructed).Bp;
            string startPage = Drive.Get(Drive.Menu, "page").ToString();
            yield return StartFromSetup("Review Red", Ranked.Constructed, false, 0, null, null, null);
            yield return ToFirstPriority(true);
            yield return Fixture("F ranked loss", Base(10, "ai", "COMBAT_DECLARE_ATTACKERS", 3, 20) +
                "aibattlefield=Raging Goblin|Attacking;Raging Goblin|Attacking;Grizzly Bears|Attacking;" + Many("Forest", 2) + "\nhumanbattlefield=" + Many("Mountain", 2) + "\n");
            yield return Begin("Step-9.11-F-RankedLoss");
            yield return LossTiming("F-ranked-loss", false);
            int bpAfter = Ranked.State(Ranked.Constructed).Bp;
            Info("F: BP " + bp + " -> " + bpAfter + "; record wins " + wins + " -> " + PlayerPrefs.GetInt("planes.wins") + ", losses " + losses + " -> " + PlayerPrefs.GetInt("planes.losses"));
            Check(PlayerPrefs.GetInt("planes.losses") == losses + 1 && PlayerPrefs.GetInt("planes.wins") == wins, "F: the loss is recorded once");
            Check(bpAfter == bp - 5 || bp == 0, "F: the ranked loss takes 5 BP once (" + bp + " -> " + bpAfter + ")");
            yield return BackTo("F-ranked-loss", startPage);
            yield return End();
        }

        /// <summary>Waits through the blows that end the game, logging each contact, the life and OUT, and when the
        /// result screen starts to fade in.</summary>
        /// <remarks><paramref name="early"/>: it stops there, with the result only just up (the caller leaves it).</remarks>
        static IEnumerator LossTiming(string label, bool reduced, bool early = false)
        {
            float until = Time.realtimeSinceStartup + 30f;
            JObject seen = null;
            float lastHit = -1f, outAt = -1f, resultAt = -1f, outCopyAt = -1f;
            // only blows of this game's ending count (the clock is reset here, 9.11: a stale 3.148 s came from an earlier blow)
            float routeStart = Time.time;
            int hitsAtStart = hitWhys.Count;
            PlayerAvatar me = null;
            int lastPending = 0;
            int settledFrame = -1, resultFrame = -1;
            string lifeShown = null;
            var lifeSteps = new List<string>();
            int cuesAtCut = -1;
            while (Time.realtimeSinceStartup < until && resultAt < 0)
            {
                var s = St;
                LogState();
                if (me == null && B != null && Avatars.TryGetValue(You, out var av)) me = av;
                if (me != null)
                {
                    if (outCopyAt < 0 && Object.FindObjectsByType<Text>(FindObjectsInactive.Exclude).Any(t => t.text.Contains("out of the game")))
                    { outCopyAt = Time.realtimeSinceStartup; Note(label + ": \"out of the game\" by the name now (life on the plate " + me.Root.GetComponentsInChildren<Text>(true).FirstOrDefault(t => t.name == "Life")?.text + ", blows on their way " + me.PendingHits + ")"); }
                    var plateNow = me.Root.GetComponentsInChildren<Text>(true).FirstOrDefault(t => t.name == "Life")?.text;
                    if (plateNow != lifeShown) { lifeShown = plateNow; lifeSteps.Add(plateNow); Note(label + ": the plate shows " + plateNow); }
                    if (me.LastHit > lastHit + 0.001f && me.LastHit >= routeStart) { lastHit = me.LastHit; Note(label + ": a blow lands on our portrait (pending " + me.PendingHits + ")"); }
                    if (me.PendingHits != lastPending) { lastPending = me.PendingHits; Note(label + ": blows on their way " + lastPending); }
                    var outMark = me.Root.Find("Out");
                    if (outAt < 0 && outMark != null && outMark.gameObject.activeSelf)
                    {
                        outAt = Time.realtimeSinceStartup;
                        var lifeText = me.Root.GetComponentsInChildren<Text>(true).FirstOrDefault(t => t.name == "Life");
                        settledFrame = rec != null ? rec.VideoFrame : -1;
                        Note(label + ": OUT shows with life " + lifeText?.text);
                        yield return Snap(label + "-out");
                    }
                }
                if (ResultScreen() != null) { resultAt = Time.realtimeSinceStartup; resultFrame = rec != null ? rec.VideoFrame : -1; Note(label + ": the result screen starts");
                    cuesAtCut = cues.Count;
                    // the very frame of the cut: life, OUT and the words by the name are settled together
                    var plate = me != null ? me.Root.GetComponentsInChildren<Text>(true).FirstOrDefault(t => t.name == "Life")?.text : null;
                    bool outNow = me != null && me.Root.Find("Out") != null && me.Root.Find("Out").gameObject.activeSelf;
                    bool copyNow = Object.FindObjectsByType<Text>(FindObjectsInactive.Exclude).Any(t => t.text.Contains("out of the game"));
                    if (plate != lifeShown) lifeSteps.Add(plate);
                    if (outNow && outAt < 0) outAt = resultAt;
                    if (copyNow && outCopyAt < 0) outCopyAt = resultAt;
                    yield return null;
                    string final = Me(St)?.Value<int?>("life")?.ToString();
                    Check(outNow && copyNow && plate == final, label + ": in the first frame of the result the life (" + plate + " of " + final + "), OUT (" + outNow + ") and the words by the name (" + copyNow + ") are settled together");
                    Info(label + ": the plate counted " + string.Join(" -> ", lifeSteps));
                    break; }
                if (s != null && s != seen && B != null && !(bool)Drive.Get(B, "matchOver"))
                {
                    seen = s;
                    if (ModeNow == "Block") { yield return ClickUi(Btn("bottomPill"), "no blocks", 0.3f, 0.1f, s); continue; }
                    if (Priority(s) && OkOn(s)) { yield return ClickUi(Btn("okButton"), "pass", 0.3f, 0.1f, s); continue; }
                    if (DecisionOpen) { Drive.Call(Decisions, "SendAuto"); continue; }
                }
                yield return null;
            }
            // a frame or two more, so OUT and the copy settling with the cut are seen
            for (int f = 0; f < 3; f++)
            {
                yield return null;
                if (me != null && outAt < 0 && me.Root.Find("Out") != null && me.Root.Find("Out").gameObject.activeSelf) outAt = Time.realtimeSinceStartup;
                if (outCopyAt < 0 && Object.FindObjectsByType<Text>(FindObjectsInactive.Exclude).Any(t => t.text.Contains("out of the game"))) outCopyAt = Time.realtimeSinceStartup;
            }
            float lastContact = me != null && me.LastHit >= routeStart ? me.LastHit : -1f;
            var lifeNow = me != null ? me.Root.GetComponentsInChildren<Text>(true).FirstOrDefault(t => t.name == "Life")?.text : null;
            Info(label + ": blows of this ending: " + (hitWhys.Count - hitsAtStart) + " (" + string.Join("; ", hitWhys.Skip(hitsAtStart)) + "); life on the plate " + lifeNow + ", engine life " + Me(St)?.Value<int?>("life") + ", lost " + Me(St)?.Value<bool?>("hasLost"));
            Check(lifeNow != null && Me(St) != null && lifeNow == Me(St).Value<int>("life").ToString(), label + ": the life on the plate is the engine's final life (" + lifeNow + ")");
            Check(Me(St)?.Value<bool?>("hasLost") == true && outAt > 0, label + ": eliminated: the engine says so and OUT is on the portrait");
            if (outCopyAt > 0) Check(outAt > 0 && outCopyAt >= outAt - 0.02f, label + ": \"out of the game\" by the name comes with OUT, not before it (" + (outCopyAt - outAt).ToString("0.000") + " s after)");
            float gap = resultAt - (lastContact - Time.time + Time.realtimeSinceStartup);
            Info(label + ": last contact to result start " + gap.ToString("0.000") + " s (realtime clock; reduced motion " + reduced + "); OUT " + (outAt > 0 ? (resultAt - outAt).ToString("0.000") + " s before the result" : "not seen"));
            if (!reduced) Check(gap >= 0.30f && gap <= 0.55f, label + ": the result starts about 350 ms after the last damaging contact on our portrait (" + gap.ToString("0.000") + " s)");
            else Check(gap <= 0.25f, label + ": reduced motion: no extra wait (" + gap.ToString("0.000") + " s)");
            Check(outAt > 0 && outAt <= resultAt + 0.05f, label + ": OUT and the settled life show by the time the result starts");
            if (resultFrame >= 0)
                Info(label + ": in the video the settled life and OUT are first drawn in frame " + (settledFrame < 0 ? "none before the result" : settledFrame.ToString()) + " and the result in frame " + resultFrame +
                     (settledFrame >= 0 ? " (" + (resultFrame - settledFrame) + " frames)" : "") + "; longest stall so far " + rec.LongestStall.ToString("0") + " ms");
            if (early) yield break;
            int hitsAtResult = hitWhys.Count;
            yield return ResultChecks(label, false);
            Check(cuesAtCut < 0 || !cues.Skip(cuesAtCut).Contains("Attack/SwingA"), label + ": no swing starts to sound behind the result");
            Check(hitWhys.Count == hitsAtResult, label + ": no blow lands behind the result (" + (hitWhys.Count - hitsAtResult) + " after it started)");
        }

        // ================================================================== route I: reduced motion and a dense board

        public static IEnumerator ReducedGame()
        {
            Note("=== I: reduced motion (flight, a block, a loss) and a dense board");
            yield return StartFromSetup("Review Red", null, false, 2, "Review Blue", "apprentice", null);
            yield return ToFirstPriority(true);
            // a dense board in normal motion first: frame times while it settles and through an attack
            yield return Fixture("I dense board", Base(11, "human", "MAIN1", 20, 20) +
                "humanbattlefield=" + string.Join(";", new[] { "Serra Angel", "Grizzly Bears", "Raging Goblin", "Goblin Piker", "Hill Giant", "Craw Wurm", "Cloudkin Seer", "Hill Giant",
                    "T:r_1_1_goblin", "T:r_1_1_goblin", "T:r_1_1_goblin", "T:w_1_1_soldier", "T:w_1_1_soldier" }) + ";" + Many("Mountain", 7) + ";" + Many("Plains", 3) + "\n" +
                "aibattlefield=" + string.Join(";", new[] { "Giant Spider", "Grizzly Bears", "Centaur Courser", "Llanowar Elves", "Cloudkin Seer", "Coral Merfolk", "Wall of Wood", "Hill Giant" }) + ";" + Many("Forest", 8) + "\n");
            yield return UntilOurPriority(8f);
            yield return Begin("Step-9.11-I-Dense");
            float worst = 0f;
            int slow = 0, frames = 0;
            float until = Time.realtimeSinceStartup + 6f;
            while (Time.realtimeSinceStartup < until) { worst = Mathf.Max(worst, Time.unscaledDeltaTime); if (Time.unscaledDeltaTime > 1f / 50f) slow++; frames++; yield return null; }
            Info("I: dense board at rest for 6 s: " + frames + " frames, worst " + (worst * 1000f).ToString("0") + " ms, " + slow + " slower than 20 ms");
            yield return Both("I-dense-board");
            yield return PassUntil(s => ModeNow == "Attack", 10f, "the attack prompt");
            foreach (var n in new[] { "Grizzly Bears", "Raging Goblin", "Goblin Piker", "Hill Giant" })
            { var w = Mine(St, n); if (w != null) { yield return ClickCard(w, 0.3f, 0.1f); yield return Drive.Wait(0.2f); } }
            yield return ClickUi(Btn("bottomPill"), "confirm attackers", 0.4f, 0.2f);
            int mark = MarkCues();
            worst = 0f; slow = 0; frames = 0;
            float t1 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t1 < 20f && Phase(St ?? new JObject { ["game"] = new JObject() }).StartsWith("COMBAT"))
            {
                worst = Mathf.Max(worst, Time.unscaledDeltaTime); if (Time.unscaledDeltaTime > 1f / 50f) slow++; frames++;
                var s = St;
                if (s != null && Priority(s) && OkOn(s) && ModeNow == "None" && !DecisionOpen) yield return ClickUi(Btn("okButton"), "pass", 0.2f, 0.05f, s);
                if (DecisionOpen) { Drive.Call(Decisions, "SendAuto"); yield return Drive.Wait(0.3f); }
                yield return null;
            }
            yield return Drive.Wait(2f);
            Info("I: dense combat: " + frames + " frames, worst " + (worst * 1000f).ToString("0") + " ms, " + slow + " slower than 20 ms; cues " + string.Join(", ", CuesSince(mark)));
            yield return Snap("I-dense-after-combat");
            yield return End();
            // reduced motion: flight, a block, then a loss with no extra wait
            Settings.ReducedMotion = true;
            Note("reduced motion ON");
            yield return FlightRouteShort();
            yield return Fixture("I reduced block", Base(13, "ai", "COMBAT_DECLARE_ATTACKERS", 20, 20) +
                "aibattlefield=Grizzly Bears|Attacking;" + Many("Forest", 2) + "\nhumanbattlefield=Goblin Piker;" + Many("Mountain", 2) + "\n");
            yield return PassUntil(s => ModeNow == "Block", 15f, "the block prompt");
            yield return Begin("Step-9.11-I-Reduced-Block");
            yield return Drive.Wait(0.6f);
            if (Mine(St, "Goblin Piker") == null || Theirs(St, "Grizzly Bears") == null || ModeNow != "Block")
                Untested("I: the reduced-motion block (the fixture's block prompt did not come)");
            else
            {
                yield return Drag(Mine(St, "Goblin Piker"), () => CardScreen(Theirs(St, "Grizzly Bears")), 0.8f, Theirs(St, "Grizzly Bears").gameObject, 0.3f);
                yield return Drive.Wait(0.8f);
                yield return Park();
                yield return Snap("I-reduced-block-assigned");
                yield return ClickUi(Btn("bottomPill"), "confirm the block", 0.4f, 0.2f);
                int mk = MarkCues();
                yield return PassUntil(s => !Phase(s).StartsWith("COMBAT"), 15f, "combat");
                yield return Drive.Wait(1.5f);
                Info("I: reduced-motion clash cues " + string.Join(", ", CuesSince(mk)) + "; field " + Field(St));
                yield return Snap("I-reduced-block-after");
            }
            yield return End();
            // switching reduced motion on mid-attack: the blow still lands once
            yield return Fixture("I reduced loss", Base(14, "ai", "COMBAT_DECLARE_ATTACKERS", 2, 20) +
                "aibattlefield=Raging Goblin|Attacking;Grizzly Bears|Attacking;" + Many("Forest", 2) + "\nhumanbattlefield=" + Many("Mountain", 2) + "\n");
            yield return Begin("Step-9.11-I-Reduced-Loss");
            yield return LossTiming("I-reduced-loss", true);
            // an early exit: Back at once (the earned notices still come once)
            var back = Find<Button>(ResultScreen(), "Back");
            if (back != null) yield return ClickUi(back, "Back to menu (early)", 0.3f, 0.1f);
            yield return Drive.Wait(2.5f);
            Info("I: after an early exit: toasts " + string.Join(" | ", Object.FindObjectsByType<Text>(FindObjectsInactive.Exclude).Where(t => t.transform.parent != null && t.transform.parent.name == "Toast").Select(t => t.text)));
            yield return Snap("I-early-exit-menu");
            yield return End();
            Settings.ReducedMotion = false;
        }

        static IEnumerator FlightRouteShort()
        {
            yield return Fixture("I reduced flight", Base(12, "human", "MAIN1", 30, 20) +
                "humanbattlefield=Serra Ascendant;Serra Angel;Grizzly Bears;" + Many("Plains", 3) + "\naibattlefield=Cloudkin Seer;" + Many("Forest", 2) + "\n");
            yield return UntilOurPriority(8f);
            yield return Begin("Step-9.11-I-Reduced-Flight");
            yield return Drive.Wait(1.0f);
            var angel = Mine(St, "Serra Angel");
            float y0 = angel != null ? angel.transform.localPosition.z : 0f, spread = 0f;
            float until = Time.realtimeSinceStartup + 3.5f;
            while (Time.realtimeSinceStartup < until && angel != null) { spread = Mathf.Max(spread, Mathf.Abs(angel.transform.localPosition.z - y0)); yield return null; }
            Check(spread < 0.5f, "I: reduced motion: the flier holds a steady height (no drift: moved " + spread.ToString("0.00") + " units in 3.5 s)");
            yield return Snap("I-reduced-flight");
            yield return End();
        }

        // ================================================================== route E: four seats

        public static IEnumerator Four()
        {
            Note("=== E: four-player Commander (Review Neheb against three AIs)");
            yield return StartFromSetup("Review Neheb", null, true, 0, null, null, null);
            // a free mulligan (more than two players): Mulligan, then Keep 7 again, then a paid one: Keep 6
            float until = Time.realtimeSinceStartup + 150f;
            while (Time.realtimeSinceStartup < until && !OpeningShown)
            {
                var st0 = St;
                LogState();
                if (st0 != null && DecisionOpen) { yield return Drive.Wait(0.6f); AnswerOpen(true); }
                else if (st0 != null && WhoStarts(st0)) { yield return Drive.Wait(0.6f); yield return ClickAvatar(You, "ours (we go first)"); yield return Drive.Until(() => St != st0, 6f); }
                yield return null;
            }
            yield return Begin("Step-9.11-E-FreeMulligan");
            yield return Drive.Wait(1.0f);
            var before = St;
            yield return ClickUi(OpeningButton("Mulligan"), "Mulligan (free)", 0.5f, 0.2f);
            yield return Drive.Until(() => St != before && OpeningButton("Keep") != null && OpeningButton("Keep").interactable, 12f);
            yield return Drive.Wait(1.0f);
            Check(ButtonText(OpeningButton("Keep")).Contains("7") && Zone(Me(St), "Hand").Count == 7, "A: four players: the first redraw is free (Keep 7 again)");
            yield return Snap("A-free-mulligan");
            before = St;
            yield return ClickUi(OpeningButton("Mulligan"), "Mulligan (paid)", 0.5f, 0.2f);
            yield return Drive.Until(() => St != before && OpeningButton("Keep") != null && OpeningButton("Keep").interactable, 12f);
            yield return Drive.Wait(1.0f);
            Check(ButtonText(OpeningButton("Keep")).Contains("6"), "A: the second redraw costs one (Keep 6)");
            yield return ClickUi(OpeningButton("Keep"), "Keep 6", 0.4f, 0.2f);
            yield return Drive.Until(() => St != null && Message(St).StartsWith("Return"), 8f);
            var face = Opening.Root.GetComponentsInChildren<Button>(true).LastOrDefault(b => b.name == "Face");
            var s0 = St;
            yield return ClickUi(face, "a card for the bottom", 0.4f, 0.2f);
            yield return Drive.Until(() => St != s0, 4f);
            yield return ClickUi(OpeningButton("Confirm"), "Confirm 1 card", 0.4f, 0.2f);
            yield return Drive.Wait(1.5f);
            yield return Snap("A-four-waiting");
            yield return End();
            yield return ToFirstPriority(true);
            // the table: four attackers of ours, the AIs at 34, 40 and 46 life
            var st = St;
            var players = Players(st).OfType<JObject>().ToList();
            int me = players.FindIndex(p => p.Value<bool>("isYou"));
            var lives = new[] { 34, 40, 46 };
            var sb = new System.Text.StringBuilder();
            sb.Append("turn=12\nactiveplayer=p" + me + "\nactivephase=MAIN1\nremovesummoningsickness=true\n");
            int k = 0;
            for (int i = 0; i < players.Count; i++)
            {
                if (i == me)
                {
                    sb.Append("p" + i + "life=40\np" + i + "battlefield=Torch Fiend;Valley Dasher;Raging Goblin;Goblin Piker;" + Many("Mountain", 4) + "\np" + i + "library=" + Many("Mountain", 20) + "\n");
                    continue;
                }
                sb.Append("p" + i + "life=" + lives[k++ % 3] + "\np" + i + "battlefield=" + Many("Forest", 3) + "\np" + i + "library=" + Many("Forest", 20) + "\n");
            }
            yield return Fixture("E four seats", sb.ToString());
            yield return UntilOurPriority(10f);
            yield return Begin("Step-9.11-E-Attack");
            yield return PassUntil(s => ModeNow == "Attack", 10f, "the attack prompt");
            yield return Drive.Wait(1.0f);
            st = St;
            var opps = Opps(st);
            var first = opps.FirstOrDefault(p => p.Value<bool?>("chosen") == true) ?? opps[0];
            var second = opps.First(p => p.Value<int>("id") != first.Value<int>("id"));
            var third = opps.First(p => p.Value<int>("id") != first.Value<int>("id") && p.Value<int>("id") != second.Value<int>("id"));
            Note("E: attack prompt: " + Buttons());
            Check(TextOf("bannerText").Contains("New attackers face") && TextOf("bannerText").Contains(first.Value<string>("name")), "E: \"New attackers face " + first.Value<string>("name") + "\"");
            var fiend = Mine(st, "Torch Fiend");
            var dasher = Mine(st, "Valley Dasher");
            yield return ClickCard(fiend, 0.5f, 0.2f);
            yield return Drive.Wait(1.0f);
            Info("E: Torch Fiend assigned: tags " + Tags());
            yield return ClickAvatar(second.Value<int>("id"), "switch to " + second.Value<string>("name"), 0.7f);
            yield return Drive.Wait(1.0f);
            Check(TextOf("bannerText").Contains(second.Value<string>("name")) && Tags().Contains("Torch Fiend->" + first.Value<string>("name")),
                  "E: the portrait switch changes the banner only; Torch Fiend's tag still names " + first.Value<string>("name") + " (" + Tags() + ")");
            yield return Park();
            yield return Both("E-switched");
            yield return ClickCard(dasher, 0.5f, 0.2f);
            yield return Drive.Wait(1.0f);
            Check(Tags().Contains("Valley Dasher->" + second.Value<string>("name")), "E: Valley Dasher's tag names " + second.Value<string>("name") + " (" + Tags() + ")");
            yield return Park();
            yield return Both("E-split");
            // focus: the pointer on an attacker
            yield return HoverCard(Mine(St, "Torch Fiend"), 0.5f, 1.0f, "an attacker");
            yield return Snap("E-focus");
            Drive.Unhover();
            // deselect Torch Fiend (a click on an attacker of the chosen player takes it back): its tag goes
            yield return ClickAvatar(first.Value<int>("id"), "back to " + first.Value<string>("name"), 0.5f);
            yield return Drive.Wait(0.5f);
            yield return ClickCard(Mine(St, "Torch Fiend"), 0.5f, 0.2f);
            yield return Drive.Wait(0.8f);
            Check(!Tags().Contains("Torch Fiend"), "E: deselecting removes that tag (" + Tags() + ")");
            yield return ClickCard(Mine(St, "Torch Fiend"), 0.5f, 0.2f);
            yield return Drive.Wait(0.8f);
            Info("E: reselected: " + Tags());
            // crowding: all four, two at a third player
            yield return ClickAvatar(third.Value<int>("id"), "switch to " + third.Value<string>("name"), 0.6f);
            yield return Drive.Wait(0.6f);
            yield return ClickCard(Mine(St, "Raging Goblin"), 0.5f, 0.2f);
            yield return ClickCard(Mine(St, "Goblin Piker"), 0.5f, 0.2f);
            yield return Drive.Wait(1.0f);
            Info("E: four attackers: tags " + Tags());
            yield return Park();
            yield return Both("E-crowded");
            // Cancel: every tag goes
            var sc = St;
            yield return ClickUi(Btn("topPill"), "Cancel Attacks", 0.5f, 0.2f);
            yield return Drive.Until(() => St != sc, 5f);
            yield return Drive.Wait(0.8f);
            Check(Tags().Length == 0, "E: Cancel Attacks removes every tag");
            // the split again, then confirm: both hits
            yield return ClickAvatar(first.Value<int>("id"), "switch to " + first.Value<string>("name"), 0.5f);
            yield return ClickCard(Mine(St, "Torch Fiend"), 0.4f, 0.2f);
            yield return ClickAvatar(second.Value<int>("id"), "switch to " + second.Value<string>("name"), 0.5f);
            yield return ClickCard(Mine(St, "Valley Dasher"), 0.4f, 0.2f);
            yield return Drive.Wait(0.8f);
            Info("E: split again: " + Tags());
            var lifeBefore = Players(St).OfType<JObject>().ToDictionary(p => p.Value<string>("name"), p => p.Value<int>("life"));
            int mark = MarkCues();
            yield return ClickUi(Btn("bottomPill"), "confirm attackers", 0.5f, 0.3f);
            yield return PassUntil(s => Phase(s) == "MAIN2" || !OurTurn(s), 25f, "combat");
            yield return Drive.Wait(1.5f);
            var lifeAfter = Players(St).OfType<JObject>().ToDictionary(p => p.Value<string>("name"), p => p.Value<int>("life"));
            Info("E: lives " + string.Join(", ", lifeAfter.Select(kv => kv.Key + " " + lifeBefore[kv.Key] + "->" + kv.Value)) + "; cues " + string.Join(", ", CuesSince(mark)));
            Check(lifeAfter[first.Value<string>("name")] == lifeBefore[first.Value<string>("name")] - 2 && lifeAfter[second.Value<string>("name")] == lifeBefore[second.Value<string>("name")] - 2,
                  "E: Torch Fiend hits " + first.Value<string>("name") + " and Valley Dasher hits " + second.Value<string>("name") + " (2 each)");
            Check(CuesSince(mark).Count(c => c.StartsWith("HIT")) == 2, "E: two independent impacts");
            yield return Snap("E-after");
            yield return End();
            // two players with one name: the tags use seats
            var players2 = Players(St).OfType<JObject>().ToList();
            var sb2 = new System.Text.StringBuilder();
            sb2.Append("turn=14\nactiveplayer=p" + me + "\nactivephase=MAIN1\nremovesummoningsickness=true\n");
            for (int i = 0; i < players2.Count; i++)
            {
                if (i == me) { sb2.Append("p" + i + "life=40\np" + i + "battlefield=Torch Fiend;Valley Dasher;" + Many("Mountain", 2) + "\np" + i + "library=" + Many("Mountain", 20) + "\n"); continue; }
                sb2.Append("p" + i + "life=30\np" + i + "name=Vesna\np" + i + "battlefield=" + Many("Forest", 2) + "\np" + i + "library=" + Many("Forest", 20) + "\n");
            }
            yield return Fixture("E duplicate names (every AI renamed Vesna)", sb2.ToString());
            yield return UntilOurPriority(10f);
            yield return Begin("Step-9.11-E-SameNames");
            yield return PassUntil(s => ModeNow == "Attack", 10f, "the attack prompt");
            yield return ClickCard(Mine(St, "Torch Fiend"), 0.5f, 0.2f);
            var o2 = Opps(St);
            yield return ClickAvatar(o2[1].Value<int>("id"), "switch to the second Vesna", 0.6f);
            yield return ClickCard(Mine(St, "Valley Dasher"), 0.5f, 0.2f);
            yield return Drive.Wait(1.0f);
            Info("E: same names: tags " + Tags());
            Check(Tags().Contains("Left") || Tags().Contains("Across") || Tags().Contains("Right"), "E: two players with one name: the tags give the seat");
            yield return Park();
            yield return Both("E-same-names");
            yield return HoverCard(Mine(St, "Torch Fiend"), 0.4f, 1.0f, "an attacker");
            Info("E: same names, focus: tags " + Tags());
            Drive.Unhover();
            yield return ClickUi(Btn("topPill"), "Cancel Attacks", 0.5f, 0.2f);
            yield return Drive.Wait(0.6f);
            yield return ClickUi(Btn("topPill"), "No Attacks", 0.5f, 0.2f);
            yield return End();
            // a four-player block: an AI with creatures, us low on life with a blocker; the AI's own attack
            var players3 = Players(St).OfType<JObject>().ToList();
            int left = (me + 1) % players3.Count;
            var sb3 = new System.Text.StringBuilder();
            sb3.Append("turn=16\nactiveplayer=p" + left + "\nactivephase=MAIN1\nremovesummoningsickness=true\n");
            for (int i = 0; i < players3.Count; i++)
            {
                if (i == me) { sb3.Append("p" + i + "life=5\np" + i + "battlefield=Hill Giant;" + Many("Mountain", 2) + "\np" + i + "library=" + Many("Mountain", 20) + "\n"); continue; }
                if (i == left) { sb3.Append("p" + i + "life=40\np" + i + "battlefield=Grizzly Bears;Centaur Courser;Craw Wurm;" + Many("Forest", 3) + "\np" + i + "library=" + Many("Forest", 20) + "\n"); continue; }
                sb3.Append("p" + i + "life=40\np" + i + "battlefield=" + Many("Forest", 2) + "\np" + i + "library=" + Many("Forest", 20) + "\n");
            }
            yield return Fixture("E four-player block (the AI on our left decides its own attack)", sb3.ToString().Replace("activephase=MAIN1", "activephase=UPKEEP"));
            yield return Begin("Step-9.11-E-Block");
            bool blocked = false;
            float u2 = Time.realtimeSinceStartup + 60f;
            JObject seen = null;
            while (Time.realtimeSinceStartup < u2 && !blocked)
            {
                var s = St;
                LogState();
                if (s != null && s != seen)
                {
                    seen = s;
                    if (ModeNow == "Block")
                    {
                        Note("E: four-player block prompt: " + Describe(s) + "\n    combat " + Game(s)["combat"] + "\n    " + Buttons());
                        var incoming = Opps(s).SelectMany(p => Zone(p, "Battlefield")).Where(c => c.Value<bool?>("attacking") == true).ToList();
                        var giant = Mine(s, "Hill Giant");
                        var target = incoming.FirstOrDefault(c => (Game(s)["combat"] as JArray ?? new JArray()).OfType<JObject>()
                                        .Any(a => a.Value<int>("attackerId") == c.Value<int>("id") && a["defender"]?.Value<int?>("id") == You));
                        if (giant != null && target != null)
                        {
                            var tw = Live(target.Value<int>("id"));
                            yield return Drag(giant, () => CardScreen(tw), 0.8f, tw.gameObject, 0.3f);
                            yield return Drive.Wait(1.0f);
                            yield return Park();
                            yield return Both("E-four-block-assigned");
                            yield return ClickUi(Btn("bottomPill"), "confirm the block", 0.4f, 0.2f);
                            blocked = true;
                        }
                        else yield return ClickUi(Btn("bottomPill"), "no blocks", 0.4f, 0.2f, s);
                        continue;
                    }
                    if (DecisionOpen) { Drive.Call(Decisions, "SendAuto"); continue; }
                    if (Priority(s) && OkOn(s)) { yield return ClickUi(Btn("okButton"), "pass", 0.25f, 0.1f, s); continue; }
                }
                yield return null;
            }
            if (blocked)
            {
                yield return PassUntil(s => !Phase(s).StartsWith("COMBAT"), 20f, "the four-player combat");
                yield return Drive.Wait(1.5f);
                Info("E: after the four-player block: " + Field(St) + "; lives " + string.Join(", ", Players(St).OfType<JObject>().Select(p => p.Value<string>("name") + " " + p.Value<int>("life"))));
                yield return Snap("E-four-block-after");
            }
            else Untested("E: four-player block (the AI did not attack us within a minute)");
            yield return End();
        }

        static string Tags()
        {
            var tags = Drive.Get(B, "defenderTags") as Dictionary<int, RectTransform>;
            if (tags == null) return "";
            return string.Join(", ", tags.Where(kv => kv.Value != null && kv.Value.gameObject.activeInHierarchy)
                .Select(kv => Name(Live(kv.Key)) + "->" + kv.Value.GetComponentInChildren<Text>().text));
        }
    }
}
