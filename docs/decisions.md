# Decisions (ADR)

> Why it is done this way. Each decision is a result: context → decision → consequences; history is in git. Statuses: Accepted / Needs verification / Superseded by ADR-NNN. A new decision gets a new number. Versions without patch numbers.

### ADR-001 WinUI 3 + Windows App SDK 2.x + .NET 10 LTS — Accepted
**Context:** owner requirement — WinUI 3. WinAppSDK 1.8 is out of servicing, 2.x is supported until 2027-04-29; .NET 10 is LTS until 2028-11-14.
**Decision:** WinAppSDK 2.x, `net10.0-windows10.0.26100.0`. Updates within 2.x need no ADR. Built with the .NET 11 SDK (ARC-01); the target stays .NET 10.

### ADR-002 Windows 11 only (22H2+) — Accepted
**Decision:** `TargetPlatformMinVersion=10.0.22621.0`. Newer APIs (`GetFileInformationByName`) — with an availability check and fallback.

### ADR-003 The folder build: unpackaged, self-contained — Accepted; a second, packaged build — ADR-020
**Decision:** folder publish with ReadyToRun (ARC-01). Single-file is not used (extraction slows the first start). Native AOT — a P2 experiment.
**Consequences:** the folder build has no package identity → no File Explorer menu item (ADR-020); the language follows Windows (ARC-14).

### ADR-004 Sunburst and Treemap — own implementation on Win2D — Accepted
**Context:** there are no ready-made WinUI sunburst/treemap libraries with the needed interactivity; XAML Path is slow; SkiaSharp renders on the CPU. Sunburst conveys depth better (in the Stasko et al., 2000 comparison, users preferred it to treemap — 51 vs 9 **[not verified]**), treemap uses area better.
**Decision:** layouts and hit-test — pure C# in Core; rendering — Win2D `CanvasControl`.

### ADR-005 File Explorer context menu via HKCU — Superseded by ADR-020
**Context:** the Win11 top-level menu requires `IExplorerCommand` + package identity.
**Decision (superseded, kept for the record):** P1 — classic `HKCU` keys, `MultiSelectModel=Single`, CLI for removal. P3 — optionally a sparse package.

### ADR-006 Scanner: Win32 in P1, MFT in P2 via a shared `IScanner` — Accepted
**Decision:** P1 — `GetFileInformationByHandleEx(FileIdExtdDirectoryInfo)` + a parallel queue (`FileSystemEnumerable` does not return AllocationSize and FileId). P2 — `MftScanner`. Do not copy code from GPL projects.

