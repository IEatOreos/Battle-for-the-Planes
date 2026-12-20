"""Smoke test for the engine server: plays a Commander game as a very simple bot.

Usage:  python tools/smoke_test_client.py [max_seconds]
       python tools/smoke_test_client.py [max_seconds] --four     (4-player Commander: you and three AIs)
       add --passive to play nothing (you are knocked out first) and --watch-rest to keep watching after that
Start the server first (server/run-server.bat or java -jar server/target/planes-server.jar).
The bot plays lands, casts whatever Forge marks as playable, attacks with everything,
answers every question with the first allowed option, and passes priority otherwise.
"""
import json, select, socket, sys, time

MAX_SECONDS = float(sys.argv[1]) if len(sys.argv) > 1 and sys.argv[1][0].isdigit() else 120
sock = socket.create_connection(("127.0.0.1", 7777))
buf = b""
latest_state = None

def send(o):
    sock.sendall((json.dumps(o) + "\n").encode("utf-8"))

def recv():
    """Next message, or None after 0.4 s of silence (the game is waiting on us)."""
    global buf
    while b"\n" not in buf:
        ready, _, _ = select.select([sock], [], [], 0.4)
        if not ready:
            return None
        chunk = sock.recv(65536)
        if not chunk:
            raise SystemExit("server closed the connection")
        buf += chunk
    line, buf = buf.split(b"\n", 1)
    return json.loads(line)

