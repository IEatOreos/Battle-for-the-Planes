// Battle for the Planes - Step 9.14 evidence: the unclear cases of the 9.13 full-match review
// (handoff to-claude/2026-12-29-step-9-13-full-match-review.md), run by the 9.11 recorder on the disposable sandbox only:
//
//   defeat914   a reduced-motion defeat left at once (the sandbox's first finished game, so a real achievement is earned:
//               its notice is counted), a ranked defeat, a reduced defeat watched to its end, and a win (the brightest
//               result); each with its frame, event and sound times on one clock (<clip>-timebase.csv) and the contrast of
//               the small record line measured on the screen
//   labels914   four players of one name, two and then five attackers, at native 1080p and 720p, moving: on every rendered
//               frame the gaps between the instruction's letters, the names over the attackers, the name plates, the
//               portraits and the card preview
//   parked914   a dense duel at both sizes with the drawn pointer left lying on the attack: declared, taken back,
//               declared again, confirmed, blows, deaths. What lies under the pointer is found by Unity's own raycast on
//               every frame, so a card that comes to the pointer is "entered" as with a real mouse
//   swing914    a double striker's two swings (the second is 3 dB quieter) beside two different attackers (both full)
//   opening914  two returns and one, then the first thing the player does with the table (a land), timed from Confirm
//   mouse914    parked914 at 1080p with the Windows cursor, read by Unity's own input module (OS-CURSOR; only when named
//               in -step911only, because it moves the real mouse; it presses no button)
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
using Object = UnityEngine.Object;

namespace Planes.EditorTools
{
    static partial class R911
    {
        // ================================================================== who overlaps whom, every rendered frame

        /// <summary>The nearest two kinds of label came to each other (overlay units: 1080p pixels), below zero when they
        /// overlapped, and when.</summary>
        sealed class Nearest { public float Gap = float.MaxValue; public string At = "", Who = ""; public int Frames; }

        static readonly Dictionary<string, Nearest> labelGaps = new Dictionary<string, Nearest>();
        static MethodInfo overlayRect, onScreenRect;

        static void LabelsBegin()
        {
            labelGaps.Clear();
            var t = typeof(Board);
            overlayRect = t.GetMethod("OverlayRect", BindingFlags.NonPublic | BindingFlags.Instance);
            onScreenRect = t.GetMethod("OnScreenRect", BindingFlags.NonPublic | BindingFlags.Instance);
            Canvas.willRenderCanvases -= LabelsFrame;
            Canvas.willRenderCanvases += LabelsFrame;       // (after the texts have been laid out this frame)
        }

        static void LabelsEnd() { Canvas.willRenderCanvases -= LabelsFrame; }

        static Rect Over(RectTransform rt) => (Rect)overlayRect.Invoke(B, new object[] { rt, -1f });

        /// <summary>The drawn letters of a text (not its box), in overlay units.</summary>
        static Rect? Letters(Text text)
        {
            var overlay = Drive.Get(B, "overlay") as RectTransform;
            var verts = text.cachedTextGenerator.verts;
            float k = 1f / text.pixelsPerUnit;
            Rect? all = null;
            for (int i = 0; i + 3 < verts.Count; i += 4)
            {
                Vector2 a = overlay.InverseTransformPoint(text.transform.TransformPoint(verts[i].position * k));
                Vector2 b = overlay.InverseTransformPoint(text.transform.TransformPoint(verts[i + 2].position * k));
                var r = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
                if (r.width < 0.5f || r.height < 0.5f) continue;       // spaces, and the letters of a colour tag
                all = all == null ? r : Rect.MinMaxRect(Mathf.Min(all.Value.xMin, r.xMin), Mathf.Min(all.Value.yMin, r.yMin), Mathf.Max(all.Value.xMax, r.xMax), Mathf.Max(all.Value.yMax, r.yMax));
            }
            return all;
        }

        static float Apart(Rect a, Rect b)
        {
            float x = Mathf.Max(a.xMin, b.xMin) - Mathf.Min(a.xMax, b.xMax), y = Mathf.Max(a.yMin, b.yMin) - Mathf.Min(a.yMax, b.yMax);
            return x > 0 && y > 0 ? Mathf.Sqrt(x * x + y * y) : Mathf.Max(x, y);
        }

