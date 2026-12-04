# Architecture

> How it is built: platform, projects, components, Windows APIs. Behavior — requirements.md, why — decisions.md. Package versions — only `Directory.Packages.props`.

## ARC-01 Platform
- **.NET 10 (LTS)**, `global.json` with `rollForward: latestPatch`. Do not use .NET 11 (STS).
- **WinUI 3, Windows App SDK 2.x** (ADR-001). TFM `net10.0-windows10.0.26100.0`, `TargetPlatformMinVersion` `10.0.22621.0` (ADR-002).
- `win-x64` — primary; `win-arm64` builds, not tested.
- **Unpackaged, self-contained** (ADR-003): `WindowsPackageType=None`, `WindowsAppSDKSelfContained=true`, `SelfContained=true`, `EnableMsixTooling=true` (without it the PRI does not get into publish → `XamlParseException`). Published as a folder, `PublishReadyToRun=true`; Native AOT — P2 experiment.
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
| WinUI.TableView | App | Sortable tables; row models have no `required`/`init` (ADR-009) |
| Microsoft.Extensions.Hosting | App | DI, configuration; 10.x line, not 11.x |
| Serilog (+ Extensions.Hosting 10.x, Sinks.File) | App | File logs |
| MSTest, Microsoft.Testing.Extensions.CodeCoverage | tests | ADR-011 |
| System.IO.Hashing | Core | P3 only (duplicates) |

**Not used:** commercial chart libraries, LiveCharts2/ScottPlot (no sunburst/treemap), Toolkit DataGrid (not ported to 8.x), XAML `Path` for segments, SkiaSharp (CPU rendering), WinUIEx, `Microsoft.VisualBasic.FileIO` and `SHFileOperation` (ADR-013).

## ARC-03 Projects
- `src/FreeSpaceManager.Core` (`net10.0`, no Windows/WinUI) — model, aggregation, layouts, hit-test, categories, policies, path normalization, settings.
- `src/FreeSpaceManager.Windows` (CsWin32) — scanners, volumes, shell operations, registry.
- `src/FreeSpaceManager.Presentation` (`net10.0`) — ViewModels without WinUI types; UI thread, strings, picker, memory compaction — via interfaces (`IUiDispatcher`, `IStringProvider`, `IFolderPicker`, `IMemoryCompactor`), implementations — in App.
- `src/FreeSpaceManager.App` — WinUI 3: Views, UI service adapters, Win2D renderers, DI.
- `tests/*.Tests` — Core, Presentation (on service fakes), Windows (integration, only in temp folders).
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
| FileId | `UInt128` or a separate table | deletion pre-check and hard links |
| LastWrite | `long` | FILETIME |
| Traits | `ushort` | IsDir, Incomplete, IsReparse, IsCloud, IsCloudNotLoaded, IsHardLinkDup, IsVirtual |

- **`NodeId`** = (index, generation); invalid if the slot is freed or generation does not match. Deleted slots are not reused until a full F5 (ADR-016).
- Child index > parent index → aggregation in a single bottom-up pass. Full path — via the parent chain.
- After a scan: hard link attribution (FR-SCAN-09) → aggregation → child sorting (size ↓, name case-insensitive).
- Mutations — `src/FreeSpaceManager.Core/Model/FileTree.Mutations.cs`: `RemoveSubtree(NodeId)` (subtraction along ancestors, hard link accounting), `ReplaceSubtree(NodeId, FileTree)` (target keeps its `NodeId`).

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
| Directory | cloud tag `IO_REPARSE_TAG_CLOUD*` | Traverse (with the "do not expand online-only" setting and `RECALL_ON_DATA_ACCESS` → `IsCloudNotLoaded` leaf) |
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
Letters — `GetLogicalDrives` (instant); details — asynchronously, 3 s timeout per volume: `GetDiskFreeSpaceExW`, `GetVolumeInformationW` (FS, serial number, cluster), media type, `GetDriveKind`. Recycle Bin presence on the volume — for deletion (5.7). "Volume unavailable" (NFR-REL-03): `ERROR_NOT_READY`/`ERROR_DEV_NOT_EXIST` during actions, and a check of the current scan's volume every 5 s while the window is active.

