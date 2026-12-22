// Battle for the Planes - the Step 3.8 review route, recorded from the Game view at 1920 x 1080 and 60 fps with the UI
// sounds (Step38Review.cs explains the menu). The route follows the study's order: search, add, table remove and undo,
// craft mode, a single craft, the bulk review cancelled, reopened, refused (the collection changed meanwhile), confirmed,
// a duplicate answer, a failed save, the retry and the return to the filtered library.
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

namespace Planes.EditorTools
{
    public static class Step38Route
    {
        public static readonly List<string> Log = new List<string>();
        static float t0;

        static IEnumerator At(float t)
        {
            while (Time.unscaledTime - t0 < t - 0.0005f) yield return null;
        }

        static void Note(string what)
        {
            string line = (Time.unscaledTime - t0).ToString("0.000") + "  frame " + (Recorder.Live != null ? Recorder.Live.Frames : -1) + "  " + what;
            Log.Add(line);
            try { File.AppendAllText(Path.Combine(Step38Review.OutDir, "route-progress.txt"), line + "\n"); } catch (Exception) { }
        }

        public static void GameView(int w, int h)
        {
            typeof(DeckEditorShots).GetMethod("SetGameViewSize", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { "Step38 " + w + "x" + h, w, h });
        }

        /// <summary>The sandbox's player as the seed left them (the route can be recorded again and again).</summary>
        public static void Reset()
        {
            Step38Review.Wallet(5, 3, 5, 1);
            Step38Review.SetCollection((Dictionary<string, int>)typeof(Step38Review).GetMethod("Owned", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null));
            string river = Drive.DeckId("Riverlight");
            if (river != null) { PlayerPrefs.SetString("planes.playDeck", river); PlayerPrefs.Save(); }
        }

        static T Find<T>(Transform under, string name) where T : Component
        {
            if (under == null) return null;
            T found = null;      // the newest one: a window rebuilt this frame leaves the old one until the frame ends
            foreach (var t in under.GetComponentsInChildren<T>(true)) if (t.gameObject.name == name && t.gameObject.activeInHierarchy) found = t;
            return found;
        }

        static RectTransform CellOf(DeckBuilder b, Func<JObject, bool> which)
        {
            var cells = (System.Collections.IList)Drive.Get(b, "cells");
            foreach (var c in cells)
            {
                var card = (JObject)c.GetType().GetField("Card").GetValue(c);
                var rt = (RectTransform)c.GetType().GetField("Root").GetValue(c);
                if (rt != null && which(card)) return rt;
            }
            return null;
        }

        static RectTransform SlotOf(DeckBuilder b, string name)
        {
            var slots = (Dictionary<string, RectTransform>)Drive.Get(b, "tableSlots");
            return slots.Where(kv => kv.Key.Split('|')[1] == name && kv.Value != null).Select(kv => kv.Value).FirstOrDefault();
        }