        static void LabelsFrame()
        {
            if (B == null || ResultScreen() != null) return;
            var tags = (Drive.Get(B, "defenderTags") as Dictionary<int, RectTransform>).Where(kv => kv.Value != null && kv.Value.gameObject.activeInHierarchy)
                .Select(kv => new { Name = "\"" + kv.Value.GetComponentInChildren<Text>().text + "\" over " + Name(Live(kv.Key)), Box = Over(kv.Value) }).ToList();
            var bannerText = Drive.Get(B, "bannerText") as Text;
            Rect? words = bannerText != null && bannerText.gameObject.activeInHierarchy ? Letters(bannerText) : null;
            var plates = new List<KeyValuePair<string, Rect>>();
            var faces = new List<KeyValuePair<string, Rect>>();
            foreach (System.Collections.DictionaryEntry kv in (System.Collections.IDictionary)Drive.Get(B, "huds"))
            {
                var args = new object[] { ((PlayerHud)kv.Value).NamePlate, null };
                if ((bool)onScreenRect.Invoke(B, args)) plates.Add(new KeyValuePair<string, Rect>("plate of player " + kv.Key, (Rect)args[1]));
            }
            foreach (var kv in Avatars) faces.Add(new KeyValuePair<string, Rect>("portrait of player " + kv.Key, Over(kv.Value.Portrait)));
            for (int i = 0; i < tags.Count; i++)
            {
                if (words != null) Near("name tag to instruction", Apart(tags[i].Box, words.Value), tags[i].Name);
                for (int j = i + 1; j < tags.Count; j++) Near("name tag to name tag", Apart(tags[i].Box, tags[j].Box), tags[i].Name + " and " + tags[j].Name);
                foreach (var p in plates) Near("name tag to name plate", Apart(tags[i].Box, p.Value), tags[i].Name + " and " + p.Key);
                foreach (var f in faces) Near("name tag to portrait", Apart(tags[i].Box, f.Value), tags[i].Name + " and " + f.Key);
            }
            if (words != null)
            {
                foreach (var p in plates) Near("instruction to name plate", Apart(words.Value, p.Value), p.Key);
                foreach (var f in faces) Near("instruction to portrait", Apart(words.Value, f.Value), f.Key);
            }
            foreach (var part in new[] { "previewPanel", "tipBox" })
            {
                var rt = Drive.Get(B, part) as RectTransform;
                if (rt == null || !rt.gameObject.activeInHierarchy || !PreviewUp) continue;
                var box = Over(rt);
                string what = part == "tipBox" ? "preview's notes" : "preview";
                foreach (var t in tags) Near(what + " to name tag", Apart(box, t.Box), t.Name);
                if (words != null) Near(what + " to instruction", Apart(box, words.Value), "");
                foreach (var p in plates) if (p.Key != "plate of player " + You) Near(what + " to an opponent's name plate", Apart(box, p.Value), p.Key);
            }
        }

        static void Near(string kind, float gap, string who)
        {
            Nearest n;
            if (!labelGaps.TryGetValue(kind, out n)) labelGaps[kind] = n = new Nearest();
            n.Frames++;
            if (gap >= n.Gap) return;
            n.Gap = gap;
            n.Who = who;
            n.At = rec != null ? clipName + " " + ClipAt + " frame " + rec.VideoFrame : "";
        }

        static void LabelsReport(string label)
        {
            foreach (var kv in labelGaps.OrderBy(k => k.Key))
                Check(kv.Value.Gap >= (kv.Key == "name tag to instruction" ? 4f : 0f),
                      label + ": " + kv.Key + ": nearest " + kv.Value.Gap.ToString("0.0") + " units in " + kv.Value.Frames + " looks (" + kv.Value.Who + "; " + kv.Value.At + ")");
            foreach (var must in new[] { "name tag to instruction", "name tag to name tag", "preview to name tag", "preview to instruction" })
                if (!labelGaps.ContainsKey(must)) Untested(label + ": " + must + " (the two never showed together)");
        }

        // ================================================================== labels: two and five attackers, both sizes

