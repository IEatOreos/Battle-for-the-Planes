"""Builds a 60-card deck through the deck editor, saves it, starts a duel with it against the AI and
plays a few turns, then deletes the deck again.

Usage:  python tools/constructed_game_test.py [turns]
Start the server first (server/run-server.bat or java -jar server/target/planes-server.jar).
"""
import json, select, socket, sys, time

TURNS = int(sys.argv[1]) if len(sys.argv) > 1 else 3
sock = socket.create_connection(("127.0.0.1", 7777))
buf = b""
failed = []

def send(o):
    sock.sendall((json.dumps(o) + "\n").encode("utf-8"))

def recv(timeout=60.0):
    """Next message, or None after `timeout` seconds of silence."""
    global buf
    while b"\n" not in buf:
        ready, _, _ = select.select([sock], [], [], timeout)
        if not ready:
            return None
        chunk = sock.recv(65536)
        if not chunk:
            raise SystemExit("server closed the connection")
        buf += chunk
    line, buf = buf.split(b"\n", 1)
    return json.loads(line)

def wait(kind, timeout=60.0):
    end = time.time() + timeout
    while time.time() < end:
        m = recv(max(0.1, end - time.time()))
        if m is None:
            break
        if m["type"] == kind:
            return m
        if m["type"] in ("error", "deck_error"):
            raise SystemExit("server said: " + m.get("message", "?"))
    raise SystemExit("no '" + kind + "' message within " + str(timeout) + " s")

def check(what, ok, detail=""):
    print(("  ok    " if ok else "  FAIL  ") + what + ("" if ok else "   " + str(detail)))
    if not ok:
        failed.append(what)

LIST = """4 Llanowar Elves
4 Elvish Mystic
4 Grizzly Bears
4 Giant Growth
4 Rancor
4 Garruk's Companion
4 Leatherback Baloth
4 Kalonian Tusker
4 Runeclaw Bear
24 Forest
"""

send({"type": "hello", "protocol": "0.3", "client": "constructed-game-test"})
welcome = wait("welcome")
check("the engine offers 60-card formats", "Modern" in welcome.get("constructedFormats", []), welcome.get("constructedFormats"))

send({"type": "list_decks"})
if any(d["id"] == "con:Sixty test deck" for d in wait("decks")["decks"]):
    send({"type": "delete_deck", "id": "con:Sixty test deck"})      # left over from a run that was cut short
    time.sleep(0.5)
send({"type": "editor_open", "kind": "constructed", "format": "Freeform", "name": "Sixty test deck", "text": LIST})
d = wait("editor")["deck"]
check("the list makes a legal 60-card deck", d["counts"]["main"] == 60 and d["legal"], (d["counts"], d["problems"]))
send({"type": "editor_save"})
e = wait("editor")
deck_id = e.get("saved")
check("saved as a 60-card deck", bool(deck_id) and deck_id.startswith("con:"), deck_id)
send({"type": "editor_close"})

send({"type": "start_game", "deck": deck_id, "opponentDeck": None})
g = wait("game_starting", 120)
print("  game:", g.get("yourDeck"), "vs", g.get("opponentDeck"))
check("the duel uses my deck", "Sixty test deck" in str(g.get("yourDeck")), g.get("yourDeck"))

turn, latest, first, last, start = 0, None, None, None, time.time()
while turn < TURNS and time.time() - start < 150:
    m = recv(0.4)
    if m is None:
        # silence: the game is waiting on us. Press whichever button the prompt offers.
        if latest is None:
            continue
        g, p, latest = latest["game"], latest["prompt"], None
        pick = [c for pl in g["players"] for z in pl["zones"].values() for c in z if c.get("selectable") and not c.get("chosen")]
        if pick and p.get("selectMax", 0) > 0 and not p["ok"]["enabled"]:
            send({"type": "action", "action": "select_card", "cardId": pick[0]["id"]})    # e.g. discarding down to seven
        elif p["ok"]["enabled"]:
            send({"type": "action", "action": "ok"})
        elif p["cancel"]["enabled"]:
            send({"type": "action", "action": "cancel"})
        continue
    t = m["type"]
    if t == "state":
        latest = m
        last = m["game"]
        first = first or last
        if last["turn"] != turn:
            turn = last["turn"]
            print("  turn", turn, {p["name"]: p["life"] for p in last["players"]})
    elif t == "request":
        opts = m.get("options", [])
        if m["kind"] == "choose":
            n = max(m.get("min", 0), 1 if opts and m.get("max", 1) != 0 else 0)
            ans = {"choices": list(range(min(n, len(opts))))}
        elif m["kind"] == "order":
            ans = {"choices": list(range(len(opts)))}
        elif m["kind"] == "confirm":
            ans = {"value": True}
        elif m["kind"] == "text":
            ans = {"value": m.get("initial") or "0"}
        else:
            ans = {"auto": True}
        send({"type": "answer", "requestId": m["requestId"], **ans})
    elif t == "game_over":
        break
    elif t == "error":
        print("  server error:", m.get("message"))

check("the game reached turn " + str(TURNS), turn >= TURNS, turn)
if first:
    lives = [p["life"] for p in first["players"]]
    check("a duel of two players starting at 20 life", lives == [20, 20], lives)
    me = next((p for p in first["players"] if p.get("isYou")), first["players"][0])
    sizes = me.get("zoneSizes", {})
    check("my library and hand hold the 60 cards", sizes.get("library", 0) + sizes.get("hand", 0) == 60, sizes)
    check("nothing sits in the command zone", len(me["zones"].get("Command", [])) == 0, me["zones"].get("Command"))

send({"type": "action", "action": "concede"})
time.sleep(1.0)
send({"type": "delete_deck", "id": deck_id})
time.sleep(0.5)
print("\n" + ("ALL PASSED" if not failed else str(len(failed)) + " FAILED: " + "; ".join(failed)))
sys.exit(1 if failed else 0)
