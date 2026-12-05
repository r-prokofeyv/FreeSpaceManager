# Code Review

## Architecture Review

### Review Status

- Status: Complete
- Reviewed revision: `f248aacdeb122ff68dd5e407598b9a93f94c3fee`
- Analysis limitations: Static repository and documentation review; no application execution, shell-operation UI, or real-volume disconnection was performed.
- Next review target: None for the current architecture scope.

### Architecture Overview

The application is split into four main projects:

- `FreeSpaceManager.Core` owns the platform-neutral tree model, layouts, categories, settings, contracts, and shell/deletion result types.
- `FreeSpaceManager.Windows` implements Win32/CsWin32 scanning, volume probing, shell operations, and platform categories.
- `FreeSpaceManager.Presentation` owns UI-independent view models and orchestration through interfaces in Core.
- `FreeSpaceManager.App` is the WinUI composition root and adapts the platform, UI thread, dialogs, clipboard, logging, and window services.

The compile-time dependency direction matches the documented architecture:
`App -> Presentation -> Core` and `App -> Windows -> Core`. The Windows implementation is kept below Core contracts, and WinUI/XAML dependencies remain in `App`.

Representative workflow: `MainViewModel.ScanPathAsync` invokes `IScanner`, receives a `FileTree`, creates `ResultsViewModel`, and starts background list builders. File actions flow from `SelectionActionsViewModel` through `FileActionServices.IShellService` to `ShellService`; deletion reports return through Core deletion types and are applied back to `FileTree`.

### Findings

### ARCH-001 — Deletion performs separate tree mutations instead of one batch

- **Type:** Confirmed Problem
- **Severity:** Medium
- **Confidence:** High
- **Location:** `src/FreeSpaceManager.Presentation/ViewModels/ResultsViewModel.cs:329-332`; `src/FreeSpaceManager.Core/Model/FileTree.Mutations.cs:45-138`

**Evidence**

`ResultsViewModel.ApplyDeletionAsync` applies recycled, destroyed, and vanished objects in three separate calls:

```csharp
var recycledRemoval = tree.RemoveSubtrees(recycled);
var destroyedRemoval = tree.RemoveSubtrees(destroyed);
tree.RemoveSubtrees(vanished);
```

The Core API is explicitly a batch mutation:

```csharp
/// Removes several subtrees at once (deletion, FR-ACT-09): nodes nested in other removed nodes and already invalid
/// ids are skipped; ancestor aggregates are reduced, hard link groups are re-attributed, children of every changed
/// folder are re-sorted, the model version grows once.
public RemovalResult RemoveSubtrees(IReadOnlyList<NodeId> ids)
```

**Related Context**

Each call to `RemoveSubtrees` bumps `ModelVersion` and re-sorts changed folders:

```csharp
ReattributeGroups(affected, changed);
// ...
foreach (int folder in changed)
{
    SortNode(folder, SortMode, ref buffer);
}

BumpVersion();
```

The architecture document also presents `RemoveSubtrees(ids)` as the batch mutation mechanism and requires one model version increment per mutation batch (`docs/architecture.md`, `ARC-04` and `ARC-05`).

**Problem**

A mixed deletion batch is split into several mutations. This produces multiple model versions, repeated aggregate re-attribution, and repeated sorting for the same logical operation.

**Impact**

The current implementation can consume more UI-thread and background-synchronization work than necessary and can create unnecessary intermediate model states. It also makes the implementation diverge from the Core batch contract, increasing the chance that future mutation and hard-link behavior is implemented inconsistently.

**Recommendation**

Combine all deleted node IDs into one `RemoveSubtrees` call. Preserve separate counts and allocated-byte totals for the deletion message by tracking each outcome list before the batch, or add outcome-aware accounting to a Core batch result if the existing return shape proves insufficient. Re-scan the affected branches after the one mutation instead of mutating the model three times.


### ARCH-002 — Flag mutations do not advance `ModelVersion`

- **Type:** Confirmed Problem
- **Severity:** Low
- **Confidence:** High
- **Location:** `src/FreeSpaceManager.Core/Model/FileTree.cs:88-115`

**Evidence**

