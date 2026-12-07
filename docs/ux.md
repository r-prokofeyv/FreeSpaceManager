# UX and design

> How it looks and feels. Behavior — `requirements.md`. Design system — Fluent 2 and standard WinUI 3 controls, no third-party UI kits. **Source of truth for hotkeys — UX-09.**

## UX-01 Principles
1. **The diagram is the main screen.** The tree and lists are synchronized explanations of it.
2. **From "I see" to "done" — ≤ 3 actions:** hover → right-click → "Show in File Explorer" / "Delete to Recycle Bin".
3. **Safe by default:** Windows Recycle Bin only, confirmation, protected paths unavailable, honest messages.
4. **Unambiguous words:** "Recycle Bin" means only the Windows Recycle Bin (ADR-017).
5. **Color is not the only carrier of meaning:** sizes and names are always present as text.
6. **Native feel:** Mica, system theme and accent, Segoe UI Variable, Segoe Fluent Icons, keys as in File Explorer.
7. **Layers, as in Outlook** (its design language, not its layout — owner, 2026-12-07): Mica background; content on cards (`LayerFillColorDefault`-like fill, 1 px stroke, 8 px corners, a soft shadow) with 8 px gaps; one accent; selection — accent-tinted background plus a 3 px accent mark on the left.
8. **One place per thing:** hover and selection details — the status bar; actions — the command bar, the context menu and keys; view switches — next to the chart they change.

