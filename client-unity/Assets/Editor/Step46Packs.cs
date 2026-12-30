// Battle for the Planes - the Step 4.6 Packs review capture (handoff 2026-12-21-step-4-6-packs-implementation.md), on
// the disposable review sandbox only (ReviewSandbox.cs). It changes nothing in the game: it gives the sandbox player
// packs, sets a few counters (labelled FIXTURE in the logs), and drives the real Packs page, recording the Game view at
// native 1920 x 1080 and 1280 x 720, 60 fps, with the game's own sound taken from the AudioListener (Recorder41).
//
// Tools > Battle for the Planes > Review sandbox > Step 4.6 - Play and record the Packs
// Command line: Unity.exe -projectPath ... -executeMethod Planes.EditorTools.Step46Packs.Launch (records, puts back, quits)
// Output: %TEMP%/PlanesReviewSandbox/Step46 (outside the project: Unity empties its Temp folder).
//
// Input is labelled in every log line: SCRIPTED (the drawn pointer: enter, exit and clicks sent to the control, as
// Step 3.8 and 4.1 did), OS-CURSOR (the Windows cursor moved by SetCursorPos and read by Unity's own input module:
// the real raycast and enter/exit path, but no hand on the mouse) and FIXTURE (data set or injected by the tool).
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace Planes.EditorTools
{
    public static class Step46Packs
    {
        /// <summary>"-step46only inspect,wrapper" on the command line runs those routes only (inspect at both sizes) into
        /// Step46-inspect,wrapper. "os" adds the OS-cursor part to inspect (it moves the real mouse and needs Unity in front).
        /// Routes: main, inspect, strip, notices, crossset, lifecycle, calm, quick, muted, wrapper, audiooff.</summary>
        public static string Only
        {
            get
            {
                var a = Environment.GetCommandLineArgs();
                int i = Array.IndexOf(a, "-step46only");
                return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
            }
        }

        static bool Want(string route) => Only == null || Only.Split(',').Contains(route);
        public static bool WantOs => Want("os");

        public static string OutDir => Path.Combine(Path.GetTempPath(), "PlanesReviewSandbox", "Step46" + (Only != null ? "-" + Only : ""));
        const string KeyAuto = "planes.step46.auto", KeyQuit = "planes.step46.quit";

        [MenuItem("Tools/Battle for the Planes/Review sandbox/Step 4.6 - Play and record the Packs")]
        public static void AutoAll()
        {
            SessionState.SetString(KeyAuto, "all");
            ReviewSandbox.PlayInSandbox();
        }

        [MenuItem("Tools/Battle for the Planes/Review sandbox/Step 4.6 - Record the Packs (in Play)")]
        public static void RecordNow()
        {
            if (!InSandbox()) { Debug.LogError("Step46: this runs on the disposable review sandbox only (" + ReviewSandbox.Describe() + ")."); return; }
            Directory.CreateDirectory(OutDir);
            Runner.Go("step46", Everything());
        }

        public static void Launch()
        {
            SessionState.SetString(KeyQuit, "1");
            SessionState.SetFloat("planes.step46.launched", (float)EditorApplication.timeSinceStartup);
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
                Debug.Log("Step46: done, product name \"" + PlayerSettings.productName + "\"; quitting.");
                AssetDatabase.SaveAssets();
                EditorApplication.Exit(0);
                return;
            }
            // a command-line run never hangs: after 50 minutes everything is put back and the editor quits
            if (SessionState.GetString(KeyQuit, "") == "1" && EditorApplication.timeSinceStartup - SessionState.GetFloat("planes.step46.launched", 0f) > 3000.0)
            {
                Debug.LogError("Step46: still running after 50 minutes: putting everything back and quitting.");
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
            if (!InSandbox()) { Debug.LogError("Step46: not in the sandbox (" + ReviewSandbox.Describe() + "): nothing run."); return; }
            Directory.CreateDirectory(OutDir);
            Runner.Go("step46 auto", Everything());
        }

        static IEnumerator Everything()
        {
            foreach (var f in Directory.GetFiles(OutDir, "*", SearchOption.AllDirectories)) try { File.Delete(f); } catch (Exception) { }
            Directory.CreateDirectory(Path.Combine(OutDir, "stills"));
            File.WriteAllText(Path.Combine(OutDir, "sandbox.txt"), ReviewSandbox.Describe() + "\ncommit: " + Commit() + "\nstarted " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            Profile.Data.StarterDeck = "review sandbox";
            Settings.QuickPacks = false;
            Settings.RecordedPackAudio = true;
            R.Hooks(true);
            yield return R.Safe("data", R.FetchFixtureCards());
            foreach (var size in new[] { new Vector2Int(1920, 1080), new Vector2Int(1280, 720) })
            {
                if (Want("main")) yield return R.Safe("main " + size.y, R.Main(size));
                if (Want("inspect")) yield return R.Safe("inspect " + size.y, R.Inspect(size));
                if (Want("strip")) yield return R.Safe("strip " + size.y, R.Strip(size));
                if (Want("notices")) yield return R.Safe("notices " + size.y, R.Notices(size));
            }
            var hd = new Vector2Int(1920, 1080);
            if (Want("crossset")) yield return R.Safe("crossset", R.CrossSet(hd));
            if (Want("lifecycle")) yield return R.Safe("lifecycle", R.Lifecycle(hd));
            if (Want("calm")) yield return R.Safe("calm", R.Calm(hd));
            if (Want("quick")) yield return R.Safe("quick", R.Quick(hd));
            if (Want("muted")) yield return R.Safe("muted", R.Muted(hd));
            if (Want("wrapper")) yield return R.Safe("wrapper", R.Wrapper(hd));
            if (Want("audiooff")) yield return R.Safe("audiooff", R.AudioOff(hd));
            R.Hooks(false);
            Settings.ReducedMotion = false;
            Settings.QuickPacks = false;
            Settings.RecordedPackAudio = true;
            Settings.SoundVolume = Settings.SoundNames.Length - 1;
            File.WriteAllLines(Path.Combine(OutDir, "results.txt"), R.Results);
            File.WriteAllText(Path.Combine(OutDir, "auto-done.txt"), "all " + DateTime.Now.ToString("HH:mm:ss"));
            if (SessionState.GetString(KeyQuit, "") == "1")
            {
                SessionState.SetString(KeyQuit, "done");
                EditorApplication.delayCall += ReviewSandbox.PutBack;
            }
        }

        static string Commit()
        {
            try
            {
                string git = Path.Combine(Application.dataPath, "..", "..", ".git");
                if (File.Exists(git)) git = File.ReadAllText(git).Trim().Substring("gitdir: ".Length);      // a git worktree
                string head = File.ReadAllText(Path.Combine(git, "HEAD")).Trim();
                if (!head.StartsWith("ref: ")) return head;
                string rf = head.Substring(5);
                string loose = Path.Combine(git, rf);
                return rf + " " + (File.Exists(loose) ? File.ReadAllText(loose).Trim() : "(packed)");
            }
            catch (Exception e) { return "unknown (" + e.Message + ")"; }
        }
    }

    // ====================================================================== the routes

    static class R
    {
        public static readonly List<string> Results = new List<string>();
        static readonly List<string> Log = new List<string>();
        static float t0;
        static Recorder41 rec;
        static string sizeTag = "1080";
        const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static MainMenu Menu => Drive.Menu;
        static RectTransform Content => Drive.Get(Menu, "content") as RectTransform;
        static object Opening => Drive.Get(Menu, "opening");

        // ---------------------------------------------------------------- logging

        static void Note(string what)
        {
            string line = (Time.unscaledTime - t0).ToString("000.000") + "  f" + (rec != null ? rec.Frames : -1) + "  " + what;
            Log.Add(line);
            try { File.AppendAllText(Path.Combine(Step46Packs.OutDir, "progress.txt"), line + "\n"); } catch (Exception) { }
        }

        static void Check(bool ok, string what)
        {
            string line = (ok ? "PASS " : "FAIL ") + sizeTag + "  " + what;
            Results.Add(line);
            Note(line);
        }

        static void Untested(string what) { Results.Add("UNTESTED " + sizeTag + "  " + what); Note("UNTESTED " + what); }

        static string Still(string name)
        {
            string file = sizeTag + "-" + name + ".png";
            if (rec != null) rec.StillNext(Path.Combine(Step46Packs.OutDir, "stills", file));
            else ScreenCapture.CaptureScreenshot(Path.Combine(Step46Packs.OutDir, "stills", file));
            Note("still " + file);
            return file;
        }

        static IEnumerator StillWritten()
        {
            yield return null;
            if (rec != null) yield return Drive.Until(() => rec.PendingStills == 0, 3f, "the still on disk");
            else yield return Drive.Wait(0.3f);
        }

        public static void Hooks(bool on)
        {
            if (on)
            {
                MainMenu.PackTrace = s => Note("[game] " + s);
                var inner = Profile.Notify;
                if (!(inner?.Target is Spy)) Profile.Notify = new Spy { Inner = inner }.Say;
            }
            else
            {
                MainMenu.PackTrace = null;
                MainMenu.Peek = null;
                if (Profile.Notify?.Target is Spy spy) Profile.Notify = spy.Inner;
            }
        }

        sealed class Spy
        {
            public Action<string, Color> Inner;
            public void Say(string t, Color c) { Note("[toast said at once] " + t); Inner?.Invoke(t, c); }
        }

        static int ToastsOnScreen()
        {
            int n = 0;
            foreach (var rt in UnityEngine.Object.FindObjectsByType<RectTransform>(FindObjectsInactive.Exclude))
                if (rt.name == "Toasts") n += rt.Cast<Transform>().Count(t => t.gameObject.activeInHierarchy);
            return n;
        }

        // ---------------------------------------------------------------- helpers

        static T Find<T>(Transform under, string name) where T : Component
        {
            if (under == null) return null;
            T found = null;
            foreach (var t in under.GetComponentsInChildren<T>(true)) if (t.gameObject.name == name && t.gameObject.activeInHierarchy) found = t;
            return found;
        }

        static void ShowPacks(string product)
        {
            Drive.Set(Menu, "packSet", product);
            Drive.Call(Menu, "ShowPage", Enum.Parse(typeof(MainMenu).GetNestedType("Page", BindingFlags.NonPublic), "Packs"));
        }

        static string Centre() { return Drive.Get(Menu, "packSet") as string; }

        static string Counts()
        {
            var d = Profile.Data.Packs.Where(kv => kv.Value > 0).Select(kv => kv.Key + " x" + kv.Value).ToList();
            return d.Count == 0 ? "no packs" : string.Join(", ", d);
        }

        static void GivePacks(params string[] spec)
        {
            Profile.Data.Packs.Clear();
            for (int i = 0; i + 1 < spec.Length; i += 2) Profile.Data.Packs[spec[i]] = int.Parse(spec[i + 1]);
            Profile.Save();
            Note("FIXTURE packs: " + Counts());
        }

        /// <summary>The counters the summary depends on, set so the same notes come every run: "Open a pack" and "Open
        /// 10 packs" on the next opening, "Open a mythic rare" already done, and the uncommon track one pack from its wildcard
        /// when asked.</summary>
        static void Counters(bool firstPacks, int trackU)
        {
            var d = Profile.Data;
            if (firstPacks)
            {
                d.Achieved.Remove("first_pack");
                d.Achieved.Remove("packs10");
                d.Stats["packsOpened"] = 9;
                if (!d.Achieved.Contains("mythic1")) d.Achieved.Add("mythic1");
            }
            else
            {
                foreach (var id in new[] { "first_pack", "packs10", "mythic1" }) if (!d.Achieved.Contains(id)) d.Achieved.Add(id);
                d.Stats["packsOpened"] = Math.Max(10, Profile.Stat("packsOpened"));
            }
            if (trackU >= 0) d.TrackUncommon = trackU;
            d.TrackRare = Math.Min(d.TrackRare, Profile.TrackEvery - 3);
            Profile.Save();
            Note("FIXTURE counters: packsOpened " + Profile.Stat("packsOpened") + ", first_pack/packs10 " + (firstPacks ? "not yet" : "done") +
                 ", mythic1 done, uncommon track " + d.TrackUncommon + "/" + Profile.TrackEvery + ", rare track " + d.TrackRare + "/" + Profile.TrackEvery);
        }

        /// <summary>Runs one route; an exception ends that route only (logged as FAIL), tidies up, and the next one runs.</summary>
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
                    Results.Add("FAIL " + name + "  the route stopped: " + e.GetType().Name + ": " + e.Message);
                    Debug.LogError("Step46: " + name + " stopped: " + e);
                    Note("STOPPED: " + e);
                    break;
                }
                if (cur is IEnumerator nested) stack.Push(nested);
                else yield return cur;
            }
            MainMenu.Peek = null;
            Trace(null);
            for (int i = 0; i < 4 && Menu != null && Drive.Get(Menu, "layers") is LayerStack ls && ls.Count > 0; i++) ls.Pop();
            if (rec != null) { try { rec.End(); } catch (Exception) { } rec = null; File.WriteAllLines(Path.Combine(Step46Packs.OutDir, "route-" + name.Replace(' ', '-') + "-stopped.txt"), Log); }
            Drive.Release();
            yield return Drive.Wait(1f);
        }

        static IEnumerator Begin(string file, Vector2Int size, bool calm, bool muted, bool quick = false)
        {
            Log.Clear();
            sizeTag = size.y.ToString();
            Settings.ReducedMotion = calm;
            Settings.SoundVolume = muted ? 0 : Settings.SoundNames.Length - 1;
            Settings.QuickPacks = quick;
            Step38Route.GameView(size.x, size.y);
            yield return Drive.Wait(1.2f);
            Drive.InputOn(false);
            Pointer.Show();
            Pointer.Position = new Vector2(Screen.width * 0.62f, Screen.height * 0.30f);
            rec = null;
            if (file != null)
            {
                rec = new GameObject("Step46 recorder").AddComponent<Recorder41>();
                rec.Begin(Path.Combine(Step46Packs.OutDir, file));
            }
            t0 = Time.unscaledTime;
            var canvas = Content != null ? Content.GetComponentInParent<Canvas>() : null;
            Note((file != null ? "recording " + file : "not recorded") + " at " + Screen.width + "x" + Screen.height + " (canvas scale " +
                 (canvas != null ? canvas.scaleFactor.ToString("0.000") : "?") + "), reduced motion " + (calm ? "on" : "off") +
                 ", sound effects " + Settings.SoundNames[Settings.SoundVolume] + ", quick openings " + (quick ? "on" : "off") +
                 ", recorded pack audio " + (Settings.RecordedPackAudio ? "on" : "off") + "; packs: " + Counts() + "; centre " + Centre());
            Check(Screen.width == size.x && Screen.height == size.y, "Game view renders natively at " + size.x + "x" + size.y + " (got " + Screen.width + "x" + Screen.height + ")");
        }

        static IEnumerator End(string logName)
        {
            yield return StillWritten();
            Trace(null);
            Drive.Unhover();
            if (rec != null)
            {
                rec.End();
                Note("stopped: " + rec.Frames + " frames at 60 fps (" + rec.Unique + " rendered), track " + rec.Summary);
            }
            var lines = new List<string>(Log);
            if (rec != null) { lines.Add(""); lines.Add("sound onsets in the recorded track (seconds, peak dBFS):"); lines.AddRange(rec.Onsets()); }
            File.WriteAllLines(Path.Combine(Step46Packs.OutDir, logName), lines);
            rec = null;
            Drive.Release();
            yield return Drive.Wait(0.5f);
        }

        // ---------------------------------------------------------------- the inspection, frame by frame (Step 4.8)

        static StringBuilder trace;
        static string traceName;
        static int tracedFrame;
        static bool osPointer;
        static readonly List<RaycastResult> hits = new List<RaycastResult>();

        /// <summary>Starts a frame-by-frame record of what the card preview depends on (null: writes it and stops).</summary>
        static void Trace(string name)
        {
            Canvas.willRenderCanvases -= TraceFrame;
            if (trace != null) File.WriteAllText(Path.Combine(Step46Packs.OutDir, traceName), trace.ToString());
            trace = null;
            osPointer = false;
            osRests = null;
            if (name == null) return;
            traceName = name;
            tracedFrame = -1;
            trace = new StringBuilder("seconds,clip frame,Unity in front,event system focused,input module,pointer source,pointer x,pointer y,real mouse x,real mouse y," +
                                      "card hit,hover,shown,turned,last turn done,can be looked at,dwell s,opacity,print,panel\n");
            Canvas.willRenderCanvases += TraceFrame;
        }

        static string Quote(string t) { return "\"" + (t ?? "").Replace("\"", "'") + "\""; }

        static void TraceFrame()
        {
            var o = Opening;
            if (trace == null || o == null || Time.frameCount == tracedFrame) return;
            tracedFrame = Time.frameCount;
            if (!InFront || osRests != null && ((Vector2)Input.mousePosition - osRests.Value).magnitude > 3f) osLost = true;
            Vector2 mouse = Input.mousePosition, at = osPointer ? mouse : Pointer.Position;
            var es = EventSystem.current;
            object hover = Drive.Get(o, "hover"), shown = Drive.Get(o, "shown");
            var preview = Drive.Get(o, "preview") as RectTransform;
            var fade = Drive.Get(o, "previewFade") as CanvasGroup;
            string hit = "";
            if (es != null)
            {
                hits.Clear();
                es.RaycastAll(new PointerEventData(es) { position = at }, hits);
                if (hits.Count > 0)
                {
                    var on = Cards(o).Cast<object>().FirstOrDefault(c => F<RectTransform>(c, "Body") is RectTransform b && b != null && hits[0].gameObject.transform.IsChildOf(b));
                    hit = on != null ? NameOf(on) : "(" + hits[0].gameObject.name + ")";
                }
            }
            string Box(string part) => preview != null && preview.Find(part) is RectTransform rt ? S(Ref(rt)) : "";
            trace.Append((Time.unscaledTime - t0).ToString("0.000")).Append(',').Append(rec != null ? rec.Frames : -1).Append(',')
                 .Append(UnityEditorInternal.InternalEditorUtility.isApplicationActive ? "yes" : "no").Append(',').Append(es != null && es.isFocused ? "yes" : "no").Append(',')
                 .Append(Drive.InputState()).Append(',').Append(osPointer ? "OS cursor" : "scripted").Append(',')
                 .Append(at.x.ToString("0")).Append(',').Append(at.y.ToString("0")).Append(',').Append(mouse.x.ToString("0")).Append(',').Append(mouse.y.ToString("0")).Append(',')
                 .Append(Quote(hit)).Append(',').Append(Quote(hover != null ? NameOf(hover) : "")).Append(',').Append(Quote(shown != null ? NameOf(shown) : "")).Append(',')
                 .Append(hover != null && F<bool>(hover, "Turned") ? "yes" : "no").Append(',').Append((bool)Drive.Get(o, "lastDone") ? "yes" : "no").Append(',')
                 .Append(hover != null && (bool)Drive.Call(o, "CanInspect", hover) ? "yes" : "no").Append(',')
                 .Append(hover != null ? ((float)Drive.Get(o, "real") - (float)Drive.Get(o, "hoverSince")).ToString("0.000") : "").Append(',')
                 .Append(fade != null ? fade.alpha.ToString("0.00") : "").Append(',').Append(Quote(Box("Big"))).Append(',').Append(Quote(Box("Info"))).Append('\n');
        }

        /// <summary>Holds the pointer on a card and counts the frames its preview is missing.</summary>
        static IEnumerator Hold(object o, object card, float seconds, Action<int, int> counted)
        {
            int frames = 0, lost = 0;
            float until = Time.unscaledTime + seconds;
            while (Time.unscaledTime < until)
            {
                frames++;
                if (Drive.Get(o, "shown") != card || !(Drive.Get(o, "previewFade") is CanvasGroup g) || g.alpha < 0.99f) lost++;
                yield return null;
            }
            counted(frames, lost);
        }

        // ---------------------------------------------------------------- the opening, read

        static IList Cards(object o) { return (IList)Drive.Get(o, "cards"); }
        static T F<T>(object card, string name) { return (T)card.GetType().GetField(name).GetValue(card); }
        static bool Hidden(object card) { return (bool)card.GetType().GetProperty("Hidden").GetValue(card); }
        static string StepOf(object o) { return Drive.Get(o, "step").ToString(); }
        static Button Action(object o, string name) { return Find<Button>((RectTransform)Drive.Get(o, "buttons"), name); }
        static string NameOf(object card) { return F<JObject>(card, "Data").Value<string>("name"); }

        static string Describe(object card)
        {
            var d = F<JObject>(card, "Data");
            string wild = WildcardArt.Of(d);
            return (Hidden(card) ? "[last] " : "") + d.Value<string>("name") + " (" + (wild != null ? wild + " wildcard" : d.Value<string>("rarity")) +
                   ", cost " + (d.Value<string>("manaCost") ?? "-") + (d["power"] != null ? ", " + d["power"] + "/" + d["toughness"] : "") +
                   (d["loyalty"] != null ? ", loyalty " + d["loyalty"] : "") + ", " + (d.Value<string>("typeLine") ?? "") +
                   (F<bool>(card, "First") ? ", first copy" : ", repeat copy") + ", rules " + (d.Value<string>("text") ?? "").Length + " chars)";
        }

        /// <summary>A rect on screen in 1920 x 1080 reference pixels from the top left (what the briefs measure).</summary>
        static Rect Ref(RectTransform rt)
        {
            var c = new Vector3[4];
            rt.GetWorldCorners(c);
            float k = 1080f / Screen.height;
            return Rect.MinMaxRect(c[0].x * k, (Screen.height - c[1].y) * k, c[2].x * k, (Screen.height - c[0].y) * k);
        }

        static string S(Rect r) { return "x " + r.xMin.ToString("0") + "-" + r.xMax.ToString("0") + ", y " + r.yMin.ToString("0") + "-" + r.yMax.ToString("0"); }

        static CanvasGroup HeadingFade(object o) { return Drive.Get(o, "headingFade") as CanvasGroup; }

        static string HeadingText(object o)
        {
            var layer = Drive.Get(o, "headingLayer") as RectTransform;
            if (layer == null) return "(none)";
            return string.Join(" / ", layer.GetComponentsInChildren<Text>(true).Select(t => t.text));
        }

        static float PlateAlpha()
        {
            var plate = Content != null ? Content.Find("SetLogo") : null;
            var g = plate != null ? plate.GetComponent<CanvasGroup>() : null;
            return plate == null ? -1f : g != null ? g.alpha : 1f;
        }

        static string PlateText()
        {
            var plate = Content != null ? Content.Find("SetLogo") : null;
            if (plate == null) return "(no plate)";
            return string.Join(" / ", plate.GetComponentsInChildren<Text>(true).Select(t => t.text.Replace("\u200A", "").Replace("\u2009", "")));
        }

        // ---------------------------------------------------------------- reward summary, read

        static RectTransform Summary()
        {
            var holder = Drive.Get(Menu, "noticePanel") as RectTransform;
            return holder != null && holder.gameObject.activeInHierarchy ? holder : null;
        }

        static string SummaryText(RectTransform s)
        {
            return s == null ? "(none)" : string.Join(" | ", s.GetComponentsInChildren<Text>(true).Select(t => t.text));
        }

        /// <summary>Watches the summary from now: when it appears (after the page settled), how long it stays, whether a
        /// change of selection at changeAt seconds keeps it. Logs PASS/FAIL.</summary>
        static IEnumerator WatchSummary(float returnAt, float changeAt, string changeTo, int expectRows, string label)
        {
            float start = Time.unscaledTime;
            yield return Drive.Until(() => Summary() != null || Time.unscaledTime - start > 3f, 4f);
            var s = Summary();
            if (s == null) { Check(expectRows == 0, label + ": no summary (expected " + (expectRows == 0 ? "none" : expectRows + " rows") + ")"); yield break; }
            float shownAt = Time.unscaledTime;
            var refRect = Ref(s);
            Note("summary appears " + (shownAt - returnAt).ToString("0.00") + " s after the opening closed: " + SummaryText(s) + " at " + S(refRect));
            Check(expectRows < 0 || s.GetComponentsInChildren<Text>(true).Count(t => t.name.StartsWith("Row")) == expectRows, label + ": " + expectRows + " rows (" + SummaryText(s) + ")");
            Check(Mathf.Abs(refRect.xMin - 56f) < 2f && Mathf.Abs(1080f - refRect.yMax - 72f) < 2f && Mathf.Abs(refRect.width - 510f) < 2f,
                  label + ": at left 56, bottom 72, width 510 (" + S(refRect) + ")");
            yield return Drive.Wait(0.4f);
            Still(label + "-summary");
            object first = s;
            if (changeAt > 0f && changeTo != null)
            {
                yield return Drive.Until(() => Time.unscaledTime - shownAt >= changeAt, 5f);
                var side = Find<Button>(Content, "Pack" + changeTo);
                if (side != null)
                {
                    yield return Drive.MoveTo(side, 0.35f);
                    Note("SCRIPTED: select " + changeTo + " during the summary");
                    yield return Drive.Click(side, PointerEventData.InputButton.Left, 0.05f);
                    yield return Drive.Wait(0.3f);
                    Check(Summary() != null && (object)Summary() == first, label + ": changing the selection keeps the same summary (no replay, no restart); centre " + Centre());
                    Still(label + "-summary-after-select");
                }
                else Note("no side pack " + changeTo + " to select");
            }
            yield return Drive.Until(() => Summary() == null || (object)Summary() != first, 8f, "the summary to finish");
            float len = Time.unscaledTime - shownAt;
            if (Summary() != null)
            {
                var p2 = Summary();
                Note("the next page took its place in the same spot: " + SummaryText(p2));
                Check(Mathf.Abs(Ref(p2).xMin - 56f) < 2f && Mathf.Abs(1080f - Ref(p2).yMax - 72f) < 2f, label + ": the rest pages in place (" + SummaryText(p2) + ")");
                yield return Drive.Wait(0.5f);
                Still(label + "-page2");
            }
            Check(len > 3.7f && len < 4.4f, label + ": summary on screen " + len.ToString("0.00") + " s (4 s with its fades)");
            yield return Drive.Until(() => Summary() == null, 6f);
            yield return Drive.Wait(0.6f);
            Check(Summary() == null, label + ": nothing repeats after it");
        }

        // ---------------------------------------------------------------- fixture card data from the engine

        static readonly Dictionary<string, JObject> engineCards = new Dictionary<string, JObject>();
        static readonly string[] FixtureNames =
        {
            "Pyrewood Gearhulk", "Momentum Breaker", "Rocketeer Boostbuggy", "Rangers' Refueler",
            "Chandra, Spark Hunter", "Captain Howler, Sea Scourge", "Zahur, Glory's Past", "Mendicant Core, Guidelight",
        };

        /// <summary>Asks the engine (card_search, exact name, set DFT) for each fixture card as it sends cards to the
        /// client: the same CardCatalog.json a pack uses, so a Vehicle's power and toughness are the engine's own.</summary>
        public static IEnumerator FetchFixtureCards()
        {
            sizeTag = "data";
            int tag = 46000;
            var want = new Dictionary<int, string>();
            MainMenu.Peek = m =>
            {
                if (m.Value<string>("type") != "cards") return false;
                int t = m.Value<int?>("tag") ?? -1;
                string name;
                if (!want.TryGetValue(t, out name)) return false;
                var cards = m["cards"] as JArray;
                var hit = cards?.OfType<JObject>().FirstOrDefault(c => c.Value<string>("name") == name);
                if (hit != null) engineCards[name] = hit;
                return true;
            };
            foreach (var n in FixtureNames)
            {
                want[++tag] = n;
                Drive.Raw(new { type = "card_search", q = "!\"" + n + "\"", set = "DFT", unowned = true, legalOnly = false, limit = 10, tag });
            }
            yield return Drive.Until(() => engineCards.Count >= FixtureNames.Length, 15f, "the fixture cards");
            if (engineCards.Count < FixtureNames.Length)
            {
                // the exact-name syntax may differ: ask by plain name
                foreach (var n in FixtureNames.Where(x => !engineCards.ContainsKey(x)))
                {
                    want[++tag] = n;
                    Drive.Raw(new { type = "card_search", q = n, set = "DFT", unowned = true, legalOnly = false, limit = 30, tag });
                }
                yield return Drive.Until(() => engineCards.Count >= FixtureNames.Length, 15f, "the fixture cards (by name)");
            }
            MainMenu.Peek = null;
            foreach (var n in FixtureNames)
            {
                JObject c;
                if (!engineCards.TryGetValue(n, out c)) { Results.Add("FAIL data  engine has no card data for " + n); continue; }
                Results.Add("INFO data  engine card " + n + ": cost " + c.Value<string>("manaCost") + ", " + c.Value<string>("typeLine") +
                            (c["power"] != null ? ", power/toughness " + c["power"] + "/" + c["toughness"] : ", no power/toughness") +
                            (c["loyalty"] != null ? ", loyalty " + c["loyalty"] : ""));
            }
            JObject b, r;
            Results.Add((engineCards.TryGetValue("Rocketeer Boostbuggy", out b) && (string)b["power"] == "3" && (string)b["toughness"] == "2" ? "PASS" : "FAIL") +
                        " data  Rocketeer Boostbuggy sent as 3/2 by the engine (its card rules: PT:3/2)");
            Results.Add((engineCards.TryGetValue("Rangers' Refueler", out r) && (string)r["power"] == "3" && (string)r["toughness"] == "3" ? "PASS" : "FAIL") +
                        " data  Rangers' Refueler sent as 3/3 by the engine (its card rules: PT:3/3)");
        }

        // ---------------------------------------------------------------- one opening

        /// <summary>Opens the product in the middle of the strip with the drawn pointer. mode: "full" (the recorded
        /// turns, the last card clicked after a pause), "skip" (Skip to end during the deal, then Reveal all), "all"
        /// (Reveal all once down). inspect: a list of cards to look at (null: the longest rules). replace: the pack's
        /// answer swapped for these cards before the game sees it (FIXTURE). Returns through `closedAt`.</summary>
        static float closedAt;

        static IEnumerator OpenOne(string product, string label, string mode, Func<object, IEnumerable<object>> inspect = null, JArray replace = null,
                                   string expectHeading = null, bool pyrewood = false)
        {
            bool calm = Settings.ReducedMotion;
            int before = Profile.PackCount(product);
            var pack = Find<Button>(Content, "Pack" + product);
            if (pack == null) { Check(false, label + ": " + product + " in the strip"); yield break; }
            Check(Centre() == product, label + ": " + product + " selected; plate reads \"" + PlateText() + "\"");
            Check(!PlateText().Contains("/logo") && !PlateText().Contains("set/"), label + ": no art key on the plate");
            yield return Drive.MoveTo(pack, 0.5f, new Vector2(0, 40));
            Note("SCRIPTED: hover the " + product + " pack (" + before + " left)");
            yield return Drive.Wait(0.9f);
            var open = Find<Button>(Content, "OpenPack");
            yield return Drive.MoveTo(open, 0.4f);
            yield return Drive.Wait(0.2f);
            int toastsBefore = ToastsOnScreen();
            JObject held = null;
            if (replace != null)
                MainMenu.Peek = m =>
                {
                    if (m.Value<string>("type") != "pack" || held != null) return false;
                    held = m;
                    return true;
                };
            Note("SCRIPTED: press Open (" + product + ")");
            yield return Drive.Click(open, PointerEventData.InputButton.Left, 0.07f);
            object o = Opening;
            if (o == null) { Check(false, label + ": the opening starts"); MainMenu.Peek = null; yield break; }
            int tag = (int)Drive.Get(o, "Tag");
            if (replace != null)
            {
                yield return Drive.Until(() => held != null, 15f, "the engine's pack (held back)");
                MainMenu.Peek = null;
                var msg = (JObject)held.DeepClone();
                msg["cards"] = replace.DeepClone();
                Note("FIXTURE: the engine's answer for tag " + tag + " held back; its 8 cards replaced by the fixture cards (engine card data)");
                Drive.Call(Menu, "OnPackOpened", msg);
                Note("FIXTURE: the engine's own answer delivered again afterwards (a duplicate reply)");
                Drive.Call(Menu, "OnPackOpened", held);
            }
            yield return Drive.Until(() => (float)Drive.Get(o, "replyT") >= 0f, 20f, "the engine's pack");
            Note("engine answered at " + ((float)Drive.Get(o, "replyT")).ToString("0.000") + " s on the opening's clock; tear at " + ((float)Drive.Get(o, "tearAt")).ToString("0.000"));
            foreach (var c in Cards(o)) Note("  card " + F<int>(c, "Index") + ": " + Describe(c));
            yield return null;
            if (PackFront.For(product).Plain)
            {
                Still(label + "-pouch");
                yield return StillWritten();
                yield return Drive.Until(() => (float)Drive.Get(o, "timeline") >= (float)Drive.Get(o, "tearAt") + 0.3f, 8f, "the tear");
                Still(label + "-tear");
                yield return StillWritten();
            }
            var hf = HeadingFade(o);
            string ht = HeadingText(o);
            Note("heading \"" + ht + "\" alpha " + (hf != null ? hf.alpha.ToString("0.00") : "-") + ", plate alpha " + PlateAlpha().ToString("0.00"));
            if (expectHeading != null) Check(ht == expectHeading, label + ": the heading reads \"" + expectHeading + "\" (\"" + ht + "\")");
            if (calm) Check(hf != null && hf.alpha >= 0.99f, label + ": reduced motion: the heading is there on the first dealt frame (alpha " + (hf != null ? hf.alpha.ToString("0.00") : "-") + ")");
            if (mode == "skip")
            {
                float tearAt = (float)Drive.Get(o, "tearAt");
                yield return Drive.Until(() => (float)Drive.Get(o, "timeline") >= tearAt + 0.25f, 8f, "the tear");
                var sk = Action(o, "SkipToEnd");
                Note("SCRIPTED: press Skip to end (timeline " + ((float)Drive.Get(o, "timeline")).ToString("0.00") + ")");
                if (sk != null) { Pointer.Position = RectTransformUtility.WorldToScreenPoint(null, sk.transform.position); yield return Drive.Click(sk, PointerEventData.InputButton.Left, 0.05f); }
                yield return Drive.Wait(0.1f);
                var cs = Cards(o).Cast<object>().ToList();
                int faces = cs.Count(c => F<bool>(c, "Turned")), backs = cs.Count - faces;
                Check(faces == 7 && backs == 1 && cs.Where(c => !F<bool>(c, "Turned")).All(Hidden), label + ": recorded Skip leaves seven faces and one back, the rarest (" + faces + " faces, " + backs + " backs)");
                Check(hf != null && hf.alpha >= 0.99f, label + ": the heading is there after Skip (alpha " + (hf != null ? hf.alpha.ToString("0.00") : "-") + ")");
                Still(label + "-after-skip");
                Note("SCRIPTED: press Skip to end again (does nothing)");
                if (sk != null) yield return Drive.Click(sk, PointerEventData.InputButton.Left, 0.05f);
                yield return Drive.Wait(0.8f);
            }
            yield return Drive.Until(() => StepOf(o) != "Waiting" && StepOf(o) != "Opening", 20f, "the cards down");
            Note("all cards down (step " + StepOf(o) + "); heading alpha " + (hf != null ? hf.alpha.ToString("0.00") : "-") + ", plate alpha " + PlateAlpha().ToString("0.00") + ", toasts on screen " + ToastsOnScreen());
            Check(hf != null && hf.alpha >= 0.99f && PlateAlpha() <= 0.01f, label + ": the opened product's heading has taken the plate's place");
            if (mode == "full")
            {
                yield return Drive.Until(() => Cards(o).Cast<object>().All(c => Hidden(c) || F<bool>(c, "Turned")), 10f, "the other cards turned");
                Note("seven cards face up; the last one waits");
                yield return Drive.Wait(0.3f);
                Still(label + "-before-last");
                Check(ToastsOnScreen() == toastsBefore, label + ": no notice over the cards before the last turn (" + ToastsOnScreen() + " toasts)");
                // inspect a card in each row and the far right before the last turn
                var cs = Cards(o).Cast<object>().Where(c => !Hidden(c)).ToList();
                var picks = new List<object>();
                var bottomLeft = cs.Where(c => F<Vector2>(c, "Target").y < 0).OrderBy(c => F<Vector2>(c, "Target").x).FirstOrDefault();
                var farRight = cs.OrderByDescending(c => F<Vector2>(c, "Target").x).ThenByDescending(c => F<Vector2>(c, "Target").y).FirstOrDefault();
                if (bottomLeft != null) picks.Add(bottomLeft);
                if (farRight != null && farRight != bottomLeft) picks.Add(farRight);
                foreach (var p in picks) yield return InspectCard(o, p, label + "-pre-" + F<int>(p, "Index"), false);
                Drive.Unhover();
                yield return Drive.Wait(0.8f);
                var last = Cards(o).Cast<object>().FirstOrDefault(Hidden);
                var body = last != null ? F<RectTransform>(last, "Body") : null;
                yield return Drive.MoveTo(body, 0.5f);
                Note("SCRIPTED: over the last card");
                yield return Drive.Wait(0.6f);
                Check(Drive.Get(o, "preview") == null, label + ": face-down inspection stays blocked (no preview over the last card)");
                Note("SCRIPTED: click the last card: final reveal");
                yield return Drive.Click(body, PointerEventData.InputButton.Left, 0.07f);
            }
            else
            {
                yield return Drive.Wait(calm ? 0.8f : 0.5f);
                Still(label + "-dealt");
                var ra = Action(o, "RevealAll");
                yield return Drive.MoveTo(ra, 0.4f);
                Note("SCRIPTED: press Reveal all");
                yield return Drive.Click(ra, PointerEventData.InputButton.Left, 0.06f);
                Note("SCRIPTED: press Reveal all again (does nothing)");
                yield return Drive.Click(ra, PointerEventData.InputButton.Left, 0.05f);
            }
            yield return Drive.Until(() => StepOf(o) == "Finished", 12f, "every card face up");
            Note("every card face up: Continue offered; toasts on screen " + ToastsOnScreen());
            Check(ToastsOnScreen() == toastsBefore, label + ": no reward notice during the reveal (" + ToastsOnScreen() + " toasts on screen)");
            yield return Drive.Wait(0.9f);
            Still(label + "-revealed");
            var cards = Cards(o).Cast<object>().ToList();
            var looks = inspect != null ? inspect(o).ToList()
                : cards.Where(c => WildcardArt.Of(F<JObject>(c, "Data")) == null).OrderByDescending(c => (F<JObject>(c, "Data").Value<string>("text") ?? "").Length).Take(1).ToList();
            foreach (var c in looks) yield return InspectCard(o, c, label + "-inspect-" + Slug(NameOf(c)), true);
            if (pyrewood) yield return PyrewoodCheck(o, label);
            Drive.Unhover();
            yield return Drive.Wait(0.3f);
            Check(Drive.Get(o, "preview") == null, label + ": a fast exit takes the preview away");
            var cont = Action(o, "Continue");
            yield return Drive.MoveTo(cont, 0.5f);
            yield return Drive.Wait(0.2f);
            Still(label + "-continue");
            Note("SCRIPTED: press Continue (twice)");
            yield return Drive.Click(cont, PointerEventData.InputButton.Left, 0.06f);
            yield return Drive.Click(cont, PointerEventData.InputButton.Left, 0.04f);
            yield return Drive.Until(() => Opening == null, 8f, "the return to the strip");
            closedAt = Time.unscaledTime;
            yield return null;      // Destroy is done at the end of the frame the layer closed in
            Note("back on the Packs page: centre " + Centre() + " (" + Counts() + "), plate \"" + PlateText() + "\"");
            Check(Find<RectTransform>(Menu.GetType().GetField("layer", All).GetValue(Menu) as RectTransform, "OpenedProduct") == null, label + ": the heading went with the opening");
            Check(Profile.PackCount(product) == before - 1, label + ": exactly one " + product + " used (" + before + " -> " + Profile.PackCount(product) + ")");
        }

        static string Slug(string n) { return new string((n ?? "").Where(char.IsLetterOrDigit).ToArray()); }

        /// <summary>Hovers a turned card until its preview is up, checks the print and panel, takes a still and waits until
        /// it is written before leaving (Step 4.7: the 4.1 still was taken as the pointer left).</summary>
        static IEnumerator InspectCard(object o, object card, string still, bool afterReveal)
        {
            var body = F<RectTransform>(card, "Body");
            Drive.Unhover();
            yield return Drive.Wait(0.25f);
            bool noArt = still.Contains("CaptainHowler");
            object images = null;
            var inst = typeof(CardImages).GetProperty("Instance", All);
            if (noArt && inst != null)
            {
                // FIXTURE: the picture never arrives (no image service for this one inspection): the fallback shows
                images = inst.GetValue(null);
                var setter = inst.GetSetMethod(true);
                if (setter != null) { setter.Invoke(null, new object[] { null }); Note("FIXTURE: card pictures unavailable for this inspection (missing art)"); }
                else { var bf = typeof(CardImages).GetField("<Instance>k__BackingField", All); if (bf != null) { bf.SetValue(null, null); Note("FIXTURE: card pictures unavailable for this inspection (missing art)"); } }
            }
            yield return Drive.MoveTo(body, 0.45f);
            string name = WildcardArt.AsCard(F<JObject>(card, "Data")).Value<string>("name");
            Note("SCRIPTED: inspect " + Describe(card));
            float at = Time.unscaledTime;
            yield return Drive.Until(() => Drive.Get(o, "shown") == card && Drive.Get(o, "previewFade") is CanvasGroup g && g.alpha >= 0.99f, 3f, "the preview of " + name);
            float took = Time.unscaledTime - at;
            var preview = Drive.Get(o, "preview") as RectTransform;
            if (preview == null) { Check(false, still + ": preview of " + name + " shown"); yield break; }
            var big = preview.Find("Big") as RectTransform;
            var info = preview.Find("Info") as RectTransform;
            var title = info != null ? info.GetComponentsInChildren<Text>(true).FirstOrDefault(t => t.name == "Title") : null;
            var rules = info != null ? info.GetComponentsInChildren<Text>(true).Where(t => t.name.StartsWith("Rules")).ToList() : new List<Text>();
            var stats = info != null ? info.GetComponentsInChildren<Text>(true).FirstOrDefault(t => t.name == "Stats") : null;
            var foot = info != null ? info.GetComponentsInChildren<Text>(true).FirstOrDefault(t => t.name == "Footer") : null;
            var syms = info != null ? info.GetComponentsInChildren<Image>(true).Where(i => i.name.StartsWith("Sym")).Select(i => i.name.Substring(3)).ToList() : new List<string>();
            Rect rb = Ref(big), ri = Ref(info);
            var canvas = preview.GetComponentInParent<Canvas>();
            float px = rules.Count > 0 && canvas != null ? rules[0].fontSize * canvas.scaleFactor : 0f;
            Note("preview after " + took.ToString("0.00") + " s: print " + S(rb) + ", panel " + S(ri) + "; title \"" + (title != null ? title.text : "-") + "\"; " +
                 rules.Count + " paragraph(s) at " + px.ToString("0.0") + " screen px; symbols [" + string.Join(" ", syms) + "]; footer \"" + (foot != null ? foot.text : "-") +
                 "\"" + (stats != null ? ", stats \"" + stats.text + "\"" : ", no stats"));
            Check(title != null && title.text == name, still + ": print and panel are the hovered card (" + name + ")");
            Check(took >= 0.4f && took < 0.9f, still + ": the preview opens after the 450 ms dwell (" + took.ToString("0.00") + " s)");
            var screen = new Rect(0, 0, 1920f * Screen.width / Screen.height / (16f / 9f), 1080f);
            Check(rb.xMin >= 0 && ri.xMin >= 0 && rb.xMax <= screen.width && ri.xMax <= screen.width && ri.yMin >= 72f && ri.yMax <= 1080f && rb.yMin >= 72f,
                  still + ": print and panel inside the screen, under the tab bar");
            var heading = Find<RectTransform>(Drive.Get(o, "headingLayer") as RectTransform, "OpenedProduct");
            var act = Find<RectTransform>((RectTransform)Drive.Get(o, "buttons"), afterReveal ? "Continue" : "RevealAll");
            if (heading != null) Check(!Ref(heading).Overlaps(rb) && !Ref(heading).Overlaps(ri) || Ref(heading).xMax <= rb.xMin + 2f, still + ": clear of the heading (" + S(Ref(heading)) + ")");
            if (act != null) Check(!Ref(act).Overlaps(ri) && !Ref(act).Overlaps(rb), still + ": clear of " + act.name + " (" + S(Ref(act)) + ")");
            if (afterReveal) Check(Mathf.Abs(px - 24f * Screen.height / 1080f) < 0.6f, still + ": rules at " + px.ToString("0.0") + " px (16 at 720p, 24 at 1080p)");
            Check(info.GetComponentsInChildren<Graphic>(true).All(g => !g.raycastTarget) && big.GetComponentsInChildren<Graphic>(true).All(g => !g.raycastTarget), still + ": no raycast targets in the preview");
            var d = F<JObject>(card, "Data");
            bool isWild = WildcardArt.Of(d) != null;
            if (isWild) Check(stats == null && syms.Count == 0, still + ": a wildcard shows no card stats and no casting cost (symbols [" + string.Join(" ", syms) + "])");
            else if (d["power"] != null) Check(stats != null && stats.text == d.Value<string>("power") + " / " + d.Value<string>("toughness"), still + ": stats " + d["power"] + "/" + d["toughness"] + " from the engine shown");
            bool first = F<bool>(card, "First");
            Check(foot != null && foot.text.Contains("First copy") == first, still + ": footer \"" + (foot != null ? foot.text : "-") + "\" matches " + (first ? "a first copy" : "a repeat copy"));
            Still(still);
            yield return StillWritten();
            Check(Drive.Get(o, "shown") == card, still + ": the preview is still up when the still is written");
            if (noArt)
            {
                var pic = big.GetComponentsInChildren<RawImage>(true).FirstOrDefault(x => x.name == "Picture");
                var fb = big.GetComponentsInChildren<Text>(true).FirstOrDefault(x => x.name == "Name");
                Check(pic != null && pic.texture == null && fb != null && fb.text == name, still + ": with no picture the print shows the card's name (\"" + (fb != null ? fb.text : "-") + "\")");
                if (images != null)
                {
                    var setter = inst.GetSetMethod(true);
                    if (setter != null) setter.Invoke(null, new[] { images });
                    else typeof(CardImages).GetField("<Instance>k__BackingField", All)?.SetValue(null, images);
                }
            }
            // the pointer stays on the card well past the still, then leaves on purpose
            int held = 0, gone = 0;
            yield return Hold(o, card, afterReveal ? 1.2f : 0.5f, (f, l) => { held = f; gone = l; });
            Check(gone == 0, still + ": print and panel stay up until the pointer leaves (" + held + " frames, " + gone + " without them)");
        }

        /// <summary>Step 4.7: Boostbuggy, then the fully turned Pyrewood, print and panel together; exit; re-enter.</summary>
        static IEnumerator PyrewoodCheck(object o, string label)
        {
            var cards = Cards(o).Cast<object>().ToList();
            var boost = cards.FirstOrDefault(c => NameOf(c) == "Rocketeer Boostbuggy");
            var pyre = cards.FirstOrDefault(c => NameOf(c) == "Pyrewood Gearhulk");
            if (boost == null || pyre == null) { Note("no Boostbuggy/Pyrewood pair in this pack"); yield break; }
            Note("Pyrewood: last turn done " + Drive.Get(o, "lastDone") + ", Pyrewood turned " + F<bool>(pyre, "Turned") + ", landed " + F<bool>(pyre, "Landed"));
            if (Step46Packs.WantOs) yield return ToFront();
            yield return InspectCard(o, boost, label + "-pyrewood-1-boostbuggy", true);
            yield return InspectCard(o, pyre, label + "-pyrewood-2-pyrewood", true);
            Drive.Unhover();
            yield return Drive.Wait(0.3f);
            Check(Drive.Get(o, "preview") == null, label + ": Pyrewood preview gone on exit");
            yield return InspectCard(o, pyre, label + "-pyrewood-3-reenter", true);
            Drive.Unhover();
            yield return PhysicalPyrewood(o, boost, pyre, label);
        }

        // ---------------------------------------------------------------- the OS cursor

        [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);

        /// <summary>Unity has the front window and its event system reads the mouse.</summary>
        static bool InFront => UnityEditorInternal.InternalEditorUtility.isApplicationActive && EventSystem.current != null && EventSystem.current.isFocused;

        /// <summary>Set once Unity loses the front window while a real-mouse step runs: that step proves nothing.</summary>
        static bool osLost;

        /// <summary>Where the script left the real mouse (Unity's own place for it); null while it moves it.</summary>
        static Vector2? osRests;

        /// <summary>Brings Unity's Game view to the front (three tries; Windows only lets a program do it itself after a key).</summary>
        static IEnumerator ToFront()
        {
            var gvType = typeof(Editor).Assembly.GetType("UnityEditor.GameView");
            for (int i = 0; i < 3 && !InFront; i++)
            {
                if (i > 0) keybd_event(0x12, 0, 0, UIntPtr.Zero);
                SetForegroundWindow(System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle);
                if (i > 0) keybd_event(0x12, 0, 2, UIntPtr.Zero);
                if (gvType != null) EditorWindow.GetWindow(gvType, false, null, false).Focus();
                yield return Drive.Wait(0.4f);
            }
            osLost = !InFront;
            Note("Unity in front: " + (InFront ? "yes" : "no"));
        }

        /// <summary>A result of a real-mouse step: it counts only if Unity was in front all through it.</summary>
        static void OsCheck(bool ok, string what)
        {
            if (osLost || !InFront) Untested(what + " (Unity was not in front, or something else moved the mouse: no result)");
            else Check(ok, what);
        }
        struct POINT { public int X, Y; }

        /// <summary>The same Boostbuggy -> Pyrewood -> away -> back, with the Windows cursor (Unity's own input module
        /// raycasts it), and what a real mouse did to a scripted hover before and after Step 4.8. The cursor is put back
        /// where it was.</summary>
        static IEnumerator PhysicalPyrewood(object o, object boost, object pyre, string label)
        {
            if (!Step46Packs.WantOs) { Untested("OS-CURSOR Pyrewood (not asked for: it moves the real mouse)"); yield break; }
            POINT home;
            GetCursorPos(out home);
            var gvType = typeof(Editor).Assembly.GetType("UnityEditor.GameView");
            var gv = gvType != null ? EditorWindow.GetWindow(gvType, false, null, false) : null;
            if (gv == null) { Untested("OS-CURSOR: no Game view window"); yield break; }
            yield return ToFront();
            if (osLost) { Untested("OS-CURSOR Pyrewood: Unity could not be brought to the front"); yield break; }
            Drive.InputOn(true);
            Pointer.Hide();
            osPointer = true;
            Drive.Unhover();
            float ppp = EditorGUIUtility.pixelsPerPoint;
            var win = gv.position;
            // two probes give the map from Windows pixels to Unity's mouse position (again if a hand moved the mouse meanwhile)
            Vector2 a0 = new Vector2(win.x + win.width * 0.4f, win.y + win.height * 0.4f) * ppp, a1 = new Vector2(win.x + win.width * 0.6f, win.y + win.height * 0.6f) * ppp;
            Vector2 m0 = Vector2.zero, m1 = Vector2.zero;
            float sx = 0f, sy = 0f;
            for (int i = 0; i < 4; i++)
            {
                SetCursorPos((int)a0.x, (int)a0.y);
                yield return Drive.Wait(0.25f);
                m0 = Input.mousePosition;
                SetCursorPos((int)a1.x, (int)a1.y);
                yield return Drive.Wait(0.25f);
                m1 = Input.mousePosition;
                sx = (m1.x - m0.x) / (a1.x - a0.x); sy = (m1.y - m0.y) / (a1.y - a0.y);
                if (sx > 0.05f && sy < -0.05f && Mathf.Abs(sx + sy) < 0.05f * sx) break;       // one scale both ways, y upside down
                Note("OS-CURSOR: the map does not fit (scale " + sx.ToString("0.000") + ", " + sy.ToString("0.000") + "); measured again");
                sx = 0f;
            }
            Note("OS-CURSOR: map " + a0 + " -> " + m0 + ", " + a1 + " -> " + m1 + " (scale " + sx.ToString("0.000") + ", " + sy.ToString("0.000") + ")");
            if (Mathf.Abs(sx) < 0.05f || Mathf.Abs(sy) < 0.05f)
            {
                Untested("OS-CURSOR Pyrewood: Unity did not follow the Windows cursor (window not in front, or the mouse was moved)");
                SetCursorPos(home.X, home.Y);
                Drive.InputOn(false);
                Pointer.Show();
                osPointer = false;
                yield break;
            }
            Func<object, Vector2> osAt = c =>
            {
                var rt = F<RectTransform>(c, "Body");
                Vector2 g = RectTransformUtility.WorldToScreenPoint(null, rt.TransformPoint(rt.rect.center));
                return new Vector2(a0.x + (g.x - m0.x) / sx, a0.y + (g.y - m0.y) / sy);
            };
            var seq = new[] { boost, pyre, null, pyre };
            string[] names = { "boostbuggy", "pyrewood", "away", "reenter" };
            for (int i = 0; i < seq.Length; i++)
            {
                osRests = null;
                yield return ToFront();
                Vector2 to = seq[i] != null ? osAt(seq[i]) : new Vector2(a0.x, a0.y - 300f * ppp);
                Vector2 from;
                POINT cur; GetCursorPos(out cur); from = new Vector2(cur.X, cur.Y);
                for (int k = 1; k <= 20; k++) { var p = Vector2.Lerp(from, to, k / 20f); SetCursorPos((int)p.x, (int)p.y); yield return null; }
                osRests = Input.mousePosition;
                Note("OS-CURSOR: cursor to " + names[i] + " (Unity mouse " + Input.mousePosition + ")");
                if (seq[i] == null)
                {
                    yield return Drive.Wait(0.5f);
                    OsCheck(Drive.Get(o, "preview") == null, label + ": OS-CURSOR exit takes the preview away");
                    continue;
                }
                float at = Time.unscaledTime;
                yield return Drive.Until(() => Drive.Get(o, "shown") == seq[i] && Drive.Get(o, "previewFade") is CanvasGroup g && g.alpha >= 0.99f, 3f, "the OS-cursor preview");
                var preview = Drive.Get(o, "preview") as RectTransform;
                var title = preview != null ? preview.GetComponentsInChildren<Text>(true).FirstOrDefault(t => t.name == "Title") : null;
                OsCheck(title != null && title.text == NameOf(seq[i]), label + ": OS-CURSOR " + names[i] + ": print and panel of " + NameOf(seq[i]) + " after " + (Time.unscaledTime - at).ToString("0.00") + " s");
                Still(label + "-os-cursor-" + names[i]);
                yield return StillWritten();
                int held = 0, gone = 0;
                yield return Hold(o, seq[i], 1.0f, (f, l) => { held = f; gone = l; });
                OsCheck(gone == 0, label + ": OS-CURSOR " + names[i] + ": print and panel stay up until the cursor leaves (" + held + " frames, " + gone + " without them)");
            }
            osRests = null;
            // the same scripted hover on Pyrewood while the real mouse crosses another card: with the recorders' input as it
            // was before Step 4.8, then as it is now
            Pointer.Show();
            osPointer = false;
            foreach (bool leaking in new[] { true, false })
            {
                SetCursorPos((int)a0.x, (int)(a0.y - 300f * ppp));
                yield return ToFront();
                if (leaking) Drive.InputLeaking(); else Drive.InputOn(false);
                Drive.Unhover();
                yield return Drive.Wait(0.4f);
                yield return Drive.MoveTo(F<RectTransform>(pyre, "Body"), 0.45f);
                Note("SCRIPTED: hover Pyrewood; the real mouse's input is " + Drive.InputState());
                yield return Drive.Until(() => Drive.Get(o, "shown") == pyre && Drive.Get(o, "previewFade") is CanvasGroup g && g.alpha >= 0.99f, 3f, "Pyrewood under the scripted pointer");
                bool up = Drive.Get(o, "shown") == pyre;
                int lost = 0;
                Vector2 off = new Vector2(a0.x, a0.y - 300f * ppp), over = osAt(boost);
                for (int k = 1; k <= 60; k++)
                {
                    var p = k <= 20 ? Vector2.Lerp(off, over, k / 20f) : k <= 40 ? over : Vector2.Lerp(over, off, (k - 40) / 20f);
                    SetCursorPos((int)p.x, (int)p.y);
                    yield return null;
                    if (Drive.Get(o, "shown") != pyre) lost++;
                }
                for (int k = 0; k < 30; k++) { yield return null; if (Drive.Get(o, "shown") != pyre) lost++; }
                string what = "the real mouse crosses Boostbuggy while the scripted pointer rests on Pyrewood: preview " + (up ? "up" : "not up") + " before, missing on " + lost + " of 90 frames";
                if (leaking) Note((osLost || !InFront ? "UNTESTED (Unity was not in front) " : "") + "OS-CURSOR, the recorders' input before Step 4.8: " + what + (lost > 0 ? " (the capture fault, reproduced)" : " (not reproduced)"));
                else OsCheck(up && lost == 0, label + ": OS-CURSOR, the recorders' input now: " + what);
                Still(label + "-real-mouse-" + (leaking ? "before" : "after"));
                yield return StillWritten();
            }
            Drive.Unhover();
            SetCursorPos(home.X, home.Y);
            yield return Drive.Wait(0.2f);
        }

        // ---------------------------------------------------------------- the routes

        /// <summary>Play x2 and Collector x1: Play opened in full (two achievements held to the settled return, the
        /// selection changed during the summary); the last Collector (both rows and the far right before the last turn);
        /// the last Play, Skip and Reveal all, to the empty page with the track wildcard.</summary>
        public static IEnumerator Main(Vector2Int size)
        {
            sizeTag = size.y.ToString();
            GivePacks("DFT", "2", "DFT_COLLECTOR", "1");
            Counters(true, 0);
            ShowPacks("DFT");
            yield return Drive.Wait(2.5f);
            yield return Begin("Step-4.6-Packs-" + size.y + ".mp4", size, false, false);
            yield return Drive.Wait(1.0f);
            Still("01-strip-play");
            var plate = Content.Find("SetLogo") as RectTransform;
            if (plate != null) Note("plate " + S(Ref(plate)) + ": \"" + PlateText() + "\"");
            yield return OpenOne("DFT", "play", "full", expectHeading: "Aetherdrift / Play Booster");
            yield return WatchSummary(closedAt, 1.6f, "DFT_COLLECTOR", -1, "play-return");
            Check(Centre() == "DFT_COLLECTOR", "play-return: the selection moved to the Collector during the summary");
            yield return Drive.Wait(0.6f);
            Still("05-strip-collector");
            Counters(false, -1);
            yield return OpenOne("DFT_COLLECTOR", "collector", "full", expectHeading: "Aetherdrift / Collector Booster");
            Check(Centre() == "DFT", "collector-return: the last Collector returns to Play x1 (" + Centre() + ", " + Counts() + ")");
            yield return WatchSummary(closedAt, 0f, null, 0, "collector-return");
            Still("09-strip-after-last-collector");
            Counters(false, Profile.TrackEvery - 1);
            yield return OpenOne("DFT", "skip", "skip", expectHeading: "Aetherdrift / Play Booster");
            Check(Find<Text>(Content, "NoPacks") != null && Content.Find("SetLogo") == null && Find<Button>(Content, "OpenPack") == null && Find<Button>(Content, "GoStore") != null,
                  "empty: no plate, no Open; the empty hint and Visit the Store remain");
            yield return WatchSummary(closedAt, 0f, null, 1, "empty-return");
            var store = Find<RectTransform>(Content, "GoStore");
            if (store != null) Note("Visit the Store at " + S(Ref(store)));
            Still("12-empty");
            yield return Drive.Wait(0.8f);
            yield return End("route-" + size.y + ".txt");
        }

        /// <summary>FIXTURE pack: the engine's answer for one Collector replaced by eight cards with the engine's own
        /// data (Pyrewood last, Momentum Breaker as a repeat copy, both Vehicles, the longest rules and title, a common
        /// wildcard, a card whose picture cannot load), so every readability case is on the table at once.</summary>
        public static IEnumerator Inspect(Vector2Int size)
        {
            sizeTag = size.y.ToString();
            GivePacks("DFT_COLLECTOR", "1", "DFT", "1");
            Counters(false, 1);
            string key = "DFT|Momentum Breaker";
            Profile.Data.Collection[key] = Math.Max(1, Profile.Data.Collection.TryGetValue(key, out var had) ? had : 0);
            Profile.Save();
            Note("FIXTURE: Momentum Breaker already owned (so this one is a repeat copy)");
            var list = new JArray();
            foreach (var n in new[] { "Pyrewood Gearhulk", "Momentum Breaker", "Rocketeer Boostbuggy", "Rangers' Refueler", "Chandra, Spark Hunter",
                                       "Captain Howler, Sea Scourge", "Zahur, Glory's Past", "Mendicant Core, Guidelight" })
            {
                JObject c;
                if (!engineCards.TryGetValue(n, out c)) continue;
                c = (JObject)c.DeepClone();
                if (n == "Mendicant Core, Guidelight") { c["rarity"] = "C"; c["wildcard"] = "C"; }
                if (n == "Captain Howler, Sea Scourge") { c.Remove("img"); c.Remove("num"); c["set"] = "ZZZ"; c["name"] = n; }
                list.Add(c);
            }
            Note("FIXTURE cards: " + string.Join(", ", list.OfType<JObject>().Select(c => c.Value<string>("name") + (c["wildcard"] != null ? " (as a common wildcard)" : "") + (c.Value<string>("set") == "ZZZ" ? " (picture source removed)" : ""))));
            ShowPacks("DFT_COLLECTOR");
            yield return Drive.Wait(2.5f);
            yield return Begin("Step-4.9-Inspect-" + size.y + ".mp4", size, false, false);
            Trace("frames-inspect-" + size.y + ".csv");
            if (Step46Packs.WantOs) yield return ToFront();
            yield return Drive.Wait(0.8f);
            Func<object, IEnumerable<object>> order = o =>
            {
                var cs = Cards(o).Cast<object>().ToList();
                return new[] { "Momentum Breaker", "Rangers' Refueler", "Chandra, Spark Hunter", "Captain Howler, Sea Scourge", "Zahur, Glory's Past" }
                    .Select(n => cs.FirstOrDefault(c => NameOf(c) == n)).Concat(cs.Where(c => WildcardArt.Of(F<JObject>(c, "Data")) != null)).Where(c => c != null);
            };
            yield return OpenOne("DFT_COLLECTOR", "fixture", "full", order, list.Count == 8 ? list : null, "Aetherdrift / Collector Booster", pyrewood: true);
            yield return Drive.Wait(1.5f);
            yield return End("route-inspect-" + size.y + ".txt");
        }

        /// <summary>The strip: the plate for each product, a wide inventory, the credit and its fade, its picker, other pages.</summary>
        public static IEnumerator Strip(Vector2Int size)
        {
            sizeTag = size.y.ToString();
            GivePacks("DFT", "1", "DFT_COLLECTOR", "1", "DSK", "1", "BLB", "1", "FDN", "1", "OTJ", "1", "MKM", "1");
            ShowPacks("DFT_COLLECTOR");
            yield return Drive.Wait(2.5f);
            yield return Begin("Step-4.6-Strip-" + size.y + ".mp4", size, false, false);
            Note("known sets: " + string.Join(", ", Profile.Data.KnownSets.Take(12)));
            foreach (var p in new[] { "DFT", "DFT_COLLECTOR", "DSK" })
            {
                ShowPacks(p);
                yield return Drive.Wait(1.0f);
                var plate = Content.Find("SetLogo") as RectTransform;
                Note("plate for " + p + ": \"" + PlateText() + "\" at " + (plate != null ? S(Ref(plate)) : "-"));
                Check(plate != null && !PlateText().Contains("logo"), "strip " + p + ": plate shows names only");
                Still("strip-" + p);
            }
            var backdrop = Drive.Get(Menu, "backdrop");
            var credit = backdrop != null ? Drive.Get(backdrop, "credit") as Text : null;
            var fade = backdrop != null ? Drive.Get(backdrop, "creditFade") as Image : null;
            if (credit != null && credit.transform.parent.gameObject.activeInHierarchy)
            {
                var holder = (RectTransform)credit.transform.parent;
                Note("Packs credit \"" + credit.text + "\" " + credit.fontSize + " px at " + S(Ref(holder)) + "; fade " + (fade != null && fade.gameObject.activeInHierarchy ? S(Ref(fade.rectTransform)) : "off"));
                Check(credit.fontSize == 21 && Mathf.Abs(1920f * Screen.width / Screen.height / (16f / 9f) - Ref(holder).xMax - 36f) < 2f && Mathf.Abs(1080f - Ref(holder).yMax - 36f) < 2f,
                      "credit: 21 px, 36 from the right and bottom");
                Check(fade != null && fade.gameObject.activeInHierarchy && Mathf.Abs(Ref(fade.rectTransform).width - 660f) < 2f, "credit: the 660 x 138 fade is under it");
                // the full drift: the picture wanders on a slow cycle; stills a third of the way apart
                for (int k = 0; k < 3; k++) { Still("credit-drift-" + k); yield return Drive.Wait(k < 2 ? 6f : 0.5f); }
                yield return Drive.MoveTo(credit, 0.4f);
                Note("SCRIPTED: click the credit (the wallpaper picker)");
                yield return Drive.Click(holder.GetComponent<Button>(), PointerEventData.InputButton.Left, 0.05f);
                yield return Drive.Wait(1.0f);
                Still("credit-picker");
                bool opened = Drive.Get(Menu, "overlay") is RectTransform ov && ov.childCount > 0;
                Check(opened, "credit: the click opens the wallpaper picker");
                Drive.Call(Menu, "Back");
                yield return Drive.Wait(0.6f);
                MenuWallpapers.Next();
                Note("FIXTURE: next wallpaper (the crossfade)");
                yield return Drive.Wait(0.3f);
                Still("credit-crossfade");
                yield return Drive.Wait(1.2f);
                Note("credit after the crossfade: \"" + credit.text + "\"");
                Still("credit-next-wallpaper");
            }
            else Untested("the Packs credit (no wallpaper credit is showing in the sandbox)");
            Untested("a valid set logo (no set logo art exists; the missing-logo path is the one shown)");
            Untested("a long or absent wallpaper credit");
            // other pages keep their small credit and no fade
            Drive.Call(Menu, "ShowPage", Enum.Parse(typeof(MainMenu).GetNestedType("Page", BindingFlags.NonPublic), "Home"));
            yield return Drive.Wait(1.2f);
            if (credit != null && credit.transform.parent.gameObject.activeInHierarchy)
                Check(credit.fontSize == 15 && (fade == null || !fade.gameObject.activeInHierarchy), "other pages: Home keeps the small credit and no fade (" + credit.fontSize + " px)");
            Still("home-credit");
            ShowPacks("DFT");
            yield return Drive.Wait(1.0f);
            yield return End("route-strip-" + size.y + ".txt");
        }

        /// <summary>FIXTURE notes: held straight into the summary on a settled page, to see the cases a run cannot be
        /// counted on to produce: none, mixed, overflow (two pages), two equal payouts.</summary>
        public static IEnumerator Notices(Vector2Int size)
        {
            sizeTag = size.y.ToString();
            GivePacks("DFT", "1", "DFT_COLLECTOR", "1");
            ShowPacks("DFT");
            yield return Drive.Wait(2.5f);
            yield return Begin("Step-4.6-Summary-" + size.y + ".mp4", size, false, false);
            Func<string, string, string, int, Profile.RewardNotice> N = (src, id, label, coins) => new Profile.RewardNotice
            {
                Source = src, Id = id, Label = label, Text = label, Color = Color.white,
                Rewards = coins > 0 ? new JArray(new JObject { ["kind"] = "coins", ["n"] = coins }) : src == "track" ? new JArray(new JObject { ["kind"] = "wildcard", ["rarity"] = "U", ["n"] = 1 }) : new JArray(),
            };
            var cases = new[]
            {
                new { Name = "none", List = new List<Profile.RewardNotice>(), Rows = 0 },
                new { Name = "mixed", List = new List<Profile.RewardNotice> { N("achievement", "fx_a", "Open a pack", 100), N("track", "U:fx", "Uncommon wildcard", 0) }, Rows = 2 },
                new { Name = "equal", List = new List<Profile.RewardNotice> { N("achievement", "fx_b", "Open a pack", 100), N("milestone", "fx@1", "Collector milestone", 100) }, Rows = 2 },
                new { Name = "overflow", List = new List<Profile.RewardNotice> { N("achievement", "fx_c1", "Open a pack", 100), N("achievement", "fx_c2", "Open 10 packs", 200),
                    N("achievement", "fx_c3", "Open a mythic rare", 150), N("milestone", "fx@2", "Packs milestone", 300), N("track", "U:fx2", "Uncommon wildcard", 0) }, Rows = 3 },
            };
            int tag = 9100 + size.y * 10;
            foreach (var c in cases)
            {
                Note("FIXTURE notes \"" + c.Name + "\": " + c.List.Count + " held under tag " + (++tag));
                Drive.Call(Menu, "HoldPackNotices", tag, "DFT", c.List, 0);
                if (c.Name == "equal") { Note("FIXTURE: the same two notes held again (a repeat callback)"); Drive.Call(Menu, "HoldPackNotices", tag, "DFT", c.List, 0); }
                ShowPacks("DFT");
                float t = Time.unscaledTime;
                yield return WatchSummary(t, 0f, null, c.Rows, "fixture-" + c.Name);

            }
            yield return End("route-summary-" + size.y + ".txt");
        }

        /// <summary>The last Collector with another set's pack left: the return goes across sets, and a long set name.</summary>
        public static IEnumerator CrossSet(Vector2Int size)
        {
            sizeTag = size.y.ToString();
            GivePacks("DFT_COLLECTOR", "1", "DSK", "1");
            Counters(false, 1);
            ShowPacks("DFT_COLLECTOR");
            yield return Drive.Wait(2.5f);
            yield return Begin("Step-4.6-CrossSet-" + size.y + ".mp4", size, false, false);
            yield return OpenOne("DFT_COLLECTOR", "crossset", "all", c => Enumerable.Empty<object>(), null, "Aetherdrift / Collector Booster");
            Check(Centre() == "DSK", "crossset: the last Collector returns to the other set's pack (" + Centre() + ")");
            yield return Drive.Wait(1.2f);
            Note("plate now \"" + PlateText() + "\"");
            Still("crossset-return");
            yield return End("route-crossset-" + size.y + ".txt");
        }

        /// <summary>Rapid selection and reopen, Esc before and after the grant, a late answer while another pack opens, a
        /// failed opening and its refund, duplicate answers. Logs tag, counts, grants and summary.</summary>
        public static IEnumerator Lifecycle(Vector2Int size)
        {
            sizeTag = size.y.ToString();
            GivePacks("DFT", "3", "DFT_COLLECTOR", "2");
            Counters(false, 1);
            ShowPacks("DFT");
            yield return Drive.Wait(2.5f);
            yield return Begin("Step-4.6-Lifecycle-" + size.y + ".mp4", size, false, false);
            // rapid selection
            for (int i = 0; i < 4; i++)
            {
                var side = Find<Button>(Content, i % 2 == 0 ? "PackDFT_COLLECTOR" : "PackDFT");
                if (side != null) { Note("SCRIPTED: quick select " + side.name); yield return Drive.Click(side, PointerEventData.InputButton.Left, 0.03f); yield return null; }
            }
            yield return Drive.Wait(0.8f);
            Note("after rapid selection: centre " + Centre() + ", plate \"" + PlateText() + "\"");
            Check(Centre() == "DFT_COLLECTOR" || Centre() == "DFT", "lifecycle: rapid selection settles on one product");
            // Esc after the grant: the reply is in, the cards are dealing
            ShowPacks("DFT");
            yield return Drive.Wait(1.0f);
            int total = Profile.TotalPacks;
            var open = Find<Button>(Content, "OpenPack");
            Note("SCRIPTED: press Open twice quickly");
            yield return Drive.Click(open, PointerEventData.InputButton.Left, 0.03f);
            yield return Drive.Click(open, PointerEventData.InputButton.Left, 0.03f);
            object o = Opening;
            Check(Profile.TotalPacks == total - 1, "lifecycle: a double press takes one pack (" + total + " -> " + Profile.TotalPacks + ")");
            yield return Drive.Until(() => o != null && (float)Drive.Get(o, "replyT") >= 0f, 15f);
            yield return Drive.Wait(0.4f);
            Note("SCRIPTED: Esc after the grant");
            Drive.Call(Menu, "Back");
            yield return Drive.Until(() => Opening == null, 3f);
            yield return Drive.Wait(0.8f);
            Still("lifecycle-esc-after-grant");
            Check(Profile.TotalPacks == total - 1, "lifecycle: Esc after the grant keeps the cards and the pack stays used (" + Profile.TotalPacks + " packs)");
            // Esc before the grant: the answer arrives after the opening closed (the late path)
            total = Profile.TotalPacks;
            JObject heldReply = null;
            MainMenu.Peek = m => { if (m.Value<string>("type") != "pack" || heldReply != null) return false; heldReply = m; return true; };
            open = Find<Button>(Content, "OpenPack");
            Note("SCRIPTED: press Open, then Esc before the engine answers");
            yield return Drive.Click(open, PointerEventData.InputButton.Left, 0.04f);
            Drive.Call(Menu, "Back");
            yield return Drive.Until(() => heldReply != null, 15f, "the late answer");
            MainMenu.Peek = null;
            yield return Drive.Wait(0.8f);
            // another opening starts before the late answer is delivered
            open = Find<Button>(Content, "OpenPack");
            Note("SCRIPTED: open another pack; FIXTURE: the late answer delivered while it runs");
            yield return Drive.Click(open, PointerEventData.InputButton.Left, 0.04f);
            object o2 = Opening;
            yield return Drive.Wait(0.3f);
            int toasts = ToastsOnScreen();
            Drive.Call(Menu, "OnPackOpened", heldReply);
            yield return Drive.Wait(0.3f);
            Check(ToastsOnScreen() == toasts, "lifecycle: the late answer says nothing over the running opening (" + ToastsOnScreen() + " toasts)");
            Note("FIXTURE: the same late answer again (a duplicate)");
            Drive.Call(Menu, "OnPackOpened", heldReply);
            yield return Drive.Until(() => o2 != null && StepOf(o2) != "Waiting" && StepOf(o2) != "Opening", 15f);
            var ra = Action(o2, "RevealAll");
            if (ra != null) yield return Drive.Click(ra, PointerEventData.InputButton.Left, 0.04f);
            yield return Drive.Until(() => StepOf(o2) == "Finished", 10f);
            var cont = Action(o2, "Continue");
            if (cont != null) yield return Drive.Click(cont, PointerEventData.InputButton.Left, 0.04f);
            yield return Drive.Until(() => Opening == null, 6f);
            closedAt = Time.unscaledTime;
            yield return WatchSummary(closedAt, 0f, null, -1, "lifecycle-late");
            // a failed opening: the engine's answer replaced by an empty one
            total = Profile.TotalPacks;
            MainMenu.Peek = m =>
            {
                if (m.Value<string>("type") != "pack") return false;
                var bad = new JObject { ["type"] = "pack", ["tag"] = m["tag"], ["error"] = "Review sandbox: this pack could not be made (FIXTURE)." };
                MainMenu.Peek = null;
                Drive.Call(Menu, "OnPackOpened", bad);
                return true;
            };
            open = Find<Button>(Content, "OpenPack");
            Note("SCRIPTED: press Open; FIXTURE: the engine's answer replaced by a failure");
            yield return Drive.Click(open, PointerEventData.InputButton.Left, 0.04f);
            yield return Drive.Until(() => Opening == null, 15f, "the failed opening to close");
            yield return Drive.Wait(0.4f);
            Still("lifecycle-failed");
            Check(Profile.TotalPacks == total, "lifecycle: a failed pack is given back (" + total + " -> " + Profile.TotalPacks + "), its error said at once");
            yield return Drive.Wait(1.0f);
            Check(Summary() == null, "lifecycle: no success summary after a failure");
            // rapid reopen during a summary
            HoldOne(9201, "Open a pack");
            ShowPacks("DFT");
            yield return Drive.Until(() => Summary() != null, 3f);
            yield return Drive.Wait(0.3f);
            open = Find<Button>(Content, "OpenPack");
            Note("SCRIPTED: reopen 0.3 s into a summary");
            yield return Drive.Click(open, PointerEventData.InputButton.Left, 0.04f);
            Check(Summary() == null, "lifecycle: a new opening hides the summary at once");
            object o3 = Opening;
            yield return Drive.Until(() => o3 != null && StepOf(o3) != "Waiting" && StepOf(o3) != "Opening", 15f);
            ra = Action(o3, "RevealAll");
            if (ra != null) yield return Drive.Click(ra, PointerEventData.InputButton.Left, 0.04f);
            yield return Drive.Until(() => StepOf(o3) == "Finished", 10f);
            cont = Action(o3, "Continue");
            if (cont != null) yield return Drive.Click(cont, PointerEventData.InputButton.Left, 0.04f);
            yield return Drive.Until(() => Opening == null, 6f);
            yield return WatchSummary(Time.unscaledTime, 0f, null, -1, "lifecycle-carried");
            yield return End("route-lifecycle-" + size.y + ".txt");
        }

        static void HoldOne(int tag, string label)
        {
            var n = new Profile.RewardNotice { Source = "achievement", Id = "fx_" + tag, Label = label, Text = label, Rewards = new JArray(new JObject { ["kind"] = "coins", ["n"] = 100 }) };
            Note("FIXTURE note held under tag " + tag + ": " + label);
            Drive.Call(Menu, "HoldPackNotices", tag, "DFT", new List<Profile.RewardNotice> { n }, 0);
        }

        public static IEnumerator Calm(Vector2Int size)
        {
            sizeTag = size.y.ToString();
            GivePacks("DFT", "1", "DFT_COLLECTOR", "1");
            Counters(false, Profile.TrackEvery - 1);
            ShowPacks("DFT_COLLECTOR");
            yield return Drive.Wait(2.5f);
            yield return Begin("Step-4.6-Packs-reduced-motion-" + size.y + ".mp4", size, true, false);
            yield return OpenOne("DFT_COLLECTOR", "calm", "all", null, null, "Aetherdrift / Collector Booster");
            yield return WatchSummary(closedAt, 0f, null, 1, "calm-return");
            yield return End("route-reduced-motion-" + size.y + ".txt");
        }

        /// <summary>A set with no wrapper of its own, in the strip and through its opening: plain foil in its color, never
        /// another set's name.</summary>
        public static IEnumerator Wrapper(Vector2Int size)
        {
            sizeTag = size.y.ToString();
            GivePacks("DSK", "2", "BLB", "1", "FDN", "1", "DFT", "1", "DFT_COLLECTOR", "1");
            Counters(false, 1);
            ShowPacks("DSK");
            yield return Drive.Wait(2.5f);
            yield return Begin("Step-4.9-Wrapper-" + size.y + ".mp4", size, false, false);
            foreach (var set in new[] { "DSK", "BLB", "FDN" })
            {
                var front = PackFront.For(set);
                Note("wrapper for " + set + ": print " + (front.Print != null ? front.Print.name : "none (plain foil)") + ", thumbnail " + (front.Menu != null ? front.Menu.name : "none (plain foil)") + ", variant " + front.Variant);
                Check(front.Variant == 0 && front.Plain, "wrapper " + set + ": no other set's wrapper on it");
                var pack = Find<Button>(Content, "Pack" + set);
                var says = pack != null ? pack.GetComponentsInChildren<Text>().Select(t => t.text).Where(t => t.Length > 0).ToList() : new List<string>();
                Check(pack != null && says.Contains(set) && !says.Any(t => t.Contains("/")), "wrapper " + set + ": it shows its set's code and no art key (" + string.Join(" | ", says) + ")");
            }
            foreach (var set in new[] { "DFT", "DFT_COLLECTOR" }) Check(PackFront.For(set).Print != null, "wrapper " + set + ": its own print is still used");
            Still("wrapper-strip-dsk");
            yield return StillWritten();
            yield return Drive.Wait(1.0f);
            ShowPacks("DFT");
            yield return Drive.Wait(1.0f);
            Still("wrapper-strip-dft");
            yield return StillWritten();
            ShowPacks("DSK");
            yield return Drive.Wait(1.0f);
            // the counts on the strip (under Open, and under the pack) against the packs really left, on every frame they show
            int looks = 0, wrong = 0;
            string first = "";
            Canvas.WillRenderCanvases counts = () =>
            {
                var line = Content != null ? Find<Text>(Content, "PacksLeft") : null;
                var middle = Content != null ? Content.GetComponentsInChildren<Text>().FirstOrDefault(t => t.name == "Count" && t.transform.IsChildOf(Find<Button>(Content, "PackDSK")?.transform ?? line?.transform ?? t.transform)) : null;
                if (line == null || !line.gameObject.activeInHierarchy) return;
                looks++;
                int left = Profile.PackCount("DSK");
                bool ok = line.text.StartsWith(left + " of ") && line.text.EndsWith(" " + Profile.TotalPacks + " in all") && (middle == null || middle.text == (left > 0 ? "x" + left : ""));
                if (ok) return;
                wrong++;
                if (first == "") first = "\"" + line.text + "\", under the pack \"" + middle?.text + "\", really " + left + " and " + Profile.TotalPacks;
            };
            int had = Profile.TotalPacks;
            Canvas.willRenderCanvases += counts;
            yield return OpenOne("DSK", "wrapper", "all", c => Enumerable.Empty<object>());
            yield return WatchSummary(closedAt, 0f, null, -1, "wrapper-return");
            Canvas.willRenderCanvases -= counts;
            Check(looks > 0 && wrong == 0, "wrapper: the counts on the strip are the packs left on every frame (" + looks + " looks, " + wrong + " wrong" + (first != "" ? ", first " + first : "") + ")");
            Check(Profile.TotalPacks == had - 1, "wrapper: one pack taken (" + had + " -> " + Profile.TotalPacks + ")");
            yield return Drive.Wait(1.0f);
            Still("wrapper-return");
            yield return End("route-wrapper-" + size.y + ".txt");
        }

        /// <summary>Recorded pack audio off with the sound effects on: the earlier cues play.</summary>
        public static IEnumerator AudioOff(Vector2Int size)
        {
            sizeTag = size.y.ToString();
            GivePacks("DFT", "2");
            Counters(false, 1);
            Settings.RecordedPackAudio = false;
            ShowPacks("DFT");
            yield return Drive.Wait(2.5f);
            yield return Begin("Step-4.8-Packs-recorded-audio-off-" + size.y + ".mp4", size, false, false);
            yield return OpenOne("DFT", "audiooff", "all", null, null, "Aetherdrift / Play Booster");
            yield return Drive.Wait(1.5f);
            yield return End("route-recorded-audio-off-" + size.y + ".txt");
            Settings.RecordedPackAudio = true;
        }

        public static IEnumerator Quick(Vector2Int size)
        {
            sizeTag = size.y.ToString();
            GivePacks("DFT", "1", "DFT_COLLECTOR", "1");
            Counters(false, 1);
            ShowPacks("DFT");
            yield return Drive.Wait(2.5f);
            yield return Begin("Step-4.6-Packs-quick-" + size.y + ".mp4", size, false, false, true);
            yield return OpenOne("DFT", "quick", "all", null, null, "Aetherdrift / Play Booster");
            yield return Drive.Wait(1.5f);
            yield return End("route-quick-" + size.y + ".txt");
        }

        public static IEnumerator Muted(Vector2Int size)
        {
            sizeTag = size.y.ToString();
            GivePacks("DFT", "1");
            Counters(false, 1);
            ShowPacks("DFT");
            yield return Drive.Wait(2.5f);
            yield return Begin("Step-4.6-Packs-muted-" + size.y + ".mp4", size, false, true);
            yield return OpenOne("DFT", "muted", "skip", c => Enumerable.Empty<object>(), null, "Aetherdrift / Play Booster");
            yield return Drive.Wait(1.5f);
            yield return End("route-muted-" + size.y + ".txt");
        }
    }
}