        public static IEnumerator Run(bool calm)
        {
            Log.Clear();
            var menu = Drive.Menu;
            string stompy = Drive.DeckId("Stompy");
            if (stompy == null) { Debug.LogError("Step38 route: seed the sandbox first (no Stompy deck)."); yield break; }
            Reset();
            Settings.ReducedMotion = calm;
            Settings.SoundVolume = calm ? 0 : Settings.SoundNames.Length - 1;      // the reduced version is silent, as in the study
            GameView(1920, 1080);
            yield return Drive.Wait(1f);

            // the library, filtered to "Stom", with Stompy selected; Play stays on Riverlight
            Drive.Call(menu, "ShowPage", Enum.Parse(typeof(MainMenu).GetNestedType("Page", BindingFlags.NonPublic), "Decks"));
            yield return Drive.Wait(0.6f);
            var box = (InputField)Drive.Get(menu, "deckSearchBox");
            box.text = "Stom";
            yield return Drive.Wait(0.6f);
            Drive.Call(menu, "Select", stompy);
            var order = (List<KeyValuePair<string, RectTransform>>)Drive.Get(menu, "tileOrder");
            var tile = order.FirstOrDefault(kv => kv.Key == stompy).Value;
            if (tile != null) EventSystem.current.SetSelectedGameObject(tile.gameObject);     // Stompy's tile has the focus
            Drive.Call(menu, "EditSelected");
            var b = Drive.Builder;
            Drive.Wrap(b);
            Drive.Listen();
            yield return Drive.Until(() => (bool)Drive.Get(b, "opened") && !b.GridLocked && Drive.Get(b, "results") != null, 30f, "Stompy");
            yield return Drive.Wait(2.5f);              // the first page's pictures
            Drive.InputOn(false);
            Pointer.Show();
            Pointer.Position = new Vector2(Screen.width * 0.42f, Screen.height * 0.55f);

            string file = Path.Combine(Step38Review.OutDir, calm ? "Step-3.8-Unity-reduced-motion.mp4" : "Step-3.8-Unity.mp4");
            var rec = new GameObject("Step38 recorder").AddComponent<Recorder>();
            rec.StillsAt = new[] { 1.25f, 2.45f, 3.36f, 5.62f, 11.47f, 14.05f, 16.33f, 18.55f, 20.8f, 25.0f };
            rec.StillsPrefix = Path.Combine(Step38Review.OutDir, calm ? "calm-" : "route-");
            rec.Begin(file);
            t0 = Time.unscaledTime;
            Note("recording " + file + (calm ? " (reduced motion, silent)" : " (UI sounds on, no music in the game)"));

            var search = (InputField)Drive.Get(b, "searchBox");
            yield return At(0.45f);
            yield return Drive.MoveTo(search, 0.35f, new Vector2(-60, 0));
            yield return At(0.85f);
            Note("focus search");
            yield return Drive.Click(search, PointerEventData.InputButton.Left, 0.03f);
            EventSystem.current.SetSelectedGameObject(search.gameObject, new BaseEventData(EventSystem.current));
            yield return At(0.9f);
            Note("type \"elf\" (the cards on show dim at once)");
            yield return Drive.Type(search, "elf", 0.1f);
            yield return Drive.Until(() => !b.GridLocked, 10f, "the search");
            Note("page accepted (" + ((JArray)Drive.Get(b, "results")).Count + " cards)");
            yield return Drive.Wait(0.25f);
            Func<Component> elf = () => CellOf(b, c => c.Value<string>("name") == "Llanowar Elves") ?? CellOf(b, c => true);
            yield return At(1.65f);
            yield return Drive.MoveTo(elf, 0.42f);
            Note("enter Llanowar Elves (80 ms highlight, preview at 280 ms)");
            yield return At(3.16f);
            Note("press add");
            yield return Drive.Click(elf, PointerEventData.InputButton.Left, 0.07f);
            yield return Drive.Until(() => Drive.Count("cue:AddAccepted") > 0, 5f, "the add");
            Note("add accepted");

            yield return At(3.7f);
            yield return Drive.MoveTo(search, 0.24f, new Vector2(120, 0));
            yield return At(3.94f);
            Note("clear the search");
            search.text = "";
            yield return At(4.1f);
            var tableBtn = Find<Button>((RectTransform)Drive.Get(b, "root"), "ViewTable");
            yield return Drive.MoveTo(tableBtn, 0.28f);
            yield return At(4.4f);
            Note("switch to the table");
            yield return Drive.Click(tableBtn, PointerEventData.InputButton.Left, 0.05f);
            yield return Drive.Wait(0.6f);
            Func<Component> slot = () => SlotOf(b, "Llanowar Elves");
            yield return At(5.0f);
            yield return Drive.MoveTo(slot, 0.42f, new Vector2(0, 40));
            yield return At(5.45f);
            Note("left-click the Llanowar Elves pile card: take one out");
            yield return Drive.Click(slot, PointerEventData.InputButton.Left, 0.06f);
            yield return Drive.Until(() => Drive.Count("cue:RemoveAccepted") > 0, 5f, "the removal");
            Note("removal accepted, table rebuilt in place");
            yield return At(6.3f);
            Func<Component> undo = () => Find<Button>((RectTransform)Drive.Get(b, "panel"), "Undo");
            yield return Drive.MoveTo(undo, 0.38f);
            yield return At(6.7f);
            Note("undo");
            yield return Drive.Click(undo, PointerEventData.InputButton.Left, 0.06f);
            yield return Drive.Until(() => Drive.Count("cue:UndoAccepted") > 0, 5f, "the undo");
            Note("undo accepted");
            yield return At(7.5f);
            var gridBtn = Find<Button>((RectTransform)Drive.Get(b, "root"), "ViewCollection");
            yield return Drive.MoveTo(gridBtn, 0.36f);
            yield return At(7.9f);
            Note("switch to the collection");
            yield return Drive.Click(gridBtn, PointerEventData.InputButton.Left, 0.05f);

            yield return At(8.5f);
            var craftBtn = (Button)Drive.Get(b, "craftBtn");
            yield return Drive.MoveTo(craftBtn, 0.36f);
            yield return At(8.9f);
            Note("craft mode on");
            yield return Drive.Click(craftBtn, PointerEventData.InputButton.Left, 0.05f);
            yield return Drive.Until(() => !b.GridLocked, 10f, "craft mode's page");
            yield return Drive.Wait(0.3f);
            RectTransform picked = CellOf(b, c => c["owned"] != null && c.Value<int?>("owned") == 0 && Profile.CraftRarity(c.Value<string>("rarity")) == "U");
            Func<Component> uncommon = () => picked;
            yield return At(9.45f);
            yield return Drive.MoveTo(uncommon, 0.45f);
            yield return At(9.95f);
            Note("review one copy (" + (picked != null ? CardName(b, picked) : "none") + ")");
            yield return Drive.Click(uncommon, PointerEventData.InputButton.Left, 0.06f);
            yield return Drive.Wait(0.3f);
            var popups = (RectTransform)Drive.Get(b, "popups");
            Func<Component> craftIt = () => Find<Button>(popups, "CraftIt");
            yield return At(10.9f);
            yield return Drive.MoveTo(craftIt, 0.4f);
            yield return At(11.35f);
            Note("confirm one");
            yield return Drive.Click(craftIt, PointerEventData.InputButton.Left, 0.06f);
            Note("one copy granted");
            yield return At(12.0f);
            Func<Component> close = () => Find<Button>(popups, "Close");
            yield return Drive.MoveTo(close, 0.3f);
            yield return At(12.35f);
            Note("close the review");
            yield return Drive.Click(close, PointerEventData.InputButton.Left, 0.05f);
            yield return Drive.Wait(0.15f);
            Func<Component> missing = () => Find<Button>((RectTransform)Drive.Get(b, "panel"), "CraftMissing");
            yield return Drive.MoveTo(missing, 0.3f);
            yield return At(12.75f);
            Note("review the missing five");
            yield return Drive.Click(missing, PointerEventData.InputButton.Left, 0.05f);
            yield return Drive.Wait(0.3f);
            Func<Component> cancel = () => Find<Button>(popups, "Cancel");
            yield return At(13.55f);
            yield return Drive.MoveTo(cancel, 0.42f);
            yield return At(14.0f);
            Note("cancel: closes in 100 ms, nothing spent");
            yield return Drive.Click(cancel, PointerEventData.InputButton.Left, 0.05f);
            yield return Drive.Wait(0.2f);
            yield return At(14.6f);
            yield return Drive.MoveTo(missing, 0.35f);
            yield return At(15.0f);
            Note("reopen the bulk review");
            yield return Drive.Click(missing, PointerEventData.InputButton.Left, 0.05f);
            yield return At(15.5f);
            // a pack brings one Elvish Mystic meanwhile: the quote on screen is stale now
            Profile.Data.Collection["|Elvish Mystic"] = (Profile.Data.Collection.TryGetValue("|Elvish Mystic", out var em) ? em : 0) + 1;
            Profile.Save();
            Step38Review.RaiseCollectionChanged();
            Note("meanwhile the collection changes (one Elvish Mystic from a pack)");
            Func<Component> all = () => Find<Button>(popups, "CraftAll");
            yield return At(15.75f);
            yield return Drive.MoveTo(all, 0.4f);
            yield return At(16.2f);
            Note("confirm the stale quote");
            yield return Drive.Click(all, PointerEventData.InputButton.Left, 0.06f);
            Note("refused: the cost is counted again, to confirm anew");
            yield return Drive.Wait(0.3f);
            yield return At(17.7f);
            yield return Drive.MoveTo(all, 0.45f);
            var allNow = Find<Button>(popups, "CraftAll");
            var replay = allNow != null ? allNow.onClick : null;
            yield return At(18.4f);
            Note("confirm the new quote");
            yield return Drive.Click(all, PointerEventData.InputButton.Left, 0.06f);
            Note("copies granted");
            yield return At(19.1f);
            Note("the same confirmation again (a duplicate): nothing");
            if (replay != null) replay.Invoke();

            yield return At(19.6f);
            Drive.Raw(new JObject { ["type"] = "debug_fail_writes", ["n"] = 1 });       // the sandbox engine's next write fails
            Func<Component> done = () => Find<Button>((RectTransform)Drive.Get(b, "panel"), "Done");
            yield return Drive.MoveTo(done, 0.55f);
            yield return At(20.6f);
            Note("Done (the write fails on purpose)");
            yield return Drive.Click(done, PointerEventData.InputButton.Left, 0.06f);
            yield return Drive.Until(() => Drive.Count("cue:Refused") >= 2, 5f, "the failed save");
            Note("save failed: the draft stays open");
            yield return At(22.3f);
            yield return Drive.MoveTo(done, 0.2f, new Vector2(30, 4));
            yield return At(22.8f);
            Note("retry Done");
            yield return Drive.Click(done, PointerEventData.InputButton.Left, 0.06f);
            yield return Drive.Until(() => !menu.BuilderOpen, 5f, "the save");
            Note("saved: back to the library");
            Drive.Unhover();
            yield return At(23.3f);
            Pointer.Position = new Vector2(Screen.width * 0.5f, Screen.height * 0.12f);
            yield return At(26.0f);
            var focused = EventSystem.current.currentSelectedGameObject;
            Note("library: search \"" + box.text + "\", focus " + (focused != null ? focused.name : "none") + ", Play " + PlayerPrefs.GetString("planes.playDeck", ""));
            rec.End();
            Note("stopped: " + rec.Frames + " frames at 60 fps (" + rec.Unique + " rendered), " + rec.CueCount + " sounds in the track");
            Drive.Release();
            Settings.ReducedMotion = false;
            Settings.SoundVolume = Settings.SoundNames.Length - 1;
            File.WriteAllLines(Path.Combine(Step38Review.OutDir, calm ? "route-reduced-motion.txt" : "route.txt"), Log.Concat(new[] { "", "traced:" }).Concat(Drive.Traced));
            Debug.Log("Step38 route:\n" + string.Join("\n", Log));
        }

