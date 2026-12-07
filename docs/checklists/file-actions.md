# File actions (FR-ACT-01..04, FR-VIZ-08, ADR-018) — item I3.1

Only in the temp folder `%TEMP%\FsmCheck-<GUID>`: nothing on disk changes (except creating and deleting this folder). Setup script (PowerShell):

```powershell
$root = Join-Path $env:TEMP ("FsmCheck-" + [guid]::NewGuid()); New-Item -ItemType Directory $root | Out-Null
'a','b','c' | ForEach-Object { New-Item -ItemType Directory (Join-Path $root $_) | Out-Null }
Set-Content -Encoding utf8 (Join-Path $root 'doc.txt') 'FreeSpaceManager I3.1 check'
Set-Content -Encoding utf8 (Join-Path $root 'note.md') '# note'
Set-Content -Encoding ascii (Join-Path $root 'run.cmd') "@echo FreeSpaceManager check`r`n@pause"
Set-Content -Encoding utf8 (Join-Path $root 'a\inner.txt') 'inner'
$root
```

Then "Analyze folder…" (Ctrl+O) or "Browse…" on the start screen → pick this folder. After the check the folder can be deleted: `Remove-Item -Recurse <path>`.

| # | Action | Expected | Result |
|---|---|---|---|
| 1 | Right-click a tree row and a "Contents" row; Menu key and Shift+F10 | Menu: Open, Show in File Explorer, Copy path, Properties (with shortcuts); the row under the pointer becomes selected | ☐ (Shift+F10 — agent ✅) |
| 2 | Enter and double-click on `doc.txt`; Enter on folder `a`; "Open" in the menu on folder `a` | `doc.txt` opens in the default program; Enter on a folder navigates into it; "Open" on a folder — a File Explorer window | ☐ ("Open" button on `doc.txt` — agent ✅) |
| 3 | *Optional:* Enter on `run.cmd` | Runs as on double-click in File Explorer (ADR-018), without the program asking | ☐ |
| 4 | Ctrl+E on one row; on two rows (Ctrl+click) | One File Explorer window with the objects selected | ☐ (agent ✅ — window opened in the right folder) |
| 5 | Ctrl+E when a drive root is open (scan of `C:\`, nothing selected in the list) | "This PC" with the drive selected | ☐ |
| 6 | Ctrl+Shift+C on two rows → paste into Notepad | One line per path | ☐ (agent ✅) |
| 7 | Alt+Enter on one row; select two rows | Properties window; with two rows "Open" and "Properties" are grayed out | ☐ (agent ✅) |
| 8 | Nothing selected in "Contents" (change folder) | The status bar shows the current folder as "Selected", actions apply to it | ☐ |
| 9 | Rename `doc.txt` in File Explorer after the scan → "Open" on it | Red info bar at the top "Could not …: object not found" | ☐ |
| 10 | Narrator: menu and command bar buttons | Action names are announced | ☐ (2026-12-07 agent: names and Delete reason via UI Automation; Narrator itself not run) |
| 11 | *OneDrive (owner):* online-only file → "Open" | Warning "The file will be downloaded from the cloud" with size; Enter = "Cancel", cloud icon remains | ☐ awaiting owner |

Selection on a right click is also covered by `tests/FreeSpaceManager.App.UiTests` (opt-in: build, then set `FSM_UI_TESTS=1`; they open the app on a temp folder and move the mouse).

## Result
2026-12-05, agent: the "row under the pointer becomes selected" part of item 1 failed (the handler never ran, so "Delete" could apply to the open folder); fixed, UI tests 7/7 (right click, Shift+F10, "Contents", "Large files", tree).

2026-12-04, agent (commit `a602fb3`, UI Automation, English UI): items 4, 6, 7 and the "Open" button from item 2 — ✅; Shift+F10 menu from item 1 — ✅ (with 31,410 rows selected "Open" and "Properties" are disabled, "In Explorer" and "Copy path" are enabled). The File Explorer, Notepad and Properties windows opened during the check were closed. The rest — owner.
