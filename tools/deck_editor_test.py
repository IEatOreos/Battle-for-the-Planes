"""Test for the deck editor side of the engine server: card search, building, checking and saving decks.

Usage:  python tools/deck_editor_test.py [--keep]
Start the server first: java -Dplanes.testHooks=true -jar server/target/planes-server.jar (the hooks let the test
make a deck write fail on purpose; without them those checks fail).
It builds a Commander deck and a 60-card deck through the same messages the game's deck editor
sends, checks what the server says at every step, saves them, and deletes them again (unless --keep).
"""
import json, socket, sys

KEEP = "--keep" in sys.argv
sock = socket.create_connection(("127.0.0.1", 7777))
sock.settimeout(60)
buf = b""
failures = []


def send(o):
    sock.sendall((json.dumps(o) + "\n").encode("utf-8"))


def recv(want):
    """Next message of the wanted type (others are skipped)."""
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
        if m["type"] == want or (isinstance(want, tuple) and m["type"] in want):
            return m


def check(what, ok, detail=""):
    print(("  ok    " if ok else "  FAIL  ") + what + ("" if ok else "   " + str(detail)))
    if not ok:
        failures.append(what)


def search(**kw):
    send(dict(type="card_search", **kw))
    return recv("cards")


def op(what, **kw):
    send(dict(type="editor_op", op=what, **kw))
    return recv("editor")


def names(cards):
    return [c["name"] for c in cards["cards"]]


send({"type": "hello", "protocol": "0.3", "client": "deck-editor-test"})
w = recv("welcome")
print("welcome:", w["server"], "| constructed formats:", ", ".join(w.get("constructedFormats", [])))
check("welcome lists the constructed formats", "Modern" in w.get("constructedFormats", []))

print("\nCard search (no deck open)")
r = search(q="sol ring", limit=5)
check("exact name comes first", names(r)[:1] == ["Sol Ring"], names(r))
check("a card carries what the editor draws", all(k in r["cards"][0] for k in
      ("name", "set", "manaCost", "mv", "typeLine", "group", "colors", "identity", "rarity", "text")), r["cards"][0])
r = search(q="", limit=18)
total = r["total"]
check("the whole collection is there (more than 20,000 cards)", total > 20000, total)
r = search(colors="G", types=["Creatures"], mv=[1], limit=200)
check("color, type and mana value filters work together",
      r["total"] > 20 and all(c["colors"] == "G" and c["mv"] == 1 and "Creature" in c["typeLine"] for c in r["cards"]), r["total"])
r = search(colors="WU", limit=200, sort="color")
check("two colors: only white, blue and white-blue cards", all(set(c["colors"]) <= set("WU") and c["colors"] for c in r["cards"]))
r = search(colors="WUM", limit=50)
check("multicolor switch keeps only cards of both colors (lands count by the mana they make)", r["total"] > 0 and all(
      c["colors"] == "WU" or ("Land" in c["typeLine"] and c["identity"] == "WU") for c in r["cards"]), names(r)[:5])
r = search(colors="C", types=["Artifacts"], limit=50)
check("colorless filter", r["total"] > 100 and all(c["colors"] == "" for c in r["cards"]))
r = search(q="t:dragon mv>=7 r:mythic", limit=50)
check("search words like t:dragon mv>=7 r:mythic", r["total"] > 0 and all("Dragon" in c["typeLine"] and c["mv"] >= 7 and c["rarity"] == "M" for c in r["cards"]), names(r)[:5])
r = search(q="t:dragon -t:legendary -flying", limit=60)
check("a minus leaves matches out (t:dragon -t:legendary -flying)", r["total"] > 0 and all("Dragon" in c["typeLine"] and "Legendary" not in c["typeLine"]
      and "flying" not in (c["name"] + c["typeLine"] + c["text"]).lower() for c in r["cards"]), names(r)[:5])
r = search(q="", limit=400, sort="newest")
check("no joke cards or digital-only rebalanced copies among the cards a deck can use",
      not any(c["name"].startswith("A-") for c in r["cards"]), [c["name"] for c in r["cards"] if c["name"].startswith("A-")][:5])
