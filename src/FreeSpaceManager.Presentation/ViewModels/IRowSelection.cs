namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>
/// A result list that takes the user selection as index ranges of its shown rows ("Contents", "Large files"):
/// the list behavior in App passes <c>ListViewBase.SelectedRanges</c> without enumerating items through WinRT (NFR-PERF-04).
/// </summary>
public interface IRowSelection
{
    void SetSelectedRanges(IEnumerable<(int First, int Last)> ranges);
}
