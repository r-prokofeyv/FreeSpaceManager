# Requirements (functional and non-functional)

> What the program does and how to verify it. ID, phase (P1/P2/P3), acceptance criteria (AC). IDs go into commits and tests (`[TestProperty("Requirement", "FR-SCAN-03")]`). The meaning of a requirement changes only with the owner's consent and before the code is changed.
> Here — behavior; how it is built — `architecture.md` (ARC-), how it looks and keys — `ux.md` (UX-), why — `decisions.md` (ADR-). Terms — glossary at the end.

---

## FR-SCAN — Scanning

### FR-SCAN-01 Volume selection (P1)
The start screen shows volumes: letter, label, FS, type (SSD/HDD/USB/network), "used/total" bar, free space. Fixed, Removable and network volumes are supported (network ones are marked "slow"). Volume information is queried asynchronously, with a 3 s timeout per volume.
- AC1: First frame with the list of volume letters ≤ 300 ms after start; a volume whose data has not arrived yet shows a loading indicator; a volume unavailable due to timeout is marked "Not responding".
- AC2: Clicking a volume starts scanning its root.

### FR-SCAN-02 Folder selection (P1)
Path sources: "Analyze folder…" and "Browse…" (`Microsoft.Windows.Storage.Pickers.FolderPicker`, UX-02, UX-03), drag&drop of a folder onto the window (does not work as admin — P2), typing/pasting into the start screen's folder box, a command-line argument (FR-INT-01), recent paths (FR-SET-02).
Supported input forms and normalization (`PathInputNormalizer`, Core):
| Input | Result |
|---|---|
| `D:\Work`, `D:\Work\` | `D:\Work` |
| `"D:\Work"` (with quotes, "Copy as path") | quotes are stripped |
| `C:`, `C:"` (artifact of `"%V"` for a drive) | `C:\` |
| `%USERPROFILE%\Downloads` | environment variables are expanded |
| `\\server\share\dir` (UNC) | supported (network parallelism mode) |
| `\\?\D:\very\long\path` | prefix is stripped for display, used internally |
| relative paths, `shell:…`, `file://…` | rejected with a message |
- AC1: Table-driven unit test covering every row of the table.
- AC2: Non-existent/inaccessible path → `InfoBar` with an error, no exception.
- AC3: A path > 260 characters is accepted.

### FR-SCAN-03 Progress and cancellation (P1)
During a scan: files, folders, size, elapsed time, current directory (updated ≤ 10 times/s), "Cancel" button. Taskbar progress — P2 (UX-04).
- AC1: NFR-PERF-04 holds during the scan.
- AC2: After "Cancel" the UI immediately (≤ 100 ms) shows the partial result marked "Scan cancelled — data is incomplete"; worker threads finish in the background (on a local SSD ≤ 500 ms; on HDD/network — as system calls return).

### FR-SCAN-04 Fast multi-threaded traversal (P1)
Directory traversal by batch-reading entries without opening files for data access; parallel directory queue; degree of parallelism by media type (details — ARC-06).
- AC1: Budget — NFR-PERF-01.
- AC2: **Equivalence:** on the synthetic trees of the integration tests and on a real folder without reparse points (ScanBench `compare`, e.g. `C:\Windows\WinSxS`) multi-threaded mode gives the same file/folder counts, logical and allocated size as the single-threaded mode of the same scanner; logical size and counts match `Directory.EnumerateFiles(root, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = 0 })` on the same tree (without reparse points).
- AC3: Review: the scanner never opens files with data access (see AGENTS "Hard prohibitions").