        public static IEnumerator Labels914()
        {
            Note("=== 9.14 labels: four players of one name; the instruction, the names over the attackers, the plates and the preview, moving, at both sizes");
            yield return StartFromSetup("Review Neheb", null, true, 0, null, null, null);
            yield return ToFirstPriority(true);
            for (int size = 0; size < 2; size++)
            {
                int w = size == 0 ? 1920 : 1280, h = size == 0 ? 1080 : 720;
                string label = "labels " + h + "p";
                var players = Players(St).OfType<JObject>().ToList();
                int me = players.FindIndex(p => p.Value<bool>("isYou"));
                var sb = new System.Text.StringBuilder();
                sb.Append("turn=" + (14 + 8 * size) + "\nactiveplayer=p" + me + "\nactivephase=MAIN1\nremovesummoningsickness=true\n");
                for (int i = 0; i < players.Count; i++)
                    sb.Append(i == me ? "p" + i + "life=40\np" + i + "battlefield=Torch Fiend;Goblin Piker;Raging Goblin;Hill Giant;Gray Ogre;" + Many("Mountain", 3) + "\np" + i + "library=" + Many("Mountain", 20) + "\n"
                                      : "p" + i + "life=30\np" + i + "name=Vesna\np" + i + "battlefield=Grizzly Bears;" + Many("Forest", 2) + "\np" + i + "library=" + Many("Forest", 20) + "\n");
                yield return PassUntil(s => OurTurn(s) && Phase(s) == "MAIN1" && Priority(s) && OkOn(s) && Stack(s).Count == 0, 180f, "our main phase");
                yield return Fixture(label + ": five attackers, every AI named Vesna", sb.ToString());
                yield return UntilOurPriority(10f);
                yield return Begin("Step-9.14-Labels-" + h, w, h);
                yield return PassUntil(s => ModeNow == "Attack", 15f, "the attack prompt");
                if (ModeNow != "Attack") { Untested(label + ": the attack prompt did not come"); yield return End(); continue; }
                LabelsBegin();
                Followed(true);
                var opps = Opps(St).Select(p => p.Value<int>("id")).ToList();
                // two attackers at two players: the 9.13 case
                yield return ClickCard(Mine(St, "Torch Fiend"), 0.5f, 0.2f);
                yield return Drive.Wait(0.5f);
                yield return ClickAvatar(opps[1], "the second Vesna", 0.6f);
                yield return ClickCard(Mine(St, "Goblin Piker"), 0.5f, 0.2f);
                yield return Drive.Wait(0.5f);
                foreach (var n in new[] { "Torch Fiend", "Goblin Piker" })
                {
                    yield return HoverCard(Mine(St, n), 0.5f, 1.0f, "an attacker");
                    Info(label + ": two attackers, looking at " + n + ": tags " + Tags());
                    yield return Snap("labels-two-" + n.Replace(" ", ""));
                }
                // all five, crowded, the third player too
                yield return ClickAvatar(opps[2 % opps.Count], "the third Vesna", 0.6f);
                foreach (var n in new[] { "Raging Goblin", "Hill Giant" }) { yield return ClickCard(Mine(St, n), 0.4f, 0.2f); yield return Drive.Wait(0.3f); }
                yield return ClickAvatar(opps[0], "the first Vesna", 0.6f);
                yield return ClickCard(Mine(St, "Gray Ogre"), 0.4f, 0.2f);
                yield return Drive.Wait(0.5f);
                foreach (var n in new[] { "Torch Fiend", "Goblin Piker", "Raging Goblin", "Hill Giant", "Gray Ogre" })
                {
                    yield return HoverCard(Mine(St, n), 0.4f, 0.8f, "an attacker");
                    Info(label + ": five attackers, looking at " + n + ": tags " + Tags());
                }
                yield return Snap("labels-five-focus");
                // one taken back, with the pointer left where it is
                int before = (Drive.Get(B, "defenderTags") as Dictionary<int, RectTransform>).Count;
                yield return ClickCard(Mine(St, "Hill Giant"), 0.4f, 0.2f);
                yield return Drive.Wait(0.8f);
                Info(label + ": Hill Giant clicked with another player chosen: it goes at that player (" + Tags() + ")");
                yield return ClickCard(Mine(St, "Hill Giant"), 0.2f, 0.2f);
                yield return Drive.Wait(1.0f);
                int after = (Drive.Get(B, "defenderTags") as Dictionary<int, RectTransform>).Count;
                Check(after == before - 1, label + ": an attacker clicked again is taken back and its tag goes (" + before + " -> " + after + "; " + Tags() + ")");
                yield return Park();
                yield return Snap("labels-five");
                yield return HoverCard(Mine(St, "Raging Goblin"), 0.4f, 0.8f, "an attacker");
                yield return Drive.Click(Btn("bottomPill"));
                Note("SCRIPTED confirm the attackers with the pointer parked on an attacker");
                yield return Drive.Wait(1.2f);
                Check((Drive.Get(B, "defenderTags") as Dictionary<int, RectTransform>).Values.All(t => t == null || !t.gameObject.activeInHierarchy), label + ": the tags go when the attack is confirmed");
                LabelsEnd();
                Followed(false);
                LabelsReport(label);
                yield return End();
                yield return PassUntil(s => !Phase(s).StartsWith("COMBAT"), 40f, "combat");
                yield return Drive.Wait(1.5f);
            }
            yield return Size(1920, 1080);
        }

