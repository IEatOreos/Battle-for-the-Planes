"""Test for AI vs AI watch mode: starts a game between two Forge AIs and checks the speed controls and the log.

Usage:  python tools/watch_test.py [commander|constructed] [max_seconds]
Start the server first (run-server.bat, or java -jar server/target/planes-server.jar).

What it checks:
  - watch_game starts a game (game_starting, game_started and state all say "watching")
  - the prompt buttons stay off (nobody plays)
  - speed 0 pauses the game: no new events arrive while paused
  - speed 4 plays faster than speed 1 (events per second)
  - starting a second game stops the first one cleanly, and the stopped game is logged
  - the game ends with game_over carrying the log file, and the log file exists
  - watch_stop ends a game part way and nothing more arrives from it
"""
import json, os, select, socket, sys, time

KIND = sys.argv[1] if len(sys.argv) > 1 and not sys.argv[1][0].isdigit() else "commander"
MAX_SECONDS = float(sys.argv[-1]) if len(sys.argv) > 1 and sys.argv[-1][0].isdigit() else 600
sock = socket.create_connection(("127.0.0.1", 7777))
buf = b""
failures = []


def send(o):
    sock.sendall((json.dumps(o) + "\n").encode("utf-8"))


def recv(timeout=0.5):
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


def check(ok, what):
    print(("ok    " if ok else "FAIL  ") + what)
    if not ok:
        failures.append(what)


def wait_for(kind, seconds):
    end = time.time() + seconds
    while time.time() < end:
        m = recv()
        if m and m["type"] == kind:
            return m
        if m and m["type"] == "error":
            print("engine error:", m.get("message"))
    return None


def events_during(seconds):
    """Counts game events for a while; returns (events, last state)."""
    end, n, last = time.time() + seconds, 0, None
    while time.time() < end:
        m = recv(0.1)
        if not m:
            continue
        if m["type"] == "event":
            n += 1
        elif m["type"] == "state":
            last = m
        elif m["type"] == "game_over":
            return n, last, m
    return n, last, None


def start(speed):
    send({"type": "watch_game", "kind": KIND, "deck": None, "opponentDeck": None,
          "player": {"name": "Bottom AI", "profile": "Default"}, "opponent": {"name": "Top AI", "profile": "Reckless"},
          "speed": speed})


send({"type": "hello", "protocol": "0.3", "client": "watch-test"})
check(wait_for("welcome", 120) is not None, "engine says welcome")

# ---- a first game, stopped part way by starting a second
start(4)
gs = wait_for("game_starting", 60)
check(gs is not None and gs.get("watching") is True, "game_starting says watching")
if gs:
    print("      ", gs["yourDeck"], "vs", gs["opponentDeck"])
st = wait_for("game_started", 120)
check(st is not None and st.get("watching") is True and st.get("youId") is not None, "game_started has the bottom seat and watching")
n, state, over = events_during(8)
check(n > 0, f"events arrive at 4x ({n} in 8 s)")
if state:
    g = state["game"]
    check(g.get("watching") is True, "state says watching")
    p = state["prompt"]
    check(not p["ok"]["enabled"] and not p["cancel"]["enabled"], "prompt buttons are off")
    check(sum(1 for pl in g["players"] if pl["isYou"]) == 1, "one seat is drawn at the bottom")

# pause
send({"type": "watch_speed", "speed": 0})
ack = wait_for("watch_speed", 5)
check(ack is not None and ack.get("speed") == 0, "watch_speed 0 is acknowledged")
time.sleep(0.5)
while recv(0.2):
    pass  # what was already on its way
n, _, _ = events_during(4)
check(n <= 2, f"paused: no game events for 4 s (got {n})")

# speed 1 vs speed 4
send({"type": "watch_speed", "speed": 1})
n1, _, over = events_during(10)
send({"type": "watch_speed", "speed": 4})
n4, _, over4 = events_during(10)
print(f"       events in 10 s: 1x {n1}, 4x {n4}")
check(over is not None or over4 is not None or n4 > n1, "4x is faster than 1x")

# ---- a second game: the first is called off and logged
start(4)
stopped_at = time.time()
gs2 = wait_for("game_starting", 60)
check(gs2 is not None, "a second game starts over the first")
st2 = wait_for("game_started", 120)
check(st2 is not None, "the second game is shown")

over = None
deadline = time.time() + MAX_SECONDS
turn = 0
while time.time() < deadline and over is None:
    m = recv()
    if not m:
        continue
    if m["type"] == "state":
        g = m["game"]
        if g["turn"] != turn:
            turn = g["turn"]
            print(f"       turn {turn}: " + ", ".join(f"{p['name']} {p['life']}" for p in g["players"]))
    elif m["type"] == "game_over":
        over = m
    elif m["type"] == "request":
        check(False, "no question should come to the client in a watched game: " + m.get("kind", "?"))
        send({"type": "answer", "requestId": m["requestId"], "auto": True})

check(over is not None, "the game ends with game_over")
if over:
    print("      ", json.dumps(over))
    check(over.get("watching") is True, "game_over says watching")
    log = over.get("log")
    check(bool(log) and os.path.isfile(log), "the game's log file exists")
    if log and os.path.isfile(log):
        text = open(log, encoding="utf-8").read()
        check("What each AI cast and played" in text and "Play by play" in text, "the log has its sections")
        folder = os.path.dirname(log)
        stopped = [f for f in os.listdir(folder) if f.endswith(".txt") and os.path.getmtime(os.path.join(folder, f)) >= stopped_at - 5]
        check(len(stopped) >= 2, "the stopped first game has a log too")
        table = os.path.join(folder, "results.tsv")
        check(os.path.isfile(table) and "(stopped)" in open(table, encoding="utf-8").read(), "results.tsv lists both games")
        print("\n----- start of the log -----")
        print("\n".join(text.splitlines()[:60]))

# ---- watch_stop: the game is called off and the client is told
start(4)
check(wait_for("game_started", 120) is not None, "a third game starts")
events_during(3)
send({"type": "watch_stop"})
stopped = wait_for("watch_stopped", 10)
check(stopped is not None and stopped.get("logFolder"), "watch_stop answers watch_stopped with the log folder")
time.sleep(0.5)
while recv(0.2):
    pass
n, _, over = events_during(3)
check(n == 0 and over is None, f"nothing more arrives from the stopped game (got {n} events)")

print("\nALL CHECKS PASSED" if not failures else f"\n{len(failures)} CHECK(S) FAILED")
sys.exit(1 if failures else 0)