### FR-SCAN-05 Inaccessible folders (P1)
Access denied / sharing violation do not abort the scan. The node is marked `Incomplete`, an error counter is kept, the error list is available from the status bar ("⚠ N inaccessible"; no InfoBar — UX-05).
- AC1: A scan of `C:\` without admin completes; `System Volume Information` is marked inaccessible.

### FR-SCAN-06 Reparse points (P1)
Traversal is defined by a "tag → behavior" table (ARC-06): **do not enter** directories with "name surrogate" tags (junction/mount point, symlink — `IsReparseTagNameSurrogate`); directories with cloud tags (`IO_REPARSE_TAG_CLOUD*`) are traversed; files with any tag are leaves with their real size (WOF/DEDUP/CLOUD; for WOF-compressed files the size on disk is refined by a separate query — ARC-06); symlink file, `APPEXECLINK`, `LX_SYMLINK` — as is, usually 0.
- AC1: A junction cycle does not cause a hang; `C:\Users\All Users` and `C:\Documents and Settings` do not double the size.
- AC2: Table-driven test covering every row of the tag table (on synthetic data, without the file system).

### FR-SCAN-07 Cloud placeholders (P1)
- Files with `FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS`, `RECALL_ON_OPEN` or `OFFLINE` are never opened (neither for reading nor for attributes): sizes come only from the directory entry. "On disk" = AllocationSize (usually ≈ 0), logical — full. Marked with a cloud icon.
- Directories with `RECALL_ON_DATA_ACCESS` (contents not downloaded locally) are **enumerated**: this pulls only the list of names from the cloud, not file contents (no setting to skip them — owner, 2026-12-07).
- AC1 (manual, `checklists/cloud-files.md`): after scanning a OneDrive folder with placeholders, the placeholder files still have `RECALL_ON_DATA_ACCESS` (check via `attrib`/PowerShell), OneDrive shows no file downloads.

### FR-SCAN-08 Size mode (P1)
Two modes: **"On disk"** (allocated, default) and **"Logical"** (EndOfFile). A toggle under the chart (UX-02), rebuild without rescanning.
- AC1: With hard link accounting enabled (FR-SCAN-09), the "on disk" sum over the volume root ≤ the volume's used space.

### FR-SCAN-09 Hard links (P1)
A file with several hard links is counted once (key — volume serial number + FileId). **Deterministic attribution:** after the scan finishes, in each link group the "owner" is the node with the minimal full path (ordinal, case-insensitive); the rest are marked `IsHardLinkDup` and are excluded from aggregates (in lists they are shown with the note "hard link, counted in <path>"). The setting "Count hard links" is **off** by default on all volumes (ADR-007: accounting slows the scan by 40–85%); `WinSxS` shows a hint about it.
- AC1: Two consecutive scans of `C:\Windows` give identical sizes for `WinSxS` and `System32`.
- AC2: With the setting on, the size of `C:\Windows\WinSxS` is substantially smaller than without it.

### FR-SCAN-10 Unaccounted space (P1)
When scanning a volume root in "On disk" mode, a virtual node "System / unaccounted" is added = (used per `GetDiskFreeSpaceExW`) − (scan's "on disk" sum). If the difference ≤ 0 — the node is not shown, a warning is written to the log. In "Logical" mode the node is not shown. The tooltip explains the composition: NTFS metadata, shadow copies, inaccessible folders, reserved storage.
- AC1 (integration, manual in I1): on the test VHD (NTFS, 1 GB, 10,000 synthetic files, created by the user per the instructions in `docs/perf.md`) unaccounted ≤ 5% of used.

### FR-SCAN-11 Rescan (P1)
F5 — rescan the current root; node context menu — "Rescan folder" (replaces the subtree, recomputes ancestor aggregates). Behavior of node references — FR-MODEL-01.
- AC1: Rescanning a subfolder does not change the rest of the tree and updates the ancestors' sums.

### FR-SCAN-12 MFT scanner (P2)
With administrator rights on NTFS — scanning by reading `$MFT` (ARC-06, MftScanner section). Same `IScanner`, same result. Without admin — the "Fast mode (restart as administrator)" button (FR-INT-03).
- AC1: MFT and API scanners match in total logical size within ±0.5% on the test volume.
- AC2: Budget — NFR-PERF-01.

### FR-SCAN-13 Live update (P3)
The USN journal (admin) or a debounced FileSystemWatcher marks subtrees stale and rescans them.

---

## FR-MODEL — Model integrity

### FR-MODEL-01 Node references after changes (P1)
All UI references to nodes (focus, selection, "Back/Forward" history, background computations) use a stable `NodeId` (ARC-05). After a deletion, a subtree rescan or a full F5:
- **Focus:** if the node no longer exists — move to the nearest existing ancestor (by path).
- **History:** entries pointing to non-existent nodes are removed.
- **Selection:** non-existent nodes are deselected.
- **Background computations** (layout, top files): if the model version changed — the result is discarded, the computation restarts.
- AC1: Unit tests for each item (focus deleted; focus ancestor deleted; folder with selected items rescanned). The "after deletion" part — in I3, the rest — in I7.

### FR-MODEL-02 Edge cases (P1)
| Case | Behavior |
|---|---|
| Focus of size 0 B | Center shows "Empty", no rings are drawn, percentages "—" |
| Empty folders, 0 B files | Present in lists; not drawn on the chart (zero angle) |
| Single child | Full 360° ring |
| Folder of only small items | One aggregate ring "N small items" |
| Unaccounted space in "Logical" mode | Not shown (FR-SCAN-10) |
| Volume vanished after scan | NFR-REL-03 |
- AC1: Core unit tests for each row.

---

## FR-VIZ — Visualization

### FR-VIZ-01 Sunburst (P1) — key feature
Center — **focus**: name, size, file count. Rings — nesting levels (5). Segment angle ∝ size relative to focus. Children — in descending size order, clockwise from 12 o'clock. Rendering — Win2D.
- AC1: Budgets — NFR-PERF-05 (frame) and NFR-PERF-06 (layout).

### FR-VIZ-02 Small item aggregation (P1)
Children with angle < 1° are merged into an "N small items" segment (semi-transparent, hatched). Segments < 0.3 px along the arc are not drawn. Clicking the aggregate — the right panel shows the list of these items (the "Contents" tab, filtered by the aggregate); an aggregate deeper than ring 1 first makes its folder the focus (owner, 2026-12-06).
- AC1: A folder with 100,000 small files: its layout fits NFR-PERF-06 — an in-memory test, no such folder is created on disk (owner, 2026-12-06).

### FR-VIZ-03 Hover (P1)
Hover highlights the segment and the path to the center, shows a tooltip (name, size, file count, date; no percentages — owner, 2026-12-06) and the same in the status bar (UX-02; no separate card — owner, 2026-12-07). Hovering a list row highlights the corresponding segment.
- AC1: Response fits in one frame (hit-test is math, ARC-08).

### FR-VIZ-04 Navigation (P1)
Click on a folder → focus (250 ms animation, ease-out). Clicks during the animation are ignored (a double click on a folder = one transition). Click on the center → one level up. `BreadcrumbBar` — jump to any ancestor. Back/Forward — focus history. Click on a file — selection; the chart is a selection pane of its own, like the tree and the lists (owner, 2026-12-06). Keys — UX-09.
- AC1: Animation is turned off when `UISettings.AnimationsEnabled == false` (no own switch — owner, 2026-12-07).

### FR-VIZ-05 Color schemes (P1)
Values approved by the owner 2026-12-07 (contrast and color vision deficiency check — I5.4). Switched under the chart (UX-02); the last choice is remembered (FR-SET-01).
1) **By branch** (default): first-ring folders from the focus get the Okabe-Ito colors without black (black is lost on the dark theme — owner, 2026-12-06) in size order: `#0072B2` blue, `#E69F00` orange, `#009E73` bluish green, `#56B4E9` sky blue, `#D55E00` vermillion, `#CC79A7` reddish purple, `#F0E442` yellow (the order keeps neighbors apart under protanopia, deuteranopia and tritanopia; yellow last — the least visible on white); 8th and beyond — the same colors cyclically, shifted 30% toward the background; deeper — mixed toward the background (light 12% per ring up to 60%, dark 10% up to 50%); files — neutral gray (light `#B4B4B4`, dark `#777777`). The same 7 colors on both themes.
2) **By file type** — category colors from `categories.json` (FR-LIST-03): Video `#D55E00`, Audio `#CC79A7`, Images `#009E73`, Documents `#0072B2`, Archives `#E69F00`, Programs `#56B4E9`, System `#5E5E5E`, Other `#B8B8B8` (also in "Files" and "Types"); a file — its category color; a folder — the category with the most bytes inside it, mixed 45% toward the background; no files — the file gray.
3) **By age** — single-hue blue scale in 6 fixed steps by modification date: < 1 month, 1–6 months, 6–12 months, 1–2 years, 2–5 years, > 5 years; older — more saturated and more contrast with the background. Light `#DBE9FC #B4D0F5 #8AB4EA #5D94DA #3072C1 #0051A0`, dark `#2B3E57 #385984 #4A76AE #6598D8 #8CBAF7 #C3DDFF`. A folder — by its newest file (no files — its own date); no date — the file gray.
Labels on a segment — black or white, whichever has the higher contrast (WCAG relative luminance). High Contrast — system colors and outlines, the scheme does not apply (UX-06).