        // ================================================================== the drawn pointer enters what comes under it

        static GameObject underPointer;
        static Vector2 pointerWas;
        static float pointerMoved;
        static bool following;

        /// <summary>From now on Unity's own raycast at the drawn pointer says, every frame, what it is on, as its input module
        /// does for a real mouse: a card that slides under a still pointer is entered without a movement.</summary>
        static void Followed(bool on)
        {
            Canvas.willRenderCanvases -= Follow;
            following = on;
            underPointer = null;
            pointerWas = Pointer.Position;
            if (on) Canvas.willRenderCanvases += Follow;
        }

        static void Follow()
        {
            if (EventSystem.current == null || B == null) return;
            var ped = new PointerEventData(EventSystem.current) { position = Pointer.Position };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(ped, hits);
            var go = hits.Select(r => r.gameObject).FirstOrDefault(g => g != null);
            bool moved = (Pointer.Position - pointerWas).sqrMagnitude > 0.01f;
            pointerWas = Pointer.Position;
            if (go == underPointer && !moved) return;
            underPointer = go;
            Drive.Hover(go, moved);
        }

        // ---- a preview that should not be there: it belongs to nothing under the pointer, blows are on their way, or it
        // opened with the pointer still
        static int staleRun, staleWorst, staleFrames, selfOpened, previewFrames;
        static bool previewWas;
        static string staleAt = "", selfAt = "";
        static Func<Vector2> where;

        static void StaleBegin(Func<Vector2> pointer)
        {
            staleRun = staleWorst = staleFrames = selfOpened = previewFrames = 0;
            previewWas = PreviewUp;
            staleAt = selfAt = "";
            where = pointer;
            lastWhere = pointer();
            pointerMoved = Time.unscaledTime;
            Canvas.willRenderCanvases -= StaleFrame;
            Canvas.willRenderCanvases += StaleFrame;
        }

        static Vector2 lastWhere;

        static void StaleFrame()
        {
            if (B == null) return;
            var at = where();
            if ((at - lastWhere).sqrMagnitude > 0.25f) pointerMoved = Time.unscaledTime;
            lastWhere = at;
            bool up = PreviewUp;
            if (up) previewFrames++;
            if (up && !previewWas && Time.unscaledTime - pointerMoved > 0.25f)
            {
                selfOpened++;
                if (selfAt == "") selfAt = ClipAt;
                Note("a preview opened with the pointer still");
            }
            previewWas = up;
            var on = Drive.Get(B, "inspected") as CardWidget;
            bool stale = up && on != null && (on.Leaving || !RectTransformUtility.RectangleContainsScreenPoint((RectTransform)on.transform, at, TableView.CardCamera));
            if (stale) { staleFrames++; staleRun++; if (staleRun > staleWorst) { staleWorst = staleRun; staleAt = ClipAt; } }
            else staleRun = 0;
        }

        static void StaleEnd() { Canvas.willRenderCanvases -= StaleFrame; }

        // ================================================================== dense combat with the pointer left lying

        public static IEnumerator Parked914()
        {
            Note("=== 9.14 parked: a dense duel with the drawn pointer left lying on the attack, at both sizes");
            yield return StartFromSetup("Review Red", null, false, 2, "Review Blue", "apprentice", null);
            yield return ToFirstPriority(true);
            yield return ParkedCombat(false, 1920, 1080);
            yield return ParkedCombat(false, 1280, 720);
            yield return Size(1920, 1080);
        }

        public static IEnumerator Mouse914()
        {
            Note("=== 9.14 mouse: the same dense duel with the Windows cursor (Unity's own input module), 1080p");
            yield return StartFromSetup("Review Red", null, false, 2, "Review Blue", "apprentice", null);
            yield return ToFirstPriority(true);
            yield return ParkedCombat(true, 1920, 1080);
            Unsupported("keyboard: the table has no keys for attacks, blocks or priority; Esc (the pause menu) is the only one, so there is no keyboard route to record");
        }

