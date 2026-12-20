// Battle for the Planes - events in the profile: the limited events (Quick Draft, Sealed, Cube Draft) and the
// Planeswalker Gauntlet. What they cost and pay comes from the catalog (events.limited, events.gauntlet).
//
// A limited run itself (packs, picks, pool, deck, wins and losses) is kept by the engine (LimitedEvents.java), so
// it survives a restart. The profile keeps what is the player's: the coins paid to enter, the cards from a run
// (added to the collection once, when the draft ends or the packs are opened), and the prizes (paid once, when
// the run ends).
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Planes
{
    public static partial class Profile
    {
        // ------------------------------------------------------------------ limited events

        /// <summary>The limited events of the catalog: quick-draft, sealed, cube.</summary>
        public static IEnumerable<JObject> LimitedEvents { get { return Catalog.List("events.limited"); } }

        public static JObject LimitedEvent(string id) { return LimitedEvents.FirstOrDefault(e => e.Value<string>("id") == id); }

        /// <summary>The catalog event of an engine run, by its kind ("draft", "sealed", "cube").</summary>
        public static JObject LimitedEventOfKind(string kind) { return LimitedEvents.FirstOrDefault(e => e.Value<string>("kind") == kind); }

        public static int EntryOf(JObject ev) { return ev == null ? 0 : ev.Value<int?>("entry") ?? 0; }
        public static int MaxWins(JObject ev) { return ev == null ? 7 : ev.Value<int?>("maxWins") ?? 7; }
        public static int MaxLosses(JObject ev) { return ev == null ? 3 : ev.Value<int?>("maxLosses") ?? 3; }

        /// <summary>The prizes for ending a run with this many wins (the packs are of the run's set, if it has one).</summary>
        public static JArray PrizesFor(JObject ev, int wins, string set)
        {
            var all = ev == null ? null : ev["prizes"] as JArray;
            var row = all == null || all.Count == 0 ? new JArray() : all[Mathf.Clamp(wins, 0, all.Count - 1)] as JArray ?? new JArray();
            var copy = new JArray();
            foreach (var r in row.OfType<JObject>())
            {
                var c = (JObject)r.DeepClone();
                if (c.Value<string>("kind") == "pack" && c["set"] == null && !string.IsNullOrEmpty(set) && Data.KnownSets.Contains(set)) c["set"] = set;
                copy.Add(c);
            }
            return copy;
        }

        /// <summary>Takes the entry for a new run. False when there aren't enough coins.</summary>
        public static bool PayEntry(JObject ev)
        {
            int n = EntryOf(ev);
            if (!TrySpend(n)) return false;
            Data.EventEntryPending += n;
            Changes();
            return true;
        }

        /// <summary>The engine made the run: the entry is spent for good.</summary>
        public static void EntryUsed()
        {
            if (Data.EventEntryPending == 0) return;
            Data.EventEntryPending = 0;
            Changes();
        }

        /// <summary>The engine couldn't make the run (or the game closed first): the entry comes back.</summary>
        public static int RefundEntry()
        {
            int n = Data.EventEntryPending;
            if (n <= 0) return 0;
            Data.EventEntryPending = 0;
            Data.Coins += n;
            Changes();
            return n;
        }

        /// <summary>A run's cards join the collection, once (not a cube's). Returns how many were added.</summary>
        public static int GiveEventCards(string runId, JObject ev, JArray pool)
        {
            if (string.IsNullOrEmpty(runId) || pool == null || Data.EventCardsGiven.Contains(runId)) return 0;
            Data.EventCardsGiven.Add(runId);
            int added = 0;
            if (ev == null || ev.Value<bool?>("keepCards") != false)
            {
                var d = Data;
                foreach (var c in pool.OfType<JObject>())
                {
                    string name = c.Value<string>("name"), set = c.Value<string>("set");
                    if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(set) || c.Value<bool?>("basic") == true || IsBasicLand(name)) continue;
                    string key = set + "|" + name;
                    int had;
                    d.Collection.TryGetValue(key, out had);
                    d.Collection[key] = had + 1;
                    Got(name, set, c, true);
                    string rarity = RarityLetter(c.Value<string>("rarity"));
                    if (!string.IsNullOrEmpty(rarity)) d.Rarity[key] = rarity;
                    added++;
                }
                Bump("eventCards", added);
            }
            Evaluate();
            Changes();
            if (added > 0 && CollectionChanged != null) CollectionChanged();
            return added;
        }

        /// <summary>The run is over: its prizes, once. Returns what was given, in words (empty if already paid).</summary>
        public static List<string> PayPrizes(string runId, JObject ev, int wins, string set)
        {
            if (string.IsNullOrEmpty(runId) || Data.EventPrizesPaid.Contains(runId)) return new List<string>();
            Data.EventPrizesPaid.Add(runId);
            Bump("eventsFinished", 1);
            if (wins >= MaxWins(ev)) Bump("eventsPerfect", 1);
            // only the last few hundred ids are worth keeping
            if (Data.EventPrizesPaid.Count > 300) Data.EventPrizesPaid.RemoveRange(0, Data.EventPrizesPaid.Count - 300);
            if (Data.EventCardsGiven.Count > 300) Data.EventCardsGiven.RemoveRange(0, Data.EventCardsGiven.Count - 300);
            return Grant(PrizesFor(ev, wins, set));
        }

        public static bool PrizesPaid(string runId) { return Data.EventPrizesPaid.Contains(runId ?? ""); }


        // ------------------------------------------------------------------ Planeswalker Gauntlet

        public static JObject GauntletDef { get { return Catalog.Data.SelectToken("events.gauntlet") as JObject ?? new JObject(); } }

        public static string[] GauntletStages
        {
            get { var a = GauntletDef["stages"] as JArray; return a != null ? a.Select(x => (string)x).ToArray() : new[] { "novice", "apprentice", "adept", "veteran", "expert", "master" }; }
        }

        public static string GauntletStageName(int i)
        {
            var a = GauntletDef["stageNames"] as JArray;
            if (a != null && i >= 0 && i < a.Count) return (string)a[i];
            var s = GauntletStages;
            return i >= 0 && i < s.Length ? char.ToUpperInvariant(s[i][0]) + s[i].Substring(1) : "";
        }

        public static int GauntletCoins(int stage)
        {
            var a = GauntletDef["stageCoins"] as JArray;
            return a != null && stage >= 0 && stage < a.Count ? (int)a[stage] : 0;
        }

        /// <summary>The run being played, if any (not lost, not finished).</summary>
        public static GauntletRun GauntletLive
        {
            get { var g = Data.Gauntlet; return g != null && !g.Lost && g.Stage < GauntletStages.Length ? g : null; }
        }

        public static void StartGauntlet(string deckId)
        {
            Data.Gauntlet = new GauntletRun { Deck = deckId ?? "" };
            Bump("gauntletRuns", 1);
            Changes();
        }

        public static void EndGauntlet()
        {
            Data.Gauntlet = null;
            Changes();
        }

        /// <summary>A Gauntlet game ended: a win pays the stage's coins and moves on (all six: the finish prizes too);
        /// a loss ends the run. Returns what was earned, in words.</summary>
        public static List<string> GauntletResult(bool won)
        {
            var lines = new List<string>();
            var g = GauntletLive;
            if (g == null) return lines;
            if (!won)
            {
                g.Lost = true;
                g.Paid = true;
                Changes();
                return lines;
            }
            int coins = GauntletCoins(g.Stage);
            g.Stage++;
            Data.GauntletBest = Math.Max(Data.GauntletBest, g.Stage);
            if (coins > 0) lines.AddRange(Grant(new JArray(new JObject { ["kind"] = "coins", ["n"] = coins })));
            if (g.Stage >= GauntletStages.Length && !g.Paid)
            {
                g.Paid = true;
                Data.GauntletWins++;
                Bump("gauntletsWon", 1);
                lines.AddRange(Grant(GauntletDef["finish"] as JArray ?? new JArray()));
            }
            Changes();
            return lines;
        }
    }
}
