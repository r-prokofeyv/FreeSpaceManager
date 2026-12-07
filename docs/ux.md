# UX and design

> How it looks and feels. Behavior — `requirements.md`. Design system — Fluent 2 and standard WinUI 3 controls, no third-party UI kits. **Source of truth for hotkeys — UX-09.**

## UX-01 Principles
1. **The diagram is the main screen.** The tree and lists are synchronized explanations of it.
2. **From "I see" to "done" — ≤ 3 actions:** hover → right-click → "Show in File Explorer" / "Delete to Recycle Bin".
3. **Safe by default:** Windows Recycle Bin only, confirmation, protected paths unavailable, honest messages.
4. **Unambiguous words:** "Recycle Bin" means only the Windows Recycle Bin (ADR-017).
5. **Color is not the only carrier of meaning:** sizes and names are always present as text.
6. **Native feel:** Mica, system theme and accent, Segoe UI Variable, Segoe Fluent Icons, keys as in File Explorer.

## UX-02 Main window
Top to bottom:
- **TitleBar** (Mica): icon, "FreeSpaceManager", version; on the right — settings. The drag area is kept free.
- **Command bar:** Home, hide/show tree, Back/Forward (I7), Up, `BreadcrumbBar`, "Folder…", "Rescan"; on the right — Sunburst/Treemap view (P2), color scheme, size mode "On disk / Logical" (I7).
- **InfoBar** — errors and summaries (UX-05, UX-08).
- **Three panes** (`Grid` + `GridSplitter`, widths saved in DIP):
  - left — **folder tree** (≈ 280): name, size, share bar; collapsible;
  - center — **diagram** (Win2D); tooltip at the cursor — contents per FR-VIZ-03;
  - right — **details** (≈ 360): the "Under cursor / Selection" card (name, size, file count, date — no percentages, FR-VIZ-03; buttons Open, In Explorer, Delete), below it a `SelectorBar` — Contents | Large files | Categories | Extensions.
- **Status bar:** left — "Selected: N items · size"; right — scan summary (files · size · time · ⚠ access error count, click shows their list).

Narrow window (< 1000 effective px): the tree is hidden behind a button, details are an overlay on top of the diagram (I6). Minimum — 720×520 effective px; `OverlappedPresenter.PreferredMinimumWidth/Height` are in physical pixels, recalculated by DPI. `NavigationView` is not used; future modes (Duplicates, Snapshots) — a `SelectorBar` in the title.

## UX-03 Start state
Volume cards (`ItemsView` + `UniformGridLayout`): letter, label, "used" bar, "X free of Y", type (SSD/HDD/USB/network), loading indicator until data arrives. Below — "Analyze folder…", a path box, a drop zone "Drop a folder here", "Recent" (FR-SET-02) with a "Clear" button.

## UX-04 During scan
`ProgressRing`, counters (files, folders, size, time), current path (middle ellipsis), "Cancel". Taskbar progress (`ITaskbarList3`) — P2.

## UX-05 Error states (InfoBar under the command bar)
- "12 folders are inaccessible — sizes may be understated [Show] [Restart as administrator (P2)]".
- "Scan cancelled — data is incomplete".
- "Volume unavailable — file actions are disabled. Reconnect the drive and rescan (F5)" (NFR-REL-03): Warning, cannot be closed, stays until a new scan.

## UX-06 Diagram — interaction
| Action | Result |
|---|---|
| Hover over a segment | Highlight of the segment and its path to the center, tooltip, "Under cursor" card |
| Click on a folder | Zoom: the folder becomes the center (250 ms, ease-out); clicks during the animation are ignored |
| Click on a file | Selection: the chart becomes the active pane, the "Selected" card and Del act on the file |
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
- **Contents** (`ListView`, three-tier row): icon (folder/file/cloud/link/lock), name; size, %; share bar, files, date. Sorting — buttons above the list. Multi-selection.
- **Large files** (`WinUI.TableView`): Name | Size | Folder | Category | Modified; "at least [___] MB" + "N of M files"; header click sorts; multi-selection; menu, Enter, double click and Del as in "Contents". Opened from "Types" or "Extensions" — only that category or extension (one filter at a time), its name on a chip next to the filter (click on the chip — all files again; kept on focus change).
- **Categories** (tab "Types"): colored tag, name, size, share, bar in the category color, count; only non-empty categories, largest first; no selection; click → "Large files" of the category.
- **Extensions** (`WinUI.TableView`): .ext | Category (tag in the category color) | Size | Files | Average; files without an extension — one row "(no extension)"; only non-empty extensions, largest first; header click sorts; no selection; click → "Large files" of the extension.

## UX-08 Deletion (as in File Explorer, ADR-017)
- "Delete" — button on the "Selection" card, menu item, Del; acts on the current selection.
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
| Ctrl+O | Analyze folder… |
| Ctrl+F | Search (P2) |
| Ctrl+1 / Ctrl+2 | Sunburst / Treemap (P2) |
| Ctrl+, | Settings |

## UX-10 Formatting
- Sizes: binary units with localized suffixes as in File Explorer (B, KB, MB, GB, TB) by default, or decimal SI (setting); 3 significant digits; UI culture.
- Percentages: 1 decimal; < 0.1% → "< 0.1%"; with a zero focus — "—".
- Dates — the culture's short format. Long paths — middle ellipsis, full path in the tooltip.

## UX-11 Icons
- UI — Segoe Fluent Icons (`FontIcon`).
- File icons in lists — P2: `SHGetFileInfo` with `SHGFI_USEFILEATTRIBUTES` by extension, cached by ExtId; never by the path of a cloud file.
- App icon — .ico 16–256 px, ring diagram (I6.5).

Interaction reference — DaisyDisk (click = zoom, center = up, synchronized sidebar): https://daisydiskapp.com/guide/4/en/UnderstandingSunburst/
