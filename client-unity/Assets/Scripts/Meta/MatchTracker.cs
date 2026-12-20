// Battle for the Planes - watches a game for the profile: the spells you cast (and their colors), the lands
// you play, the creatures you attack with and the damage your opponents take; in four-player ranked, the damage
// each player deals and who knocks out whom. It reads the engine's "state" snapshots and events, so it sees
// what the table shows and nothing else. At the end it records the game once.
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Planes
{
    public class MatchTracker
    {
        public readonly string Token;
        /// <summary>The ranked ladder this game counts toward (Ranked.cs), or null.</summary>
        public string Ladder;
        readonly HashSet<int> stackSeen = new HashSet<int>();
        readonly HashSet<string> attackSeen = new HashSet<string>();
        readonly Dictionary<int, int> life = new Dictionary<int, int>();
        readonly HashSet<char> colorsCast = new HashSet<char>();
        // four-player ranked: who lost and in what order, and everyone's last life total (RankedBots.RecordMatch)
        readonly List<string> knockedOut = new List<string>();
        readonly Dictionary<string, int> lifeByName = new Dictionary<string, int>();
        // four-player ranked: the damage each player dealt the others, who hit each player last, and the players
        // each one knocked out (the last one to deal them damage), by player id; card id -> its controller
        readonly Dictionary<int, int> damageBy = new Dictionary<int, int>(), lastHitBy = new Dictionary<int, int>(), killsBy = new Dictionary<int, int>();
        readonly Dictionary<int, int> controllerOf = new Dictionary<int, int>();
        readonly Dictionary<int, string> nameOf = new Dictionary<int, string>();
        readonly HashSet<int> outIds = new HashSet<int>();
        int youId = -1;
        int turn = -1, landsCounted;
        bool commander, recorded;

        public MatchTracker(string token) { Token = token; }

        /// <summary>The colors of the spells you cast this game (stands in for your deck's colors).</summary>
        public string Colors { get { return new string("WUBRG".Where(colorsCast.Contains).ToArray()); } }

        public void OnState(JObject msg)
        {
            var game = msg["game"] as JObject;
            if (game == null || recorded) return;
            int you = game.Value<int?>("youId") ?? -1;
            youId = you;
            commander = game.Value<string>("gameType") == "Commander";
            int t = game.Value<int?>("turn") ?? 0;
            if (t != turn) { turn = t; landsCounted = 0; }
            bool changed = false;
            var players = (game["players"] as JArray ?? new JArray()).OfType<JObject>().ToList();
            var me = players.FirstOrDefault(p => p.Value<bool?>("isYou") == true);

            // lands: the engine counts the ones you play each turn
            if (me != null && game.Value<int?>("activePlayerId") == you)
            {
                int lands = me.Value<int?>("landsPlayedThisTurn") ?? 0;
                if (lands > landsCounted) { Profile.Record("lands", lands - landsCounted, null, false); changed = true; }
                landsCounted = lands;
            }

            // spells: a new stack entry of yours whose card is on the stack (abilities' cards stay where they are)
            foreach (var item in (game["stack"] as JArray ?? new JArray()).OfType<JObject>())
            {
                int id = item.Value<int?>("id") ?? -1;
                if (!stackSeen.Add(id)) continue;
                var card = item["sourceCard"] as JObject;
                if (item.Value<int?>("controllerId") != you || card == null || card.Value<string>("zone") != "Stack") continue;
                string colors = card.Value<string>("colors") ?? "";
                foreach (char c in colors.ToUpperInvariant()) colorsCast.Add(c);
                Profile.Record("spells", 1, colors, false);
                if (card.Value<bool?>("isCreature") == true) Profile.Record("creatureSpells", 1, colors, false);
                if (card.Value<bool?>("commander") == true) Profile.Record("commanderCasts", 1, null, false);
                changed = true;
            }

            // attackers: each of your creatures in each combat
            var mine = me != null ? new HashSet<int>(((me["zones"] as JObject)?["Battlefield"] as JArray ?? new JArray())
                .OfType<JObject>().Select(c => c.Value<int?>("id") ?? -1)) : new HashSet<int>();
            foreach (var a in (game["combat"] as JArray ?? new JArray()).OfType<JObject>())
            {
                int id = a.Value<int?>("attackerId") ?? -1;
                if (!mine.Contains(id) || !attackSeen.Add(turn + ":" + id)) continue;
                Profile.Record("attacks", 1, null, false);
                changed = true;
            }

            // who controls what (to know who dealt damage): the cards on the battlefields, in the command zones and on the stack
            foreach (var p in players)
            {
                int pid = p.Value<int?>("id") ?? -1;
                nameOf[pid] = p.Value<string>("name");
                var zones = p["zones"] as JObject;
                if (zones == null) continue;
                foreach (var z in new[] { "Battlefield", "Command" })
                    foreach (var c in (zones[z] as JArray ?? new JArray()).OfType<JObject>())
                        controllerOf[c.Value<int?>("id") ?? -1] = c.Value<int?>("controllerId") ?? pid;
            }
            foreach (var item in (game["stack"] as JArray ?? new JArray()).OfType<JObject>())
            {
                var card = item["sourceCard"] as JObject;
                if (card != null && item.Value<int?>("controllerId") != null) controllerOf[card.Value<int?>("id") ?? -1] = item.Value<int>("controllerId");
            }

            // who is out, in order (several in one snapshot: the lowest life first), and the life totals; a knockout
            // counts for the last player who dealt the one knocked out damage
            foreach (var p in players.Where(p => p.Value<bool?>("hasLost") == true).OrderBy(p => p.Value<int?>("life") ?? 0))
            {
                string n = p.Value<string>("name");
                if (!string.IsNullOrEmpty(n) && !knockedOut.Contains(n)) knockedOut.Add(n);
                int pid = p.Value<int?>("id") ?? -1, killer;
                if (outIds.Add(pid) && lastHitBy.TryGetValue(pid, out killer)) killsBy[killer] = Count(killsBy, killer) + 1;
            }
            foreach (var p in players)
            {
                string n = p.Value<string>("name");
                if (!string.IsNullOrEmpty(n)) lifeByName[n] = p.Value<int?>("life") ?? 0;
            }

            // damage: what your opponents lose
            foreach (var p in players)
            {
                if (p.Value<bool?>("isYou") == true) continue;
                int id = p.Value<int>("id"), now = p.Value<int?>("life") ?? 0, before;
                if (life.TryGetValue(id, out before) && now < before) { Profile.Record("damage", before - now, null, false); changed = true; }
                life[id] = now;
            }
            if (changed) Profile.Flush();
        }

        /// <summary>The engine's events: damage to players, put down to the controller of what dealt it.</summary>
        public void OnEvent(JObject msg)
        {
            if (recorded || msg == null || msg.Value<string>("kind") != "PlayerDamaged") return;
            var data = msg["data"] as JObject;
            if (data == null) return;
            int amount = data.Value<int?>("amount") ?? 0;
            var target = data["target"] as JObject;
            var source = data["source"] as JObject;
            if (amount <= 0 || target == null || source == null) return;
            int victim = target.Value<int?>("id") ?? -1, by = -1, id = source.Value<int?>("id") ?? -1;
            if (source.Value<string>("kind") == "player") by = id;
            else if (source.Value<int?>("controllerId") != null) by = source.Value<int>("controllerId");
            else if (!controllerOf.TryGetValue(id, out by)) by = -1;
            if (by < 0 || by == victim) return;
            damageBy[by] = Count(damageBy, by) + amount;
            lastHitBy[victim] = by;
        }

        static int Count(Dictionary<int, int> d, int key) { int n; return d.TryGetValue(key, out n) ? n : 0; }

        /// <summary>The damage a player (by name; null: you) dealt the others this game, and the players they knocked out.</summary>
        public int DamageBy(string name = null) { return Count(damageBy, IdOf(name)); }
        public int KillsBy(string name = null) { return Count(killsBy, IdOf(name)); }

        int IdOf(string name)
        {
            if (name == null) return youId;
            foreach (var kv in nameOf) if (string.Equals(kv.Value, name, System.StringComparison.OrdinalIgnoreCase)) return kv.Key;
            return -2;
        }

        /// <summary>The game ended: counts it once and gives its rewards. <paramref name="place"/> and
        /// <paramref name="seats"/> are for a game of more than two (1: last one standing); 0 for a duel.</summary>
        public GameRewards End(bool won, int place = 0, int seats = 2)
        {
            if (recorded) return new GameRewards();
            recorded = true;
            var g = Profile.RecordGame(Token, won, commander, Colors);
            if (g.Counted && !string.IsNullOrEmpty(Ladder))
            {
                if (seats <= 2 || place <= 0) place = won ? 1 : 2;
                g.Rank = Profile.RecordRanked(Ladder, place, Mathf.Max(2, seats), DamageBy(), KillsBy());
                // the bots at the table: their ladders move by the same game
                if (RankedBots.Match != null && !RankedBots.Match.Casual && RankedBots.Match.Ladder == Ladder)
                {
                    var damage = new Dictionary<string, int>();
                    var kills = new Dictionary<string, int>();
                    foreach (var b in RankedBots.Match.Bots) { damage[b.Name] = DamageBy(b.Name); kills[b.Name] = KillsBy(b.Name); }
                    RankedBots.RecordMatch(place, knockedOut, lifeByName, damage, kills);
                }
            }
            return g;
        }
    }
}
