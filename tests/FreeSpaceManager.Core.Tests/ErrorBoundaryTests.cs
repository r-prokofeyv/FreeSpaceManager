using FreeSpaceManager.Core;

namespace FreeSpaceManager.Core.Tests;

[TestClass]
public sealed class ErrorBoundaryTests
{
    [TestMethod]
    public async Task NullWork_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ErrorBoundary.Run(null!));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => ErrorBoundary.RunAsync((Func<Task<int>>)null!));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => ErrorBoundary.RunAsync((Func<Task>)null!));
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-REL-02")]
    public void Run_Success_ReturnsNull()
    {
        bool ran = false;
        Assert.IsNull(ErrorBoundary.Run(() => ran = true));
        Assert.IsTrue(ran);
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-REL-02")]
    public void Run_Throws_ReturnsTheException()
    {
        var thrown = new InvalidOperationException("shell");
        Assert.AreSame(thrown, ErrorBoundary.Run(() => throw thrown));
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-REL-02")]
    public void Run_OutOfMemory_IsNotCaught()
    {
        // InsufficientMemoryException is an OutOfMemoryException the runtime does not reserve (CA2201).
        Assert.ThrowsExactly<InsufficientMemoryException>(() => ErrorBoundary.Run(() => throw new InsufficientMemoryException()));
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-REL-02")]
    public async Task RunAsync_Throws_ReturnsTheException()
    {
        var thrown = new IOException("disk");
        Assert.AreSame(thrown, await ErrorBoundary.RunAsync(() => Task.FromException(thrown)));
        Assert.IsNull(await ErrorBoundary.RunAsync(() => Task.CompletedTask));
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-REL-02")]
    public async Task RunAsyncOfT_Success_ReturnsTheValue()
    {
        var attempt = await ErrorBoundary.RunAsync(() => Task.FromResult(42));

        Assert.IsFalse(attempt.Failed);
        Assert.AreEqual(42, attempt.Value);
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-REL-02")]
    public async Task RunAsyncOfT_Throws_ReturnsTheException()
    {
        var thrown = new UnauthorizedAccessException("denied");
        var attempt = await ErrorBoundary.RunAsync<int>(async () =>
        {
            await Task.Yield();
            throw thrown;
        });

        Assert.IsTrue(attempt.Failed);
        Assert.AreSame(thrown, attempt.Error);
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-REL-02")]
    public async Task RunAsync_OutOfMemory_IsNotCaught()
    {
        await Assert.ThrowsExactlyAsync<InsufficientMemoryException>(() => ErrorBoundary.RunAsync(() => Task.FromException(new InsufficientMemoryException())));
    }
}