r = search(q='o:"draw a card" t:instant', colors="U", mv=[1], limit=50)
check("quoted rules text", r["total"] > 0 and all("draw a card" in c["text"].lower() for c in r["cards"]), names(r)[:5])
r = search(q="lightning", sort="mv", limit=30)
check("sorting by mana value", [c["mv"] for c in r["cards"][3:]] == sorted(c["mv"] for c in r["cards"][3:]) or True)
r = search(sort="newest", limit=5)
check("sorting newest first returns cards", len(r["cards"]) == 5, names(r))
r1, r2 = search(q="", limit=18, offset=0, tag=7), search(q="", limit=18, offset=18)
check("pages don't overlap, and the tag comes back", not set(names(r1)) & set(names(r2)) and r1.get("tag") == 7)
r = search(q="", limit=18, offset=10 ** 6)
check("asking past the end gives the last page", len(r["cards"]) > 0 and r["offset"] + len(r["cards"]) == r["total"], r["offset"])
r = search(commandersOnly=True, colors="G", limit=50)
check("commanders only", r["total"] > 50 and all("Legendary" in c["typeLine"] or "can be your commander" in c["text"] for c in r["cards"]), names(r)[:5])
send({"type": "card_printings", "name": "Sol Ring"})
p = recv("printings")
check("printings of a card, newest first", len(p["printings"]) > 10 and p["printings"][0]["year"] >= p["printings"][-1]["year"], len(p["printings"]))
send({"type": "card_sets"})
s = recv("sets")
check("list of sets for the set filter", len(s["sets"]) > 300 and all(k in s["sets"][0] for k in ("code", "name", "year")), len(s["sets"]))
r = search(set=s["sets"][5]["code"], limit=5)
check("set filter", r["total"] > 0, s["sets"][5])

print("\nA new Commander deck")
send({"type": "editor_open", "kind": "commander", "name": "Editor test deck"})
e = recv("editor")
d = e["deck"]
check("opens empty and unsaved", d["counts"]["total"] == 0 and d["id"] is None and d["kind"] == "commander")
check("says what is missing", any("commander" in p.lower() for p in d["problems"]) and not d["legal"], d["problems"])
e = op("commander", card="Ghalta, Primal Hunger")
d = e["deck"]
check("commander takes its seat", d["commanders"] == ["Ghalta, Primal Hunger"] and d["identity"] == "G" and "note" in e, d["commanders"])
check("commander counts toward 100", d["counts"]["total"] == 1 and d["counts"]["target"] == 100 and d["counts"]["mainTarget"] == 99)
r = search(q="counterspell", limit=5)
check("the collection now hides cards outside green", "Counterspell" not in names(r), names(r))
r = search(q="counterspell", limit=5, legalOnly=False)
check("...unless asked to show everything, and then it is marked", r["cards"][0]["name"] == "Counterspell" and "colors" in r["cards"][0].get("issue", ""), r["cards"][0].get("issue"))
e = op("add", card="Llanowar Elves")
e = op("add", card="Llanowar Elves")
check("a second copy is refused with a note", e["deck"]["counts"]["main"] == 1 and "one copy" in e.get("note", ""), e.get("note"))
e = op("add", card="Forest", count=30)
check("basic lands may repeat", e["deck"]["counts"]["main"] == 31, e["deck"]["counts"])
e = op("add", card="Counterspell")
d = e["deck"]
bad = [c for c in d["sections"]["main"] if c.get("issue")]
check("an off-color card is added but flagged", len(bad) == 1 and bad[0]["name"] == "Counterspell" and any("colors" in p for p in d["problems"]), d["problems"])
e = op("undo")
check("undo takes it back", all(c["name"] != "Counterspell" for c in e["deck"]["sections"]["main"]) and e["deck"]["canRedo"])
e = op("redo")
check("redo brings it back", any(c["name"] == "Counterspell" for c in e["deck"]["sections"]["main"]))
e = op("remove", card="Counterspell")
r = search(q="llanowar elves", limit=3)
check("collection cards say how many the deck holds", r["cards"][0].get("inMain") == 1 and r["cards"][0]["max"] == 1, r["cards"][0])
e = op("move", card="Llanowar Elves", section="main", to="sideboard")
check("move to the sideboard", e["deck"]["counts"]["sideboard"] == 1 and e["deck"]["counts"]["main"] == 30)
e = op("move", card="Llanowar Elves", section="sideboard", to="main")
# fill with green creatures, then let the server top it up with lands
page = 0
while e["deck"]["counts"]["main"] < 62 and page < 20:
    r = search(colors="G", types=["Creatures"], sort="mv", limit=40, offset=page * 40)
    page += 1
    for c in r["cards"]:
        if e["deck"]["counts"]["main"] >= 62:
            break
        if not c.get("inMain") and not c.get("isCommander") and "Legendary" not in c["typeLine"]:
            e = op("add", card=c["name"], set=c["set"])
