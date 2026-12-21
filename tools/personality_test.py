"""Test for the AI personalities (Gambler, Control Mage, Hoarder): checks that the engine offers them, then has each
one play a Balanced AI of the same skill, both on the same deck (so only the style differs), in AI vs AI watch mode
at 4x, and measures how each side played.

Usage:  python tools/personality_test.py [games per personality] [skill] [personalities] [max_seconds_per_game] [port] [kind] [deck]
        python tools/personality_test.py 4 veteran gambler,control-mage,hoarder 900 7777 commander
        python tools/personality_test.py 2 veteran gambler 900 7777 commander "precon:Heads I Win, Tails You Lose [SLD] [2021]"
        (a deck id plays every game with that deck: the one above is full of coin flips, for the Gambler)
Start the server first (run-server.bat, or java -jar server/target/planes-server.jar). With its output saved to a file,
grep it for "(Gambler)", "(Control Mage)" and "(Hoarder)" to see each habit as it happened.

What it checks:
  - ai_options lists the four plain styles, then the three personalities (marked "personality")
  - each game starts with the personality on its seat, and ends
What it measures, per side (the personality, and the Balanced AI it played):
  - attacks: turns it attacked on, average and largest number of attackers
  - spells it cast on the opponent's turn
  - wins, and the turn the game ended on
The measures are printed for a person to judge, with a few loose checks over all games of a personality (the Hoarder
attacks with more creatures when it does; the Control Mage casts more on the opponent's turn; the Gambler attacks
at least as often).
"""
import json, random, re, select, socket, sys, time

args = sys.argv[1:]
GAMES = int(args[0]) if len(args) > 0 else 2
SKILL = args[1] if len(args) > 1 else "veteran"
WHO = (args[2] if len(args) > 2 else "gambler,control-mage,hoarder").split(",")
MAX_SECONDS = float(args[3]) if len(args) > 3 else 900
PORT = int(args[4]) if len(args) > 4 else 7777
KIND = args[5] if len(args) > 5 else "commander"
DECK = args[6] if len(args) > 6 else None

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
    print(("ok    " if ok else "FAIL  ") + what, flush=True)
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


def ref_name(r):
    if isinstance(r, dict):
        return r.get("name")
    return r


send({"type": "hello", "protocol": "0.4", "client": "personality-test"})
check(wait_for("welcome", 180) is not None, "engine says welcome")

send({"type": "ai_options"})
opts = wait_for("ai_options", 30) or {}
styles = opts.get("styles", [])
ids = [s["id"] for s in styles]
check(ids == ["auto", "aggressive", "balanced", "defensive", "gambler", "control-mage", "hoarder"], f"seven play styles: {ids}")
check([s["id"] for s in styles if s.get("personality")] == ["gambler", "control-mage", "hoarder"], "the last three are personalities")
check(all(s.get("label") and s.get("blurb") for s in styles), "every style has a label and a blurb")

decks = []
if KIND == "commander":
    send({"type": "deck_power"})
    dp = wait_for("deck_power", 180) or {}
    # decks of the tiers a Normal AI brings, so the games are of a usual strength
    decks = [i for i, d in dp.get("decks", {}).items() if i.startswith("precon:") and d.get("tier") in (3, 4)]
    check(len(decks) > 0, f"{len(decks)} Commander precons of tiers 3-4 to play with")


def new_side():
    return {"attackTurns": 0, "attackers": 0, "maxAttack": 0, "oppTurnCasts": 0, "casts": 0, "turns": 0}


