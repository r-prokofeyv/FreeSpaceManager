# Progress log

> Stage results. In detail — only the current stage; completed ones get a few lines, details in git (`git log -- docs/progress.md`). What awaits the owner — only in plan.md "Awaiting owner". Measurements — `perf.md`.

## Completed stages

**I0. Preparation — confirmed 2026-11-20.** Repository, build (CPM, lock files, warnings = errors), app shell (Mica, TitleBar, DI, Serilog, global handlers, strings in .resw). Spikes: S1 — UI libraries work (ADR-009); S2 — deletion via `IFileOperation` and COM via CsWin32 (ADR-008, ADR-013); S3 — folder publish runs. One spike file remains in the Recycle Bin: `FsmSpike-de92f700-0ec0-4355-b205-531edbf04152.txt`.

**I1. Model and scanner — confirmed 2026-11-21.** `FileTree`, `PathInputNormalizer`, `ApiScanner` (multithreaded, reparse table, cloud rules, WOF refinement), hard links in two ways, `IVolumeService`, "unaccounted space", ScanBench. Owner decisions: measurement reference — `C:\` and model L in memory, datasets are not generated on disk; hard link accounting off by default (ADR-007); WOF — size refinement via a separate query. 184 tests, Core coverage 98.6%.

**I2. UI and scanning — confirmed 2026-12-04.** Presentation project (ViewModels without WinUI), main window, start screen, progress and cancellation, tree and "Contents", Up, breadcrumbs, F5, window state saving, `SettingsStore`, GC Aggressive after a scan (fixed a tree leak between scans), diagnostics `FSM_UI_LAG_PROBE` / `FSM_LOG_DEBUG`. UI pauses outside a scan (up to 250 ms) accepted by the owner; optimization — I7.5. 324 tests.

**I3.1. Safe actions — confirmed 2026-12-04.** Open (as in File Explorer, ADR-018), Show in File Explorer, Copy path, Properties; `StaThread` for shell calls; multi-row selection in "Contents"; cloud warning before opening. 393 tests.

**Plan revision — 2026-12-04.** New order of stages I3–I7 (plan.md). Deletion only to the Windows Recycle Bin (ADR-017): "Deferred", permanent deletion and drag-to-"Deferred" are excluded.

## Current item: I3.2 Deletion to the Recycle Bin — as in File Explorer (2026-12-04) — awaiting owner confirmation

### Owner decisions (2026-12-04)
1. Deletion works as in File Explorer, Windows decides: no own confirmation dialog, progress or error summary; confirmation by the user's Explorer setting, "File in use" and "Delete permanently?" are Windows windows (ADR-017).
2. No own list of protected folders: Windows permissions protect the system, the program runs without administrator rights. I3.3 and I3.4 are excluded (FR-ACT-08, ARC-12 too).
3. Condition: only if Windows really handles it — checked by spike S2 `--explorer` before the code.

### Spike S2 `--explorer` (ADR-017 facts)
- Without `FOF_NOCONFIRMATION` Windows follows the user's confirmation setting itself and **always** asks before a permanent deletion (network path); **with** that flag an object without a Recycle Bin is destroyed silently. So the plan's idea "read the setting and pass `FOF_NOCONFIRMATION` when it is off" was dropped: the flag is never set, the setting is not read.
- "File in use" → "Skip": `PostDeleteItem` reports success codes (`0x0027000B`, `0x00270005`) without a new item for a file that stays on disk. So "success without a new item = deleted permanently" from the plan is wrong; only `S_OK`/`0x00270008` count, and existence on disk is checked after the operation.
- A 392-character path went to the Recycle Bin (8.3 names): no "Delete permanently?" there; items are matched by `IShellItem::Compare`.
- "Cancel" in the progress window: reports match exactly what went.

### Done
- **Core:** `FileTree.RemoveSubtrees` (batch, nested skipped, re-sorting of every changed folder — `RemoveSubtree` did not re-sort before, one version, returns the decrease of the root with hard links), `FindDescendant`; `Shell/Deletion.cs`: `DeleteOutcome`, `DeleteClassifier`, `DeleteReportCollector`; `IShellService.DeleteAsync`, `OpenRecycleBinAsync`.
- **Windows:** `FileOperationRunner` + `DeleteProgressSink` (`IFileOperation` on `StaThread`, owner window, flags per ADR-017, `PostDeleteItem` only), `shell:RecycleBinFolder`.
- **Presentation:** `DeleteCommand` (not for the scan root — hint; actions and F5/Browse/Home blocked while running), `ApplyDeletionAsync` (waits for background "Contents" builds, removes only what went, partial folder → nested removed or `Incomplete`, focus up, tree/breadcrumbs/summary/"Contents" rebuilt), `FolderTreeViewModel.Refresh`, message per ADR-010 with "Open Recycle Bin"; `IActionLog.DeleteCompleted`.
- **App:** "Delete" button on the card (Del), menu items in the tree and "Contents", result InfoBar; ru-RU / en-US strings; log events 42–43.
- Documents: plan I3.1–I3.4, ADR-010/013/015/017, FR-ACT-06/08/09, NFR-SAFE-02, UX-08/09, ARC-05/11/12, AGENTS.md, checklist `checklists/deletion.md` rewritten.

### Checks
| What | Result |
|---|---|
| Build | ✅ 0 warnings (Debug, Release) |
| Tests | ✅ 432/432 |
| Coverage | Core 94.6%, Presentation 95.7%; `FileOperationRunner` — real operations show Windows windows, checked by the spike and manually |
| Agent check in the app (UI Automation, `%TEMP%\FsmCheck-<GUID>`) | ✅ file + folder → Recycle Bin, numbers dropped without a rescan, message and "Open Recycle Bin" shown |
| NFR-PERF-04 after deletion (5-object folder, UI Automation attached) | ⚠ stalls 70–140 ms right after deletion (Debug and Release), the same order as the startup stalls of the results screen; within the 250 ms accepted in I2, above 50 ms — I7.5 |
| Manual list `checklists/deletion.md` | ☐ owner (item 2 needs the Windows confirmation setting turned on) |

### Clarifications (requirement meaning unchanged)
1. Objects that vanished from disk without a Windows report are removed from the model silently (`Missing`).
2. Objects inside a folder that stayed on disk and were reported as deleted are removed from the model; if they cannot be found — the folder is marked incomplete.

### Temporary folders, Recycle Bin, system
- `%TEMP%\FsmSpike-<GUID>` and `%TEMP%\FsmCheck-<GUID>` were created and deleted. Administrator rights and the registry were not used; the Windows confirmation setting was only read.
- **Placed in the Recycle Bin (not emptied, nothing restored):** spike run `FsmSpike-26f3fe9b-ecaf-4719-bef4-68fe6064b127-*` — 404 files (`-e1.txt`, `-e2.txt`, `-e3-long.txt`, `-e4-free.txt`, `-e5-000.bin`…`-e5-399.bin`, ≈ 100 MB); spike run `FsmSpike-f189f037-1daa-4110-972a-8f3afb2372fd-*` — 272 files (`-e4-free.txt`, 271 × `-e5-NNN.bin`, ≈ 68 MB); app check `FsmCheck-b963b3b2-b8f3-4780-9cc6-4a18cb286fb3-*`, `FsmCheck-db5cee74-202e-48b6-b80d-fda1bb699680-*`, `FsmCheck-d25ffd01-e17e-4706-a3f0-bd1336d4ee52-*` — each `-del.txt` and `-dir`.
- Deleted permanently by the spike as the test of the "no confirmation" flag (inside its own temp folder): `FsmSpike-ee4a2ff6-…-e3u-unc.txt`, `FsmSpike-f189f037-…-e3u-unc.txt`.

## Current item: I3.5 Drive disconnected after the scan (2026-12-04) — awaiting owner confirmation

### Owner decisions (2026-12-04)
1. All file actions are blocked, Copy path included ("Open Recycle Bin" stays).
2. The block is not lifted when the drive comes back — only a new scan (F5) clears it.
3. F5 without the drive — as before: start screen with the error, the result is discarded.
Recorded in NFR-REL-03, ARC-07, UX-05, plan I3.5, `checklists/deletion.md` 9a–9f.

### Done
- **Core:** `IVolumeService.ProbeAsync` + `VolumeProbe`; `PathInputNormalizer.GetUncShareRoot`.
- **Windows:** `VolumeService.ProbeAsync` — `GetDiskFreeSpaceExW` only, 3 s timeout, critical-error windows suppressed.
- **Presentation:** `VolumeWatch` (poll 5 s while the window is active, probe on activation and before every action, timeout → one retry, sticky "unavailable", `TimeProvider`); `SelectionActionsViewModel` — common gate `CanAct`, pre-check in every action and in `OpenNodeAsync` (Enter/double-click bypassed CanExecute), "volume gone" codes after an action → probe → volume bar instead of the error; `CopyPath` became async; `ApplyDeletionAsync` keeps `Missing` objects when the volume is gone after the operation; `MainViewModel.SetWindowActive`, `WatchRoot`; code 55 → "device not ready".
- **App:** InfoBar `Results_VolumeUnavailableBar` (Warning, not closable), `MainWindow.Activated`, log event 44; ru-RU / en-US strings.

### Found and fixed during the agent check
A `subst` drive reports the volume of its target (`Q:` → `C:\`), so the watch probed `C:\` and never fired. The probe now uses the path's own letter when the volume root is on another letter (mounted folders keep their volume root).

### Checks
| What | Result |
|---|---|
| Build | ✅ 0 warnings (Debug, Release) |
| Tests | ✅ 480/480 (+48: watch, gate, deletion, main window, UNC root, probe) |
| Coverage | Core 94.8%, Presentation 96.2% (`VolumeWatch` 93.4%) |
| Agent check in the app (UI Automation, `subst Q:` → `%TEMP%\FsmCheck-<GUID>`, then `subst /d`) | ✅ within 7 s InfoBar shown, all 5 card buttons disabled; after `subst` back — still blocked; log event 44 `NotReady, error 3` |
| NFR-PERF-04 (`FSM_UI_LAG_PROBE=1`) | ✅ no stall when the InfoBar appears; only the known startup stalls of the window (I2, I7.5) |
| Manual list `checklists/deletion.md` 9a–9f with a USB drive | ☐ owner |

### Temporary folders, Recycle Bin, system
- `%TEMP%\FsmCheck-<GUID>` (one file, one folder) created and deleted for each run; `subst` letters created and removed (`subst` list empty after). Nothing went to the Recycle Bin; registry and administrator rights not used.

## Documentation — 2026-12-04 (at the owner's request)
- Documents shortened by a third, duplicates and history removed; the spec review, I0 spike checklists and the empty reliability stub deleted (available in git).
- Files named by meaning without numbers (`plan.md`, `requirements.md`, `architecture.md`, `ux.md`, `decisions.md`, `vision.md`); research split across `vision.md` (VIS-07), `architecture.md` (ARC-18), ADR-004; cold start — in `perf.md`; checklists named by topic.
- One key format: a global key first in the heading (`FR-…`, `NFR-…`, `ARC-NN`, `UX-NN`, `VIS-NN`, `ADR-NNN`, `I3.2`); NFR budgets as headings; references in documents and code comments switched to keys (code meaning unchanged).
- Code rules moved from AGENTS.md to the skill `.claude/skills/fsm-code/SKILL.md`.
- Fixed: hard link accounting default in FR-SCAN-09 (off, ADR-007), WOF wording in FR-SCAN-06, test attribute name (`Requirement`), broken path to ScanBench.
- Translated to English (owner's request, to cut agent token cost): all of `docs/`, AGENTS.md, the `fsm-code` skill. Keys, heading levels, tables and line counts unchanged; UI labels taken from `en-US/Resources.resw` where they exist; numbers in English format. Code comments translated too (comments only; Cyrillic test data and `ru-RU` strings unchanged); the skill now requires English comments.
