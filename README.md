# Correspondence Hub

A single place to route work correspondence (Teams + Outlook) through Claude, so that:

1. **Your worst impulses get a buffer.** You never send directly when you're heated.
   You draft, Claude checks it against a rubric, and it only rewrites when something
   crosses a line — otherwise it hands your words back unchanged. This is the most
   important job of the system.
2. You keep a **running list of objectives** pulled from incoming messages.
3. You keep a **list of unanswered correspondence** that still needs a reply.
4. All two-way communication is **funneled through one place** so it's easy to group
   and organize.

Claude **never sends anything automatically.** It prepares; you send.

---

## Design principles

- **Token-thrifty by construction.** Plain PowerShell does all the mechanical work
  (fetching, deduping, tracking) at zero token cost. Claude is invoked *only* for the
  two things that need judgment: softening a draft, and extracting objectives from
  genuinely new messages.
- **Engine = headless Claude Code** (`claude -p`). It reuses your existing Claude Code
  subscription auth — no separate API key, no per-token billing. See `scripts/`.
- **Data layer is structured (JSON); the markdown is a generated view.** The markdown
  files under `views/` are "the GUI you have today." A future graphical GUI can sit on
  the same JSON without a rewrite.
- **Your voice is sacred.** See `voice.md`. Edits are minimal and never make you sound
  like AI.

---

## Layout

```
correspondence/
  README.md                 # this file
  voice.md                  # your tone/voice profile — the input that keeps edits "you"
  config/
    soften.system.md        # the rubric Claude judges drafts against
  data/                     # structured source of truth (machine-readable; future GUI)
    threads.json            # incoming messages/threads
    objectives.json         # extracted task list
  views/                    # human-readable generated views — "the GUI you have today"
    inbox.md                # incoming items needing a reply
    objectives.md           # your running task list
    pending.md              # unanswered correspondence tracker
  drafts/                   # where you write replies before sending
  scripts/
    Soften.ps1              # THE core command: draft -> Claude -> verdict
```

---

## Roadmap

- **Phase 0 — Softening engine (in progress).** The core buffer. No external
  dependencies — works on any text you paste in, regardless of Teams/Outlook access.
- **Phase 1 — Ingestion.** Authenticate Microsoft 365, discover what Teams/Outlook
  capabilities the connector exposes, then build the fetch → inbox/objectives/pending
  pipeline.
- **Phase 2 — GUI.** A graphical front end over the `data/` JSON that you interface
  with exclusively; scripts keep it current behind the scenes.
