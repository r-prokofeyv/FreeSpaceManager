# Performance: test bench and measurements

> Budgets and references — NFR-PERF-01..06 (requirements.md). Measurements — Release. "Warm" — second and subsequent runs in a row; "cold" — first after reboot. A new measurement — a new row in its section's table, with date and file/node count.

## Test bench (2026-11-20)
Laptop: Intel Core i7-11800H (8 cores / 16 threads), 31.7 GB RAM, NVMe KIOXIA KBG40ZNS512G 512 GB (single volume C:, NTFS), Intel UHD + RTX 3050 Laptop; Windows 11 Pro 25H2 (10.0.26200); power plan "Balanced"; Microsoft Defender without exclusions; .NET SDK 10.0.401.

## Budget summary
| ID | Reference | Result | Budget | Verdict |
|---|---|---|---|---|
| NFR-PERF-01 | `C:\`, 1.5 M files, warm | 9.9 s (ScanBench); 9.8–10.9 s in the app | ≤ 30 s | ✅ |
| NFR-PERF-02 | `C:\`, 1.8–1.9 M nodes | 273 MB in ScanBench (148 B/node); 335–361 MB in the app, 436 MB after ≈ 3 h of use (all with 88-byte nodes; now 96, ≈ +15 MB on `C:\`, not re-measured) | ≤ 600 MB | ✅ |
| NFR-PERF-03 | publish R2R | warm 325 ms (empty window, I0); 737–844 ms with start screen without R2R (I2); cold — awaiting owner | ≤ 1.5 s cold | ⏳ |
| NFR-PERF-04 | scan `C:\` | during scan ✅; outside scan — up to 250 ms (see below), accepted by owner, optimization — I7.5 | ≤ 50 ms | ⚠ |
| NFR-PERF-05 | `C:\`, Release, 188 segments | static chart: replay frame 0.57 ms, scene 9.7 ms (first after start ≈ 45 ms); hover and animation — I5.2, I5.3 | ≤ 8 ms frame | ✅ partially |
| NFR-PERF-06 | Model L, 2.2 M nodes | aggregation + sorting 498 ms; top-1000 ≤ 113 ms (14 ms in the sort mode); sunburst layout ≤ 15 ms | ≤ 1 s / 50 ms / 200 ms | ✅ |

## ScanBench
Build `dotnet build FreeSpaceManager.slnx -c Release`; run `tools\ScanBench\bin\Release\net10.0-windows10.0.26100.0\ScanBench.exe <command>` (help — no arguments). Commands: `scan <path> [--runs N] [--no-expand-cloud]`, `links <path> --runs N`, `compare <path>`, `model L`, `generate S|L [--dry-run]`, `clean`. Real paths are only read; `generate` writes to `%TEMP%\FsmBench-<GUID>` (not needed for measurements), `clean` deletes only those. Private Bytes — after `GCCollectionMode.Aggressive`.

## Scan and memory — real `C:\` (I1, 2026-11-21)
`scan C:\ --runs 3`, link accounting off, 16 threads.

| Metric | Value |
|---|---|
| Nodes | 1,900,161 (1,497,750 files, 402,410 folders), ≈ 27 chars per name |
| Scan, first in process / warm | 20.2 s / **9.9 s** |
| Aggregation + sorting | 310–470 ms |
| Access errors / links not traversed / WOF refined | 497 / 1,485 / 1,567 |
| Private Bytes after GC Aggressive | **273 MB**; live heap 260 MB |
| Unaccounted (FR-SCAN-10) | 12.88 GB of 429.18 GB (3.0%) |

- After a regular full GC, Private Bytes grows with the number of scans (365 → 463 MB) — the GC retains memory from temporary allocations; so the app does GC Aggressive after a scan.
- FR-SCAN-08 AC1: "on disk" 416.3 GB without links, 408.8 GB with links ≤ used 429.2 GB.

## Hard links (FR-SCAN-09, ADR-007; I1)
`links <path> --runs N`, median, warm cache, 16 threads.

| Path | Files | Without links | ByName | ByHandle |
|---|---|---|---|---|
| `C:\Windows` | 216,358 | 2.66 s | 3.77 s (+42%) | 8.03 s (+202%) |
| `C:\` | 1,497,961 | 12.68 s | 23.39 s (+85%) | 48.88 s (+286%) |

`WinSxS` 19.14 → 10.63 GB; `WinSxS` and `System32` sizes are identical across all 6 scans. ByHandle fails to open 2 system files (counts them as 1 link), ByName reads them.

## Model L (NFR-PERF-06; I1)
`model L` — in-memory shape of dataset L (2.2 M nodes), measuring `FileTree.Complete`: 855 / 498 / 489 ms, median **498 ms** (first run — with JIT). Live heap 226 MB (≈ 103 B/node with short names).

**Top-1000 files (FR-LIST-02; I4.1, 2026-12-04)** — same command, 5 runs, including names and relative paths: from the root in the sort mode — median **13.9 ms** (max 28.5); from the root in the other size mode (no early exit over sorted siblings) — 113.2 ms (max 128.7); from a folder with 1,000,000 files — 5.8 ms (max 10.3). Aggregation + sorting in the same run — 613 ms median (474–825).

**Types (FR-LIST-03; I4.2, 2026-12-04, short correction table + Windows hint as in the app)** — same command, 3 runs, from the root: totals per category — median **21.8 ms** (max 28.5; includes the first `AssocGetPerceivedType` calls; a depth-first walk took 272 ms, replaced by one pass over slots); top-1000 of one category (Documents, `txt` via the Windows hint) — 18.6 ms (max 20.1). Without the hint the category is empty in this dataset and the filter walks every file — 233 ms — the worst case for an empty or rare category.

## Scanner mode comparison (FR-SCAN-04 AC2)
| Folder | Multi-threaded | Single-threaded | `EnumerateFiles` | Match |
|---|---|---|---|---|
| `C:\Windows\WinSxS` (152,059 files, I1) | 2.45 s | 9.14 s | 18.28 s | all metrics equal |
| `C:\Program Files` (97,925 files, I3.1) | — | — | — | equal |

**Sunburst layout (FR-VIZ-01, FR-VIZ-02 AC1; I5.1, 2026-12-06)** — same command, 5 runs, `SunburstLayout.Build` with 5 rings and 1°: from the root in the sort mode — median **13.9 ms** (max 20.1, 61 segments); in the other size mode — 15.0 ms (max 18.6); from a folder with 1,000,000 files — 8.3 ms (max 8.7, 118 segments); a separate in-memory folder of 100,000 small files next to one large file — 1.2 ms (max 1.7, 2 segments: the file and "100,000 small items").

**Sunburst color keys (FR-VIZ-05; I5.4, 2026-12-07)** — same command, 7 runs: from the root in the sort mode with the "by type"/"by age" keys (`SunburstColoring`, the extension map included) — median **39.6 ms** (max 54.3 — the first run, with JIT), within NFR-PERF-06 (50 ms); the same layout without keys in that run — 14.0 ms. Keys are built only while such a scheme is on.

## Chart frame (NFR-PERF-05)
**Method:** `FSM_FRAME_PROBE=1` draws in the chart's top-left corner the time of the previous frame (`Draw` handler, CPU on the UI thread) and of the last scene build (all rings and labels into a `CanvasCommandList`). A scene is rebuilt on a new layout, resize, theme or device change; other frames only replay it.

**I5.1 (2026-12-06, Release, `C:\`: 520 K files, 649 K nodes, 188 segments, window 1440 × 860):** first scene after the scan 40.6–48.9 ms (JIT and DirectWrite warm-up), after a resize — scene 6.3 ms with straight labels, 9.7 ms with labels bent along the arc glyph by glyph (ARC-16 ≤ 16 ms ⚠ partially: met after warm-up, the first scene after start exceeds it and runs on the UI thread — I7.5); a frame that only replays the scene — 0.57 ms (≤ 8 ms ✅). UI lag probe in the same run: 139 and 268 ms on the first showing of the results screen (known I2/I4.1 cost, I7.5), 0 pauses afterwards. Hover and animation frames — I5.2, I5.3.

## UI thread (NFR-PERF-04)
**Method:** `FSM_UI_LAG_PROBE=1` enables `UiLagProbe` (App): 16 ms `DispatcherQueueTimer` on the UI thread; pause > 50 ms → line `UI stall: … during '<screen>'` in the log; on screen change — `UI lag summary`. Key presses — via `SetForegroundWindow` + `SendKeys`, without UI Automation: UIA traversal of large lists itself causes 0.2–1.8 s pauses.

**I2 (2026-11-21, `C:\`: 1.43 M files, 1.82 M nodes):**
| Phase | Result | Verdict |
|---|---|---|
| Warm scan `C:\`, 4 runs | 0 pauses > 50 ms in 3 runs, 1 × 71 ms in one; p99 33–40 ms | ✅ |
| First scan in process | 100–580 ms in the first 0.5 s — window creation | ⚠ belongs to startup |
| "Scan → result" transition | first 100–250 ms, repeat 55–135 ms | ❌ |
| Focus change from the tree | 50–93 ms on every 2nd–3rd step; `WinSxS` (30,848 rows) — 160–223 ms | ❌ |
| "New analysis" (GC Aggressive, 1.8 M nodes) | 111–261 ms | ❌ |
| Scrolling "Contents" 30,848 rows, list assignment | 0 pauses; 0–2 ms | ✅ |

The cost is WinUI layout (view display, list container recreation, `BreadcrumbBar`) and full GC, not the model. Already done: `ProgressBar` in rows → `Rectangle` + `ScaleTransform`, chevron → `Border`, rows built in the background. Possible steps (I7.5): delay applying focus while paging through the tree, container reuse, non-aggressive GC on "New analysis".

**I3.1 (2026-12-04, Debug, `WinSxS`, 31,410 rows):** selection is passed as `SelectedRanges` ranges — first Ctrl+A 346 ms (the `ListView` itself, model < 50 ms), the rest ≤ 50 ms. Iterating `SelectedItems` caused a 5.9 s pause.

**I4.1 (2026-12-04, Debug, 6-file test folder):** first showing of "Large files" — 119 + 201 ms (the table control is created on first show); repeated tab switches (3 × there and back), focus change, filter, sorting — 0 pauses > 50 ms; after deleting from the list — 66 ms (known I3.2 cost). Optimization of the first show — I7.5.

**I6.0b (2026-12-07, Release, 14-file test folder, 3 runs, mouse clicks):** dispatcher gaps over 50 ms of blocking, before (tables) → after (rows): first showing of "Files" 456–492 + 156–183 → 68–92 ms; showing it again 0 or 74–81 → 0; expanding and collapsing a category — 0; first showing of "Extensions" (a switch inside "Types") — 70–93 ms; other switches — 0 (one 68 ms first "Types" before).

## Cold start (NFR-PERF-03) — run by the owner
1. `dotnet publish src/FreeSpaceManager.App -c Release -r win-x64`.
2. Reboot the PC, wait ~2 minutes idle.
3. Run `FreeSpaceManager.exe` from the publish folder, close the window.
4. In the latest `%LOCALAPPDATA%\FreeSpaceManager\logs\fsm-<pid>-*.log`, find `Startup: first Loaded after N ms` and record it here.

| Date | Build | N, ms | Verdict |
|---|---|---|---|
| | | | ⏳ |

## Test VHD (FR-SCAN-10 AC1) — run by the owner, optional
Creating a VHD requires admin rights; the agent only scans.
1. "Disk Management" → "Action" → "Create VHD": 1 GB, VHDX, dynamically expanding (e.g. `%TEMP%\FsmVhd-<GUID>.vhdx`); GPT, simple NTFS volume, letter `V:`.
2. Fill with 10,000 files (regular user):
   ```powershell
   $r = [Random]::new(1); 1..100 | % { $d = "V:\d$_"; mkdir $d | Out-Null; 1..100 | % { [IO.File]::WriteAllBytes("$d\f$_.bin", [byte[]]::new($r.Next(0, 64KB))) } }
   ```
3. `ScanBench.exe scan V:\ --runs 2` → line `Volume V:\ NTFS: used …, unaccounted … (x% of used)`; expected ≤ 5%.
4. Record the result here; detach and delete the VHD.