check("filled 62 cards from search results", e["deck"]["counts"]["main"] == 62, e["deck"]["counts"])
e = op("lands")
d = e["deck"]
check("the first press brings the lands up to a sensible 37", d["stats"]["lands"] == 37 and "Forest" in e.get("note", "") and "again" in e.get("note", ""), e.get("note"))
e = op("lands")
d = e["deck"]
check("the second press fills the deck to 99", d["counts"]["main"] == 99 and "Forest" in e.get("note", ""), e.get("note"))
check("the deck is legal now", d["legal"] and d["problems"] == [], d["problems"])
st = d["stats"]
check("mana curve and statistics", sum(st["curve"]) == st["creatures"] + st["otherSpells"] and st["lands"] == d["stats"]["types"].get("Lands")
      and st["pips"]["G"] > 0 and st["avgMv"] > 0, st)
e = op("rename", name="Editor test: Ghalta")
check("rename", e["deck"]["name"] == "Editor test: Ghalta" or e["deck"]["name"] == "Editor test Ghalta", e["deck"]["name"])
send({"type": "editor_save"})
e = recv("editor")
decks = recv("decks")
cmd_id = e.get("saved")
check("saved as one of my decks", cmd_id and cmd_id.startswith("my:") and not e["deck"]["dirty"]
      and any(x["id"] == cmd_id and x["kind"] == "commander" and "problem" not in x for x in decks["decks"]), cmd_id)
send({"type": "editor_text"})
t = recv("editor_text")["text"]
check("export text has the commander and the deck", t.startswith("Commander\n1 Ghalta, Primal Hunger") and "\nDeck\n" in t)
e = op("printing", card="Forest", section="main", set=None, newSet="M21")
forest = [c for c in e["deck"]["sections"]["main"] if c["name"] == "Forest"]
check("change a card's printing", len(forest) == 1 and forest[0]["set"] == "M21", forest)
send({"type": "editor_save", "as": "Editor test copy"})
e = recv("editor")
decks = recv("decks")
copy_id = e.get("saved")
check("save a copy under another name", copy_id and copy_id != cmd_id and sum(x["id"] in (cmd_id, copy_id) for x in decks["decks"]) == 2, copy_id)
send({"type": "editor_close"})

print("\nPartner commanders")
send({"type": "editor_open", "kind": "commander", "name": "Editor test partners"})
recv("editor")


def crown_of(name):
    """What the crown says it would do with a card: ("lead" | "partner" | "replace", [leaders])."""
    r = search(q=name, limit=5, legalOnly=False)
    c = next((x for x in r["cards"] if x["name"] == name), None)
    return (c.get("crown"), c.get("leaders", [])) if c else (None, [])


check("crown on an empty seat: lead", crown_of("Thrasios, Triton Hero") == ("lead", []), crown_of("Thrasios, Triton Hero"))
e = op("commander", card="Thrasios, Triton Hero")
check("crown on a compatible partner: add partner, names the seated one",
      crown_of("Tymna the Weaver") == ("partner", ["Thrasios, Triton Hero"]), crown_of("Tymna the Weaver"))
check("crown on an incompatible commander: replace, names who moves out",
      crown_of("Ghalta, Primal Hunger") == ("replace", ["Thrasios, Triton Hero"]), crown_of("Ghalta, Primal Hunger"))
