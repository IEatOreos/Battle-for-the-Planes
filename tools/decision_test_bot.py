"""Decision test bot: plays real Forge games and answers every question at random (but legally),
so that every kind of decision screen gets exercised. It reports each question kind it saw and
fails loudly if the game ever stops moving (a "freeze").

Usage:  python tools/decision_test_bot.py [games] [--deck NAME|--test-deck] [--seconds N] [--auto]
Start the server first (run-server.bat, or java -jar server/target/planes-server.jar).

--test-deck  saves and plays "Decision Test", a five-color deck full of tutors, scry, X spells,
             modal spells, divided damage, reanimation, card naming, adventures and split cards.
--auto       answers some questions with {"auto": true} ("let the game decide").
"""
import json, random, select, socket, sys, time

ARGS = sys.argv[1:]
GAMES = int(ARGS[0]) if ARGS and ARGS[0].isdigit() else 1
SECONDS = float(ARGS[ARGS.index("--seconds") + 1]) if "--seconds" in ARGS else 240
DECK = ARGS[ARGS.index("--deck") + 1] if "--deck" in ARGS else None
USE_AUTO = "--auto" in ARGS
FREEZE_SECONDS = 25
rnd = random.Random(int(ARGS[ARGS.index("--seed") + 1]) if "--seed" in ARGS else None)

TEST_DECK = """Commander
1 Kenrith, the Returned King
Deck
1 Demonic Tutor
1 Diabolic Tutor
1 Cultivate
1 Kodama's Reach
1 Rampant Growth
1 Opt
1 Preordain
1 Ponder
1 Brainstorm
1 Sensei's Divining Top
1 Magma Jet
1 Search for Azcanta
1 Discovery // Dispersal
1 Fire // Ice
1 Forked Bolt
1 Arc Lightning
1 Fireball
1 Walking Ballista
1 Hydroid Krasis
1 Stroke of Genius
1 Kolaghan's Command
1 Atarka's Command
1 Cryptic Command
1 Abzan Charm
1 Burst Lightning
1 Goblin Bushwhacker
1 Utopia Sprawl
1 Pithing Needle
1 Cabal Therapy
1 Door of Destinies
1 Colossal Dreadmaw
1 Ghalta, Primal Hunger
1 Reanimate
1 Animate Dead
1 Raise Dead
1 Regrowth
1 Eternal Witness
1 Uro, Titan of Nature's Wrath
1 Treasure Cruise
1 Bonecrusher Giant
1 Brazen Borrower
1 Valakut Awakening
1 Think Twice
1 Faithless Looting
1 Phyrexian Arena
1 Dark Confidant
1 Toxic Deluge
1 Impulse
1 Fact or Fiction
1 Mulldrifter
1 Thoughtseize
1 Village Rites
1 Chalice of the Void
1 Llanowar Elves
1 Elvish Mystic
1 Birds of Paradise
1 Sol Ring
1 Arcane Signet
1 Command Tower
1 Exotic Orchard
1 Lightning Greaves
1 Cancel
1 Counterspell
1 Mind Stone
1 Commander's Sphere
1 Ancient Den
8 Forest
7 Island
6 Mountain
5 Swamp
6 Plains
"""

# A small deck whose commander keeps dying, getting bounced and getting tucked, to test the
# "put your commander into the command zone instead?" question (--commander-deck).
COMMANDER_DECK = """Commander
1 Satoru Umezawa
Deck
1 Village Rites
1 Altar's Reap
1 Deadly Dispute
1 Corrupted Conviction
1 Costly Plunder
1 Bone Splinters
1 Unsummon
1 Vapor Snag
1 Griptide
1 Totally Lost
1 Fatal Push
1 Doom Blade
1 Go for the Throat
1 Murder
20 Swamp
20 Island
"""

sock = socket.create_connection(("127.0.0.1", 7777))
buf = b""


def send(o):
    sock.sendall((json.dumps(o) + "\n").encode("utf-8"))


def recv(timeout=0.4):
    global buf
    while b"\n" not in buf:
        ready, _, _ = select.select([sock], [], [], timeout)
        if not ready:
            return None
        chunk = sock.recv(1 << 20)
        if not chunk:
            raise SystemExit("server closed the connection")
        buf += chunk
    line, buf = buf.split(b"\n", 1)
    return json.loads(line)


def answer_request(m):
    kind = m["kind"]
    opts = m.get("options", [])
    if USE_AUTO and rnd.random() < 0.15:
        return {"auto": True}
    if kind == "choose":
        if m.get("revealOnly"):
            return {"choices": []}
        lo = max(0, m.get("min", 0))
        hi = m.get("max", 1)
        hi = len(opts) if hi < 0 else min(hi, len(opts))
        n = rnd.randint(lo, max(lo, hi)) if hi > 0 else 0
        if lo == 0 and hi > 0 and rnd.random() < 0.7:
            n = max(n, 1)
        return {"choices": rnd.sample([o["index"] for o in opts], n)}
    if kind == "order":
        lo, hi = m.get("min", len(opts)), m.get("max", len(opts))
        n = rnd.randint(lo, hi)
        idx = [o["index"] for o in opts]
        rnd.shuffle(idx)
        return {"choices": idx[:n]}
    if kind == "confirm":
        return {"value": rnd.random() < 0.6}
    if kind == "number":
        lo = m.get("min", 0)
        hi = m.get("max", lo + 5)
        return {"value": rnd.randint(lo, min(hi, lo + 6))}
    if kind == "assign":
        targets = m["targets"]
        left = m["amount"]
        amounts = [0] * len(targets)
        if m.get("atLeastOne"):
            for i in range(len(targets)):
                if left > 0:
                    amounts[i] = 1
                    left -= 1
        if m.get("combat"):  # lethal to each blocker first, then the rest to the defender (or last blocker)
            for i, t in enumerate(targets):
                if t.get("defender"):
                    continue
                give = min(left, max(0, t.get("lethal", 0) - amounts[i]))
                amounts[i] += give
                left -= give
            d = next((i for i, t in enumerate(targets) if t.get("defender")), len(targets) - 1)
            amounts[d] += left
            return {"amounts": amounts}
        guard = 0
        while left > 0 and guard < 10000:
            guard += 1
            i = rnd.randrange(len(targets))
            if amounts[i] < targets[i].get("max", m["amount"]):
                amounts[i] += 1
                left -= 1
        return {"amounts": amounts}
    if kind == "text":
        return {"value": m.get("initial") or "0"}
    return {"auto": True}  # a question this bot does not know: let the game decide


