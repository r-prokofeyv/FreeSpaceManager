using System.Collections.ObjectModel;
using System.Numerics;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI;
using Microsoft.UI.Xaml;

namespace Spike.S1.Controls;

public sealed partial class SpikeWindow : Window
{
    private int _drawCount;

    public SpikeWindow()
    {
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        Title = "Spike S1";
        for (var i = 0; i < 1000; i++)
        {
            Items.Add(new SpikeRow { Name = $"file-{i:D4}.bin", Size = (i * 7919L) % 100_000 });
        }
    }

    public ObservableCollection<SpikeRow> Items { get; } = [];

    private void OnRootLoaded(object sender, RoutedEventArgs e)
    {
        SpikeReport.Write("Window: Root loaded");
        // Отчёт о состоянии после того, как отработают layout и первый кадр.
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, async () =>
        {
            await Task.Delay(2000);
            SpikeReport.Write($"Win2D: Draw calls={_drawCount}, Canvas.ReadyToDraw={Canvas.ReadyToDraw}");
            SpikeReport.Write($"TableView: Items={Table.Items.Count}, Columns={Table.Columns.Count}, ActualWidth={Table.ActualWidth:F0}");
            SpikeReport.Write($"GridSplitter: ActualWidth={Splitter.ActualWidth:F0}");
            SpikeReport.Write($"SettingsCard: Header='{Card.Header}', Expander.Header='{Expander.Header}'");
            SpikeReport.Write("DONE");
        });
    }

    private void OnControlLoaded(object sender, RoutedEventArgs e) =>
        SpikeReport.Write($"Loaded: {sender.GetType().FullName}");

    private void OnCanvasDraw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        _drawCount++;
        var center = new Vector2((float)sender.ActualWidth / 2, (float)sender.ActualHeight / 2);
        var radius = Math.Min(center.X, center.Y) * 0.8f;
        args.DrawingSession.FillCircle(center, radius, Colors.CornflowerBlue);
        args.DrawingSession.FillCircle(center, radius * 0.4f, Colors.White);
    }
}

// Примечание спайка: XamlTypeInfo.g.cs генерирует сеттеры для типов строк TableView,
// поэтому required/init-свойства не компилируются (CS9035/CS8852) — нужны get; set;.
public sealed class SpikeRow
{
    public string Name { get; set; } = string.Empty;

    public long Size { get; set; }
}
