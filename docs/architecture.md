# Architecture

> How it is built: platform, projects, components, Windows APIs. Behavior — requirements.md, why — decisions.md. Package versions — only `Directory.Packages.props`.

## ARC-01 Platform
- **.NET 10 (LTS)** runtime and target framework, built with the .NET 11 SDK: `global.json` pins `11.0.100` with `rollForward: latestPatch`. Do not target .NET 11 (STS).
- **WinUI 3, Windows App SDK 2.x** (ADR-001). TFM `net10.0-windows10.0.26100.0`, `TargetPlatformMinVersion` `10.0.22621.0` (ADR-002).
- `win-x64` — primary; `win-arm64` builds, not tested.
- **Unpackaged, self-contained** (ADR-003): `WindowsPackageType=None`, `WindowsAppSDKSelfContained=true`, `SelfContained=true`, `EnableMsixTooling=true` (without it the PRI does not get into publish → `XamlParseException`). Published as a folder, `PublishReadyToRun=true`; Native AOT — P2 experiment.
- **The Store build** (ADR-020): the same code packaged as MSIX (stage I6.4); the folder build above stays the main one. `dotnet build src/FreeSpaceManager.App -c Debug -p:Platform=x64 -p:FsmStoreBuild=true` sets `WindowsPackageType=MSIX`, writes the output to `bin\store` and fills `Store/Package.appxmanifest.in` with the owner's Store identity from the git-ignored `tools/local/store-identity.props` (no identity values in the repository). Test: `Add-AppxPackage -Register <output>\AppxManifest.xml` (Developer Mode, no admin), start with `IApplicationActivationManager`, remove with `Remove-AppxPackage`.
- `app.manifest`: `asInvoker`, `longPathAware=true`, DPI `PerMonitorV2`.
- App version — `Version` in `Directory.Build.props` (NFR-BUILD-01).

## ARC-02 Dependencies
| Package | Project | Why |
|---|---|---|
| Microsoft.WindowsAppSDK | App | WinUI 3, windows, pickers, TitleBar |
| Microsoft.Windows.CsWin32 | Windows | P/Invoke and COM via code generation (ADR-008) |
| CommunityToolkit.Mvvm | Presentation, App | MVVM source generators |
| CommunityToolkit.WinUI.Controls.SettingsControls, .Sizers | App | `SettingsCard`/`SettingsExpander`, `GridSplitter` (ADR-009) |
| Microsoft.Graphics.Win2D | App | GPU rendering of charts (ADR-004) |
| Microsoft.Extensions.Hosting | App | DI, configuration; 10.x line, not 11.x |
| Serilog (+ Extensions.Hosting 10.x, Sinks.File) | App | File logs |
| MSTest, Microsoft.Testing.Extensions.CodeCoverage | tests | ADR-011 |
| System.IO.Hashing | Core | P3 only (duplicates) |

**Not used:** commercial chart libraries, LiveCharts2/ScottPlot (no sunburst/treemap), Toolkit DataGrid (not ported to 8.x), XAML `Path` for segments, SkiaSharp (CPU rendering), WinUIEx, `Microsoft.VisualBasic.FileIO` and `SHFileOperation` (ARC-11).

## ARC-03 Projects
- `src/FreeSpaceManager.Core` (`net10.0`, no Windows/WinUI) — model, aggregation, layouts, hit-test, categories, policies, path normalization, settings.
- `src/FreeSpaceManager.Windows` (CsWin32) — scanners, volumes, shell operations, registry.
- `src/FreeSpaceManager.Presentation` (`net10.0`) — ViewModels without WinUI types; UI thread, strings, picker, memory compaction — via interfaces (`IUiDispatcher`, `IStringProvider`, `IFolderPicker`, `IMemoryCompactor`), implementations — in App.
- `src/FreeSpaceManager.App` — WinUI 3: Views, UI service adapters, Win2D renderers, DI.
- `tests/*.Tests` — Core, Presentation (on service fakes), Windows (integration, only in temp folders). `tests/FreeSpaceManager.App.UiTests` — the running app via UI Automation and real mouse input, only in temp folders (and `<USB drive>\FsmCheck-<GUID>` on the drive given in `FSM_USB_DRIVE`), opt-in (`FSM_UI_TESTS=1`); a vanished volume is simulated with a `subst` letter.
- `tools/ScanBench` — scanner and model benchmark; `spikes/` — I0 spikes.