### ADR-007 Hard link accounting off by default — Accepted
**Context:** without accounting, `WinSxS` looks twice as large (19.1 instead of 10.6 GB). Measurement (`docs/perf.md`): accounting slows a `C:\` scan by 85% with ByName and by 286% with ByHandle — above the 30% threshold.
**Decision (owner, 2026-11-21):** off by default on all volumes; `WinSxS` shows a hint about the setting. When enabled — ByName (`HardLinkMethod.Auto`), ByHandle only if `GetFileInformationByName` is unavailable or the FS does not support the class. Attribution is deterministic (minimum path).

### ADR-008 P/Invoke and COM via CsWin32 — Accepted
**Decision:** all Win32/COM — via CsWin32 with COM source generators, no manual `ComImport`. Configuration in `FreeSpaceManager.Windows`: `CsWin32RunAsBuildTask=true`, `DisableRuntimeMarshalling`, `CsWin32PlatformTarget=x64` (otherwise structs with architecture-specific packing, e.g. `SHQUERYRBINFO`, are not generated; x64 and arm64 packing is the same); `NativeMethods.json`: `allowMarshaling: true`, `comInterop.useComSourceGenerators: true`, `preserveSigMethods: ["*"]`. Sink — `[GeneratedComClass] partial class`; CLSID — `FileOperation.CreateInstance<IFileOperation>()`.
**Consequences:** trimmed build — 0 warnings from our code and CsWin32; 35 IL2081 warnings from the Windows SDK projection — to be considered in the AOT experiment (P2).

### ADR-009 UI dependencies: CommunityToolkit.WinUI 8.2 — Accepted
**Decision:** SettingsControls and Sizers 8.2; they work on WinAppSDK 2.x + .NET 10 (spike S1). No table control: the Details lists are rows (UX-07; owner, 2026-12-07, which removed `WinUI.TableView`). No segmented control package: the switches are an own style over `RadioButton` (UX-01).
**Consequences:** for AOT (P2) — `[GeneratedBindableCustomProperty]` on types bound with `{Binding}`.

### ADR-010 Honest "freed" semantics — Accepted
**Decision:** after deletion to the Recycle Bin — "Moved X to the Recycle Bin — space will be freed after it is emptied" + "Open Recycle Bin"; what Windows deleted permanently (with the user's consent, ADR-017) is named separately: "Deleted permanently: Y". The model is updated immediately. Undoing a deletion and emptying the Recycle Bin from the app — P3.

### ADR-011 Testing: MSTest 4 on Microsoft.Testing.Platform — Accepted
**Decision:** MSTest 4 (MTP), coverage — `dotnet test --coverage` (`Microsoft.Testing.Extensions.CodeCoverage`), Core threshold ≥ 80% in the DoD of I1/I5/I6; summary — `tools/coverage-summary.ps1`. A smoke test in every test project (MTP returns code 8 with 0 tests). Tests requiring privileges (symlink) are `Inconclusive` without them; manual ones — `[TestCategory("Manual")]`. UI autotests — not in P1.

### ADR-012 Settings in JSON — Accepted
**Decision:** `%LOCALAPPDATA%\FreeSpaceManager\settings.json`, System.Text.Json source-gen, `SchemaVersion` (from 1), atomic write (temp + replace, 3 retries on `IOException`), corrupted file → `settings.json.bak` + defaults, last-writer-wins between processes.

### ADR-013 Deletion safety — Superseded by ADR-017
**Context:** if an object cannot be moved to the Recycle Bin, Windows deletes it permanently (with a prompt or silently, depending on flags).
**Decision (superseded, kept for the record):** multi-layer protection: (1) the "Delete" command is unavailable for objects not eligible for the Recycle Bin; (2) flags `FOF_SILENT | FOF_NOERRORUI | FOF_NOCONFIRMATION | FOF_WANTNUKEWARNING` + `FOFX_RECYCLEONDELETE`; (3) a safeguard in `PreDeleteItem`; (4) a "moved/destroyed" check in `PostDeleteItem`; (5) FileId verification. `Microsoft.VisualBasic.FileIO` and `SHFileOperation` are not used.
**Spike S2 facts** (volume C: NTFS with Recycle Bin, `%TEMP%` only):
1. No visible Windows windows appeared in any scenario (without `SetOwnerWindow`; with the app window — `checklists/deletion.md` item 10).
2. `PreDeleteItem.dwFlags`: to Recycle Bin — `0x282` (has `TSF_DELETE_RECYCLE_IF_POSSIBLE` = 0x80), permanent — `0x202`.
3. `PostDeleteItem`: move — `hrDelete=0x00270008` (`COPYENGINE_S_DONT_PROCESS_CHILDREN`, success) and `psiNewlyCreated` = a path in `$Recycle.Bin`; permanent — the same code, `psiNewlyCreated=null`. Success only via `SUCCEEDED`.
4. A veto in `PreDeleteItem` cancels **all subsequent objects** of the operation (already processed ones stay deleted); `PerformOperations` returns the veto code. `GetAnyOperationsAborted = TRUE` only for `COPYENGINE_E_USER_CANCELLED` (0x80270000) → use it and retry the operation without the object.
5. Locked file: `hrDelete=0x80270027` (`COPYENGINE_E_SHARING_VIOLATION_SRC`), no dialog, and `PerformOperations` = `S_OK` → the result comes only from `PostDeleteItem`.
6. On a network path (`\\localhost\C$`) `PreDeleteItem` is called without flag 0x80 (`0x202`) before the permanent deletion (S2 `--explorer`, ADR-017).

### ADR-014 Traversing reparse points and cloud folders — Accepted
**Context:** OneDrive directories are themselves reparse points with a cloud tag; enumerating a non-downloaded directory fetches the list of names but not the content.
**Decision:** skip only directories with name-surrogate tags (`IsReparseTagNameSurrogate`); traverse cloud directories; never open cloud files; no setting to skip not-downloaded cloud folders (owner, 2026-12-07). Table — ARC-06.

### ADR-015 Network volumes in MVP — Accepted
**Decision:** UNC and network drives in P1 (8 threads, "slow" mark, polling with a timeout). Deletion on them — as in File Explorer: there is no Recycle Bin, Windows asks "Delete permanently?" (ADR-017). The ban covers internet services and telemetry, not SMB to user-selected paths.

### ADR-016 Stable node references — Accepted
**Decision:** `NodeId` = (index, generation), `ModelVersion` for background readers, FR-MODEL-01 rules. Slots of deleted nodes are not reused until a full F5.

### ADR-017 Deletion as in File Explorer, Windows decides — Accepted (owner, 2026-12-04); confirmation amended by ADR-019
**Context:** the owner considered the intermediate "Deferred" list and the app's own "permanent" deletion unnecessary, and then decided that deletion works exactly as in File Explorer — on the condition that Windows really handles it (checked by spike S2 `--explorer`).
**Decision:** selected objects go to the Recycle Bin via `IFileOperation` with `FOFX_RECYCLEONDELETE | FOF_WANTNUKEWARNING` only. No own confirmation dialog, progress, error summary or list of protected paths: confirmation (by the user's Explorer setting), progress and cancel, "file in use" and "Delete permanently?" are Windows windows owned by the main window. System folders are protected by Windows permissions; the program runs without administrator rights. The app takes from Windows only the result: what went to the Recycle Bin, what was deleted permanently, what stayed — and updates the model.
**Spike S2 `--explorer` facts** (C: NTFS with Recycle Bin, `%TEMP%\FsmSpike-<GUID>` only, Windows windows answered via UI Automation):
1. The user's "Display delete confirmation" is off on the test PC (`SHGetSetSettings(SSF_NOCONFIRMRECYCLE)`); without `FOF_NOCONFIRMATION` Windows did not ask and moved the file to the Recycle Bin — it follows the setting itself. The setting turned on — manual check (`checklists/deletion.md` item 2).
2. Without `FOF_NOCONFIRMATION`, a network path (`\\localhost\C$\…`, no Recycle Bin) → Windows asks "Are you sure you want to permanently delete this file?"; "No" → the file stays, no `PostDeleteItem`, `PerformOperations = 0x80270000`. **With** `FOF_NOCONFIRMATION` (+ `FOF_WANTNUKEWARNING`) the file was destroyed silently — so `FOF_NOCONFIRMATION` is never set.
3. A path of 392 characters went to the Recycle Bin (Windows used 8.3 names; the shell item path came back in 8.3 form) — the result is matched by `IShellItem::Compare`, not by path strings.
4. Locked file: the Windows "File In Use" window (Try Again / Skip / Cancel); "Skip" → the other file went to the Recycle Bin. `PostDeleteItem` for the skipped file came twice with **success** codes and no new item: `0x0027000B` (pending), then `0x00270005` (user ignored). Only `S_OK` and `0x00270008` mean the object is gone; after the operation existence is checked on disk (attributes only), and an object still on disk is never counted as deleted.
5. "Cancel" in the Windows progress window (400 files): `PerformOperations = 0x800704C7`, `GetAnyOperationsAborted = FALSE`; `PostDeleteItem` reported exactly the 271 files that were gone.
**Consequences:** FR-ACT-05/07/08/13 are excluded, Shift+Del is not assigned; I3.3 and I3.4 are excluded; the app's own permanent deletion — only via a new ADR.

### ADR-018 "Open" — as in File Explorer — Accepted (owner, 2026-12-04)
**Decision:** "Open" hands the object to Windows (`ShellExecuteExW`, default verb), like a double-click in File Explorer; no own prompts for programs, scripts and shortcuts (UAC, "Open with", SmartScreen are shown by Windows). Exception — a cloud file not downloaded (online-only): warning "The file will be downloaded from the cloud (size)", default "Cancel".
**Consequences:** Enter or a double-click on a program launches it. NFR-SAFE-01 is not violated: the app itself does not open the file.

### ADR-019 The app confirms a deletion when Windows does not — Accepted (owner, 2026-12-05)
**Context:** with "Display delete confirmation dialog" off, an object goes to the Recycle Bin without any question; a mistaken target (the whole Downloads folder) was stopped only by a Windows error.
**Decision:** before each deletion the app reads the setting (`SHGetSetSettings(SSF_NOCONFIRMRECYCLE)`, read only). On — Windows asks, the app does not. Off or unreadable — the app asks (default "Cancel"). `IFileOperation` flags are unchanged (ADR-017); everything else in ADR-017 stands.
**Consequences:** one confirmation, never two for moving to the Recycle Bin. Where Windows asks "Delete permanently?" regardless of the setting, it follows the app's question: accepted, it is a different and graver question; so the app's dialog does not promise the Recycle Bin.

### ADR-020 Two builds: the folder and the Microsoft Store — Accepted (owner, 2026-12-09)
**Context:** the classic `HKCU` item (ADR-005) sits under "Show more options" in Windows 11. The top-level menu needs package identity, and the app is to be published in the Microsoft Store, which requires MSIX.
**Decision:** one code base, two builds. The folder build (ADR-003) stays the main one, with no File Explorer item. The Store build is the same app packaged as MSIX; it adds the item "Analyze disk usage" to the top-level menu through an `IExplorerCommand` component declared in the package manifest (ARC-13). Neither build writes to the registry; the CLI switches `--register-shell` / `--unregister-shell` and the settings toggle are dropped. The Store signs the package; no own certificate.
**Consequences:** ADR-005 superseded; FR-INT-04 merged into FR-INT-02 and moved from P3 to stage I6.
**Spike 1 (I6.4, 2026-12-09; Windows 11 build 26300, Debug package registered loose with Developer Mode, `-p:FsmStoreBuild=true`):** the packaged build, self-contained, with `runFullTrust`, starts and works. (1) Settings and logs: `%LOCALAPPDATA%\FreeSpaceManager` was not redirected — `settings.json` and `fsm-*.log` were written there and nothing appeared in the package's own `LocalCache\Local`; the Store build shares the folder with the folder build. (2) Disk access: a scan of `C:\Windows` gave the same result as the folder build (189,226 files, 49,810 folders, 51 errors). (3) A path passed as the activation argument arrives through `Environment.GetCommandLineArgs` and starts the scan. (4) First start after registering took 20 s, the next 1.4 s (Debug, no ReadyToRun; not a cold-start measurement, NFR-PERF-03). The package family name equals the one Partner Center shows.
**Spike 2 (I6.4, 2026-12-09, same setup):** the item works. The command is an out-of-process COM server: the app's own exe started with `-ExplorerCommandServer` (declared in the manifest as `com:ExeServer`), so no managed code runs inside File Explorer and no second exe is packaged. It answers `GetTitle` (UI language), `GetIcon` (the exe's icon), `GetState` (hidden for more than one selected item) and `Invoke`, which starts the packaged app through `IApplicationActivationManager` with the path as the argument; it exits after a minute without use. Checked through COM and by the owner in File Explorer: the item appears in the top-level menu of a folder and of a folder's background and starts the analysis, with the app icon. **A drive does not get the item**: the manifest schema allows only `Directory`, `Directory\Background`, `*` and file extensions (no `Drive`), and `Directory` did not cover a drive in the owner's check. Hiding for several selected items, a path with spaces and non-Latin letters, and the folder build without the item were confirmed by the owner in File Explorer.
**Still to verify, the owner's submission** **[not verified]**: that a Store-installed (signed) package keeps the AppData behavior of spike 1; the UI language in the package; that the Store accepts `runFullTrust`.
