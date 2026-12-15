// Battle for the Planes - watches a game for the profile: the spells you cast (and their colors), the lands
// you play, the creatures you attack with and the damage your opponents take. It reads the engine's "state"
// snapshots, so it sees what the table shows and nothing else. At the end it records the game once.
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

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

        /// <summary>The game ended: counts it once and gives its rewards.</summary>
        public GameRewards End(bool won)
        {
            if (recorded) return new GameRewards();
            recorded = true;
            var g = Profile.RecordGame(Token, won, commander, Colors);
            if (g.Counted && !string.IsNullOrEmpty(Ladder)) g.Rank = Profile.RecordRanked(Ladder, won);
            return g;
        }
    }
}
