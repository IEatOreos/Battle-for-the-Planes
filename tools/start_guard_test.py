"""Checks that the engine refuses a start_game whose deck can't be played, instead of quietly dealing you a
random ready-made deck: a deck id that doesn't exist (deleted meanwhile, or stale), a 60-card deck at a
four-player Commander table, and one of your decks with cards you haven't earned. Then checks that a deck that
is fine still starts. Makes one 60-card test deck and deletes it again.

Usage:  python tools/start_guard_test.py
Start the server first (server/run-server.bat or java -jar server/target/planes-server.jar).
"""
import json, select, socket, sys, time

sock = socket.create_connection(("127.0.0.1", 7777))
buf = b""
failed = []

def send(o):
    sock.sendall((json.dumps(o) + "\n").encode("utf-8"))

def recv(timeout):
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

def first_of(kinds, timeout=60.0):
    """The first message of one of these types, or None."""
    end = time.time() + timeout
    while time.time() < end:
        m = recv(max(0.1, end - time.time()))
        if m is None:
            return None
        if m["type"] in kinds:
            return m
    return None

def check(what, ok, detail=""):
    print(("  ok    " if ok else "  FAIL  ") + what + ("" if ok else "   " + str(detail)))
    if not ok:
        failed.append(what)

def refused(msg, words):
    send(msg)
    m = first_of(("error", "game_starting"), 30)
    return m is not None and m["type"] == "error" and words in m.get("message", ""), m

send({"type": "hello", "protocol": "0.3", "client": "start-guard-test"})
first_of(("welcome",))
send({"type": "collection", "cards": None})     # no collection limit while the deck is made
first_of(("decks",))

ok, m = refused({"type": "start_game", "deck": "my:No Such Deck Anywhere", "opponentDeck": None}, "couldn't be found")
check("a Commander deck id that doesn't exist is refused, not swapped for a random deck", ok, m)
ok, m = refused({"type": "start_game", "deck": "con:No Such Deck Anywhere", "opponentDeck": None}, "couldn't be found")
check("a 60-card deck id that doesn't exist is refused (it used to start a random Commander deck)", ok, m)

NAME = "Start guard test deck"
send({"type": "list_decks"})
if any(d["id"] == "con:" + NAME for d in first_of(("decks",))["decks"]):
    send({"type": "delete_deck", "id": "con:" + NAME})
    time.sleep(0.5)
send({"type": "editor_open", "kind": "constructed", "format": "Freeform", "name": NAME,
      "text": "4 Llanowar Elves\n4 Grizzly Bears\n4 Giant Growth\n4 Rancor\n4 Runeclaw Bear\n40 Forest\n"})
first_of(("editor",))
send({"type": "editor_save"})
saved = first_of(("editor",)).get("saved")
send({"type": "editor_close"})
check("the test deck is saved", saved == "con:" + NAME, saved)
try:
    ok, m = refused({"type": "start_game", "deck": saved, "opponents": [{"name": "A"}, {"name": "B"}, {"name": "C"}]}, "needs a Commander deck")
    check("a 60-card deck at a four-player Commander table is refused", ok, m)

    send({"type": "collection", "cards": {"Forest": 0}})        # nothing earned yet (basic lands are free)
    first_of(("decks",))
    ok, m = refused({"type": "start_game", "deck": saved, "opponentDeck": None}, "20 cards you haven't earned")
    check("a deck of yours with cards you haven't earned is refused", ok, m)

    send({"type": "collection", "cards": None})
    first_of(("decks",))
    send({"type": "start_game", "deck": saved, "opponentDeck": None})
    m = first_of(("error", "game_starting"), 120)
    check("the same deck starts once its cards are there", m is not None and m["type"] == "game_starting" and NAME in m.get("yourDeck", ""), m and m.get("message"))
finally:
    send({"type": "delete_deck", "id": "con:" + NAME})
    time.sleep(1)

print("ALL CHECKS PASSED" if not failed else str(len(failed)) + " CHECK(S) FAILED")
sys.exit(1 if failed else 0)