## ARC-08 Layouts (Core, pure functions)
- **SunburstLayout**: input — `FileTree`, focus, size mode, maxDepth, minAngle; output — `SunburstSegment[]` (NodeId | aggregate, ring, startAngle, sweep, colorKey) by ring, ascending startAngle. Edge cases — FR-MODEL-02.
- **SunburstHitTest**: (x, y) → polar → ring → binary search by startAngle.
- **TreemapLayout (P2)**: squarified + cushion; hit-test — descent through rectangles.
- **Animation**: interpolation of two layouts by NodeId; appearing/disappearing segments — from/to the parent's zero arc; clicks during animation are ignored.

## ARC-09 Rendering (App) — Win2D
- `CanvasControl` + `Invalidate()`; during animation — `CompositionTarget.Rendering` (or `CanvasAnimatedControl` — choose by measurement).
- Static rings — in a `CanvasCommandList`, hover/selection on top.
- Segments < 0.3 px are not drawn; text — `CanvasTextLayout` with fit check (FR-VIZ-06).
- Palettes — `ChartPalette` (Core) per theme/HC; theme change → redraw. Device loss (`CreateResources`), DPI.
- Accessibility (P1): `AutomationProperties.Name` + `RaiseNotificationEvent` on selection change (FR-VIZ-07).

## ARC-10 Categories (Core) — `FileCategoryClassifier`
Classification order — FR-LIST-03. `categories.json` — embedded resource: `version`, category color, extensions. Starter set (expand to ~300, owner reviews):
| Category | Examples |
|---|---|
| Video | mp4 mkv avi mov wmv webm m4v mpg mpeg ts m2ts flv 3gp |
| Audio | mp3 flac wav aac m4a ogg opus wma aiff alac mid |
| Images | jpg jpeg png gif bmp tif tiff webp heic heif raw cr2 cr3 nef arw dng psd svg ico |
| Documents | pdf doc docx xls xlsx ppt pptx odt ods odp rtf txt md epub djvu one |
| Archives | zip 7z rar tar gz tgz bz2 xz zst cab lz4 |
| Disk and VM images | iso img vhd vhdx vmdk vdi qcow2 wim esd avhdx |
| Programs and libraries | exe dll msi msix appx sys ocx so jar apk |
| Code and dev artifacts | cs cpp h py js ts java go rs pdb obj lib nupkg snupkg o class ipch |
| Databases | db sqlite sqlite3 mdf ldf ndf bak pst ost accdb mdb |
| System | System attribute; etl evtx dmp tmp log cache |
| Other | everything else |

Fallback `AssocGetPerceivedType` — in the Windows layer, cached per extension.

## ARC-11 Shell operations (Windows) — `IShellService`
All calls — on a dedicated STA thread with a message queue (`StaThread`).

| Operation | API |
|---|---|
| Open | `ShellExecuteExW`, default verb (ADR-018); warning for cloud files not downloaded (online-only) — in the ViewModel |
| Show in File Explorer | `SHParseDisplayName` → grouping by parent (`ExplorerSelection.Group`) → `SHOpenFolderAndSelectItems` per group; fallback `explorer.exe /select,` |
| Properties | `SHObjectProperties(hwnd, SHOP_FILEPATH, path, null)` — single object |
| Open Recycle Bin | `shell:RecycleBinFolder` |
| Native menu (P2) | `SHBindToParent` → `IShellFolder.GetUIObjectOf(IContextMenu)` → `TrackPopupMenuEx`; WndProc subclassing for `IContextMenu2/3` |

