using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>
/// <see cref="ObservableCollection{T}"/> with batch insert/remove. WinUI accepts only single-item changes,
/// so large batches (≥ <see cref="ResetThreshold"/>) are published as one <c>Reset</c>, small ones — item by item.
/// Needed for the tree: expanding a folder with tens of thousands of subfolders (WinSxS) must not block the UI (NFR-PERF-04).
/// </summary>
public sealed class RangeObservableCollection<T> : ObservableCollection<T>
{
    public const int ResetThreshold = 64;

    public void InsertRange(int index, IReadOnlyList<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (items.Count < ResetThreshold)
        {
            for (int i = 0; i < items.Count; i++)
            {
                Insert(index + i, items[i]);
            }

            return;
        }

        CheckReentrancy();
        if (Items is List<T> list)
        {
            list.InsertRange(index, items);
        }
        else
        {
            for (int i = 0; i < items.Count; i++)
            {
                Items.Insert(index + i, items[i]);
            }
        }

        RaiseReset();
    }

    public void RemoveRange(int index, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (count < ResetThreshold)
        {
            for (int i = 0; i < count; i++)
            {
                RemoveAt(index);
            }

            return;
        }

        CheckReentrancy();
        if (Items is List<T> list)
        {
            list.RemoveRange(index, count);
        }
        else
        {
            for (int i = 0; i < count; i++)
            {
                Items.RemoveAt(index);
            }
        }

        RaiseReset();
    }

    /// <summary>Replaces the contents with a single <c>Reset</c>.</summary>
    public void ReplaceAll(IEnumerable<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        CheckReentrancy();
        Items.Clear();
        foreach (var item in items)
        {
            Items.Add(item);
        }

        RaiseReset();
    }

    private void RaiseReset()
    {
        OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }
}
