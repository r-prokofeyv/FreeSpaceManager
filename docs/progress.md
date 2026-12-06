# Progress log

> Stage results. In detail — only the current stage; completed ones get a few lines, details in git (`git log -- docs/progress.md`). What awaits the owner — only in plan.md "Awaiting owner". Measurements — `perf.md`.

## Completed stages

**I0. Preparation — confirmed 2026-11-20.** Repository, build (CPM, lock files, warnings = errors), app shell (Mica, TitleBar, DI, Serilog, global handlers, strings in .resw). Spikes: S1 — UI libraries work (ADR-009); S2 — deletion via `IFileOperation` and COM via CsWin32 (ADR-008, ADR-013); S3 — folder publish runs. One spike file remains in the Recycle Bin: `FsmSpike-de92f700-0ec0-4355-b205-531edbf04152.txt`.

**I1. Model and scanner — confirmed 2026-11-21.** `FileTree`, `PathInputNormalizer`, `ApiScanner` (multithreaded, reparse table, cloud rules, WOF refinement), hard links in two ways, `IVolumeService`, "unaccounted space", ScanBench. Owner decisions: measurement reference — `C:\` and model L in memory, datasets are not generated on disk; hard link accounting off by default (ADR-007); WOF — size refinement via a separate query. 184 tests, Core coverage 98.6%.

**I2. UI and scanning — confirmed 2026-12-04.** Presentation project (ViewModels without WinUI), main window, start screen, progress and cancellation, tree and "Contents", Up, breadcrumbs, F5, window state saving, `SettingsStore`, GC Aggressive after a scan (fixed a tree leak between scans), diagnostics `FSM_UI_LAG_PROBE` / `FSM_LOG_DEBUG`. UI pauses outside a scan (up to 250 ms) accepted by the owner; optimization — I7.5. 324 tests.

**I3.1. Safe actions — confirmed 2026-12-04.** Open (as in File Explorer, ADR-018), Show in File Explorer, Copy path, Properties; `StaThread` for shell calls; multi-row selection in "Contents"; cloud warning before opening. 393 tests.

**Plan revision — 2026-12-04.** New order of stages I3–I7 (plan.md). Deletion only to the Windows Recycle Bin (ADR-017): "Deferred", permanent deletion and drag-to-"Deferred" are excluded.

## Current item: I3.2 Deletion to the Recycle Bin — as in File Explorer (2026-12-04) — awaiting owner confirmation

### Change (2026-12-05): the app confirms when Windows does not (ADR-019, owner)
`IShellService.ConfirmsRecycleAsync` + dialog in `SelectionActionsViewModel`; ru/en strings; ViewModel tests and a UI test (Del → dialog → "Cancel" keeps the file). 550 tests green with UI tests skipped, UI tests 8/8, 0 warnings. Windows asking in the app with its setting on — checked by the owner (2026-12-05, checklist `deletion.md` item 2).

### Fix (2026-12-05): a right click did not select the row (FR-VIZ-08)
The list's `ContextFlyout` marks `ContextRequested` handled before instance handlers, so "select the row under the pointer" never ran: the context menu "Delete" applied to the previous selection, with none — to the open folder (found by the owner on Downloads). Fixed with `AddHandler(..., handledEventsToo: true)`. New opt-in UI tests `tests/FreeSpaceManager.App.UiTests` (`FSM_UI_TESTS=1`, nothing is deleted through the app): 7/7; all other tests green, 0 warnings. Noticed, not changed: "Large files" rows are named "Row N" for UI Automation (NFR-A11Y-01).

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
| Manual list `checklists/deletion.md` | ☐ owner (item 2 ✅ 2026-12-05) |

### Clarifications (requirement meaning unchanged)
1. Objects that vanished from disk without a Windows report are removed from the model silently (`Missing`).
2. Objects inside a folder that stayed on disk and were reported as deleted are removed from the model; if they cannot be found — the folder is marked incomplete.

### Temporary folders, Recycle Bin, system
- `%TEMP%\FsmSpike-<GUID>` and `%TEMP%\FsmCheck-<GUID>` were created and deleted. Administrator rights and the registry were not used; the Windows confirmation setting was only read.
- **Placed in the Recycle Bin (not emptied, nothing restored):** spike run `FsmSpike-26f3fe9b-ecaf-4719-bef4-68fe6064b127-*` — 404 files (`-e1.txt`, `-e2.txt`, `-e3-long.txt`, `-e4-free.txt`, `-e5-000.bin`…`-e5-399.bin`, ≈ 100 MB); spike run `FsmSpike-f189f037-1daa-4110-972a-8f3afb2372fd-*` — 272 files (`-e4-free.txt`, 271 × `-e5-NNN.bin`, ≈ 68 MB); app check `FsmCheck-b963b3b2-b8f3-4780-9cc6-4a18cb286fb3-*`, `FsmCheck-db5cee74-202e-48b6-b80d-fda1bb699680-*`, `FsmCheck-d25ffd01-e17e-4706-a3f0-bd1336d4ee52-*` — each `-del.txt` and `-dir`.
- Deleted permanently by the spike as the test of the "no confirmation" flag (inside its own temp folder): `FsmSpike-ee4a2ff6-…-e3u-unc.txt`, `FsmSpike-f189f037-…-e3u-unc.txt`.

## Owner decision (2026-12-05): memory budget
NFR-PERF-02 raised from 450 to 600 MB: a guard against leaks and bloat. `NodeTraits` is a plain `int` enum (ARC-05), a node grew from 88 to 96 bytes. Memory on `C:\` not re-measured.

## Owner decision (2026-12-05): analyzers
All `src` projects: .NET analysis level `10.0-all` (pinned), additional SonarAnalyzer rules (NFR-QA-02, `.editorconfig`); tests stay without SonarAnalyzer. Build SDK — .NET 11 (ARC-01), model limit ≤ 160 B/node (NFR-PERF-02); the post-deletion race is in the `plan.md` backlog.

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

## Current item: I4.1 Large files (2026-12-04) — awaiting owner confirmation

### Owner decisions (2026-12-04)
1. No name search — the text filter in the requirement was a mistake (FR-LIST-02, UX-07 updated).
2. The "Type" column shows the extension until I4.2.
3. The list size is 1000; the setting comes with the settings window.
4. A file with hard links is listed once (under the owner name), so the list adds up to the folder size.

### Done
- **Core:** `FileTree.GetLargestFiles` (depth-first walk with a min-heap of N; in the sort mode a sibling smaller than the current N-th file ends the folder — subtrees are skipped; cancellable), `GetRelativePath`.
- **Presentation:** `LargeFilesViewModel` (background build with a `CancellationToken`, result applied only if the request and `ModelVersion` match; computed only while the tab is shown; sort and "at least N MB" filter over the built list, units as in the UI; selection as ranges; Enter/double click — "Open"); `ResultsViewModel`: tab flag, `ActivePane.LargeFiles`, a hidden list never drives actions, the list is rebuilt on focus change and after deletion, deletion waits for its build; `IRowSelection` shared by both lists.
- **App:** `SelectorBar` "Contents | Large files", filter row with "N of M files" and a progress ring, `TableView` (template columns, sorting handled by the view model, menu as in "Contents"); `WinUI.TableView` package referenced (ADR-009), lock files updated; ru-RU / en-US strings.
- **ScanBench:** `model L` also measures top-1000 (perf.md "Model L").

### Found and fixed during the agent check
1. Template columns are not sortable by default: header clicks did nothing until `CanSort` + `SortMemberPath` were set.
2. After a filter or sort the table restored the highlight of rows that were still in the list, while the view model reset the selection: the card (and Del) acted on the open folder, not on the highlighted row. The table now clears its selection whenever the rows are replaced, as `ListView` does in "Contents".

### Checks
| What | Result |
|---|---|
| Build | ✅ 0 warnings (Debug) |
| Tests | ✅ 502/502 (+22: Core top-N and relative path, view model: build, hidden tab, focus change during build, 1000 limit, sorting, filter, selection, tab switch, open, delete, detach) |
| Coverage | Core 94.8% (`FileTree.Queries.cs` 97.6%), Presentation 96.0% (`LargeFilesViewModel` 98.2%) |
| NFR-PERF-06, model L | ✅ top-1000 median 13.9 ms from the root, 113 ms in the other size mode, 5.8 ms from a 1 M-file folder (≤ 200 ms) |
| Agent check in the app (UI Automation, `%TEMP%\FsmCheck-<GUID>`) | ✅ order, folders, extensions, "6 of 6 files"; Name/Size header sorting; filter 2.5 MB → "3 of 6"; selection → card; Delete → file to the Recycle Bin, list rebuilt; focus `A` → paths relative to `A` |
| NFR-PERF-04 (`FSM_UI_LAG_PROBE=1`) | ⚠ first showing of the tab 119 + 201 ms (table creation), then 0 pauses; within the 250 ms accepted in I2, optimization — I7.5 (perf.md) |
| Right-click menu, double click / Enter on a row | ☐ owner (not driven by the agent: they need the mouse/keyboard in the foreground window) |

### Temporary folders, Recycle Bin, system
- `%TEMP%\FsmCheck-7aa815be-d25e-4a8a-8e3c-eb20f8c50044` (6 files, 3 folders) created and deleted.
- **Placed in the Recycle Bin (not emptied, nothing restored):** `FsmCheck-7aa815be-d25e-4a8a-8e3c-eb20f8c50044-del.dat` (4 MB, zeros).
- During the check, keystrokes for the filter box ("2.5 Enter", "Ctrl+A Backspace Enter") went to the app window but not into the box; no action was logged and no window opened. Later steps used UI Automation only.

## Current item: I4.2 File types (2026-12-04) — confirmed by the owner 2026-12-04 (table as is, `iso` → "Other")

### Owner decisions (2026-12-04)
- Large groups only ("video — 300 GB"), no detail: Video, Audio, Images, Documents, Archives, Programs, System, Other. Disk images, Code, Databases removed.
- The main source is Windows (`AssocGetPerceivedType`); `categories.json` is only a short correction table where Windows is silent or wrong. FR-LIST-03, ARC-10, plan.md changed with the owner's consent.

### Done
- **Core:** `FileCategory` (8 values), `FileCategoryClassifier` (order System attribute → corrections → Windows hint → Other; cache per extension; strict JSON loader), `categories.json` v2 (20 corrections + colors of the 8 categories, embedded), `CategoryTotals`; `FileTree.GetFileTotals` (one pass over slots), `GetLargestFiles` with a `FileFilter`, extension id accessors.
- **Windows:** `PerceivedTypeHint` (`AssocGetPerceivedType`, registry read only).
- **Presentation:** `CategoriesViewModel` (background build like "Large files", only while shown); `LargeFilesViewModel`: category filter (rebuilds the list), "Type" column = category; `ResultsViewModel.SelectedTab` (three tabs; "Types" hands the actions to the focus); the classifier comes from DI.
- **App:** "Types" tab, chip "category ×" in "Large files", two-way tab sync, ru-RU / en-US strings (`Category_DiskImages`, `_Code`, `_Databases` removed; "Programs and libraries" → "Programs").
- **ScanBench:** `model L` also measures "Types", now with the Windows hint as in the app (perf.md).
- **Corrections:** pdf doc docx xls xlsx ppt pptx odt ods odp rtf epub md djvu → Documents; ts mts m2ts → Video; dll sys → Programs; psd → Images. `iso` is not in the table (Windows does not know it) → "Other". The owner reviews the table (plan.md "Awaiting owner").
- **Tests:** Presentation tests use a fake Windows hint (`txt` → Documents, as Windows); classifier tests check the order and the corrections (`ts` → Video over the "text" hint, `pdf` → Documents, System attribute over all).

### Checks
| What | Result |
|---|---|
| Build | ✅ 0 warnings (Debug) |
| Tests | ✅ 528/528 |
| Coverage | Core 95.2% (`FileCategoryClassifier` 100%) |
| Model L | ✅ "Types" 21.8 ms, top-1000 of a category 18.6 ms |
| App by hand, NFR-PERF-04 probe | ☐ not run by the agent; owner |

### Temporary folders, Recycle Bin, system
- Nothing created on disk, nothing in the Recycle Bin; the registry is only read (`AssocGetPerceivedType`).

## Current item: I4.3 Extensions (2026-12-04) — awaiting owner confirmation

### Done
- **Presentation:** `ExtensionsViewModel` (background build like "Types", only while shown; rows from `FileTree.GetFileTotals` per extension id: category of the extension and its color, size, count, average; sorting by any column); `LargeFilesViewModel`: extension filter next to the category filter, one at a time (`HasFilter`, `FilterText`, `ClearFilterCommand`); `ResultsViewModel`: fourth tab, click → "Large files" of the extension; `ITableSort` shared by both tables.
- **App:** "Extensions" tab (`TableView`, click → files), `TableSortBehavior` (was `LargeFilesTableBehavior`), ru-RU / en-US strings.
- **ux.md UX-07** clarified (no change of meaning): no-extension row, default order, click, one filter at a time.
- Category column = category of the extension; files with the `System` attribute stay in their extension row, so the sums match the folder.

### Checks
| What | Result |
|---|---|
| Build | ✅ 0 warnings (Debug) |
| Tests | ✅ 537/537 (+9: sums match the folder at the root and in a subfolder, case, no extension, sorting, hidden tab, filter by extension replaces the category, focus change, detach) |
| App by hand (tab, sorting, click → files, chip), NFR-PERF-04 probe | ☐ not run by the agent; owner |

### Temporary folders, Recycle Bin, system
- Nothing created on disk, nothing in the Recycle Bin.

## Documentation — 2026-12-04 (at the owner's request)
- Documents shortened by a third, duplicates and history removed; the spec review, I0 spike checklists and the empty reliability stub deleted (available in git).
- Files named by meaning without numbers (`plan.md`, `requirements.md`, `architecture.md`, `ux.md`, `decisions.md`, `vision.md`); research split across `vision.md` (VIS-07), `architecture.md` (ARC-18), ADR-004; cold start — in `perf.md`; checklists named by topic.
- One key format: a global key first in the heading (`FR-…`, `NFR-…`, `ARC-NN`, `UX-NN`, `VIS-NN`, `ADR-NNN`, `I3.2`); NFR budgets as headings; references in documents and code comments switched to keys (code meaning unchanged).
- Code rules moved from AGENTS.md to the skill `.claude/skills/fsm-code/SKILL.md`.
- Fixed: hard link accounting default in FR-SCAN-09 (off, ADR-007), WOF wording in FR-SCAN-06, test attribute name (`Requirement`), broken path to ScanBench.
- Translated to English (owner's request, to cut agent token cost): all of `docs/`, AGENTS.md, the `fsm-code` skill. Keys, heading levels, tables and line counts unchanged; UI labels taken from `en-US/Resources.resw` where they exist; numbers in English format. Code comments translated too (comments only; Cyrillic test data and `ru-RU` strings unchanged); the skill now requires English comments.

## Code cleanup — 2026-12-05 (at the owner's request, `/simplify` over the whole codebase)
- Behavior unchanged. `TabBuild<T>` (Presentation) now holds the background build of "Large files", "Types" and "Extensions" (active/stale, cancel, ModelVersion gate, `IdleAsync` for ARC-04) instead of three copies; "Contents" keeps its own simpler build.
- One HRESULT → Win32 helper (`ShellOutcome.ToWin32`, Core); `PathInputNormalizer.ToDisplayPath` replaces the scanner's copy; `StorageProbe` uses `DriveKind`; `VolumeService` timeout/slash helpers; `ResultsViewModel.ShowFocus`; category brushes cached; dead code removed (`Percent`, `DirectoryReader.Names` and others); shared test helpers moved to `Fakes.cs`.
- "Contents" list capacity = number of children (was the recursive file count: ~8 MB wasted at `C:\`).
- Checks: build 0 warnings; tests 550 passed, 9 skipped (UI tests and symlinks without privileges), 0 failed. App not run by the agent.
- Not done (bigger or behavior-changing, for the owner): shared row selection and sort for "Contents"/"Large files", one `SizeMode` instead of `SizeModeSelector`, deletion outcome → Core, error message for HRESULT codes on deletion, `File.Exists` treating "access denied" as missing, `FileTree` removal and `GetFileTotals` performance.
- Nothing created on disk, nothing in the Recycle Bin.

## UI tests for the manual checks — 2026-12-06 (at the owner's request)
- **Owner decision (2026-12-06):** tests may create and delete their own folder `<USB drive>\FsmCheck-<GUID>` on the drive the owner gave for tests (`FSM_USB_DRIVE`); nothing else on that drive is touched.
- New UI tests (`tests/FreeSpaceManager.App.UiTests`, opt-in `FSM_UI_TESTS=1`): `DeletionTests` — `checklists/deletion.md` items 1, 3–7; `UsbDriveTests` — item 8 on the USB drive, items 9a–9e on a `subst` drive letter over a temp folder (removed and defined again — no replugging), a real "Safely remove" variant `[TestCategory("Manual")]` with `FSM_USB_EJECT=1`; `DetailsTabsTests` — I4.1 (nested files largest first, menu, "Delete" from the menu, double click opens) and I4.3 (header sorting, row click → "Large files" with a chip, chip click removes it). Windows windows are answered by AutomationId (their names follow the Windows language).
- **Found and fixed (I4.1, I4.3):** a TableView handles pointer and keys in its cells, so in "Large files" double click and Enter did nothing, and in "Extensions" a row click did not open the files (`ItemClick` is never raised). `ListBehaviors` subscribes with `handledEventsToo` for a TableView; `ItemClickBehaviors` uses a tap on a data row for a TableView.
- For UI Automation: AutomationIds on the InfoBars, the chart center texts, the tabs and the "Extensions" table; the reason "Delete" is disabled is also the button's HelpText (Narrator).
- A real eject with three app windows open on the drive succeeded: the app does not hold the volume.
- Checks: build 0 warnings; tests 569 passed, 22 skipped (UI tests without opt-in), 0 failed; UI tests 21 passed, 1 skipped (the real-eject variant needs `FSM_USB_EJECT=1` and a replug).
- **Placed in the Recycle Bin (not emptied, nothing restored):** `Fsm-<GUID>.bin` test files and `Fsm-<GUID>` folders of the UI test runs (items 1, 3, 6 — about 1500 files from item 6 — and "Delete" from "Large files").
- `subst` letters are removed by the tests; `D:\FsmCheck-<GUID>` folders left by interrupted runs were deleted.
