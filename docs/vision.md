# Product vision — FreeSpaceManager

> Why the program exists and for whom. Approved by the owner; when goals change, this document is edited first, then the requirements.

## VIS-01 Problem
Disk space is running out, and the user does not know **where** it went. File Explorer does not show folder sizes, "Settings → Storage" shows only coarse categories. A tool is needed that quickly answers "what takes up the space" and lets you **immediately** do something about it (open in File Explorer, delete to the Recycle Bin).

## VIS-02 User
A single user — an experienced Windows 11 developer/user. Personal use, no telemetry. Besides the folder build, a second build is published in the Microsoft Store (owner, 2026-12-09; ADR-020).

## VIS-03 Value proposition (killer feature)
**A visual interactive size map.** A radial diagram (sunburst, building on the idea of the Scanner program) with click-to-drill-down, animation, breadcrumbs and a linked list. Alternative view — treemap. The path from "I see it" to "deleted/opened" is 2–3 actions.

## VIS-04 Goals
| # | Goal | Metric |
|---|------|---------|
| G1 | Find large items fast | Right after the scan the largest items are visible without walking folders: the chart and "Files" (no timed run — deletion time depends on Windows windows; owner, 2026-12-07) |
| G2 | Fast scanning | NFR-PERF-01 |
| G3 | Safe cleanup | Recycle Bin only by default, confirmation, protected paths (FR-ACT-06..08, NFR-SAFE) |
| G4 | Lightweight | NFR-PERF-02, NFR-PERF-03 |
| G5 | Analyze any folder | Drive, folder, drag&drop, argument, File Explorer context menu of a folder in the Store build (FR-SCAN-01/02, FR-INT-01/02) |

## VIS-05 Non-goals
- Auto-update and an installer for the folder build (the Store build is updated and signed by the Store).
- Scanning cloud storage through their APIs (OneDrive placeholders on the local drive are counted correctly and not downloaded).
- Linux/macOS.
- One-click automatic "junk cleanup" — the app shows, the user chooses.
- Telemetry, accounts, licenses, any internet services.

## VIS-06 Constraints
- Windows 11 (22H2+) only, x64 (ARM64 builds, not tested).
- WinUI 3 / Windows App SDK 2.x, C#, .NET 10 LTS.
- Two builds from one code base (ADR-020): the main one — unpackaged, self-contained, "copy the folder — run"; the second — an MSIX package for the Microsoft Store.
- No administrator rights by default; administrator mode — Phase 2.

## VIS-07 References (ideas only; do not copy code from GPL projects)
| Product | What to take |
|---|---|
| WizTree | Largest files tab, extensions list, CSV export, "unaccounted" space |
| WinDirStat (GPLv3 — ideas only) | Linked views (treemap + sunburst), "Physical Size", MFT mode |
| SpaceSniffer | Filter syntax `*.jpg;>1mb;<3months` — for P2 search |
| DaisyDisk | Interaction model: click = zoom, center = up, hover ↔ sidebar, "N small items" |
| ncdu/gdu | Sorted list with share bars |

Owner decisions — in ADRs (decisions.md), stages and phases — in plan.md.