        static string CardName(DeckBuilder b, RectTransform cell)
        {
            var cells = (System.Collections.IList)Drive.Get(b, "cells");
            foreach (var c in cells)
                if ((RectTransform)c.GetType().GetField("Root").GetValue(c) == cell)
                    return ((JObject)c.GetType().GetField("Card").GetValue(c)).Value<string>("name");
            return "?";
        }

        // ================================================================== stills

        public static IEnumerator Stills()
        {
            var menu = Drive.Menu;
            string pile = Drive.DeckId("Pile test"), partners = Drive.DeckId("Partners"), stompy = Drive.DeckId("Stompy");
            if (pile == null || partners == null || stompy == null) { Debug.LogError("Step38 stills: seed the sandbox first."); yield break; }
            Reset();
            foreach (var size in new[] { new[] { 1280, 720 }, new[] { 1920, 1080 } })
            {
                string tag = size[1] + "p";
                GameView(size[0], size[1]);
                Settings.ReducedMotion = false;
                yield return Drive.Wait(0.6f);
                // the longest pile: Pile test in the table, scrolled below the fold, the focus on a card down the pile
                yield return Drive.OpenDeck(pile);
                var b = Drive.Builder;
                Drive.Call(b, "SetTableView", true);
                yield return Drive.Wait(2.5f);
                var scroll = (ScrollRect)Drive.Get(b, "tableScroll");
                if (scroll != null) scroll.content.anchoredPosition = new Vector2(0, 260);
                var slot = SlotOf(b, "Kird Ape");
                if (slot != null) Drive.Hover(slot.gameObject);
                yield return Drive.Wait(1.2f);
                yield return Shot(tag + "-longest-pile");
                Drive.Unhover();
                Drive.Call(b, "Close");
                yield return Drive.Wait(0.5f);
                // the partner header: two leaders, each its own target
                yield return Drive.OpenDeck(partners);
                b = Drive.Builder;
                yield return Drive.Wait(2.5f);
                yield return Shot(tag + "-partner-header");
                Drive.Call(b, "Close");
                yield return Drive.Wait(0.5f);
                // reduced motion: a refusal's lasting note and an accepted edit, with no movement
                Settings.ReducedMotion = true;
                yield return Drive.OpenDeck(stompy);
                b = Drive.Builder;
                Drive.Call(b, "SetTableView", true);
                yield return Drive.Wait(2f);
                Drive.Call(b, "Refusal", "Couldn't save the deck. Your changes are still here; try again.");
                yield return Drive.Wait(0.4f);
                yield return Shot(tag + "-reduced-motion");
                Drive.Call(b, "Close");
                Settings.ReducedMotion = false;
                yield return Drive.Wait(0.5f);
            }
            GameView(1920, 1080);
        }

