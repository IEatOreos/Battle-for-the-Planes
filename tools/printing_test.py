"""Test that the engine names each card's exact printing, so the game shows the right art.

Usage:  python tools/printing_test.py
Start the server first (run-server.bat or java -jar server/target/planes-server.jar), fresh: it sets the
collection. Checks that pack cards, a precon's cards and the printings list carry the collector number
("num") and, for special versions, their style ("full art", "borderless"...); that the collection shows the
version the player opened; and that a card the player doesn't have shows as its set's regular version.
"""
import json, socket

sock = socket.create_connection(("127.0.0.1", 7777))
sock.settimeout(120)
buf = b""
failures = []


def send(o):
    sock.sendall((json.dumps(o) + "\n").encode("utf-8"))


def recv(want):
    global buf
    while True:
        while b"\n" not in buf:
            chunk = sock.recv(1 << 20)
            if not chunk:
                raise SystemExit("server closed the connection")
            buf += chunk
        line, buf = buf.split(b"\n", 1)
        m = json.loads(line)
        if m["type"] == "error":
            raise SystemExit("server error: " + m["message"])
        if m["type"] == want:
            return m


def check(what, ok, detail=""):
    print(("  ok    " if ok else "  FAIL  ") + what + ("" if ok else "   " + str(detail)))
    if not ok:
        failures.append(what)


def cards_in(o, out):
    if isinstance(o, dict):
        if "name" in o and "set" in o:
            out.append(o)
        for v in o.values():
            cards_in(v, out)
    elif isinstance(o, list):
        for v in o:
            cards_in(v, out)
    return out


send({"type": "hello", "protocol": "0.3", "client": "printing-test"})

print("Packs")
special = None
total = numbered = 0
for i in range(120):
    send({"type": "open_pack", "set": "FDN", "tag": i})
    for c in recv("pack")["cards"]:
        total += 1
        numbered += "num" in c and "img" in c
        if c.get("style") and special is None:
            special = c
check("every pack card names its printing (num and img)", numbered == total, f"{numbered}/{total}")
check("Foundations packs sometimes hold a special version (borderless)", special is not None)
if special:
    check("...and its picture is that version's own", special["img"].startswith("fdn/" + special["num"] + "/"), special)

print("Printings list")
send({"type": "card_printings", "name": "Plains"})
fdn = {(p["number"], p.get("style")) for p in recv("printings")["printings"] if p["set"] == "FDN"}
check("each version within a set is listed (FDN Plains 272, 273 and full-art 282)",
      {("272", None), ("273", None), ("282", "full art")} <= fdn, fdn)

print("Precon")
send({"type": "editor_open", "id": "precon:Tricky Terrain [M3C] [2024]"})
deck = cards_in(recv("editor"), [])
check("every card in a precon names its printing", all("num" in c for c in deck), [c["name"] for c in deck if "num" not in c][:5])
check("the precon's full-art Island is kept as full art",
      any(c["name"] == "Island" and c.get("style") == "full art" for c in deck))

print("Collection")
send({"type": "collection", "cards": {"Kiora, the Rising Tide": 1, "Llanowar Elves": 1},
      "printings": {"Kiora, the Rising Tide": "FDN#309", "Llanowar Elves": "FDN"}})
send({"type": "editor_open", "kind": "constructed", "format": "Standard", "name": "Printing test"})
recv("editor")


def search(name, unowned=False):
    send({"type": "card_search", "text": name, "tag": 1, "unowned": unowned, "legalOnly": False})
    return [c for c in recv("cards")["cards"] if c["name"] == name]


kiora = search("Kiora, the Rising Tide")
check("an opened borderless card shows as borderless", kiora and kiora[0].get("num") == "309" and kiora[0].get("style") == "borderless", kiora)
elves = search("Llanowar Elves")
check("a card owned from a set shows that set's regular version", elves and elves[0]["set"] == "FDN" and not elves[0].get("style"), elves)
send({"type": "editor_op", "op": "add", "card": "Kiora, the Rising Tide", "set": "FDN#309", "section": "main"})
added = [c for c in cards_in(recv("editor"), []) if c["name"] == "Kiora, the Rising Tide"]
check("adding it puts that exact version in the deck", added and added[0].get("num") == "309", added)
send({"type": "collection", "cards": None})

print()
print("ALL PASSED" if not failures else f"{len(failures)} FAILED: " + "; ".join(failures))
raise SystemExit(1 if failures else 0)