Dependencies: `App → Presentation → Core`, `App → Windows → Core`. Win2D — only in App.

## ARC-04 Architectural style
- **MVVM** (CommunityToolkit.Mvvm), `x:Bind`; code-behind — only chart rendering and pointer events.
- **DI**: `Host.CreateApplicationBuilder`; services — interfaces in Core/Windows.
- **Model and concurrency:** single writer — `ModelGate` (deletion, subtree rescan, root replacement); each mutation increments `ModelVersion`. Readers (layout, top files, lists) run in the background, capture the version at start and discard the result if it changed (FR-MODEL-01). The writer applies changes once active reads are cancelled and finished (cancel + await); alternative — immutable snapshot (justify in an ADR).
- **UI:** background `Task` with `CancellationToken`, publishing via `DispatcherQueue.TryEnqueue`.

## ARC-05 Tree model (Core) — `FileTree`
Compact storage (NFR-PERF-02): node arrays in chunks ≤ 64 KB (no LOH), names — in a UTF-16 arena.

| Field | Type | Description |
|---|---|---|
| Parent, FirstChild, NextSibling | `int` | indices; -1 = none |
| Generation | `int` | grows when a slot is freed |
| NameOffset / NameLength | `int` / `ushort` | name in the arena |
| Logical, Allocated | `long` | own (file) or aggregate (folder) |
| FileCount, DirCount | `int` | aggregates |
| ExtId | `int` | index in the extension table |
| Attributes | `uint` | FILE_ATTRIBUTE_* |
| ReparseTag | `uint` | 0 if none |
| FileId | `UInt128` or a separate table | hard links |
| LastWrite | `long` | FILETIME |
| Traits | `NodeTraits` (`int`) | IsDir, Incomplete, IsReparse, IsCloud, IsCloudNotLoaded, IsHardLinkDup, IsVirtual |

- **`NodeId`** = (index, generation); invalid if the slot is freed or generation does not match. Deleted slots are not reused until a full F5 (ADR-016).
- Child index > parent index → aggregation in a single bottom-up pass. Full path — via the parent chain.
- After a scan: hard link attribution (FR-SCAN-09) → aggregation → child sorting (size ↓, name case-insensitive).
- Mutations — `src/FreeSpaceManager.Core/Model/FileTree.Mutations.cs`: `RemoveSubtrees(NodeIds)` (batch: subtraction along ancestors, hard link accounting, re-sorting of changed folders, one version; returns the decrease of the root), `ReplaceSubtree(NodeId, FileTree)` (target keeps its `NodeId`).
- Queries — `FileTree.Queries.cs`: `GetLargestFiles(NodeId, count, SizeMode)` (FR-LIST-02: depth-first walk with a min-heap; in the sort mode siblings smaller than the current N-th file end the walk of that folder; skips additional hard links and the virtual node), `GetRelativePath(NodeId, ancestor)`.

## ARC-06 Scanner (Windows) — `IScanner`
```csharp
public interface IScanner
{
    ScannerKind Kind { get; }                       // Api, Mft
    bool CanScan(ScanTarget target);
    Task<ScanResult> ScanAsync(ScanTarget target, ScanOptions options,
                               IProgress<ScanProgress> progress, CancellationToken ct);
}
```
**ApiScanner (P1):**
- Opening a **directory**: `CreateFileW(\\?\path, FILE_LIST_DIRECTORY | SYNCHRONIZE, FILE_SHARE_READ|WRITE|DELETE, OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS | FILE_FLAG_OPEN_REPARSE_POINT)`.
- Reading: loop of `GetFileInformationByHandleEx(FileIdExtdDirectoryInfo)`, 64 KB buffer per thread → EndOfFile, AllocationSize, FileId (128-bit), attributes, ReparsePointTag, times. Fallback — `FileIdBothDirectoryInfo` (no tag → reparse directory is not traversed).
- Parallelism: work-stealing directory queue; N = `min(ProcessorCount, 16)` for SSD/NVMe, 2 for HDD, 8 for network; media type — `IOCTL_STORAGE_QUERY_PROPERTY` (`StorageDeviceSeekPenaltyProperty`), on error — treated as SSD. N=1 — reference for comparison (FR-SCAN-04 AC2).
- Cancellation: `CancellationToken` between batches; for network/HDD `CancelSynchronousIo` is allowed.