### FR-VIZ-06 Labels (P1)
The name (and size, if it fits) is drawn on the segment along the arc if the arc length at the inner edge of its line ≥ text width + 8 px (owner, 2026-12-06); otherwise — only in the tooltip and list.

### FR-VIZ-07 Chart keyboard and accessibility (P1)
The chart is focusable; keyboard navigation across segments (UX-09). P1: `AutomationProperties.Name` of the chart + `AutomationPeer.RaiseNotificationEvent` with name and size when the selected segment changes. P2: full navigation across segments as UIA elements (fragment providers).

### FR-VIZ-08 Segment context menu (P1)
Open, Show in File Explorer, Copy path, Properties (single item only), Rescan (folders), Delete to Recycle Bin… (unavailable per FR-ACT-06 rules); P2 — "Show more options" (native shell menu, FR-ACT-10).

### FR-VIZ-09 Treemap (P2)
Squarified treemap (Bruls et al. 2000) with light cushion shading, 2–3 label levels, the same focus/navigation/hover/colors/menu. The view choice is saved in settings.

### FR-VIZ-10 Icicle (P3)
Horizontal "icicle" built on the sunburst layout.

---

## FR-LIST — Lists and categories (Folders and Details panes)

### FR-LIST-01 Focus contents (P1)
List of the focus's children: icon, name, share bar (in the segment color, UX-07), size, %, file count, modification date. Sorting by any of these (default — size; a menu, UX-07). Double click on a folder — focus; on a file — FR-ACT-01. Synchronized with the chart (FR-VIZ-03), filtered by clicking an aggregate (FR-VIZ-02).