        static bool OsOk => UnityEditorInternal.InternalEditorUtility.isApplicationActive && EventSystem.current != null && EventSystem.current.isFocused;

        static IEnumerator ParkedCombat(bool os, int w, int h)
        {
            string label = (os ? "mouse " : "parked ") + h + "p";
            yield return Fixture(label, Base(os ? 31 : h == 1080 ? 21 : 25, "human", "MAIN1", 20, 40) +
                "humanbattlefield=" + string.Join(";", new[] { "Serra Angel", "Grizzly Bears", "Raging Goblin", "Goblin Piker", "Hill Giant", "Craw Wurm", "Centaur Courser", "Hill Giant" }) + ";" + Many("Mountain", 5) + ";" + Many("Plains", 3) + "\n" +
                "aibattlefield=" + string.Join(";", new[] { "Giant Spider", "Grizzly Bears", "Centaur Courser", "Llanowar Elves", "Coral Merfolk", "Wall of Wood" }) + ";" + Many("Forest", 6) + "\n");
            yield return UntilOurPriority(8f);
            yield return Begin("Step-9.14-" + (os ? "Mouse-" : "Parked-") + h, w, h);
            yield return PassUntil(s => ModeNow == "Attack", 12f, "the attack prompt");
            var angel = Mine(St, "Serra Angel");
            if (ModeNow != "Attack" || angel == null) { Untested(label + ": the attack prompt did not come"); yield return End(); yield break; }
            int id = angel.Id;
            bool ok = true, lostFront = false;
            if (os)
            {
                yield return OsBegin(x => ok = x);
                if (!ok || !OsOk) { Untested(label + ": Unity was not in front or did not follow the Windows cursor: nothing to show"); OsRelease(); yield return End(); yield break; }
            }
            else Followed(true);
            Func<Vector2> pointer = os ? (Func<Vector2>)(() => Input.mousePosition) : () => Pointer.Position;
            StaleBegin(pointer);
            Func<Func<Vector2>, IEnumerator> go = to => os ? OsMove(to, 0.5f, "the attack") : MoveTo(to, 0.5f);

            // onto the Angel by hand: its preview opens. Then nothing moves the pointer while the Angel is declared, taken
            // back and declared again (it moves away from under it and returns)
            yield return go(() => CardScreen(Live(id)));
            yield return Drive.Wait(0.8f);
            Check(PreviewUp, label + ": the pointer moved onto the Angel: its preview opens");
            yield return Snap(label.Replace(" ", "-") + "-open");
            Vector2 lies = pointer();
            foreach (var what in new[] { "declare", "take back", "declare again" })
            {
                Note((os ? "the pointer lies still; the choice is sent as a scripted click: " : "SCRIPTED, the pointer lies still: ") + what + " the Angel");
                yield return Drive.Click(Live(id));
                yield return Drive.Wait(0.9f);
                Info(label + ": after " + what + ": attacking " + Live(id)?.Data.Value<bool?>("attacking") + ", preview " + (PreviewUp ? "up" : "down"));
                if (os && !OsOk) lostFront = true;
            }
            foreach (var n in new[] { "Grizzly Bears", "Hill Giant", "Craw Wurm", "Centaur Courser" }) { var c = Mine(St, n); if (c != null) { yield return Drive.Click(c); yield return Drive.Wait(0.25f); } }
            yield return Drive.Wait(0.5f);
            Note("confirm the attackers, the pointer still lying there");
            int whys = hitWhys.Count;
            yield return Drive.Click(Btn("bottomPill"));
            float until = Time.realtimeSinceStartup + 40f;
            JObject seen = null;
            while (Time.realtimeSinceStartup < until && ResultScreen() == null)
            {
                var s = St;
                LogState();
                if (s != null && !Phase(s).StartsWith("COMBAT") && Phase(s) != "MAIN1") break;
                // priority is passed without the pointer going to the button
                if (s != null && s != seen && Priority(s) && OkOn(s) && ModeNow == "None" && !DecisionOpen) { seen = s; yield return Drive.Click(Btn("okButton")); }
                else if (DecisionOpen) { Drive.Call(Decisions, "SendAuto"); yield return Drive.Wait(0.3f); }
                if (os && !OsOk) lostFront = true;
                yield return null;
            }
            yield return Drive.Wait(2.5f);
            float strayed = (pointer() - lies).magnitude;
            bool counts = !os || !lostFront && strayed < 4f;
            Info(label + ": blows " + string.Join("; ", hitWhys.Skip(whys)) + "; the pointer strayed " + strayed.ToString("0") + " px; the preview was up on " + previewFrames + " frames");
            Action<bool, string> judge = (good, what) => { if (counts) Check(good, what); else Untested(what + " (Unity was not in front, or something else moved the mouse: no result)"); };
            judge(selfOpened == 0, label + ": with the pointer lying still through declaring, taking back, confirming, blows and deaths, no preview opened by itself (" + selfOpened + (selfAt != "" ? ", first at " + selfAt : "") + ")");
            judge(staleWorst <= 2, label + ": no preview outlasted its card under the pointer (longest " + staleWorst + " frames" + (staleAt != "" ? " at " + staleAt : "") + ", " + staleFrames + " in all)");
            yield return Snap(label.Replace(" ", "-") + "-after");
            // a movement on a piece that is still there opens it again
            var left = Mine(St, "Goblin Piker") ?? Mine(St, "Raging Goblin");
            if (left != null)
            {
                int lid = left.Id;
                yield return go(() => CardScreen(Live(lid)));
                yield return Drive.Wait(0.7f);
                judge(PreviewUp, label + ": the pointer moved onto a creature after the fight: its preview opens");
                yield return Snap(label.Replace(" ", "-") + "-again");
            }
            StaleEnd();
            if (os) OsRelease(); else { Followed(false); Drive.Unhover(); }
            yield return End();
            yield return PassUntil(s => Phase(s) == "MAIN2" || !OurTurn(s), 20f, "after combat");
        }

