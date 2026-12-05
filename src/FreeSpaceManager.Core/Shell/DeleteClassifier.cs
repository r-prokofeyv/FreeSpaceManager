namespace FreeSpaceManager.Core.Shell;

/// <summary>
/// Classification of one <c>IFileOperationProgressSink.PostDeleteItem</c> report (ADR-017, spike S2 facts):
/// only <c>S_OK</c> and <c>COPYENGINE_S_DONT_PROCESS_CHILDREN</c> mean the object is gone. Other success codes
/// (<c>COPYENGINE_S_PENDING</c> while a Windows window waits, <c>COPYENGINE_S_USER_IGNORED</c> after "Skip") leave it in place.
/// </summary>
public static class DeleteClassifier
{
    /// <summary><c>COPYENGINE_S_DONT_PROCESS_CHILDREN</c>: the object (with its contents) was processed.</summary>
    public const int DontProcessChildren = 0x00270008;

    /// <param name="hrDelete">HRESULT of the report.</param>
    /// <param name="hasNewItem">Windows reported the new object in the Recycle Bin (<c>psiNewlyCreated</c>).</param>
    public static DeleteOutcome Classify(int hrDelete, bool hasNewItem)
    {
        if (hrDelete is not (0 or DontProcessChildren))
        {
            return DeleteOutcome.NotDeleted;
        }

        return hasNewItem ? DeleteOutcome.Recycled : DeleteOutcome.Destroyed;
    }

    /// <summary>
    /// Final outcome of a requested object: the existence check after the operation wins over the reports —
    /// an object still on disk is never counted as deleted; a vanished one without a report is <see cref="DeleteOutcome.Missing"/>.
    /// </summary>
    public static DeleteOutcome Final(DeleteOutcome? reported, bool existsAfter)
    {
        if (existsAfter)
        {
            return DeleteOutcome.NotDeleted;
        }

        return reported is DeleteOutcome.Recycled or DeleteOutcome.Destroyed ? reported.Value : DeleteOutcome.Missing;
    }
}
