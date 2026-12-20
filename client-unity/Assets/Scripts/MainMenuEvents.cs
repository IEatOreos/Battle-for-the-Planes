// Battle for the Planes - the events opened from the Play menu's Events tab: Quick Draft, Sealed and Cube Draft
// (the limited events) and the Planeswalker Gauntlet.
//
// A limited event's window (the lobby) shows the event, its entry and prizes, and the run in progress: the record
// (wins as gems, losses as marks), the deck, the next opponent, and the next step (Continue Draft, Build Deck,
// Play, Claim Prizes). The draft and the deck building are full-screen views (MainMenuEventViews.cs). The engine
// keeps each run (LimitedEvents.java); the profile keeps the coins, the cards and the prizes (Meta/ProfileEvents.cs).
//
// The Gauntlet's window takes one of your decks through the six AI difficulties in order: each win moves you up a
// stage and pays coins, one loss ends the run, and beating Master pays the finish prizes.
//
// After an event game the result screen leads back to the event's window (PlanesApp, EventGame).
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Planes
{
    /// <summary>The event the game being played belongs to (set from "game_starting", read at the result).</summary>
    public static class EventGame
    {
        /// <summary>A limited run's id and the game's number in it (its wins + losses when it started).</summary>
        public static string RunId;
        public static int Game = -1;
        /// <summary>The next game started is a Gauntlet game (set by the Gauntlet's Play, kept by "game_starting").</summary>
        public static bool GauntletPending, Gauntlet;
        /// <summary>Where the result screen goes back to: "limited:&lt;event id&gt;", "gauntlet", or null (the menu).</summary>
        public static string ReturnTo;

        public static void Clear() { RunId = null; Game = -1; Gauntlet = false; }
    }

    public partial class MainMenu
    {
        const string PrefEventSet = "planes.event.set.";
        static readonly string[] SpecialEvents = { "quick-draft", "sealed", "cube", "gauntlet" };

        static bool IsLimitedEvent(string id) { return id == "quick-draft" || id == "sealed" || id == "cube"; }

        JObject limitedOptions;
        List<JObject> limitedRuns;
        /// <summary>The run open in the lobby or a full-screen view (with its pack, pool and deck).</summary>
        JObject eventRun;
        string eventId;             // the catalog event open now (quick-draft, sealed, cube, gauntlet)
        bool eventOpen, eventCreating, eventRetireArmed;
        RectTransform eventWin;
        Text eventStatus;

        // ------------------------------------------------------------------ engine messages

        bool OnEventMessage(JObject msg)
        {
            switch (msg.Value<string>("type"))
            {
                case "limited_options":
                    limitedOptions = msg;
                    RefreshEventWindow();
                    return true;
                case "limited_list":
                    limitedRuns = (msg["events"] as JArray ?? new JArray()).OfType<JObject>().ToList();
                    // an entry paid that the engine never answered (the game closed first): the coins come back
                    if (Profile.Data.EventEntryPending > 0 && !eventCreating) Profile.RefundEntry();
                    RefreshEventWindow();
                    if (bladeOpen && bladeRoot != null && bladeTab == "events" && IsLimitedEvent(bladeEvent)) BuildPlayBlade();
                    return true;
                case "limited":
                {
                    var run = msg["event"] as JObject;
                    if (run == null) return true;
                    if (eventCreating) { eventCreating = false; Profile.EntryUsed(); }
                    NoteRun(run);
                    GiveRunCards(run);
                    bool sameRun = eventRun != null && eventRun.Value<string>("id") == run.Value<string>("id");
                    string before = sameRun ? eventRun.Value<string>("stage") : null;
                    eventRun = run;
                    if (draftView != null && run.Value<string>("stage") == "draft") { BuildDraftView(); return true; }
                    if (draftView != null && before == "draft") { CloseEventViews(); OpenBuildView(); return true; }
                    if (buildView != null) { OnBuildSaved(run); return true; }
                    RefreshEventWindow();
                    return true;
                }
                case "limited_error":
                {
                    if (eventCreating)
                    {
                        eventCreating = false;
                        int back = Profile.RefundEntry();
                        if (back > 0) toast("Your " + back.ToString("N0") + " coins are back.", Theme.TextDim);
                    }
                    toast(msg.Value<string>("message") ?? "The event couldn't do that.", Theme.Danger);
                    draftBusy = false;
                    RefreshEventWindow();
                    return true;
                }
                case "limited_dropped":
                {
                    string id = msg.Value<string>("id");
                    if (limitedRuns != null) limitedRuns.RemoveAll(r => r.Value<string>("id") == id);
                    if (eventRun != null && eventRun.Value<string>("id") == id) eventRun = null;
                    RefreshEventWindow();
                    return true;
                }
            }
            return false;
        }

        void NoteRun(JObject run)
        {
            if (limitedRuns == null) limitedRuns = new List<JObject>();
            string id = run.Value<string>("id");
            int i = limitedRuns.FindIndex(r => r.Value<string>("id") == id);
            if (i >= 0) limitedRuns[i] = run;
            else limitedRuns.Insert(0, run);
        }

        /// <summary>The cards of a run whose draft is over (or whose packs are open) join the collection, once.</summary>
        void GiveRunCards(JObject run)
        {
            if (run.Value<string>("stage") == "draft") return;
            var pool = run["pool"] as JArray;
            string id = run.Value<string>("id");
            if (pool == null || Profile.Data.EventCardsGiven.Contains(id)) return;
            var ev = Profile.LimitedEventOfKind(run.Value<string>("kind"));
            int n = Profile.GiveEventCards(id, ev, pool);
            if (n > 0) toast(n + " cards from " + (ev != null ? ev.Value<string>("title") : "the event") + " joined your collection.", Theme.Aether);
        }

        /// <summary>The run of an event that is still going (not claimed), from the engine's list.</summary>
        JObject LiveRun(string eventIdOf)
        {
            var ev = Profile.LimitedEvent(eventIdOf);
            if (ev == null || limitedRuns == null) return null;
            string kind = ev.Value<string>("kind");
            return limitedRuns.FirstOrDefault(r => r.Value<string>("kind") == kind && r.Value<string>("stage") != "done"
                                                   && !Profile.PrizesPaid(r.Value<string>("id")));
        }

        static bool RunOver(JObject run, JObject ev)
        {
            if (run == null) return false;
            return run.Value<string>("stage") == "done" || (run.Value<int?>("wins") ?? 0) >= Profile.MaxWins(ev)
                   || (run.Value<int?>("losses") ?? 0) >= Profile.MaxLosses(ev);
        }

        /// <summary>An event's title from the catalog (the Gauntlet's too).</summary>
        static string EventTitle(string id)
        {
            if (id == "gauntlet") return Profile.GauntletDef.Value<string>("title") ?? "Planeswalker Gauntlet";
            var ev = Profile.LimitedEvent(id);
            return ev != null ? ev.Value<string>("title") : id;
        }

        /// <summary>The Play menu's deck area for a limited event: what it is, what it costs and pays, and the run.</summary>
        void BladeEventInfo(RectTransform list, string id)
        {
            var ev = Profile.LimitedEvent(id);
            if (ev == null) return;
            var run = LiveRun(id);
            string text = ev.Value<string>("about") + "\n\n"
                + (run != null ? "Your run: " + run.Value<string>("name") + "  ·  " + (run.Value<int?>("wins") ?? 0) + " wins, " + (run.Value<int?>("losses") ?? 0) + " losses.  PLAY opens it."
                               : "Entry: " + Profile.EntryOf(ev).ToString("N0") + " coins (you have " + Profile.Data.Coins.ToString("N0") + ").  "
                                 + "Prizes: up to " + string.Join(", ", Profile.PrizesFor(ev, Profile.MaxWins(ev), null).OfType<JObject>().Select(PrizeShort).ToArray())
                                 + " for " + Profile.MaxWins(ev) + " wins.  PLAY opens the event.");
            var card = MenuKit.RoundPanel("EventInfoCard", list, new Color32(8, 11, 24, 230));
            card.raycastTarget = false;
            card.rectTransform.PlaceTop(0, 10, 1340, 170);
            var t = UIKit.Label("EventInfo", card.transform, text, 22, Theme.Text, TextAnchor.UpperLeft);
            t.raycastTarget = false;
            t.rectTransform.Fill(28);
        }

        // ------------------------------------------------------------------ opening

        /// <summary>Opens an event's window (from the Play menu's PLAY, or back from a game).</summary>
        void OpenEvent(string id)
        {
            if (decks == null || StartingGame) return;
            if (id == "gauntlet") { OpenGauntlet(bladeDeck); return; }
            bladeOpen = false;
            ClearOverlay();
            if (tip != null) tip.Hide();
            if (backdrop != null) backdrop.Show("battle", 0.30f);
            MenuUnderSetup(false);
            eventId = id;
            eventRun = null;
            eventRetireArmed = false;
            eventOpen = true;
            MenuKit.Veil(overlay, CloseOverlay, 0.66f);
            eventWin = MenuKit.Window("EventLobby", overlay);
            eventWin.Place(0, 0, 1240, 860);
            MenuKit.FadeIn(eventWin, 0.18f, 10f);
            send(new { type = "limited_options" });
            send(new { type = "limited_list" });
            BuildEventLobby();
        }

        /// <summary>Back from an event game: the event's window again ("limited:&lt;id&gt;" or "gauntlet").</summary>
        public void ReopenEvent(string where)
        {
            if (string.IsNullOrEmpty(where) || pageHolder == null) return;
            setupFromBlade = false;
            if (where == "gauntlet") OpenGauntlet(Profile.GauntletLive != null ? Profile.GauntletLive.Deck : PlayDeckId);
            else if (where.StartsWith("limited:")) OpenEvent(where.Substring(8));
        }

        void RefreshEventWindow()
        {
            if (!eventOpen || eventWin == null || draftView != null || buildView != null) return;
            if (eventId == "gauntlet") BuildGauntlet();
            else BuildEventLobby();
        }

        /// <summary>The window lost its start (the engine refused it): Play comes back.</summary>
        void EventStartFailed()
        {
            EventGame.GauntletPending = false;
            if (eventOpen) RefreshEventWindow();
        }

        // ------------------------------------------------------------------ the lobby

        void BuildEventLobby()
        {
            if (eventWin == null) return;
            UIKit.Clear(eventWin);
            var ev = Profile.LimitedEvent(eventId);
            if (ev == null) { CloseOverlay(); return; }
            string kind = ev.Value<string>("kind");
            var live = LiveRun(eventId);
            if (live != null && (eventRun == null || eventRun.Value<string>("id") != live.Value<string>("id")))
            {
                eventRun = live;
                send(new { type = "limited_get", id = live.Value<string>("id") });   // its pack, pool and deck
            }
            else if (live == null && eventRun != null && Profile.PrizesPaid(eventRun.Value<string>("id"))) eventRun = null;
            var run = eventRun;

            MenuKit.Heading(eventWin, ev.Value<string>("title"), -560, 382, 800, 42);
            var close = MenuKit.Btn("Close", eventWin, "Close", CloseOverlay, 18);
            close.GetComponent<RectTransform>().Place(520, 382, 120, 44);
            var about = UIKit.Label("About", eventWin, ev.Value<string>("about"), 18, Theme.TextDim, TextAnchor.UpperLeft);
            about.rectTransform.Place(0, 312, 1140, 70);
            MenuKit.Divider(eventWin, 0, 268, 1140);

            if (run == null) BuildEventEntry(ev, kind);
            else BuildEventRun(ev, run);

            // the prizes, by wins, with the run's place marked
            int wins = run != null ? run.Value<int?>("wins") ?? 0 : -1;
            string set = run != null ? run.Value<string>("source") : EventSet(kind);
            BuildPrizeRow(eventWin, ev, wins, kind == "cube" ? null : set, -250);

            eventStatus = UIKit.Label("EventStatus", eventWin, "", 18, Theme.Aether, TextAnchor.MiddleCenter);
            eventStatus.rectTransform.Place(0, -390, 1100, 28);
        }

        /// <summary>No run yet: the set (or this week's cube), the entry, and Enter.</summary>
        void BuildEventEntry(JObject ev, string kind)
        {
            if (kind == "cube")
            {
                string cube = limitedOptions != null ? limitedOptions.Value<string>("weeklyCube") : null;
                MenuKit.RowLabel(eventWin, "This week's cube", "A new cube every Monday", -560, 200, 420);
                var name = UIKit.Label("Cube", eventWin, cube ?? "Asking the engine...", 26, Theme.Brass, TextAnchor.MiddleLeft, FontStyle.Bold);
                name.rectTransform.Place(170, 200, 760, 50);
            }
            else
            {
                var sets = EventSets();
                string code = EventSet(kind);
                var setObj = sets.FirstOrDefault(s => s.Value<string>("code") == code);
                MenuKit.RowLabel(eventWin, "Set", kind == "draft" ? "Three packs of it to draft" : "Six packs of it to open", -560, 200, 420);
                var prev = MenuKit.Btn("PrevSet", eventWin, "<", () => StepEventSet(kind, -1), 24);
                prev.GetComponent<RectTransform>().Place(-90, 200, 56, 52);
                var label = UIKit.Label("SetName", eventWin, setObj != null ? setObj.Value<string>("name") + "  <size=16><color=#A0A2C0>" + code + "</color></size>"
                                                         : sets.Count == 0 ? "Asking the engine..." : code, 24, Theme.Brass, TextAnchor.MiddleCenter, FontStyle.Bold);
                label.supportRichText = true;
                label.rectTransform.Place(200, 200, 500, 52);
                var next = MenuKit.Btn("NextSet", eventWin, ">", () => StepEventSet(kind, 1), 24);
                next.GetComponent<RectTransform>().Place(490, 200, 56, 52);
                prev.interactable = next.interactable = sets.Count > 1;
            }

            int entry = Profile.EntryOf(ev);
            MenuKit.RowLabel(eventWin, "Entry", "You have " + Profile.Data.Coins.ToString("N0") + " coins", -560, 120, 420);
            var cost = UIKit.Label("Entry", eventWin, entry.ToString("N0") + " coins", 26, Theme.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            cost.rectTransform.Place(170, 120, 760, 50);
            MenuKit.RowLabel(eventWin, "Format", null, -560, 50, 420);
            var fmt = UIKit.Label("Format", eventWin, "40-card decks  ·  best of one  ·  until " + Profile.MaxWins(ev) + " wins or " + Profile.MaxLosses(ev) + " losses"
                + (ev.Value<bool?>("keepCards") == false ? "  ·  cards stay in the event" : "  ·  you keep the cards"), 20, Theme.Text, TextAnchor.MiddleLeft);
            fmt.rectTransform.Place(170, 50, 760, 50);

            bool canPay = Profile.Data.Coins >= entry;
            bool ready = kind == "cube" ? limitedOptions != null && limitedOptions.Value<string>("weeklyCube") != null : EventSets().Count > 0;
            var enter = MenuKit.Btn("Enter", eventWin, eventCreating ? "Opening..." : "Enter  ·  " + entry.ToString("N0") + " coins", EnterEvent, 26, MenuKit.Teal, true);
            enter.GetComponent<RectTransform>().Place(0, -60, 460, 76);
            enter.interactable = canPay && ready && !eventCreating;
            if (!canPay)
            {
                var why = UIKit.Label("NotEnough", eventWin, "You need " + (entry - Profile.Data.Coins).ToString("N0") + " more coins. Wins, quests and Mastery earn them.", 18, Theme.Ember);
                why.rectTransform.Place(0, -124, 1000, 30);
            }
        }

        List<JObject> EventSets()
        {
            return limitedOptions == null ? new List<JObject>() : (limitedOptions["sets"] as JArray ?? new JArray()).OfType<JObject>().ToList();
        }

        /// <summary>The set chosen for an event kind (kept), else the newest one.</summary>
        string EventSet(string kind)
        {
            var sets = EventSets();
            string saved = PlayerPrefs.GetString(PrefEventSet + kind, "");
            if (sets.Any(s => s.Value<string>("code") == saved)) return saved;
            return sets.Count > 0 ? sets[0].Value<string>("code") : saved;
        }

        void StepEventSet(string kind, int step)
        {
            var sets = EventSets();
            if (sets.Count == 0) return;
            int i = Math.Max(0, sets.FindIndex(s => s.Value<string>("code") == EventSet(kind)));
            i = (i + step + sets.Count) % sets.Count;
            PlayerPrefs.SetString(PrefEventSet + kind, sets[i].Value<string>("code"));
            PlayerPrefs.Save();
            BuildEventLobby();
        }

        void EnterEvent()
        {
            var ev = Profile.LimitedEvent(eventId);
            if (ev == null || eventCreating) return;
            if (LiveRun(eventId) != null) { BuildEventLobby(); return; }
            if (!Profile.PayEntry(ev)) { toast("Not enough coins for the entry.", Theme.Ember); return; }
            string kind = ev.Value<string>("kind");
            eventCreating = true;
            eventRun = null;
            // the other seven seats are players (the same player-like bots as Ranked): their names go to the engine
            string[] players = RankedBots.FindOpponents(Ranked.Constructed, 7).Select(b => b.Name).ToArray();
            if (kind == "cube") send(new { type = "limited_new", kind, cube = limitedOptions != null ? limitedOptions.Value<string>("weeklyCube") : null, players });
            else send(new { type = "limited_new", kind, set = EventSet(kind), players });
            BattleAudio.Play("Entry/QueueStart", BattleAudio.Ui);
            BuildEventLobby();
        }

        /// <summary>A run in progress: its record, its deck, and what comes next.</summary>
        void BuildEventRun(JObject ev, JObject run)
        {
            int wins = run.Value<int?>("wins") ?? 0, losses = run.Value<int?>("losses") ?? 0;
            int maxW = Profile.MaxWins(ev), maxL = Profile.MaxLosses(ev);
            string stage = run.Value<string>("stage");
            bool over = RunOver(run, ev);

            var name = UIKit.Label("RunName", eventWin, run.Value<string>("name"), 24, Theme.Brass, TextAnchor.MiddleLeft, FontStyle.Bold);
            name.rectTransform.Place(-10, 222, 1120, 36);
            BuildRecord(eventWin, wins, losses, maxW, maxL, 160);

            string line;
            if (over) line = wins >= maxW ? "A perfect run: " + wins + " wins!" : "The run is over: " + wins + (wins == 1 ? " win" : " wins") + ", " + losses + (losses == 1 ? " loss" : " losses") + ".";
            else if (stage == "draft") line = "Drafting: pack " + run.Value<int?>("round") + ", pick " + run.Value<int?>("pick") + " of " + run.Value<int?>("picksPerRound") + ".";
            else
            {
                string problem = run.Value<string>("deckProblem");
                int size = run.Value<int?>("deckSize") ?? 0;
                var opp = run["nextOpponent"] as JObject;
                line = (problem != null ? problem : "Your deck: " + size + " cards, ready.")
                       + (opp != null ? "     Next: " + opp.Value<string>("name") + ColorWords(opp.Value<string>("colors")) : "");
            }
            var status = UIKit.Label("RunLine", eventWin, line, 21, Theme.Text, TextAnchor.MiddleCenter);
            status.rectTransform.Place(0, 92, 1120, 34);

            // the buttons: the next step big, the rest beside it
            if (over)
            {
                var claim = MenuKit.Btn("Claim", eventWin, "Claim Prizes", () => ClaimRun(ev, run), 26, MenuKit.Teal, true);
                claim.GetComponent<RectTransform>().Place(0, -40, 420, 76);
                return;
            }
            if (stage == "draft")
            {
                var go = MenuKit.Btn("ContinueDraft", eventWin, run["pack"] != null ? "Continue Draft" : "Loading...", OpenDraftView, 26, MenuKit.Teal, true);
                go.GetComponent<RectTransform>().Place(0, -40, 420, 76);
                go.interactable = run["pack"] != null;
            }
            else
            {
                var build = MenuKit.Btn("BuildDeck", eventWin, "Build Deck", OpenBuildView, 22);
                build.GetComponent<RectTransform>().Place(-250, -40, 300, 66);
                build.interactable = run["pool"] != null;
                bool ready = run.Value<string>("deckProblem") == null && run["pool"] != null;
                var play = MenuKit.Btn("PlayEvent", eventWin, StartingGame ? "Shuffling up..." : "Play", PlayEventGame, 28, MenuKit.Teal, true);
                play.GetComponent<RectTransform>().Place(150, -40, 380, 76);
                play.interactable = ready && !StartingGame;
            }
            var retire = MenuKit.Btn("Retire", eventWin, eventRetireArmed ? "Retire now? Press again" : "Retire", () =>
            {
                if (!eventRetireArmed) { eventRetireArmed = true; BuildEventLobby(); return; }
                eventRetireArmed = false;
                send(new { type = "limited_finish", id = run.Value<string>("id") });
            }, 17, eventRetireArmed ? Theme.Danger : (Color?)null);
            retire.GetComponent<RectTransform>().Place(470, -40, 190, 50);
        }

        static string ColorWords(string colors)
        {
            if (string.IsNullOrEmpty(colors)) return "";
            var names = new Dictionary<char, string> { { 'W', "white" }, { 'U', "blue" }, { 'B', "black" }, { 'R', "red" }, { 'G', "green" } };
            return " (" + string.Join("-", colors.Where(names.ContainsKey).Select(c => names[c]).ToArray()) + ")";
        }

        /// <summary>The record: a gem for each win to get, a mark for each loss allowed.</summary>
        void BuildRecord(Transform parent, int wins, int losses, int maxW, int maxL, float y)
        {
            float gap = 58f, total = maxW * gap + 40 + maxL * gap;
            float x = -total / 2 + gap / 2;
            for (int i = 0; i < maxW; i++, x += gap)
            {
                bool on = i < wins;
                var gem = UIKit.Panel("Win" + i, parent, on ? Theme.Brass : new Color(1, 1, 1, 0.16f), Theme.Round);
                gem.raycastTarget = false;
                gem.rectTransform.Place(x, y, 40, 40);
                if (on) { var glow = MenuKit.Halo(gem.transform, Theme.Brass, 10); glow.gameObject.SetActive(true); }
                var n = UIKit.Label("N", gem.transform, (i + 1).ToString(), 16, on ? new Color32(40, 26, 8, 255) : Theme.TextDim, TextAnchor.MiddleCenter, FontStyle.Bold);
                n.rectTransform.Fill();
            }
            x += 40;
            for (int i = 0; i < maxL; i++, x += gap)
            {
                bool on = i < losses;
                var mark = UIKit.Panel("Loss" + i, parent, on ? Theme.Danger : new Color(1, 1, 1, 0.10f), Theme.Round);
                mark.raycastTarget = false;
                mark.rectTransform.Place(x, y, 34, 34);
                var t = UIKit.Label("X", mark.transform, on ? "X" : "", 18, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
                t.rectTransform.Fill();
            }
        }

        /// <summary>What each number of wins pays, in a row of eight small columns.</summary>
        void BuildPrizeRow(Transform parent, JObject ev, int wins, string set, float y)
        {
            var title = UIKit.Label("PrizesTitle", parent, "PRIZES", 16, MetaUI.Gold, TextAnchor.MiddleLeft, FontStyle.Bold);
            title.rectTransform.Place(-10, y + 76, 1120, 24);
            int maxW = Profile.MaxWins(ev);
            float w = 1120f / (maxW + 1);
            for (int i = 0; i <= maxW; i++)
            {
                bool here = i == wins;
                var cell = UIKit.Panel("Prize" + i, parent, here ? new Color32(70, 58, 22, 235) : new Color32(16, 19, 42, 220), MenuKit.Rounded);
                cell.type = Image.Type.Sliced;
                cell.raycastTarget = false;
                cell.rectTransform.Place(-560 + w / 2 + i * w, y, w - 8, 116);
                var head = UIKit.Label("Wins", cell.transform, i + (i == 1 ? " win" : " wins"), 17, here ? Theme.Brass : Theme.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
                head.rectTransform.Place(0, 36, w - 12, 26);
                var prizes = Profile.PrizesFor(ev, i, set);
                var lines = prizes.OfType<JObject>().Select(PrizeShort).ToArray();
                var t = UIKit.Label("Pays", cell.transform, lines.Length == 0 ? "-" : string.Join("\n", lines), 16, Theme.TextDim, TextAnchor.UpperCenter);
                t.rectTransform.Place(0, -14, w - 12, 64);
            }
        }

        static string PrizeShort(JObject r)
        {
            int n = r.Value<int?>("n") ?? 1;
            switch (r.Value<string>("kind"))
            {
                case "coins": return n.ToString("N0") + " coins";
                case "pack": return n + (n == 1 ? " pack" : " packs");
                default: return Catalog.Describe(r);
            }
        }

        void ClaimRun(JObject ev, JObject run)
        {
            string id = run.Value<string>("id");
            int wins = run.Value<int?>("wins") ?? 0;
            var lines = Profile.PayPrizes(id, ev, wins, run.Value<string>("kind") == "cube" ? null : run.Value<string>("source"));
            if (lines.Count > 0)
            {
                toast("Prizes: " + string.Join(", ", lines.ToArray()), Theme.Brass);
                BattleAudio.Play("Result/Coins", BattleAudio.Ui);
            }
            send(new { type = "limited_drop", id });      // the record is in the profile's stats; the run's file can go
            eventRun = null;
            if (limitedRuns != null) limitedRuns.RemoveAll(r => r.Value<string>("id") == id);
            BuildEventLobby();
        }

        void PlayEventGame()
        {
            var run = eventRun;
            if (run == null || StartingGame || run.Value<string>("deckProblem") != null) return;
            StartingGame = true;
            EventGame.Clear();
            EventGame.GauntletPending = false;
            EventGame.ReturnTo = "limited:" + eventId;
            if (eventStatus != null) eventStatus.text = "Shuffling up...";
            BattleAudio.Play("Entry/QueueStart", BattleAudio.Ui);
            // the next opponent is one of the event's players: shown like a ranked player (name, rank, border, portrait)
            Ranked.Current = null;
            RankedBots.Match = null;
            var next = run["nextOpponent"] as JObject;
            var bot = next != null ? RankedBots.ByName(next.Value<string>("name")) : null;
            if (bot != null)
            {
                RankedBots.BeginCasual(Ranked.Constructed, new List<RankedBot> { bot });
                AiSetup.GameAvatar = RankedBots.AvatarOf(bot);
                send(new { type = "start_game", limited = run.Value<string>("id"),
                           opponent = new { name = bot.Name, skill = bot.Skill, style = bot.Style, avatar = RankedBots.AvatarOf(bot) } });
            }
            else send(new { type = "start_game", limited = run.Value<string>("id"), opponent = AiSetup.ForStart() });
            BuildEventLobby();
        }

        // ------------------------------------------------------------------ Planeswalker Gauntlet

        static readonly string[] GauntletFoes = { "Wren the Novice", "Tamsin, Apprentice Mage", "Corvan the Adept", "Veteran Garrick", "Mirel, Expert Duelist", "The Master of Planes" };

        string gauntletDeck;

        void OpenGauntlet(string deckId)
        {
            if (decks == null || StartingGame) return;
            bladeOpen = false;
            ClearOverlay();
            if (tip != null) tip.Hide();
            if (backdrop != null) backdrop.Show("battle", 0.30f);
            MenuUnderSetup(false);
            eventId = "gauntlet";
            eventOpen = true;
            gauntletDeck = deckId;
            MenuKit.Veil(overlay, CloseOverlay, 0.66f);
            eventWin = MenuKit.Window("Gauntlet", overlay);
            eventWin.Place(0, 0, 1240, 820);
            MenuKit.FadeIn(eventWin, 0.18f, 10f);
            BuildGauntlet();
        }

        void BuildGauntlet()
        {
            if (eventWin == null) return;
            UIKit.Clear(eventWin);
            var def = Profile.GauntletDef;
            var stages = Profile.GauntletStages;
            var run = Profile.Data.Gauntlet;
            var live = Profile.GauntletLive;
            MenuKit.Heading(eventWin, def.Value<string>("title") ?? "Planeswalker Gauntlet", -560, 362, 800, 42);
            var close = MenuKit.Btn("Close", eventWin, "Close", CloseOverlay, 18);
            close.GetComponent<RectTransform>().Place(520, 362, 120, 44);
            var about = UIKit.Label("About", eventWin, def.Value<string>("about"), 18, Theme.TextDim, TextAnchor.UpperLeft);
            about.rectTransform.Place(0, 292, 1140, 70);
            MenuKit.Divider(eventWin, 0, 248, 1140);

            // the deck: the run's, or the one picked in the Play menu
            string deckId = live != null ? live.Deck : gauntletDeck;
            var deck = Find(deckId);
            if (live == null && (deck == null || !IsMine(deck))) { deckId = PlayDeckId; deck = Find(deckId); }
            gauntletDeck = deckId;
            MenuKit.RowLabel(eventWin, "Your deck", live != null ? "The run's deck" : "Pick another in the Play menu", -560, 196, 420);
            var dn = UIKit.Label("Deck", eventWin, deck != null ? DisplayName(deck.Value<string>("name")) + "  <size=16><color=#A0A2C0>" + Subtitle(deck) + "</color></size>"
                                                     : "No deck of your own yet", 24, Theme.Brass, TextAnchor.MiddleLeft, FontStyle.Bold);
            dn.supportRichText = true;
            dn.rectTransform.Place(170, 196, 760, 50);

            // the six stages
            int reached = run == null ? 0 : run.Stage;
            float w = 1120f / stages.Length;
            for (int i = 0; i < stages.Length; i++)
            {
                bool won = run != null && i < run.Stage;
                bool next = live != null && i == live.Stage;
                bool lostHere = run != null && run.Lost && i == run.Stage;
                var cell = UIKit.Panel("Stage" + i, eventWin, next ? new Color32(30, 70, 72, 240) : won ? new Color32(70, 58, 22, 235) : lostHere ? new Color32(80, 24, 30, 235) : new Color32(16, 19, 42, 220), MenuKit.Rounded);
                cell.type = Image.Type.Sliced;
                cell.raycastTarget = false;
                cell.rectTransform.Place(-560 + w / 2 + i * w, 40, w - 12, 200);
                var n = UIKit.Label("Num", cell.transform, "STAGE " + (i + 1), 15, MetaUI.Gold, TextAnchor.MiddleCenter, FontStyle.Bold);
                n.rectTransform.Place(0, 76, w - 20, 22);
                var lv = UIKit.Label("Level", cell.transform, Profile.GauntletStageName(i), 24, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
                lv.rectTransform.Place(0, 42, w - 20, 34);
                var foe = UIKit.Label("Foe", cell.transform, GauntletFoes[Mathf.Min(i, GauntletFoes.Length - 1)], 15, Theme.TextDim, TextAnchor.MiddleCenter);
                foe.rectTransform.Place(0, 6, w - 20, 40);
                var pay = UIKit.Label("Pays", cell.transform, Profile.GauntletCoins(i).ToString("N0") + " coins", 17, Theme.Text, TextAnchor.MiddleCenter);
                pay.rectTransform.Place(0, -40, w - 20, 26);
                string state = won ? "BEATEN" : next ? "NEXT" : lostHere ? "LOST" : "";
                if (state.Length > 0)
                    MenuKit.Badge(cell.transform, state, won ? Theme.Brass : next ? Theme.Aether : Theme.Danger, new Color32(12, 14, 26, 255), 0, -76, 96);
            }

            string finish = Catalog.Describe(def["finish"] as JArray ?? new JArray());
            var fin = UIKit.Label("Finish", eventWin, "Beat all six: " + finish + ".", 19, Theme.Brass, TextAnchor.MiddleCenter);
            fin.rectTransform.Place(0, -94, 1120, 30);
            var best = UIKit.Label("Best", eventWin, "Best run: " + Profile.Data.GauntletBest + " of " + stages.Length + " stages"
                + (Profile.Data.GauntletWins > 0 ? "   ·   Champion " + Profile.Data.GauntletWins + (Profile.Data.GauntletWins == 1 ? " time" : " times") : ""), 17, Theme.TextDim, TextAnchor.MiddleCenter);
            best.rectTransform.Place(0, -128, 1120, 26);

            if (live != null)
            {
                bool deckOk = deck != null && IsMine(deck) && Missing(deck) == 0;
                var play = MenuKit.Btn("PlayStage", eventWin, StartingGame ? "Shuffling up..." : "Play Stage " + (live.Stage + 1) + ": " + Profile.GauntletStageName(live.Stage),
                                       PlayGauntletGame, 26, MenuKit.Teal, true);
                play.GetComponent<RectTransform>().Place(0, -220, 520, 76);
                play.interactable = deckOk && !StartingGame;
                var quit = MenuKit.Btn("Abandon", eventWin, eventRetireArmed ? "Abandon the run? Press again" : "Abandon run", () =>
                {
                    if (!eventRetireArmed) { eventRetireArmed = true; BuildGauntlet(); return; }
                    eventRetireArmed = false;
                    Profile.EndGauntlet();
                    BuildGauntlet();
                }, 17, eventRetireArmed ? Theme.Danger : (Color?)null);
                quit.GetComponent<RectTransform>().Place(450, -220, 240, 50);
                if (!deckOk)
                {
                    var why = UIKit.Label("DeckGone", eventWin, deck == null ? "The run's deck is gone. Abandon the run to start again with another." : "The run's deck has cards you haven't earned yet.", 18, Theme.Ember);
                    why.rectTransform.Place(0, -284, 1100, 28);
                }
            }
            else
            {
                string head = run == null ? "Start Gauntlet" : "Start Again";
                bool deckOk = deck != null && IsMine(deck) && Missing(deck) == 0;
                var start = MenuKit.Btn("StartGauntlet", eventWin, head, () =>
                {
                    Profile.StartGauntlet(gauntletDeck);
                    BattleAudio.Play("Entry/QueueStart", BattleAudio.Ui);
                    BuildGauntlet();
                }, 26, MenuKit.Teal, true);
                start.GetComponent<RectTransform>().Place(0, -220, 420, 76);
                start.interactable = deckOk;
                if (run != null)
                {
                    var ended = UIKit.Label("Ended", eventWin, run.Lost ? "Your last run ended at stage " + (run.Stage + 1) + ", " + Profile.GauntletStageName(run.Stage) + "."
                                                                        : "Your last run beat every stage!", 19, run.Lost ? Theme.Ember : Theme.Brass);
                    ended.rectTransform.Place(0, -284, 1100, 28);
                }
                else if (!deckOk)
                {
                    var why = UIKit.Label("NoDeck", eventWin, deck == null ? "Build or claim a deck of your own first." : "This deck has cards you haven't earned yet. Pick another in the Play menu.", 18, Theme.Ember);
                    why.rectTransform.Place(0, -284, 1100, 28);
                }
            }
            eventStatus = UIKit.Label("EventStatus", eventWin, "", 18, Theme.Aether, TextAnchor.MiddleCenter);
            eventStatus.rectTransform.Place(0, -352, 1100, 28);
        }

        void PlayGauntletGame()
        {
            var live = Profile.GauntletLive;
            if (live == null || StartingGame) return;
            var deck = Find(live.Deck);
            if (deck == null || !IsMine(deck) || Missing(deck) > 0) return;
            StartingGame = true;
            EventGame.Clear();
            EventGame.GauntletPending = true;
            EventGame.ReturnTo = "gauntlet";
            Ranked.Current = null;
            RankedBots.Match = null;        // the Gauntlet's foes are AIs, and say so
            string skill = Profile.GauntletStages[live.Stage];
            int avatar = AiSetup.AvatarCount > 0 ? (live.Stage * 7 + 3) % AiSetup.AvatarCount : AiSetup.Avatar;
            AiSetup.GameAvatar = avatar;
            if (eventStatus != null) eventStatus.text = "Shuffling up...";
            BattleAudio.Play("Entry/QueueStart", BattleAudio.Ui);
            send(new { type = "start_game", deck = live.Deck, opponentDeck = (string)null,
                       opponent = new { name = GauntletFoes[Mathf.Min(live.Stage, GauntletFoes.Length - 1)], skill, style = "auto", avatar } });
            BuildGauntlet();
        }
    }
}
