using FreeSpaceManager.Presentation.Services;

using Microsoft.UI.Dispatching;

namespace FreeSpaceManager.App.Services;

/// <summary>UI thread via <see cref="DispatcherQueue"/> (AGENTS.md: UI only via DispatcherQueue).</summary>
internal sealed class DispatcherQueueUiDispatcher(DispatcherQueue queue) : IUiDispatcher
{
    public bool TryEnqueue(Action action) => queue.TryEnqueue(() => action());
}