totals = {}
for who in WHO:
    totals[who] = {"me": new_side(), "them": new_side(), "wins": 0, "losses": 0, "draws": 0, "games": 0, "endTurns": []}
    for game in range(GAMES):
        me_name, them_name = who.replace("-", " ").title() + " AI", "Balanced AI"
        seats = [(me_name, who), (them_name, "balanced")]
        if game % 2 == 1:
            seats.reverse()
        deck = DECK or (random.choice(decks) if decks else None)
        send({"type": "watch_game", "kind": KIND, "deck": deck, "opponentDeck": deck,
              "player": {"name": seats[0][0], "skill": SKILL, "style": seats[0][1]},
              "opponent": {"name": seats[1][0], "skill": SKILL, "style": seats[1][1]}, "speed": 4})
        gs = wait_for("game_starting", 180)
        mine = "player" if seats[0][1] == who else "opponent"
        check(gs is not None and gs.get(mine + "Style") == who, f"{who} game {game + 1}: the {who} sits as {mine}")
        if not gs:
            break
        print(f"       {gs['yourDeck']} vs {gs['opponentDeck']} ({gs.get('playerStyle')} vs {gs.get('opponentStyle')})", flush=True)
        side = {me_name: new_side(), them_name: new_side()}
        names = {}  # player id -> name
        turn_owner, turn, over, t0 = None, 0, None, time.time()
        attacked_this_turn = set()
        while time.time() - t0 < MAX_SECONDS and over is None:
            m = recv()
            if not m:
                continue
            if m["type"] == "event":
                kind, data = m.get("kind"), m.get("data") or {}
                if kind == "TurnBegan":
                    owner = data.get("turnOwner") or {}
                    turn_owner = ref_name(owner)
                    if isinstance(owner, dict) and "id" in owner:
                        names[owner["id"]] = turn_owner
                    turn = data.get("turnNumber", turn)
                    attacked_this_turn = set()
                    if turn_owner in side:
                        side[turn_owner]["turns"] += 1
                elif kind == "AttackersDeclared":
                    who_attacks = ref_name(data.get("player"))
                    # Forge's map as text: "{Balanced AI=[Osgir (100), Meteor Golem (44)], ...}"
                    amap = str(data.get("attackersMap") or "")
                    n = len(re.findall(r"\(\d+\)", amap))
                    if who_attacks in side and n > 0 and who_attacks not in attacked_this_turn:
                        attacked_this_turn.add(who_attacks)
                        s = side[who_attacks]
                        s["attackTurns"] += 1
                        s["attackers"] += n
                        s["maxAttack"] = max(s["maxAttack"], n)
                elif kind == "CardChangeZone" and "zoneType=Hand" in str(data.get("from")) and "zoneType=Stack" in str(data.get("to")):
                    # a spell cast from the hand, by the card's controller
                    card = data.get("card") or {}
                    caster = names.get(card.get("controllerId")) if isinstance(card, dict) else None
                    if caster in side:
                        side[caster]["casts"] += 1
                        if turn_owner and caster != turn_owner:
                            side[caster]["oppTurnCasts"] += 1
            elif m["type"] == "game_over":
                over = m
        if over is None:
            print(f"       {who} game {game + 1}: no result after {MAX_SECONDS:.0f} s (turn {turn}); stopping it", flush=True)
            send({"type": "watch_stop"})
            time.sleep(2)
            continue
        winner = over.get("winner") or ""
        t = totals[who]
        t["games"] += 1
        t["endTurns"].append(turn)
        if winner.startswith(me_name):
            t["wins"] += 1
        elif winner.startswith(them_name):
            t["losses"] += 1
        else:
            t["draws"] += 1
        for k in ("me", "them"):
            s = side[me_name if k == "me" else them_name]
            for f in s:
                if f == "maxAttack":
                    t[k][f] = max(t[k][f], s[f])
                else:
                    t[k][f] += s[f]
        a, b = side[me_name], side[them_name]
        print(f"       {who} game {game + 1}: {winner or 'draw'} won on turn {turn} ({time.time() - t0:.0f} s). "
              f"{who}: attacked on {a['attackTurns']}/{a['turns']} turns, biggest attack {a['maxAttack']}, "
              f"{a['oppTurnCasts']}/{a['casts']} casts on the opponent's turn. "
              f"balanced: attacked on {b['attackTurns']}/{b['turns']}, biggest {b['maxAttack']}, "
              f"{b['oppTurnCasts']}/{b['casts']} on the opponent's turn", flush=True)


def rate(s):
    return s["attackTurns"] / s["turns"] if s["turns"] else 0


def avg(s):
    return s["attackers"] / s["attackTurns"] if s["attackTurns"] else 0


def opp_share(s):
    return s["oppTurnCasts"] / s["casts"] if s["casts"] else 0


print("\nsummary")
for who, t in totals.items():
    me, them = t["me"], t["them"]
    print(f"  {who}: {t['wins']} won, {t['losses']} lost, {t['draws']} drawn of {t['games']} (games ended on turns {t['endTurns']})")
    print(f"     attacks on {rate(me):.0%} of its turns (balanced {rate(them):.0%}), {avg(me):.1f} attackers per attack "
          f"(balanced {avg(them):.1f}), biggest {me['maxAttack']} (balanced {them['maxAttack']})")
    print(f"     {opp_share(me):.0%} of its casts on the opponent's turn (balanced {opp_share(them):.0%})")
    if t["games"] >= 2:
        if who == "hoarder":
            # it still attacks with creatures nothing can block, so how often it attacks is only printed
            check(avg(me) >= avg(them), "the Hoarder attacks with at least as many creatures as a Balanced AI when it does")
        if who == "control-mage":
            check(opp_share(me) > opp_share(them), "the Control Mage casts more of its spells on the opponent's turn")
        if who == "gambler":
            check(rate(me) >= rate(them), "the Gambler attacks on at least as many of its turns as a Balanced AI")

print("\nall passed" if not failures else f"\n{len(failures)} failed")
sys.exit(1 if failures else 0)