**Deletion pipeline (FR-ACT-06, ADR-013, ADR-017) — source of truth:**
0. **Command availability** (on selection change): for each object — `DeletionPolicy` (5.8) on the canonical path and Recycle Bin eligibility (step 3). At least one Block, "cannot go to Recycle Bin" or volume unavailable → "Delete" is disabled with a hint. Volume Recycle Bin info is cached for the duration of the scan.
1. **Policy again** before the operation: Block → do not delete, reason in the result.
2. **Existence:** open with `FILE_READ_ATTRIBUTES | FILE_FLAG_OPEN_REPARSE_POINT | FILE_FLAG_BACKUP_SEMANTICS` (cloud files too: attributes only) → compare FileId (for files — also size + LastWrite) with the model. Mismatch → do not delete, "object changed after scanning".
3. **Recycle Bin eligibility:** volume is local Fixed or Removable with NTFS/ReFS/exFAT/FAT32, `SHQueryRecycleBinW(root)` succeeds, full path < 260; network paths are ineligible.
4. **Operation:** `IFileOperation` (CLSID_FileOperation) on the STA thread; `SetOwnerWindow(hwnd)`; flags `FOFX_RECYCLEONDELETE | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI | FOF_WANTNUKEWARNING`. Do not use `FOFX_ADDUNDORECORD` until P3.
5. **Safeguard:** in `IFileOperationProgressSink.PreDeleteItem(dwFlags, item)`, no `TSF_DELETE_RECYCLE_IF_POSSIBLE` (0x80) → return `COPYENGINE_E_USER_CANCELLED`. This stops **the entire remainder** of the operation (ADR-013), so the operation is repeated without that object, and it goes to the result as "failed: Recycle Bin unavailable".
6. **Result** — per object from `PostDeleteItem(hrDelete, psiNewlyCreated)`, not from `PerformOperations`. Success — `SUCCEEDED(hrDelete)` (not `== S_OK`: a move returns `0x00270008`): `psiNewlyCreated != null` → in Recycle Bin; without it → destroyed — safeguard failure, Error log. Failure (in use — `0x80270027`, access denied) → "Could not delete" with the Windows text. User cancellation — via the sink between objects.

## ARC-12 Protected paths (Core) — `DeletionPolicy`
Pure function `Evaluate(canonicalPath, attributes, KnownPaths) → Allow | Warn(reason) | Block(reason, hint)`. Lists — FR-ACT-08. `KnownPaths` (Windows, profiles, Known Folders, app and data folders) — from the Windows layer (`SHGetKnownFolderPath`, `ProfileList` in the registry — read only). Canonicalization — `PathCanonicalizer` (Windows): `GetFinalPathNameByHandleW` + `GetLongPathNameW`, case, trailing characters.

## ARC-13 File Explorer integration (Windows) — `IExplorerIntegration`
Source of truth for registry keys; read and write only these. For each `<base>` of `Directory`, `Directory\Background`, `Drive`:
```
HKCU\Software\Classes\<base>\shell\FreeSpaceManager
    (Default)/MUIVerb = "Analyze disk usage" (in the UI language)
    Icon              = "<exe>,0"
    MultiSelectModel  = "Single"
    \command (Default) = "<exe>" "%V"
```
For a drive, `C:"` arrives → normalized (FR-SCAN-02). Registration/removal — from settings and CLI (FR-INT-01); on language change — re-registration.

## ARC-14 Settings and language
Settings — ADR-012, `src/FreeSpaceManager.Core/Settings/`. Language: `ApplicationLanguages.PrimaryLanguageOverride` is set **on every start before resources load** (not persisted in unpackaged); a change takes effect after restart.

## ARC-15 Logging and errors
Serilog → `%LOCALAPPDATA%\FreeSpaceManager\logs\fsm-{pid}-.log` (file per process, rolling by day and 5 MB, 10 files; at startup delete those older than 14 days). Level Information; full paths — Debug only. Global handlers `Application.UnhandledException`, `AppDomain.UnhandledException`, `TaskScheduler.UnobservedTaskException` → log + `ContentDialog`. Diagnostics: `FSM_UI_LAG_PROBE=1` — UI thread stall detector, `FSM_LOG_DEBUG=1` — Debug level.

## ARC-16 Internal sub-budgets
User-facing budgets — NFR-PERF-01..06. Targets: hit-test ≤ 0.1 ms; `CanvasCommandList` after focus change ≤ 16 ms; progress ≤ 10 times/s.

## ARC-17 Known limitations
- As admin, drag&drop from File Explorer and `StartDragAsync` do not work (UIPI); the old `Windows.Storage.Pickers` neither, hence only `Microsoft.Windows.Storage.Pickers`.
- Shell APIs are unreliable for paths ≥ 260 and names ending in a dot/space → deletion disabled (5.7 step 3), other actions show the reason on failure.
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
- `%V` in File Explorer menu keys is not documented on Learn **[not verified]**; in practice works for Directory, Directory\Background, Drive.
- `SHOpenFolderAndSelectItems` selects only within a single folder; `SHObjectProperties` — single object.
- Toolkit DataGrid not ported to 8.x, Labs DataTable — prerelease → `WinUI.TableView`.