`BumpVersion` is invoked by completed scan finalization and structural mutations, but not by `AddFlags` or `RemoveFlags`:

```csharp
public void AddFlags(NodeId id, NodeTraits flags)
{
    int index = Resolve(id);
    _nodes[index].Flags |= flags & ~NodeTraits.Removed;
}

public void RemoveFlags(NodeId id, NodeTraits flags)
{
    int index = Resolve(id);
    _nodes[index].Flags &= ~(flags & ~NodeTraits.Removed);
}

private void BumpVersion() => Interlocked.Increment(ref _modelVersion);
```

`ModelVersion` is documented as growing on every mutation:

```csharp
/// Every mutation after <see cref="Complete"/> increments <see cref="ModelVersion"/> (FR-MODEL-01).
```

**Related Context**

`AddFlags` is used to mark an existing deletion target as incomplete:

```csharp
foreach (var id in incomplete)
{
    tree.AddFlags(id, NodeTraits.Incomplete);
}
```

It is then followed by `Refresh`, which immediately starts new list builds. The scanner's `RemoveFlags` call occurs while the tree is being built and before `Complete`, so it does not demonstrate a need for versioning at that point.

**Problem**

The public mutation helpers can change observable node traits without changing `ModelVersion`, contrary to `FileTree`'s invariant and to the repository's background-read discard mechanism.

**Impact**

Deletion's current flow limits the immediate race because it first awaits existing readers and explicitly refreshes affected views. The same invariant is not enforced for any later caller that mutates flags, however: a reader may retain or publish a result captured before the trait change and compare against an unchanged model version.

**Recommendation**

Make `AddFlags` and `RemoveFlags` advance `ModelVersion` only when the effective flag mask changes. This is a small consistency fix that preserves the existing deletion refresh behavior while making the model invariant reliable for future mutations.

### Architectural Decisions Worth Preserving

- The platform-neutral Core project does not reference WinUI or Windows SDK types, and the Presentation project consumes Core interfaces instead of WinUI types. This is an evidence-supported separation that improves testability and portability within the documented Windows-only application.
- Shell operations are isolated behind `IShellService` and executed on a dedicated STA thread with owner-window integration. This directly supports the Windows shell behavior described in `ADR-017` and `ADR-018`.
- `FileTree` uses stable `(index, generation)` node IDs and slots are not reused until a full rescan. This provides a concrete mechanism for invalidating stale selection and action targets.
- Background list builders capture `ModelVersion` and are discarded or awaited before structural mutation. The implementation provides meaningful protection against stale publications and concurrent tree readers.
- Volume availability is centrally represented by `VolumeWatch` and is checked before and after shell actions, preserving sticky unavailable state until a rescan.

### Review Coverage

Inspected:

- Solution/project structure and project references.
- Architecture, requirements keys, decision records, and current progress/plan context relevant to the completed implementation.
- App composition root and entry point.
- Core tree model, mutation/flag APIs, shell contracts, scanner contracts, volume contracts, and deletion report classification.
- Windows shell implementation and STA/file-operation implementation.
- Presentation result, deletion, background-build, volume-watch, and action workflows.
- Core, Presentation, and Windows project test project structure and package wiring at project level.

Applicable checks performed:

- Component organization and responsibilities.
- Compile-time dependency direction and project fan-out.
- Runtime DI composition and ownership.
- Separation between Core, Presentation, Windows, and App.
- Shared contracts and shell boundaries.
- Model mutation and background-reader coordination.
- Major scan and deletion workflows.

Excluded or not fully exercised:

- Runtime WinUI/XAML behavior and real COM shell dialogs.
- Real-device, USB disconnect, network-share, and Recycle Bin behavior.
- Sunburst and treemap implementation because those components are not present in the reviewed revision.
- Security and test-quality concerns, as outside this architecture-review scope.

### Conclusion

The architecture is structurally consistent: dependency direction is clean, platform integration is isolated, and the tree model, presentation, and shell boundaries match the documented design. The most significant remaining concern is not a broad redesign need, but consistency of mutation ownership: deletion currently bypasses the documented batch mutation shape, and flag mutations do not fully implement the model-version invalidation contract. Both are localized improvements with identifiable maintenance and concurrency benefits.

