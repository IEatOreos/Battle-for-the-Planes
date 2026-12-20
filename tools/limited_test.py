"""Limited events (Quick Draft, Sealed, Cube Draft): drafts a whole Quick Draft against the seven AI drafters,
checks the pool and the AI decks, builds a deck by hand and with Auto build, plays a few turns of an event game,
records a win once (and only once), resumes from the saved file, opens a Sealed pool and a Cube draft, and drops
all three runs.

Usage:  python tools/limited_test.py [turns]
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


def limited(msg, timeout=120.0):
    send(msg)
    end = time.time() + timeout
    while time.time() < end:
        m = recv(max(0.1, end - time.time()))
        if m is None:
            break
        if m["type"] == "limited":
            return m["event"]
        if m["type"] in ("limited_error", "error"):
            return {"error": m.get("message")}
    raise SystemExit("no answer to " + msg["type"])

send({"type": "hello", "protocol": "0.4", "client": "limited-test"})
wait("welcome")
send({"type": "limited_options"})
opts = wait("limited_options")
sets = [s["code"] for s in opts["sets"]]
print("  sets:", sets[:8], "cubes:", opts.get("cubes"), "this week:", opts.get("weeklyCube"))
check("there are sets to draft", len(sets) > 0, opts)
check("there is a cube this week", bool(opts.get("weeklyCube")), opts)

t0 = time.time()
ev = limited({"type": "limited_new", "kind": "draft", "set": sets[0]})
check("a Quick Draft starts at pack 1 pick 1", ev.get("stage") == "draft" and ev.get("round") == 1 and ev.get("pick") == 1, ev.get("error") or ev)
size = len(ev["pack"])
print("  pack of", size, ":", [c["name"] for c in ev["pack"]][:5], "...")
picks = 0
while ev.get("stage") == "draft":
    ev = limited({"type": "limited_pick", "id": ev["id"], "index": 0})
    picks += 1
    if "error" in ev:
        break
print("  drafted", picks, "picks in %.1f s" % (time.time() - t0))
check("the draft ends after three packs", ev.get("stage") == "build" and len(ev["pool"]) == picks == 3 * size, (ev.get("stage"), picks, len(ev.get("pool", []))))
check("an opponent is waiting", bool(ev.get("nextOpponent")), ev.get("nextOpponent"))
check("the deck isn't playable yet", "deckProblem" in ev, ev.get("deckProblem"))
bad = limited({"type": "limited_pick", "id": ev["id"], "index": 0})
check("no picks after the draft", "error" in bad, bad)

keys = [c["key"] for c in ev["pool"] if not c.get("basic")][:23]
ev = limited({"type": "limited_deck", "id": ev["id"], "main": keys + ["Not a card|XXX|1"], "lands": {"W": 9, "U": 8}})
check("a hand-built deck of 23 + 17 lands is 40 cards", ev.get("deckSize") == 40 and "deckProblem" not in ev, (ev.get("deckSize"), ev.get("deckProblem")))
check("a card that isn't in the pool is left out", len(ev["main"]) == 23, len(ev["main"]))
ev = limited({"type": "limited_autobuild", "id": ev["id"]})
check("Auto build makes a playable deck", ev.get("deckSize", 0) >= 40 and "deckProblem" not in ev, (ev.get("deckSize"), ev.get("deckProblem")))
print("  auto build:", len(ev["main"]), "spells,", ev["lands"])

run_id = ev["id"]
send({"type": "start_game", "limited": run_id, "opponent": {"skill": "novice"}})
g = wait("game_starting", 120)
print("  game:", g.get("yourDeck"), "vs", g.get("opponentName"), g.get("opponentDeck"))
check("the game is the event's", g.get("limited") == run_id and g.get("limitedGame") == 0, g)
check("the opponent is the next AI player", g.get("opponentName") == ev["nextOpponent"]["name"], (g.get("opponentName"), ev["nextOpponent"]))
TURNS = TURNS if len(sys.argv) > 1 else 2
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
        first = first or (last if any(p.get("zoneSizes", {}).get("library", 0) for p in last["players"]) else None)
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


check("the event game reached turn " + str(TURNS), turn >= TURNS, turn)
if first:
    lives = [p["life"] for p in first["players"]]
    check("both players start at 20 life", lives == [20, 20], lives)
    me = next((p for p in first["players"] if p.get("isYou")), first["players"][0])
    sizes = me.get("zoneSizes", {})
    check("my library and hand hold my 40+ card deck", sizes.get("library", 0) + sizes.get("hand", 0) == ev["deckSize"], (sizes, ev["deckSize"]))
send({"type": "action", "action": "concede"})
time.sleep(1.0)

ev = limited({"type": "limited_result", "id": run_id, "game": 0, "won": True})
ev = limited({"type": "limited_result", "id": run_id, "game": 0, "won": True})
check("a game is counted once", ev.get("wins") == 1 and ev.get("losses") == 0, (ev.get("wins"), ev.get("losses")))
ev = limited({"type": "limited_result", "id": run_id, "game": 1, "won": False})
check("then a loss", ev.get("wins") == 1 and ev.get("losses") == 1, (ev.get("wins"), ev.get("losses")))
again = limited({"type": "limited_get", "id": run_id})
check("the run is saved", again.get("wins") == 1 and again.get("deckSize") == ev.get("deckSize"), again)
send({"type": "limited_list"})
lst = wait("limited_list")
check("the run is listed", any(e["id"] == run_id for e in lst["events"]), lst)
ev = limited({"type": "limited_finish", "id": run_id})
check("a finished run is over", ev.get("stage") == "done" and ev.get("deckProblem") == "This event is over.", ev.get("stage"))

t0 = time.time()
players = ["Ashfall Rook", "Mira Quell", "Tobin Vane", "Sela Marsh", "Corin Pike", "Ilya Brand", "Dov Hale"]
sealed = limited({"type": "limited_new", "kind": "sealed", "set": sets[0], "players": players})
check("Sealed opens six packs at once", sealed.get("stage") == "build" and len(sealed.get("pool", [])) >= 6 * 12, (sealed.get("stage"), len(sealed.get("pool", [])), sealed.get("error")))
sealed = limited({"type": "limited_autobuild", "id": sealed["id"]})
check("a Sealed pool builds a deck", "deckProblem" not in sealed, sealed.get("deckProblem"))
check("the other seats take the players' names the client gave", (sealed.get("nextOpponent") or {}).get("name") in players, sealed.get("nextOpponent"))
print("  sealed in %.1f s:" % (time.time() - t0), len(sealed["pool"]), "cards; next opponent", sealed.get("nextOpponent"))

cube = limited({"type": "limited_new", "kind": "cube"})
check("Cube Draft starts with 15-card packs", cube.get("stage") == "draft" and len(cube.get("pack", [])) == 15, (cube.get("error"), len(cube.get("pack", []))))
names = set()
while cube.get("stage") == "draft":
    cube = limited({"type": "limited_pick", "id": cube["id"], "index": len(cube["pack"]) - 1})
    if "error" in cube:
        break
check("the cube draft finishes with 45 cards", len(cube.get("pool", [])) == 45, len(cube.get("pool", [])))
check("a cube is singleton", len({c["name"] for c in cube.get("pool", [])}) == 45, len({c["name"] for c in cube.get("pool", [])}))

for i in (run_id, sealed["id"], cube["id"]):
    send({"type": "limited_drop", "id": i})
    wait("limited_dropped")
gone = limited({"type": "limited_get", "id": run_id})
check("a dropped run is gone", "error" in gone, gone)
print("\n" + ("ALL PASSED" if not failed else str(len(failed)) + " FAILED: " + "; ".join(failed)))
sys.exit(1 if failed else 0)