### FR-LIST-02 Large files — tab "Files" (P1)
Top-N (1000) files within the focus, all levels: name, size, folder (relative to focus), category, modification date. An additional hard link is not listed (its size is counted at the group owner, FR-SCAN-09). A list of rows, not a table (tab "Files", UX-07): sorting, "from N MB" filter, multiple selection. Computed in the background, cancellable.
- AC1: Budget — NFR-PERF-06.
- AC2: Until FR-LIST-03 (I4.2) the category column shows the file extension.

### FR-LIST-03 Categories (P1)
Categories — large groups only, no detail: Video, Audio, Images, Documents, Archives, Programs, System, Other. For each: size, count, share. Click — the category's files in the focus in descending size order.
Classification (in order): 1) `System` attribute → "System"; 2) built-in `categories.json` — a short correction table (~20 extensions) only where Windows is silent or wrong (ARC-10, checked by the owner); 3) the main source — Windows `AssocGetPerceivedType` (cached per extension); 4) "Other". User overrides — P2.

### FR-LIST-04 Extensions (P1)
Extension, category, color, total size, count, average size — rows of tab "Types" (by category, or a flat list; UX-07). Click — files with this extension in the focus.

### FR-LIST-05 Folder tree (P1)
First, collapsible pane (UX-02): tree from the scan root, children in descending size order, icon, size and share bar (in the segment color, UX-07) in each row. Lazy expansion (virtualized flat list). Synchronized with the chart focus both ways.

### FR-LIST-06 Filter/search (P2)
Search by name (wildcard) + filters for size (`>1GB`), date (`<3months`), category/extension; matches highlighted on the chart.

### FR-LIST-07 CSV export (P2)
CSV (path, size, on disk, files, date) for the focus or the current list.

### FR-LIST-08 Saving and loading a scan (P2)
Saving the scan result to a binary file and loading it without rescanning (basis for snapshot comparison in P3).

---

## FR-ACT — Actions and cleanup

### FR-ACT-01 Open (P1)
As in File Explorer (ADR-018): `ShellExecuteEx` (default verb) — Windows decides what and how to open; for a folder — a File Explorer window. No own confirmations for programs, scripts and shortcuts. The command is for a single item.
- **Cloud placeholders** (`RECALL_ON_DATA_ACCESS`, `RECALL_ON_OPEN`, `OFFLINE`) — warning "The file will be downloaded from the cloud (size)"; the default button is "Cancel".
- AC1: ViewModel test: a cloud file not downloaded (online-only) is not opened without confirmation; "Cancel" is selected by default.

