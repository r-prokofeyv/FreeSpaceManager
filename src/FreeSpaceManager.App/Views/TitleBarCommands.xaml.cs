using FreeSpaceManager.App.Services;
using FreeSpaceManager.Presentation.ViewModels;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace FreeSpaceManager.App.Views;

/// <summary>
/// Content of the title bar (UX-02): navigation and commands. Code-behind is only layout (what goes into "⋯") and the tree
/// button, whose pane belongs to <see cref="ResultsView"/>; the commands are bindings to <see cref="MainViewModel"/>.
/// </summary>
public sealed partial class TitleBarCommands : UserControl
{
    private const double NavigationWidth = 124; // the tree button and the Disks | Analysis switch
    private const double ButtonWidth = 38; // 36 + spacing
    private const double SeparatorWidth = 15; // 1 + margins + spacing

    public TitleBarCommands()
    {
        InitializeComponent();
        ShowTreeState(visible: true);
    }

    /// <summary>The tree button was pressed.</summary>
    public event EventHandler? ToggleTreeRequested;

    /// <summary>Set once from the main window before loading.</summary>
    public MainViewModel Main { get; set; } = null!;

    /// <summary>The tree button says what it will do.</summary>
    public void ShowTreeState(bool visible)
    {
        string name = Strings.Get(visible ? "Tree_Hide" : "Tree_Show");
        AutomationProperties.SetName(TreeToggleButton, name);
        ToolTipService.SetToolTip(TreeToggleButton, name);
    }

    /// <summary>
    /// A fixed rule by width (UX-02, narrow window): commands that do not fit in <paramref name="width"/> go into "⋯",
    /// Properties first and To Recycle Bin last. Counted for "Analysis", the screen with all of them.
    /// </summary>
    /// <param name="width">Room for the navigation group and the commands, DIP.</param>
    public void Fit(double width)
    {
        (FrameworkElement Button, FrameworkElement Item)[] byOverflowOrder =
        [
            (PropertiesButton, PropertiesItem),
            (CopyPathButton, CopyPathItem),
            (ShowInExplorerButton, ShowInExplorerItem),
            (OpenButton, OpenItem),
            (RescanButton, RescanItem),
            (BrowseButton, BrowseItem),
            (DeleteWrapper, DeleteItem),
        ];

        double room = width - NavigationWidth - (3 * SeparatorWidth);
        int fit = (int)Math.Max(0, Math.Floor(room / ButtonWidth));
        int hidden = fit >= byOverflowOrder.Length ? 0 : byOverflowOrder.Length - Math.Max(0, fit - 1); // "⋯" takes a place
        for (int i = 0; i < byOverflowOrder.Length; i++)
        {
            byOverflowOrder[i].Button.Visibility = i < hidden ? Visibility.Collapsed : Visibility.Visible;
            byOverflowOrder[i].Item.Visibility = i < hidden ? Visibility.Visible : Visibility.Collapsed;
        }

        OverflowButton.Visibility = hidden > 0 ? Visibility.Visible : Visibility.Collapsed;
        ActionsSeparator.Visibility = OpenButton.Visibility;
        DeleteSeparator.Visibility = DeleteWrapper.Visibility;
    }

    private void OnToggleTree(object sender, RoutedEventArgs e) => ToggleTreeRequested?.Invoke(this, EventArgs.Empty);
}
