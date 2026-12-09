# Implementation plan

> Stages: **goal → tasks → done criteria → demo to the owner**. The next stage starts only after the owner confirms; after a stage, `docs/progress.md` is updated.
> Status marks: ✅ done and confirmed by the owner · 🔄 in progress (built, awaiting owner confirmation) · ⛔ excluded by the owner · no mark — not started.
> Each item: **what**, **why**, **done when** — for the owner, in plain language; **"Where to look"** — for the agent: everything this particular item needs (section keys FR-/NFR-, ARC-, UX-, ADR-, checklists, code). An item is done on its own, from its own references and the common rule below.

**Common to every item:** the program builds without warnings, all tests pass, the window does not freeze, labels are translated, documents are updated. For the agent: skill `fsm-code` "Done when"; NFR-QA-01/02, NFR-SAFE-01, NFR-PRIV-01, NFR-LOG-01, NFR-REL-02, NFR-PERF-04.

---

## Phase 1 — first complete version

**Done:** I0 — setup and library checks; I1 — model and scanner (≈ 10 s on the system drive); I2 — main window, start screen, progress, tree and "Contents"; I3 — file actions and deletion (confirmed 2026-12-06); I4.1–I4.3 — details panel items (confirmed 2026-12-04/06); I5.1 — sunburst diagram (confirmed 2026-12-06). Results — `docs/progress.md`.

---

### ✅ I3 File actions and deletion — done (confirmed 2026-12-06)
Why this stage: finding the "heavy" stuff is not enough — you need to be able to remove it. Actions work from the tree and the list; the diagram (I5) will get the same menu.

#### ✅ I3.1 Safe actions — done (confirmed 2026-12-04)
- What: Open, Show in File Explorer, Copy path, Properties — via right-click on a tree or list row, buttons in the "Selection" card, and hotkeys.
- Why: do something with what you found right away.
- Done when: "Open" works as in File Explorer (Windows decides, owner decision 2026-12-04); before opening a file that will be downloaded from the cloud — a warning, default "Cancel" (test); when opening more than 5 File Explorer windows — a question (test); in "Contents" several rows can be selected.
- Where to look: FR-ACT-01, FR-ACT-02, FR-ACT-03, FR-ACT-04, FR-VIZ-08 (menu contents); ARC-11 (shell operations table); UX-02 ("Selection" card in the layout), UX-09 (Enter, Ctrl+E, Ctrl+Shift+C, Alt+Enter, Menu/Shift+F10); ADR-008, ADR-018 ("Open" as in File Explorer).

#### ✅ I3.2 Deletion to the Recycle Bin — as in File Explorer — done (confirmed 2026-12-06)
- What: the "Delete" button, the menu item and Del send the selected items to the Windows Recycle Bin exactly as File Explorer does: Windows asks for confirmation if the user has it turned on (otherwise the app asks, ADR-019), shows progress, "File in use — Try again / Skip", and asks "Delete permanently?" when an item cannot go to the Recycle Bin (owner decision 2026-12-04).
- Why: free up space simply and reversibly, with the familiar Windows behavior.
- Done when:
  - Del and the button delete as File Explorer does; nothing is deleted without an explicit user command; Windows windows are not hidden;
  - after deletion the numbers drop immediately without a rescan — only for what actually went; if the current folder is deleted — go one level up;
  - the message does not promise free space while the files are in the Recycle Bin and offers to open it; items deleted permanently are named in the message;
  - the manual list `checklists/deletion.md` is passed; the "Delete permanently?" question is confirmed in practice.
- Where to look: FR-ACT-06, FR-ACT-09, FR-MODEL-01 (focus after deletion), NFR-SAFE-02; ARC-11 "Deletion pipeline", ARC-05 (`RemoveSubtrees` — `src/FreeSpaceManager.Core/Model/FileTree.Mutations.cs`); UX-08, UX-09 (Del); ADR-010, ADR-016, ADR-017 (flags and `PostDeleteItem` codes, spike S2 `--explorer`); spike code `spikes/Spike.S2.Delete/ExplorerMode.cs`; checklist `checklists/deletion.md` items 1–8.

#### ⛔ I3.3 Protected items — excluded (owner, 2026-12-04): Windows decides
System folders are protected by Windows permissions; the program runs without administrator rights (ADR-017).

