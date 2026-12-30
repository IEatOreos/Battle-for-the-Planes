// Battle for the Planes - the Step 4.1 Packs review capture (handoff 2026-12-21-step-4-1-packs-capture.md), on the
// disposable review sandbox only (ReviewSandbox.cs). Nothing here changes the game: it gives the sandbox player some
// Aetherdrift packs and drives the real Packs page with a drawn pointer, recording the Game view at 1920 x 1080 and
// 60 fps. The sound is recorded directly: a tap on the AudioListener takes the game's own final mix as it plays.
//
// Tools > Battle for the Planes > Review sandbox >
//   Step 4.1 - Play and record the Packs      plays in a fresh sandbox, then records the three clips below
//   Step 4.1 - Record the Packs (in Play)      the same, when the sandbox is already playing
// The clips (%TEMP%/PlanesReviewSandbox/Step41, outside the project, which Unity empties of its Temp folder):
//   Step-4.1-Packs.mp4                  Play Booster x2 and Collector Booster x1: hover and open a Play Booster
//                                       (another copy remains), pause before the final reveal, a long rules-text
//                                       inspection, Continue and the returning strip; select the Collector Booster (its
//                                       last copy), the same; then the last Play Booster with Skip to end and Reveal all,
//                                       and the empty page.
//   Step-4.1-Packs-reduced-motion.mp4   reduced motion, sound on: a Collector Booster with Reveal all.
//   Step-4.1-Packs-muted.mp4            full motion, Sound effects Off: a Play Booster, its last copy, to the empty page.
// With each clip: a route log (what was done when, the opening's own beats, the cards), audio onsets found in the
// recorded track, and stills taken from the very frames recorded.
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
    public static class Step41Packs
    {
        // outside the project: Unity empties client-unity/Temp whenever the editor starts or quits
        public static string OutDir => Path.Combine(Path.GetTempPath(), "PlanesReviewSandbox", "Step41");
        const string Play = "DFT", Collector = "DFT_COLLECTOR";
        const string KeyAuto = "planes.step41.auto", KeyQuit = "planes.step41.quit";

        // ================================================================== menu and start-up

        [MenuItem("Tools/Battle for the Planes/Review sandbox/Step 4.1 - Play and record the Packs")]
        public static void AutoAll()
        {
            SessionState.SetString(KeyAuto, "all");
            ReviewSandbox.PlayInSandbox();
        }

        [MenuItem("Tools/Battle for the Planes/Review sandbox/Step 4.1 - Record the Packs (in Play)")]
        public static void RecordNow()
        {
            if (!InSandbox()) { Debug.LogError("Step41: this runs on the disposable review sandbox only (" + ReviewSandbox.Describe() + ")."); return; }
            Directory.CreateDirectory(OutDir);
            Runner.Go("step41", Everything());
        }

        /// <summary>For a command line (Unity.exe -projectPath ... -executeMethod Planes.EditorTools.Step41Packs.Launch):
        /// waits for the editor to settle, records everything in a sandbox, puts everything back and quits.</summary>
        public static void Launch()
        {
            SessionState.SetString(KeyQuit, "1");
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
            // launched from the command line: once the recordings are done and everything is back, quit
            if (SessionState.GetString(KeyQuit, "") == "done" && !EditorApplication.isPlayingOrWillChangePlaymode && !ReviewSandbox.Active
                && !EditorApplication.isCompiling)
            {
                SessionState.EraseString(KeyQuit);
                Debug.Log("Step41: done, product name \"" + PlayerSettings.productName + "\"; quitting.");
                AssetDatabase.SaveAssets();
                EditorApplication.Exit(0);
                return;
            }
            if (SessionState.GetString(KeyAuto, "") == "" || !EditorApplication.isPlaying || Runner.Busy) { if (!EditorApplication.isPlaying) readySince = -1f; return; }
            var menu = Drive.Menu;
            bool ready = menu != null && Drive.Get(menu, "decks") != null;
            if (!ready) { readySince = -1f; return; }
            if (readySince < 0) { readySince = Time.realtimeSinceStartup; return; }
            if (Time.realtimeSinceStartup - readySince < 3f) return;
            SessionState.EraseString(KeyAuto);
            if (!InSandbox()) { Debug.LogError("Step41: not in the sandbox (" + ReviewSandbox.Describe() + "): nothing run."); return; }
            Directory.CreateDirectory(OutDir);
            Runner.Go("step41 auto", Everything());
        }

        static IEnumerator Everything()
        {
            foreach (var f in Directory.GetFiles(OutDir)) try { File.Delete(f); } catch (Exception) { }
            File.WriteAllText(Path.Combine(OutDir, "sandbox.txt"), ReviewSandbox.Describe() + "\ncommit: " + Commit() + "\nstarted " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            Profile.Data.StarterDeck = "review sandbox";
            Settings.QuickPacks = false;
            Settings.RecordedPackAudio = true;
            yield return Route.Main();
            yield return Drive.Wait(1f);
            yield return Route.Calm();
            yield return Drive.Wait(1f);
            yield return Route.Muted();
            Settings.ReducedMotion = false;
            Settings.SoundVolume = Settings.SoundNames.Length - 1;
            File.WriteAllText(Path.Combine(OutDir, "auto-done.txt"), "all " + DateTime.Now.ToString("HH:mm:ss"));
            if (SessionState.GetString(KeyQuit, "") == "1")
            {
                SessionState.SetString(KeyQuit, "done");
                EditorApplication.delayCall += ReviewSandbox.PutBack;       // leaving Play puts everything back
            }
        }

        static string Commit()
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

        /// <summary>The sandbox player's unopened packs: exactly these, nothing else.</summary>
        public static void GivePacks(params KeyValuePair<string, int>[] packs)
        {
            Profile.Data.Packs.Clear();
            foreach (var p in packs) Profile.Data.Packs[p.Key] = p.Value;
            Profile.Save();
        }

        public static KeyValuePair<string, int> P(string k, int n) { return new KeyValuePair<string, int>(k, n); }
    }

    // ====================================================================== the routes

    static class Route
    {
        static readonly List<string> Log = new List<string>();
        static float t0;
        static Recorder41 rec;
        const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static MainMenu Menu => Drive.Menu;
        static RectTransform Content => Drive.Get(Menu, "content") as RectTransform;
        static object Opening => Drive.Get(Menu, "opening");

        static void Note(string what)
        {
            string line = (Time.unscaledTime - t0).ToString("00.000") + "  frame " + (rec != null ? rec.Frames : -1) + "  " + what;
            Log.Add(line);
            try { File.AppendAllText(Path.Combine(Step41Packs.OutDir, "progress.txt"), line + "\n"); } catch (Exception) { }
        }

        static void Still(string name) { if (rec != null) rec.StillNext(Path.Combine(Step41Packs.OutDir, name + ".png")); Note("still " + name + ".png"); }

        static T Find<T>(Transform under, string name) where T : Component
        {
            if (under == null) return null;
            T found = null;      // the newest one: a page rebuilt this frame keeps the old one until the frame ends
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

        static IEnumerator Begin(string file, bool calm, bool muted)
        {
            Log.Clear();
            Settings.ReducedMotion = calm;
            Settings.SoundVolume = muted ? 0 : Settings.SoundNames.Length - 1;
            Settings.QuickPacks = false;
            Step38Route.GameView(1920, 1080);
            yield return Drive.Wait(1.2f);
            Drive.InputOn(false);
            Pointer.Show();
            Pointer.Position = new Vector2(Screen.width * 0.62f, Screen.height * 0.30f);
            rec = new GameObject("Step41 recorder").AddComponent<Recorder41>();
            rec.Begin(Path.Combine(Step41Packs.OutDir, file));
            t0 = Time.unscaledTime;
            Note("recording " + file + " at " + Screen.width + "x" + Screen.height + ", reduced motion " + (calm ? "on" : "off") +
                 ", sound effects " + Settings.SoundNames[Settings.SoundVolume] + ", quick openings off, recorded pack audio " +
                 (Settings.RecordedPackAudio ? "on" : "off") + "; packs: " + Counts() + "; centre " + Centre());
        }

        static IEnumerator End(string logName)
        {
            Drive.Unhover();
            rec.End();
            Note("stopped: " + rec.Frames + " frames at 60 fps (" + rec.Unique + " rendered), track " + rec.Summary);
            var lines = new List<string>(Log) { "", "sound onsets in the recorded track (seconds, peak dBFS):" };
            lines.AddRange(rec.Onsets());
            File.WriteAllLines(Path.Combine(Step41Packs.OutDir, logName), lines);
            Debug.Log("Step41 " + logName + ":\n" + string.Join("\n", Log));
            rec = null;
            Drive.Release();
            yield return Drive.Wait(0.5f);
        }

        // ---------------------------------------------------------------- the main clip

        public static IEnumerator Main()
        {
            Step41Packs.GivePacks(Step41Packs.P("DFT", 2), Step41Packs.P("DFT_COLLECTOR", 1));
            ShowPacks("DFT");
            yield return Drive.Wait(2.5f);
            yield return Begin("Step-4.1-Packs.mp4", false, false);
            yield return Drive.Wait(1.2f);
            Still("01-strip-play-centre");
            yield return OpenOne("DFT", "play", false);
            // the Collector Booster: chosen from the strip, its last copy
            yield return Drive.Wait(0.4f);
            var side = Find<Button>(Content, "PackDFT_COLLECTOR");
            yield return Drive.MoveTo(side, 0.55f);
            yield return Drive.Wait(0.5f);
            Note("select the Collector Booster from the strip");
            yield return Drive.Click(side, PointerEventData.InputButton.Left, 0.06f);
            yield return Drive.Wait(1.4f);
            Note("centre " + Centre() + " (" + Counts() + ")");
            Still("05-strip-collector-centre");
            yield return OpenOne("DFT_COLLECTOR", "collector", false);
            Note("after the last Collector Booster: centre " + Centre() + " (" + Counts() + ")");
            Still("09-strip-after-last-collector");
            yield return Drive.Wait(0.8f);
            // the last Play Booster, skipped and revealed all at once, to the empty page
            yield return OpenOne("DFT", "skip", true);
            Note("empty page: " + (Find<Text>(Content, "NoPacks") != null ? "\"No packs to open\" shown" : "NOT shown") + " (" + Counts() + ")");
            Still("12-empty");
            yield return Drive.Wait(2.6f);
            yield return End("route.txt");
        }

        public static IEnumerator Calm()
        {
            Step41Packs.GivePacks(Step41Packs.P("DFT", 1), Step41Packs.P("DFT_COLLECTOR", 1));
            ShowPacks("DFT_COLLECTOR");
            yield return Drive.Wait(2.5f);
            yield return Begin("Step-4.1-Packs-reduced-motion.mp4", true, false);
            yield return Drive.Wait(1.0f);
            Still("calm-01-strip-collector");
            yield return OpenOne("DFT_COLLECTOR", "calm", true, revealAllOnly: true);
            Note("back: centre " + Centre() + " (" + Counts() + ")");
            Still("calm-05-strip-after");
            yield return Drive.Wait(1.5f);
            yield return End("route-reduced-motion.txt");
        }

        public static IEnumerator Muted()
        {
            Step41Packs.GivePacks(Step41Packs.P("DFT", 1));
            ShowPacks("DFT");
            yield return Drive.Wait(2.5f);
            yield return Begin("Step-4.1-Packs-muted.mp4", false, true);
            yield return Drive.Wait(1.0f);
            yield return OpenOne("DFT", "muted", true, revealAllOnly: true);
            Note("empty page (" + Counts() + ")");
            yield return Drive.Wait(2.0f);
            yield return End("route-muted.txt");
        }

        // ---------------------------------------------------------------- one opening

        static IList Cards(object o) { return (IList)Drive.Get(o, "cards"); }
        static T F<T>(object card, string name) { return (T)card.GetType().GetField(name).GetValue(card); }
        static bool Hidden(object card) { return (bool)card.GetType().GetProperty("Hidden").GetValue(card); }
        static string StepOf(object o) { return Drive.Get(o, "step").ToString(); }

        static Button Action(object o, string name) { return Find<Button>((RectTransform)Drive.Get(o, "buttons"), name); }

        static string Describe(object card)
        {
            var d = F<JObject>(card, "Data");
            string wild = WildcardArt.Of(d);
            return (Hidden(card) ? "[last] " : "") + d.Value<string>("name") + " (" + (wild != null ? wild + " wildcard" : d.Value<string>("rarity")) +
                   (F<bool>(card, "Foil") ? ", foil" : "") + (d["frame"] != null ? ", frame " + d["frame"] : "") +
                   (d["border"] != null ? ", border " + d["border"] : "") + (d["version"] != null ? ", " + d["version"] : "") +
                   (F<bool>(card, "First") ? ", first copy" : "") + ", rules " + (d.Value<string>("text") ?? "").Length + " chars)";
        }

        /// <summary>One opening of a product from the Packs page as it stands. skip: Skip to end during the deal, then
        /// Reveal all. revealAllOnly: Reveal all once the cards are down (the reduced-motion and muted clips).</summary>
        static IEnumerator OpenOne(string product, string tag, bool skip, bool revealAllOnly = false)
        {
            var menu = Menu;
            bool calm = Settings.ReducedMotion;
            int before = Profile.PackCount(product);
            // selection: the pack in the middle of the strip, under the pointer for a moment
            var pack = Find<Button>(Content, "Pack" + product);
            if (pack == null) { Note("NO PACK " + product + " in the strip"); yield break; }
            yield return Drive.MoveTo(pack, 0.6f, new Vector2(0, 40));
            Note("hover the " + product + " pack (" + before + " left)");
            yield return Drive.Wait(1.3f);
            var open = Find<Button>(Content, "OpenPack");
            yield return Drive.MoveTo(open, 0.45f);
            yield return Drive.Wait(0.25f);
            float pressAt = Time.unscaledTime;
            Note("press Open (" + product + ")");
            yield return Drive.Click(open, PointerEventData.InputButton.Left, 0.07f);
            object o = Opening;
            if (o == null) { Note("NO OPENING"); yield break; }
            if (!calm && tag != "muted")
            {
                yield return Drive.Wait(0.18f);
                Still(tag + "-02-lift");
            }
            yield return Drive.Until(() => (float)Drive.Get(o, "replyT") >= 0f, 20f, "the engine's pack");
            float replyT = (float)Drive.Get(o, "replyT");
            var take = Drive.Get(o, "take");
            Note("engine answered at " + replyT.ToString("0.000") + " s on the opening's clock; tear at " + ((float)Drive.Get(o, "tearAt")).ToString("0.000") +
                 " s; " + (take != null ? "recorded take " + take.GetType().GetField("Folder").GetValue(take) + ", final reveal take " + Drive.Get(o, "finalTake") : "classic cues"));
            foreach (var c in Cards(o)) Note("  card " + F<int>(c, "Index") + ": " + Describe(c));
            var d0 = Cards(o).Count > 0 ? F<JObject>(Cards(o)[0], "Data") : null;
            if (d0 != null) Note("  the engine's card fields: " + string.Join(", ", d0.Properties().Select(pr => pr.Name + (pr.Value.Type == JTokenType.String || pr.Value.Type == JTokenType.Boolean ? "=" + pr.Value : ""))));
            if (skip && !revealAllOnly)
            {
                float tearAt = (float)Drive.Get(o, "tearAt");
                yield return Drive.Until(() => (float)Drive.Get(o, "timeline") >= tearAt + 0.25f, 8f, "the tear");
                var sk = Action(o, "SkipToEnd");
                Note("tear under way (timeline " + ((float)Drive.Get(o, "timeline")).ToString("0.00") + "): press Skip to end");
                if (sk != null) { Pointer.Position = RectTransformUtility.WorldToScreenPoint(null, sk.transform.position); yield return Drive.Click(sk, PointerEventData.InputButton.Left, 0.05f); }
                else Note("NO Skip to end button");
                yield return Drive.Wait(0.1f);
                Note("after Skip to end: step " + StepOf(o) + ", " + Cards(o).Cast<object>().Count(x => F<bool>(x, "Landed")) + " cards down");
                Still(tag + "-10-after-skip");
                yield return Drive.Wait(0.9f);
            }
            if (!calm && !skip && tag != "muted")
            {
                float wrapGone = (float)Drive.Get(o, "tearAt") + (float)Drive.Get(o, "WrapGone");
                yield return Drive.Until(() => (float)Drive.Get(o, "timeline") >= (float)Drive.Get(o, "tearAt") - 0.05f, 10f, "the tear");
                Still(tag + "-03-tear");
                yield return Drive.Until(() => (float)Drive.Get(o, "timeline") >= wrapGone + 0.1f, 10f, "the wrapper gone");
                Note("wrapper gone");
            }
            yield return Drive.Until(() => StepOf(o) != "Waiting" && StepOf(o) != "Opening", 20f, "the cards down");
            Note("all cards down, face down where waiting (step " + StepOf(o) + ")");
            if (revealAllOnly || skip)
            {
                yield return Drive.Wait(calm ? 1.0f : 0.6f);
                if (calm) Still(tag + "-02-dealt");
                var ra = Action(o, "RevealAll");
                yield return Drive.MoveTo(ra, 0.5f);
                yield return Drive.Wait(0.2f);
                Note("press Reveal all");
                yield return Drive.Click(ra, PointerEventData.InputButton.Left, 0.06f);
            }
            else
            {
                // the recorded openings turn the other cards themselves; the rarest one waits for its click
                yield return Drive.Until(() => Cards(o).Cast<object>().All(c => Hidden(c) || F<bool>(c, "Turned")), 10f, "the other cards turned");
                Note("seven cards face up; the last one waits");
                Still(tag + "-04-cards-visible");
                yield return Drive.Wait(1.6f);     // the pause before the final reveal
                var last = Cards(o).Cast<object>().FirstOrDefault(Hidden);
                var body = last != null ? F<RectTransform>(last, "Body") : null;
                yield return Drive.MoveTo(body, 0.5f);
                Note("over the last card (it rises, inviting the click)");
                yield return Drive.Wait(0.7f);
                Note("click the last card: final reveal");
                yield return Drive.Click(body, PointerEventData.InputButton.Left, 0.07f);
            }
            yield return Drive.Until(() => StepOf(o) == "Finished", 12f, "every card face up");
            Note("every card face up: Continue offered");
            yield return Drive.Wait(1.2f);
            Still(tag + (calm ? "-03-revealed" : "-06-revealed"));
            // a long look at the card with the most rules text, then a second card
            var cards = Cards(o).Cast<object>().ToList();
            var longest = cards.Where(c => WildcardArt.Of(F<JObject>(c, "Data")) == null)
                .OrderByDescending(c => (F<JObject>(c, "Data").Value<string>("text") ?? "").Length).FirstOrDefault();
            if (longest != null)
            {
                yield return Drive.MoveTo(F<RectTransform>(longest, "Body"), 0.6f);
                Note("inspect " + Describe(longest));
                yield return Drive.Wait(calm || tag == "muted" ? 2.2f : 4.5f);
                Still(tag + (calm ? "-04-inspect" : "-07-inspect"));
                yield return Drive.Wait(0.4f);
                var rarest = cards.FirstOrDefault(Hidden);
                if (!calm && tag != "muted" && rarest != null && rarest != longest)
                {
                    yield return Drive.MoveTo(F<RectTransform>(rarest, "Body"), 0.5f);
                    Note("inspect " + Describe(rarest));
                    yield return Drive.Wait(2.6f);
                    Still(tag + "-08-inspect-rarest");
                }
            }
            Drive.Unhover();
            var cont = Action(o, "Continue");
            yield return Drive.MoveTo(cont, 0.6f);
            yield return Drive.Wait(0.25f);
            Note("press Continue");
            yield return Drive.Click(cont, PointerEventData.InputButton.Left, 0.06f);
            yield return Drive.Until(() => Opening == null, 8f, "the return to the strip");
            Note("back on the Packs page " + (Time.unscaledTime - pressAt).ToString("0.00") + " s after Open: centre " + Centre() + " (" + Counts() + ")");
            yield return Drive.Wait(1.6f);
        }
    }

    // ====================================================================== the recorder (direct sound)

    /// <summary>Records the Game view in real time at 60 frames a second (the editor held to 60 fps; a slow frame is
    /// shown for as many 60ths as it took, as a screen recorder would), with the sound the game really played: a tap on
    /// the AudioListener receives the final mix on the audio thread, scaled by the sound setting. H.264 and AAC in an
    /// MP4 (UnityEditor.Media.MediaEncoder).</summary>
    /// <remarks>One clock for everything (9.13): a frame's place in the video is its own start time (Time.unscaledTime);
    /// the sound is laid against the same start by the wall clock, so what the audio thread missed at the start, or
    /// through a stall, is silence of that length and never shifts the rest; frames a stall skipped show the picture
    /// that was really on the screen meanwhile (the one before), never the later one. Every rendered frame is in Ledger.</remarks>
    public sealed class Recorder41 : MonoBehaviour
    {
        public int Frames, Unique;
        /// <summary>Video frames that repeat the picture before (a stall), rendered frames left out (their place was
        /// taken), and the longest stall between two rendered frames (ms).</summary>
        public int Repeated, Dropped;
        public float LongestStall;
        /// <summary>Every rendered frame since the start, one line each.</summary>
        public readonly List<string> Ledger = new List<string>
        { "unity_frame,clip_s,video_frame,what,repeats_before,ms_since_last,sound_samples,sound_ahead_ms" };
        /// <summary>Seconds since the recording's first frame, on the clock the video and the sound share.</summary>
        public float Clock { get { return Now; } }
        /// <summary>The video frame that shows what this frame draws (when its place is taken already: the next).</summary>
        public int VideoFrame { get { return Mathf.Max(Frames, Mathf.FloorToInt(Now * 60f)); } }
        /// <summary>Notes an event among the frames: its frame's time, the video frame that shows it, and the wall clock's
        /// time and the sound recorded at the very moment it was noted (a sound played now begins there in the track).</summary>
        public void Mark(string what)
        {
            if (tap == null) return;
            double wall = tap.Since;
            Ledger.Add(Time.frameCount + "," + Now.ToString("0.0000") + "," + VideoFrame + ",\"event at " + (wall < 0 ? "start" : wall.ToString("0.0000")) + ": " +
                       what.Replace("\"", "'").Replace("\n", " ") + "\",,," + tap.Count + ",");
        }
        Texture2D held;
        float lastNow;
        readonly List<System.Threading.Tasks.Task> writing = new List<System.Threading.Tasks.Task>();
        int rate, perFrame, emitted;
        MediaEncoder encoder;
        bool running;
        float t0;
        int savedRate, savedVsync, width, height;
        Tap tap;
        AudioListener addedListener;
        readonly List<string> stills = new List<string>();

        public void Begin(string path)
        {
            width = Screen.width; height = Screen.height;
            rate = AudioSettings.outputSampleRate;
            perFrame = rate / 60;
            if (File.Exists(path)) File.Delete(path);
            var video = new VideoTrackAttributes
            {
                frameRate = new MediaRational(60), width = (uint)width, height = (uint)height, includeAlpha = false,
                bitRateMode = VideoBitrateMode.High,
            };
            var audio = new AudioTrackAttributes { sampleRate = new MediaRational(rate), channelCount = 2, language = "en" };
            encoder = new MediaEncoder(path, video, audio);
            savedRate = Application.targetFrameRate;
            savedVsync = QualitySettings.vSyncCount;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;
            var listener = FindAnyObjectByType<AudioListener>();
            if (listener == null) { listener = addedListener = new GameObject("Step41 listener").AddComponent<AudioListener>(); }
            tap = listener.gameObject.AddComponent<Tap>();
            tap.Volume = AudioListener.volume;
            t0 = Time.unscaledTime;
            tap.Running = true;
            running = true;
            StartCoroutine(Loop());
        }

        float Now => Time.unscaledTime - t0;

        public void StillNext(string path) { stills.Add(path); }

        /// <summary>Stills asked for and not yet written (a route holds a hover until its still is on disk).</summary>
        public int PendingStills => stills.Count;

        void Update()
        {
            if (tap == null) return;
            tap.Volume = AudioListener.volume;
            // the wall clock at the recording's first frame, from this frame's start: the sound is laid from there
            if (!tap.Laid && Time.unscaledTime > t0) tap.LayFrom(Tap.Wall - (Time.unscaledTime - t0));
        }

        IEnumerator Loop()
        {
            var wait = new WaitForEndOfFrame();
            while (running)
            {
                yield return wait;
                if (!running) break;
                int slot = Mathf.FloorToInt(Now * 60f);
                float ms = (Now - lastNow) * 1000f;
                lastNow = Now;
                if (Frames > 0) LongestStall = Mathf.Max(LongestStall, ms);
                int gap = Mathf.Max(0, slot - Frames);
                if (slot < Frames) Dropped++; else if (Frames > 0) Repeated += gap;
                Ledger.Add(Time.frameCount + "," + Now.ToString("0.0000") + "," + (slot < Frames ? "" : slot.ToString()) + "," + (slot < Frames ? "left out" : "shown") + "," +
                           gap + "," + ms.ToString("0.0") + "," + tap.Count + "," + ((tap.Count / (float)rate - Now) * 1000f).ToString("0.0"));
                if (slot < Frames && stills.Count == 0) continue;
                var shot = ScreenCapture.CaptureScreenshotAsTexture();
                Texture2D frame = shot;
                if (shot.format != TextureFormat.RGBA32 || shot.width != width || shot.height != height)
                {
                    frame = new Texture2D(width, height, TextureFormat.RGBA32, false);
                    if (shot.width == width && shot.height == height) frame.SetPixels32(shot.GetPixels32());
                    frame.Apply();
                    Destroy(shot);
                }
                if (stills.Count > 0)
                {
                    // written on another thread: a still must not stall the clip it is taken from
                    var pixels = frame.GetRawTextureData();
                    var names = stills.ToArray();
                    var format = frame.graphicsFormat;
                    uint w = (uint)frame.width, h = (uint)frame.height;
                    writing.Add(System.Threading.Tasks.Task.Run(() =>
                    {
                        var png = ImageConversion.EncodeArrayToPNG(pixels, format, w, h);
                        foreach (var n in names) File.WriteAllBytes(n, png);
                    }));
                    stills.Clear();
                }
                if (slot >= Frames)
                {
                    Unique++;
                    while (Frames <= slot)
                    {
                        encoder.AddFrame(Frames < slot && held != null ? held : frame);
                        Frames++;
                    }
                    Emit(false);
                    if (held != null) Destroy(held);
                    held = frame;
                }
                else Destroy(frame);
            }
        }

        /// <summary>Hands the encoder the recorded sound so far (never more than the video's length; at the end,
        /// silence fills any part the audio thread has not delivered).</summary>
        void Emit(bool final)
        {
            int target = Frames * perFrame;
            int have = tap.Laid || final ? tap.Count : 0;
            int upTo = final ? target : Mathf.Min(target, have);
            int count = upTo - emitted;
            if (count <= 0) return;
            using (var buf = new NativeArray<float>(count * 2, Allocator.Temp))
            {
                var b = buf;
                tap.Copy(emitted, count, b);
                encoder.AddSamples(buf);
            }
            emitted = upTo;
        }

        public string Summary { get; private set; }

        public void End()
        {
            running = false;
            Emit(true);
            tap.Running = false;
            Application.targetFrameRate = savedRate;
            QualitySettings.vSyncCount = savedVsync;
            if (encoder != null) { encoder.Dispose(); encoder = null; }
            if (held != null) Destroy(held);
            try { System.Threading.Tasks.Task.WaitAll(writing.ToArray(), 20000); } catch (Exception e) { Debug.LogError("a still was not written: " + e); }
            Func<float, string> dB = p => p > 0 ? (20f * Mathf.Log10(p)).ToString("0.0") + " dBFS" : "silence";
            Summary = "recorded directly at " + rate + " Hz, " + tap.Channels + " channels from the listener, " + tap.Count + " samples captured for " +
                      Frames * perFrame + " in the video, peak " + dB(tap.Peak) + " (before the sound setting: " + dB(tap.RawPeak) + "); " +
                      Repeated + " video frames repeat the one before, " + Dropped + " rendered frames left out, longest stall " + LongestStall.ToString("0") +
                      " ms; silence laid in for sound not delivered: " + tap.Fills;
            Destroy(tap);
            if (addedListener != null) Destroy(addedListener.gameObject);
            Destroy(gameObject);
        }

        /// <summary>Where sounds start in the recorded track: 10 ms windows whose level jumps by 9 dB or more over
        /// the 50 ms before and reaches -45 dBFS.</summary>
        public List<string> Onsets()
        {
            var lines = new List<string>();
            int win = rate / 100;
            var lv = new List<float>();
            for (int at = 0; at + win <= tap.Count; at += win) lv.Add(tap.WindowPeak(at, win));
            float lastOnset = -1f;
            for (int i = 5; i < lv.Count; i++)
            {
                float prev = Mathf.Max(lv[i - 1], lv[i - 2], lv[i - 3], lv[i - 4], lv[i - 5]);
                float db = lv[i] > 0 ? 20f * Mathf.Log10(lv[i]) : -120f, pdb = prev > 0 ? 20f * Mathf.Log10(prev) : -120f;
                float t = i * 0.01f;
                if (db >= -45f && db - pdb >= 9f && t - lastOnset > 0.06f)
                {
                    // the loudest point of the next 300 ms
                    float top = 0f;
                    for (int k = i; k < Mathf.Min(lv.Count, i + 30); k++) top = Mathf.Max(top, lv[k]);
                    lines.Add(t.ToString("00.00") + "  " + (20f * Mathf.Log10(top)).ToString("0.0"));
                    lastOnset = t;
                }
            }
            if (lines.Count == 0) lines.Add("none (the track is silent)");
            return lines;
        }

        /// <summary>On the AudioListener: the final mix, kept from the moment recording starts (stereo).</summary>
        public sealed class Tap : MonoBehaviour
        {
            public volatile bool Running;
            public volatile float Volume = 1f;
            public int Channels;
            readonly List<float> samples = new List<float>();
            readonly List<string> fills = new List<string>();
            float peak, rawPeak;
            // the wall clock when the first block came, when the clip began, and the samples a second
            double firstAt = -1, from = -1;
            int rate;
            /// <summary>How far the sound may trail the wall clock before the gap is filled (a few mix blocks: they come in
            /// bursts).</summary>
            const double Slack = 0.07;

            public static double Wall => System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;
            public bool Laid { get { lock (samples) return from >= 0; } }
            /// <summary>Seconds since the clip began, now, on the wall clock (-1: not known yet).</summary>
            public double Since { get { lock (samples) return from < 0 ? -1 : Wall - from; } }
            public string Fills { get { lock (samples) return fills.Count == 0 ? "none" : string.Join("; ", fills); } }

            void Awake() { rate = AudioSettings.outputSampleRate; }

            /// <summary>The clip began at <paramref name="wall"/>: silence for what the audio thread had not heard yet.</summary>
            public void LayFrom(double wall)
            {
                lock (samples)
                {
                    from = wall;
                    if (firstAt >= 0) Fill(0, (int)((firstAt - from) * rate));
                }
            }

            void Fill(int at, int count)
            {
                if (count <= 0) return;
                fills.Add((count * 1000f / rate).ToString("0") + " ms at " + (at / (float)rate).ToString("0.000"));
                samples.InsertRange(at * 2, new float[count * 2]);
            }

            public float RawPeak { get { lock (samples) return rawPeak; } }
            public int Count { get { lock (samples) return samples.Count / 2; } }
            public float Peak { get { lock (samples) return peak; } }

            void OnAudioFilterRead(float[] data, int channels)
            {
                if (!Running) return;
                float g = Volume;
                double now = Wall;
                Channels = channels;
                lock (samples)
                {
                    if (firstAt < 0)
                    {
                        firstAt = now;
                        if (from >= 0) Fill(0, (int)((firstAt - from) * rate));
                    }
                    else if (from >= 0)
                    {
                        double late = (now - from) - samples.Count / 2 / (double)rate;
                        if (late > Slack) Fill(samples.Count / 2, (int)(late * rate));
                    }
                    for (int i = 0; i + channels - 1 < data.Length; i += channels)
                    {
                        float l = data[i] * g, r = (channels > 1 ? data[i + 1] : data[i]) * g;
                        samples.Add(l);
                        samples.Add(r);
                        peak = Mathf.Max(peak, Mathf.Max(Mathf.Abs(l), Mathf.Abs(r)));
                        rawPeak = Mathf.Max(rawPeak, Mathf.Abs(data[i]));
                    }
                }
            }

            public void Copy(int from, int count, NativeArray<float> into)
            {
                lock (samples)
                    for (int i = 0; i < count * 2; i++)
                    {
                        int at = from * 2 + i;
                        into[i] = at < samples.Count ? Mathf.Clamp(samples[at], -1f, 1f) : 0f;
                    }
            }

            public float WindowPeak(int from, int count)
            {
                float p = 0f;
                lock (samples)
                    for (int i = from * 2; i < Mathf.Min(samples.Count, (from + count) * 2); i++) p = Mathf.Max(p, Mathf.Abs(samples[i]));
                return p;
            }
        }
    }
}