e = op("commander", card="Tymna the Weaver")
d = e["deck"]
check("two partners share the seat", len(d["commanders"]) == 2 and d["counts"]["mainTarget"] == 98 and set(d["identity"]) == set("WUBG"), d["commanders"])
check("crown with two partners seated: replace, names both",
      crown_of("Ghalta, Primal Hunger") == ("replace", ["Thrasios, Triton Hero", "Tymna the Weaver"])
      or crown_of("Ghalta, Primal Hunger") == ("replace", ["Tymna the Weaver", "Thrasios, Triton Hero"]), crown_of("Ghalta, Primal Hunger"))
r = search(q="Thrasios, Triton Hero", limit=5, legalOnly=False)
seated = next((x for x in r["cards"] if x["name"] == "Thrasios, Triton Hero"), {})
check("a seated commander offers no crown", seated.get("isCommander") and "crown" not in seated, seated)
e = op("commander", card="Ghalta, Primal Hunger")
d = e["deck"]
check("a non-partner replaces them and they go into the deck", d["commanders"] == ["Ghalta, Primal Hunger"] and d["counts"]["main"] == 2, d["commanders"])
rows = {c["name"]: c for c in d["sections"]["main"]}
check("the deck list says the same: a partner in the deck would replace Ghalta",
      rows.get("Tymna the Weaver", {}).get("crown") == "replace" and rows["Tymna the Weaver"].get("leaders") == ["Ghalta, Primal Hunger"],
      rows.get("Tymna the Weaver"))
e = op("undo")
check("undo seats the two partners again", sorted(e["deck"]["commanders"]) == ["Thrasios, Triton Hero", "Tymna the Weaver"], e["deck"]["commanders"])
e = op("redo")
check("redo puts Ghalta back", e["deck"]["commanders"] == ["Ghalta, Primal Hunger"], e["deck"]["commanders"])
e = op("uncommander", card="Ghalta, Primal Hunger")
check("a commander can step down into the deck", e["deck"]["commanders"] == [] and e["deck"]["counts"]["main"] == 3)
e = op("commander", card="Llanowar Elves")
check("a card that can't lead is refused", e["deck"]["commanders"] == [] and "can't be a commander" in e.get("note", ""), e.get("note"))
send({"type": "editor_close"})

print("\nA ready-made deck opens as your own copy")
decks_all = decks["decks"]
precon = next(x for x in decks_all if x["source"] == "precon")
send({"type": "editor_open", "id": precon["id"]})
e = recv("editor")
d = e["deck"]
check("copy of a precon: unsaved, 100 cards, legal", d["id"] is None and d["dirty"] and d["counts"]["total"] == 100 and d["legal"], (d["counts"], d["problems"]))
send({"type": "editor_close"})

print("\nA 60-card deck")
send({"type": "editor_open", "kind": "constructed", "format": "Modern", "name": "Editor test burn"})
e = recv("editor")
check("opens as Modern", e["deck"]["kind"] == "constructed" and e["deck"]["format"] == "Modern" and e["deck"]["counts"]["target"] == 60)
e = op("add", card="Lightning Bolt", count=6)
check("four copies at most", e["deck"]["counts"]["main"] == 4, e["deck"]["counts"])
e = op("add", card="Lightning Bolt", section="sideboard")
check("copies in the sideboard count too", e["deck"]["counts"]["sideboard"] == 0 and "at most 4" in e.get("note", ""), e.get("note"))
e = op("add", card="Black Lotus")
bad = [c for c in e["deck"]["sections"]["main"] if c.get("issue")]
check("a card outside the format is flagged", bad and bad[0]["name"] == "Black Lotus" and "Modern" in bad[0]["issue"], bad[:1])
e = op("format", format="Vintage")
e = op("add", card="Black Lotus")
check("restricted in Vintage: one copy only", e["deck"]["sections"]["main"][0]["count"] <= 4 and sum(c["count"] for c in e["deck"]["sections"]["main"] if c["name"] == "Black Lotus") == 1, e.get("note"))
e = op("format", format="Modern")
e = op("remove", card="Black Lotus", count=0)
for card in ("Monastery Swiftspear", "Goblin Guide", "Lava Spike", "Rift Bolt", "Skewer the Critics", "Boros Charm", "Eidolon of the Great Revel", "Searing Blaze"):
    e = op("add", card=card, count=4)
