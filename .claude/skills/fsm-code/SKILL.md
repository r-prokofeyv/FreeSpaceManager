---
name: fsm-code
description: FreeSpaceManager code rules — C#, XAML, tests, build, commits. Use before any edit to files in src/, tests/, tools/ and spikes/.
---

# FreeSpaceManager code

Safety prohibitions are in AGENTS.md and always apply; not repeated here.

## Before editing
- Read your plan item (`docs/plan.md`, heading `#### I3.2 …`) and only the sections from its "Where to look".
- Layers and dependencies — ARC-03, style and concurrency — ARC-04 (`docs/architecture.md`).

## Rules
- Nullable, warnings = errors, `.editorconfig`. Analyzers: .NET `10.0-all` + SonarAnalyzer in all `src` projects; `latest-recommended` and no SonarAnalyzer elsewhere. A suppression states its reason.
- MVVM on CommunityToolkit.Mvvm, `x:Bind`; code-behind only for chart rendering, layout, pointer events and UI Automation.
- Core and Presentation (`net10.0`) — no Windows/WinUI; Win32/COM only in `FreeSpaceManager.Windows` via CsWin32 (ADR-008).
- Async all the way, `CancellationToken` everywhere, no `.Result`/`.Wait()` on the UI thread; UI access via `DispatcherQueue` (`IUiDispatcher` in Presentation).
- Node references — only `NodeId`; background computations check `ModelVersion` (ADR-016).
- UI strings — only in `Strings/<language>/Resources.resw`, every key in all five languages (NFR-L10N-01). Package versions — only in `Directory.Packages.props`.
- Full user paths in the log — only at Debug level (NFR-LOG-01).
- Comments in English. In comments, reference document keys: `FR-ACT-06`, `ARC-11`, `UX-09`, `ADR-017`.

## Tests
- MSTest on MTP. Requirement ID — `[TestProperty("Requirement", "FR-ACT-06")]`; manual — `[TestCategory("Manual")]`; tests needing privileges — `Inconclusive` without them.
- New Core and ViewModel logic comes with tests; ViewModels — on service fakes (`tests/FreeSpaceManager.Presentation.Tests`).
- Integration (Windows) — only in `%TEMP%\FsmTest-<GUID>`, clean up after yourself, retry up to 2 s (Defender holds fresh files).

## Cycle
Task → build → tests → commit. Message: `I3.2: FR-ACT-06 recycle bin pipeline`.
```
dotnet build FreeSpaceManager.slnx -c Debug
dotnet test FreeSpaceManager.slnx
# coverage (Core ≥ 80%): delete TestResults, then
dotnet test --solution FreeSpaceManager.slnx --coverage --coverage-output-format cobertura
powershell -File tools/coverage-summary.ps1 [-Package FreeSpaceManager.Presentation]
dotnet run --project tools/ScanBench -c Release -- <command>   # no args — help; docs/perf.md
dotnet publish src/FreeSpaceManager.App -c Release -r win-x64
```

## Done when
- 0 warnings, all tests green, Core coverage ≥ 80%.
- New UI strings exist in all five `.resw` files.
- If the UI changed: UI thread stalls ≤ 50 ms (`FSM_UI_LAG_PROBE=1`, method — `docs/perf.md` "UI thread").
- Behavior diverged from a document — fix the document per AGENTS.md rules or ask the owner.
