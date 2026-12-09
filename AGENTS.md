# AGENTS.md — rules for the AI agent (FreeSpaceManager)

A personal disk-space analyzer for Windows 11: WinUI 3 (Windows App SDK 2.x), C#, .NET 10. Key feature: an interactive sunburst chart of folder and file sizes with quick access to actions (File Explorer, delete to the Recycle Bin).

## Documents
Each fact is written in one place; the others refer to it by key. Documents (`docs/`, this file, skills) are written in English.

| File (`docs/`) | Contents | Keys |
|---|---|---|
| `plan.md` | Stages and items, done criteria, "Awaiting owner" | `I3`, `I3.2` |
| `requirements.md` | What the program does: requirements, acceptance criteria, budgets | `FR-ACT-06`, `NFR-PERF-04` |
| `architecture.md` | How it is built: projects, components, Windows APIs | `ARC-11` |
| `ux.md` | How it looks: window, chart, dialogs, keys | `UX-09` |
| `decisions.md` | Why it is so (ADR) | `ADR-017` |
| `vision.md` | Why and for whom: goals, non-goals, constraints | `VIS-04` |
| `progress.md` | Stage summaries; the current item in detail | — |
| `perf.md` | Test bench, methods and measurement results | — |
| `checklists/*.md` | Manual checks | — |

- **Key** — global, unique across all documents, comes first in its section heading, followed by a space: `### FR-ACT-06 …`, `## ARC-11 …`, `#### I3.2 …`. References contain only the key.
- **Find a section:** Grep `^#+ <key> ` in `docs/` with `-n`, then Read with `offset`/`limit` up to the next heading of the same level.
- **Do not read documents whole.** Start from the plan item: its "Where to look" line lists everything needed. Read whole only the current item in `progress.md`.
- Terms: **phase** (P1/P2/P3) → **stages** I0–I7 → **items** I3.1, I3.2…

## Workflow
- Current stage only (`plan.md`). Before an item: restate its goal and done criteria, clarify anything unclear.
- Before editing code — the code rules: skill `fsm-code` (`.claude/skills/fsm-code/SKILL.md`; agents without skills read that file).
- Models: "Opus thinks, Sonnet does". The main session (Opus) frames the item, designs, decides and reviews; side sessions and subagents that execute a complete brief (files, done criteria, `fsm-code`) run on Sonnet. Design decisions are not delegated.
- At the end of an item: briefly update `progress.md`, show the result, wait for the owner's confirmation. Everything awaiting the owner goes only to `plan.md` "Awaiting owner".

## Editing documents
- A fact goes to its single place (table above); elsewhere — the key. ADR = the outcome, no history.
- **On your own** (with a note in `progress.md`): clarifications that do not change meaning — typos, links, measurements, spike results in an ADR with status "Needs verification".
- **Only with the owner's consent:** meaning of a requirement, acceptance criterion, phase, budget, new dependencies, major version changes, an ADR with status "Accepted".
- Code and document disagree in meaning — stop and ask.

## Hard prohibitions (user data safety)
A rule marked **[build]** is enforced by `BannedSymbols.txt` (build error RS0030). When the build blocks you, do not work around it (no `#pragma` or suppression, no edits to the ban list) — report it to the owner.

- **Reading and scanning** real paths (incl. `C:\`) is allowed. **Modifying operations** (create, write, move, delete) — only in temp folders created by a test/spike (`Path.GetTempPath()` + `Fsm*-<GUID>`) and in the app data folder (`%LOCALAPPDATA%\FreeSpaceManager`).
- **Do not open files with data access** (`GENERIC_READ`, `FILE_READ_DATA`, `File.Open*`, `FileStream`) in the scanner and UI. **[build]** Opening with `FILE_READ_ATTRIBUTES` (+ `FILE_FLAG_OPEN_REPARSE_POINT`) is allowed, except for cloud files (`RECALL_ON_DATA_ACCESS`, `RECALL_ON_OPEN`, `OFFLINE`) — never open those.
- **Windows Recycle Bin:** do not empty it, restore from it or delete anything from it. A test/spike may put only its own `Fsm*-<GUID>` file there and must tell the owner.
- No deletions outside an explicit user command; the deletion pipeline strictly per ARC-11 (never suppress Windows windows: no `FOF_NOCONFIRMATION`, `FOF_SILENT`, `FOF_NOERRORUI`); do not use `Microsoft.VisualBasic.FileIO` or `SHFileOperation`. **[build]** except `SHFileOperation`, which is kept out only by not being listed in `NativeMethods.txt`.
- Registry: write only to keys from ARC-13; registering a sync root, services or scheduler tasks is forbidden.
- No calls to internet services and no telemetry (SMB to a path the user chose is allowed). **[build]** for the .NET network types (`HttpClient`, `Socket`, …).
- Do not run the app or spikes as administrator unless the owner asks.
- Do not copy code from GPL projects (WinDirStat etc.) — ideas only.
