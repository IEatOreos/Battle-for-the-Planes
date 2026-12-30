// Battle for the Planes - Step 9.12 evidence: the routes the 9.11 Unity review asked for again or for the first time
// (handoff to-claude/2026-12-22-step-9-11-unity-review.md), run by the same recorder as 9.11 (Step911Review.cs) on the
// disposable review sandbox only:
//
//   deaths      the AI blocks our Bears with its Giant Spider (the 9.11 failure: the block reached the table with the
//               damage); then our blocks with the attacker dying, the blocker dying and both dying, and an unblocked
//               flier on us; then the same blocks in reduced motion. A sampler logs every tracked card's tap, block,
//               swing, contact, exit and whether it stayed above its neighbours, by stable id.
//   opening912  two returns (going second) and one return (going first): the chosen ids travel to the library and are
//               the engine's bottom cards before the first draw (sandbox "debug_library"); the table's own hand stays out
//               of sight under the opening hand; the library count waits for the cards to arrive
//   links       a block at both sizes: assignment, cancel, reassignment, confirmation and a spell response, with the
//               link's clearance from the attacker's orange marker measured
//   four912     four players: every AI renamed to one name (plates, tags, focus, banner by stable id), then a planned AI
//               attack (sandbox "planesattack": two attackers at us, one at another seat) through our block, a Shock in
//               response, and damage
//   turn        one uninterrupted turn at normal speed (land, a creature, Soul Warden's 29 -> 30, a 1-damage spell back to
//               29 for Serra Ascendant, vigilance and reach in the attack, the turn passing) and the same turn in reduced
//               motion
//
// Fixture text and every scripted input is logged as in 9.11. Input is SCRIPTED (no OS cursor in these routes).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Planes.EditorTools
{
    static partial class R911
    {
        static Sampler912 sampler;
        static GameObject samplerObject;

        static void Watch(IEnumerable<int> ids)
        {
            if (sampler == null)
            {
                sampler = new Sampler912();
                samplerObject = new GameObject("Step912 sampler");
                // sampled just before the canvases draw: after every card's own Update and LateUpdate, what the frame shows
                Canvas.willRenderCanvases += sampler.Update;
                sampler.Widgets = () => B != null ? Widgets : null;
                sampler.Lingering = () => B != null ? Drive.Get(B, "lingering") as Dictionary<int, CardWidget> : null;
                sampler.PileTops = PileTops;
                sampler.Note = Note;
            }
            foreach (var id in ids) sampler.Ids.Add(id);
        }

        /// <summary>The cards that lie on top of the graveyards and exiles now, as the piles show them.</summary>
        static HashSet<int> PileTops()
        {
            var ids = new HashSet<int>();
            var huds = B != null ? Drive.Get(B, "huds") as System.Collections.IDictionary : null;
            if (huds == null) return ids;
            foreach (var hud in huds.Values)
                foreach (var zone in new[] { "grave", "exile" })
                {
                    var top = Drive.Get(Drive.Get(hud, zone), "topCard") as JObject;
                    if (top != null) ids.Add(top.Value<int?>("id") ?? -1);
                }
            return ids;
        }

        /// <summary>A block's one contact: both sides are hit in one rendered frame, the one that stood still had not gone
        /// home, and neither left, nor showed on its pile, before it.</summary>
        static void ContactEvidence(string label, int a, int b)
        {
            if (sampler == null) return;
            sampler.ContactFrames.TryGetValue(a, out var fa);
            sampler.ContactFrames.TryGetValue(b, out var fb);
            string Frames(List<int> f) => f == null ? "none" : string.Join(",", f);
            float Off(int id) => sampler.Strayed.TryGetValue(id, out var s) ? s : 0f;
            int Of(Dictionary<int, int> d, int id) => d.TryGetValue(id, out var n) ? n : 0;
            Check(fa != null && fb != null && fa.Count == 1 && fb.Count == 1 && fa[0] == fb[0], label + ": #" + a + " and #" + b + " are hit in the same frame, once (" + Frames(fa) + " / " + Frames(fb) + ")");
            Check(Mathf.Max(Off(a), Off(b)) < 12f, label + ": the one that is met stays at the intercept until the contact (off its place by " + Off(a).ToString("0.0") + " / " + Off(b).ToString("0.0") + " units)");
            int early = Of(sampler.LeftEarly, a) + Of(sampler.LeftEarly, b), pile = Of(sampler.EarlyPile, a) + Of(sampler.EarlyPile, b);
            Check(early == 0 && pile == 0, label + ": neither leaves with a blow on its way (" + early + " frames), nor shows on its pile while it is on the table (" + pile + " frames)");
        }

        /// <summary>What the card preview and its tips hide of the names over the attackers and the banner now (square units
        /// of the screen), or -1 while no preview is up.</summary>
        static float PreviewHides()
        {
            var panel = Drive.Get(B, "previewPanel") as RectTransform;
            var tips = Drive.Get(B, "tipBox") as RectTransform;
            if (panel == null || !panel.gameObject.activeInHierarchy) return -1f;
            var keep = (Drive.Get(B, "defenderTags") as Dictionary<int, RectTransform>).Values.Where(t => t != null && t.gameObject.activeInHierarchy).Select(ScreenBox).ToList();
            var banner = Drive.Get(B, "bannerText") as Text;
            if (banner != null && banner.gameObject.activeInHierarchy)
            {
                var box = ScreenBox(banner.rectTransform);
                float w = box.width * Mathf.Min(1f, banner.preferredWidth / Mathf.Max(1f, banner.rectTransform.rect.width));
                keep.Add(new Rect(box.center.x - w / 2f, box.y, w, box.height));
            }
            float sum = 0f;
            foreach (var over in new[] { panel, tips })
            {
                if (over == null || !over.gameObject.activeInHierarchy) continue;
                var o = ScreenBox(over);
                foreach (var r in keep)
                {
                    float x = Mathf.Min(o.xMax, r.xMax) - Mathf.Max(o.xMin, r.xMin), y = Mathf.Min(o.yMax, r.yMax) - Mathf.Max(o.yMin, r.yMin);
                    if (x > 0 && y > 0) sum += x * y;
                }
            }
            return sum;
        }

        static Rect ScreenBox(RectTransform rt)
        {
            var c = new Vector3[4];
            rt.GetWorldCorners(c);
            var pts = c.Select(p => RectTransformUtility.WorldToScreenPoint(null, p)).ToList();
            return Rect.MinMaxRect(pts.Min(p => p.x), pts.Min(p => p.y), pts.Max(p => p.x), pts.Max(p => p.y));
        }

        static bool PreviewUp => B != null && (Drive.Get(B, "previewPanel") as RectTransform).gameObject.activeInHierarchy;

        static void Unwatch()
        {
            if (sampler != null) Canvas.willRenderCanvases -= sampler.Update;
            if (samplerObject != null) Object.Destroy(samplerObject);
            sampler = null;
        }

        static string IdName(int id, JObject st)
        {
            var c = Players(st).OfType<JObject>().SelectMany(p => ((p["zones"] as JObject) ?? new JObject()).Properties().SelectMany(z => (z.Value as JArray ?? new JArray()).OfType<JObject>()))
                               .FirstOrDefault(x => x.Value<int>("id") == id);
            return c != null ? c.Value<string>("name") : "?";
        }

        static int Hits(IEnumerable<string> whys, string prefix) => whys.Count(w => w.StartsWith(prefix));

        // ================================================================== deaths: dying creatures keep their contact

        public static IEnumerator Deaths912()
        {
            Note("=== 9.12 deaths: a dying creature's contact (Bot Match, fixtures)");
            yield return StartFromSetup("Review Red", null, false, 2, "Review Blue", "apprentice", null);
            yield return ToFirstPriority(true);

            // 1. the 9.11 case: we attack with Bears and a flying Goblin token, the AI blocks the Bears with Giant Spider
            yield return Fixture("deaths: the AI blocks (the 9.11 case)", Base(8, "human", "MAIN1", 28, 20) +
                "humanbattlefield=Grizzly Bears;T:r_1_1_goblin;" + Many("Mountain", 2) + ";Island\nhumanhand=Jump\n" +
                "aibattlefield=Giant Spider;" + Many("Forest", 3) + "\n");
            yield return UntilOurPriority(8f);
            var tokenId = Zone(Me(St), "Battlefield").Where(c => c.Value<bool?>("token") == true).Select(c => c.Value<int>("id")).FirstOrDefault();
            // the Goblin flies (Jump), as in the 9.11 take
            yield return Cast("Jump", Live(tokenId));
            yield return Begin("Step-9.12-H-AiBlock");
            yield return PassUntil(s => ModeNow == "Attack", 12f, "the attack prompt");
            var st = St;
            int bearsId = Mine(st, "Grizzly Bears")?.Id ?? -1, spiderId = Theirs(st, "Giant Spider")?.Id ?? -1;
            Watch(new[] { bearsId, spiderId, tokenId });
            Note("deaths: watching #" + bearsId + " Grizzly Bears (ours), #" + spiderId + " Giant Spider (the AI's), #" + tokenId + " the flying Goblin token");
            yield return ClickCard(Live(tokenId), 0.5f, 0.2f);
            yield return ClickCard(Live(bearsId), 0.5f, 0.2f);
            yield return Drive.Wait(0.6f);
            int whyMark = hitWhys.Count;
            float tapSeen = -1f, blockSeen = -1f;
            yield return ClickUi(Btn("bottomPill"), "confirm attackers", 0.5f, 0.3f);
            float until = Time.realtimeSinceStartup + 20f;
            JObject seen = null;
            while (Time.realtimeSinceStartup < until && (Phase(St).StartsWith("COMBAT") || seen == null))
            {
                var s = St;
                LogState();
                var bw = Live(bearsId);
                if (tapSeen < 0 && bw != null && bw.Data.Value<bool?>("tapped") == true) { tapSeen = Time.time; Note("deaths: #" + bearsId + " seen live and tapped"); }
                if (blockSeen < 0 && s != null && (Game(s)["combat"] as JArray ?? new JArray()).OfType<JObject>().Any(a => a.Value<int?>("attackerId") == bearsId && (a["blockerIds"] as JArray ?? new JArray()).Count > 0))
                { blockSeen = Time.time; Note("deaths: the Spider's block on #" + bearsId + " reached the table: arrows " + ArrowsList()); yield return Snap("H-aiblock-seen"); }
                if (s != null && s != seen) { seen = s; if (Priority(s) && OkOn(s) && ModeNow == "None") yield return ClickUi(Btn("okButton"), "pass", 0.3f, 0.1f, s); }
                yield return null;
            }
            yield return Drive.Wait(2.0f);
            var whys = hitWhys.Skip(whyMark).ToList();
            Info("deaths (AI block): impacts " + string.Join("; ", whys) + "; field " + Field(St));
            Check(tapSeen > 0, "deaths: the Bears were seen live and tapped on the table before anything happened to them (#" + bearsId + ")");
            Check(blockSeen > 0, "deaths: the AI's block reached the table before the damage (the engine sends blocks at once)");
            Check(Hits(whys, "clash") == 1, "deaths: one impact for the Bears and the Spider (" + Hits(whys, "clash") + ")");
            Check(Hits(whys, "blow") == 1, "deaths: a separate impact for the Goblin on the player (" + Hits(whys, "blow") + ")");
            DeathEvidence("deaths (AI block)", bearsId, true);
            ContactEvidence("deaths (AI block)", bearsId, spiderId);
            yield return Snap("H-aiblock-after");
            yield return End();

            // 2. our blocks: the attacker dies, the blocker dies, both die; an unblocked flier hits us
            yield return BlocksAndDeaths("Step-9.12-H-Deaths", "deaths");
            // 3. the same in reduced motion
            Settings.ReducedMotion = true;
            Note("reduced motion ON");
            yield return BlocksAndDeaths("Step-9.12-I-Reduced-Deaths", "reduced deaths");
            Settings.ReducedMotion = false;
            Unwatch();
        }

        static void DeathEvidence(string label, int id, bool shouldDie)
        {
            if (sampler == null) return;
            sampler.Events.TryGetValue(id, out var ev);
            Info(label + ": #" + id + " " + string.Join(" -> ", ev ?? new List<string>()));
            if (!shouldDie) return;
            int leaving = sampler.LeavingFrames.TryGetValue(id, out var n) ? n : 0, under = sampler.NotOnTop.TryGetValue(id, out var m) ? m : 0;
            Check(leaving > 0 && under == 0, label + ": #" + id + " stayed above its neighbours through its last blows and its exit (" + leaving + " frames leaving, " + under + " under another card)");
            Check(ev != null && ev.Any(e => e.Contains("going to its pile")), label + ": #" + id + " went to its pile after its contact");
        }

        static IEnumerator BlocksAndDeaths(string clip, string label)
        {
            yield return Fixture(label + ": three blocks", Base(9, "ai", "COMBAT_DECLARE_ATTACKERS", 20, 20) +
                "aibattlefield=Grizzly Bears|Attacking;Hill Giant|Attacking;Grizzly Bears|Attacking;Cloudkin Seer|Attacking;" + Many("Forest", 3) + "\n" +
                "humanbattlefield=Hill Giant;Grizzly Bears;Grizzly Bears;" + Many("Mountain", 2) + "\n");
            yield return PassUntil(s => ModeNow == "Block", 15f, "the block prompt");
            yield return Drive.Wait(0.6f);
            var st = St;
            var att = Zone(Opps(st)[0], "Battlefield").Where(c => c.Value<bool?>("attacking") == true).ToList();
            var ours = Zone(Me(st), "Battlefield").Where(c => c.Value<bool?>("isCreature") == true).ToList();
            if (att.Count < 4 || ours.Count < 3) { Untested(label + ": the fixture's attack did not lay out"); yield break; }
            int aBears1 = att.Where(c => c.Value<string>("name") == "Grizzly Bears").ElementAt(0).Value<int>("id");
            int aGiant = att.First(c => c.Value<string>("name") == "Hill Giant").Value<int>("id");
            int aBears2 = att.Where(c => c.Value<string>("name") == "Grizzly Bears").ElementAt(1).Value<int>("id");
            int oGiant = ours.First(c => c.Value<string>("name") == "Hill Giant").Value<int>("id");
            int oBears1 = ours.Where(c => c.Value<string>("name") == "Grizzly Bears").ElementAt(0).Value<int>("id");
            int oBears2 = ours.Where(c => c.Value<string>("name") == "Grizzly Bears").ElementAt(1).Value<int>("id");
            Note(label + ": #" + aBears1 + " Bears blocked by our #" + oGiant + " Hill Giant (the attacker dies); #" + aGiant + " Hill Giant blocked by our #" + oBears1 +
                 " Bears (the blocker dies); #" + aBears2 + " Bears blocked by our #" + oBears2 + " Bears (both die); the Cloudkin Seer unblocked");
            Watch(new[] { aBears1, aGiant, aBears2, oGiant, oBears1, oBears2 });
            yield return Begin(clip);
            yield return Drag(Live(oGiant), () => CardScreen(Live(aBears1)), 0.7f, Live(aBears1).gameObject, 0.2f);
            yield return Drive.Wait(0.4f);
            yield return Drag(Live(oBears1), () => CardScreen(Live(aGiant)), 0.7f, Live(aGiant).gameObject, 0.2f);
            yield return Drive.Wait(0.4f);
            yield return Drag(Live(oBears2), () => CardScreen(Live(aBears2)), 0.7f, Live(aBears2).gameObject, 0.2f);
            yield return Drive.Wait(0.8f);
            yield return Park();
            yield return Snap(label.Replace(" ", "-") + "-assigned");
            int whyMark = hitWhys.Count;
            yield return ClickUi(Btn("bottomPill"), "confirm 3 blockers", 0.5f, 0.3f);
            yield return PassUntil(s => !Phase(s).StartsWith("COMBAT"), 20f, "combat damage");
            yield return Drive.Wait(2.5f);
            var whys = hitWhys.Skip(whyMark).ToList();
            Info(label + ": impacts " + string.Join("; ", whys) + "; field " + Field(St));
            Check(Hits(whys, "clash") == 3, label + ": one impact for each of the three pairs (" + Hits(whys, "clash") + ")");
            Check(Hits(whys, "blow") == 1, label + ": the unblocked flier's hit on us apart (" + Hits(whys, "blow") + ")");
            DeathEvidence(label + ", the attacker dies", aBears1, true);
            DeathEvidence(label + ", the attacker lives", oGiant, false);
            DeathEvidence(label + ", the blocker dies", oBears1, true);
            DeathEvidence(label + ", the blocker's foe lives", aGiant, false);
            DeathEvidence(label + ", both die (attacker)", aBears2, true);
            DeathEvidence(label + ", both die (blocker)", oBears2, true);
            ContactEvidence(label + ", the attacker dies", aBears1, oGiant);
            ContactEvidence(label + ", the blocker dies", aGiant, oBears1);
            ContactEvidence(label + ", both die", aBears2, oBears2);
            yield return Snap(label.Replace(" ", "-") + "-after");
            yield return End();
        }

        // ================================================================== the opening hand: returns travel to the library

        public static IEnumerator Opening912()
        {
            Note("=== 9.12 opening: two returns going second, then one return going first, with the ids checked in the library");
            List<int> lib = null;
            System.Action<JObject> listen = m => { lib = (m["ids"] as JArray ?? new JArray()).Select(x => (int)x).ToList(); };
            PlanesApp.DebugReply = listen;
            yield return OpeningRun("Step-9.12-A-TwoReturns", false, 2, () => lib, l => lib = l);
            yield return OpeningRun("Step-9.12-A-OneReturn", true, 1, () => lib, l => lib = l);
            Settings.ReducedMotion = true;
            Note("reduced motion ON");
            yield return OpeningRun("Step-9.12-A-TwoReturns-Reduced", false, 2, () => lib, l => lib = l);
            Settings.ReducedMotion = false;
            PlanesApp.DebugReply = null;
        }

        static IEnumerator OpeningRun(string clip, bool weGoFirst, int returns, Func<List<int>> lib, Action<List<int>> setLib)
        {
            for (int attempt = 1; attempt <= 3 && !OpeningShown; attempt++)
            {
                yield return StartFromSetup("Review Red", null, false, 2, "Review Blue", "apprentice", null);
                float until = Time.realtimeSinceStartup + 45f, firstClick = -1f;
                bool dumped = false;
                while (Time.realtimeSinceStartup < until && !OpeningShown)
                {
                    var st0 = St;
                    LogState();
                    if (st0 != null && DecisionOpen) { yield return Drive.Wait(0.6f); AnswerOpen(weGoFirst); }
                    else if (st0 != null && WhoStarts(st0) && (firstClick < 0 || Time.realtimeSinceStartup - firstClick > 8f))
                    {
                        yield return Drive.Wait(0.8f);
                        if (firstClick < 0) firstClick = Time.realtimeSinceStartup;
                        yield return ClickAvatar(weGoFirst ? You : Opps(st0)[0].Value<int>("id"), weGoFirst ? "ours (we go first)" : "the AI's (it goes first)");
                        yield return Drive.Until(() => St != st0, 6f);
                    }
                    // the engine did not deal after the choice: a thread dump of it, for the report
                    if (!dumped && firstClick > 0 && Time.realtimeSinceStartup - firstClick > 20f) { dumped = true; DumpEngine(clip + "-attempt" + attempt); }
                    yield return null;
                }
                if (!OpeningShown)
                {
                    Info(clip + ": attempt " + attempt + ": the game did not deal within 45 s of starting (" + (St != null ? Describe(St) : "no state") + "); conceding and starting again");
                    yield return Tidy(clip + " stuck start");
                }
            }
            if (!OpeningShown) { Untested(clip + ": the game never dealt in three starts"); yield break; }
            yield return Begin(clip);
            yield return Drive.Wait(1.0f);
            for (int r = 0; r < returns; r++)
            {
                var before = St;
                yield return ClickUi(OpeningButton("Mulligan"), "Mulligan", 0.5f, 0.3f);
                yield return Drive.Until(() => St != before && OpeningButton("Keep") != null && OpeningButton("Keep").interactable, 10f, "the redraw");
                yield return Drive.Wait(0.9f);
                Check(TableHandShowing() == 0, clip + ": after a redraw the table's own hand stays out of sight under the opening hand (" + TableHandShowing() + " showing)");
            }
            var keep = OpeningButton("Keep");
            Note(clip + ": " + ButtonText(keep));
            yield return ClickUi(keep, ButtonText(keep), 0.5f, 0.3f);
            yield return Drive.Until(() => St != null && Message(St).StartsWith("Return"), 8f, "the bottom choice");
            yield return Drive.Wait(0.8f);
            var faces = Opening.Root.GetComponentsInChildren<Button>(true).Where(b => b.name == "Face" && b.interactable).ToList();
            for (int i = 0; i < returns && i < faces.Count; i++)
            {
                var stx = St;
                yield return ClickUi(faces[faces.Count - 1 - i * 2], "a card for the bottom", 0.4f, 0.2f);
                yield return Drive.Until(() => St != stx, 4f);
                yield return Drive.Wait(0.4f);
            }
            var s = St;
            var chosen = Zone(Me(s), "Hand").Where(c => c.Value<bool?>("chosen") == true).Select(c => c.Value<int>("id")).ToList();
            int libBefore = Lib(Me(s));
            Note(clip + ": chosen for the bottom " + string.Join(", ", chosen.Select(id => "#" + id + " " + IdName(id, s))) + "; library " + libBefore);
            Check(chosen.Count == returns, clip + ": " + returns + " card(s) chosen");
            yield return Park();
            yield return Snap(clip.Substring(clip.LastIndexOf('-') + 1) + "-chosen");
            // Confirm, then watch the cards leave: to the library (face down) and, when the game begins, into the hand
            int maxReturning = 0, maxFlights = 0, dupFrames = 0, shownLibMin = int.MaxValue;
            bool sawBack = false;
            var kept = Zone(Me(s), "Hand").Select(c => c.Value<int>("id")).Where(id => !chosen.Contains(id)).ToList();
            var gaps = new List<string>();
            var counts = new List<int>();
            int handFrames = 0;
            // every rendered frame: each kept card shows whole exactly once (in this view or on the table)
            Canvas.WillRenderCanvases eachFrame = () =>
            {
                if (B == null || Opening == null) return;
                handFrames++;
                int lib0 = LibraryShown();
                if (lib0 >= 0 && (counts.Count == 0 || counts[counts.Count - 1] != lib0)) counts.Add(lib0);
                foreach (int id in kept)
                {
                    float here = OpeningAlpha(id), there = Widgets.TryGetValue(id, out var kw) && kw != null ? kw.GetComponent<CanvasGroup>().alpha : 0f;
                    if (Mathf.Max(here, there) < 0.95f || Mathf.Min(here, there) > 0.05f)
                        gaps.Add("#" + id + " frame " + Time.frameCount + " view " + here.ToString("0.00") + " table " + there.ToString("0.00"));
                }
            };
            yield return Drive.Wait(0.2f);
            Canvas.willRenderCanvases += eachFrame;
            yield return ClickUi(OpeningButton("Confirm"), "Confirm", 0.5f, 0.3f);
            float t0c = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0c < 30f)
            {
                LogState();
                var op = Opening;
                if (op != null)
                {
                    maxReturning = Mathf.Max(maxReturning, op.Returning);
                    var flights = Drive.Get(op, "flights") as System.Collections.IList;
                    if (flights != null) maxFlights = Mathf.Max(maxFlights, flights.Count);
                    if (op.Root.Find("Flying") is Transform fl && fl.GetComponentsInChildren<Image>(false).Any(i => i.name == "Back" && i.gameObject.activeInHierarchy)) sawBack = true;
                    // a card both in the opening hand's view and on the table at once: a duplicate face
                    if (op.Shown && !op.Exiting && TableHandShowing() > 0) dupFrames++;
                }
                var shown = LibraryShown();
                if (shown >= 0) shownLibMin = Mathf.Min(shownLibMin, shown);
                if (St != null && Phase(St) != "" && !OpeningShown) break;
                yield return null;
            }
            yield return Drive.Wait(0.4f);
            Canvas.willRenderCanvases -= eachFrame;
            Check(gaps.Count == 0, clip + ": every kept card shows whole, once, on every frame from Confirm into the hand (" + handFrames + " frames, " + gaps.Count + " gaps" + (gaps.Count > 0 ? ": " + string.Join("; ", gaps.Take(6)) : "") + ")");
            Check(counts.Count >= returns + 1 && Enumerable.Range(1, returns).All(i => counts[i] == counts[i - 1] + 1), clip + ": the library's count goes up one card at a time (" + string.Join(", ", counts) + ")");
            s = St;
            // the engine's library, before any draw: the chosen cards at its bottom
            setLib(null);
            Drive.Call(Drive.Get(B, "engine"), "Send", (object)new { type = "debug_library" });
            yield return Drive.Until(() => lib() != null, 5f, "the engine's library");
            var ids = lib() ?? new List<int>();
            var bottom = ids.Skip(Math.Max(0, ids.Count - returns)).ToList();
            Info(clip + ": the engine's library has " + ids.Count + " cards; the bottom " + returns + ": " + string.Join(", ", bottom.Select(id => "#" + id)) + "; our hand " + Zone(Me(s), "Hand").Count +
                 ", turn " + Turn(s) + " " + Phase(s) + "; the opening hand: up to " + maxReturning + " card(s) on their way to the library, " + maxFlights + " travelling at once, a face-down back seen " + sawBack +
                 "; the library pile showed as low as " + (shownLibMin == int.MaxValue ? "?" : shownLibMin.ToString()));
            Check(new HashSet<int>(bottom).SetEquals(chosen), clip + ": the cards at the bottom of the library are the chosen ones (" + string.Join(", ", chosen) + ")");
            if (Settings.ReducedMotion) Check(maxReturning == returns && !sawBack, clip + ": reduced motion: the chosen card(s) fade where they are, without the trip to the library");
            else Check(maxReturning == returns && sawBack, clip + ": the chosen card(s) travelled to the library face down");
            Check(dupFrames == 0, clip + ": no card shown twice (table and opening hand) while it was up (" + dupFrames + " frames)");
            Check(shownLibMin >= libBefore, clip + ": the library's count went up only as the cards arrived (it never showed fewer than " + libBefore + ")");
            int hand = Zone(Me(s), "Hand").Count;
            // (the AI's first turn may already have run; our own first draw has not come yet unless the hand shows it)
            Check(hand == 7 - returns && ids.Count == 53 + returns, clip + ": " + (7 - returns) + " in hand and " + (53 + returns) + " in the library before any draw (" + hand + ", " + ids.Count + ")");
            yield return Drive.Wait(2.0f);
            yield return Snap(clip.Substring(clip.LastIndexOf('-') + 1) + "-settled");
            if (handOver) yield return HandOver(clip, t0c);
            yield return End();
            if (B != null) { Note("conceding the opening game"); Drive.Call(B, "Concede"); }
            yield return Drive.Until(() => ResultScreen() != null, 15f);
            var back = Find<Button>(ResultScreen(), "Back");
            if (back != null) yield return ClickUi(back, "Back to menu");
            yield return Drive.Wait(2f);
        }

        /// <summary>A thread dump of every running Java engine (jstack), into the output folder.</summary>
        static void DumpEngine(string name)
        {
            try
            {
                string jstack = @"C:\Program Files\BellSoft\LibericaJDK-17\bin\jstack.exe";
                if (!System.IO.File.Exists(jstack)) { Note("no jstack for a thread dump"); return; }
                foreach (var p in System.Diagnostics.Process.GetProcessesByName("java"))
                {
                    var psi = new System.Diagnostics.ProcessStartInfo(jstack, p.Id.ToString()) { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
                    using (var j = System.Diagnostics.Process.Start(psi))
                    {
                        string text = j.StandardOutput.ReadToEnd();
                        j.WaitForExit(15000);
                        string file = System.IO.Path.Combine(Step911Review.OutDir, "jstack-" + name + "-" + p.Id + ".txt");
                        System.IO.File.WriteAllText(file, text);
                        Note("engine thread dump: " + file);
                    }
                }
            }
            catch (Exception e) { Note("thread dump failed: " + e.Message); }
        }

        /// <summary>Cards of our hand that show on the table now (drawn with some alpha).</summary>
        static int TableHandShowing()
        {
            if (B == null || St == null) return 0;
            var hand = new HashSet<int>(Zone(Me(St), "Hand").Select(c => c.Value<int>("id")));
            return Widgets.Count(kv => kv.Value != null && hand.Contains(kv.Key) && kv.Value.GetComponent<CanvasGroup>() != null && kv.Value.GetComponent<CanvasGroup>().alpha > 0.05f);
        }

        /// <summary>How strongly the opening hand's own picture of this card shows now (in the row or on its way).</summary>
        static float OpeningAlpha(int id)
        {
            var op = Opening;
            if (op == null || !op.Shown) return 0f;
            float view = op.Root.GetComponent<CanvasGroup>().alpha;
            var row = Drive.Get(op, "cards") as Dictionary<int, RectTransform>;
            if (row != null && row.TryGetValue(id, out var holder) && holder != null && holder.gameObject.activeInHierarchy) return view;
            var flights = Drive.Get(op, "flights") as System.Collections.IList;
            if (flights != null)
                foreach (var f in flights)
                {
                    var rt = Drive.Get(f, "Rt") as RectTransform;
                    if ((int)Drive.Get(f, "Id") == id && rt != null && rt.gameObject.activeInHierarchy) return view * ((CanvasGroup)Drive.Get(f, "Group")).alpha;
                }
            return 0f;
        }

        /// <summary>The number on our library pile now.</summary>
        static int LibraryShown()
        {
            if (B == null) return -1;
            var huds = Drive.Get(B, "huds") as System.Collections.IDictionary;
            if (huds == null || !huds.Contains(You)) return -1;
            var hud = huds[You];
            var pile = Drive.Get(hud, "library");
            var text = pile != null ? Drive.Get(pile, "count") as Text : null;
            if (text != null && int.TryParse(text.text, out var v)) return v;
            var shown = pile != null ? Drive.Get(pile, "shownCount") : null;
            return shown is int n ? n : -1;
        }

        // ================================================================== links: the short block link at both sizes

        public static IEnumerator Links912()
        {
            Note("=== 9.12 links: the block link beside the pair at 1080p and 720p (assignment, cancel, reassignment, confirmation, a response)");
            yield return StartFromSetup("Review Red", null, false, 2, "Review Blue", "apprentice", null);
            yield return ToFirstPriority(true);
            yield return BlockRoute();
            yield return LinkClearanceFixture(1920, 1080);
            yield return LinkClearanceFixture(1280, 720);
        }

        static IEnumerator LinkClearanceFixture(int w, int h)
        {
            yield return Fixture("links clearance " + h, Base(7, "ai", "COMBAT_DECLARE_ATTACKERS", 20, 20) +
                "aibattlefield=Grizzly Bears|Attacking;Centaur Courser|Attacking;" + Many("Forest", 4) + "\n" +
                "humanbattlefield=Goblin Piker;Raging Goblin;" + Many("Mountain", 3) + "\n");
            yield return PassUntil(s => ModeNow == "Block", 15f, "the block prompt");
            yield return Size(w, h);
            yield return Drive.Wait(0.8f);
            var piker = Mine(St, "Goblin Piker");
            var bears = Theirs(St, "Grizzly Bears");
            if (piker == null || bears == null) { Untested("links: the clearance fixture did not lay out"); yield break; }
            yield return Drag(piker, () => CardScreen(Theirs(St, "Grizzly Bears")), 0.8f, bears.gameObject, 0.2f);
            yield return Drive.Wait(1.0f);
            yield return Park();
            float clear = LinkClearance(bears.Id, out float len);
            Info("links " + h + "p: the block link runs " + len.ToString("0") + " units; its nearest point to the attacker's orange marker is " + clear.ToString("0") + " units away (arrow layer units)");
            Check(clear >= 26f, "links " + h + "p: the link stays clear of the orange marker (" + clear.ToString("0") + " >= 26 units)");
            yield return Snap("D-link-clearance");
            yield return ClickUi(Btn("topPill"), "Cancel Blocks", 0.5f, 0.3f);
            yield return Drive.Wait(0.6f);
            yield return ClickUi(Btn("topPill"), "No Blocks", 0.5f, 0.3f);
            yield return Size(1920, 1080);
            yield return PassUntil(s => !Phase(s).StartsWith("COMBAT"), 20f, "combat");
        }

        /// <summary>The least distance between the drawn block link and the facing-edge middle of its attacker (where its
        /// orange marker hangs), in the arrow layer's units; and the link's length.</summary>
        static float LinkClearance(int attackerId, out float length)
        {
            length = 0f;
            var layer = Drive.Get(B, "arrows") as ArrowLayer;
            var list = Drive.Get(layer, "arrows") as System.Collections.IList;
            var ends = typeof(ArrowLayer).GetMethod("Ends", BindingFlags.NonPublic | BindingFlags.Static);
            var edge = typeof(Board).GetMethod("CardFacingEdge", BindingFlags.NonPublic | BindingFlags.Instance);
            var marker = (edge.Invoke(B, new object[] { attackerId, 0.5f }) as Func<Vector2?>)?.Invoke();
            if (list == null || ends == null || marker == null) return -1f;
            float best = float.MaxValue;
            foreach (var o in list)
            {
                var a = (ArrowLayer.Arrow)o;
                if (a.BowSide == 0) continue;
                var args = new object[] { a, Vector2.zero, Vector2.zero };
                if (!(bool)ends.Invoke(null, args)) continue;
                Vector2 p0 = (Vector2)args[1], p2 = (Vector2)args[2];
                float len = Vector2.Distance(p0, p2);
                Vector2 line = (p2 - p0) / Mathf.Max(1f, len), bow = new Vector2(-line.y, line.x);
                if (bow.y < 0) bow = -bow;
                if (Mathf.Sign(bow.x) != a.BowSide) bow = -bow;
                var p1 = (p0 + p2) / 2f + bow * (len * a.Rise + 40f);
                for (int i = 0; i <= 40; i++)
                {
                    float t = i / 40f;
                    var p = (1 - t) * (1 - t) * p0 + 2 * (1 - t) * t * p1 + t * t * p2;
                    best = Mathf.Min(best, Vector2.Distance(p, marker.Value));
                }
                length = len;
            }
            return best == float.MaxValue ? -1f : best;
        }

        // ================================================================== four players: one name, and a block on us

        public static IEnumerator Four912()
        {
            Note("=== 9.12 four players: every AI named Vesna (by stable id), then a planned AI attack through our block");
            yield return StartFromSetup("Review Neheb", null, true, 0, null, null, null);
            yield return ToFirstPriority(true);
            var players = Players(St).OfType<JObject>().ToList();
            int me = players.FindIndex(p => p.Value<bool>("isYou"));
            var sb = new System.Text.StringBuilder();
            sb.Append("turn=14\nactiveplayer=p" + me + "\nactivephase=MAIN1\nremovesummoningsickness=true\n");
            for (int i = 0; i < players.Count; i++)
            {
                if (i == me) { sb.Append("p" + i + "life=40\np" + i + "battlefield=Torch Fiend;Valley Dasher;" + Many("Mountain", 2) + "\np" + i + "library=" + Many("Mountain", 20) + "\n"); continue; }
                sb.Append("p" + i + "life=30\np" + i + "name=Vesna\np" + i + "battlefield=" + Many("Forest", 2) + "\np" + i + "library=" + Many("Forest", 20) + "\n");
            }
            yield return PassUntil(s => OurTurn(s) && Phase(s) == "MAIN1" && Priority(s) && OkOn(s), 120f, "our main phase");
            yield return Fixture("four: every AI renamed Vesna", sb.ToString());
            yield return UntilOurPriority(10f);
            var st = St;
            // what each plate says, by player id, against the engine's names
            var plates = PlateNames();
            Info("four: names by id: " + string.Join("; ", Players(st).OfType<JObject>().Select(p => "#" + p.Value<int>("id") + " engine \"" + p.Value<string>("name") + "\" plate \"" + (plates.TryGetValue(p.Value<int>("id"), out var pn) ? pn : "?") + "\"")));
            Check(Opps(st).All(p => plates.TryGetValue(p.Value<int>("id"), out var n) && n.StartsWith(p.Value<string>("name"))), "four: every opponent's plate shows the engine's name for that player id");
            yield return Begin("Step-9.12-E-SameNames");
            yield return PassUntil(s => ModeNow == "Attack", 10f, "the attack prompt");
            yield return ClickCard(Mine(St, "Torch Fiend"), 0.5f, 0.2f);
            var o2 = Opps(St);
            yield return ClickAvatar(o2[1].Value<int>("id"), "switch to the second Vesna", 0.6f);
            yield return ClickCard(Mine(St, "Valley Dasher"), 0.5f, 0.2f);
            yield return Drive.Wait(1.0f);
            st = St;
            Info("four: active #" + Game(st).Value<int?>("activePlayerId") + ", priority " + string.Join(",", Players(st).OfType<JObject>().Where(p => p.Value<bool?>("hasPriority") == true).Select(p => "#" + p.Value<int>("id"))) +
                 ", chooser #" + You + "; attacks " + string.Join("; ", (Game(st)["combat"] as JArray ?? new JArray()).OfType<JObject>().Select(a => "#" + a.Value<int>("attackerId") + " " + IdName(a.Value<int>("attackerId"), st) +
                 " (controller #" + You + ") at #" + a["defender"]?.Value<int?>("id"))) + "; tags " + Tags() + "; " + Buttons());
            Check(Tags().Contains("Left") || Tags().Contains("Across") || Tags().Contains("Right"), "four: two players with one name: the tags give the seat");
            Check(Buttons().Contains("(Left)") || Buttons().Contains("(Across)") || Buttons().Contains("(Right)"), "four: the banner and help name the seat with the shared name");
            yield return Park();
            yield return Both("E-same-names");
            yield return HoverCard(Mine(St, "Torch Fiend"), 0.4f, 1.0f, "an attacker");
            Info("four: focus: tags " + Tags());
            Check(Tags().Contains("Vesna  ·  "), "four: on focus the tag gives the name and the seat (" + Tags() + ")");
            Check(PreviewUp && PreviewHides() <= 0f, "four: looking at an attacker: its preview is up and hides no defender tag and not the banner (" + PreviewHides().ToString("0") + " px)");
            yield return Snap("E-same-names-focus");
            Drive.Unhover();
            yield return Drive.Wait(0.3f);
            // a pointer that lies still while a card comes under it opens nothing
            Vector2 mouse0 = Input.mousePosition;
            Drive.Hover(Mine(St, "Valley Dasher").gameObject, false);
            yield return Drive.Wait(0.6f);
            Check(!PreviewUp, "four: a parked pointer: a card that comes under it opens no preview");
            yield return Snap("E-parked-pointer");
            Drive.Unhover();
            yield return HoverCard(Mine(St, "Valley Dasher"), 0.3f, 0.6f, "the other attacker");
            Check(PreviewUp && PreviewHides() <= 0f, "four: the pointer moved onto it: the preview opens, clear of the tags and the banner (" + PreviewHides().ToString("0") + " px)");
            // Valley Dasher must attack each combat, so "No Attacks" only asks again: the two attacks go ahead
            yield return Drive.Click(Btn("bottomPill"));      // (the pointer stays on the attacker, as with a key press)
            Note("SCRIPTED confirm the attackers with the pointer parked on an attacker");
            bool stale = false;
            float parkedUntil = Time.realtimeSinceStartup + 1.5f;
            yield return null;
            while (Time.realtimeSinceStartup < parkedUntil) { if (PreviewUp) stale = true; yield return null; }
            Info("four: the real mouse moved " + ((Vector2)Input.mousePosition - mouse0).magnitude.ToString("0") + " px meanwhile (the game follows the drawn pointer)");
            Check(!stale, "four: the attack is confirmed: the preview goes and stays away with the pointer parked");
            Drive.Unhover();
            yield return End();

            // the block: the AI on our left attacks us with Bears and Courser, the Wurm at the player across (a plan)
            players = Players(St).OfType<JObject>().ToList();
            int left = -1, across = -1;
            for (int i = 0; i < players.Count; i++)
            {
                if (i == me) continue;
                string seat = (string)typeof(Board).GetMethod("SeatWord", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(B, new object[] { players[i].Value<int>("id") });
                if (seat == "Left" && left < 0) left = i;
                if (seat == "Across" && across < 0) across = i;
            }
            if (left < 0) left = (me + 1) % players.Count;
            if (across < 0) across = (me + 2) % players.Count;
            var sb3 = new System.Text.StringBuilder();
            sb3.Append("turn=16\nactiveplayer=p" + left + "\nactivephase=UPKEEP\nremovesummoningsickness=true\n");
            for (int i = 0; i < players.Count; i++)
            {
                if (i == me) { sb3.Append("p" + i + "life=20\np" + i + "battlefield=Hill Giant;" + Many("Mountain", 2) + "\np" + i + "hand=Shock\np" + i + "library=" + Many("Mountain", 20) + "\n"); continue; }
                if (i == left) { sb3.Append("p" + i + "life=40\np" + i + "battlefield=Grizzly Bears;Centaur Courser;Craw Wurm\np" + i + "library=" + Many("Forest", 20) + "\n"); continue; }
                sb3.Append("p" + i + "life=40\np" + i + "battlefield=" + Many("Forest", 2) + "\np" + i + "library=" + Many("Forest", 20) + "\n");
            }
            sb3.Append("planesattack=p" + left + ":Grizzly Bears>p" + me + ";p" + left + ":Centaur Courser>p" + me + ";p" + left + ":Craw Wurm>p" + across + "\n");
            yield return PassUntil(s => OurTurn(s) && (Phase(s) == "MAIN1" || Phase(s) == "MAIN2") && Priority(s) && OkOn(s) && Stack(s).Count == 0, 120f, "our main phase");
            yield return Fixture("four: a planned attack by the AI on our left (Bears and Courser at us, the Wurm at the player across)", sb3.ToString());
            yield return Begin("Step-9.12-E-FourBlock");
            float until = Time.realtimeSinceStartup + 60f;
            bool blocked = false;
            int fourA = -1, fourB = -1;
            JObject seen = null;
            while (Time.realtimeSinceStartup < until && !blocked)
            {
                var s = St;
                LogState();
                if (s != null && s != seen)
                {
                    seen = s;
                    if (ModeNow == "Block")
                    {
                        Note("four: the block prompt: " + Describe(s) + "\n    combat " + Game(s)["combat"] + "\n    " + Buttons());
                        var attacks = (Game(s)["combat"] as JArray ?? new JArray()).OfType<JObject>().ToList();
                        Info("four: attacks by stable id: " + string.Join("; ", attacks.Select(a => "#" + a.Value<int>("attackerId") + " " + IdName(a.Value<int>("attackerId"), s) + " at #" + a["defender"]?.Value<int?>("id"))));
                        Check(attacks.Count(a => a["defender"]?.Value<int?>("id") == You) == 2 && attacks.Count(a => a["defender"]?.Value<int?>("id") != You) == 1,
                              "four: two attackers at us and one at another seat, declared in the real declare-attackers step");
                        var bearsC = attacks.FirstOrDefault(a => IdName(a.Value<int>("attackerId"), s) == "Grizzly Bears");
                        var giant = Mine(s, "Hill Giant");
                        if (bearsC != null && giant != null)
                        {
                            var tw = Live(bearsC.Value<int>("attackerId"));
                            Watch(new[] { tw.Id, giant.Id });
                            fourA = tw.Id; fourB = giant.Id;
                            yield return Drag(giant, () => CardScreen(tw), 0.8f, tw.gameObject, 0.3f);
                            yield return Drive.Wait(1.0f);
                            yield return Park();
                            yield return Both("E-four-block-assigned");
                            var sc = St;
                            yield return ClickUi(Btn("bottomPill"), "confirm the block", 0.4f, 0.2f);
                            yield return Drive.Until(() => St != sc && Priority(St) && OkOn(St), 8f, "priority after the block");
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
            if (!blocked) { Untested("four: the planned attack's block prompt did not come within a minute"); yield return End(); yield break; }
            yield return Drive.Wait(0.8f);
            Note("four: after the block: " + Buttons() + "\n    arrows " + ArrowsList());
            // a response: Shock at the unblocked Courser, with the block's link still there
            var courser = Opps(St).SelectMany(p => Zone(p, "Battlefield")).FirstOrDefault(c => c.Value<string>("name") == "Centaur Courser");
            var shock = Mine(St, "Shock", "Hand");
            if (shock != null && courser != null)
            {
                yield return Drag(shock, TableMiddle, 0.6f, null, 0.3f);
                yield return Drive.Until(() => ModeNow == "Target", 6f);
                yield return Drive.Wait(0.4f);
                yield return ClickCard(Live(courser.Value<int>("id")), 0.4f, 0.2f);
                yield return Drive.Until(() => St != null && Stack(St).Count > 0 && Priority(St) && OkOn(St), 8f);
                yield return Drive.Wait(0.8f);
                Note("four: Shock waits with the block: arrows " + ArrowsList());
                Check(ArrowsList().Contains("[6EAAFF") && ArrowsList().Contains("Centaur Courser"), "four: the block's link and the response's arrow both show");
                yield return Park();
                yield return Both("E-four-block-response");
            }
            else Untested("four: the response (no Shock or no Courser)");
            int whyMark = hitWhys.Count;
            var lives0 = Players(St).OfType<JObject>().ToDictionary(p => p.Value<int>("id"), p => p.Value<int>("life"));
            yield return PassUntil(s => !Phase(s).StartsWith("COMBAT"), 25f, "the four-player combat");
            yield return Drive.Wait(2.0f);
            var whys = hitWhys.Skip(whyMark).ToList();
            var lives1 = Players(St).OfType<JObject>().ToDictionary(p => p.Value<int>("id"), p => p.Value<int>("life"));
            Info("four: impacts " + string.Join("; ", whys) + "; lives " + string.Join(", ", lives1.Select(kv => "#" + kv.Key + " " + lives0[kv.Key] + "->" + kv.Value)) + "; field " + Field(St));
            Check(Hits(whys, "clash") == 1 && Hits(whys, "blow") == 2, "four: one clash for the block, and the Courser's and the Wurm's blows apart (" + Hits(whys, "clash") + " clash, " + Hits(whys, "blow") + " blows)");
            ContactEvidence("four: the block", fourA, fourB);
            Check(lives1[You] == lives0[You] - 3, "four: the unblocked Courser hits us for 3 (" + lives0[You] + " -> " + lives1[You] + ")");
            yield return Snap("E-four-block-after");
            yield return End();
            Unwatch();
        }

        static Dictionary<int, string> PlateNames()
        {
            var outp = new Dictionary<int, string>();
            var huds = Drive.Get(B, "huds") as System.Collections.IDictionary;
            if (huds == null) return outp;
            foreach (System.Collections.DictionaryEntry kv in huds)
            {
                var name = Drive.Get(kv.Value, "name") as Text;
                if (name != null) outp[(int)kv.Key] = System.Text.RegularExpressions.Regex.Replace(name.text, "<.*?>", "");
            }
            return outp;
        }

        // ================================================================== one uninterrupted turn, normal and reduced

        public static IEnumerator Turn912()
        {
            Note("=== 9.12 turn: one uninterrupted turn at normal speed, then the same turn in reduced motion");
            yield return StartFromSetup("Review Red", null, false, 2, "Review Blue", "apprentice", null);
            yield return ToFirstPriority(true);
            yield return OneTurn("Step-9.12-Turn-Normal", "turn");
            Settings.ReducedMotion = true;
            Note("reduced motion ON");
            yield return OneTurn("Step-9.12-Turn-Reduced", "reduced turn");
            Settings.ReducedMotion = false;
        }

        static IEnumerator OneTurn(string clip, string label)
        {
            // our upkeep with Serra Ascendant at 29, Soul Warden, a vigilant Serra Angel and a land, a Raging Goblin and a
            // Lava Dart in hand; the AI has a reach blocker (Giant Spider)
            yield return Fixture(label, Base(20, "human", "UPKEEP", 29, 20) +
                "humanbattlefield=Serra Ascendant;Soul Warden;Serra Angel;" + Many("Plains", 3) + ";" + Many("Mountain", 2) + "\n" +
                "humanhand=Mountain;Raging Goblin;Lava Dart\n" +
                "aibattlefield=Giant Spider;" + Many("Forest", 2) + "\n");
            yield return UntilOurPriority(10f);
            yield return Begin(clip);
            float t0 = Time.realtimeSinceStartup;
            // to the main phase, then a land
            yield return PassUntil(s => OurTurn(s) && Phase(s) == "MAIN1" && Priority(s) && OkOn(s), 15f, "our main phase");
            var land = Mine(St, "Mountain", "Hand");
            if (land != null) { yield return Drag(land, TableMiddle, 0.7f, null, 0.2f); yield return Drive.Wait(1.0f); }
            // a creature: Soul Warden gains 1 (29 -> 30): Serra Ascendant takes flight
            yield return Cast("Raging Goblin", null);
            yield return Drive.Until(() => Me(St).Value<int>("life") == 30, 8f, "life 30");
            yield return Drive.Wait(1.0f);
            Check(Me(St).Value<int>("life") == 30 && Mine(St, "Serra Ascendant")?.Data.Value<bool?>("flying") == true, label + ": 29 -> 30: Serra Ascendant flies");
            // 1 damage to ourselves: 30 -> 29: it lands
            yield return Cast("Lava Dart", null, true);
            yield return Drive.Until(() => Me(St).Value<int>("life") == 29, 8f, "life 29");
            yield return Drive.Wait(1.0f);
            Check(Me(St).Value<int>("life") == 29 && Mine(St, "Serra Ascendant")?.Data.Value<bool?>("flying") != true, label + ": 30 -> 29: Serra Ascendant is grounded again");
            // the attack: the vigilant Angel (it does not tap) and the Ascendant into the AI's reach Spider
            yield return PassUntil(s => ModeNow == "Attack", 12f, "the attack prompt");
            int angelId = Mine(St, "Serra Angel")?.Id ?? -1;
            yield return ClickCard(Live(angelId), 0.4f, 0.2f);
            yield return ClickCard(Mine(St, "Raging Goblin"), 0.4f, 0.2f);
            yield return Drive.Wait(0.5f);
            int whyMark = hitWhys.Count;
            yield return ClickUi(Btn("bottomPill"), "confirm attackers", 0.4f, 0.2f);
            // vigilance: read while the Angel is attacking (combat can be over a moment later)
            bool sawAttack = false, tappedInAttack = false;
            yield return Drive.Until(() =>
            {
                var w = Live(angelId);
                if (w != null && w.Data.Value<bool?>("attacking") == true)
                {
                    sawAttack = true;
                    if (w.Data.Value<bool?>("tapped") == true) tappedInAttack = true;
                }
                return sawAttack;
            }, 5f, "the Angel attacking");
            yield return Drive.Wait(0.3f);
            if (Live(angelId)?.Data.Value<bool?>("tapped") == true) tappedInAttack = true;
            Check(sawAttack && !tappedInAttack, label + ": vigilance: the attacking Angel stays untapped (seen attacking " + sawAttack + ", tapped " + tappedInAttack + ")");
            yield return PassUntil(s => !Phase(s).StartsWith("COMBAT"), 20f, "combat");
            yield return Drive.Wait(2.5f);     // the blows land on the table after the engine has moved on
            Info(label + ": combat impacts " + string.Join("; ", hitWhys.Skip(whyMark)) + "; field " + Field(St));
            // the turn passes to the AI
            yield return PassUntil(s => !OurTurn(s), 25f, "the AI's turn");
            yield return Drive.Wait(2.0f);
            Info(label + ": the whole turn ran " + (Time.realtimeSinceStartup - t0).ToString("0.0") + " s in one take");
            yield return End();
            // back to a quiet moment of ours for the next fixture
            yield return PassUntil(s => OurTurn(s) && Priority(s) && OkOn(s) && Phase(s) == "MAIN1", 60f, "our next turn");
        }
    }
}
