namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>The pane in which the user selects objects.</summary>
public enum ActivePane
{
    /// <summary>Folder tree: the focus is selected.</summary>
    Tree = 0,

    /// <summary>"Contents": the selected rows, or the focus if there are none.</summary>
    Content = 1,

    /// <summary>"Large files": the selected rows, or the focus if there are none (FR-LIST-02).</summary>
    LargeFiles = 2,

    /// <summary>Sunburst: the file clicked on it, or the focus if there is none (FR-VIZ-04, UX-06).</summary>
    Chart = 3,
}
