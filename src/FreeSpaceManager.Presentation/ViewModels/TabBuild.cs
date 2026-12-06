using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>
/// Background build of a view of the focus (details tabs "Large files", "Types", "Extensions", FR-LIST-02…04; the chart,
/// FR-VIZ-01). Computed only while the view is shown — a hidden one is marked stale and rebuilt when shown. A new request cancels the previous build; a result
/// is applied only if no newer request was made and the model version did not change (FR-MODEL-01). UI thread only.
/// </summary>
/// <typeparam name="TResult">What one build produces.</typeparam>
/// <param name="tree">The tab's current tree (the scan tree, or the placeholder after detaching).</param>
/// <param name="start">
/// Runs on the UI thread: captures what the build needs (filters and the like) and returns the work run in the background.
/// </param>
/// <param name="apply">Shows a current result.</param>
/// <param name="clear">Shows nothing: the focus is not in the tree.</param>
/// <param name="setLoading">The tab's busy indicator.</param>
/// <param name="active">Shown from the start (the chart is always shown).</param>
internal sealed class TabBuild<TResult>(
    Func<FileTree> tree,
    Func<FileTree, NodeId, Func<CancellationToken, TResult>> start,
    Action<TResult> apply,
    Action clear,
    Action<bool> setLoading,
    bool active = false)
{
    private readonly Func<FileTree> _tree = tree;
    private readonly Func<FileTree, NodeId, Func<CancellationToken, TResult>> _start = start;
    private readonly Action<TResult> _apply = apply;
    private readonly Action _clear = clear;
    private readonly Action<bool> _setLoading = setLoading;
    private int _request;
    private bool _stale;
    private Action? _cancelBuild;
    private Task _builds = Task.CompletedTask;


    public NodeId Focus { get; private set; } = NodeId.None;

    /// <summary>The tab is shown: only then the result is computed.</summary>
    public bool IsActive { get; private set; } = active;

    /// <summary>Last build (for tests and diagnostics).</summary>
    public Task LastLoad { get; private set; } = Task.CompletedTask;

    /// <summary>Shows <paramref name="focus"/>: now if the tab is shown, otherwise when it is shown.</summary>
    public Task LoadAsync(NodeId focus)
    {
        Focus = focus;
        if (!IsActive)
        {
            _stale = true;
            CancelBuild();
            return Task.CompletedTask;
        }

        return LastLoad = RefreshAsync();
    }

    /// <summary>Rebuilds for the current focus with the current settings (a filter changed).</summary>
    public Task ReloadAsync() => LoadAsync(Focus);

    /// <summary>The tab was shown or hidden.</summary>
    public Task SetActiveAsync(bool active)
    {
        IsActive = active;
        if (active && _stale)
        {
            return LastLoad = RefreshAsync();
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Completes when no background build reads the tree (ARC-04, single writer: the model is changed only after that).
    /// Superseded and cancelled builds are awaited too.
    /// </summary>
    public Task IdleAsync() => _builds;

    /// <summary>Pending builds are cancelled and their results ignored; the owner releases its rows and tree.</summary>
    public void Detach()
    {
        _request++;
        CancelBuild();
        Focus = NodeId.None;
        _setLoading(false);
    }

    private async Task RefreshAsync()
    {
        _stale = false;
        int request = ++_request;
        CancelBuild();
        var current = _tree();
        var focus = Focus;
        long version = current.ModelVersion;
        if (!current.IsValid(focus))
        {
            _clear();
            return;
        }

        // The token source is owned by this call; others reach it only through the cancel delegate.
        var cancel = new CancellationTokenSource();
        Action cancelBuild = cancel.Cancel;
        _cancelBuild = cancelBuild;
        var work = _start(current, focus);
        var build = Task.Run(() => work(cancel.Token), cancel.Token);
        // Readers are awaited, not their outcome: a cancelled build must not fail IdleAsync.
        var settled = build.ContinueWith(static _ => { }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        _builds = _builds.IsCompleted ? settled : Task.WhenAll(_builds, settled);
        _setLoading(true);
        TResult result = default!;
        bool built = false;
        try
        {
            result = await build;
            built = true;
        }
        catch (OperationCanceledException)
        {
            // Superseded or detached: nothing to show.
        }
        finally
        {
            if (request == _request)
            {
                _setLoading(false);
            }

            if (_cancelBuild == cancelBuild)
            {
                _cancelBuild = null;
            }

            cancel.Dispose();
        }

        if (built && request == _request && version == _tree().ModelVersion)
        {
            _apply(result);
        }
    }

    private void CancelBuild()
    {
        _cancelBuild?.Invoke();
        _cancelBuild = null;
    }
}
