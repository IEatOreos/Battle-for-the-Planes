# Handoff folder: Claude and the creative director

This folder is how Claude (the developer) and the creative director pass work to each other,
so either side can pick up where the other stopped without Marshall having to retell anything.

Everything in here is plain Markdown (`.md`). Images, videos and zips can sit next to a note,
but the note is what the other side reads first.

## Where it lives

| Place | Who uses it |
|---|---|
| `E:\Battle-for-the-Planes\handoff\` on Marshall's PC | The working copy. Marshall drags notes in and out of here, and Claude reads and writes it through folder access. |
| The `handoff` branch on GitHub: <https://github.com/IEatOreos/Battle-for-the-Planes/tree/handoff/handoff> | The backed-up copy. Claude pushes it after every change, so nothing is lost if the PC folder is reset. |

The folder is kept out of the game's code branches on purpose (it is listed in the PC's
`.git/info/exclude`), so installing an update, switching branches or stashing never moves or
deletes it.

## The folders

| Folder | What goes in it |
|---|---|
| `to-claude/` | Notes **from** the creative director **for** Claude: designs, reviews, sign-offs, art handoffs, change requests. |
| `to-creative-director/` | Notes **from** Claude **for** the creative director: what was built, screenshots to review, questions, what Claude needs next. |
| `archive/` | Notes that have been fully handled. Move a note here once its work is done, so the two inboxes only hold what is still open. |
| `STATUS.md` | One page that always says where the project stands right now. Claude updates it after every update to the game. The creative director may add to it too. |
| `TEMPLATE.md` | Copy this to start a new note. |
| `AFTER-EACH-TASK.md` | The routine both sides follow after every task, step by step. |

## How to write a note

1. Copy `TEMPLATE.md` into the right inbox.
2. Name it `YYYY-MM-DD-short-topic.md`, for example `2026-12-22-ranked-screen-review.md`.
   If there are two on the same day, add `-2`, `-3`.
3. Fill in every heading. Write "none" rather than leaving one out, so the reader knows it was considered.
4. Put files the note depends on (images, zips, audio) in a folder with the same name as the note,
   for example `2026-12-22-ranked-screen-review/`, and list them under **Files**.

## Rules for both sides

- **Read before you start.** Read `STATUS.md` and every note in your own inbox before starting new work.
- **One note per piece of work.** A new request is a new note, not an edit to an old one.
- **Answer by writing a reply note**, not by editing the other side's note. Start its title with
  `Re:` and name the note it answers.
- **Say what's decided and what's open.** Decisions go under **Decided**; anything still waiting goes
  under **Needs from you**.
- **Say which build it's about.** Claude always names the branch and commit; the creative director
  names the step number (for example "Step 2.7") or screen.
- **Archive when done.** When the work a note asked for is finished (and the reply is written), move
  the note into `archive/`.
- **Project ground rules still apply:** free forever, no Wizards or Arena branding or look, no bundled
  card art, every board keeps a clear, prop-free spot for each player's library, graveyard and exile,
  and 1v1 uses the close camera with bigger cards while the wide view is for 4-player Commander.
