# Implementation plan

> Stages: **goal → tasks → done criteria → demo to the owner**. The next stage starts only after the owner confirms; after a stage, `docs/progress.md` is updated.
> Each item: **what**, **why**, **done when** — for the owner, in plain language; **"Where to look"** — for the agent: everything this particular item needs (section keys FR-/NFR-, ARC-, UX-, ADR-, checklists, code). An item is done on its own, from its own references and the common rule below.

**Common to every item:** the program builds without warnings, all tests pass, the window does not freeze, labels are translated, documents are updated. For the agent: skill `fsm-code` "Done when"; NFR-QA-01/02, NFR-SAFE-01, NFR-PRIV-01, NFR-LOG-01, NFR-REL-02, NFR-PERF-04.

---

## Phase 1 — first complete version

**Done:** I0 — setup and library checks; I1 — model and scanner (≈ 10 s on the system drive); I2 — main window, start screen, progress, tree and "Contents"; I3.1 — safe actions (awaiting confirmation). Results — `docs/progress.md`.

---

### I3 File actions and deletion
Why this stage: finding the "heavy" stuff is not enough — you need to be able to remove it. Actions work from the tree and the list; the diagram (I5) will get the same menu.

#### I3.1 Safe actions — done, awaiting owner confirmation
- What: Open, Show in File Explorer, Copy path, Properties — via right-click on a tree or list row, buttons in the "Selection" card, and hotkeys.
- Why: do something with what you found right away.
- Done when: "Open" works as in File Explorer (Windows decides, owner decision 2026-12-04); before opening a file that will be downloaded from the cloud — a warning, default "Cancel" (test); when opening more than 5 File Explorer windows — a question (test); in "Contents" several rows can be selected.
- Where to look: FR-ACT-01, FR-ACT-02, FR-ACT-03, FR-ACT-04, FR-VIZ-08 (menu contents); ARC-11 (shell operations table); UX-02 ("Selection" card in the layout), UX-09 (Enter, Ctrl+E, Ctrl+Shift+C, Alt+Enter, Menu/Shift+F10); ADR-008, ADR-018 ("Open" as in File Explorer).

#### I3.2 Deletion to the Windows Recycle Bin
- What: "Delete" button (and the Del key) → confirmation window (what is deleted, how much space) → items go only to the system Recycle Bin. No staging list and no "permanent" deletion.
- Why: free up space simply and reversibly.
- Done when:
  - nothing is deleted without confirmation, and in no scenario is an item destroyed irreversibly (automated tests);
  - if an item could not be deleted (in use, no permissions, changed after the scan) — a "Could not delete" message with the reason; the rest are deleted;
  - after deletion the numbers drop immediately without a rescan; if the current folder is deleted — go one level up;
  - the message does not promise that the space is already free (while the files are in the Recycle Bin, the space is occupied) and offers to open the Recycle Bin;
  - no Windows deletion prompt windows appear.
- Where to look: FR-ACT-06, FR-ACT-09, FR-MODEL-01 (focus after deletion), NFR-SAFE-02; ARC-11 "Deletion pipeline" steps 1–6, ARC-05 (`RemoveSubtree` — `src/FreeSpaceManager.Core/Model/FileTree.Mutations.cs`); UX-08 (dialog and messages), UX-09 (Del); ADR-010 ("freed" wording), ADR-013 (spike S2 results: `PostDeleteItem` codes, veto), ADR-016, ADR-017; spike code `spikes/Spike.S2.Delete`; checklist `checklists/deletion.md` items 1–3, 8–10.

