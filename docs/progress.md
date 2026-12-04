# Progress log

> Stage results. In detail — only the current stage; completed ones get a few lines, details in git (`git log -- docs/progress.md`). What awaits the owner — only in plan.md "Awaiting owner". Measurements — `perf.md`.

## Completed stages

**I0. Preparation — confirmed 2026-11-20.** Repository, build (CPM, lock files, warnings = errors), app shell (Mica, TitleBar, DI, Serilog, global handlers, strings in .resw). Spikes: S1 — UI libraries work (ADR-009); S2 — deletion via `IFileOperation` and COM via CsWin32 (ADR-008, ADR-013); S3 — folder publish runs. One spike file remains in the Recycle Bin: `FsmSpike-de92f700-0ec0-4355-b205-531edbf04152.txt`.

**I1. Model and scanner — confirmed 2026-11-21.** `FileTree`, `PathInputNormalizer`, `ApiScanner` (multithreaded, reparse table, cloud rules, WOF refinement), hard links in two ways, `IVolumeService`, "unaccounted space", ScanBench. Owner decisions: measurement reference — `C:\` and model L in memory, datasets are not generated on disk; hard link accounting off by default (ADR-007); WOF — size refinement via a separate query. 184 tests, Core coverage 98.6%.

**I2. UI and scanning — confirmed 2026-12-04.** Presentation project (ViewModels without WinUI), main window, start screen, progress and cancellation, tree and "Contents", Up, breadcrumbs, F5, window state saving, `SettingsStore`, GC Aggressive after a scan (fixed a tree leak between scans), diagnostics `FSM_UI_LAG_PROBE` / `FSM_LOG_DEBUG`. UI pauses outside a scan (up to 250 ms) accepted by the owner; optimization — I7.5. 324 tests.

**Plan revision — 2026-12-04.** New order of stages I3–I7 (plan.md). Deletion only to the Windows Recycle Bin (ADR-017): "Deferred", permanent deletion and drag-to-"Deferred" are excluded.

## Current item: I3.1 Safe actions (2026-12-04) — awaiting owner confirmation

### Owner decisions (before start)
1. "Open" — as in File Explorer, Windows decides (ADR-018).
2. Cloud file not downloaded (online-only) — warning with the size, default "Cancel".
3. Selecting multiple rows in "Contents" — in this item.

### Done
- **Core** `Shell/`: `IShellService`, `ShellOutcome` (cancelling a Windows window is not an error), `ExplorerSelection.Group` (one Explorer window per folder, volume root separately, threshold of 5 windows), `OpenPolicy.RequiresCloudDownload`.
- **Windows** `Shell/`: `StaThread` (STA thread with a message queue; `IFileOperation` will run on it too), `ShellService` (`ShellExecuteExW`, `SHOpenFolderAndSelectItems` with fallback `explorer.exe /select`, `SHObjectProperties`). CsWin32 COM configuration moved over from spike S2 (ADR-008).
- **Presentation** `SelectionActionsViewModel`: the "Selection" card and commands; selection — the selected rows of "Contents" if it is active, otherwise the current folder; error — info bar with the reason from Windows. Multi-row selection is passed as ranges. Services `IClipboard`, `IDialogService`, `IActionLog`.
- **App**: the "Selection" card, menus in the tree and "Contents" (right-click, Menu, Shift+F10), Ctrl+E, Ctrl+Shift+C, Alt+Enter; ru-RU / en-US strings.
- Checklist `checklists/file-actions.md`.

### Checks
| What | Result |
|---|---|
| Build | ✅ 0 warnings |
| Tests | ✅ 393/393 |
| Coverage | Core 92.3%, Presentation 95.5%, Windows (own code) 76.7% — `ShellService` 17%: real shell calls open windows, checked manually |
| Agent check (UI Automation, `%TEMP%\FsmCheck-<GUID>`) | ✅ card buttons, row selection, path copying, properties, File Explorer, "Open", menu via Shift+F10 |
| NFR-PERF-04 (31,410 rows) | ✅ except the first Ctrl+A — 346 ms |

### Clarifications (requirement meaning unchanged)
1. "% of disk" in the card — together with the diagram tooltip (I5.2).
2. "Open" and "Properties" — for a single item only.
3. Right-clicking a tree row selects it and navigates to that folder.
4. If the user clicked in the tree, actions apply to the current folder, even if "Contents" has a selection.
5. The shell handles paths ≥ 260 and names with a trailing dot/space unreliably — on failure, an info bar with the reason.

### Temporary folders and system
`%TEMP%\FsmCheck-<GUID>` was created and deleted; File Explorer, Notepad and Properties windows were opened and closed. The Recycle Bin and registry were not touched; administrator rights were not required.

## Documentation — 2026-12-04 (at the owner's request)
- Documents shortened by a third, duplicates and history removed; the spec review, I0 spike checklists and the empty reliability stub deleted (available in git).
- Files named by meaning without numbers (`plan.md`, `requirements.md`, `architecture.md`, `ux.md`, `decisions.md`, `vision.md`); research split across `vision.md` (VIS-07), `architecture.md` (ARC-18), ADR-004; cold start — in `perf.md`; checklists named by topic.
- One key format: a global key first in the heading (`FR-…`, `NFR-…`, `ARC-NN`, `UX-NN`, `VIS-NN`, `ADR-NNN`, `I3.2`); NFR budgets as headings; references in documents and code comments switched to keys (code meaning unchanged).
- Code rules moved from AGENTS.md to the skill `.claude/skills/fsm-code/SKILL.md`.
- Fixed: hard link accounting default in FR-SCAN-09 (off, ADR-007), WOF wording in FR-SCAN-06, test attribute name (`Requirement`), broken path to ScanBench.
- Translated to English (owner's request, to cut agent token cost): all of `docs/`, AGENTS.md, the `fsm-code` skill. Keys, heading levels, tables and line counts unchanged; UI labels taken from `en-US/Resources.resw` where they exist; numbers in English format. Code comments translated too (comments only; Cyrillic test data and `ru-RU` strings unchanged); the skill now requires English comments.