def play_game(deck):
    send({"type": "start_game", "deck": deck, "opponentDeck": None})
    start = time.time()
    last_progress = time.time()
    last_state = None
    seen = {}
    tried = set()
    turn = 0
    acted_seq = -1
    while time.time() - start < SECONDS:
        m = recv()
        if m is not None:
            last_progress = time.time()
            t = m["type"]
            if t == "state":
                last_state = m
                g = m["game"]
                if g["turn"] != turn:
                    turn = g["turn"]
                    tried.clear()
                continue
            if t == "request":
                key = m["kind"] + ("/" + m["style"] if m.get("style") else "")
                seen[key] = seen.get(key, 0) + 1
                ans = answer_request(m)
                print(f"  [{m['kind']}] {str(m.get('title'))[:70]!r} n={len(m.get('options', m.get('targets', [])))} -> {json.dumps(ans)[:60]}")
                send({"type": "answer", "requestId": m["requestId"], **ans})
            elif t == "game_over":
                print("GAME OVER:", m)
                return seen, True
            elif t == "error":
                print("  ERROR:", m["message"])
            elif t == "game_starting":
                print("game:", m["yourDeck"], "vs", m["opponentDeck"])
            continue
        # quiet: the engine is waiting for us (or thinking)
        if last_state is None or last_state["seq"] == acted_seq:
            if time.time() - last_progress > FREEZE_SECONDS:
                p = last_state["prompt"] if last_state else None
                print("FREEZE: nothing happened for", FREEZE_SECONDS, "s. Last prompt:", json.dumps(p)[:400])
                return seen, False
            continue
        s = last_state
        acted_seq = s["seq"]
        g, p = s["game"], s["prompt"]
        me = next(pl for pl in g["players"] if pl["isYou"])
        msg = p["message"].lower()
        allcards = [c for pl in g["players"] for z in pl["zones"].values() for c in z] + p.get("pickable", [])
        field = me["zones"]["Battlefield"]
        if p.get("pickable") and p["selectMax"] > 0:
            seen["pickable-tray"] = seen.get("pickable-tray", 0) + 1
        playable = [c for c in me["zones"]["Hand"] + me["zones"]["Command"] + field
                    if c.get("actionable") and c["id"] not in tried and not (c["zone"] == "Battlefield" and c.get("isLand"))]
        if "declare" in msg and "attack" in msg:
            for c in field:
                if c.get("selectable") and c.get("isCreature") and not c.get("tapped") and not c.get("chosen") and rnd.random() < 0.8:
                    send({"type": "action", "action": "select_card", "cardId": c["id"]})
            send({"type": "action", "action": "ok"})
            continue
        if playable and not g["stack"] and me["hasPriority"] and "pay" not in msg:
            c = playable[0]
            tried.add(c["id"])
            if "--verbose" in ARGS:
                print(f"  turn {g['turn']}: playing {c.get('name')}")
            send({"type": "action", "action": "select_card", "cardId": c["id"]})
            continue
        sel = [c for c in allcards if c.get("selectable") and not c.get("chosen")]
        if sel and p["selectMax"] > 0 and (not p["ok"]["enabled"] or rnd.random() < 0.5):
            send({"type": "action", "action": "select_card", "cardId": rnd.choice(sel)["id"]})
            continue
        tgt = [pl for pl in g["players"] if pl["selectable"]]
        if tgt and not p["ok"]["enabled"]:
            send({"type": "action", "action": "select_player", "playerId": rnd.choice(tgt)["id"]})
            continue
        if p["ok"]["enabled"]:
            send({"type": "action", "action": "ok"})
        elif p["cancel"]["enabled"]:
            send({"type": "action", "action": "cancel"})
    print("time limit reached, conceding")
    send({"type": "action", "action": "concede"})
    return seen, True


send({"type": "hello", "protocol": "0.2", "client": "decision-test-bot"})
deck = DECK
if "--test-deck" in ARGS or "--commander-deck" in ARGS:
    commander_deck = "--commander-deck" in ARGS
    send({"type": "save_deck", "name": "Commander Test" if commander_deck else "Decision Test",
          "text": COMMANDER_DECK if commander_deck else TEST_DECK})
    while True:
        m = recv(5)
        if m and m["type"] in ("deck_saved", "deck_error"):
            print(m["type"], json.dumps(m)[:300])
            deck = m["deck"]["id"] if m["type"] == "deck_saved" else None
            break
total = {}
ok = True
for i in range(GAMES):
    print(f"=== game {i + 1}/{GAMES}")
    seen, fine = play_game(deck)
    ok &= fine
    for k, v in seen.items():
        total[k] = total.get(k, 0) + v
    time.sleep(1)
    while recv(0.5) is not None:
        pass
print("questions seen:", json.dumps(total, sort_keys=True))
print("RESULT:", "OK" if ok else "FREEZE")
sock.close()
sys.exit(0 if ok else 1)