**Reparse point traversal table (FR-SCAN-06, ADR-014) — source of truth:**
| Entry | Condition | Behavior |
|---|---|---|
| Directory | `IsReparseTagNameSurrogate(tag)` (junction, symlink, etc.) | Do not traverse; 0 B leaf, link icon, tooltip with target (P2) |
| Directory | cloud tag `IO_REPARSE_TAG_CLOUD*` | Traverse (`ScanOptions.DoNotExpandNotLoadedCloudFolders` → `CloudNotLoaded` leaf exists in code but is not exposed, FR-SET-01) |
| Directory | other tags | Traverse; tag — to log at Debug |
| File | any tag | Leaf; sizes from the directory entry (WOF — with refinement, see below; SYMLINK, APPEXECLINK, LX_SYMLINK — as is) |
| File | `RECALL_ON_DATA_ACCESS` / `RECALL_ON_OPEN` / `OFFLINE` | Never open |

**Hard links (FR-SCAN-09, ADR-007):** for regular files (not reparse, not cloud), the link count:
1. `GetFileInformationByName(FileStatByNameInfo)` — no handle; availability — via `GetProcAddress`;
2. otherwise (or the FS does not support the class) — `CreateFileW(FILE_READ_ATTRIBUTES, FILE_FLAG_OPEN_REPARSE_POINT)` + `GetFileInformationByHandleEx(FileStandardInfo)`, without data access.
When `NumberOfLinks > 1`, FileId and path go into a thread-safe group dictionary; owner — the minimal path, after the scan. Key — FileId without the volume serial number (scan does not cross volumes; add the number for P2).

**WOF-compressed files** (`compact /exe:…`, CompactOS): the directory entry has neither attribute nor tag, `AllocationSize` = 0. So for a regular non-sparse file > 1 KB with `AllocationSize` = 0, the size on disk is refined by the same query as the link count (with link accounting on — from the same query). Cloud files are not queried. NTFS-compressed and sparse files are correct without refinement. DEDUP probably behaves the same **[not verified]**.

**MftScanner (P2):** `\\.\X:` → `FSCTL_GET_NTFS_VOLUME_DATA` → `$MFT` run-list → reading in large blocks → fixups → `$STANDARD_INFORMATION`, `$FILE_NAME` (no DOS names), `$DATA`, `$ATTRIBUTE_LIST` → tree by parent FRN. NTFS + admin only. Own implementation (WinDirStat code is GPLv3, do not copy). Mandatory comparison test against ApiScanner.

## ARC-07 Volumes (Windows) — `IVolumeService`
Letters — `GetLogicalDrives` (instant); details — asynchronously, 3 s timeout per volume: `GetDiskFreeSpaceExW`, `GetVolumeInformationW` (FS, serial number, cluster), media type, `GetDriveKind`. "Volume unavailable" (NFR-REL-03) — `VolumeWatch` (Presentation), one per results screen:
- Probe — `IVolumeService.ProbeAsync`: only `GetDiskFreeSpaceExW` on the scan's volume root (UNC — the share root `\\server\share\`; a `subst` drive — its own letter, not the target volume), 3 s timeout; no file is opened.
- When: every 5 s while the window is active, at once on window activation, and before every file action; an action failing with a "volume gone" code (3, 21, 53, 55, 67, 1231) triggers a probe too.
- Verdict: a failed probe → unavailable at once; a timeout → probe once more at once, two timeouts in a row → unavailable. One check at a time (a concurrent request joins it). Once unavailable — stays so (polling stops) until a new scan creates a new results screen.
- Deletion: probe before (unavailable → nothing is called); if the volume is gone after the operation, objects Windows did not report stay in the model (no `Missing` removal).