        /// <summary>The frame as rendered now (taken at the end of the frame, before anything closes).</summary>
        static IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            string path = Path.Combine(Step38Review.OutDir, name + ".png");
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.Destroy(tex);
            Debug.Log("Step38 still: " + path);
        }
    }

    // ====================================================================== the recorder

    /// <summary>Records the Game view in real time at 60 frames a second: the editor is held to 60 fps, each
    /// rendered frame fills the 60th-of-a-second slots that have come since the last one (a slow frame is shown on
    /// for as many slots as it took, as a screen recorder would), and the sound track mixes every sound the game
    /// starts (MenuAudio.Started) at the moment it starts, at its voice's volume times the sound setting
    /// (AudioListener.volume). H.264 and AAC in an MP4 (UnityEditor.Media.MediaEncoder).</summary>
    public sealed class Recorder : MonoBehaviour
    {
        public static Recorder Live;
        public int Frames, Unique, CueCount;
        /// <summary>Moments (seconds) to keep as PNG stills, from the very frames recorded.</summary>
        public float[] StillsAt = new float[0];
        public string StillsPrefix;
        int nextStill;
        const int Rate = 48000, Channels = 2, PerFrame = Rate / 60;
        MediaEncoder encoder;
        bool running;
        readonly List<float> mix = new List<float>();     // interleaved stereo, from the start
        int emitted;                                        // samples per channel already handed to the encoder
        int width, height, savedRate, savedVsync;
        float t0;

        public void Begin(string path)
        {
            Live = this;
            width = Screen.width; height = Screen.height;
            if (File.Exists(path)) File.Delete(path);
            var video = new VideoTrackAttributes
            {
                frameRate = new MediaRational(60), width = (uint)width, height = (uint)height, includeAlpha = false,
                bitRateMode = VideoBitrateMode.High,
            };
            var audio = new AudioTrackAttributes { sampleRate = new MediaRational(Rate), channelCount = Channels, language = "en" };
            encoder = new MediaEncoder(path, video, audio);
            savedRate = Application.targetFrameRate;
            savedVsync = QualitySettings.vSyncCount;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;
            MenuAudio.Started += Heard;
            t0 = Time.unscaledTime;
            running = true;
            StartCoroutine(Loop());
        }

        float Now { get { return Time.unscaledTime - t0; } }

        void Heard(AudioClip clip, float volume)
        {
            if (!running || clip == null) return;
            CueCount++;
            int ch = clip.channels, n = clip.samples;
            var data = new float[n * ch];
            if (!clip.GetData(data, 0)) return;
            float gain = volume * AudioListener.volume;
            double step = (double)clip.frequency / Rate;
            int outFrames = (int)(n / step);
            int start = Mathf.Max(emitted, Mathf.RoundToInt(Now * Rate));
            int need = (start + outFrames) * Channels;
            while (mix.Count < need) mix.Add(0f);
            for (int i = 0; i < outFrames; i++)
            {
                double src = i * step;
                int s0 = (int)src;
                float f = (float)(src - s0);
                int s1 = Mathf.Min(s0 + 1, n - 1);
                for (int c = 0; c < Channels; c++)
                {
                    int sc = ch == 1 ? 0 : Mathf.Min(c, ch - 1);
                    float v = Mathf.Lerp(data[s0 * ch + sc], data[s1 * ch + sc], f);
                    mix[(start + i) * Channels + c] += v * gain;
                }
            }
        }

        IEnumerator Loop()
        {
            var wait = new WaitForEndOfFrame();
            while (running)
            {
                yield return wait;
                if (!running) break;
                int slot = Mathf.FloorToInt(Now * 60f);
                if (slot < Frames) continue;                  // this 60th already has its frame
                var shot = ScreenCapture.CaptureScreenshotAsTexture();
                Texture2D frame = shot;
                if (shot.format != TextureFormat.RGBA32 || shot.width != width || shot.height != height)
                {
                    frame = new Texture2D(width, height, TextureFormat.RGBA32, false);
                    if (shot.width == width && shot.height == height) frame.SetPixels32(shot.GetPixels32());
                    frame.Apply();
                    Destroy(shot);
                }
                Unique++;
                while (nextStill < StillsAt.Length && Now >= StillsAt[nextStill])
                {
                    File.WriteAllBytes(StillsPrefix + StillsAt[nextStill].ToString("00.00") + "s.png", frame.EncodeToPNG());
                    nextStill++;
                }
                while (Frames <= slot)
                {
                    encoder.AddFrame(frame);
                    Frames++;
                    Emit(Frames * PerFrame);
                }
                Destroy(frame);
            }
        }

        /// <summary>Hands the sound track up to a sample (per channel) to the encoder, clipped to [-1, 1].</summary>
        void Emit(int upTo)
        {
            int count = upTo - emitted;
            if (count <= 0) return;
            using (var buf = new NativeArray<float>(count * Channels, Allocator.Temp))
            {
                var b = buf;
                for (int i = 0; i < count * Channels; i++)
                {
                    int at = emitted * Channels + i;
                    b[i] = at < mix.Count ? Mathf.Clamp(mix[at], -1f, 1f) : 0f;
                }
                encoder.AddSamples(buf);
            }
            emitted = upTo;
        }

        public void End()
        {
            running = false;
            MenuAudio.Started -= Heard;
            Application.targetFrameRate = savedRate;
            QualitySettings.vSyncCount = savedVsync;
            if (encoder != null) { encoder.Dispose(); encoder = null; }
            File.WriteAllText(Path.Combine(Step38Review.OutDir, "track-peak.txt"), "peak " + (mix.Count > 0 ? mix.Max(Mathf.Abs) : 0f).ToString("0.000") + " over " + mix.Count / Channels + " samples; " + Frames + " frames at 60 fps, " + Unique + " of them rendered (the rest held over a slow frame)");
            Live = null;
            Destroy(gameObject);
        }
    }
}
