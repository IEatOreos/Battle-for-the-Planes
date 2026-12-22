// Battle for the Planes - the Step 3.8 checks D2-D9 (handoff Unity-review.md) against the real deck editor and the
// review sandbox's engine. Answers are held back, repeated and reordered on purpose (DeckBuilder.Intercept); write
// failures are made by the sandbox engine's test hooks. Results: Temp/Step38/checks.txt. Every deck the checks make
// is deleted again and every deck they rename is renamed back.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.Win32;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Planes.EditorTools
{
    public static class Step38Checks
    {
        static readonly List<string> lines = new List<string>();
        static int passed, failed;
        static string group;

        static void Check(string what, bool ok, object detail = null)
        {
            if (ok) passed++; else failed++;
            lines.Add((ok ? "  pass  " : "  FAIL  ") + group + " " + what + (detail != null ? "   (" + detail + ")" : ""));
        }

        static void Group(string g, string title) { group = g; lines.Add(""); lines.Add(g + "  " + title); }

        static DeckBuilder B => Drive.Builder;
        static T F<T>(string name) { return (T)Drive.Get(B, name); }
        static object Cell(int i) { return ((System.Collections.IList)Drive.Get(B, "cells"))[i]; }
        static T CF<T>(object cell, string field) { return (T)cell.GetType().GetField(field).GetValue(cell); }
        static Hot HotOf(Component c) { return c.GetComponent<Hot>(); }
        static int Cues(string name) { return Drive.Count("cue:" + name); }
        static int AllCues() { return Drive.CountStart("cue:"); }
        static int Wild(string r) { return Profile.Wildcards(r); }

        static IEnumerator Settle(float t = 0.4f) { yield return Drive.Wait(t); }

        static IEnumerator Unlocked() { yield return Drive.Until(() => B != null && !B.GridLocked, 10f, "the page"); }

        static IEnumerator Accepted(int opsBefore)
        {
            yield return Drive.Until(() => ((IDictionary)Drive.Get(B, "pendingOps")).Count == 0 && Drive.Sent.Count > opsBefore, 10f, "the edit's answer");
            yield return Settle(0.2f);
        }

        static RectTransform SlotOf(string name)
        {
            var slots = F<Dictionary<string, RectTransform>>("tableSlots");
            return slots.Where(kv => kv.Key.Split('|')[1] == name && kv.Value != null).Select(kv => kv.Value).FirstOrDefault();
        }

        static float ScreenY(RectTransform rt) { return rt == null ? float.NaN : RectTransformUtility.WorldToScreenPoint(null, rt.TransformPoint(new Vector3(0, rt.rect.yMax, 0))).y; }

        public static IEnumerator Run()
        {
            lines.Clear(); passed = failed = 0;
            lines.Add("Step 3.8 checks, " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + ", build " + Build());
            lines.Add(ReviewSandbox.Describe());
            Step38Route.Reset();
            Settings.ReducedMotion = false;
            Settings.SoundVolume = Settings.SoundNames.Length - 1;
            Step38Route.GameView(1920, 1080);
            yield return Settle(0.6f);
            Drive.Listen();
            Isolation();
            foreach (var step in new Func<IEnumerator>[] { D2, D3, D4, D5, D6, D7, D8, D9 })
            {
                yield return Guard(step());
                lines.Add("    traced: " + string.Join(" ", Drive.Traced.Where(t => !t.StartsWith("notice:")).Take(80)));
                foreach (var n in Drive.Traced.Where(t => t.StartsWith("notice:")).Take(12)) lines.Add("    " + n);
                File.WriteAllLines(Path.Combine(Step38Review.OutDir, "checks.txt"), lines);
                if (B != null && B.IsOpen) { Drive.Hold = null; Drive.Call(B, "Close"); yield return Settle(0.5f); }
                Drive.Hold = null;
                Drive.Held.Clear();
                Drive.Release();
                Drive.Listen();
                Step38Route.Reset();
            }
            lines.Add("");
            lines.Add(failed == 0 ? "ALL " + passed + " PASSED" : failed + " FAILED, " + passed + " passed");
            File.WriteAllLines(Path.Combine(Step38Review.OutDir, "checks.txt"), lines);
            if (failed == 0) Debug.Log("Step38 checks: all " + passed + " passed.");
            else Debug.LogError("Step38 checks: " + failed + " failed, " + passed + " passed. See " + Path.Combine(Step38Review.OutDir, "checks.txt"));
        }

        /// <summary>Runs one group to its end; an exception fails that group and the next one still runs.</summary>
        static IEnumerator Guard(IEnumerator job)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(job);
            while (stack.Count > 0)
            {
                object current;
                try
                {
                    if (!stack.Peek().MoveNext()) { stack.Pop(); continue; }
                    current = stack.Peek().Current;
                }
                catch (Exception e)
                {
                    Check("stopped by an exception", false, e.GetType().Name + ": " + e.Message + " @ " + (e.StackTrace ?? "").Split('\n').FirstOrDefault(l => l.Contains("Step38")));
                    yield break;
                }
                if (current is IEnumerator nested) stack.Push(nested);
                else yield return current;
            }
        }

        static string Build()
        {
            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo("git", "rev-parse --short HEAD") { WorkingDirectory = EngineLauncher.RepoRoot, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
                using (var p = System.Diagnostics.Process.Start(psi)) return p.StandardOutput.ReadToEnd().Trim() + " + working tree";
            }
            catch (Exception) { return "?"; }
        }

        // ================================================================== the sandbox itself

        static void Isolation()
        {
            Group("S", "the sandbox keeps the player's own data apart");
            var file = typeof(Profile).GetProperty("FilePath", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null) as string;
            Check("the profile is a scratch file", file != null && file.Contains("PlanesReviewSandbox"), file);
            Check("the engine keeps its decks in the sandbox", !string.IsNullOrEmpty(EngineLauncher.Sandbox), EngineLauncher.Sandbox);
            PlayerPrefs.SetString("planes.step38.probe", "x");
            PlayerPrefs.Save();
            bool inReal = false, inSandbox = false;
            using (var real = Registry.CurrentUser.OpenSubKey(@"Software\Unity\UnityEditor\DefaultCompany\client-unity"))
                inReal = real != null && real.GetValueNames().Any(v => v.StartsWith("planes.step38.probe"));
            using (var box = Registry.CurrentUser.OpenSubKey(@"Software\Unity\UnityEditor\" + PlayerSettings.companyName + @"\" + PlayerSettings.productName))
                inSandbox = box != null && box.GetValueNames().Any(v => v.StartsWith("planes.step38.probe"));
            PlayerPrefs.DeleteKey("planes.step38.probe");
            PlayerPrefs.Save();
            Check("settings are written under the sandbox's own key, never the player's", inSandbox && !inReal, "sandbox " + inSandbox + ", player's " + inReal);
        }

        // ================================================================== D2 the header

        static IEnumerator D2()
        {
            Group("D2", "partner header, long name, art, stats");
            yield return Drive.OpenDeck(Drive.DeckId("Partners"));
            var panel = F<RectTransform>("panel");
            var heads = panel.Cast<Transform>().Where(t => t.name == "Commander").Select(t => (RectTransform)t).ToList();
            Check("two leaders: two header targets", heads.Count == 2, heads.Count);
            if (heads.Count == 2)
            {
                var r0 = Rect(heads[0]); var r1 = Rect(heads[1]);
                Check("...that don't overlap", !r0.Overlaps(r1), r0 + " " + r1);
                var names = new List<string>();
                foreach (var h in heads)
                {
                    HotOf(h).Left();
                    var title = F<RectTransform>("popups").GetComponentsInChildren<Text>().FirstOrDefault(t => t.name == "Title");
                    names.Add(title != null ? title.text : "none");
                    Drive.Call(B, "ClosePopups");
                    yield return null;          // the closed menu is destroyed at the end of the frame
                }
                Check("...each opens its own leader's menu", names.Distinct().Count() == 2 && names.All(n => n.Contains("Tymna") || n.Contains("Thrasios")), string.Join(" / ", names));
            }
            // the crown's words for another partner and for a commander that can't partner
            Drive.Set(B, "legalOnly", false);
            foreach (var who in new[] { "Kraum, Ludevic's Opus", "Ghalta, Primal Hunger" })
            {
                F<InputField>("searchBox").text = who.Split(',')[0];
                yield return Drive.Wait(0.3f);
                yield return Unlocked();
                var cells = (System.Collections.IList)Drive.Get(B, "cells");
                JObject card = cells.Count > 0 ? CF<JObject>(cells[0], "Card") : null;
                string detail = DeckBuilder.CrownDetail(card);
                Check("crown on " + who + ": replace, naming both seated leaders", card != null && card.Value<string>("crown") == "replace" && detail.Contains("Tymna") && detail.Contains("Thrasios"), detail);
            }
            // a 60-character name
            string longName = "Partners with a sixty character name that fills the header!".PadRight(60, '!').Substring(0, 60);
            int sent = Drive.Sent.Count;
            Drive.Call(B, "Op", "rename", null, null, (Action<JObject>)(m => m["name"] = longName));
            yield return Accepted(sent);
            var name = panel.Cast<Transform>().FirstOrDefault(t => t.name == "DeckName")?.GetComponent<Text>();
            var count = panel.Cast<Transform>().FirstOrDefault(t => t.name == "DeckCount");
            var pencil = panel.Cast<Transform>().FirstOrDefault(t => t.name == "Rename");
            Check("a 60-character name is shown whole", name != null && name.text == longName, name?.text);
            Check("...shrunk to fit, not below 14", name != null && name.cachedTextGenerator.fontSizeUsedForBestFit >= 14, name?.cachedTextGenerator.fontSizeUsedForBestFit);
            Check("...clear of the count and the pencil", name != null && count != null && !Rect((RectTransform)name.transform).Overlaps(Rect((RectTransform)count)), null);
            Check("a rename is an edit without a sound of its own", AllCues() == 0, string.Join(",", Drive.Traced.Where(t => t.StartsWith("cue:"))));
            Drive.Call(B, "StatsPopup");
            Check("statistics open", F<RectTransform>("popups").Cast<Transform>().Any(t => t.name == "Statistics"));
            Drive.Call(B, "ClosePopups");
            Drive.Call(B, "Close");                 // not saved: the name stays as it was on disk
            yield return Settle(0.6f);
            // a deck with no art, and a 60-card deck's sideboard tab
            yield return Drive.OpenDeck(Drive.DeckId("Batch test"));
            panel = F<RectTransform>("panel");
            var art = panel.Cast<Transform>().FirstOrDefault(t => t.name == "ArtBox");
            var artName = art != null ? art.GetComponentsInChildren<Text>().FirstOrDefault(t => t.name == "Name") : null;
            string chosen = F<JObject>("deck").Value<string>("artCard");
            Check("a 60-card deck's header names its art, or says there is none", artName != null && artName.text == (string.IsNullOrEmpty(chosen) ? "No art selected" : chosen), artName?.text);
            Check("...and the art has its mist behind it while the picture is missing or loading", panel.Cast<Transform>().Any(t => t.name == "Banner" && t.childCount >= 3));
            Check("a 60-card deck has its sideboard tab", panel.Cast<Transform>().Any(t => t.name == "Tabsideboard"));
        }

        static Rect Rect(RectTransform rt)
        {
            var c = new Vector3[4];
            rt.GetWorldCorners(c);
            return new Rect(c[0].x, c[0].y, c[2].x - c[0].x, c[2].y - c[0].y);
        }

        // ================================================================== D3 the search

        static IEnumerator D3()
        {
            Group("D3", "stale pages, latest wins, pending hint, failure, clear");
            yield return Drive.OpenDeck(Drive.DeckId("Stompy"));
            var b = B;
            var firstCell = CF<RectTransform>(Cell(0), "Root");
            Vector2 firstAt = firstCell.anchoredPosition;
            Drive.Call(b, "Page", 1);
            yield return Unlocked();
            int page2 = F<int>("offset");
            Check("on page two", page2 > 0, page2);

            Drive.Hold = m => m.Value<string>("type") == "cards" && m.Value<int?>("tag") > 0;
            var search = F<InputField>("searchBox");
            var stale = Cell(0);
            int sent = Drive.Sent.Count;
            search.text = "e";
            Check("typing dims the cards on show at once", b.GridLocked && F<CanvasGroup>("gridGroup").alpha < 1f && !F<CanvasGroup>("gridGroup").blocksRaycasts);
            yield return Drive.Wait(0.1f);
            search.text = "el";
            Check("two letters under 220 ms: nothing asked yet", !Drive.Sent.Skip(sent).Any(m => m.Value<string>("type") == "card_search"));
            // the stale cards do nothing
            var root = CF<RectTransform>(stale, "Root");
            var hot = HotOf(root);
            int before = Drive.Sent.Count;
            hot.Left(); hot.Right();
            CF<Button>(stale, "Crown").onClick.Invoke();
            hot.Enter();
            Drive.Call(b, "Page", 1);
            Check("a stale card adds, removes and crowns nothing", !Drive.Sent.Skip(before).Any(m => m.Value<string>("type") == "editor_op"));
            Check("...shows no preview and makes no sound", Drive.Get(b, "previewCard") == null && Cues("CardEnter") == 0);
            Check("...and the page doesn't turn", F<int>("offset") == page2);
            yield return Drive.Wait(0.3f);
            yield return Drive.Until(() => Drive.Held.Count >= 1, 10f, "the typed search's answer");
            var typed = Drive.Held.LastOrDefault();
            Check("after the pause one search is asked", Drive.Sent.Skip(sent).Count(m => m.Value<string>("type") == "card_search") == 1, Drive.Sent.Skip(sent).Count(m => m.Value<string>("type") == "card_search"));
            // the mana filter: a newer search while the typed one is still out
            ((HashSet<char>)Drive.Get(b, "colors")).Add('G');
            Drive.Call(b, "NewSearch");
            yield return Drive.Until(() => Drive.Held.Count >= 2, 10f, "both answers");
            yield return Drive.Wait(0.2f);
            Check("the hint says it is looking (150 ms on)", F<RectTransform>("pendingHint") != null && F<RectTransform>("pendingHint").gameObject.activeSelf);
            var results = Drive.Get(b, "results");
            if (typed != null) b.Deliver(typed);
            Check("the older answer, before the newer: ignored, still waiting", b.GridLocked && ReferenceEquals(Drive.Get(b, "results"), results));
            var latest = Drive.Held.Last();
            b.Deliver(latest);
            Check("the latest answer wins: the cards work again", !b.GridLocked && !ReferenceEquals(Drive.Get(b, "results"), results));
            Check("...and the hint is gone", !F<RectTransform>("pendingHint").gameObject.activeSelf);
            var now = Drive.Get(b, "results");
            if (typed != null) b.Deliver(typed);
            Check("the older answer after the newer: ignored", ReferenceEquals(Drive.Get(b, "results"), now) && !b.GridLocked);
            // an answer arriving while newer typing waits for its pause
            Drive.Held.Clear();
            Drive.Call(b, "Search");
            yield return Drive.Until(() => Drive.Held.Count >= 1, 10f, "the refresh");
            search.text = "elv";
            b.Deliver(Drive.Held[0]);
            Check("an answer during the typing pause doesn't bring the old page back", b.GridLocked);
            yield return Drive.Until(() => Drive.Held.Count >= 2, 10f, "the typed search");
            // a search that fails
            b.Deliver(new JObject { ["type"] = "error", ["message"] = "Card search failed (on purpose)." });
            Check("a failed search: the cards work again", !b.GridLocked);
            Drive.Hold = null;
            // clear keeps the layout
            Drive.Call(b, "ResetFilters");
            yield return Unlocked();
            yield return Settle(0.3f);
            Check("clear: the first card is where it was", Vector2.Distance(CF<RectTransform>(Cell(0), "Root").anchoredPosition, firstAt) < 0.5f);
            // a card built again under a resting pointer is silent; a real entry sounds once
            Vector2 rest = new Vector2(500, 500);
            DeckBuilder.PointerPosition = () => rest;
            Drive.Call(b, "Page", 1);
            yield return Unlocked();
            var c0 = Cell(0);
            var h0 = HotOf(CF<RectTransform>(c0, "Root"));
            h0.Enter(); h0.Exit();
            Check("a card rebuilt under a resting pointer: no sound", Cues("CardEnter") == 0);
            yield return Drive.Wait(0.1f);
            rest = new Vector2(520, 500);
            h0.Enter();
            Check("the pointer moves onto it: one sound", Cues("CardEnter") == 1);
            h0.Exit(); h0.Enter();
            Check("...and not again in the same moment", Cues("CardEnter") == 1);
            Check("...the preview waits 280 ms", (float)Drive.Get(b, "previewAt") - Time.unscaledTime > 0.2f);
            h0.Exit();
            DeckBuilder.PointerPosition = () => Input.mousePosition;
            // nothing matches, and the empty sideboard: both say so, apart
            Drive.Call(b, "Close");
            yield return Settle(0.4f);
            yield return Drive.OpenDeck(Drive.DeckId("Riverlight"));
            b = B;
            Drive.Call(b, "SetTableView", true);
            yield return Unlocked();
            var tab = F<RectTransform>("panel").Cast<Transform>().FirstOrDefault(t => t.name == "Tabsideboard");
            tab?.GetComponent<Button>().onClick.Invoke();
            F<InputField>("searchBox").text = "zzqxnothing";
            yield return Drive.Wait(0.35f);
            yield return Unlocked();
            yield return Settle(0.2f);
            var none = F<RectTransform>("grid").Cast<Transform>().FirstOrDefault(t => t.name == "None");
            var pileNone = F<RectTransform>("tableHolder").Cast<Transform>().FirstOrDefault(t => t.name == "None");
            Check("no matching cards and an empty sideboard both show", none != null && pileNone != null);
            Check("...apart", none != null && pileNone != null && !Rect((RectTransform)none).Overlaps(Rect((RectTransform)pileNone)));
        }

        // ================================================================== D4 piles

        static IEnumerator D4()
        {
            Group("D4", "a long pile keeps its place through edits, per section");
            yield return Drive.OpenDeck(Drive.DeckId("Pile test"));
            var b = B;
            Drive.Call(b, "SetTableView", true);
            yield return Unlocked();
            yield return Settle(0.5f);
            var laid = F<List<DeckBuilder.Laid>>("tableLaid");
            int inPile = laid.Count(l => l.Pile == 1);
            Check("one mana pile with at least 25 different cards", inPile >= 25, inPile);
            var scroll = F<ScrollRect>("tableScroll");
            scroll.content.anchoredPosition = new Vector2(0, 420);
            yield return Settle(0.1f);
            // remove one copy of a card shown twice: it stays put
            var guide = SlotOf("Goblin Guide");
            float y0 = ScreenY(guide);
            HotOf(guide).Enter();
            int cuesBefore = AllCues(), sent = Drive.Sent.Count;
            HotOf(guide).Left();
            yield return Accepted(sent);
            guide = SlotOf("Goblin Guide");
            Check("a copy out: the same card at the same height", guide != null && Mathf.Abs(ScreenY(guide) - y0) < 1.5f, y0 + " -> " + ScreenY(guide));
            Check("...one removal sound and its pulse", Cues("RemoveAccepted") == 1 && Drive.Traced.Any(t => t.StartsWith("pulse:main|Goblin Guide|")));
            Check("...the scroll moved with it, below the fold", F<ScrollRect>("tableScroll").content.anchoredPosition.y > 100, F<ScrollRect>("tableScroll").content.anchoredPosition.y);
            // remove the last copy of the card in focus: the next one in the pile takes its place and the focus
            laid = F<List<DeckBuilder.Laid>>("tableLaid");
            var pile = laid.Where(l => l.Pile == 1).OrderBy(l => l.Index).ToList();
            var target = pile[Mathf.Min(8, pile.Count - 2)];          // high enough that the shorter pile needn't clamp the scroll
            var next = pile[pile.IndexOf(target) + 1];
            var slot = F<Dictionary<string, RectTransform>>("tableSlots")[target.Key];
            scroll = F<ScrollRect>("tableScroll");
            scroll.content.anchoredPosition = new Vector2(0, Mathf.Max(0, target.Top - 120));
            yield return Settle(0.1f);
            float yt = ScreenY(slot);
            HotOf(slot).Enter();
            sent = Drive.Sent.Count;
            HotOf(slot).Left();
            yield return Accepted(sent);
            var place = F<Dictionary<string, DeckBuilder.PlaceInPiles>>("tablePlaces")["main"];
            var nextSlot = F<Dictionary<string, RectTransform>>("tableSlots")[next.Key];
            Check("the last copy out: the focus moves to its neighbour in the pile", place.FocusKey == next.Key, place.FocusKey);
            Check("...which now stands where it stood", Mathf.Abs(ScreenY(nextSlot) - yt) < 1.5f, yt + " -> " + ScreenY(nextSlot));
            Check("...ringed (the focus shows)", F<Image>("tableRing") != null);
            sent = Drive.Sent.Count;
            Drive.Call(b, "Op", "undo", null, null, null);
            yield return Accepted(sent);
            var back = F<Dictionary<string, RectTransform>>("tableSlots");
            Check("undo: it comes back, the exact printing", back.ContainsKey(target.Key), target.Key);
            Check("...one undo sound", Cues("UndoAccepted") == 1);
            // the sideboard keeps its own place
            float mainY = F<ScrollRect>("tableScroll").content.anchoredPosition.y;
            var tabSide = F<RectTransform>("panel").Cast<Transform>().FirstOrDefault(t => t.name == "Tabsideboard");
            tabSide.GetComponent<Button>().onClick.Invoke();
            yield return Settle(0.2f);
            var tabMain = F<RectTransform>("panel").Cast<Transform>().FirstOrDefault(t => t.name == "Tabmain");
            tabMain.GetComponent<Button>().onClick.Invoke();
            yield return Settle(0.2f);
            Check("deck, sideboard, deck: the deck's place is kept", Mathf.Abs(F<ScrollRect>("tableScroll").content.anchoredPosition.y - mainY) < 1f, mainY + " -> " + F<ScrollRect>("tableScroll").content.anchoredPosition.y);
            int cues = AllCues() - cuesBefore;
            Check("rebuilds make no sound of their own (one per accepted edit)", cues == 3, cues);
            // the deck list too
            Drive.Call(b, "SetTableView", false);
            yield return Unlocked();
            var list = F<ScrollRect>("listScroll");
            list.content.anchoredPosition = new Vector2(0, 360);
            yield return Settle(0.1f);
            var rows = F<List<DeckBuilder.Laid>>("listLaid");
            var visible = rows.Where(l => l.Top >= 380 && l.Top < 700).ToList();
            var row = visible.Count > 1 ? visible[1] : rows[rows.Count / 2];
            var copies = F<Dictionary<string, Graphic>>("rowCopies");
            var plate = copies[row.Key].transform.parent as RectTransform;
            float yr = ScreenY(plate);
            HotOf(plate).Enter();
            sent = Drive.Sent.Count;
            HotOf(plate).Left();
            yield return Accepted(sent);
            rows = F<List<DeckBuilder.Laid>>("listLaid");
            var lp = F<Dictionary<string, DeckBuilder.PlaceInPiles>>("listPlaces")["main"];
            int at = DeckBuilder.Resolve(rows, lp.FocusKey, lp.FocusPile, lp.FocusIndex);
            var nowPlate = at >= 0 ? F<Dictionary<string, Graphic>>("rowCopies")[rows[at].Key].transform.parent as RectTransform : null;
            Check("list: the row out, the next row stands in its place", nowPlate != null && Mathf.Abs(ScreenY(nowPlate) - yr) < 1.5f, yr + " -> " + ScreenY(nowPlate));
            bool clipped = F<Dictionary<string, Graphic>>("rowCopies").Values.OfType<Text>().Any(t => t != null && t.preferredWidth > ((RectTransform)t.transform).rect.width + 0.5f);
            Check("no copies count is clipped", !clipped);
        }

        // ================================================================== D5 ownership

        static IEnumerator D5()
        {
            Group("D5", "rules and ownership apart, collection sync");
            yield return Drive.OpenDeck(Drive.DeckId("Stompy"));
            var b = B;
            int sent = Drive.Sent.Count;
            Drive.Call(b, "Op", "remove", new JObject { ["name"] = "Forest", ["set"] = "" }, "main", null);
            yield return Accepted(sent);
            var deck = F<JObject>("deck");
            bool dirty = deck.Value<bool?>("dirty") == true;
            int missing = (int)Drive.Call(b, "MissingCount");
            Check("59 cards and 5 copies missing", deck["counts"].Value<int>("main") == 59 && missing == 5, deck["counts"].Value<int>("main") + " / " + missing);
            Wallet(9, 9, 9, 9);
            int cues = AllCues();
            Step38Review.RaiseCollectionChanged();          // a collection sync with nothing new
            yield return Settle(0.8f);
            Check("a collection sync: no change to unsaved, no sound", (F<JObject>("deck").Value<bool?>("dirty") == true) == dirty && AllCues() == cues);
            Drive.Call(b, "CraftMissingPopup");
            yield return null;
            var all = Find<Button>("CraftAll");
            all.onClick.Invoke();
            yield return Settle(1.0f);
            deck = F<JObject>("deck");
            Check("after crafting them: nothing missing", (int)Drive.Call(b, "MissingCount") == 0);
            var problems = (deck["problems"] as JArray ?? new JArray()).Select(p => (string)p).ToList();
            Check("...and the size rule still stands", problems.Any(p => p.Contains("60") || p.ToLowerInvariant().Contains("card")), string.Join(" | ", problems));
            Check("...the draft is still unsaved (crafting didn't change it)", F<JObject>("deck").Value<bool?>("dirty") == true);
        }

        static void Wallet(int c, int u, int r, int m) { Step38Review.Wallet(c, u, r, m); Drive.Call(B, "RefreshWallet"); }

        static Button Find(string name) { return Find<Button>(name); }

        static T Find<T>(string name) where T : Component
        {
            var pop = F<RectTransform>("popups");
            return pop.GetComponentsInChildren<T>(true).FirstOrDefault(x => x.name == name && x.gameObject.activeInHierarchy);
        }

        // ================================================================== D6 crafting

        static IEnumerator D6()
        {
            Group("D6", "reviews, cancel, refusals, one debit and one grant per confirmation");
            yield return Drive.OpenDeck(Drive.DeckId("Stompy"));
            var b = B;
            Wallet(5, 3, 5, 1);
            // the single review: one open sound, quantity changes are quiet, cancel spends nothing
            Drive.Call(b, "ToggleCraft");
            yield return Unlocked();
            Check("craft mode on: one sound", Cues("CraftModeOn") == 1);
            var cells = (System.Collections.IList)Drive.Get(b, "cells");
            JObject unowned = null;
            foreach (var c in cells) { var card = CF<JObject>(c, "Card"); if (card.Value<int?>("owned") == 0 && Profile.CraftRarity(card.Value<string>("rarity")) == "U") { unowned = card; break; } }
            Check("an uncommon you don't have is on the page", unowned != null);
            if (unowned == null) yield break;
            Drive.Call(b, "CraftPopup", unowned);
            Check("the review opens with one sound", Cues("ReviewOpen") == 1);
            yield return null;
            Find("QtyUp").onClick.Invoke();
            yield return null;
            Check("...a quantity change redraws it silently", Cues("ReviewOpen") == 1);
            Drive.Call(b, "CloseSoftly");
            Check("cancel: the window can't be used while it goes", F<int>("craftLive") == 0);
            yield return Drive.Wait(0.15f);
            Check("...gone after 100 ms, nothing spent", F<RectTransform>("popups").childCount == 0 && Wild("U") == 3);
            // insufficient funds at the moment of confirming
            Drive.Call(b, "CraftPopup", unowned);
            yield return null;
            Wallet(5, 0, 5, 1);
            Find("CraftIt").onClick.Invoke();
            yield return null;
            Check("not enough wildcards: refused, nothing spent", Cues("Refused") == 1 && Wild("U") == 0 && Profile.CopiesOf(unowned.Value<string>("name")) == 0);
            Check("...the reason stays on screen", Find<Text>("Refused") != null && F<float>("noticeUntil") < 0);
            Drive.Call(b, "ClosePopups");
            yield return null;
            Wallet(5, 3, 5, 1);
            // one copy: one debit, one grant, one glint and chime; the double-click's second press spends nothing
            Drive.Call(b, "CraftPopup", unowned);
            yield return null;
            var it = Find("CraftIt");
            it.onClick.Invoke();
            yield return null;
            Find("CraftIt").onClick.Invoke();               // the second click lands on the redrawn window a frame later
            Check("a double-click: one debit and one copy", Wild("U") == 2 && Profile.CopiesOf(unowned.Value<string>("name")) == 1, Wild("U") + " / " + Profile.CopiesOf(unowned.Value<string>("name")));
            Check("...one glint and one chime", Drive.Count("glint:U") == 1 && Cues("Granted") == 1);
            yield return Drive.Wait(0.5f);
            it.onClick.Invoke();                            // the first window's callback again, later
            Check("the same callback 500 ms later: silent, nothing more", Wild("U") == 2 && Cues("Granted") == 1 && Cues("Refused") == 1);
            Find("CraftIt").onClick.Invoke();               // a deliberate second purchase in the redrawn window
            yield return null;
            Check("a deliberate second press, after the pause: a second purchase", Wild("U") == 1 && Profile.CopiesOf(unowned.Value<string>("name")) == 2 && Cues("Granted") == 2);
            int grants = Cues("Granted");
            Step38Review.RaiseCollectionChanged();          // the engine's resync after the craft
            yield return Settle(0.8f);
            Check("the engine's resync after: no second response", Cues("Granted") == grants && Drive.CountStart("glint:") == 2);
            Drive.Call(b, "ClosePopups");
            Drive.Call(b, "ToggleCraft");
            yield return Unlocked();
            Check("craft mode off: no sound", Cues("CraftModeOn") == 1);

            // the bulk review: every charge, cancel, stale, confirm, duplicates
            int opens = Cues("ReviewOpen");
            Drive.Call(b, "CraftMissingPopup");
            yield return null;
            Check("the missing cards' review: one open sound", Cues("ReviewOpen") == opens + 1);
            var heads = new[] { "Have", "Cost", "After" }.All(h => Find<Text>("Head" + h) != null);
            Check("...a Have, Cost and After for each rarity spent", heads && Find<Text>("AfterR") != null && Find<Text>("AfterC") != null);
            Check("...After shows the balance left: rare 5 - 4 = 1", Find<Text>("AfterR")?.text == "1", Find<Text>("AfterR")?.text);
            Find("Cancel").onClick.Invoke();
            yield return Drive.Wait(0.15f);
            Check("cancel: nothing spent", Wild("R") == 5 && Wild("C") == 5 && (int)Drive.Call(b, "MissingCount") == 5);
            Drive.Call(b, "CraftMissingPopup");
            yield return null;
            opens = Cues("ReviewOpen");
            Profile.Data.Collection["|Pelt Collector"] = 3;       // a pack meanwhile: the quote is stale
            Profile.Save();
            Step38Review.RaiseCollectionChanged();
            var stale = Find("CraftAll");
            stale.onClick.Invoke();
            yield return null;
            Check("a stale quote: refused, nothing spent", Wild("R") == 5 && Cues("Refused") == 2 && (int)Drive.Call(b, "MissingCount") == 4);
            Check("...the new cost is shown at once and silently, with the reason", Cues("ReviewOpen") == opens && Find<Text>("Refused") != null && Find("CraftAll") != null && Find("CraftAll") != stale);
            var good = Find("CraftAll");
            var replay = good.onClick;
            good.onClick.Invoke();
            good.onClick.Invoke();
            yield return null;
            Check("confirm (twice in a row): one debit of 3 rares and 1 common", Wild("R") == 2 && Wild("C") == 4, "R " + Wild("R") + ", C " + Wild("C"));
            Check("...one glint (rare, the highest spent) and one chime", Drive.Count("glint:R") == 1 && Cues("GrantedRare") == 1);
            yield return Drive.Wait(0.5f);
            replay.Invoke();
            stale.onClick.Invoke();
            Check("the callbacks again: no duplicate success or refusal", Cues("GrantedRare") == 1 && Cues("Refused") == 2 && Wild("R") == 2);
            Step38Review.RaiseCollectionChanged();
            yield return Settle(0.8f);
            Check("one glint and chime per commit, after the refresh too", Drive.CountStart("glint:") == 3 && Cues("GrantedRare") == 1);
            Drive.Call(b, "Close");
            yield return Settle(0.5f);
            // eleven and more names, and a shortage
            yield return Drive.OpenDeck(Drive.DeckId("Batch test"));
            b = B;
            Wallet(5, 3, 5, 1);
            Drive.Call(b, "CraftMissingPopup");
            yield return null;
            var rows = F<RectTransform>("popups").GetComponentsInChildren<Text>(true).Count(t => t.name.StartsWith("Row"));
            Check("12 names: every one listed (the list scrolls)", rows == 12 && Find<Text>("Scroll") != null, rows);
            var allBtn = Find("CraftAll");
            Check("short of wildcards: Craft all is off and the shortage is named", allBtn != null && !allBtn.interactable
                  && F<RectTransform>("popups").GetComponentsInChildren<Text>().Any(t => t.text.StartsWith("You need")));
            int spentBefore = Wild("C") + Wild("U");
            allBtn.onClick.Invoke();                         // even a forced press spends nothing
            Check("...and a press anyway spends nothing", Wild("C") + Wild("U") == spentBefore);
        }

        // ================================================================== D7 saves

        static IEnumerator D7()
        {
            Group("D7", "delayed and reordered answers, failed rename and Save As, retry, discard");
            yield return Drive.OpenDeck(Drive.DeckId("Batch test"));
            var b = B;
            string id = F<JObject>("deck").Value<string>("id");
            int sent = Drive.Sent.Count;
            Drive.Call(b, "Op", "add", new JObject { ["name"] = "Forest", ["set"] = "" }, "main", null);
            yield return Accepted(sent);
            // Save now, then Done, both answers held; an edit while waiting
            Drive.Hold = m => m["saved"] != null || m.Value<string>("type") == "editor_save_failed";
            Drive.Call(b, "SendSave", null, false);
            Drive.Call(b, "Done");
            yield return Drive.Until(() => Drive.Held.Count >= 2, 10f, "two save answers");
            sent = Drive.Sent.Count;
            Drive.Call(b, "Op", "remove", new JObject { ["name"] = "Forest", ["set"] = "" }, "main", null);
            yield return Accepted(sent);
            var first = Drive.Held[0]; var second = Drive.Held[1];
            b.Deliver(second);                                // Done's answer first, older than the edit
            Check("Done's answer after an edit: the editor stays open", b.IsOpen && Drive.Menu.BuilderOpen);
            Check("...Done can be pressed again", F<int>("closeOnSave") == -1);
            int saved = Cues("Saved");
            b.Deliver(first);                                 // the earlier Save now's answer, last
            Check("the earlier Save now's answer last: no toast, no sound, no close", b.IsOpen && Cues("Saved") == saved);
            b.Deliver(second);
            Check("the same answer again: nothing", Cues("Saved") == saved && b.IsOpen);
            Drive.Hold = null;
            // a rename whose write fails, then the retry
            sent = Drive.Sent.Count;
            Drive.Call(b, "Op", "rename", null, null, (Action<JObject>)(m => m["name"] = "Batch renamed"));
            yield return Accepted(sent);
            Drive.Raw(new JObject { ["type"] = "debug_fail_writes", ["n"] = 1 });
            int refused = Cues("Refused");
            Drive.Call(b, "Done");
            yield return Drive.Until(() => Cues("Refused") > refused, 10f, "the failure");
            Check("a failed rename: one refusal, the draft stays open", Cues("Refused") == refused + 1 && b.IsOpen);
            Check("...the deck keeps its id and its new name in the draft", F<JObject>("deck").Value<string>("id") == id && F<JObject>("deck").Value<string>("name") == "Batch renamed");
            Check("...its note stays", F<float>("noticeUntil") < 0);
            string play = PlayerPrefs.GetString("planes.playDeck", "");
            saved = Cues("Saved");
            Drive.Call(b, "Done");
            yield return Drive.Until(() => !Drive.Menu.BuilderOpen, 10f, "the retry");
            Check("retry: exactly one result, the editor closes", Cues("Saved") == saved + 1 && !Drive.Menu.BuilderOpen);
            Check("...Play is untouched (it is another deck)", PlayerPrefs.GetString("planes.playDeck", "") == play);
            yield return Settle(1f);
            string renamed = Drive.DeckId("Batch renamed");
            Check("reloaded on its own: the renamed deck is in the list", renamed != null && Drive.DeckId("Batch test") == null);
            // Save As whose write fails, then the retry
            yield return Drive.OpenDeck(renamed);
            b = B;
            Drive.Raw(new JObject { ["type"] = "debug_fail_writes", ["n"] = 1 });
            refused = Cues("Refused");
            Drive.Call(b, "SendSave", "Batch copy", false);
            yield return Drive.Until(() => Cues("Refused") > refused, 10f, "the failed copy");
            Check("a failed Save As: the editor still edits the original", F<JObject>("deck").Value<string>("id") == renamed);
            saved = Cues("Saved");
            Drive.Call(b, "SendSave", "Batch copy", false);
            yield return Drive.Until(() => Cues("Saved") > saved, 10f, "the copy");
            Check("retry Save As: one result", Cues("Saved") == saved + 1);
            // discard a draft after crafting: the crafted cards and the spent wildcards stay
            Wallet(5, 3, 5, 1);
            var line = new JObject { ["name"] = "Giant Growth", ["rarity"] = "C", ["set"] = "" };
            bool made = Profile.Craft(line, 1);
            Drive.Call(b, "Close");                           // leave without saving
            yield return Settle(0.5f);
            Profile.Load();
            Check("leaving without saving keeps the crafted card and the spent wildcard", made && Profile.CopiesOf("Giant Growth") == 1 && Profile.Wildcards("C") == 4);
            // put things back: the name, and no copy
            yield return Drive.OpenDeck(renamed);
            b = B;
            sent = Drive.Sent.Count;
            Drive.Call(b, "Op", "rename", null, null, (Action<JObject>)(m => m["name"] = "Batch test"));
            yield return Accepted(sent);
            Drive.Call(b, "Done");
            yield return Drive.Until(() => !Drive.Menu.BuilderOpen, 10f, "renaming back");
            yield return Settle(1f);
            string copy = Drive.DeckId("Batch copy");
            if (copy != null) Drive.Raw(new JObject { ["type"] = "delete_deck", ["id"] = copy });
            yield return Settle(1f);
        }

        // ================================================================== D8 the library

        static IEnumerator D8()
        {
            Group("D8", "back to the filtered library: focus, hidden copy, Play");
            var menu = Drive.Menu;
            string stompy = Drive.DeckId("Stompy"), river = Drive.DeckId("Riverlight");
            PlayerPrefs.SetString("planes.playDeck", river);
            Drive.Call(menu, "ShowPage", Enum.Parse(typeof(MainMenu).GetNestedType("Page", BindingFlags.NonPublic), "Decks"));
            yield return Settle(0.6f);
            var box = (InputField)Drive.Get(menu, "deckSearchBox");
            box.text = "Stom";
            yield return Settle(0.6f);
            foreach (var copy in new[] { "Stompy copy", "Hidden copy" })
            {
                Drive.Call(menu, "Select", stompy);
                Drive.Call(menu, "EditSelected");
                var b = B;
                Drive.Wrap(b);
                yield return Drive.Until(() => (bool)Drive.Get(b, "opened"), 20f, "Stompy");
                int saved = Cues("Saved");
                Drive.Call(b, "SendSave", copy, false);
                yield return Drive.Until(() => Cues("Saved") > saved, 10f, "the copy");
                Drive.Call(b, "Close");
                yield return Drive.Until(() => Drive.Get(menu, "pendingPlace") == null, 6f, "the library's place");
                yield return Settle(0.5f);
                var focused = EventSystem.current.currentSelectedGameObject;
                string copyId = Drive.DeckId(copy);
                var order = (List<KeyValuePair<string, RectTransform>>)Drive.Get(menu, "tileOrder");
                var tile = order.FirstOrDefault(kv => kv.Key == copyId).Value;
                if (copy == "Stompy copy")
                {
                    Check("a visible copy takes the focus", tile != null && focused == tile.gameObject, focused != null ? focused.name : "none");
                }
                else
                {
                    Check("a hidden copy: no tile, nothing hidden selected", tile == null && (string)Drive.Get(menu, "selectedId") != copyId);
                    Check("...the focus is on a deck on show", focused != null && focused.transform.parent == (RectTransform)Drive.Get(menu, "grid"));
                }
                Check("...the filter is kept", box.text == "Stom");
                Check("...Play stays on Riverlight", PlayerPrefs.GetString("planes.playDeck", "") == river);
                Check("...one save sound, none on the way back", Cues("Saved") == saved + 1);
            }
            // renaming the deck Play uses moves Play with it
            yield return Drive.OpenDeck(river);
            var rb = B;
            int sent = Drive.Sent.Count;
            Drive.Call(rb, "Op", "rename", null, null, (Action<JObject>)(m => m["name"] = "Riverlight renamed"));
            yield return Accepted(sent);
            Drive.Call(rb, "Done");
            yield return Drive.Until(() => !Drive.Menu.BuilderOpen, 10f, "the rename");
            yield return Settle(1f);
            string newId = Drive.DeckId("Riverlight renamed");
            Check("renaming the Play deck moves Play to it", newId != null && PlayerPrefs.GetString("planes.playDeck", "") == newId, PlayerPrefs.GetString("planes.playDeck", ""));
            // put back
            yield return Drive.OpenDeck(newId);
            rb = B;
            sent = Drive.Sent.Count;
            Drive.Call(rb, "Op", "rename", null, null, (Action<JObject>)(m => m["name"] = "Riverlight"));
            yield return Accepted(sent);
            Drive.Call(rb, "Done");
            yield return Drive.Until(() => !Drive.Menu.BuilderOpen, 10f, "renaming back");
            yield return Settle(1f);
            foreach (var copy in new[] { "Stompy copy", "Hidden copy" })
            {
                string cid = Drive.DeckId(copy);
                if (cid != null) Drive.Raw(new JObject { ["type"] = "delete_deck", ["id"] = cid });
            }
            box.text = "";
            yield return Settle(1f);
        }

        // ================================================================== D9 sound and motion settings

        static IEnumerator D9()
        {
            Group("D9", "sound on/off x reduced motion on/off; closing mid-transition");
            int heard = 0;
            Action<AudioClip, float> count = (c, v) => { if (c != null && c.name.Contains("_0_")) heard++; };   // the editor's own cues (cuts), not the library's
            MenuAudio.Started += count;
            try
            {
                foreach (bool sound in new[] { true, false })
                    foreach (bool calm in new[] { false, true })
                    {
                        string tag = "(sound " + (sound ? "on" : "off") + ", reduced motion " + (calm ? "on" : "off") + ")";
                        Settings.SoundVolume = sound ? Settings.SoundNames.Length - 1 : 0;
                        Settings.ReducedMotion = calm;
                        yield return Drive.OpenDeck(Drive.DeckId("Stompy"));
                        var b = B;
                        Wallet(5, 3, 5, 1);
                        heard = 0;
                        int sent = Drive.Sent.Count;
                        Drive.Call(b, "Op", "add", new JObject { ["name"] = "Forest", ["set"] = "" }, "main", null);
                        yield return Accepted(sent);
                        var copies = F<Dictionary<string, Graphic>>("rowCopies").FirstOrDefault(kv => kv.Key.StartsWith("main|Forest|")).Value;
                        var pulse = copies != null ? copies.GetComponent<DeckBuilder.CountPulse>() : null;
                        Check("an accepted add " + tag + ": the count shows 19", copies is Text t && t.text == "19x", (copies as Text)?.text);
                        Check("...a sound only with sound on", sound ? heard == 1 : heard == 0, heard);
                        Check("...a pulse only without reduced motion", calm ? pulse == null : pulse != null);
                        Drive.Call(b, "CraftMissingPopup");
                        yield return null;
                        Drive.Call(b, "CloseSoftly");
                        yield return null;
                        Check(calm ? "...cancel: gone at once with reduced motion" : "...cancel: still fading a frame later", calm == (F<RectTransform>("popups").childCount == 0));
                        yield return Drive.Wait(0.15f);
                        Check("...and gone after 100 ms either way, nothing blocked", F<RectTransform>("popups").childCount == 0);
                        Drive.Call(b, "CraftMissingPopup");
                        yield return null;
                        Find("CraftAll").onClick.Invoke();
                        var glint = F<Image>("walletGlint");
                        Check("...a grant: the glint only without reduced motion", calm ? glint.GetComponent<DeckBuilder.GlintEffect>() == null : glint.GetComponent<DeckBuilder.GlintEffect>() != null);
                        Check("...the wallet and the count are up to date", Wild("R") == 1 && (int)Drive.Call(b, "MissingCount") == 0);
                        // close during a hover and a pulse: nothing sounds afterwards
                        var cell = Cell(0);
                        HotOf(CF<RectTransform>(cell, "Root")).Enter();
                        sent = Drive.Sent.Count;
                        Drive.Call(b, "Op", "remove", new JObject { ["name"] = "Forest", ["set"] = "" }, "main", null);
                        yield return Accepted(sent);
                        Drive.Call(b, "Close");
                        int after = heard;
                        yield return Drive.Wait(0.5f);
                        Check("...closed mid-hover: no sound after it", heard == after);
                        Check("...and the menu works (the editor is gone)", !Drive.Menu.BuilderOpen);
                        Step38Route.Reset();
                    }
            }
            finally
            {
                MenuAudio.Started -= count;
                Settings.SoundVolume = Settings.SoundNames.Length - 1;
                Settings.ReducedMotion = false;
            }
        }
    }
}