## ARC-08 Layouts (Core, pure functions)
- **SunburstLayout** (`src/FreeSpaceManager.Core/Charts/`): input — `FileTree`, focus, size mode, `SunburstOptions` (rings, minAngle); output — `SunburstSegment`s (NodeId | aggregate, parent, ring, startAngle, sweep, size, kind, branch — the ring-1 folder index used as the color key, name) by ring, ascending startAngle, plus the model version. Edge cases — FR-MODEL-02. Built in the background by `ChartViewModel` (Presentation) like the detail tabs (`TabBuild`). With a `SunburstColoring` (the "by type" and "by age" schemes, FR-VIZ-05) — also the color keys `Category` and `AgeStep` of file and folder segments: one sequential pass over the slots after the focus adds every file to its nearest ancestor with a segment, then folder totals go up the segment chain; built only while such a scheme is on.
- **SunburstGeometry / SunburstHitTest**: the chart's center and ring width in DIP; (x, y) → polar → ring → binary search by startAngle.
- **SunburstNavigation**: keyboard moves (UX-09) — the adjacent selectable segment on the ring (wrapping, "N small items" and unaccounted space skipped), the parent (ring 1 → the center), the first child.
- **TreemapLayout (P2)**: squarified + cushion; hit-test — descent through rectangles.
- **Animation** (`SunburstTransition`): a zoom between two layouts when one focus has a folder segment in the other — the layout that contains it is drawn with its angle range stretched from that segment's arc to the full circle (or back) and its rings shifted by the segment's ring; the new layout's scene replaces it at the end. Other focus changes are instant; clicks during animation are ignored.

## ARC-09 Rendering (App) — Win2D
- `CanvasControl` + `Invalidate()`; during animation — `CompositionTarget.Rendering` (or `CanvasAnimatedControl` — choose by measurement).
- Static rings — in a `CanvasCommandList`, hover/selection on top.
- Segments < 0.3 px are not drawn; text — shaped by `CanvasTextLayout`, its glyphs placed one by one along the arc (`GlyphCollector`), fit checked by the arc length at the line's inner edge (FR-VIZ-06).
- Palettes — `ChartPalette` (Core) per theme; High Contrast — `AccessibilitySettings.HighContrast` (changes — `UISettings.ColorValuesChanged`: `HighContrastChanged` cannot be subscribed in a desktop app) and the system colors from `UISettings.UIElementColor` (Window, WindowText, GrayText, Highlight); theme, contrast or scheme change → redraw. Device loss (`CreateResources`), DPI.
- Accessibility (P1): `AutomationProperties.Name` + `RaiseNotificationEvent` on selection change (FR-VIZ-07).

