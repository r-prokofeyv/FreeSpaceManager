# UX and design

> How it looks and feels. Behavior — `requirements.md`. Design system — Fluent 2 and standard WinUI 3 controls, no third-party UI kits. **Source of truth for hotkeys — UX-09.**

## UX-01 Principles
1. **The diagram is the main screen.** The tree and lists are synchronized explanations of it.
2. **From "I see" to "done" — ≤ 3 actions:** hover → right-click → "Show in File Explorer" / "Delete to Recycle Bin".
3. **Safe by default:** Windows Recycle Bin only, confirmation, protected paths unavailable, honest messages.
4. **Unambiguous words:** "Recycle Bin" means only the Windows Recycle Bin (ADR-017).
5. **Color is not the only carrier of meaning:** sizes and names are always present as text.
6. **Native feel:** Mica, system theme and accent, Segoe UI Variable, Segoe Fluent Icons, keys as in File Explorer.
7. **Layers, as in Outlook** (its design language, not its layout — owner, 2026-12-07): Mica background; content on cards (`LayerFillColorDefault`-like fill, 1 px stroke, 8 px corners, a soft shadow) with 8 px gaps; one accent; selection — accent-tinted background plus a 3 px accent mark on the left. **Segmented switches** (Disks | Analysis, Color, On disk | Logical, Categories | Extensions — owner, 2026-12-07): one track in the subtle fill, the chosen segment a card-colored pill with a soft shadow and semibold text; no accent fill, no per-button borders.
8. **One place per thing:** hover and selection details — the status bar; actions — the title bar commands, the context menu and keys; view switches — next to the chart they change.