## Design Review

### Review Status

- Status: Complete
- Reviewed revision: `5a4f1eb`
- Analysis limitations: Static repository and documentation review; no application execution, shell-operation UI, real-volume disconnection, or mutation testing was performed. Test implementations were used only as contract evidence, not as review subjects.
- Next review target: None for the currently implemented object-design scope.

### Design Overview

The implemented design is organized around a compact `FileTree`, presentation view models that own one results-screen workflow or list workflow, platform implementations behind Core interfaces, and a WinUI composition root. Stable `NodeId` references combine an index and generation so UI state can detect removed nodes. `FileTree` is the ownership boundary for node state and structural changes, with presentation readers checking `ModelVersion` before publishing background results. The shell, volume, scanner, UI dispatch, dialogs, clipboard, and logging dependencies are represented by narrow service contracts or small records.

### Findings

#### DSG-001 — Deletion bypasses the model's batch mutation contract

- **Principle:** SRP / OCP / object-level mutation consistency
- **Type:** Confirmed Problem
- **Severity:** Medium
- **Confidence:** High
- **Location:** `src/FreeSpaceManager.Presentation/ViewModels/ResultsViewModel.cs:329-332`; `src/FreeSpaceManager.Core/Model/FileTree.Mutations.cs:73-138`

**Evidence**

The presentation layer splits one logical deletion outcome batch into three structural mutations:

```csharp
var recycledRemoval = tree.RemoveSubtrees(recycled);
var destroyedRemoval = tree.RemoveSubtrees(destroyed);
tree.RemoveSubtrees(vanished);
```

`RemoveSubtrees` is explicitly designed as a batch operation:

```csharp
/// Removes several subtrees at once (deletion, FR-ACT-09): nodes nested in other removed nodes and already invalid
/// ids are skipped; ancestor aggregates are reduced, hard link groups are re-attributed, children of every changed
/// folder are re-sorted, the model version grows once.
public RemovalResult RemoveSubtrees(IReadOnlyList<NodeId> ids)
```

The implementation performs the affected-branch and sorting work per call and increments the model version once per call:

```csharp
foreach (int folder in changed)
{
    SortNode(folder, SortMode, ref buffer);
}

BumpVersion();
```

**Related Context**

The batch API is documented in `docs/architecture.md` (`ARC-05`) and has direct tests in `tests/FreeSpaceManager.Core.Tests/Model/RemoveSubtreesTests.cs` proving nested and already-invalid IDs are handled in one operation. Presentation background readers capture `ModelVersion` and must wait or discard stale results before a mutation.

**Problem**

The caller separates outcomes that share the same model-transition need. This makes the model transition depend on the presentation layer's grouping and repeats work that the Core batch API already owns. It can also leave separate intermediate states for a single shell operation and requires three version transitions instead of one.

**Impact**

A deletion containing recycled, destroyed, and vanished items performs repeated aggregate re-attribution, changed-folder sorting, and model-version publication. This increases UI/background coordination work and creates a maintenance path where hard-link or subtree behavior could diverge between the batch API and the presentation workflow.

**Recommendation**

Consolidate all removed NodeIds into one `RemoveSubtrees` call while preserving separate recycled/destroyed byte and count accounting in `DeletionSummary`. The Core batch result can expose only aggregate accounting, or the presentation layer can retain the outcome lists and calculate message counts before one model mutation.

**Missing Evidence**

Measured UI-lag or sorting-cost data for a mixed deletion batch was not collected in this static review.

#### DSG-002 — Flag mutation methods bypass the model invalidation invariant

- **Principle:** Encapsulation / object invariants / DIP
- **Type:** Confirmed Problem
- **Severity:** Medium
- **Confidence:** High
- **Location:** `src/FreeSpaceManager.Core/Model/FileTree.cs:81-105`; `src/FreeSpaceManager.Core/Model/FileTree.cs:49-50,194`

**Evidence**

Both public mutation methods change observable node flags directly:

