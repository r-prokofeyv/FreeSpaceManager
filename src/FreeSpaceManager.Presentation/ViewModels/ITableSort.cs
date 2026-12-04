using System.ComponentModel;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>
/// A table sorted by its view model (UX-07: "Large files", "Extensions"): header click → <see cref="SortBy"/> with the column
/// <c>Tag</c>; the column whose <c>Tag</c> equals <see cref="SortKey"/> shows the direction. Raises <c>PropertyChanged</c> for
/// <c>SortColumn</c>, <c>SortDescending</c> and <c>Items</c>.
/// </summary>
public interface ITableSort : INotifyPropertyChanged
{
    /// <summary>Name of the sort column (the column <c>Tag</c>).</summary>
    string SortKey { get; }

    bool SortDescending { get; }

    /// <summary>Header click; an unknown tag is ignored.</summary>
    void SortBy(string tag);
}
