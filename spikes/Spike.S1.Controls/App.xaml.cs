using Microsoft.UI.Xaml;

namespace Spike.S1.Controls;

public partial class App : Application
{
    private SpikeWindow? _window;

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) => SpikeReport.Write($"UNHANDLED: {e.Exception}");
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _window = new SpikeWindow();
        _window.Activate();
    }
}
