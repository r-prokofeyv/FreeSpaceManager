# Progress log

> Stage results. In detail — only the current stage; completed ones get a few lines, details in git (`git log -- docs/progress.md`). What awaits the owner — only in plan.md "Awaiting owner". Measurements — `perf.md`.

## Completed stages

**I0. Preparation — confirmed 2026-11-20.** Repository, build (CPM, lock files, warnings = errors), app shell (Mica, TitleBar, DI, Serilog, global handlers, strings in .resw). Spikes: S1 — UI libraries work (ADR-009); S2 — deletion via `IFileOperation` and COM via CsWin32 (ADR-008, ADR-013); S3 — folder publish runs. One spike file remains in the Recycle Bin: `FsmSpike-de92f700-0ec0-4355-b205-531edbf04152.txt`.

**I1. Model and scanner — confirmed 2026-11-21.** `FileTree`, `PathInputNormalizer`, `ApiScanner` (multithreaded, reparse table, cloud rules, WOF refinement), hard links in two ways, `IVolumeService`, "unaccounted space", ScanBench. Owner decisions: measurement reference — `C:\` and model L in memory, datasets are not generated on disk; hard link accounting off by default (ADR-007); WOF — size refinement via a separate query. 184 tests, Core coverage 98.6%.

**I2. UI and scanning — confirmed 2026-12-04.** Presentation project (ViewModels without WinUI), main window, start screen, progress and cancellation, tree and "Contents", Up, breadcrumbs, F5, window state saving, `SettingsStore`, GC Aggressive after a scan (fixed a tree leak between scans), diagnostics `FSM_UI_LAG_PROBE` / `FSM_LOG_DEBUG`. UI pauses outside a scan (up to 250 ms) accepted by the owner; optimization — I7.5. 324 tests.

**I3.1. Safe actions — confirmed 2026-12-04.** Open (as in File Explorer, ADR-018), Show in File Explorer, Copy path, Properties; `StaThread` for shell calls; multi-row selection in "Contents"; cloud warning before opening. 393 tests.

**Plan revision — 2026-12-04.** New order of stages I3–I7 (plan.md). Deletion only to the Windows Recycle Bin (ADR-017): "Deferred", permanent deletion and drag-to-"Deferred" are excluded.

**I3. File actions and deletion — confirmed 2026-12-06.** I3.2: deletion to the Windows Recycle Bin via `IFileOperation` as in File Explorer (ADR-017; the app confirms when Windows does not, ADR-019), `FileTree.RemoveSubtrees`, numbers drop without a rescan, message per ADR-010 with "Open Recycle Bin"; a right click selects the row. I3.5: `VolumeWatch` (5 s poll, probe on activation and before every action), sticky "Volume unavailable" InfoBar, all file actions blocked. I3.3, I3.4 excluded (Windows decides). `checklists/deletion.md` items 1–9e passed by UI tests 2026-12-06. Spike and check files left in the Recycle Bin: `FsmSpike-26f3fe9b-…-*`, `FsmSpike-f189f037-…-*`, `FsmCheck-<GUID>-*` (full list in git).

**I4.1–I4.3. Details panel — confirmed 2026-12-04 (I4.2) and 2026-12-06.** "Large files" (`FileTree.GetLargestFiles`, top-1000 13.9 ms on model L, "at least N MB" filter), "Types" (`FileCategoryClassifier`: System attribute → `categories.json` corrections → `AssocGetPerceivedType` → Other), "Extensions" (sums match the folder); category or extension chip in "Large files"; shared `TabBuild<T>`. TableView double click, Enter and row click fixed 2026-12-06. The stage check (30 s run, VIS-04) — plan.md "Awaiting owner".

**I5.1. Diagram — confirmed 2026-12-06.** Own Win2D drawing, no chart library (ADR-004). Core `Charts/`: `SunburstLayout` (ring by ring, "N small items" below 1°, a lone small child keeps its own segment), geometry, hit test, provisional 7-color palette (FR-VIZ-05 updated). `ChartViewModel` built in the background via `TabBuild`; `SunburstChart` caches the scene in a `CanvasCommandList`; labels bent along the arc glyph by glyph, right-to-left scripts included, drawn only where they fit (FR-VIZ-06 updated: inner edge of the line); center per UX-06. Layout ≤ 15 ms on model L, 1.2 ms for 100,000 small items; replay frame 0.57 ms, scene 9.7 ms; the first scene after start 40–49 ms (ARC-16 partially, I7.5). ☁ and ⓘ marks moved to I5.4. 603 tests, Core coverage 96%. Created and deleted only `%TEMP%\FsmRtl-<GUID>` folders.

## I5.2 Hover and link with the lists — awaiting confirmation
- **Owner decision (2026-12-06):** no percentages in the tooltip and the "Under cursor" card — "% of folder / % of all" read ambiguously (of which folder?) and are not needed there; they show name, size, file count (folders) and date. FR-VIZ-03, UX-02 and plan I5.2 updated. The "%" column of "Contents" is unchanged.
- Core: `SunburstHighlight` — path to the center (one binary search per ring) and the segment of a list row (own, "N small items", or nearest drawn ancestor; none for a stale layout). Hover colors in `ChartPalette` (provisional, I5.4).
- `ChartViewModel`: `HoveredIndex`, `Hover` (title, details, glyph), `HoverAt`/`HoverNode`/`ClearHover`, `HoverRowCommand`; cleared on every new layout. The card shows the item under the chart pointer with an "Under cursor" caption and returns to the selection; buttons always act on the selection. Row hover highlights the sector only.
- `SunburstChart`: pointer → hit test → view model; the highlight is drawn over the replayed scene; own tooltip that follows the pointer (`ChartToolTip`). `HoverBehaviors` on the tree, "Contents" and "Large files".
- Fixed during the owner's check: hovering a sector crashed with `NamedResource Not Found` — the new strings were missing from `.resw`. New guard `StringKeysTests`: every key the ViewModels use exists in both languages (`FakeStrings` answers any key, so unit tests could not see it).
- Code review fixes: a hovered row's sector is found again in the new layout after a folder change (was lost until the pointer left the row); scrolling a list drops the old row's highlight; no chart hover while the layout is missing or stale (was an empty tooltip with "0 B"); UX-02 tooltip line points to FR-VIZ-03.
- Checks: build 0 warnings; tests 617 passed, 23 skipped (opt-in UI tests), 0 failed. Not measured by the agent: hover frame time (`FSM_FRAME_PROBE=1`, NFR-PERF-05) and UI lag — need the app on `C:\`.

## Owner decision (2026-12-05): memory budget
NFR-PERF-02 raised from 450 to 600 MB: a guard against leaks and bloat. `NodeTraits` is a plain `int` enum (ARC-05), a node grew from 88 to 96 bytes. Memory on `C:\` not re-measured.

## Owner decision (2026-12-05): analyzers
All `src` projects: .NET analysis level `10.0-all` (pinned), additional SonarAnalyzer rules (NFR-QA-02, `.editorconfig`); tests stay without SonarAnalyzer. Build SDK — .NET 11 (ARC-01), model limit ≤ 160 B/node (NFR-PERF-02); the post-deletion race is in the `plan.md` backlog.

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
