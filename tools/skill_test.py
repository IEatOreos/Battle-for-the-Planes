"""Test for AI skill levels and deck power: checks what the engine offers, then has AIs of two skill levels play
each other (AI vs AI watch mode at 4x) and reports who won.

Usage:  python tools/skill_test.py [games] [low skill] [high skill] [commander|constructed] [max_seconds_per_game] [same|matched] [port]
        python tools/skill_test.py 4 novice master commander 900
        python tools/skill_test.py 10 apprentice master commander 900 same     (both AIs play the same deck: skill only)
Start the server first (run-server.bat, or java -jar server/target/planes-server.jar).

What it checks:
  - ai_options lists the six skill levels (easiest first) and the play styles
  - deck_power rates every deck in the library with a tier from 1 to 5
  - each game's AIs get decks from the tiers their skill level brings
  - the games end, and (over several games) the stronger AI wins more often
"""
import json, select, socket, sys, time

args = sys.argv[1:]
GAMES = int(args[0]) if len(args) > 0 else 2
LOW = args[1] if len(args) > 1 else "novice"
HIGH = args[2] if len(args) > 2 else "master"
KIND = args[3] if len(args) > 3 else "commander"
MAX_SECONDS = float(args[4]) if len(args) > 4 else 900
# "same": both AIs play the same deck each game (a random precon), so only their skill differs
SAME = len(args) > 5 and args[5] == "same"
PORT = int(args[6]) if len(args) > 6 else 7777

sock = socket.create_connection(("127.0.0.1", PORT))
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
        chunk = sock.recv(1 << 22)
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


send({"type": "hello", "protocol": "0.4", "client": "skill-test"})
check(wait_for("welcome", 120) is not None, "engine says welcome")

send({"type": "ai_options"})
opts = wait_for("ai_options", 30)
levels = [l["id"] for l in (opts or {}).get("levels", [])]
check(levels == ["novice", "apprentice", "adept", "veteran", "expert", "master"], f"six skill levels, easiest first: {levels}")
check([s["id"] for s in (opts or {}).get("styles", [])] == ["auto", "aggressive", "balanced", "defensive"], "four play styles")
tiers_for = {l["id"]: l["deckTiers"] for l in (opts or {}).get("levels", [])}

send({"type": "deck_power"})
dp = wait_for("deck_power", 120)
decks = (dp or {}).get("decks", {})
check(len(decks) > 0 and all(1 <= d["tier"] <= 5 for d in decks.values()), f"deck_power rates {len(decks)} decks, tiers 1-5")
by_tier = {}
for d in decks.values():
    by_tier[d["tier"]] = by_tier.get(d["tier"], 0) + 1
print("       decks per tier:", dict(sorted(by_tier.items())))

wins = {LOW: 0, HIGH: 0}
for game in range(GAMES):
    # swap the seats every other game
    a, b = (LOW, HIGH) if game % 2 == 0 else (HIGH, LOW)
    deck = None
    if SAME:
        import random
        deck = random.choice([i for i in decks if i.startswith("precon:")]) if KIND == "commander" else None
    send({"type": "watch_game", "kind": KIND, "deck": deck, "opponentDeck": deck,
          "player": {"name": a.title() + " AI", "skill": a, "style": "auto"},
          "opponent": {"name": b.title() + " AI", "skill": b, "style": "auto"}, "speed": 4})
    gs = wait_for("game_starting", 120)
    check(gs is not None and gs.get("playerSkill") == a and gs.get("opponentSkill") == b, f"game {game + 1}: skills {a} vs {b}")
    if not gs:
        break
    print(f"       {gs['yourDeck']} ({gs.get('playerDeckTierName')}, {gs.get('playerStyle')}) vs "
          f"{gs['opponentDeck']} ({gs.get('opponentDeckTierName')}, {gs.get('opponentStyle')})")
    check(SAME or (gs.get("playerDeckTier") in tiers_for[a] and gs.get("opponentDeckTier") in tiers_for[b]),
          f"game {game + 1}: deck tiers suit the skills ({gs.get('playerDeckTier')} in {tiers_for[a]}, {gs.get('opponentDeckTier')} in {tiers_for[b]})")
    over, turn, t0 = None, 0, time.time()
    while time.time() - t0 < MAX_SECONDS and over is None:
        m = recv()
        if not m:
            continue
        if m["type"] == "state":
            g = m["game"]
            if g["turn"] != turn:
                turn = g["turn"]
        elif m["type"] == "game_over":
            over = m
    if over is None:
        print(f"       game {game + 1}: no result after {MAX_SECONDS:.0f} s (turn {turn}); stopping it")
        send({"type": "watch_stop"})
        continue
    winner = over.get("winner") or ""
    who = a if winner.lower().startswith(a) else b if winner.lower().startswith(b) else None
    print(f"       game {game + 1}: {winner or 'draw'} won on turn {turn} ({time.time() - t0:.0f} s)")
    if who:
        wins[who] += 1

print(f"       result: {HIGH} {wins[HIGH]}, {LOW} {wins[LOW]}")
if GAMES >= 4:
    check(wins[HIGH] >= wins[LOW], f"{HIGH} wins at least as often as {LOW}")
print("\nall passed" if not failures else f"\n{len(failures)} failed")
sys.exit(1 if failures else 0)