## UX-02 Main window
Approved by the owner 2026-12-07; mock — the "FreeSpaceManager — новый визуальный язык" canvas (https://claude.ai/artifact/LNnB7H8MSLbz2axiv6m5Do, the owner's). Where the mock and this text differ, this text wins.
- **TitleBar** (Mica): icon, "FreeSpaceManager", version. The drag area is kept free.
- **Rail** (56 effective px, left, on the background): Disks (start screen, UX-03), Analysis (results; available after a scan — going to Disks keeps the last result, and it is released when the next scan starts, so only one tree is ever in memory, NFR-PERF-02), Settings at the bottom (Ctrl+,; a page, not a dialog — FR-SET-01). Icon buttons with tooltips and `AutomationProperties.Name`. Future modes (Duplicates, Snapshots) — more rail items. Own control, not `NavigationView` (I6.0: a few plain buttons; none of its pane behavior is needed).
- **Command bar** (card, one row, icon + label): Analyze folder… (folder picker, Ctrl+O), Rescan (F5) | Open, Show in File Explorer, Copy path, Properties | To Recycle Bin (Del). The actions apply to the selection of the active pane; with nothing selected — to the focus folder. An unavailable action says why in its tooltip and `HelpText` (Delete: the scan root, a deletion running, the volume gone). Narrow window — labels hide, icons stay.
- **InfoBar** — under the command bar, full width (UX-05, UX-08).
- **Three cards**, left to right (`GridSplitter` between them, widths saved in DIP):
  - **Folders** (≈ 272): header "Folders" with a hide button; the tree (FR-LIST-05).
  - **Details** (≈ 384): tabs Contents | Large files | Types | Extensions (underlined, as a pivot); the lists — UX-07. It stands next to the tree because its contents follow the open folder (owner, 2026-12-07).
  - **Chart** (the rest, the largest): header — Back, Forward (I7.1), Up, `BreadcrumbBar`; on the right — the volume's "used X of Y · free Z". Body — the sunburst (UX-06). Footer — "Color: Folders | Types | Age" (FR-VIZ-05) and, on the right, "On disk | Logical" (FR-SCAN-08, I7.2); segmented buttons; the last choice is remembered (FR-SET-01). Treemap view switch (P2) — in the footer too.
- **Status bar** (on the background, no card): left — while the pointer is over a segment or a row: "Under cursor" + path · size · files · modified (FR-VIZ-03, no percentages); otherwise "Selected" + the same for one item, "N items · total size" for several, the focus folder when nothing is selected. Right — scan summary (files · size · time) and "⚠ N inaccessible" (click — the list, FR-SCAN-05).
- **Removed** (owner, 2026-12-07): the "Under cursor / Selection" card with its buttons (its text — the status bar, its buttons — the command bar), the Home / "New analysis" button (the rail's Disks), the separate "Folder…" button (now "Analyze folder…" in the command bar), the settings button in the title (the rail).

Narrow window (I6.5): < 1150 effective px — the Folders card collapses (its button in the chart header brings it back as an overlay); < 900 — Details becomes an overlay over the chart too. Minimum — 720×520 effective px; `OverlappedPresenter.PreferredMinimumWidth/Height` are in physical pixels, recalculated by DPI.

## UX-03 Start state
Rail item "Disks" selected; one card centered (≈ 960 wide):
- Title "What to analyze?" and a line saying a folder can be dropped anywhere on the window (no separate drop zone; FR-SCAN-02).
- Volume cards (`ItemsView` + `UniformGridLayout`): icon by type, label and letter, type (SSD/HDD/USB/network) · file system, "used" bar, "X free of Y", loading indicator until data arrives, "Not responding" for a slow volume; less than 10% free — the bar and the text in the critical color. A click starts the scan.
- **Folder:** a path box with a "Browse…" button inside it on the right (the picker; a chosen folder is analyzed at once) and the primary "Analyze" button after the box (unavailable while the box is empty; Enter in the box does the same). One hint line below.
- **Recent** (FR-SET-02): icon, path, when it was last analyzed; "Clear" on the right of the heading; an unavailable path is gray with the reason ("drive not connected", "not found").

## UX-04 During scan
`ProgressRing`, counters (files, folders, size, time), current path (middle ellipsis), "Cancel". Taskbar progress (`ITaskbarList3`) — P2.

## UX-05 Error states (InfoBar under the command bar)
- "12 folders are inaccessible — sizes may be understated [Show] [Restart as administrator (P2)]".
- "Scan cancelled — data is incomplete".
- "Volume unavailable — file actions are disabled. Reconnect the drive and rescan (F5)" (NFR-REL-03): Warning, cannot be closed, stays until a new scan.

## UX-06 Diagram — interaction
| Action | Result |
|---|---|
| Hover over a segment | Highlight of the segment and its path to the center (the other segments dimmed), tooltip, status bar (UX-02) |
| Click on a folder | Zoom: the folder becomes the center (250 ms, ease-out); clicks during the animation are ignored |
| Click on a file | Selection: the chart becomes the active pane; the status bar, the command bar and Del act on the file |
| Click on the "N small" aggregate | "Contents" is filtered by the aggregate (chip clears it); deeper than ring 1 — its folder becomes the focus first |
| Click on the center | Up one level |
| Double-click on a file | Open (ADR-018; warning for cloud files not downloaded) |
| Right-click | Selects the segment (a folder too, without focusing it — owner, 2026-12-07) and opens the context menu (FR-VIZ-08) |
| Ctrl+click | Multi-selection |
| Mouse wheel | (P2) number of visible rings |

**Center:** name (Subtitle), size (Title, monospaced digits), file count (Caption). **Labels:** FR-VIZ-06.
**Colors:** schemes — FR-VIZ-05. Small-items aggregate — 50% gray + hatching; inaccessible folders — dashed outline; "cloud, not downloaded" folders — ☁ before the label and dashes; cloud files — ☁ before the label, no dashes; unaccounted space — dark gray (light `#5A5A5A`, dark `#484848`) with ⓘ before the label; a mark alone where the name does not fit. Selected segment (file or folder) — a 3 DIP outline in the text color with a 1 DIP background line just inside it (visible on any fill).
**High Contrast** (owner, 2026-12-07): segments in the window color with an outline in the text color (folders 2 DIP, files 1 DIP), labels and "N small items" hatching in the text color; not-downloaded cloud folders and unaccounted — dashes in the inactive-text color + mark (cloud files — the mark only); hover and selection — outlines in the system selection color (not a fill: it would cover the label drawn in the cached scene). Turning it on or off redraws without a restart.

## UX-07 Details pane
- **Segment color in the lists** (owner, 2026-12-07): the share bar of a "Folders" or "Contents" row takes the color of that item's segment on the chart in the current scheme (FR-VIZ-05), so the eye links a row to its segment; an item with no segment of its own (not drawn, an ancestor of the focus) — the neutral bar color. The icon stays: it carries the item's kind (folder/file/cloud/link/lock), which a color cannot.
- **Contents** (`ListView`, two-line row, as a message list): icon, name, size; below — file count · modified date, %; then the share bar. Above the list — "N items" and a sort menu ("By size ↓"; name, size, files, modified; choosing the current one again flips the direction). Multi-selection.
- **Large files** (`WinUI.TableView`): Name | Size | Folder | Category | Modified; "at least [___] MB" + "N of M files"; header click sorts; multi-selection; menu, Enter, double click and Del as in "Contents". Opened from "Types" or "Extensions" — only that category or extension (one filter at a time), its name on a chip next to the filter (click on the chip — all files again; kept on focus change).
- **Categories** (tab "Types"): colored tag, name, size, share, bar in the category color, count; only non-empty categories, largest first; no selection; click → "Large files" of the category.
- **Extensions** (`WinUI.TableView`): .ext | Category (tag in the category color) | Size | Files | Average; files without an extension — one row "(no extension)"; only non-empty extensions, largest first; header click sorts; no selection; click → "Large files" of the extension.

## UX-08 Deletion (as in File Explorer, ADR-017)
- "To Recycle Bin" — command bar button, menu item, Del; acts on the current selection (UX-02).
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
- App icon — .ico 16–256 px, ring diagram (I6.5).

Interaction reference — DaisyDisk (click = zoom, center = up, synchronized sidebar): https://daisydiskapp.com/guide/4/en/UnderstandingSunburst/