        // ================================================================== a double striker's second swing

        public static IEnumerator Swing914()
        {
            Note("=== 9.14 swing: a double striker's two swings beside two different attackers");
            yield return StartFromSetup("Review Red", null, false, 2, "Review Blue", "apprentice", null);
            yield return ToFirstPriority(true);
            foreach (var pair in new[] { new[] { "two attackers", "Hill Giant;Grizzly Bears" }, new[] { "one double striker", "Fencing Ace" } })
            {
                yield return Fixture("swing: " + pair[0], Base(pair[0] == "two attackers" ? 21 : 25, "human", "MAIN1", 20, 20) + "humanbattlefield=" + pair[1] + ";" + Many("Mountain", 2) + "\naibattlefield=" + Many("Forest", 2) + "\n");
                yield return UntilOurPriority(8f);
                yield return Begin("Step-9.14-Swing-" + (pair[1].Contains(";") ? "Two" : "Double"));
                yield return PassUntil(s => ModeNow == "Attack", 12f, "the attack prompt");
                foreach (var n in pair[1].Split(';')) { yield return ClickCard(Mine(St, n), 0.4f, 0.2f); yield return Drive.Wait(0.3f); }
                int mark = swings.Count;
                yield return ClickUi(Btn("bottomPill"), "confirm attackers", 0.4f, 0.2f);
                yield return PassUntil(s => !Phase(s).StartsWith("COMBAT"), 25f, "combat");
                yield return Drive.Wait(2.0f);
                var g = swings.Skip(mark).ToList();
                string said = string.Join(", ", g.Select(x => x.ToString("0.000")));
                if (pair[1].Contains(";")) Check(g.Count == 2 && g.All(x => Mathf.Abs(x - BattleAudio.Cast) < 0.001f), "swing: two attackers: both swings at the full gain (" + said + ")");
                else if (g.Count != 2) Untested("swing: the double striker's two swings (" + g.Count + " heard: " + said + ")");
                else Check(Mathf.Abs(20f * Mathf.Log10(g[1] / g[0]) + 3f) < 0.1f, "swing: a double striker: the second swing " + (20f * Mathf.Log10(g[1] / g[0])).ToString("0.0") + " dB from the first (" + said + ")");
                yield return End();
            }
        }

        // ================================================================== defeats on one clock, and the notice of a game left early

