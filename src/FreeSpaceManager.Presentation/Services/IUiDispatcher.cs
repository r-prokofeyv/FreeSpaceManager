namespace FreeSpaceManager.Presentation.Services;

/// <summary>Enqueues an action on the UI thread (implemented in App — <c>DispatcherQueue.TryEnqueue</c>).</summary>
public interface IUiDispatcher
{
    bool TryEnqueue(Action action);
}
