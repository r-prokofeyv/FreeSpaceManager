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

**I5.2. Hover and link with the lists — confirmed 2026-12-06.** `SunburstHighlight` (path to the center; the segment of a list row: own, "N small items" or nearest drawn ancestor), hover overlay over the cached scene, own tooltip at the cursor, "Under cursor" card (buttons still act on the selection — revisit in I5.3), `HoverBehaviors` on the tree, "Contents" and "Large files". Owner decision: no percentages in the tooltip and the card (FR-VIZ-03, UX-02). A hover crash from missing `.resw` keys fixed; `StringKeysTests` guards every ViewModel key in both languages. Chart size is always "on disk" — must follow the size mode in I7. 617 tests passed, 23 skipped. Hover frame time and UI lag not measured.

**I5.3. Navigation by click — confirmed 2026-12-06.** `ChartViewModel.ClickAt` via `IChartHost`: folder → focus, center → up, file → selection in a new chart pane `ActivePane.Chart` (thick outline, look — I5.4), "N small items" → "Contents" filtered by them with a chip; an aggregate deeper than ring 1 first focuses its folder (owner decisions; FR-VIZ-02, FR-VIZ-04, UX-06). Zoom 250 ms ease-out (`SunburstTransition`, ARC-08 updated), off when Windows animations are off; clicks ignored during the zoom and while the new layout builds; a double click goes one level. Code review and `/simplify` follow-ups in; UI scenarios `ChartClickTests` with the real mouse. 663 tests (27 skipped), Core coverage 96.1%. Not measured: transition frame time (NFR-PERF-05). Not done: the "turn animation off" setting (FR-VIZ-04 AC1) — I6.1.

## I5.4. Colors — in progress (awaiting the owner)
- **Owner decision (2026-12-07):** colors approved from the proposal page (contrast by WCAG, distance ΔE in OKLab, color vision deficiencies simulated by Machado 2009): new Okabe-Ito order by branch, Okabe-Ito + two grays for the categories (also in "Types"/"Extensions"), folders "by type" — the largest category muted, a 6-step blue age scale by fixed edges with folders by their newest file, High Contrast — system colors and outlines, the double selection outline, labels by the higher contrast, dark neutrals. Values — FR-VIZ-05, UX-06.
- Core: `ChartScheme`, `AgeScale`, `SunburstColoring` (color keys `Category`/`AgeStep` on segments, one pass over the slots; `SunburstLayout.HasColorKeys`), `ChartPalette` by scheme with `HighContrast(...)`; `TextOn` now linearizes and picks the higher contrast (the old 0.5 threshold gave white on vermillion at 3.9 : 1). `categories.json` version 3.
- Presentation: `ChartViewModel.Scheme` and `SetSchemeCommand` (keys built only for "by type"/"by age"; switching between keyed schemes only redraws), `ChartViewModel.Mark`. App: color menu in the command bar (UX-02), High Contrast palette from the system colors and its change event, outlines, ☁/ⓘ before labels (Segoe Fluent Icons), the selection look.
- Not as approved: in High Contrast hover and selection are outlines in the selection color, not a fill (a fill would cover the label of the cached scene) — plan.md "Awaiting owner".
- Checks: build 0 warnings; tests 669 passed, 27 skipped (UI tests without opt-in, symlinks without privileges), 0 failed. Layout with color keys on model L — median 39.6 ms (`perf.md`). The app was not checked visually by the agent.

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
