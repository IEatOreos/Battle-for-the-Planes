"""AI vs AI games in bulk: makes the list of games, runs them on several cores, and sums up who won and the misplays.

    python tools/arena.py decks FILE                          every deck with its tier (needs the built engine)
    python tools/arena.py make GAMES --decks FILE --pairs 75 --a none --b all [--seed 1] [--skill expert] [--kinds commander,constructed]
    python tools/arena.py run GAMES OUT [--workers 4] [--minutes 15]
    python tools/arena.py report OUT [OUT...] [--examples KIND]

A pair is one deal played twice with the same deck on both sides: the second time the arms trade seats, so each arm gets
the other's cards and the other's place in the turn order. The luck of the draw mostly cancels out, which makes 100 games
tell about as much as 250 unrelated ones. An arm is a list of "senses" (planes.server.ai.PlaySense): none, all, on, or
names joined with +. The report always calls the first arm A and the second B, whatever seat they had.
"""
import argparse, collections, glob, json, math, os, random, subprocess, sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
JAR = os.path.join(ROOT, "server", "target", "planes-server.jar")


def classpath():
    return os.environ.get("ARENA_CP", JAR)


def make(a):
    decks = [json.loads(l) for l in open(a.decks, encoding="utf-8")]
    rnd = random.Random(a.seed)
    kinds = a.kinds.split(",")
    tiers = [int(t) for t in a.tiers.split(",")]
    if a.having:  # only decks with enough of the cards named in this file
        want = {l.strip() for l in open(a.having, encoding="utf-8") if l.strip()}
        decks = [d for d in decks if sum(int(c.split(" ", 1)[0]) for c in d["cards"] if c.split(" ", 1)[1] in want) >= a.at_least]
        print(len(decks), "decks have", a.at_least, "or more of the", len(want), "cards")
    pools = {k: [d["id"] for d in decks if d["kind"] == k and d["tier"] in tiers] for k in kinds}
    for p in pools.values():
        rnd.shuffle(p)
    n = 0
    with open(a.games, "w", encoding="utf-8") as f:
        for i in range(a.pairs):
            kind = kinds[i % len(kinds)]
            if not pools[kind]:
                continue
            deck = pools[kind][(i // len(kinds)) % len(pools[kind])]
            seed = rnd.randrange(1 << 30)
            arm = lambda senses, skill, extra: {"senses": senses, "skill": skill, "style": a.style, **json.loads(extra)}
            arms = [arm(a.a, a.skill, a.extra_a), arm(a.b, a.skill_b or a.skill, a.extra_b)]
            for swap in (0, 1):
                f.write(json.dumps({"id": f"{a.prefix}{i:04d}-{swap}", "kind": kind, "deckA": deck, "deckB": deck, "first": (i // len(kinds)) % 2,
                                    "seed": seed, "swapped": bool(swap), "armA": arms[swap], "armB": arms[1 - swap]}) + "\n")
                n += 1
    print(n, "games written to", a.games)


def run(a):
    os.makedirs(a.out, exist_ok=True)
    procs = []
    for w in range(a.workers):
        log = open(os.path.join(a.out, f"worker-{w}.log"), "ab")
        procs.append(subprocess.Popen(["java", "-Xmx2600m", "-XX:+UseSerialGC", "-cp", classpath(), "planes.server.BotArena", "--games", a.games,
                                       "--out", a.out, "--minutes", str(a.minutes)], stdout=log, stderr=log, cwd=ROOT))
    for p in procs:
        p.wait()


def load(outs):
    rows = []
    for o in outs:
        for f in glob.glob(os.path.join(o, "results-*.jsonl")):
            rows += [unswap(json.loads(l)) for l in open(f, encoding="utf-8")]
    return rows


def unswap(r):
    """The arms traded seats: name them by arm again."""
    if r.get("swapped"):
        other = {"A": "B", "B": "A", "Bot A": "Bot B", "Bot B": "Bot A"}
        r["result"] = other.get(r["result"], r["result"])
        r["first"] = 1 - r["first"]
        for k in ("arm", "end"):
            r[k + "A"], r[k + "B"] = r.get(k + "B"), r.get(k + "A")
        r["seats"] = {other[k]: v for k, v in r.get("seats", {}).items()}
        for m in r.get("misplays", []):
            m["who"] = other.get(m["who"], m["who"])
    return r


def pairs(rows):
    """Both games of each mirrored deal, as arm B's wins (0, 1 or 2)."""
    by = collections.defaultdict(list)
    for r in rows:
        if "swapped" in r and r["result"] in "AB":
            by[r["id"].rsplit("-", 1)[0]].append(r["result"] == "B")
    return [sum(v) for v in by.values() if len(v) == 2]


def wilson(w, n):
    if not n:
        return 0.0, 1.0
    z, p = 1.96, w / n
    mid, half = p + z * z / (2 * n), z * math.sqrt(p * (1 - p) / n + z * z / (4 * n * n))
    return (mid - half) / (1 + z * z / n), (mid + half) / (1 + z * z / n)


def report(a):
    rows = load(a.outs)
    print(len(rows), "games;", dict(collections.Counter(r["result"] for r in rows)))
    done = [r for r in rows if "seconds" in r]
    if done:
        print("average seconds", round(sum(r["seconds"] for r in done) / len(done)), " turns", round(sum(r["turns"] for r in done) / len(done), 1))
    print("first player won", sum((r["result"] == "A") == (r["first"] == 0) for r in rows if r["result"] in "AB"), "of",
          sum(r["result"] in "AB" for r in rows))
    for kind in sorted({r["kind"] for r in rows}) + ["all"]:
        sub = [r for r in rows if r["result"] in "AB" and kind in (r["kind"], "all")]
        wins = sum(r["result"] == "B" for r in sub)
        lo, hi = wilson(wins, len(sub))
        print(f"  {kind}: arm B won {wins} of {len(sub)} = {100 * wins / max(1, len(sub)):.0f}% (95% range {100 * lo:.0f}-{100 * hi:.0f}%)")
    both = pairs(rows)
    if len(both) > 1:
        n, mean = len(both), sum(both) / len(both) / 2
        half = 1.96 * math.sqrt(sum((w / 2 - mean) ** 2 for w in both) / (n - 1) / n)
        print(f"  mirrored deals: {both.count(2)} won twice by B, {both.count(1)} split, {both.count(0)} won twice by A;"
              f" arm B {100 * mean:.0f}% (95% range {100 * (mean - half):.0f}-{100 * (mean + half):.0f}%)")
    acted = [r for r in rows if r["result"] in "AB" and r.get("sensesUsed")]
    if acted:
        print(f"  games in which a sense changed something: {len(acted)}, arm B won {sum(r['result'] == 'B' for r in acted)}")
    for side in "AB":
        kinds, games, seats = collections.Counter(), collections.defaultdict(set), collections.Counter()
        unchecked = collections.Counter()
        for r in done:
            for k, v in r.get("seats", {}).get("Bot " + side, {}).items():
                seats[k] += v
            for m in r.get("misplays", []):
                if m["who"] == "Bot " + side:
                    if m.get("unchecked"):
                        unchecked[m["card"] + ": " + m["kind"]] += 1
                        continue
                    kinds[m["kind"]] += 1
                    games[m["kind"]].add(r["id"])
        n = max(1, len(done))
        arms = {r["arm" + side]["senses"] for r in done}
        print(f"\nBot {side} ({', '.join(sorted(arms))}): unspent mana {seats['unspent']} of {seats['mana']} "
              f"({100 * seats['unspent'] / max(1, seats['mana']):.0f}%), turns with an unused play {seats['turnsWithUnusedPlay']} of {seats['turns']}")
        for k, c in kinds.most_common():
            print(f"   {k:24} {c:5}   per game {c / n:.2f}   in {100 * len(games[k]) / n:.0f}% of games")
        if unchecked:
            print("   unchecked cards:", dict(unchecked.most_common(12)))
    used = collections.Counter()
    for r in done:
        for k, v in r.get("sensesUsed", {}).items():
            used[k] += v
    if used:
        print("\nDecisions changed:", dict(used))
    if a.examples:
        shown = 0
        for r in done:
            for m in r.get("misplays", []):
                if m["kind"] == a.examples:
                    print(r["id"], m["who"], "turn", m["turn"], m.get("card", ""), m["detail"], m.get("why", ""))
                    shown += 1
                    if shown >= a.limit:
                        return


p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
s = p.add_subparsers(dest="cmd", required=True)
q = s.add_parser("decks"); q.add_argument("file")
q = s.add_parser("make"); q.add_argument("games"); q.add_argument("--decks", required=True); q.add_argument("--pairs", type=int, default=75)
q.add_argument("--a", default="none"); q.add_argument("--b", default="all"); q.add_argument("--seed", type=int, default=1)
q.add_argument("--skill", default="expert"); q.add_argument("--skill-b", default=None); q.add_argument("--style", default="auto")
q.add_argument("--kinds", default="commander,constructed"); q.add_argument("--tiers", default="3,4,5"); q.add_argument("--prefix", default="")
q.add_argument("--having", help="a file of card names: only decks that play them"); q.add_argument("--at-least", type=int, default=1)
q.add_argument("--extra-a", default="{}", help='more of the arm, as JSON: {"max":false,"props":{"FLAT_MC_ATTACK":"true"}}'); q.add_argument("--extra-b", default="{}")
q = s.add_parser("run"); q.add_argument("games"); q.add_argument("out"); q.add_argument("--workers", type=int, default=4); q.add_argument("--minutes", type=int, default=15)
q = s.add_parser("report"); q.add_argument("outs", nargs="+"); q.add_argument("--examples"); q.add_argument("--limit", type=int, default=25)
a = p.parse_args()
if a.cmd == "decks":
    sys.exit(subprocess.call(["java", "-Xmx2g", "-cp", classpath(), "planes.server.BotArena", "--decks", os.path.abspath(a.file)], cwd=ROOT))
{"make": make, "run": run, "report": report}[a.cmd](a)
