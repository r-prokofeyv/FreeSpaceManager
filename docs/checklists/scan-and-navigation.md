# I2 — UI shell and scan scenario (manual checks)

Build: `dotnet build FreeSpaceManager.slnx -c Release`, run `src\FreeSpaceManager.App\bin\Release\net10.0-windows10.0.26100.0\win-x64\FreeSpaceManager.exe [path]`.
Log: `%LOCALAPPDATA%\FreeSpaceManager\logs\fsm-<pid>-*.log`. Settings: `%LOCALAPPDATA%\FreeSpaceManager\settings.json`.
Diagnostics: `FSM_UI_LAG_PROBE=1` — UI-thread lag detector (NFR-PERF-04), `FSM_LOG_DEBUG=1` — Debug level (scan paths in the log).

Legend: ✅ agent — checked by the agent (run, screenshot, log, UI Automation/keys); ⏳ — awaiting owner.

## Start screen (FR-SCAN-01, FR-SCAN-02, FR-INT-01)

| # | Check | Expected | Status |
|---|---|---|---|
| 1 | Launch without arguments | Volume cards (fixed only, removable, network); details appear asynchronously; window does not freeze | ✅ agent (screenshot, log `Volumes shown`) |
| 2 | Removable drive / unresponsive network drive | Card shows "Not responding" after ~3 s, the others work | ⏳ |
| 3 | "Analyze folder…" (Ctrl+O) and "Browse…" on the start screen | Folder picker dialog, scan after selection | ⏳ |
| 4 | Path box: `C:"`, `%WINDIR%`, `\\?\C:\Windows`, relative path | The first three are scanned; relative — InfoBar with a clear error | ⏳ (normalizer covered by Core tests) |
| 5 | Drag a folder from File Explorer onto the window (start and results) | Hint "Analyze folder", folder scan | ⏳ |
| 6 | Command-line argument `FreeSpaceManager.exe C:\Windows\WinSxS` | Scan starts immediately | ✅ agent |
| 7 | Nonexistent path / path without access (`C:\System Volume Information`) | Return to start with InfoBar | ⏳ (covered by ViewModel tests) |

## Progress and cancel (FR-SCAN-03, FR-SCAN-05)

| # | Check | Expected | Status |
|---|---|---|---|
| 8 | Scan `C:\` | Counters and current path update, window moves and resizes without stutter | ✅ agent (detector log: 0 lags > 50 ms on a warm scan) |
| 9 | "Cancel" during scan | Partial result + InfoBar "Scan cancelled — data is incomplete" | ⏳ (covered by ViewModel tests) |
| 10 | Scan with access errors (`C:\`) | No InfoBar; "⚠ N inaccessible" in the status bar, click — the error list (UX-05) | ✅ agent 2026-12-07 (`C:Windows`: no InfoBar, "51 inaccessible", the list opens) |

## Results (FR-LIST-05, FR-LIST-01, UX-02, UX-09)

| # | Check | Expected | Status |
|---|---|---|---|
| 11 | Tree: →/← expands and collapses, double-click/Enter expands, chevron — by mouse | Focus and "Contents" follow the selection | ✅ agent (keys, UI Automation) |
| 12 | "Contents": sort by 4 columns (second click — reverse order) | Order and arrow change | ⏳ |
| 13 | Double-click a folder in "Contents" | Navigates into the folder; on a file — "Open" (I3.1) | ⏳ |
| 14 | Up: button, Backspace, Alt+↑; breadcrumbs | Go to parent / to ancestor | ✅ agent (Backspace, Alt+↑) |
| 15 | F5 — rescan; "Disks" in the title bar switch — to start, then scan another drive | Same path rescanned; the start screen keeps the last result under "Analysis"; the old tree is released when the new scan starts (log `Memory compacted`) | ✅ agent 2026-12-07 (F5 — UI test 9d; "Disks" → "Analysis" → "Disks" → scan of a folder on the same drive, log: previous tree released) |
| 16 | Hide/show the tree (title bar button) | Pane hides, chart area widens | ✅ agent 2026-12-07 (chart width 775 → 1125 px and back) |
| 17 | Folder with ~30K children (`C:\Windows\WinSxS`) | List scrolls with wheel and PageDown without stutter | ✅ agent (wheel and PageDown in "Contents" — 0 lags; see perf.md on focus change) |

## Window and settings (FR-SET-01)

| # | Check | Expected | Status |
|---|---|---|---|
| 18 | Change window size and pane widths (GridSplitter), close, reopen | Size, position, widths restored | ⏳ |
| 19 | Maximize window, close, reopen | Opens maximized on the same monitor | ⏳ |
| 20 | Second monitor with different scaling: close the window on it, disconnect the monitor, reopen | Window centered on the primary monitor, fully visible | ⏳ |
| 21 | Corrupted `settings.json` (temporarily replace contents with `{`) | InfoBar about settings reset, `settings.json.bak` next to it | ⏳ |
| 22 | Scaling 100% / 150% / 200% | Layout without clipping, minimum window size enforced | ⏳ |
| 23 | Light / dark theme, UI language ru-RU / en-US | All strings translated, contrast OK | ⏳ |
| 24 | Narrator: tree and "Contents" | Rows read as "name, size[, share]" | ⏳ |
| 24a | Narrator: the chart — Tab to it, arrows, a click on a file, a right click | "Disk usage chart"; each new selection reads "name, size" of the segment, ↑ from ring 1 — the open folder (FR-VIZ-07) | ✅ owner 2026-12-07 |

## UNC (DoD I2)

| # | Check | Expected | Status |
|---|---|---|---|
| 25 | Scan `\\server\shared folder` (path box and argument) | Scan and tree navigation; no "unaccounted" row | ⏳ no shared folder on the test bench |
| 26 | Unreachable server | Return to start with InfoBar (error 53/67) within reasonable time | ⏳ |
