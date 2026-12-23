"""AI vs AI games in bulk: makes the list of games, runs them on several cores, and sums up who won and the misplays.

    python tools/arena.py decks FILE                          every deck with its tier (needs the built engine)
    python tools/arena.py make GAMES --decks FILE --pairs 75 --a none --b all [--seed 1] [--skill expert] [--kinds commander,constructed]
    python tools/arena.py run GAMES OUT [--workers 4] [--minutes 15]
    python tools/arena.py report OUT [OUT...] [--examples KIND]

A pair is two games with the same deck on both sides: arm A goes first in one, arm B in the other. An arm is a list of
"senses" (planes.server.ai.PlaySense): none, all, on, or names joined with +.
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
            for first in (0, 1):
                arm = lambda senses, skill, extra: {"senses": senses, "skill": skill, "style": a.style, **json.loads(extra)}
                f.write(json.dumps({"id": f"{a.prefix}{i:04d}-{first}", "kind": kind, "deckA": deck, "deckB": deck, "first": first,
                                    "seed": seed + first, "armA": arm(a.a, a.skill, a.extra_a), "armB": arm(a.b, a.skill_b or a.skill, a.extra_b)}) + "\n")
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
            rows += [json.loads(l) for l in open(f, encoding="utf-8")]
    return rows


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