## ARC-10 Categories (Core) — `FileCategoryClassifier`
Classification order — FR-LIST-03. The main source is Windows: `AssocGetPerceivedType` in the Windows layer (`PerceivedTypeHint : IFileTypeHint`), cached per extension: video, audio, image → same; text, document → Documents; compressed → Archives; application → Programs; system → System; others → no hint ("Other"). `categories.json` — embedded resource: `version`, the color of each of the 8 categories (FR-VIZ-05: Okabe-Ito and two grays, both themes), and a short correction table (each extension in one category; the loader rejects duplicates) — only extensions Windows does not know or perceives wrongly (checked on the owner's machine: no type for pdf, xlsx, pptx, epub, md, dll, psd, iso; `ts` is "text"):
| Category | Corrections |
|---|---|
| Video | ts mts m2ts |
| Images | psd |
| Documents | pdf doc docx xls xlsx ppt pptx odt ods odp rtf epub md djvu |
| Programs | dll sys |
| Audio, Archives, System, Other | — (Windows; System also by the attribute) |

`FileCategoryClassifier.MapExtensions` gives a category per extension id of the tree; the `System` attribute is applied per file. Totals: `FileTree.GetFileTotals` (one pass over slots, per extension id, `System` files apart) → `CategoryTotals`; files of a category — `GetLargestFiles` with a `FileFilter`.

## ARC-11 Shell operations (Windows) — `IShellService`
All calls — on a dedicated STA thread with a message queue (`StaThread`).

| Operation | API |
|---|---|
| Open | `ShellExecuteExW`, default verb (ADR-018); warning for cloud files not downloaded (online-only) — in the ViewModel |
| Show in File Explorer | `SHParseDisplayName` → grouping by parent (`ExplorerSelection.Group`) → `SHOpenFolderAndSelectItems` per group; fallback `explorer.exe /select,` |
| Properties | `SHObjectProperties(hwnd, SHOP_FILEPATH, path, null)` — single object |
| Open Recycle Bin | `shell:RecycleBinFolder` |
| Native menu (P2) | `SHBindToParent` → `IShellFolder.GetUIObjectOf(IContextMenu)` → `TrackPopupMenuEx`; WndProc subclassing for `IContextMenu2/3` |

**Deletion pipeline (FR-ACT-06, ADR-017) — source of truth:**
1. **Command:** `SelectionActionsViewModel.DeleteCommand` — the selection is actionable and is not the scan root, no other deletion is running. A snapshot NodeId → full path is taken. `ShellService.ConfirmsRecycleAsync` (`SHGetSetSettings`, read only): if the Windows confirmation is off or unreadable, the view model asks (ADR-019), then checks the volume and the result again.
2. **Operation:** `ShellService.DeleteAsync` → `FileOperationRunner` on the STA thread: `IFileOperation` (CLSID_FileOperation), `SetOwnerWindow(main window)`, flags `FOFX_RECYCLEONDELETE | FOF_WANTNUKEWARNING` only — never `FOF_NOCONFIRMATION` (S2: with it an object without a Recycle Bin is destroyed silently), `FOF_SILENT`, `FOF_NOERRORUI`, `FOFX_ADDUNDORECORD` (P3). `Microsoft.VisualBasic.FileIO` and `SHFileOperation` are not used. Windows shows its windows; once started, the operation is not cancelled by the app.
3. **Result** — `IFileOperationProgressSink.PostDeleteItem` → `DeleteReportCollector` (Core): the item is matched to a requested object by `IShellItem::Compare` (long paths come back as 8.3); `DeleteClassifier`: `S_OK`/`0x00270008` + new item → Recycled, without it → Destroyed, any other code (including `0x0027000B` pending, `0x00270005` skipped) → NotDeleted; the last report wins. Reports for items inside a requested folder → its `Nested` list (relative paths); unmatched → `Unattributed`. `PerformOperations` HRESULT is not used.
4. **Disk check:** after the operation each requested path is checked (`File/Directory.Exists` on `\\?\`, attributes only): still on disk → NotDeleted regardless of reports; gone without a report → Missing.
5. **Model:** `ResultsViewModel.ApplyDeletionAsync` waits for background readers ("Contents" builds, ARC-04), then `RemoveSubtrees` for Recycled, Destroyed, Missing and the `Nested` objects of a folder still on disk; a folder whose nested objects cannot be found, or with `Unattributed` reports, is marked `Incomplete`. Focus → nearest existing ancestor (FR-MODEL-01); tree, breadcrumbs, summary, "Contents" rebuilt; selection cleared.
6. **Message and log:** UX-08, ADR-010; `IActionLog.DeleteCompleted` — counts at Info, paths at Debug (NFR-LOG-01).

## ARC-12 Protected paths — excluded (owner, 2026-12-04; ADR-017)

## ARC-13 File Explorer integration (Store build only) — `IExplorerCommand` (ADR-020)
The item "Analyze disk usage" (FR-INT-02) is an `IExplorerCommand` served by an out-of-process COM server: the app's own exe started with `-ExplorerCommandServer` (`FreeSpaceManager.Windows/Explorer`, entry in `Program.Main`). File Explorer asks it for the title (UI language), the icon (the exe's) and the state (hidden when more than one item is selected); on click it starts the packaged app through `IApplicationActivationManager` with the quoted path as the argument (FR-INT-01; `CommandLineQuoting` keeps the backslash of a drive root, `C:\` → `"C:\\"`). The server exits after a minute without use. The manifest (`Store/Package.appxmanifest.in`) declares the class (`com:ExeServer`) and the item for `Directory` and `Directory\Background`; the schema has no `Drive` type and a drive got no item (ADR-020, spike 2). The app writes nothing to the registry, in either build.

## ARC-14 Settings and language
Settings — ADR-012, `src/FreeSpaceManager.Core/Settings/`. Language: one for the whole UI — the first language of the Windows language list that the app has, otherwise en-US (`UiLanguage`). At startup, before XAML loads, it is set as `ApplicationLanguages.PrimaryLanguageOverride` and as the UI culture of numbers and dates: without the override XAML (`x:Uid`) looks up only the first language of the list while `ResourceLoader` matches the whole list, and the UI mixes languages. The override comes from the Windows list only; there is no language setting (FR-SET-01). One exception, for checks: the environment variable `FSM_UI_LANGUAGE` (e.g. `de-DE`), when it names one of the app's languages, is taken before the Windows list — Windows 11 Home Single Language cannot switch its display language.

## ARC-15 Logging and errors
Serilog → `%LOCALAPPDATA%\FreeSpaceManager\logs\fsm-{pid}-.log` (file per process, rolling by day and 5 MB, 10 files; at startup delete those older than 14 days). Level Information; full paths — Debug only. Global handlers `Application.UnhandledException`, `AppDomain.UnhandledException`, `TaskScheduler.UnobservedTaskException` → log + `ContentDialog`. Diagnostics: `FSM_UI_LAG_PROBE=1` — UI thread stall detector, `FSM_LOG_DEBUG=1` — Debug level.

## ARC-16 Internal sub-budgets
User-facing budgets — NFR-PERF-01..06. Targets: hit-test ≤ 0.1 ms; `CanvasCommandList` after focus change ≤ 16 ms; progress ≤ 10 times/s.

## ARC-17 Known limitations
- As admin, drag&drop from File Explorer and `StartDragAsync` do not work (UIPI); the old `Windows.Storage.Pickers` neither, hence only `Microsoft.Windows.Storage.Pickers`.
- Shell APIs are unreliable for paths ≥ 260 and names ending in a dot/space → actions show the reason on failure; deletion reports such paths in 8.3 form (ARC-11).
- Deleting to the Recycle Bin does not free space until it is emptied (ADR-010).
- Sizes of files open for writing may be stale in directory entries.
- ADS are not counted in P1.
- `System Volume Information` is inaccessible → ends up in "unaccounted".
- Enumerating a cloud folder not downloaded pulls the list of names (not contents) from the cloud.
- Symlinks cannot be created in tests without Developer Mode/admin → such tests are `Inconclusive`.
- Defender briefly holds just-written files → test cleanup with retries (up to 2 s).

## ARC-18 Windows facts (reference; [not verified] — verify before use)
- `FileSystemEnumerable<T>` uses `FileFullDirectoryInformation` with a 4 KB buffer and does not return AllocationSize or FileId.
- `FSCTL_ENUM_USN_DATA` gives no sizes → MFT mode needs `$MFT` parsing. MFT speedup ~10–50× **[not verified]**.
- Cloud attributes: `RECALL_ON_DATA_ACCESS` 0x400000, `RECALL_ON_OPEN` 0x40000, `OFFLINE` 0x1000.
- `GetFileInformationByName` is marked prerelease, minimum OS not stated in docs (Win11 24H2+ expected) **[not verified]**; works on the test bench (26200).
- `SHOpenFolderAndSelectItems` selects only within a single folder; `SHObjectProperties` — single object.
- Tables are not used (UX-07, owner 2026-12-07); `WinUI.TableView` was removed with them.