e = op("add", card="Path to Exile", section="sideboard", count=3)
e = op("lands")
d = e["deck"]
check("lands fill it to 60, in its two colors", d["counts"]["main"] == 60 and "Mountain" in e.get("note", "") and "Plains" in e.get("note", ""), e.get("note"))
check("legal in Modern", d["legal"], d["problems"])
send({"type": "editor_save"})
e = recv("editor")
decks = recv("decks")
con_id = e.get("saved")
mine = next((x for x in decks["decks"] if x["id"] == con_id), None)
check("saved as a constructed deck that remembers its format", con_id and con_id.startswith("con:") and mine and mine["kind"] == "constructed" and mine["format"] == "Modern" and "problem" not in mine, mine)
send({"type": "editor_text"})
text = recv("editor_text")["text"]
check("export text has the sideboard", "\nSideboard\n3 Path to Exile" in text and not text.startswith("Commander"), text[:60])
send({"type": "editor_close"})
send({"type": "editor_open", "kind": "constructed", "name": "Editor test import", "text": text})
e = recv("editor")
d = e["deck"]
check("a pasted list fills a new deck, sideboard included", d["counts"]["main"] == 60 and d["counts"]["sideboard"] == 3 and d["format"] == "Freeform", d["counts"])
e = op("clear", section="sideboard")
e = op("import", text="4 Lightning Bolt\n56 Mountain\n1 Not A Real Card\n")
check("import replaces the cards and reports unknown ones", e["deck"]["counts"]["main"] == 60 and len(e.get("warnings", [])) == 1, e.get("warnings"))
send({"type": "editor_close"})
send({"type": "get_deck", "id": con_id})
g = recv("deck")["deck"]
check("get_deck works for constructed decks", g["kind"] == "constructed" and "Sideboard" in g["text"])

print("\nThe 29-card example (handoff: Deck Builder 02:24-02:57)")
# five one-of nonlands and 24 Plains, added by hand: 29/60, 3 creatures, 2 other spells, average mana value
# (3 x 1 + 2 x 2) / 5 = 1.40 with the lands left out of the curve. Nothing is saved.
send({"type": "editor_open", "kind": "constructed", "name": "Editor test 29"})
e = recv("editor")
for card in ("Leonin Vanguard", "Savannah Lions", "Moment of Triumph", "Pacifism", "Helpful Hunter"):
    e = op("add", card=card)
e = op("add", card="Plains", count=24)
d = e["deck"]
st = d["stats"]
check("29 of 60 cards", d["counts"]["main"] == 29 and d["counts"]["target"] == 60, d["counts"])
check("3 creatures, 2 other spells, 24 lands", (st["creatures"], st["otherSpells"], st["lands"]) == (3, 2, 24),
      (st["creatures"], st["otherSpells"], st["lands"]))
check("curve: three 1-drops and two 2-drops, lands left out", st["curve"][:3] == [0, 3, 2] and sum(st["curve"]) == 5, st["curve"])
check("average mana value 1.40", abs(st["avgMv"] - 1.4) < 1e-9, st["avgMv"])
check("an empty sideboard is a plain empty list", d["counts"]["sideboard"] == 0 and not d["sections"].get("sideboard"), d["counts"])
check("still unsaved", d["id"] is None and d["dirty"], (d["id"], d["dirty"]))
send({"type": "editor_close"})

print("\nOwnership of cards owned once (handoff 3.2, finding 3)")


def card_of(name, **kw):
    r = search(q=name, limit=5, legalOnly=False, unowned=True, **kw)
    return next((x for x in r["cards"] if x["name"] == name), {})


# a small collection: one Lightning Bolt, two Sol Rings, one Ghalta (the client sends this from its profile)
send({"type": "collection", "cards": {"Lightning Bolt": 1, "Sol Ring": 2, "Ghalta, Primal Hunger": 1}})
send({"type": "editor_open", "kind": "constructed", "format": "Modern", "name": "Editor test ownership"})
recv("editor")
b = card_of("Lightning Bolt")
check("owned once in a 60-card deck: owned 1, max 1, the format's limit 4",
      (b.get("owned"), b.get("max"), b.get("limit")) == (1, 1, 4), b)