#### ⛔ I3.4 Drives without a Recycle Bin — excluded (owner, 2026-12-04): Windows decides
Windows itself asks "Delete permanently?" (ADR-017).

#### ✅ I3.5 Drive disconnected after the scan — done (confirmed 2026-12-06)
- What: the result can be viewed, all file actions are disabled (Copy path too), a "Volume unavailable" message at the top; it stays until a new scan even if the drive comes back; F5 without the drive — as now (owner decisions 2026-12-04).
- Why: do not try to act on files that are not there right now; deleting on a vanished drive must not corrupt the numbers.
- Done when: the message appears within 5 s with the window active and at once when the window is reactivated; no action (button, menu, key, double-click) reaches Windows without the drive — tests; deletion with the drive gone changes nothing in the result — tests; manual check `checklists/deletion.md` item 9 with a USB drive is passed.
- Where to look: NFR-REL-03, FR-MODEL-02 ("Volume vanished after scan" row); ARC-07 (`VolumeWatch`); UX-05 (InfoBar); code `src/FreeSpaceManager.Presentation/ViewModels/SelectionActionsViewModel.cs`, `ResultsViewModel.ApplyDeletionAsync`; checklist `checklists/deletion.md` item 9.

**Done when (whole stage):** the manual list `checklists/deletion.md` is passed (only in a temporary test folder; only test files go to the Recycle Bin — the owner is informed).

---

### ✅ I4 Details panel — done (confirmed 2026-12-07)
Why this stage: answer the question "which files exactly take up the space" without walking folders by hand.

#### ✅ I4.1 Large files — done (confirmed 2026-12-06)
- What: the 1000 largest files inside the current folder — sorting, "at least N MB" filter, multi-row selection; deletion is also possible from here (I3). No name search; the "Type" column shows the extension until I4.2; a file with hard links is listed once (owner decisions 2026-12-04).
- Why: the largest files often sit deep, and finding them folder by folder takes long.
- Done when: the list is built in no more than 0.2 s on model L and is recalculated in the background when the folder changes.
- Where to look: FR-LIST-02, NFR-PERF-06, FR-MODEL-01 (background calculations check `ModelVersion`); ARC-16 (sub-budgets); UX-07 "Large files"; ADR-009 (WinUI.TableView: row models without `required`/`init`); measurement — `tools/ScanBench` (`model L`), `docs/perf.md`.

#### ✅ I4.2 File types — done (confirmed 2026-12-04)
- What: how much is taken by large groups — video, music, images, documents, archives, programs, system, other; clicking a type shows its files.
- Why: you see "what" there is a lot of on the drive, not only "where".
- From the owner: review the short correction table (~20 extensions; the rest comes from Windows).
- Done when: classification tests (system attribute → table → Windows hint → "Other").
- Where to look: FR-LIST-03; ARC-10 (`AssocGetPerceivedType`, `categories.json` corrections); UX-07 "Categories".

#### ✅ I4.3 Extensions — done (confirmed 2026-12-06)
- What: the same by extension (.mp4, .zip …) with file count and average size; clicking shows the files with that extension.
- Why: more precise than types — e.g. to tell .iso from .vhdx.
- Done when: sums by extension match the sum of the folder's files (tests).
- Where to look: FR-LIST-04; ARC-10; UX-07 "Extensions".

**Done when (whole stage):** items I4.1–I4.3 confirmed; the timed run of VIS-04 G1 was dropped by the owner (2026-12-07).

---

### ✅ I5 Sunburst diagram — the key feature — done (confirmed 2026-12-07)
Why this stage: see at once and visually where the "heavy" stuff is on the drive.

#### ✅ I5.1 Diagram — done (confirmed 2026-12-06)
- What: in the center — the current folder (name, size, file count), around it in rings — subfolders and files; sector size is proportional to space; small items are merged into "N small items"; labels — where they fit.
- Why: the program's main feature — see the structure of used space at a glance.
- Rendering: own drawing on Win2D, no chart library (ADR-004, confirmed by the owner 2026-12-06).
- Done when: smooth (frame ≤ 8 ms) on the system drive; a folder with 100,000 small files — layout only, in memory (owner 2026-12-06); layout of a new folder ≤ 50 ms on model L; an empty folder, a single child and a folder of only small items are shown correctly (tests); Core coverage ≥ 80%.
- Where to look: FR-VIZ-01, FR-VIZ-02, FR-VIZ-06, FR-MODEL-02, NFR-PERF-05, NFR-PERF-06; ARC-08 (`SunburstLayout`), ARC-09 (Win2D rendering), ARC-16; UX-06 (labels, center); ADR-004.

