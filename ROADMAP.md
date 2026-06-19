# Roadmap

## North-star vision

**Composure** — a clean, secure, **internal** desktop application: an Email/Teams
**communication hub** that funnels all two-way communication through Claude (softening,
objectives, tracking). Not a commercial product; used only by the owner's team / Mitsui
employees. The name is the dual meaning — you *compose* messages, and it keeps your
*composure*.

- It is **not** a literal email application and does **not** replace Outlook. Outlook (and
  later Teams) keep running underneath — the app reads and acts *through* them locally via
  COM. Once proven to do the job better, it may auto-minimize Outlook/Teams and become the
  primary interface.
- Distributable to non-technical teammates: easy setup, no fragile dependencies.
- **Security & trust are first-class.** Users let it read all their communications — it
  must be obviously safe: local-only by default, no telemetry, nothing leaves the machine
  except the deliberate Claude calls (+ the live usage check), clear about what goes where.

## Done

- **Softener engine** — headless `claude -p`, default prompt replaced, tools/MCP off,
  cheap model. Returns drafts unchanged when fine; minimal rewrite when they cross the
  line. Rubric judges *cumulative tone*, not just phrases.
- **Calibration** — `voice.md` (git-ignored; real excerpts) calibrated from sent mail;
  `Harvest-SentExamples.ps1` mines Sent Items locally; `config/soften.system.md` rubric.
- **CA-bundle VPN fix** — `Update-CaBundle.ps1` + `NODE_EXTRA_CA_CERTS`; CLIs work on the
  Mitsui VPN (self-heals on cert rotation).
- **WPF app (Core + App)** — Outlook COM reader (100 inbox, sandboxed WebView2 pane,
  light-mode forced, remote content blocked), reply composer that softens and **sends only
  the approved text** via Outlook (guarded), token readout in compact units, **live usage
  bar** (% remaining + reset; red `?` on failure).
- **Relocated** to `sandbox/composure`; private repo `github.com/ActuallyAJL/composure`.

## Workflow

Feature work happens on branches off `main`, each with an open PR on the portfolio repo
(branches that build on another branch from that branch or merge it in). `main` stays
releasable.

## Prioritized backlog (current push)

- **P1 — Theme & styling.** Dark/Light toggle; simple font / color / style selections.
  Foundation for the rest of the UI work. (branch: `feat/theme`)
- **P2 — Mailboxes & Outlook/Teams switch.** Outlook folder tree (all subfolders/stores);
  a high-level **Outlook ⇄ Teams** switch with Teams as a distinct placeholder pane.
  (branch: `feat/folders-teams`)
- **P3 — Dynamic window.** No maximize; sizes to content (no empty space); grows right /
  collapses down as panels/emails open; every UI element collapsible by a button
  (horizontal/vertical as appropriate); left edge stays put unless the user moves it or the
  window must shift to stay on one monitor. (branch: `feat/dynamic-window`)
- **P4 — Inline reply diff.** Reply integrated into the message view (type as if into the
  email); Claude's proposed edits shown as a **friendly git-diff** in the same view.
  Backend keeps the original and approved versions **strictly segregated** — only the
  approved version can ever send. Replies include the **Outlook signature**. (branch:
  `feat/inline-reply`)
- **P5 — Pop-out message.** Double-click an email opens it in a separate window. (branch:
  `feat/popout`)
- **P6 — Mail must-haves.** Search, mark read/unread, delete/archive, refresh, attachments
  indicator, etc. (branch: `feat/mail-essentials`)
- **P7 — New-user setup (later).** Detect first launch; guide account setup (Anthropic /
  Outlook / Teams); brief feature tour. (branch: `feat/onboarding`)

## Backburner (not now)

- **Real Teams integration** (beyond the placeholder) — no clean local API yet
  (connector + Graph admin-blocked); interim is paste-into-softener.
- **Outlook-wide send interception** — a Send-event hook so *every* outgoing message is
  buffered, even ones composed directly in Outlook.
- **Autonomous full-corpus voice learning** — Claude itself reads every email ever sent
  (past + future), analyzes style, and updates `voice.md` per-message, tracking what it has
  processed so it works through the backlog over time. (Heuristic harvester is the stopgap.)
- **"As I mentioned" tuning** — decide if factual back-references are left alone and only
  flagged when clearly pointed.
- **Reply-All toggle**; **account-remaining in true units** (not exposed by Anthropic).