        /// <summary>How well a text reads against what lies behind it on the screen now: the contrast ratio (WCAG) of its own
        /// colour to the brightest tenth and to the middle of the pixels round its letters.</summary>
        static IEnumerator Contrast(string label, Text text)
        {
            if (text == null) { Untested(label + ": no record line"); yield break; }
            bool was = text.enabled;
            var letters = Letters(text);
            var overlay = Drive.Get(B, "overlay") as RectTransform;
            text.enabled = false;                                 // one frame without the letters: what lies behind them
            yield return new WaitForEndOfFrame();
            var shot = ScreenCapture.CaptureScreenshotAsTexture();
            text.enabled = was;
            if (letters == null || overlay == null) { Object.Destroy(shot); Untested(label + ": the record line has no letters"); yield break; }
            Vector2 a = RectTransformUtility.WorldToScreenPoint(null, overlay.TransformPoint(letters.Value.min)), b = RectTransformUtility.WorldToScreenPoint(null, overlay.TransformPoint(letters.Value.max));
            var lum = new List<float>();
            for (int y = Mathf.Max(0, (int)a.y); y < Mathf.Min(shot.height, b.y); y += 2)
                for (int x = Mathf.Max(0, (int)a.x); x < Mathf.Min(shot.width, b.x); x += 3) lum.Add(Luminance(shot.GetPixel(x, y)));
            Object.Destroy(shot);
            lum.Sort();
            if (lum.Count == 0) { Untested(label + ": the record line is off the screen"); yield break; }
            float ink = Luminance(text.color), mid = lum[lum.Count / 2], bright = lum[(int)(lum.Count * 0.9f)];
            Func<float, float> ratio = back => (Mathf.Max(ink, back) + 0.05f) / (Mathf.Min(ink, back) + 0.05f);
            Info(label + ": the record line \"" + text.text + "\" (" + text.fontSize + " units high): contrast " + ratio(mid).ToString("0.0") + " : 1 against the middle of what lies behind it, " +
                 ratio(bright).ToString("0.0") + " : 1 against its brightest tenth (4.5 : 1 is the usual least for small text)");
        }

        static float Luminance(Color c) { var l = c.linear; return 0.2126f * l.r + 0.7152f * l.g + 0.0722f * l.b; }

        static Text RecordLine() => ResultScreen() != null ? ResultScreen().GetComponentsInChildren<Text>(true).FirstOrDefault(t => t.name == "Record") : null;

        public static IEnumerator Defeat914()
        {
            Note("=== 9.14 defeat: one clock for picture, sound and events");
            string loss = "aibattlefield=Raging Goblin|Attacking;Grizzly Bears|Attacking;" + Many("Forest", 2) + "\nhumanbattlefield=" + Many("Mountain", 2) + "\n";
            for (int run = 0; run < 2; run++)
            {
                bool early = run == 0;
                string label = early ? "reduced-loss-left-early" : "reduced-loss";
                yield return StartFromSetup("Review Red", null, false, 2, "Review Blue", "apprentice", null);
                yield return ToFirstPriority(true);
                Settings.ReducedMotion = true;
                Note("reduced motion ON");
                yield return Fixture(label, Base(14, "ai", "COMBAT_DECLARE_ATTACKERS", 2, 20) + loss);
                yield return Begin("Step-9.14-" + (early ? "Reduced-Loss-Early" : "Reduced-Loss"));
                var achieved = new HashSet<string>(Profile.Data.Achieved);
                int coins = Profile.Data.Coins, losses = PlayerPrefs.GetInt("planes.losses");
                yield return LossTiming(label, true, early);
                if (early)
                {
                    // Back at once, before the notices are due. Each notice is a new object on the screen: count them all
                    var seen = new Dictionary<Text, string>();
                    Canvas.WillRenderCanvases count = () =>
                    {
                        foreach (var t in Object.FindObjectsByType<Text>(FindObjectsInactive.Exclude))
                            if (t.transform.parent != null && t.transform.parent.name == "Toast") seen[t] = t.text;
                    };
                    Canvas.willRenderCanvases += count;
                    int during = seen.Count;
                    var back = Find<Button>(ResultScreen(), "Back");
                    if (back != null) yield return ClickUi(back, "Back to menu (early)", 0.2f, 0.05f);
                    yield return Drive.Until(() => ResultScreen() == null && B == null && Drive.Menu != null, 20f, "the menu");
                    yield return Drive.Wait(1.0f);
                    yield return Snap("early-exit-menu");
                    yield return Drive.Wait(7f);
                    Canvas.willRenderCanvases -= count;
                    var news = Profile.Data.Achieved.Where(a => !achieved.Contains(a)).ToList();
                    Info(label + ": achievements earned by this game: " + (news.Count == 0 ? "none" : string.Join(", ", news)) + "; coins " + coins + " -> " + Profile.Data.Coins +
                         "; notices shown: " + (seen.Count == 0 ? "none" : string.Join(" | ", seen.Values)));
                    if (news.Count == 0) Untested(label + ": an earned notice through an early exit (this game earned none)");
                    else Check(seen.Values.Count(t => t.StartsWith("Achievement: ")) == news.Count && seen.Values.GroupBy(t => t).All(g => g.Count() == 1),
                               label + ": left at once, every notice this game earned shows exactly once (" + news.Count + " earned, " + seen.Count + " shown)");
                    Check(PlayerPrefs.GetInt("planes.losses") == losses + 1, label + ": the loss is recorded once");
                }
                else yield return Contrast(label, RecordLine());
                yield return End();
                Settings.ReducedMotion = false;
                Note("reduced motion OFF");
                if (!early) yield return Tidy(label);
            }
            yield return RankedLoss();
            // the brightest result there is: a win
            yield return StartFromSetup("Review Red", null, false, 2, "Review Blue", "apprentice", null);
            yield return ToFirstPriority(true);
            yield return Fixture("bright result", Base(9, "human", "MAIN1", 20, 2) + "humanbattlefield=Grizzly Bears;" + Many("Mountain", 2) + "\naibattlefield=" + Many("Forest", 2) + "\n");
            yield return UntilOurPriority(8f);
            yield return Begin("Step-9.14-Bright-Result");
            yield return PassUntil(s => ModeNow == "Attack", 10f, "the attack prompt");
            yield return ClickCard(Mine(St, "Grizzly Bears"), 0.5f, 0.2f);
            yield return ClickUi(Btn("bottomPill"), "confirm the attacker", 0.4f, 0.2f);
            yield return PassUntil(s => Game(s).Value<bool?>("gameOver") == true, 40f, "the winning blow", true);
            yield return Drive.Until(() => ResultScreen() != null, 10f, "the result");
            yield return Drive.Wait(3.5f);
            yield return Contrast("bright result", RecordLine());
            yield return Snap("bright-result");
            yield return End();
            yield return Tidy("bright result");
        }

