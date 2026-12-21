# How Claude and the creative director use the handoff folder after each task

The handoff folder is a shared mailbox. It is one folder with two inboxes and a status page:

```
E:\Battle-for-the-Planes\handoff\
  STATUS.md                 where the game stands right now
  to-claude\                notes from the creative director, for Claude
  to-creative-director\     notes from Claude, for the creative director
  archive\                  notes whose work is finished
  TEMPLATE.md               the format every note uses
```

You give a task to either side. When that task is done, the side that did it leaves a note in the
other side's inbox. The next one to start work reads its inbox first. This way neither side depends
on you to remember or retell what the other one did.

## When you give Claude a task

1. **Before starting**, Claude reads `STATUS.md` and every note in `to-claude\`. Anything there that
   touches the task (a design, a review, a sign-off) is followed.
2. **Claude does the task** the usual way: code on a branch, pushed to GitHub.
3. **After the task**, Claude:
   - writes a note in `to-creative-director\` named `YYYY-MM-DD-topic.md`, saying what was built,
     the branch and commit, screenshots to review, anything decided, and what Claude needs from the
     creative director (or "nothing");
   - updates `STATUS.md` so it matches the game;
   - moves any `to-claude\` note it finished into `archive\`;
   - backs the folder up to the `handoff` branch on GitHub.
4. **Claude tells you** in the thread that the note is there, and asks, as always, whether to put the
   new version on your PC.

## When you give the creative director a task

1. **Before starting**, the creative director reads `STATUS.md` and every note in
   `to-creative-director\`.
2. **The creative director does the task**: a design, a review, art, or a sign-off.
3. **After the task**, the creative director:
   - writes a note in `to-claude\` named `YYYY-MM-DD-topic.md`, saying what changed, what is decided,
     and what Claude should build, with any images or zips in a folder of the same name next to it;
   - moves any `to-creative-director\` note they finished into `archive\`.
4. **You tell Claude** "there's a new note in the handoff folder" (or just give Claude its next task).
   Claude reads the note before doing anything else.

## What you do

Almost nothing. You only carry notes when the creative director can't reach the folder themselves:

- **To give the creative director Claude's latest:** send them the newest file in
  `to-creative-director\`, plus `STATUS.md`.
- **To give Claude the creative director's reply:** save their note into `to-claude\`.

## A full round, for example

1. You: "Claude, add a new battlefield."
2. Claude builds it, then leaves `to-creative-director\2026-12-22-new-battlefield.md` with screenshots
   and the question "Is the lighting right?"
3. You pass that note to the creative director.
4. The creative director answers with `to-claude\2026-12-23-re-new-battlefield.md`: "Warmer light,
   move the ruins left. Otherwise approved."
5. You: "Claude, there's a note for you." Claude reads it, makes the changes, archives both notes,
   and leaves a short note saying it's done.

## The rules in one line each

- Read your inbox and `STATUS.md` before starting.
- One note per finished task, in the other side's inbox, using `TEMPLATE.md`.
- Reply with a new note; never edit the other side's note.
- Move a note to `archive\` once its work is done.
- Claude always names the branch and commit; the creative director names the step or screen.
