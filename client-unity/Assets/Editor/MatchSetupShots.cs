using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace Planes.EditorTools
{
    // Pictures of the battle setup window for checking its layout: press Play, wait for the main menu, then run
    // Tools > Battle for the Planes > Match Setup screenshots. It sets the Game view to 1920 x 1080, 2560 x 1440 and
    // 3840 x 2160 in turn and walks through a Commander deck, a 60-card deck, a random deck, an AI with no valid
    // deck, a Forge portrait and the battlefield strip, saving PNGs to Temp/MatchSetupShots. Your deck choice, the
    // AI opponent settings and the battlefield are put back afterwards.
    public static class MatchSetupShots
    {
        static readonly List<KeyValuePair<float, Action>> steps = new List<KeyValuePair<float, Action>>();
        static float clock;
        static string outDir;

        [MenuItem("Tools/Battle for the Planes/Match Setup screenshots")]
        public static void Run()
        {
            if (!EditorApplication.isPlaying) { Debug.LogError("MatchSetupShots: press Play and wait for the main menu first."); return; }
            var menu = Menu();
            var decks = menu != null ? Field(menu, "decks") as JArray : null;
            if (decks == null) { Debug.LogError("MatchSetupShots: the main menu has no decks yet."); return; }
            outDir = Path.GetFullPath("Temp/MatchSetupShots");
            Directory.CreateDirectory(outDir);

            int savedOpp = PlayerPrefs.GetInt("planes.oppMode", 0);
            string savedDeck = PlayerPrefs.GetString("planes.playDeck", ""), savedOppDeck = PlayerPrefs.GetString("planes.oppDeck", "");
            string savedMat = Playmats.Current.Id;
            int savedAvatar = AiSetup.Avatar;

            var all = decks.OfType<JObject>().ToList();
            var commander = all.FirstOrDefault(d => d.Value<string>("kind") != "constructed" && d.Value<string>("source") == "custom" && !string.IsNullOrEmpty(d.Value<string>("artCard")))
                            ?? all.FirstOrDefault(d => d.Value<string>("kind") != "constructed" && !string.IsNullOrEmpty(d.Value<string>("artCard")));
            var sixty = all.FirstOrDefault(d => d.Value<string>("kind") == "constructed" && d.Value<string>("source") == "custom")
                        ?? all.FirstOrDefault(d => d.Value<string>("kind") == "constructed");
            JObject fake = null;
            if (sixty == null && commander != null)
            {
                // no 60-card deck in the library: borrow a Commander deck's art for a stand-in, in memory only
                fake = (JObject)commander.DeepClone();
                fake["id"] = "match-setup-shots-sixty";
                fake["kind"] = "constructed";
                fake["format"] = "Standard";
                fake["name"] = "Keepers of the Shattered Sky";
                fake["colors"] = "WU";
                fake.Remove("commanders");
                decks.Add(fake);
                sixty = fake;
            }
            var longest = all.OrderByDescending(d => (d.Value<string>("name") ?? "").Length).First();

            steps.Clear();
            clock = 0;
            Action<string, int, int> size = (n, w, h) => Add(0.2f, () => SetGameViewSize(n, w, h));
            Action<Action> setup = a => Add(0.1f, () => { a(); Call(menu, "CloseOverlay"); Call(menu, "OpenBattleSetup"); });
            Action<string, float> shot = (name, wait) => Add(wait, () => ScreenCapture.CaptureScreenshot(Path.Combine(outDir, name + ".png")));

            foreach (var res in new[] { new[] { 1920, 1080 }, new[] { 2560, 1440 }, new[] { 3840, 2160 } })
            {
                string tag = res[0] + "x" + res[1];
                size("MatchSetup " + tag, res[0], res[1]);
                setup(() => { Use(commander); PlayerPrefs.SetInt("planes.oppMode", 0); AiSetup.Avatar = AiSetup.CommanderArt; });
                shot(tag + "-commander", 5f);
                setup(() => Use(sixty));
                shot(tag + "-sixty", 5f);
            }
            // the rest at 1080p
            size("MatchSetup 1920x1080", 1920, 1080);
            setup(() => Use(null));
            shot("random-deck", 2f);
            setup(() => { Use(commander); PlayerPrefs.SetInt("planes.oppMode", 2); PlayerPrefs.SetString("planes.oppDeck", "no-such-deck"); });
            shot("ai-without-deck", 3f);
            setup(() => { PlayerPrefs.SetInt("planes.oppMode", 1); AiSetup.Avatar = 0; });
            shot("forge-portrait-mirror", 3f);
            setup(() => { Use(longest); PlayerPrefs.SetInt("planes.oppMode", 0); AiSetup.Avatar = AiSetup.RandomAvatar; });
            shot("longest-name", 4f);
            Add(0.3f, () => ClickControl("Next"));
            Add(0.3f, () => ClickControl("Next"));
            Add(0.3f, () => ClickControl("FieldChoice4"));
            shot("strip-scrolled-and-picked", 1.5f);
            Add(0.3f, () => ClickControl("Previous"));
            Add(0.3f, () => ClickControl("FieldChoice0"));
            shot("strip-back", 1.5f);
            Add(0.3f, () => Feel("Start", f => f.OnPointerEnter(null)));
            Add(0.1f, () => Feel("ChangeDeck", f => f.OnPointerEnter(null)));
            shot("hover-start-and-change", 0.6f);
            Add(0.1f, () => Feel("Start", f => f.OnPointerDown(new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current) { button = UnityEngine.EventSystems.PointerEventData.InputButton.Left })));
            shot("press-start", 0.6f);
            Add(0.1f, () => { Feel("Start", f => { f.OnPointerUp(null); f.OnPointerExit(null); }); Feel("ChangeDeck", f => f.OnPointerExit(null)); });

            Add(0.5f, () =>
            {
                if (fake != null) decks.Remove(fake);
                PlayerPrefs.SetInt("planes.oppMode", savedOpp);
                if (savedDeck.Length > 0) PlayerPrefs.SetString("planes.playDeck", savedDeck); else PlayerPrefs.DeleteKey("planes.playDeck");
                if (savedOppDeck.Length > 0) PlayerPrefs.SetString("planes.oppDeck", savedOppDeck); else PlayerPrefs.DeleteKey("planes.oppDeck");
                AiSetup.Avatar = savedAvatar;
                Playmats.Select(savedMat);
                PlayerPrefs.Save();
                Call(menu, "CloseOverlay");
                Debug.Log("MatchSetupShots: saved to " + outDir + " and put your settings back.");
            });

            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            start = Time.realtimeSinceStartup;
        }

        static float start;

        static void Add(float wait, Action a)
        {
            clock += wait;
            steps.Add(new KeyValuePair<float, Action>(clock, a));
        }

        static void Tick()
        {
            float t = Time.realtimeSinceStartup - start;
            while (steps.Count > 0 && steps[0].Key <= t)
            {
                var a = steps[0].Value;
                steps.RemoveAt(0);
                try { a(); } catch (Exception e) { Debug.LogException(e); }
            }
            if (steps.Count == 0 || !EditorApplication.isPlaying) { EditorApplication.update -= Tick; steps.Clear(); }
        }

        static void Use(JObject deck)
        {
            if (deck == null) PlayerPrefs.DeleteKey("planes.playDeck");
            else PlayerPrefs.SetString("planes.playDeck", deck.Value<string>("id"));
        }

        static void ClickControl(string name)
        {
            var go = GameObject.Find(name);
            var b = go != null ? go.GetComponent<UnityEngine.UI.Button>() : null;
            if (b == null) { Debug.LogWarning("MatchSetupShots: no control " + name); return; }
            if (b.IsInteractable()) b.onClick.Invoke();
        }

        static void Feel(string name, Action<SetupFeel> a)
        {
            var go = GameObject.Find(name);
            var f = go != null ? go.GetComponent<SetupFeel>() : null;
            if (f != null) a(f);
        }

        static MainMenu Menu()
        {
            return typeof(MainMenu).GetField("current", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null) as MainMenu;
        }

        static object Field(object o, string name)
        {
            return o.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(o);
        }

        static void Call(object o, string name)
        {
            o.GetType().GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(o, null);
        }

        // ---- the Game view's resolution (UnityEditor internals, through reflection)

        static void SetGameViewSize(string label, int w, int h)
        {
            var asm = typeof(Editor).Assembly;
            var sizesType = asm.GetType("UnityEditor.GameViewSizes");
            var single = typeof(ScriptableSingleton<>).MakeGenericType(sizesType);
            var sizes = single.GetProperty("instance").GetValue(null);
            var group = sizesType.GetMethod("GetGroup").Invoke(sizes, new object[] { (int)GameViewSizeGroupType.Standalone });
            var groupType = group.GetType();
            int index = -1;
            var texts = (string[])groupType.GetMethod("GetDisplayTexts").Invoke(group, null);
            for (int i = 0; i < texts.Length; i++) if (texts[i].StartsWith(label)) index = i;
            if (index < 0)
            {
                var sizeType = asm.GetType("UnityEditor.GameViewSize");
                var kind = Enum.Parse(asm.GetType("UnityEditor.GameViewSizeType"), "FixedResolution");
                var size = Activator.CreateInstance(sizeType, kind, w, h, label);
                groupType.GetMethod("AddCustomSize").Invoke(group, new[] { size });
                index = (int)groupType.GetMethod("GetTotalCount").Invoke(group, null) - 1;
            }
            var gv = EditorWindow.GetWindow(asm.GetType("UnityEditor.GameView"));
            gv.GetType().GetMethod("SizeSelectionCallback", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
              .Invoke(gv, new object[] { index, null });
        }
    }
}