#### I3.3 Protected items — button disabled
- What: for the drive root, the Windows folder, Program Files, ProgramData, user folders, Desktop, Documents, etc. (their contents may be deleted), system files (pagefile.sys etc.), the program itself and its data, the "Delete" button is grayed out and a tooltip explains why. For "sensitive" locations (AppData, contents of Program Files) deletion is allowed, but the confirmation window shows a yellow warning.
- Why: not to break Windows by accident.
- Done when: the test table passes, including "tricky" path spellings (short name `PROGRA~1`, different case, `\\?\`, redirections).
- Where to look: FR-ACT-08 (Block/Warn lists and aliases for tests); ARC-12 (`DeletionPolicy`, `PathCanonicalizer`), ARC-11 steps 0–1; UX-08 (tooltip, Warn in the dialog); ADR-017; checklist `checklists/deletion.md` items 6–7.

#### I3.4 Drives without a Recycle Bin — button disabled
- What: on USB drives without a Recycle Bin, network folders, and for paths longer than 260 characters Windows would delete the file permanently — so there the button is grayed out with the tooltip "this drive has no Recycle Bin".
- Why: nothing disappears without a way to get it back.
- Done when: the check is done before deletion; the internal safety net also works — if Windows still tries to delete irreversibly, the item is skipped.
- Where to look: FR-ACT-06 (unavailability conditions); ARC-11 steps 0, 3, 5 (Recycle Bin pre-check, `PreDeleteItem` safety net), ARC-07 (volume type — `IVolumeService`); ADR-013 items 4 and 6, ADR-015 (network volumes), ADR-017; checklist `checklists/deletion.md` items 4–5, 12.

#### I3.5 Drive disconnected after the scan
- What: the result can be viewed, file actions are disabled, a "Volume unavailable" message at the top.
- Why: do not try to act on files that are not there right now.
- Done when: the manual check with ejecting a USB drive is passed.
- Where to look: NFR-REL-03, FR-MODEL-02 ("Volume disappeared after scan" row); ARC-07; UX-05 (InfoBar); checklist `checklists/deletion.md` item 11.

**Done when (whole stage):** the manual list `checklists/deletion.md` is passed (only in a temporary test folder; only test files go to the Recycle Bin — the owner is informed).

---

### I4 Details panel
Why this stage: answer the question "which files exactly take up the space" without walking folders by hand.

#### I4.1 Large files
- What: the 1000 largest files inside the current folder — sorting, name search, "at least N MB" filter, multi-row selection; deletion is also possible from here (I3).
- Why: the largest files often sit deep, and finding them folder by folder takes long.
- Done when: the list is built in no more than 0.2 s on model L and is recalculated in the background when the folder changes.
- Where to look: FR-LIST-02, NFR-PERF-06, FR-MODEL-01 (background calculations check `ModelVersion`); ARC-16 (sub-budgets); UX-07 "Large files"; ADR-009 (WinUI.TableView: row models without `required`/`init`); measurement — `tools/ScanBench` (`model L`), `docs/perf.md`.

#### I4.2 File types
- What: how much is taken by video, music, images, documents, archives, disk images, programs, code, databases, system, other; clicking a type shows its files.
- Why: you see "what" there is a lot of on the drive, not only "where".
- From the owner: review the "extension → type" table (~300 rows).
- Done when: classification tests (system attribute → table → Windows hint → "Other").
- Where to look: FR-LIST-03; ARC-10 (`categories.json`, starter set, `AssocGetPerceivedType`); UX-07 "Categories".

#### I4.3 Extensions
- What: the same by extension (.mp4, .zip …) with file count and average size; clicking shows the files with that extension.
- Why: more precise than types — e.g. to tell .iso from .vhdx.
- Done when: sums by extension match the sum of the folder's files (tests).
- Where to look: FR-LIST-04; ARC-10; UX-07 "Extensions".

**Done when (whole stage):** the run "find the 5 largest items and delete one" fits in 30 s: stopwatch, 3 runs on `C:\` after a scan (VIS-04, goal G1); repeat with the diagram — I5.

---

### I5 Sunburst diagram — the key feature
Why this stage: see at once and visually where the "heavy" stuff is on the drive.

#### I5.1 Diagram
- What: in the center — the current folder (name, size, file count), around it in rings — subfolders and files; sector size is proportional to space; small items are merged into "N small items"; labels — where they fit.
- Why: the program's main feature — see the structure of used space at a glance.
- Done when: smooth (frame ≤ 8 ms) on the system drive and on a folder with 100,000 small files; layout of a new folder ≤ 50 ms on model L; an empty folder, a single child and a folder of only small items are shown correctly (tests); Core coverage ≥ 80%.
- Where to look: FR-VIZ-01, FR-VIZ-02, FR-VIZ-06, FR-MODEL-02, NFR-PERF-05, NFR-PERF-06; ARC-08 (`SunburstLayout`), ARC-09 (Win2D rendering), ARC-16; UX-06 (labels, center); ADR-004.

#### I5.2 Hover and link with the lists
- What: the sector under the cursor is highlighted, tooltip — name, size, % of the folder and of the drive; the "Under cursor" card; hovering a row of any list highlights its sector; the diagram, tree and lists always show the same folder.
- Why: understand what is under the cursor without clicking.
- Done when: response within one frame; changing the folder anywhere changes it everywhere.
- Where to look: FR-VIZ-03, FR-LIST-01, FR-LIST-05; ARC-08 (`SunburstHitTest`); UX-02 (card layout), UX-06, UX-07.

#### I5.3 Navigation by click
- What: click on a folder — smooth transition into it, on the center — one step up, on a file — selection, on small items — their contents in the list.
- Why: "drill down" into the needed folder right on the diagram.
- Done when: a double click does not "skip" two levels; animation is disabled if it is turned off in Windows.
- Where to look: FR-VIZ-04 (no history — it is in I7), FR-VIZ-02 (click on an aggregate); ARC-09 (animation); UX-06.

#### I5.4 Colors
- What: coloring by branch (a palette distinguishable with color vision deficiencies), by file type (from I4) and by age; light, dark and high-contrast themes.
- Why: tell branches and file types apart at first glance.
- From the owner: approve the colors.
- Done when: colors approved; in the high-contrast theme — system colors and outlines.
- Where to look: FR-VIZ-05, NFR-UX-01; ARC-10 (category colors); UX-06 "Colors". From design: exact palettes (Okabe-Ito by branch, category colors, age scale) for the light and dark theme, contrast check and color-blindness simulation.

#### I5.5 Menu and keyboard
- What: right-click on a sector — the same actions as in I3; arrow-key navigation; Narrator announces the selected sector.
- Why: everything is available without a mouse too.
- Done when: all menu actions work from the diagram; Narrator reads the name and size.
- Where to look: FR-VIZ-07, FR-VIZ-08, NFR-A11Y-01; UX-09.

---

### I6 Settings, languages, File Explorer, release
Why this stage: bring the program to the "copy the folder — use it" state.

#### I6.1 Settings page
- What: theme, language, number of rings and colors, animations, units (as in File Explorer or decimal), hard links accounting, "do not expand cloud folders not downloaded", "About" (version, path, menu removal command), open the logs folder.
- Why: tailor the program to yourself.
- Done when: settings are saved; a corrupted file does not break startup; several program windows do not corrupt the settings.
- Where to look: FR-SET-01, FR-SET-03, FR-SCAN-07 (cloud folders), FR-SCAN-09 (link accounting), NFR-REL-04, NFR-BUILD-01 (version); ARC-14; UX-10 (units); ADR-007, ADR-012; code `src/FreeSpaceManager.Core/Settings/`.

#### I6.2 Recent paths
- What: the last 5 folders on the start screen, non-existent ones grayed out, a "Clear" button.
- Why: quickly return to what was already analyzed.
- Done when: the list is kept between launches and is cleared by the button.
- Where to look: FR-SET-02; UX-03; ADR-012.

#### I6.3 Languages
- What: Russian and English with switching (after restart), numbers and dates in the language's format.
- Why: the program speaks the user's language.
- Done when: after switching, all labels are in the selected language.
- Where to look: NFR-L10N-01; ARC-14 (language at startup); UX-10; ADR-003.

#### I6.4 "Analyze disk usage" item in the File Explorer menu
- What: turned on in settings, only for the current user account; removed with the `--unregister-shell` command; if the program has moved — it offers to update the item.
- Why: start the analysis right from File Explorer.
- Done when: the item works on a folder, folder background and drive; disappears after being turned off; nothing is written outside the current user's keys.
- Where to look: FR-INT-01 (`--register-shell`), FR-INT-02; ARC-13 (registry keys — the only ones allowed); ADR-005.

#### I6.5 Narrow window, icon, accessibility
- What: layout at width < 1000 px, app icon, checks with keyboard, Narrator, in high-contrast and dark theme.
- Why: convenient on a small screen and for people with special needs.
- Done when: Accessibility Insights checks without serious issues.
- Where to look: NFR-A11Y-01, NFR-UX-01; UX-02 (narrow window), UX-11 (.ico icon 16–256 px, ring diagram).

#### I6.6 Reliability
- What: check that the program does not crash on unusual paths, on drive ejection and with several windows at once.
- Why: confidence that it works on any drive.
- Done when: checklist `checklists/reliability.md` for NFR-REL-01/03/04 is written and passed.
- Where to look: NFR-REL-01, NFR-REL-03, NFR-REL-04; `checklists/deletion.md` item 11 (volume ejected).

#### I6.7 Release
- What: script `build/publish.ps1` (without extra language folders), cold start ≤ 1.5 s, final measurements in `docs/perf.md`.
- Why: get a ready program folder.
- Done when: the folder `artifacts/FreeSpaceManager-win-x64/` works "copy — run".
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
| Confirm I3.1; manual items in `checklists/file-actions.md` | now |
| Manual items in `checklists/scan-and-navigation.md` (drag and drop, second monitor, scaling, Narrator, UNC) | before I6 |
| "Extension → file type" table | I4 |
| Diagram colors | I5 |
| OneDrive with files not downloaded — `checklists/cloud-files.md`, `file-actions.md` item 11 | I6 |
| Cold start after reboot — `perf.md` "Cold start" | I6 |
| Test VHD for "unaccounted space" — `docs/perf.md` | optional |
| USB drive without a Recycle Bin — `checklists/deletion.md` item 12 (ADR-013 item 6) | optional |
| Confirm ADR-008 | when convenient |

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
Duplicates (size → partial hash → XxHash3, excluding cloud files and hard links), snapshot comparison, live update (FR-SCAN-13), preview (FR-ACT-12), drag out (FR-ACT-11), Win11 top-level menu (FR-INT-04), icicle (FR-VIZ-10), undo deletion (`FOFX_ADDUNDORECORD` + model sync), "Empty Recycle Bin" from the app.

---

## Risks
| Risk | Likelihood | Mitigation |
|---|---|---|
| The `PreDeleteItem` safety net cannot be applied to a single item (confirmed by S2) | — | Command unavailable on volumes without a Recycle Bin (main protection) + cancel the rest of the operation and retry without the item |
| Detection of "does the volume have a Recycle Bin" is wrong | Low | Double protection: pre-check + safety net; manual checklist |
| API scan speed below target | Low (≈ 10 s with a 30 s budget) | MFT in P2 |
| Win2D performance | Low | Culling < 0.3 px, ring limit, cache |
| Memory > budget | Low (335–436 MB at 450) | Monitor; struct-of-arrays, FileId only where needed |