### FR-ACT-02 Show in File Explorer (P1)
`SHOpenFolderAndSelectItems`: items are grouped by parent, one window per group. If groups > 5 — confirmation "Open N File Explorer windows?". Fallback — `explorer.exe /select,"path"`.

### FR-ACT-03 Copy path (P1)
Full paths of the selected items, one path per line.

### FR-ACT-04 Properties (P1)
`SHObjectProperties` for a single item; with multiple selection the command is unavailable (P2 — `SHMultiFileProperties`).

### FR-ACT-05 "Deferred" — excluded (ADR-017)
### FR-ACT-07 Deletion bypassing the Recycle Bin — excluded (ADR-017); Shift+Del is not assigned
### FR-ACT-13 Drag into "Deferred" — excluded (ADR-017)

### FR-ACT-06 Deletion to the Recycle Bin as in File Explorer (P1)
The "To Recycle Bin" command (title bar, context menu, Del — UX-08) → the objects go to the Windows Recycle Bin exactly as from File Explorer (ADR-017): the confirmation, progress, "file in use" and "Delete permanently?" windows are Windows windows; the app has no own list of forbidden paths. Only when the Windows delete confirmation is off, the app asks itself (ADR-019). The scan root itself cannot be deleted (the button is unavailable with a hint). During the operation the other actions and F5 are unavailable. How exactly — ARC-11.
- AC1: Deletion only by an explicit user command; Windows windows are not suppressed (`FOF_NOCONFIRMATION`, `FOF_SILENT`, `FOF_NOERRORUI` are not set — ViewModel tests + `checklists/deletion.md`).
- AC2: An object Windows did not delete (the user answered "No"/"Skip"/"Cancel", in use, no permission) stays in the model; the others are removed.
- AC3: An object Windows deleted permanently (the user agreed in the Windows window) is named in the message (ADR-010).
- AC4: With the Windows confirmation off, nothing is deleted until the user confirms in the app's dialog (default "Cancel"); with it on, the app shows no dialog (ADR-019).

### FR-ACT-08 Protected paths — excluded (owner, 2026-12-04; ADR-017): system folders are protected by Windows permissions

### FR-ACT-09 Update without rescanning (P1)
After deletion, nodes are removed from the model, sizes are subtracted along the ancestors; for files with remaining hard links, freed = 0. If the focus or its ancestor was deleted — focus moves to the nearest existing ancestor (FR-MODEL-01). Messages — ADR-010. If the user restores files from the Recycle Bin, the model becomes stale — F5/"Rescan" exists for that.
- AC1: Unit tests: after deletion the sums of all ancestors decrease by exactly the deleted size; focus moves to an existing ancestor.
- AC2: The message does not promise freed space while the files are in the Recycle Bin, offers "Open Recycle Bin" and names what was deleted permanently (ADR-010).

### FR-ACT-10 Native shell menu (P2) — the "Show more options" item.
### FR-ACT-11 Drag out (P3) — dragging files to other windows (does not work as admin).
### FR-ACT-12 Preview (P3) — Space: quick look (except cloud placeholders).

---

## FR-INT — System integration

### FR-INT-01 Command line (P1)
- `FreeSpaceManager.exe [<path>]` — start scanning immediately; the path is normalized per FR-SCAN-02.
- Each launch is a separate process and window (consequences — NFR-REL-04).

### FR-INT-02 File Explorer context menu — Store build only (P1)
The Store build (ADR-020) adds the item "Analyze disk usage" to the Windows 11 top-level context menu of a folder and a folder background (not a drive: the manifest has no type for it — owner, 2026-12-09; a drive is analyzed from the app); it starts the analysis of that path. The item is declared in the package manifest (ARC-13): no registry writes, no settings toggle, no command-line switches (owner, 2026-12-09); it goes away when the app is uninstalled. The folder build has no item. The item text is in the UI language. With several items selected the item is hidden (the app analyzes one path).
- AC1: In the Store build the item is in the top-level menu (not under "Show more options") and works on a folder and a folder background; with several items selected it is hidden.
- AC2: The folder build adds nothing to File Explorer; neither build writes to the registry.