```csharp
public void AddFlags(NodeId id, NodeTraits flags)
{
    int index = Resolve(id);
    _nodes[index].Flags |= flags & ~NodeTraits.Removed;
}

public void RemoveFlags(NodeId id, NodeTraits flags)
{
    int index = Resolve(id);
    _nodes[index].Flags &= ~(flags & ~NodeTraits.Removed);
}
```

Neither method advances `ModelVersion`, while every structural mutation and the Core contract refer to versioning:

```csharp
/// Every mutation after <see cref="Complete"/> increments <see cref="ModelVersion"/> (FR-MODEL-01).
public long ModelVersion => Volatile.Read(ref _modelVersion);

private void BumpVersion() => Interlocked.Increment(ref _modelVersion);
```

**Related Context**

`AddFlags` is used to mark a partially deleted folder incomplete in `ResultsViewModel.ApplyDeletionAsync`. `RemoveFlags` is used while building a scanned tree. The Core test suite verifies flag state but does not verify version invalidation for `AddFlags` or `RemoveFlags`.

**Problem**

The public mutation contract violates `FileTree`'s invariant that observable mutations advance `ModelVersion`. A caller can change flags that affect displayed hints and deletion semantics without invalidating background work captured at the previous version.

**Impact**

A background list or layout may publish a result based on node traits even after a flag-only mutation if no structural mutation follows. The deletion flow currently refreshes affected views and often benefits from an adjacent structural mutation, but the invariant is not reliable for future or independent flag mutations.

**Recommendation**

Make `AddFlags` and `RemoveFlags` increment `ModelVersion` only when the effective flags actually change. Keep `RemoveFlags` in scan-building behavior unchanged, but enforce the same post-mutation contract for both public mutators and add a version assertion to their tests.

### Design Decisions Worth Preserving

- `NodeId` combines a slot index and generation, and deleted slots are not reused; this gives UI and background work a concrete stale-reference mechanism (`docs/decisions.md`, `ADR-016`).
- `FileTree` is a compact, platform-neutral model, while Windows-specific scanner and shell behavior remain behind Core interfaces; this is a meaningful encapsulation boundary for testability.
- Presentation background readers capture `ModelVersion`, cancel or settle superseded work, and discard stale publications; this is a consistent mechanism for protecting model/reader coordination.
- `VolumeWatch` owns one availability state and joins concurrent probes instead of exposing probe lifecycle to each action or menu command.
- Shell operations run on a dedicated STA thread, and deletion flags are passed through without UI-suppression flags; this preserves Windows confirmation and error behavior.

### Review Coverage

Inspected:

- Solution and project structure, compile-time project dependencies, and DI composition.
- `docs/plan.md`, relevant architecture/requirements/decision documents.
- Core `FileTree`, `NodeId`, `NodeData`, mutation and query contracts, shell/deletion types, scan contracts, and volume contracts.
- Presentation `MainViewModel`, `ResultsViewModel`, `SelectionActionsViewModel`, `VolumeWatch`, list view models, and folder-tree view model.
- Windows shell implementation and deletion report implementation.
- Core and Presentation tests for mutation, stale-result, and deletion behavior.

Applicable checks performed:

- Encapsulation and object invariants.
- SRP and responsibility boundaries.
- OCP variation and mutation consistency.
- LSP and interface substitutability where implementations were present.
- ISP and consumer/implementation coupling.
- DIP at object and platform boundaries.
- DRY and repeated background-reader patterns.
- KISS/YAGNI of existing abstractions.
- Object coupling and cohesion in the major workflows.

Remaining/unreviewed:

- WinUI rendering and future sunburst/layout objects are not implemented in this revision.
- Subtree rescan and full rescan history behavior are outside the present implementation surface and were not exhaustively reviewed.
- Runtime shell dialogs and real-volume behavior were not exercised.
- Security, test implementation quality, formatting, and algorithmic complexity are excluded by the design-review scope.

### Conclusion

The model and presentation boundaries provide strong ownership and stale-result protection. The validated concerns are localized consistency defects: deletion should use the Core batch mutation as one transition, and flag mutators should maintain `ModelVersion` alongside structural mutations. Neither finding requires a broad redesign; both are practical hardening improvements to the existing model contract.
