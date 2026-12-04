using FreeSpaceManager.Core.Shell;
using FreeSpaceManager.Windows.Shell;

namespace FreeSpaceManager.Windows.Tests.Shell;

/// <summary>
/// Dedicated STA thread for shell operations (ARC-11). Real shell calls open windows (File Explorer, properties,
/// programs); they are checked manually (<c>docs/checklists/file-actions.md</c>), not by automated tests.
/// </summary>
[TestClass]
public sealed class StaThreadTests
{
    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-01")]
    public async Task Work_RunsOnStaThread()
    {
        using var thread = new StaThread("test");

        var (apartment, id) = await thread.InvokeAsync(() => (Thread.CurrentThread.GetApartmentState(), Environment.CurrentManagedThreadId));

        Assert.AreEqual(ApartmentState.STA, apartment);
        Assert.AreEqual(thread.ManagedThreadId, id);
        Assert.AreNotEqual(Environment.CurrentManagedThreadId, id);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-01")]
    public async Task Work_RunsInOrder()
    {
        using var thread = new StaThread("test");
        var order = new List<int>();

        var tasks = Enumerable.Range(0, 20).Select(i => thread.InvokeAsync(() =>
        {
            order.Add(i);
            return i;
        })).ToArray();
        await Task.WhenAll(tasks);

        CollectionAssert.AreEqual(Enumerable.Range(0, 20).ToArray(), order.ToArray());
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-01")]
    public async Task Exception_ReachesCaller_ThreadSurvives()
    {
        using var thread = new StaThread("test");

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => thread.InvokeAsync<int>(() => throw new InvalidOperationException("x")));
        Assert.AreEqual(42, await thread.InvokeAsync(() => 42));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-01")]
    public void AfterDispose_NewWorkRejected()
    {
        var thread = new StaThread("test");
        thread.Dispose();
        thread.Dispose(); // again: no error

        Assert.ThrowsExactly<ObjectDisposedException>(() => thread.InvokeAsync(() => 1));
    }
}

[TestClass]
public sealed class ShellServiceTests
{
    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-02")]
    public async Task Arguments_Validated()
    {
        using var shell = new ShellService();

        await Assert.ThrowsExactlyAsync<ArgumentException>(() => shell.OpenAsync("", CancellationToken.None));
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => shell.ShowPropertiesAsync("", CancellationToken.None));
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => shell.ShowInExplorerAsync(new ExplorerSelection(@"C:\", []), CancellationToken.None));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => shell.ShowInExplorerAsync(null!, CancellationToken.None));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-01")]
    public async Task CancelledToken_NothingRuns()
    {
        using var shell = new ShellService();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => shell.OpenAsync(@"C:\nonexistent-fsm", cts.Token));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-01")]
    [DataRow(unchecked((int)0x80070002), 2)]
    [DataRow(unchecked((int)0x800704C7), 1223)]
    [DataRow(unchecked((int)0x80004005), unchecked((int)0x80004005))]
    public void HResult_MappedToWin32(int hresult, int expected) => Assert.AreEqual(expected, ShellService.ToWin32(hresult));
}