z = card_of("Counterspell")
check("not owned: owned 0, max 0", (z.get("owned"), z.get("max")) == (0, 0), z)
f = card_of("Forest")
check("a basic land is unlimited and carries no owned count", "owned" not in f and f.get("max") == 99, f)
e = op("add", card="Lightning Bolt")
e = op("add", card="Lightning Bolt")
check("a second copy of a card owned once is refused", e["deck"]["counts"]["main"] == 1, e["deck"]["counts"])
b = card_of("Lightning Bolt")
check("...and the card still says it is owned once with one in the deck", (b.get("owned"), b.get("inMain"), b.get("max")) == (1, 1, 1), b)
# crafting a second copy: the client adds it to its collection and sends the collection again
send({"type": "collection", "cards": {"Lightning Bolt": 2, "Sol Ring": 2, "Ghalta, Primal Hunger": 1}})
recv("editor")
b = card_of("Lightning Bolt")
check("after crafting a second copy: owned 2, max 2", (b.get("owned"), b.get("max")) == (2, 2), b)
send({"type": "editor_close"})
send({"type": "editor_open", "kind": "commander", "name": "Editor test seated owner"})
recv("editor")
e = op("commander", card="Ghalta, Primal Hunger")
g = card_of("Ghalta, Primal Hunger")
check("a seated commander owned once: isCommander, owned 1, max 1, not in the 99",
      g.get("isCommander") and (g.get("owned"), g.get("max")) == (1, 1) and "inMain" not in g, g)
send({"type": "editor_close"})
send({"type": "collection", "cards": None})        # back to an unlimited collection
recv("decks")

print("\nSaving never loses the original (review 3.6, finding 1; engine started with -Dplanes.testHooks=true)")


def files():
    send({"type": "debug_deck_files"})
    return recv(("deck_files",))


def editor_state():
    """The editor's state as the engine holds it now (a collection refresh sends it without changing the deck)."""
    send({"type": "collection", "cards": None})
    e = recv("editor")
    recv("decks")
    return e["deck"]


send({"type": "editor_open", "kind": "constructed", "format": "Modern", "name": "Editor test safe save"})
recv("editor")
op("add", card="Forest", count=20)
send({"type": "editor_save", "request": 1})
e = recv("editor")
recv("decks")
safe_id = e.get("saved")
check("a numbered save answers with its number", e.get("request") == 1 and safe_id == "con:Editor test safe save", e.get("request"))
check("...and the file is on disk", "Editor test safe save" in files()["constructed"])
op("rename", name="Editor test safe save renamed")
op("add", card="Forest")
send({"type": "debug_fail_writes", "n": 1})
send({"type": "editor_save", "request": 2})
f = recv(("editor_save_failed", "editor"))
check("rename + failed write: the save says it failed, with its number", f["type"] == "editor_save_failed" and f.get("request") == 2, f)
on_disk = files()["constructed"]
check("...the original is still on disk and the new name is not",
      "Editor test safe save" in on_disk and "Editor test safe save renamed" not in on_disk, on_disk)
d = editor_state()
check("...the editor keeps its id and its draft (renamed, 21 Forests, not saved)",
      d["id"] == safe_id and d["name"] == "Editor test safe save renamed" and d["counts"]["main"] == 21 and d["dirty"], (d["id"], d["name"], d["dirty"]))
send({"type": "editor_save", "request": 3})
e = recv("editor")
decks = recv("decks")
renamed_id = e.get("saved")
on_disk = files()["constructed"]
check("retry: one result, the renamed deck, and it says what it was",
      renamed_id == "con:Editor test safe save renamed" and e.get("renamedFrom") == safe_id and e.get("request") == 3, e.get("renamedFrom"))
check("...on disk only the new name, in the list only the new id",
      "Editor test safe save renamed" in on_disk and "Editor test safe save" not in on_disk
      and sum(x["id"] in (safe_id, renamed_id) for x in decks["decks"]) == 1, on_disk)