#### ✅ I5.2 Hover and link with the lists — done (confirmed 2026-12-06)
- What: the sector under the cursor is highlighted, tooltip — name, size, file count, date (FR-VIZ-03); the "Under cursor" card; hovering a row of any list highlights its sector; the diagram, tree and lists always show the same folder.
- Why: understand what is under the cursor without clicking.
- Done when: response within one frame; changing the folder anywhere changes it everywhere.
- Where to look: FR-VIZ-03, FR-LIST-01, FR-LIST-05; ARC-08 (`SunburstHitTest`); UX-02 (card layout), UX-06, UX-07.

#### ✅ I5.3 Navigation by click — done (confirmed 2026-12-06)
- What: click on a folder — smooth transition into it, on the center — one step up, on a file — selection, on small items — their contents in the list.
- Why: "drill down" into the needed folder right on the diagram.
- Done when: a double click does not "skip" two levels; animation is disabled if it is turned off in Windows.
- Where to look: FR-VIZ-04 (no history — it is in I7), FR-VIZ-02 (click on an aggregate); ARC-09 (animation); UX-06.

#### ✅ I5.4 Colors — done (confirmed 2026-12-07)
- What: coloring by branch (a palette distinguishable with color vision deficiencies), by file type (from I4) and by age; light, dark and high-contrast themes.
- Why: tell branches and file types apart at first glance.
- From the owner: approve the colors.
- Done when: colors approved; marks ☁ (cloud, not downloaded) and ⓘ (unaccounted space) drawn on the chart (UX-06); in the high-contrast theme — system colors and outlines.
- Where to look: FR-VIZ-05, NFR-UX-01; ARC-10 (category colors); UX-06 "Colors". From design: exact palettes (Okabe-Ito by branch, category colors, age scale) for the light and dark theme, contrast check and color-blindness simulation.

#### ✅ I5.5 Menu and keyboard — done (confirmed 2026-12-07)
- What: right-click on a sector — the same actions as in I3; arrow-key navigation; Narrator announces the selected sector; double-click on a file — open (UX-06). A folder can be selected (right click, keys) without becoming the focus (owner, 2026-12-07).
- Why: everything is available without a mouse too.
- Done when: all menu actions work from the diagram; Narrator reads the name and size.
- Where to look: FR-VIZ-07, FR-VIZ-08, NFR-A11Y-01; UX-06, UX-09; ADR-018.

---

### I6 Settings, languages, File Explorer, release
Why this stage: bring the program to the "copy the folder — use it" state.

#### ✅ I6.0 New look — done (confirmed 2026-12-09)
- What: the layout and visual language approved by the owner 2026-12-07 — Mica with layered cards, rail (Disks, Analysis, Settings), one-row command bar with the selection actions, Folders | Details | Chart, the chart's header (navigation, breadcrumbs, volume space) and footer (color scheme, size mode), status bar with hover and selection details; the "Under cursor / Selection" card removed; start screen with one folder field ("Browse…" inside, "Analyze" after it) and recent paths; share bars in the segment color.
- Why: the app looked like a rough draft; one place per thing, the panes in the order they depend on each other.
- Done when: the main and start screens match UX-02/UX-03 in light, dark and High Contrast; nothing the card offered is lost (its text — status bar, its buttons — command bar, Delete hint for Narrator); UI tests and their AutomationIds moved from the card to the command bar and pass; going to Disks keeps the last result, which is released when the next scan starts — never two trees in memory (NFR-PERF-02); `checklists/deletion.md` 9a, `file-actions.md` 8, 10 and `scan-and-navigation.md` 15 re-checked.
- Where to look: UX-01, UX-02, UX-03, UX-06, UX-07, UX-08; FR-VIZ-03, FR-VIZ-05, FR-LIST-01, FR-LIST-05, FR-ACT-06, NFR-UX-01; mock — link in UX-02; code `src/FreeSpaceManager.App/Views/` (`MainWindow`, `ResultsView`, `StartView`), `tests/FreeSpaceManager.App.UiTests`.

