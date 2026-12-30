// Battle for the Planes - Step 9.12 recorder: watches cards by id while a combat plays out (Step912Routes.cs).
// A plain class run every frame by the game's own Ticker (an editor-folder MonoBehaviour would not attach).
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Planes.EditorTools
{
    /// <summary>Watches cards by id every frame while a combat plays out and notes each change, with the clip time.</summary>
    public sealed class Sampler912
    {
        public Func<Dictionary<int, CardWidget>> Widgets;
        public Func<Dictionary<int, CardWidget>> Lingering;
        public Action<string> Note;
        public readonly HashSet<int> Ids = new HashSet<int>();
        readonly Dictionary<int, CardWidget> last = new Dictionary<int, CardWidget>();
        readonly Dictionary<int, string> state = new Dictionary<int, string>();
        public readonly Dictionary<int, int> NotOnTop = new Dictionary<int, int>();
        public readonly Dictionary<int, int> LeavingFrames = new Dictionary<int, int>();
        public readonly Dictionary<int, float> GoneAt = new Dictionary<int, float>();
        public readonly Dictionary<int, Vector2> LastPos = new Dictionary<int, Vector2>();
        public readonly Dictionary<int, List<string>> Events = new Dictionary<int, List<string>>();
        // the correction pass after the full-match review: when each card's blows landed on it (rendered frame), frames in
        // which its pile showed it while it was still on the table, frames it was leaving with a blow still on its way, and
        // how far it had strayed from its place in the fight when it was hit
        public Func<HashSet<int>> PileTops;
        public readonly Dictionary<int, List<int>> ContactFrames = new Dictionary<int, List<int>>();
        public readonly Dictionary<int, int> EarlyPile = new Dictionary<int, int>();
        public readonly Dictionary<int, int> LeftEarly = new Dictionary<int, int>();
        public readonly Dictionary<int, float> Strayed = new Dictionary<int, float>();
        readonly Dictionary<int, int> pending = new Dictionary<int, int>();

        static void Add(Dictionary<int, int> to, int id) { to[id] = (to.TryGetValue(id, out var n) ? n : 0) + 1; }

        public void Update()
        {
            if (Widgets == null) return;
            var live = Widgets();
            var ling = Lingering != null ? Lingering() : null;
            var tops = PileTops != null ? PileTops() : null;
            foreach (int id in Ids)
            {
                CardWidget w = null;
                if (live != null && live.TryGetValue(id, out var lw) && lw != null) w = lw;
                else if (ling != null && ling.TryGetValue(id, out var gw) && gw != null) w = gw;
                else if (last.TryGetValue(id, out var kept) && kept != null) w = kept;
                if (w == null)
                {
                    if (last.ContainsKey(id) && !GoneAt.ContainsKey(id)) { GoneAt[id] = Time.time; Mark(id, "gone from the screen"); }
                    continue;
                }
                last[id] = w;
                LastPos[id] = ((RectTransform)w.transform).anchoredPosition;
                pending.TryGetValue(id, out int before);
                // the one that stands: how far it is from its place in the fight in the last frame before it is hit
                if (w.PendingContacts > 0 && !w.Lunging && w.Held != null) Strayed[id] = (LastPos[id] - w.Held.Value).magnitude;
                if (w.PendingContacts < before)
                {
                    if (!ContactFrames.TryGetValue(id, out var frames)) ContactFrames[id] = frames = new List<int>();
                    frames.Add(Time.frameCount);
                    Mark(id, "hit (frame " + Time.frameCount + ")");
                }
                pending[id] = w.PendingContacts;
                if (w.Departing && w.PendingContacts > 0) Add(LeftEarly, id);
                if (tops != null && tops.Contains(id) && !w.Arrived) Add(EarlyPile, id);
                var d = w.Data;
                bool inGame = live != null && live.ContainsKey(id);
                string s = (inGame ? "in game" : "off the game's table") + (d != null && d.Value<bool?>("tapped") == true ? ", tapped" : "") +
                           (d != null && d.Value<bool?>("attacking") == true ? ", attacking" : "") + (d != null && d.Value<bool?>("blocking") == true ? ", blocking" : "") +
                           (w.Lunging ? ", swinging" : "") + (w.Leaving ? ", leaving" : "") + (w.Departing ? ", going to its pile" : "") +
                           (w.PendingContacts > 0 ? ", blow on its way" : "");
                if (!state.TryGetValue(id, out var was) || was != s) { state[id] = s; Mark(id, s); }
                if (w.Leaving)
                {
                    LeavingFrames[id] = (LeavingFrames.TryGetValue(id, out var n) ? n : 0) + 1;
                    // drawn above every other card: the last of the cards layer's children that are cards
                    var parent = w.transform.parent;
                    bool top = true;
                    for (int i = w.transform.GetSiblingIndex() + 1; i < parent.childCount; i++)
                    {
                        var other = parent.GetChild(i).GetComponent<CardWidget>();
                        // another card leaving at the same moment (both die) may lie above it: they share the top
                        if (other != null && !other.Leaving && parent.GetChild(i).gameObject.activeInHierarchy) { top = false; break; }
                    }
                    if (!top) NotOnTop[id] = (NotOnTop.TryGetValue(id, out var m) ? m : 0) + 1;
                }
            }
        }

        void Mark(int id, string what)
        {
            if (!Events.TryGetValue(id, out var list)) Events[id] = list = new List<string>();
            list.Add(what);
            if (Note != null) Note("SAMPLE #" + id + ": " + what);
        }
    }

}