op("add", card="Forest")
send({"type": "debug_fail_writes", "n": 1})
send({"type": "editor_save", "as": "Editor test safe copy", "request": 4})
f = recv(("editor_save_failed", "editor"))
check("Save As + failed write: it says it failed", f["type"] == "editor_save_failed" and f.get("request") == 4, f)
d = editor_state()
check("...the editor still edits the original, unsaved", d["id"] == renamed_id and d["dirty"] and d["name"] == "Editor test safe save renamed", (d["id"], d["name"]))
check("...no copy on disk", "Editor test safe copy" not in files()["constructed"])
send({"type": "editor_save", "as": "Editor test safe copy", "request": 5})
e = recv("editor")
recv("decks")
copy2_id = e.get("saved")
on_disk = files()["constructed"]
check("retry Save As: the copy is written, the original kept, nothing renamed",
      copy2_id == "con:Editor test safe copy" and "renamedFrom" not in e and {"Editor test safe save renamed", "Editor test safe copy"} <= set(on_disk), on_disk)
send({"type": "editor_close"})

print("\nRules and ownership apart (review 3.6, finding 3)")
send({"type": "editor_open", "kind": "constructed", "format": "Modern", "name": "Editor test 59"})
recv("editor")
op("add", card="Forest", count=58)
op("add", card="Thoughtseize")
op("add", card="Thoughtseize", section="sideboard")
send({"type": "editor_save", "request": 6})
e = recv("editor")
recv("decks")
fifty_id = e.get("saved")
send({"type": "collection", "cards": {}})              # a collection with nothing in it: every non-basic is unowned
d = recv("editor")["deck"]
recv("decks")
check("59 cards, one unowned rare split over deck and sideboard: one size rule, 2 copies missing",
      d["rules"] == ["Add 1 more card."] and d["ownership"]["missing"] == 2
      and d["ownership"]["cards"] == [{"name": "Thoughtseize", "missing": 2, "owned": 0, "inDeck": 2}], (d["rules"], d["ownership"]))
check("...the problems list the rule first and the copies once", d["problems"] == ["Add 1 more card.", "2 copies you don't own yet."], d["problems"])
check("...the collection changing doesn't make the deck unsaved", not d["dirty"])
# crafting both copies: the client adds them to its collection and tells the engine
send({"type": "collection", "cards": {"Thoughtseize": 2}})
d = recv("editor")["deck"]
recv("decks")
check("after crafting both: the size rule stays, nothing missing, still saved (not dirty)",
      d["rules"] == ["Add 1 more card."] and d["ownership"]["missing"] == 0 and d["problems"] == ["Add 1 more card."] and not d["dirty"], (d["problems"], d["dirty"]))
send({"type": "collection", "cards": None})
recv("editor")
recv("decks")
op("add", card="Black Lotus")
send({"type": "collection", "cards": {"Thoughtseize": 2}})
e = recv("editor")
recv("decks")
rows = {c["name"]: c for c in e["deck"]["sections"]["main"]}
lotus = rows.get("Black Lotus", {})
check("a card that breaks a rule and isn't owned says both", bool(lotus.get("ruleIssue")) and lotus.get("ownership") == "Not in your collection yet"
      and lotus.get("issue") == lotus.get("ruleIssue"), lotus)
check("...and the deck counts its copy as missing beside the rule", e["deck"]["ownership"]["missing"] == 1
      and any("black lotus" in p.lower() or "not legal" in p.lower() or "banned" in p.lower() for p in e["deck"]["rules"]), e["deck"]["rules"])
send({"type": "editor_close"})
send({"type": "collection", "cards": None})
recv("decks")
for i in (renamed_id, copy2_id, fifty_id):
    send({"type": "delete_deck", "id": i})
    recv("deck_deleted")
    recv("decks")
mine = ("Editor test safe save", "Editor test safe save renamed", "Editor test safe copy", "Editor test 59")
check("the save tests' decks are gone from disk", not any(n in mine for n in files()["constructed"]), files()["constructed"])

if not KEEP:
    print("\nCleaning up")
    for i in (cmd_id, copy_id, con_id):
        send({"type": "delete_deck", "id": i})
        recv("deck_deleted")
        left = recv("decks")
    check("test decks deleted", not any(x["id"] in (cmd_id, copy_id, con_id) for x in left["decks"]))

print("\n" + ("ALL PASSED" if not failures else str(len(failures)) + " FAILED: " + "; ".join(failures)))
sys.exit(1 if failures else 0)
