"""The Play queues against the AI (Standard, Alchemy, Historic, Pioneer and Timeless Play, and Commander Play):
saves two 60-card decks, checks the legality the deck list reports for each queue format, checks that a deck
that breaks a format is refused, and starts a game in each format (the AI brings a deck of that format).

Usage:  python tools/play_formats_test.py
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


FORMATS = ["Standard", "Alchemy", "Historic", "Pioneer", "Timeless"]

def save(name, text):
    send({"type": "editor_open", "kind": "constructed", "format": "Freeform", "name": name, "text": text})
    wait("editor")
    send({"type": "editor_save"})
    deck_id = wait("editor").get("saved")
    send({"type": "editor_close"})
    return deck_id

def start(msg):
    """game_starting, or the error's message."""
    send(msg)
    end = time.time() + 180
    while time.time() < end:
        m = recv(max(0.1, end - time.time()))
        if m is None:
            break
        if m["type"] == "game_starting":
            return m
        if m["type"] == "error":
            return m.get("message")
    raise SystemExit("no answer to start_game")

def stop():
    """Concedes once the game is under way, and waits for it to end."""
    end = time.time() + 90
    while time.time() < end:
        m = recv(max(0.1, end - time.time()))
        if m is None or m["type"] in ("state", "request"):
            break
    send({"type": "action", "action": "concede"})
    end = time.time() + 30
    while time.time() < end:
        m = recv(max(0.1, end - time.time()))
        if m is None or m["type"] == "game_over":
            break

send({"type": "hello", "protocol": "0.3", "client": "play-formats-test"})
wait("welcome")
send({"type": "list_decks"})
for d in wait("decks")["decks"]:
    if d["id"] in ("con:Forest test deck", "con:Bolt test deck"):
        send({"type": "delete_deck", "id": d["id"]})
        time.sleep(0.5)
forest = save("Forest test deck", "60 Forest\n")
bolt = save("Bolt test deck", "4 Lightning Bolt\n56 Mountain\n")
send({"type": "list_decks"})
decks = {d["id"]: d for d in wait("decks")["decks"]}
lf = decks[forest].get("legality", {})
lb = decks[bolt].get("legality", {})
print("  Forest deck:", lf)
print("  Bolt deck:", lb)
check("a deck of basics is legal in every queue format", sorted(lf) == sorted(FORMATS) and all(v == "" for v in lf.values()), lf)
check("Lightning Bolt is legal in Timeless only", lb.get("Timeless") == "" and all(lb.get(f) for f in ("Standard", "Alchemy", "Historic", "Pioneer")), lb)
check("Commander decks carry no 60-card legality", all("legality" not in d for d in decks.values() if d.get("kind") != "constructed"))

r = start({"type": "start_game", "deck": bolt, "format": "Standard"})
check("a deck that breaks Standard is refused", isinstance(r, str) and r.startswith("Your deck isn't legal in Standard"), r)
r = start({"type": "start_game", "deck": forest, "format": "Commander"})
check("Commander Play refuses a 60-card deck", isinstance(r, str) and "Commander deck" in r, r)
r = start({"type": "start_game", "deck": forest, "format": "Vintage"})
check("an unknown queue format is refused", isinstance(r, str), r)

for f in FORMATS:
    t0 = time.time()
    g = start({"type": "start_game", "deck": forest, "format": f, "opponentDeck": None})
    ok = isinstance(g, dict) and g.get("format") == f and g.get("gameType") == "Constructed"
    print("  %s: %s vs %s (%.1f s)" % (f, g.get("yourDeck") if ok else g, g.get("opponentDeck") if ok else "", time.time() - t0))
    if ok:
        print("        AI cards:", ", ".join(sorted({c["name"] for c in g.get("opponentCards", [])}))[:160])
    check(f + " Play starts a 60-card game against the AI", ok, g)
    if ok:
        stop()

g = start({"type": "start_game", "deck": bolt, "format": "Timeless", "opponentDeck": bolt})
check("an AI deck picked by hand that is legal in the format is kept", isinstance(g, dict) and g.get("opponentDeck") == "Bolt test deck", g)
if isinstance(g, dict):
    stop()
g = start({"type": "start_game", "deck": forest, "format": "Standard", "opponentDeck": bolt})
check("an AI deck picked by hand that breaks the format is swapped for a legal one", isinstance(g, dict) and g.get("opponentDeck") != "Bolt test deck", g)
if isinstance(g, dict):
    stop()

cmd = next((d for d in decks.values() if d.get("kind") == "commander" and not d.get("problem")), None)
if cmd:
    g = start({"type": "start_game", "deck": cmd["id"], "format": "Commander"})
    check("Commander Play starts a Commander game", isinstance(g, dict) and g.get("format") == "Commander" and g.get("gameType") == "Commander", g)
    if isinstance(g, dict):
        stop()

for i in (forest, bolt):
    send({"type": "delete_deck", "id": i})
time.sleep(0.5)
print("\n" + ("ALL PASSED" if not failed else str(len(failed)) + " FAILED: " + "; ".join(failed)))
sys.exit(1 if failed else 0)