#### ✅ I6.0a Compact layout — done (confirmed 2026-12-09)
- What: the compact variant approved by the owner 2026-12-07, on top of I6.0 — the commands move into the title bar (icon only, tooltips), the rail becomes a Disks | Analysis switch and a gear there, the command bar card and the "Folders" header go, the breadcrumbs take the whole chart header, the volume becomes Used · Free · Total columns in the chart footer, the access errors InfoBar goes (the status bar's "⚠ N" stays); plus the I6.0 review findings (untranslated ru-RU strings).
- Why: space for the content — about 60 px of height and 56 px of width back; nothing said twice.
- Done when: the main and start screens match UX-02/UX-03 in light, dark and High Contrast; the window drags by the free part of the title bar; every accelerator and AutomationId of I6.0 still works (UI tests pass); Narrator reads each title bar command's name and, for a disabled Delete, why; no English strings in the ru-RU UI; `checklists/scan-and-navigation.md` 10, 15, 16 and `file-actions.md` 10 re-checked.
- Where to look: UX-02, UX-03, UX-05; FR-SCAN-05, FR-SCAN-08, FR-SET-01; mock — link in UX-02, board "Анализ: вариант 2"; code `src/FreeSpaceManager.App/Views/` (`MainWindow`, `ResultsView`, `StartView`), `tests/FreeSpaceManager.App.UiTests`.

#### ✅ I6.0b Details without tables, icon, switches — done (confirmed 2026-12-09)
- What: the Details pane redrawn as rows (owner, 2026-12-07) — tabs Contents | Files | Types, Types with "Categories | Extensions", the size filter as a chip with a menu, tiles tinted with the item's color; `WinUI.TableView` removed; the app icon (.ico and the title bar mark); one segmented switch style for Disks | Analysis, Color and Categories | Extensions; plus I6.0a leftovers — the footer volume columns at narrow widths, "⋯" reachable at the minimum width, the mock's accent and critical command icons.
- Why: the tables broke the style and clipped every value at 384 px; one look for every tab and switch.
- Done when: UX-07, UX-01 (switches) and UX-11 (icon) are met in light, dark and High Contrast; Files and Types keep every function of the old Large files, Types and Extensions (filters, chips, sorting, multi-selection, menu, Enter, double click, Del, click → files); no `WinUI.TableView` reference left; the icon shows in the title bar, the taskbar and Alt+Tab; UI tests pass; `checklists/file-actions.md` and `deletion.md` items that use "Large files" re-checked.
- Where to look: UX-01, UX-02, UX-07, UX-11; FR-LIST-02, FR-LIST-03, FR-LIST-04, FR-VIZ-05; ADR-009; mock — link in UX-02, boards "Подробности: вкладки без таблиц" and "Значок приложения"; code `src/FreeSpaceManager.App/Views/ResultsView.xaml`, `tests/FreeSpaceManager.App.UiTests`.

#### I6.1, I6.2 — postponed to the backlog (owner, 2026-12-09)
The settings page and recent paths are in the Backlog below; the numbers stay free.

#### I6.3 Languages
- What: English, Russian, Ukrainian, French and German by the Windows display language (no own switch — owner, 2026-12-07; five languages — owner, 2026-12-09), numbers and dates in the language's format; the Store package declares the five.
- Why: the program speaks the user's language.
- Done when: run in each of the five languages (`FSM_UI_LANGUAGE`, ARC-14), all labels are in that language and none is clipped at the minimum window width; the Store package lists the five languages.
- Where to look: NFR-L10N-01; ARC-14 (language at startup); UX-10; ADR-003.

#### I6.4 Store build and the "Analyze disk usage" item in the File Explorer menu
- What: a second build — the same app packaged as MSIX for the Microsoft Store (owner, 2026-12-09) — with the item in the Windows 11 top-level menu of a folder and a folder background (no drive: the manifest has no type for it). The folder build is unchanged and has no item. No registry writes, no toggle, no `--register-shell`. Two steps: (1) a spike — the packaged app runs; where its settings and logs go; it can read every folder it scans; (2) the `IExplorerCommand` component and the manifest declaration.
- Why: start the analysis right from File Explorer, one click, without "Show more options".
- From the owner: a Microsoft Store developer account and a reserved app name (needed for the package identity and for publishing).
- Done when: the spike's answers are written into ADR-020; in the packaged build the item works on a folder and a folder background; the folder build adds nothing to File Explorer; neither build writes to the registry.
- Where to look: FR-INT-02, FR-INT-01; ARC-13; ADR-020, ADR-003; `FreeSpaceManager.App.csproj` (packaging settings).

#### I6.5 Narrow window, accessibility
- What: narrow-window layout (UX-02: < 1150 and < 900 effective px), checks with keyboard, Narrator, in high-contrast and dark theme.
- Why: convenient on a small screen and for people with special needs.
- Done when: Accessibility Insights checks without serious issues.
- Where to look: NFR-A11Y-01, NFR-UX-01; UX-02 (narrow window).

#### I6.6 Reliability
- What: check that the program does not crash on unusual paths, on drive ejection and with several windows at once.
- Why: confidence that it works on any drive.
- Done when: checklist `checklists/reliability.md` for NFR-REL-01/03/04 is written and passed.
- Where to look: NFR-REL-01, NFR-REL-03, NFR-REL-04; `checklists/deletion.md` item 9 (volume ejected).

#### I6.7 Release
- What: script `build/publish.ps1` (without extra language folders), cold start ≤ 1.5 s, final measurements in `docs/perf.md`.
- Why: get a ready program folder.
- Done when: the folder `artifacts/FreeSpaceManager-win-x64/` works "copy — run"; a second script builds the Store package (I6.4), which installs and starts locally; uploading it to the Store is the owner's.
- Where to look: NFR-PERF-03, NFR-BUILD-01; ADR-003; `docs/perf.md` (folder size, startup); `perf.md` "Cold start"; publish is currently 281 MB because of WinAppSDK language folders.

**Done when (whole stage):** all mandatory (P1) requirements are met or moved with the owner's consent (entry in progress.md); Core coverage ≥ 80%.

---

### I7 Polishing navigation and recalculation
Why this stage: make what already works more convenient. No new features.

#### I7.1 "Back" and "Forward"
- What: as in a browser — buttons, Alt+←/→, mouse side buttons.
- Why: return to where you were, not only one level up.
- Done when: transitions from the tree, list, path breadcrumbs and diagram are remembered and can be walked both ways (tests).
- Where to look: FR-VIZ-04 (history), FR-MODEL-01 (history); UX-02 (buttons), UX-09.

#### I7.2 "On disk / Logical size" toggle
- What: currently space on disk is always shown; the toggle will show the data size (they differ for compressed and cloud files).
- Why: see both sides — how much data there is and how much space it really takes.
- Done when: recalculation without scanning; "unaccounted space" is hidden in logical mode.
- Where to look: FR-SCAN-08, FR-SCAN-10; ARC-05 (sorting); UX-02 (toggle); size selection stub — `src/FreeSpaceManager.Presentation/ViewModels/ResultsViewModel.cs`.

#### I7.3 Rescan one folder
- What: refresh data only for the selected folder.
- Why: do not wait for the whole drive to be scanned.
- Done when: the rest of the tree does not change, parent sums are recalculated (integration test).
- Where to look: FR-SCAN-11, FR-VIZ-08 (menu item); ARC-05 (`ReplaceSubtree` — `src/FreeSpaceManager.Core/Model/FileTree.Mutations.cs`).

#### I7.4 Correctness under any changes
- What: after rescanning a folder or the whole drive, the program stays on the nearest existing folder; history and selection are cleared of what has disappeared.
- Why: the program does not show what no longer exists.
- Done when: tests for each case.
- Where to look: FR-MODEL-01; ARC-05; ADR-016.

#### I7.5 Smoothness
- What: if pauses on screen changes become noticeable — optimization.
- Why: the window must not freeze.
- Done when: delays are within budget or explicitly accepted by the owner.
- Where to look: NFR-PERF-04; `docs/perf.md` "NFR-PERF-04" (`FSM_UI_LAG_PROBE` method, where the delays are and why).

---

## Awaiting owner
The single list; the log and checklists only link here.
| What | When |
|---|---|
| Manual items in `checklists/file-actions.md` | when convenient |
| Manual items in `checklists/scan-and-navigation.md` (drag and drop, second monitor, scaling, Narrator, UNC) | before I6 |
| OneDrive with files not downloaded — `checklists/cloud-files.md`, `file-actions.md` item 11 | I6 |
| Cold start after reboot — `perf.md` "Cold start" | I6 |
| Store build: the item, the AppData folder, the UI language and `runFullTrust` in a package signed and installed by the Store (after the owner's submission) | I6.4 |
| Ukrainian, French and German strings: a native speaker's look before the Store submission (translated by the agent) | I6.3 |
| Test VHD for "unaccounted space" — `docs/perf.md` | optional |
| USB drive without a Recycle Bin — `checklists/deletion.md` item 8 | optional |

---

## Backlog
Known work postponed by the owner, not yet assigned to an item.
| What | Details |
|---|---|
| Race after deletion: a background list build may read the tree while `RemoveSubtrees` changes it (single writer, ARC-04) | Found by reading `ResultsViewModel.ApplyDeletionAsync`, not reproduced. It awaits only the builds that exist when the wait starts; navigation, sorting and tab switches do not check `IsDeleting`. Postponed 2026-12-05 |
| Settings page (was I6.1) | A short page behind the title bar gear (owner, 2026-12-07): hard link accounting (FR-SCAN-09, ADR-007), "About" (name and version), open the logs folder; the last chart color scheme remembered (the size mode — with I7.2, no switch exists yet). Done when: settings are saved; a corrupted file does not break startup; several windows do not corrupt the file. Where to look: FR-SET-01, FR-SET-03, NFR-REL-04, NFR-BUILD-01; ADR-007, ADR-012; `src/FreeSpaceManager.Core/Settings/`. The settings copy is held only by `WindowPlacementService` and saved on window close, so a second writer must share it. Postponed 2026-12-09 |
| Recent paths (was I6.2) | The last 5 folders on the start screen, non-existent ones grayed out, a "Clear" button; kept between launches. Where to look: FR-SET-02; UX-03; ADR-012. Postponed 2026-12-09 |
| Alt+Enter (Properties, UX-09) does nothing when an item is selected in a list; it works when the item is selected on the chart | Reported by the owner after trying the app by hand; everything else works. Cause not investigated. `progress.md` already notes the same symptom as present before I6.0 (a "Contents" row). Postponed 2026-12-09 |

---

## Phase 2
| # | Work | Requirements |
|---|---|---|
| P2-1 | Treemap, view switcher | FR-VIZ-09; cushion shading and labels |
| P2-2 | MftScanner + administrator mode + comparison with ApiScanner | FR-SCAN-12, FR-INT-03 |
| P2-3 | Search and filters with highlighting | FR-LIST-06 |
| P2-4 | CSV export | FR-LIST-07 |
| P2-5 | Save/load a scan | FR-LIST-08 |
| P2-6 | Native shell menu | FR-ACT-10 |
| P2-8 | File icons, taskbar progress, properties for multiple items | UX-11, UX-04, FR-ACT-04 |
| P2-9 | Full UIA navigation over segments | FR-VIZ-07 |
| P2-10 | User-defined categories | FR-LIST-03 |
| P2-11 | Native AOT experiment → ADR | — |

## Phase 3
Duplicates (size → partial hash → XxHash3, excluding cloud files and hard links), snapshot comparison, live update (FR-SCAN-13), preview (FR-ACT-12), drag out (FR-ACT-11), icicle (FR-VIZ-10), undo deletion (`FOFX_ADDUNDORECORD` + model sync), "Empty Recycle Bin" from the app.

---

## Risks
| Risk | Likelihood | Mitigation |
|---|---|---|
| Windows destroys an item without asking (a case the S2 spike did not cover) | Low | Flags without `FOF_NOCONFIRMATION` (ADR-017); manual checklist; the `PreDeleteItem` veto is known from S2 if needed |
| API scan speed below target | Low (≈ 10 s with a 30 s budget) | MFT in P2 |
| Win2D performance | Low | Culling < 0.3 px, ring limit, cache |
| Memory > budget | Low (335–436 MB at 600) | Monitor; struct-of-arrays, FileId only where needed |