### FR-INT-03 Administrator mode (P2) — `asInvoker` by default; "Restart as administrator" (`Verb="runas"`, current path as argument); the title is marked "Administrator"; drag&drop hints are hidden.

---

## FR-SET — Settings and state

### FR-SET-01 Settings (P1)
Postponed (owner, 2026-12-09): the settings page, hard link accounting switch, "About", log folder and remembered color scheme are in the `plan.md` backlog. The File Explorer menu switch is dropped (ADR-020). Window size, position and panel widths are already saved.
Settings page — opened by the gear in the title bar (UX-02, `SettingsCard`), only (owner, 2026-12-07): hard link accounting (FR-SCAN-09); File Explorer context menu (FR-INT-02); open the log folder; "About" (name and version; no exe path, no commands). The size mode and the chart color scheme are switched where they are shown and the last choice is remembered. Not settings — the app follows Windows: theme, language, animations (`UISettings.AnimationsEnabled`); fixed: 5 rings, 1° aggregation threshold, 1000 large files, units as in File Explorer, cloud folders always enumerated.
Window size/position and panel widths (in DIP) are also saved. At startup, a window that does not fall on any monitor is moved to the primary one.

### FR-SET-02 Recent paths (P1)
Postponed (owner, 2026-12-09): in the `plan.md` backlog.
The last 5 scanned paths on the start screen with the time of the last analysis (UX-03); stored in settings; "Clear" button; unavailable paths are shown grayed out with the reason.

### FR-SET-03 Storage reliability (P1)
Format, path and `SchemaVersion` — ADR-012. A corrupted file is renamed to `settings.json.bak`, defaults are loaded, an `InfoBar` is shown. Migration by `SchemaVersion` — sequential steps. Multiple processes: read at startup, atomic write (temp + replace) with 3 retries on `IOException`; last write wins.

---

## NFR — Non-functional requirements

