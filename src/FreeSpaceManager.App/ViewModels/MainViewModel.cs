using CommunityToolkit.Mvvm.ComponentModel;

namespace FreeSpaceManager.App.ViewModels;

internal sealed partial class MainViewModel : ObservableObject
{
    public string Version { get; } = Core.AppInfo.Version;
}
