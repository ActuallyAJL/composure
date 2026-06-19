# Roadmap

## North-star vision

A clean, secure, **internal** desktop application — an Email/Teams **communication hub**
that funnels all two-way communication through Claude (softening, objectives, tracking).
Not a commercial product; used only by the owner's team / Mitsui employees.

- It is **not** a literal email application and does **not** replace Outlook. Outlook (and
  later Teams) keep running underneath — the app reads and acts *through* them locally via
  COM. It's the Claude-mediated layer the user communicates through, not the mail engine
  itself. Once it's proven to do the job better, it may auto-minimize Outlook/Teams and
  become the user's primary interface.
- Distributable to non-technical teammates: easy setup, no fragile dependencies.
- **Security & trust are first-class.** Users are letting it read all their
  communications — it must be obviously safe: local-only by default, no telemetry, no
  message content leaving the machine except the deliberate Claude calls, clear about
  what it sends where.

## Current MVP (script stage — done)

- `Soften.ps1` — the core buffer: drafts → calibrated rubric → unchanged if fine, minimal
  rewrite if it crosses the line. Engine = headless `claude -p`.
- `voice.md` + `config/soften.system.md` — calibrated from real sent mail.
- `Harvest-SentExamples.ps1` — heuristic miner of sent mail for calibration examples.
- `Update-CaBundle.ps1` — makes CLIs work on the Mitsui VPN.
- Outlook access proven via COM (local, tenant-independent; the M365 connector is
  admin-blocked).

## Near-term: GUI MVP

Stack: **.NET (C#) WPF + WebView2** (all already installed). Architecture separates a
reusable **Core** (Outlook COM access, softener service, models) from the **UI**, so the
logic survives UI changes and is testable.

- [ ] Solution skeleton: `Core` library + `App` (WPF).
- [ ] List the 100 most-recent emails; click one to open it in-window with full HTML body
      (basic font styling), remote content blocked for safety.
- [ ] Then: compose + soften flow in the UI; inbox/objectives/pending views.

## Backburner (wanted, not now)

- **Teams integration.** No clean local API today (connector + Graph admin-blocked);
  interim is paste-into-softener. Revisit for a real local path.
- **"As I mentioned" tuning.** Decide whether factual back-references are left alone and
  only flagged when clearly pointed.
- **Autonomous full-corpus voice learning.** Have *Claude itself* (not just heuristics)
  read **every** email ever sent — past and future — analyze communication style, and
  decide per-email whether to update `voice.md`/other files, tracking which messages it
  has already processed so it can grind through the backlog slowly over time and keep up
  with new mail. (The current heuristic harvester is a stopgap; concern is it misses
  examples.)