send({"type": "hello", "protocol": "0.1", "client": "smoke-test"})
send({"type": "list_decks"})
start = time.time()
counts = {}
last_seq_acted = -1
started = False
turn = 0
tapped = set()  # lands we tapped by hand this turn
tried = set()  # cards we already tried to play this turn (some turn out to be unaffordable)
FOUR = "--four" in sys.argv
PASSIVE = "--passive" in sys.argv  # play nothing and never attack (to be knocked out first)
attack_picked = False  # 4-player: who to attack is picked once per attack
while time.time() - start < MAX_SECONDS:
    m = recv()
    if m is None:
        if latest_state is None:
            continue
        m, latest_state = latest_state, None
        t = "quiet"
    else:
        t = m["type"]
        if t == "state":
            g = m["game"]
            if g["turn"] != turn:
                turn = g["turn"]; tried.clear(); tapped.clear()
                lives = {pl["name"]: ("OUT" if pl["hasLost"] else pl["life"]) for pl in g["players"]}
                cmd = {pl["name"]: [(d["name"], d["amount"]) for d in pl.get("commanderDamage", [])] for pl in g["players"] if pl.get("commanderDamage")}
                active = next((pl["name"] for pl in g["players"] if pl["id"] == g["activePlayerId"]), "?")
                print(f"turn {turn} ({active}) phase {g['phase']} lives {lives}" + (f" commander damage {cmd}" if cmd else ""))
            latest_state = m
            continue
    counts[t] = counts.get(t, 0) + 1
    if t == "welcome":
        print("welcome:", m["server"]); print("disclaimer:", m["disclaimer"])
    elif t == "decks":
        print(len(m["decks"]), "decks, e.g.", m["decks"][0])
        if FOUR:
            send({"type": "start_game", "deck": None, "opponents": [
                {"name": "Left AI"}, {"name": "Across AI", "profile": "Cautious"}, {"name": "Right AI", "profile": "Reckless"}]})
        else:
            send({"type": "start_game", "deck": None, "opponentDeck": None})
    elif t == "game_starting":
        print("game:", m["yourDeck"], "vs", [(o["name"], o["deck"]) for o in m.get("opponents", [])] or m["opponentDeck"]); started = True
    elif t == "request":
        opts = m.get("options", [])
        if m["kind"] in ("choose",):
            n = max(m.get("min", 0), 1 if opts and m.get("max", 1) != 0 else 0)
            ans = {"choices": list(range(min(n, len(opts))))}
        elif m["kind"] == "order":
            ans = {"choices": list(range(len(opts)))}
        elif m["kind"] == "confirm":
            ans = {"value": True}
        elif m["kind"] == "text":
            ans = {"value": m.get("initial") or "0"}
        else:
            ans = {"auto": True}  # number, assign, anything new: let the game decide
        print(f"  request[{m['kind']}] {m.get('title')!r} -> {ans}")
        send({"type": "answer", "requestId": m["requestId"], **ans})
    elif t == "event":
        if m["kind"] in ("SpellAbilityCast", "LandPlayed", "AttackersDeclared", "GameOutcome", "PlayerLivesChanged", "TurnBegan"):
            print("  event", m["kind"], json.dumps(m["data"])[:160])
    elif t == "game_over":
        print("GAME OVER:", m)
        if not (FOUR and "--watch-rest" in sys.argv and m.get("eliminated")): break
    elif t == "message":
        print("  message:", m["level"], m["text"][:120])
    elif t == "error":
        print("  ERROR:", m["message"])
    elif t == "quiet":
        g = m["game"]; p = m["prompt"]
        if not (p["ok"]["enabled"] or p["cancel"]["enabled"]) and not any(pl.get("selectable") for pl in g["players"]) and not any(
                c.get("selectable") for pl in g["players"] for z in pl["zones"].values() for c in z):
            continue
        print(f"    [{g['phase']}] prompt: {p['message'][:70]!r} ok={p['ok']['label']}/{p['ok']['enabled']}")
        me = next(pl for pl in g["players"] if pl["isYou"])
        msg = p["message"]
        hand = me["zones"]["Hand"]; field = me["zones"]["Battlefield"]
        if "--debug" in sys.argv and g["activePlayerId"] == me["id"] and g["phase"] == "MAIN1":
            print("      hand:", [(c.get("name"), c.get("actionable"), c.get("selectable")) for c in hand])
        playable = [] if PASSIVE else [c for c in hand + me["zones"]["Command"] if c.get("actionable") and c["id"] not in tried]
        if FOUR and g["activePlayerId"] == me["id"] and not msg.startswith("Priority") and "attack" in msg.lower() and not attack_picked:
            # pick who to attack: an opponent still in the game, a different one each turn
            foes = [pl for pl in g["players"] if not pl["isYou"] and not pl["hasLost"]]
            if foes:
                foe = foes[turn % len(foes)]
                print(f"  attacking {foe['name']}")
                attack_picked = True
                send({"type": "action", "action": "select_player", "playerId": foe["id"]}); continue
        if "attack" in msg.lower() and "declare" in msg.lower():
            attack_picked = False
            for c in ([] if PASSIVE else field):
                if c.get("selectable") and c.get("isCreature") and not c.get("tapped"):
                    send({"type": "action", "action": "select_card", "cardId": c["id"]})
            send({"type": "action", "action": "ok"}); continue
        if playable and g["activePlayerId"] == me["id"] and not g["stack"]:
            c = playable[0]
            print(f"  playing {c['name']} ({c['manaCost']})")
            send({"type": "action", "action": "select_card", "cardId": c["id"]})
            tried.add(c["id"]); continue
        # While paying, tap lands by hand (exercises "which color?" questions) instead of auto-paying.
        if "--tap-lands" in sys.argv and "pay" in msg.lower():
            lands = [c for c in field if c.get("actionable") and not c.get("tapped") and c["id"] not in tapped]
            if lands:
                tapped.add(lands[0]["id"])
                print(f"  tapping {lands[0]['name']} by hand")
                send({"type": "action", "action": "select_card", "cardId": lands[0]["id"]}); continue
        sel = [c for pl in g["players"] for z in pl["zones"].values() for c in z if c.get("selectable") and not c.get("chosen")]
        if sel and p["selectMax"] > 0 and not p["ok"]["enabled"]:
            send({"type": "action", "action": "select_card", "cardId": sel[0]["id"]}); continue
        if "who would you like to start" in msg.lower():
            # more than two players: the coin toss winner picks who starts by clicking a portrait
            send({"type": "action", "action": "select_player", "playerId": me["id"]}); continue
        tgt = [pl for pl in g["players"] if pl["selectable"] and not pl["isYou"]]
        if tgt and not p["ok"]["enabled"]:
            send({"type": "action", "action": "select_player", "playerId": tgt[0]["id"]}); continue
        if p["ok"]["enabled"]:
            send({"type": "action", "action": "ok"})
        elif p["cancel"]["enabled"]:
            send({"type": "action", "action": "cancel"})
print("message counts:", counts)
send({"type": "action", "action": "concede"})
sock.close()