Measurements — in **Release**, on the test bench from `docs/perf.md`. References:
- **Test bench system volume** (`C:\`, ≥ 1 million files) — scan, memory, UI (NFR-PERF-01/02/04/05). The volume changes over time, so the number of files and nodes is recorded with every measurement.
- **Model L** — ScanBench synthetic tree (2 million files, 200 thousand folders, depth up to 11, fixed seed), built in memory without disk (`ScanBench model L`) — Core benchmarks (NFR-PERF-06).

"Warm cache" — the second consecutive run; "cold" — after a reboot.

### NFR-PERF-01 Scan speed
Scan of the test bench system volume (≥ 1 million files), warm cache, NVMe: ≤ 30 s (API scanner, P1); ≤ 5 s (MFT, P2)
- Verification: ScanBench `scan C:\`, `docs/perf.md`

### NFR-PERF-02 Memory
Process Private Bytes after a full GC with the test bench system volume tree loaded ≤ 600 MB; scaled to 2.2 million nodes (Model L size) — also ≤ 600 MB (model ≈ ≤ 160 B/node). The budget is a guard against leaks and model bloat, not a target for byte-level optimization.
- Verification: ScanBench `scan C:\` + `dotnet-counters`

### NFR-PERF-03 Cold start
Cold start to an interactive start screen ≤ 1.5 s (publish ReadyToRun)
- Verification: Measurement from the log (time from process start to the first `Loaded`)

### NFR-PERF-04 UI responsiveness
The UI thread is not blocked > 50 ms; heavy work — in the background
- Verification: Manual check during a scan of the test bench system volume + review

### NFR-PERF-05 Chart frame
Chart frame ≤ 8 ms CPU (60 fps) during hover and animation on the test bench system volume tree
- Verification: Debug frame-counter overlay in a Release build with a flag

### NFR-PERF-06 Background computations
Background computations on Model L: layout of a new focus ≤ 50 ms; top-1000 files in a subtree ≤ 200 ms; aggregation + sorting after scan ≤ 1 s
- Verification: Core benchmarks (BenchmarkDotNet is not required — Stopwatch tests in ScanBench suffice)

### NFR-REL-01 Robustness to unusual paths
No crashes on: access denied, paths > 260, Unicode/emoji, names with a trailing dot/space, junction cycles, a file deleted during the scan, a volume ejected during the scan
- Verification: Integration tests + manual checklist `checklists/reliability.md`

### NFR-REL-02 Unhandled exceptions
Unhandled exceptions are logged and shown in a dialog
- Verification: Global handlers (ARC-15)

### NFR-REL-03 Volume vanished after scan
Volume vanished or unavailable after the scan (ejection, sleep, network): `InfoBar` "Volume unavailable", file actions are blocked, viewing the result is available
- All file actions are blocked, Copy path included; "Open Recycle Bin" stays available (owner, 2026-12-04).
- The block stays until a new scan, even if the volume comes back (owner, 2026-12-04).
- F5 without the volume behaves as any scan of an inaccessible root: start screen with the error, the result is discarded (owner, 2026-12-04).
- Verification: Presentation unit tests; manual checklist `checklists/deletion.md` item 9

### NFR-REL-04 Multiple processes
Several simultaneous processes do not corrupt settings and logs (FR-SET-03, ARC-15)
- Verification: Manual check: 3 processes simultaneously

### NFR-SAFE-01 Do not open files
The app does not open files with data access (P1–P2); cloud files are not opened at all; disk writes — only settings, logs and deletion on explicit command
- Verification: Review: search for `File.Open*`, `FileStream`, `GENERIC_READ`, `FILE_READ_DATA`

### NFR-SAFE-02 Deletion only by an explicit command, as in File Explorer
Deletion only by an explicit user command, to the Windows Recycle Bin; permanent deletion only after the Windows question "Delete permanently?"; Windows windows are not hidden (ADR-017)
- Verification: ViewModel tests (I3)

### NFR-PRIV-01 No internet
No calls to internet services or telemetry. Access to network volumes/UNC — only to paths chosen by the user
- Verification: Review of dependencies and code

### NFR-A11Y-01 Accessibility
Everything is keyboard-accessible; lists and buttons are announced by Narrator; High Contrast is supported
- Verification: Accessibility Insights for Windows, checklist

### NFR-L10N-01 Localization
Languages: English (fallback), Russian, Ukrainian, French, German (owner, 2026-12-09). All UI strings — in `Strings/{en-US,ru-RU,uk-UA,fr-FR,de-DE}/Resources.resw`, the same keys and placeholders in each; numbers/dates — per the UI culture. The Store package declares the five languages and has a localized description.
- Verification: Review + tests (key and placeholder parity) + the app run in each language with the `FSM_UI_LANGUAGE` override (ARC-14), the Windows display language left as is

### NFR-UX-01 Fluent
Fluent: Mica, layered cards (UX-01), system theme, Segoe UI Variable, monospaced digits for sizes
- Verification: Visual check light/dark/HC

### NFR-LOG-01 Logs
Serilog logs in `%LOCALAPPDATA%\FreeSpaceManager\logs`, one file per process, rotation; full user paths — only at Debug level (default Info)
- Verification: Viewing the logs after a scan

### NFR-QA-01 Coverage
Core line coverage ≥ 80%
- Verification: `dotnet test` with `--coverage` (ADR-011), threshold in the DoD of I1/I5/I6

### NFR-QA-02 Warning-free build
Build without warnings, nullable; .NET analyzers `10.0-all` in all `src` projects (`latest-recommended` elsewhere), SonarAnalyzer in the same projects (not in tests)
- Verification: `dotnet build`

### NFR-BUILD-01 Reproducible build
Reproducible build: `global.json` (.NET SDK 11.0.1xx, `rollForward: latestPatch`), `RestorePackagesWithLockFile=true`, app version (SemVer) in `Directory.Build.props`, shown in "About"; exe signing is not required
- Verification: `dotnet restore --locked-mode`

---

## Glossary
- **Focus** — the folder at the center of the chart.
- **Scan root** — the folder/volume the scan started from.
- **On disk (allocated)** — clusters actually occupied. **Logical** — file length.
- **Recycle Bin** — only the Windows Recycle Bin (the app has no other "to delete" list, ADR-017).
- **Small item aggregate** — synthetic segment "N small items".
- **Unaccounted space** — used volume space not covered by the scan results.
- **System volume** — the volume where `%WINDIR%` resides.
- **NodeId** — stable identifier of a model node (ARC-05).
