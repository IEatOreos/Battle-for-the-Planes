using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Planes.EditorTools
{
    // Pictures of the deck editor for checking its look: press Play, wait for the main menu, then run
    // Tools > Battle for the Planes > Deck Editor screenshots. It opens a Commander deck at 1920 x 1080, 2560 x 1440 and
    // 3840 x 2160, then at 1080p a 60-card deck, its sideboard, a deck with partner commanders (when you have one),
    // a new deck with no commander, the filter drawer, the table view and the Done button hovered and focused.
    // PNGs go to Temp/DeckEditorShots. Nothing is saved: every deck is closed without saving.
    public static class DeckEditorShots
    {
        static readonly List<KeyValuePair<float, Action>> steps = new List<KeyValuePair<float, Action>>();
        static float clock, start;
        static string outDir;

        [MenuItem("Tools/Battle for the Planes/Deck Editor screenshots")]
        public static void Run()
        {
            if (!EditorApplication.isPlaying) { Debug.LogError("DeckEditorShots: press Play and wait for the main menu first."); return; }
            var menu = Menu();
            var decks = menu != null ? Field(menu, "decks") as JArray : null;
            if (decks == null) { Debug.LogError("DeckEditorShots: the main menu has no decks yet."); return; }
            outDir = Path.GetFullPath("Temp/DeckEditorShots");
            Directory.CreateDirectory(outDir);

            var all = decks.OfType<JObject>().ToList();
            Func<JObject, int> leaders = d => d["commanders"] is JArray a ? a.Count : 0;
            var commander = all.FirstOrDefault(d => d.Value<string>("kind") != "constructed" && leaders(d) == 1 && d.Value<string>("source") == "custom")
                            ?? all.FirstOrDefault(d => d.Value<string>("kind") != "constructed" && leaders(d) == 1);
            var partners = all.FirstOrDefault(d => leaders(d) >= 2);
            var sixty = all.FirstOrDefault(d => d.Value<string>("kind") == "constructed" && d.Value<string>("source") == "custom")
                        ?? all.FirstOrDefault(d => d.Value<string>("kind") == "constructed");

            steps.Clear();
            clock = 0;
            Action<string, int, int> size = (n, w, h) => Add(0.3f, () => SetGameViewSize(n, w, h));
            Action<JObject> open = d => Add(0.2f, () => { CloseBuilder(menu); if (d != null) CallArgs(menu, "OpenBuilder", d.Value<string>("id")); });
            Action<string, float> shot = (name, wait) => Add(wait, () => ScreenCapture.CaptureScreenshot(Path.Combine(outDir, name + ".png")));

            foreach (var res in new[] { new[] { 1920, 1080 }, new[] { 2560, 1440 }, new[] { 3840, 2160 } })
            {
                string tag = res[0] + "x" + res[1];
                size("DeckEditor " + tag, res[0], res[1]);
                open(commander ?? sixty);
                shot(tag + "-commander", 7f);
            }
            size("DeckEditor 1920x1080", 1920, 1080);
            if (sixty != null)
            {
                open(sixty);
                shot("sixty", 7f);
                Add(0.2f, () => { var b = Builder(menu); if (b != null) { SetField(b, "tab", "sideboard"); CallArgs(b, "RefreshPanel"); } });
                shot("sixty-sideboard", 1.5f);
            }
            else
            {
                // no 60-card deck in the library: a new, empty one (never saved)
                Add(0.2f, () => { CloseBuilder(menu); var b = CallArgs(menu, "NewBuilder"); if (b != null) CallArgs(b, "OpenNew", "constructed", "Standard", "Shots: new 60-card deck", null, false); });
                shot("sixty-new", 6f);
                Add(0.2f, () => { var b = Builder(menu); if (b != null) { SetField(b, "tab", "sideboard"); CallArgs(b, "RefreshPanel"); } });
                shot("sixty-new-sideboard", 1.5f);
            }
            if (partners != null) { open(partners); shot("partners", 7f); }
            else Add(0f, () => Debug.Log("DeckEditorShots: no deck with partner commanders in the library; skipped."));
            Add(0.2f, () => { CloseBuilder(menu); var b = CallArgs(menu, "NewBuilder"); if (b != null) CallArgs(b, "OpenNew", "commander", null, "Shots: no commander", null, false); });
            shot("no-commander", 6f);
            open(commander ?? sixty);
            Add(6f, () => { var b = Builder(menu); if (b != null) CallArgs(b, "ToggleDrawer"); });
            shot("filters", 2f);
            Add(0.2f, () => { var b = Builder(menu); if (b != null) { CallArgs(b, "ToggleDrawer"); CallArgs(b, "SetTableView", true); } });
            shot("table", 4f);
            Add(0.2f, () => { var b = Builder(menu); if (b != null) CallArgs(b, "SetTableView", false); });
            Add(2f, () => Pointer("Done", true));
            shot("done-hover", 0.8f);
            Add(0.1f, () => { Pointer("Done", false); var go = GameObject.Find("Done"); if (go != null && EventSystem.current != null) EventSystem.current.SetSelectedGameObject(go); });
            shot("done-focus", 0.8f);
            Add(0.5f, () =>
            {
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
                CloseBuilder(menu);
                Debug.Log("DeckEditorShots: saved to " + outDir + ".");
            });

            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            start = Time.realtimeSinceStartup;
        }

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

        /// <summary>Closes the open editor without saving (the Close the Back button reaches when nothing changed).</summary>
        static void CloseBuilder(MainMenu menu)
        {
            var b = Builder(menu);
            if (b != null && b.IsOpen) CallArgs(b, "Close");
        }

        static DeckBuilder Builder(MainMenu menu) { return Field(menu, "builder") as DeckBuilder; }

        static void Pointer(string name, bool enter)
        {
            var go = GameObject.Find(name);
            if (go == null) { Debug.LogWarning("DeckEditorShots: no control " + name); return; }
            var data = new PointerEventData(EventSystem.current);
            if (enter) ExecuteEvents.Execute(go, data, ExecuteEvents.pointerEnterHandler);
            else ExecuteEvents.Execute(go, data, ExecuteEvents.pointerExitHandler);
        }

        static MainMenu Menu()
        {
            return typeof(MainMenu).GetField("current", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null) as MainMenu;
        }

        static object Field(object o, string name)
        {
            return o.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(o);
        }

        static void SetField(object o, string name, object value)
        {
            o.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(o, value);
        }

        static object CallArgs(object o, string name, params object[] args)
        {
            var m = o.GetType().GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                     .FirstOrDefault(x => x.Name == name && x.GetParameters().Length == (args == null ? 0 : args.Length));
            if (m == null) { Debug.LogWarning("DeckEditorShots: no method " + name); return null; }
            return m.Invoke(o, args);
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