        // ================================================================== the table in the player's hands after a mulligan

        public static IEnumerator Opening914()
        {
            Note("=== 9.14 opening: from Confirm to the first thing the player can do with the table");
            List<int> lib = null;
            PlanesApp.DebugReply = m => { lib = (m["ids"] as JArray ?? new JArray()).Select(x => (int)x).ToList(); };
            handOver = true;
            yield return OpeningRun("Step-9.14-Opening-OneReturn", true, 1, () => lib, l => lib = l);
            yield return OpeningRun("Step-9.14-Opening-TwoReturns", true, 2, () => lib, l => lib = l);
            handOver = false;
            PlanesApp.DebugReply = null;
        }

        static bool handOver;

        /// <summary>After the opening hand has gone: a look at a card of the hand, then the first land, with their times.</summary>
        static IEnumerator HandOver(string clip, float confirmed)
        {
            var hand = Zone(Me(St), "Hand").Select(c => Live(c.Value<int>("id"))).FirstOrDefault(x => x != null);
            Info(clip + ": the opening hand was gone " + (Time.realtimeSinceStartup - confirmed).ToString("0.00") + " s after Confirm");
            if (hand != null)
            {
                yield return MoveTo(() => HandCardScreen(hand), 0.4f);
                Drive.Hover(hand.gameObject);
                yield return Drive.Wait(0.3f);
                Check(Drive.Get(B, "zoomed") != null, clip + ": the first look at a card in the hand opens it large");
                Drive.Unhover();
            }
            yield return PassUntil(s => OurTurn(s) && Phase(s) == "MAIN1" && Priority(s) && OkOn(s), 20f, "our first main phase");
            var land = Mine(St, "Mountain", "Hand");
            if (land == null) { Untested(clip + ": the first land (none in the hand)"); yield break; }
            int id = land.Id;
            yield return Drag(land, TableMiddle, 0.6f, null, 0.2f);
            yield return Drive.Until(() => Zone(Me(St), "Battlefield").Any(c => c.Value<int>("id") == id), 6f, "the land");
            Check(Zone(Me(St), "Battlefield").Any(c => c.Value<int>("id") == id), clip + ": the table is in the player's hands: the first land is played " + (Time.realtimeSinceStartup - confirmed).ToString("0.00") + " s after Confirm");
            yield return Drive.Wait(0.8f);
        }
    }
}
