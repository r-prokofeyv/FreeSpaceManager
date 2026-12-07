using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>One choice of the "from N MB" menu of "Files" (FR-LIST-02, UX-07).</summary>
public sealed partial class SizePresetViewModel : ObservableObject
{
    private readonly Action<double> _choose;

    internal SizePresetViewModel(double megabytes, string label, Action<double> choose)
    {
        Megabytes = megabytes;
        Label = label;
        _choose = choose;
    }

    /// <summary>Minimum size in units of the UI; 0 — any size.</summary>
    public double Megabytes { get; }

    public string Label { get; }

    [ObservableProperty]
    public partial bool IsSelected { get; internal set; }

    [RelayCommand]
    public void Choose() => _choose(Megabytes);

    /// <summary>Element name for UI Automation and Narrator (NFR-A11Y-01).</summary>
    public override string ToString() => Label;
}
