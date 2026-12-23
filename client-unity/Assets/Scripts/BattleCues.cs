// Battle for the Planes - which battle sound plays when (the sounds themselves: BattleAudio.cs).
// Board.cs owns one of these for each game and tells it what happens: each state, each engine event, the pointer
// on a hand card, a drag, a button. Everything here plays once for the thing it marks, never again because the
// engine sent the same state again: an opening hand, a mode, a stack item, a turn each sound once.
//
//   Entry    HandIn when the opening hand is first offered, OpenerInspectA on a card of it, KeepFocus and
//            MulliganFocus on the two buttons, KeepHand when Keep is pressed. (QueueStart and Versus belong to
//            the menu and the loading screen: MainMenu.StartGame, PlanesApp.)
//   Hand     FocusA when the pointer comes onto the hand, then FocusB and FocusC in turn as it moves from card to
//            card (at most one each 80 ms, and only for a pointer that moved). Lift when a card is picked up.
//            A land (9.4, approved 2026-12-22): LandPickup when it is picked up, LandCross once per drag when it
//            first crosses out of the hand while it can be played (the pickup fades under it), nothing on the way
//            back over the edge or across again. Return when a card goes back to the hand without being played.
//   Lands    MountainShort when a Mountain reaches the battlefield (once), Nonbasic for a nonbasic land. Other basic
//            lands: none yet. A land dragged back or refused makes no landing sound.
//   Turns    LocalA when your turn begins, OpponentB for the opponent's (once per turn; not right after Keep,
//            whose sound runs into the first turn).
//   Casting  A red creature spell: RedPay as it goes on the stack and FirstCreature when it reaches the battlefield
//            for the first red creature of each player, RedPair and CreatureIn for the later ones. Another red
//            spell: RedPay. A green spell: GreenPay, then GreenResolve for an instant or sorcery and GreenSettle for
//            a permanent that reaches the battlefield. An activated ability: Activate, then AbilityResolve. A red
//            triggered ability that deals damage: TriggerIn. Spell or ability damage from a red source to a player
//            who isn't its controller: RedBurst, with that player's hit. A resolution sound needs the engine to
//            say the item resolved, so a countered or cancelled one stays silent. Other colors: none yet.
//   Combat   ChooseGroup when the game asks for attackers, AttackSelect for one more attacker, AllAttack for
//            several at once, AttackConfirm (one attacker) or GroupCommit (two or more) when they are declared.
//            Incoming when the opponent attacks, BlockPrompt when the game asks for blockers, BlockAssign for each
//            new block. AttackEdge when the pointer comes onto the attack buttons. ResolvePress when you pass with
//            something on the stack, PriorityPass when you pass on the opponent's turn. (SwingA plays with each
//            lunge: Board.Strike. The hit itself stays BattleSounds'.)
//   Not yet bound, by request: white, blue and black mana, draw, tap and untap, life gain, counterspells,
//   discard, exile, creature death, a mulligan taken, and your own defeat.
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Planes
{
    public class BattleCues
    {
        const float FocusGap = 0.08f, KeepRunsInto = 3f, Pairing = 1.5f;

        /// <summary>Finds a card the board knows by id (its latest data), or null.</summary>
        readonly Func<int, JObject> cardById;

        int youId = -1;
        JObject game;

        // entry
        bool handIn;
        float keptAt = -100f;

        // hand
        int focusId = -1, focusTurn;
        float focusAt = -100f, leftHandAt = -100f;
        Vector3 lastMouse;
        bool mouseSeen;

        // combat
        string mode = "None";
        int attackers, blockers;

        // turns
        string lastTurn;

        // lands played, waiting for the state that puts them on the battlefield
        readonly List<int> landsPending = new List<int>();

        // the stack: what each item was, items gone from it waiting for the engine's "resolved", and the reverse
        class Item
        {
            public int Id, ControllerId, SourceId;
            public string Resolve;      // the sound for its resolution, if any
            public bool NeedsField;     // only when its card is on the battlefield after it
            public bool OnField;        // ...as it was when the item left the stack
            public float GoneAt;
        }
        readonly Dictionary<int, Item> onStack = new Dictionary<int, Item>();
        readonly List<Item> gone = new List<Item>();
        readonly List<float> resolvedAt = new List<float>();
        bool stackSeen;
        readonly HashSet<int> redCreatureCast = new HashSet<int>();

        public BattleCues(Func<int, JObject> cardById)
        {
            this.cardById = cardById;
        }

        // ================================================================== state

        /// <summary>Each state from the engine. <paramref name="boardMode"/> is the board's mode ("None", "Attack",
        /// "Block", "Target"); <paramref name="opener"/>: the game offers the opening hand (Keep / Mulligan).</summary>
        public void OnState(JObject state, string boardMode, bool opener)
        {
            game = state;
            youId = state.Value<int?>("youId") ?? -1;
            if (opener && !handIn)
            {
                handIn = true;
                BattleAudio.Play("Entry/HandIn", BattleAudio.Ui);
            }

            // combat choices
            int a = YourCount("attacking"), b = YourCount("blocking");
            if (boardMode == "Attack")
            {
                if (mode != "Attack") BattleAudio.Play("Attack/ChooseGroup", BattleAudio.Ui);
                else if (a == attackers + 1) BattleAudio.Play("Attack/AttackSelect", BattleAudio.Ui);
                else if (a > attackers + 1) BattleAudio.Play("Attack/AllAttack", BattleAudio.Ui);
            }
            else if (boardMode == "Block")
            {
                if (mode != "Block") BattleAudio.Play("Attack/BlockPrompt", BattleAudio.Ui);
                else if (b > blockers) BattleAudio.Play("Attack/BlockAssign", BattleAudio.Ui);
            }
            // the count the declaration goes by: the last one chosen while choosing
            if (boardMode == "Attack" || mode != "Attack") attackers = a;
            blockers = b;
            mode = boardMode;

            Stack(state["stack"] as JArray);
            Lands();
        }

        void Lands()
        {
            for (int i = landsPending.Count - 1; i >= 0; i--)
            {
                var land = FieldCard(landsPending[i]);
                if (land == null) continue;
                landsPending.RemoveAt(i);
                string type = land.Value<string>("typeLine") ?? "";
                if (land.Value<bool?>("isLand") != true) continue;
                bool basic = type.IndexOf("Basic", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!basic) BattleAudio.Play("Land/Nonbasic", BattleAudio.Cast);
                else if (type.IndexOf("Mountain", StringComparison.OrdinalIgnoreCase) >= 0) BattleAudio.Play("Land/MountainShort", BattleAudio.Cast);
            }
            if (landsPending.Count > 4) landsPending.RemoveRange(0, landsPending.Count - 4);
        }

        int YourCount(string flag)
        {
            var players = game["players"] as JArray;
            if (players == null) return 0;
            int n = 0;
            foreach (var p in players.OfType<JObject>())
            {
                if (p.Value<int?>("id") != youId) continue;
                var field = p["zones"]?["Battlefield"] as JArray;
                if (field != null) n += field.Count(c => c.Value<bool?>(flag) == true);
            }
            return n;
        }

        // ================================================================== events

        public void OnEvent(string kind, JObject data)
        {
            switch (kind)
            {
                case "TurnBegan":
                {
                    int owner = RefId(data["turnOwner"]);
                    string key = (data.Value<int?>("turnNumber") ?? 0) + "/" + owner;
                    if (key == lastTurn) break;
                    lastTurn = key;
                    if (BattleAudio.Now - keptAt < KeepRunsInto) break;
                    BattleAudio.Play(owner == youId ? "Turns/LocalA" : "Turns/OpponentB", BattleAudio.Banner);
                    break;
                }
                case "LandPlayed":
                {
                    // it sounds with the next state, which moves it onto the battlefield (and shows an opponent's
                    // land, hidden in their hand until then)
                    int id = RefId(data["land"]);
                    if (id >= 0 && !landsPending.Contains(id)) landsPending.Add(id);
                    break;
                }
                case "AttackersDeclared":
                {
                    if (RefId(data["player"]) == youId)
                    {
                        if (attackers == 1) BattleAudio.Play("Attack/AttackConfirm", BattleAudio.Ui);
                        else if (attackers >= 2) BattleAudio.Play("Attack/GroupCommit", BattleAudio.Ui);
                        attackers = 0;
                    }
                    else if (Any(data["attackersMap"])) BattleAudio.Play("Attack/Incoming", BattleAudio.Ui);
                    break;
                }
                case "SpellResolved":
                    if (data.Value<bool?>("hasFizzled") == true) break;
                    resolvedAt.Add(BattleAudio.Now);
                    Pair();
                    break;
                case "PlayerDamaged":
                {
                    if (data.Value<bool?>("combat") == true || (data.Value<int?>("amount") ?? 0) <= 0) break;
                    var src = cardById(RefId(data["source"]));
                    if (src == null || !Has(src, 'R')) break;
                    int target = RefId(data["target"]);
                    int? controller = src.Value<int?>("controllerId");
                    if (controller != null && controller.Value != target) BattleAudio.Play("Casting/RedBurst", BattleAudio.Cast);
                    break;
                }
            }
        }

        /// <summary>A record's map of attackers: a list or object with entries, or Forge's text of it ("{}" when empty).</summary>
        static bool Any(JToken t)
        {
            if (t == null || t.Type == JTokenType.Null) return false;
            if (t is JArray arr) return arr.Count > 0;
            if (t is JObject obj) return obj.Count > 0;
            string s = t.ToString().Trim();
            return s.Length > 0 && s != "{}" && s != "[]";
        }

        // ================================================================== the stack

        void Stack(JArray stack)
        {
            var now = new Dictionary<int, JObject>();
            if (stack != null)
                foreach (var it in stack.OfType<JObject>())
                    if (it["id"] != null) now[it.Value<int>("id")] = it;
            if (!stackSeen)
            {
                // the first state (a game joined part way): what is already there makes no sound
                stackSeen = true;
                foreach (var kv in now) onStack[kv.Key] = new Item { Id = kv.Key };
                return;
            }
            foreach (var kv in now)
                if (!onStack.ContainsKey(kv.Key)) onStack[kv.Key] = Entered(kv.Value);
            foreach (int id in onStack.Keys.Where(k => !now.ContainsKey(k)).ToList())
            {
                // every item that leaves is kept a moment, so each "resolved" pairs with the right one
                var item = onStack[id];
                onStack.Remove(id);
                item.GoneAt = BattleAudio.Now;
                item.OnField = OnBattlefield(item.SourceId);
                gone.Add(item);
            }
            Pair();
        }

        /// <summary>A new item on the stack: its sound now, and what it will sound like when it resolves.</summary>
        Item Entered(JObject it)
        {
            var item = new Item { Id = it.Value<int>("id"), ControllerId = it.Value<int?>("controllerId") ?? -1, SourceId = it.Value<int?>("sourceCardId") ?? -1 };
            var src = it["sourceCard"] as JObject;
            if (src == null || src.Value<bool?>("hidden") == true) return item;
            bool spell = src.Value<string>("zone") == "Stack";
            bool red = Has(src, 'R'), green = Has(src, 'G');
            if (spell)
            {
                string type = src.Value<string>("typeLine") ?? "";
                bool permanent = type.IndexOf("Instant", StringComparison.OrdinalIgnoreCase) < 0 && type.IndexOf("Sorcery", StringComparison.OrdinalIgnoreCase) < 0;
                if (red && src.Value<bool?>("isCreature") == true)
                {
                    bool first = redCreatureCast.Add(item.ControllerId);
                    BattleAudio.Play(first ? "Casting/RedPay" : "Casting/RedPair", BattleAudio.Cast);
                    item.Resolve = first ? "Casting/FirstCreature" : "Casting/CreatureIn";
                    item.NeedsField = true;
                }
                else if (red) BattleAudio.Play("Casting/RedPay", BattleAudio.Cast);
                else if (green)
                {
                    BattleAudio.Play("Casting/GreenPay", BattleAudio.Cast);
                    item.Resolve = permanent ? "Casting/GreenSettle" : "Casting/GreenResolve";
                    item.NeedsField = permanent;
                }
                return item;
            }
            switch (AbilityKind(it.Value<string>("text")))
            {
                case 'A':
                    BattleAudio.Play("Casting/Activate", BattleAudio.Cast);
                    item.Resolve = "Casting/AbilityResolve";
                    break;
                case 'T':
                    string text = it.Value<string>("text") ?? "";
                    if (red && text.IndexOf("damage", StringComparison.OrdinalIgnoreCase) >= 0) BattleAudio.Play("Casting/TriggerIn", BattleAudio.Cast);
                    break;
            }
            return item;
        }

        /// <summary>Forge's text of an ability on the stack, "Source - text": 'T' for a triggered ability (When,
        /// Whenever, At ...), 'A' for an activated one (a cost and a colon), '?' when it can't tell.</summary>
        static char AbilityKind(string text)
        {
            if (string.IsNullOrEmpty(text)) return '?';
            int d = text.IndexOf(" - ", StringComparison.Ordinal);
            string body = (d >= 0 ? text.Substring(d + 3) : text).TrimStart();
            if (body.StartsWith("When", StringComparison.OrdinalIgnoreCase) || body.StartsWith("At the", StringComparison.OrdinalIgnoreCase)
                || body.StartsWith("At end", StringComparison.OrdinalIgnoreCase)) return 'T';
            int colon = body.IndexOf(':');
            return colon > 0 && colon < 60 ? 'A' : '?';
        }

        /// <summary>Matches items gone from the stack with the engine's word that something resolved (either can come
        /// first); a match sounds its resolution. What finds no partner in a moment was countered or cancelled.</summary>
        void Pair()
        {
            float now = BattleAudio.Now;
            gone.RemoveAll(g => now - g.GoneAt > Pairing);
            resolvedAt.RemoveAll(t => now - t > Pairing);
            while (gone.Count > 0 && resolvedAt.Count > 0)
            {
                var item = gone[0];
                gone.RemoveAt(0);
                resolvedAt.RemoveAt(0);
                if (item.Resolve == null || (item.NeedsField && !item.OnField)) continue;
                BattleAudio.Play(item.Resolve, BattleAudio.Cast);
            }
        }

        bool OnBattlefield(int cardId) { return FieldCard(cardId) != null; }

        /// <summary>A card on the battlefield in the latest state, or null.</summary>
        JObject FieldCard(int cardId)
        {
            if (cardId < 0 || game == null) return null;
            var players = game["players"] as JArray;
            if (players == null) return null;
            foreach (var p in players.OfType<JObject>())
            {
                var field = p["zones"]?["Battlefield"] as JArray;
                var c = field?.OfType<JObject>().FirstOrDefault(x => x.Value<int?>("id") == cardId);
                if (c != null) return c;
            }
            return null;
        }

        /// <summary>Whether a card is of a color (W, U, B, R or G), by its colors, else its mana cost.</summary>
        static bool Has(JObject card, char color)
        {
            string colors = (card.Value<string>("colors") ?? "").ToUpperInvariant().Replace("COLORLESS", "");
            if (colors.IndexOf(color) >= 0) return true;
            if (colors.Trim().Length > 0) return false;
            string cost = (card.Value<string>("manaCost") ?? "").ToUpperInvariant();
            return cost.IndexOf(color) >= 0;
        }

        static int RefId(JToken r)
        {
            return r is JObject o && o["id"] != null && o["id"].Type == JTokenType.Integer ? o.Value<int>("id") : -1;
        }

        // ================================================================== the player's own moves

        /// <summary>The pointer came onto one of your hand cards (<paramref name="opener"/>: the opening hand is
        /// on offer). <paramref name="mouse"/> is where the pointer is: a card that slid under a still pointer
        /// makes no sound.</summary>
        public void HandFocus(int cardId, bool opener, Vector3 mouse)
        {
            bool moved = !mouseSeen || (mouse - lastMouse).sqrMagnitude > 1f;
            mouseSeen = true;
            lastMouse = mouse;
            float now = BattleAudio.Now;
            bool entering = focusId < 0 && now - leftHandAt > 0.05f;
            if (cardId == focusId || !moved || now - focusAt < FocusGap) { focusId = cardId; return; }
            focusId = cardId;
            focusAt = now;
            if (opener) { BattleAudio.Play("Entry/OpenerInspectA", BattleAudio.Ui); return; }
            string take = entering ? "Hand/FocusA" : (focusTurn++ % 2 == 0 ? "Hand/FocusB" : "Hand/FocusC");
            if (entering) focusTurn = 0;
            BattleAudio.Play(take, BattleAudio.Ui);
        }

        /// <summary>The pointer left a hand card.</summary>
        public void HandUnfocus(int cardId)
        {
            if (cardId != focusId) return;
            focusId = -1;
            leftHandAt = BattleAudio.Now;
        }

        /// <summary>A hand card was picked up (a land: LandPickup).</summary>
        public void Lift(bool land)
        {
            crossed = false;
            pickup = BattleAudio.Play(land ? "Land/LandPickup" : "Hand/Lift", BattleAudio.Ui);
            pickupIsLand = land;
        }

        AudioSource pickup;
        bool pickupIsLand, crossed;

        /// <summary>The carried card went out over the edge of the hand onto the table. A land that can be played
        /// now sounds LandCross the first time in a drag; the pickup, if still sounding, fades under it. Back over the
        /// edge, jitter on it or a second crossing: nothing. A land that can't be played: nothing.</summary>
        public void Crossed(bool land, bool playable)
        {
            if (!land || !playable || crossed || !pickupIsLand) return;
            crossed = true;
            if (pickup != null && pickup.isPlaying) BattleAudio.FadeAt(pickup, BattleAudio.Now);
            BattleAudio.Play("Land/LandCross", BattleAudio.Ui);
        }

        /// <summary>A carried card went back to the hand without being played.</summary>
        public void Returned()
        {
            BattleAudio.Play("Hand/Return", BattleAudio.Ui);
        }

        /// <summary>The pointer came onto a button of the table, named by what it says now.</summary>
        public void ButtonHover(string label, bool attackButton)
        {
            label = label ?? "";
            if (label.StartsWith("Keep", StringComparison.OrdinalIgnoreCase)) BattleAudio.Play("Entry/KeepFocus", BattleAudio.Ui);
            else if (label.StartsWith("Mulligan", StringComparison.OrdinalIgnoreCase)) BattleAudio.Play("Entry/MulliganFocus", BattleAudio.Ui);
            else if (attackButton) BattleAudio.Play("Attack/AttackEdge", BattleAudio.Ui);
        }

        /// <summary>The main button was pressed (its words, whether it passes priority, the stack's size, whose turn).</summary>
        public void OkPressed(string label, bool priority, int stackCount, bool yourTurn)
        {
            if ((label ?? "").StartsWith("Keep", StringComparison.OrdinalIgnoreCase))
            {
                keptAt = BattleAudio.Now;
                BattleAudio.Play("Entry/KeepHand", BattleAudio.Ui);
                return;
            }
            if (!priority) return;
            if (stackCount > 0) BattleAudio.Play("Casting/ResolvePress", BattleAudio.Ui);
            else if (!yourTurn) BattleAudio.Play("Attack/PriorityPass", BattleAudio.Ui);
        }

        /// <summary>"Pass until my turn" was pressed.</summary>
        public void PassPressed(bool yourTurn)
        {
            if (!yourTurn) BattleAudio.Play("Attack/PriorityPass", BattleAudio.Ui);
        }
    }
}
