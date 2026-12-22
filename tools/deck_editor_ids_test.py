"""Test for the deck editor's answer identities (Step 3.8): each edit's answer names the edit it is for and says
whether it took effect, saves and edits carry the editor's session and the draft's revision.

Usage:  python tools/deck_editor_ids_test.py [--port 7777]
Start the server first, on a disposable data folder: set APPDATA, LOCALAPPDATA and -Duser.home to an empty scratch
folder and pass -Dplanes.testHooks=true (the failed-save case makes a write fail on purpose). Every deck it makes
is deleted again.
"""
import json, socket, sys

PORT = int(sys.argv[sys.argv.index("--port") + 1]) if "--port" in sys.argv else 7777
sock = socket.create_connection(("127.0.0.1", PORT))
sock.settimeout(60)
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
        if m["type"] == want or (isinstance(want, tuple) and m["type"] in want):
            return m


def check(what, ok, detail=""):
    print(("  ok    " if ok else "  FAIL  ") + what + ("" if ok else "   " + str(detail)))
    if not ok:
        failures.append(what)


def op(what, op_id, **kw):
    send(dict(type="editor_op", op=what, opId=op_id, **kw))
    return recv("editor")


send({"type": "hello", "protocol": "0.3", "client": "deck-editor-ids-test"})
recv("welcome")

print("Edits answer with their own number")
send({"type": "editor_open", "kind": "constructed", "format": "Modern", "name": "Ids test deck", "session": 41})
e = recv("editor")
check("the editor's state carries the session it was opened with", e.get("session") == 41, e.get("session"))
r0 = e.get("revision")
check("a new draft starts at revision 0", r0 == 0, r0)
e = op("add", 1, card="Llanowar Elves", section="main")
check("an accepted add: its number, op and accepted", e.get("opId") == 1 and e.get("op") == "add" and e.get("accepted") is True, e)
check("...the revision moves on by one", e.get("revision") == 1, e.get("revision"))
check("...and the session is still there", e.get("session") == 41)
for i in range(3):
    op("add", 10 + i, card="Llanowar Elves", section="main")
e = op("add", 2, card="Llanowar Elves", section="main")
check("a fifth copy is refused: accepted false, with a note", e.get("opId") == 2 and e.get("accepted") is False and e.get("note"), e)
check("...and the revision stays", e.get("revision") == 4, e.get("revision"))
e = op("remove", 3, card="Llanowar Elves", section="main")
check("an accepted remove", e.get("opId") == 3 and e.get("accepted") is True and e.get("revision") == 5, e)
e = op("remove", 4, card="Grizzly Bears", section="main")
check("removing a card the deck doesn't hold is refused", e.get("opId") == 4 and e.get("accepted") is False and e.get("revision") == 5, e)
e = op("undo", 5)
check("undo is accepted and moves the revision", e.get("accepted") is True and e.get("revision") == 6, e)
e = op("redo", 6)
check("redo is accepted and moves the revision", e.get("accepted") is True and e.get("revision") == 7, e)
e = op("redo", 7)
check("redo with nothing to redo is refused", e.get("accepted") is False and e.get("revision") == 7, e)
send({"type": "editor_op", "op": "add", "card": "Llanowar Elves", "section": "main"})
e = recv("editor")
check("an edit sent without a number gets no number back", "opId" not in e and "accepted" not in e, e)
send({"type": "editor_op", "op": "nonsense", "opId": 8})
err = recv("error")
check("an unknown edit's error names its number", err.get("opId") == 8, err)

print("\nThe collection changing sends the state without any edit's number")
send({"type": "collection", "cards": None})
e = recv("editor")
check("a collection refresh carries no opId", "opId" not in e and "accepted" not in e and e.get("session") == 41, e)

print("\nSaves carry their request, the session and the revision")
send({"type": "editor_save", "request": 1})
e = recv("editor")
check("a save answers with its request and the session", e.get("request") == 1 and e.get("session") == 41 and e.get("saved"), e)
check("...and the revision of the draft it wrote", e.get("revision") == 8, e.get("revision"))
send({"type": "debug_fail_writes", "n": 1})
op("rename", 9, name="Ids test renamed")
send({"type": "editor_save", "request": 2})
f = recv(("editor_save_failed", "editor"))
check("a failed save: its request, the session and the revision", f["type"] == "editor_save_failed" and f.get("request") == 2
      and f.get("session") == 41 and f.get("revision") == 9, f)
send({"type": "editor_save", "request": 3})
e = recv("editor")
check("the retry: one result for its own request", e.get("request") == 3 and e.get("saved") and e.get("renamedFrom"), e)
saved = e["saved"]

print("\nA new editor session")
send({"type": "editor_close"})
send({"type": "editor_open", "id": saved, "session": 42})
e = recv("editor")
check("opening again: the new session, revision 0", e.get("session") == 42 and e.get("revision") == 0, e)
send({"type": "editor_close"})

send({"type": "delete_deck", "id": saved})
recv("decks")
send({"type": "debug_deck_files"})
files = recv("deck_files")
left = [f for f in files.get("commander", []) + files.get("constructed", []) if "Ids test" in f]
check("the test's decks are gone from disk", not left, left)

print("\nALL PASSED" if not failures else "\n%d FAILED" % len(failures))
sys.exit(1 if failures else 0)