## UX-02 Main window
Approved by the owner 2026-12-07, compact variant — the same day; mock — the "FreeSpaceManager — новый визуальный язык" canvas (https://claude.ai/artifact/LNnB7H8MSLbz2axiv6m5Do, the owner's), board "Анализ: вариант 2 (компактный)". Where the mock and this text differ, this text wins.
- **Title bar = command bar** (48 effective px, Mica, one row; no separate command bar and no rail — owner, 2026-12-07, to save space), left to right:
  - app icon; the Folders card show/hide button;
  - **Disks | Analysis** — a two-segment switch: Disks — the start screen (UX-03); Analysis — the results (available after a scan). Going to Disks keeps the last result; it is released when the next scan starts, so only one tree is ever in memory (NFR-PERF-02). Future modes (Duplicates, Snapshots) — more segments;
  - **commands**, icon only, the name and key in the tooltip and `AutomationProperties.Name`: Analyze folder… (folder picker, Ctrl+O), Rescan (F5) | Open, Show in File Explorer, Copy path, Properties | To Recycle Bin (Del). The actions apply to the selection of the active pane; with nothing selected — to the focus folder. An unavailable action says why in its tooltip and `HelpText` (Delete: the scan root, a deletion running, the volume gone). Rescan and the selection actions are shown on Analysis only. Icon colors: Analyze folder… — accent, To Recycle Bin — critical (`SystemFillColorCriticalBrush`), the rest — the text color; disabled and High Contrast — the system colors;
  - the drag area (flexible, kept free of controls) with the program name centered, no path (owner, 2026-12-07); the window title is the same;
  - Settings (gear, Ctrl+,): a page in place of the results, not a dialog (FR-SET-01); Disks or Analysis leaves it;
  - the system caption buttons.
- **InfoBar** — under the title bar, full width, only for what must not be missed (UX-05, UX-08). Access errors are not an InfoBar: they are the status bar's "⚠ N inaccessible".
- **Three cards**, left to right (`GridSplitter` between them, widths saved in DIP):
  - **Folders** (≈ 272): no header; the tree (FR-LIST-05). Hidden and shown by the title bar button.
  - **Details** (≈ 384): tabs Contents | Files | Types (underlined, as a pivot); the lists — UX-07. It stands next to the tree because its contents follow the open folder (owner, 2026-12-07).
  - **Chart** (the rest, the largest): header — Back, Forward (I7.1), Up, `BreadcrumbBar` across the whole remaining width, one crumb per folder from the drive or share down to the focus (owner, 2026-12-07): a crumb inside the scan moves the focus at once; a crumb above the scanned folder has no data, so a click analyzes that folder. Body — the sunburst (UX-06). Footer: left — "Color: Folders | Types | Age" (FR-VIZ-05) and "On disk | Logical" (FR-SCAN-08, I7.2), segmented buttons, the last choice is remembered (FR-SET-01); right — the volume as three small columns, caption over value: Used · Free · Total, plus a short fill bar (critical color under 10 % free, as in UX-03); when the footer is too narrow for all three, only Free and the bar stay, Used and Total move into their tooltip (the toggles on the left never shrink); hidden when the scan has no volume (UNC). Treemap view switch (P2) — in the footer too.
- **Status bar** (on the background, no card): left — while the pointer is over a segment or a row: "Under cursor" + path · size · files · modified (FR-VIZ-03, no percentages); otherwise "Selected" + the same for one item, "N items · total size" for several, the focus folder when nothing is selected. Right — scan summary (files · size · time) and "⚠ N inaccessible" (click — the list, FR-SCAN-05).
- **Removed** (owner, 2026-12-07): the "Under cursor / Selection" card with its buttons (its text — the status bar, its buttons — the title bar commands); the rail (its items — the Disks | Analysis switch and the gear); the separate command bar card (its commands — the title bar); the "Folders" header; the "used X of Y · free Z" line in the chart header (the footer columns); the access errors InfoBar (the status bar); the Home / "New analysis" and "Folder…" buttons.

Narrow window (I6.5): title bar commands that do not fit go into a "⋯" menu at the end of the command group, right to left (Properties first, To Recycle Bin last); "⋯" itself is always visible, down to the minimum width; < 1150 effective px — the Folders card collapses (the title bar button brings it back as an overlay); < 900 — Details becomes an overlay over the chart too. Minimum — 720×520 effective px; `OverlappedPresenter.PreferredMinimumWidth/Height` are in physical pixels, recalculated by DPI.

## UX-03 Start state
"Disks" selected in the title bar switch ("Analysis" unavailable until the first scan); one card centered (≈ 960 wide):
- Title "What to analyze?" and a line saying a folder can be dropped anywhere on the window (no separate drop zone; FR-SCAN-02).
- Volume cards (`ItemsView` + `UniformGridLayout`): icon by type, label and letter, type (SSD/HDD/USB/network) · file system, "used" bar, "X free of Y", loading indicator until data arrives, "Not responding" for a slow volume; less than 10% free — the bar and the text in the critical color. A click starts the scan.
- **Folder:** a path box with a "Browse…" button inside it on the right (the picker; a chosen folder is analyzed at once) and the primary "Analyze" button after the box (unavailable while the box is empty; Enter in the box does the same). One hint line below.
- **Recent** (FR-SET-02): icon, path, when it was last analyzed; "Clear" on the right of the heading; an unavailable path is gray with the reason ("drive not connected", "not found").

## UX-04 During scan
`ProgressRing`, counters (files, folders, size, time), current path (middle ellipsis), "Cancel". Taskbar progress (`ITaskbarList3`) — P2.

## UX-05 Error states (InfoBar under the title bar)
- Access errors — no InfoBar (owner, 2026-12-07): the status bar's "⚠ 12 inaccessible", click — the list (FR-SCAN-05); its tooltip: "sizes may be understated". "Restart as administrator" (P2) — in that list.
- "Scan cancelled — data is incomplete".
- "Volume unavailable — file actions are disabled. Reconnect the drive and rescan (F5)" (NFR-REL-03): Warning, cannot be closed, stays until a new scan.

## UX-06 Diagram — interaction
| Action | Result |
|---|---|
| Hover over a segment | Highlight of the segment and its path to the center (the other segments dimmed), tooltip, status bar (UX-02) |
| Click on a folder | Zoom: the folder becomes the center (250 ms, ease-out); clicks during the animation are ignored |
| Click on a file | Selection: the chart becomes the active pane; the status bar, the title bar commands and Del act on the file |
| Click on the "N small" aggregate | "Contents" is filtered by the aggregate (chip clears it); deeper than ring 1 — its folder becomes the focus first |
| Click on the center | Up one level |
| Double-click on a file | Open (ADR-018; warning for cloud files not downloaded) |
| Right-click | Selects the segment (a folder too, without focusing it — owner, 2026-12-07) and opens the context menu (FR-VIZ-08) |
| Ctrl+click | Multi-selection |
| Mouse wheel | (P2) number of visible rings |

**Center:** the folder's own name, never a path (owner, 2026-12-07; Subtitle), size (Title, monospaced digits), file count (Caption). **Labels:** FR-VIZ-06.
**Colors:** schemes — FR-VIZ-05. Small-items aggregate — 50% gray + hatching; inaccessible folders — dashed outline; "cloud, not downloaded" folders — ☁ before the label and dashes; cloud files — ☁ before the label, no dashes; unaccounted space — dark gray (light `#5A5A5A`, dark `#484848`) with ⓘ before the label; a mark alone where the name does not fit. Selected segment (file or folder) — a 3 DIP outline in the text color with a 1 DIP background line just inside it (visible on any fill).
**High Contrast** (owner, 2026-12-07): segments in the window color with an outline in the text color (folders 2 DIP, files 1 DIP), labels and "N small items" hatching in the text color; not-downloaded cloud folders and unaccounted — dashes in the inactive-text color + mark (cloud files — the mark only); hover and selection — outlines in the system selection color (not a fill: it would cover the label drawn in the cached scene). Turning it on or off redraws without a restart.

## UX-07 Details pane
Mock — board "Подробности: вкладки без таблиц" (link in UX-02); approved by the owner 2026-12-07. No tables (owner: they break the style and clip every value at 384 px); every tab uses one row system.
- **Row** (`ListView`, two lines, as a message list): a 32 px tile with the item's glyph; top line — name (semibold, end ellipsis) and size; bottom line — details (caption, secondary text) and a right value; then a 3 px share bar. Same height, paddings and hover in every tab.
- **Color** (owner, 2026-12-07): the tile is tinted with the item's color and its glyph drawn in it; the share bar takes the same color. Folders and Contents — the item's segment color on the chart in the current scheme (FR-VIZ-05; no segment of its own — the neutral color); Files, Types, Extensions — the category color. The glyph carries the kind (folder/file/cloud/link/lock, or the category), which a color cannot. "N small items" — a hatched tile, as its segment.
- **Toolbar** (one row above the list): filters as chips on the left, a sort menu on the right ("By size ↓"; choosing the current one again flips the direction). **Footer** (one caption line): what the list shows.
- **Contents:** bottom line — file count · modified date, right — share %. Toolbar — "N items", sort: name, size, files, modified. Multi-selection.
- **Files** (was "Large files"): bottom line — folder relative to the focus (middle ellipsis, full path in the tooltip), right — modified date. Toolbar — the size chip "From 100 MB ▾" (menu: any size, 10 MB, 100 MB, 500 MB, 1 GB, own value in MB), and, when opened from Types, one category or extension chip with its color dot and ✕ (✕ — all files again; kept on focus change); sort: size, name, modified. Footer — "Largest N of M files in ‹focus›". Multi-selection; menu, Enter, double click and Del as in Contents.
- **Types**, a segmented switch "Categories | Extensions" in the toolbar (the last choice is kept while the app runs):
  - *Categories:* above the list — one stacked bar of all categories; rows — name, size, bottom line "N files", right — share; a click expands or collapses the category's extensions (one at a time) as indented one-line rows "‹.ext› · N files · average X" with size and a bar; a click on an extension row → Files filtered by it; "All files of the category" at the end of an expanded group → Files filtered by the category. No selection.
  - *Extensions:* flat list; the tile shows the extension text in the category color; top line — category name and size; bottom — "N files · average X", right — share; files without an extension — one row "(no extension)"; sort: size, files, average; a click → Files of the extension. No selection.

## UX-08 Deletion (as in File Explorer, ADR-017)
- "To Recycle Bin" — title bar command, menu item, Del; acts on the current selection (UX-02).
- **Windows windows:** confirmation (if the user turned it on in File Explorer), progress, "File in use", "Delete permanently?" — owned by the main window.
- **Own dialog only when the Windows confirmation is off** (ADR-019): "Delete?" — file or folder name ("with everything in it", file count), size, full path; several items — count, total size, up to 5 paths. Buttons "Delete" / "Cancel" (default).
- **Unavailable:** for the scan root (hint "analyze its parent folder"); while a deletion is running — all actions and F5.
- **After** (InfoBar Success): "Moved 18.4 GB to the Recycle Bin. The space will be freed after the Recycle Bin is emptied. [Open Recycle Bin]"; plus "Deleted permanently: Y." and "Not deleted: N items." when that happened. Nothing went (the user said "No") — no message.

## UX-09 Keyboard
Implementation — `KeyboardAccelerator`.

| Key | Action |
|---|---|
| Enter | Enter folder / open file |
| Backspace, Alt+↑ | Up one level |
| Alt+←, Alt+→, mouse Back/Forward buttons | Focus history (I7) |
| ←/→ (on the diagram) | Adjacent segment on the ring |
| ↑/↓ (on the diagram) | To parent / to first child |
| Arrows (in lists) | Standard navigation |
| Menu, Shift+F10 | Context menu |
| Del | Delete the selection to the Recycle Bin, as in File Explorer |
| Ctrl+E | Show in File Explorer |
| Ctrl+Shift+C | Copy path |
| Alt+Enter | Properties (single item) |
| F5 | Rescan root |
| Ctrl+O | Analyze folder… (folder picker) |
| Ctrl+F | Search (P2) |
| Ctrl+1 / Ctrl+2 | Sunburst / Treemap (P2) |
| Ctrl+, | Settings |

## UX-10 Formatting
- Sizes: binary units with localized suffixes as in File Explorer (B, KB, MB, GB, TB); 3 significant digits; UI culture.
- Percentages: 1 decimal; < 0.1% → "< 0.1%"; with a zero focus — "—".
- Dates — the culture's short format. Long paths — middle ellipsis, full path in the tooltip.

## UX-11 Icons
- UI — Segoe Fluent Icons (`FontIcon`).
- File icons in lists — P2: `SHGetFileInfo` with `SHGFI_USEFILEATTRIBUTES` by extension, cached by ExtId; never by the path of a cloud file.
- App icon (owner, 2026-12-07; mock — board "Значок приложения"): a ring `#0072B2` with an `#E69F00` arc of about 90° from 12 o'clock and an accent dot in the center; .ico 16, 20, 24, 32, 48, 64, 256 px, the ring thicker at 16–24 px; the same mark in the title bar, the taskbar and Alt+Tab.

Interaction reference — DaisyDisk (click = zoom, center = up, synchronized sidebar): https://daisydiskapp.com/guide/4/en/UnderstandingSunburst/
