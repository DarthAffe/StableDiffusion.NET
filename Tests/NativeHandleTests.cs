using System;
using System.Threading;
using Xunit;

namespace StableDiffusion.NET.Tests;

public unsafe class NativeHandleTests
{
    #region Properties & Fields

    private int _freeCount;
    private int _cancelCount;

    #endregion

    #region Methods

    [Fact]
    public void MemoryIsFreedAfterTheLastUsage()
    {
        NativeHandle handle = CreateHandle();
        NativeUsage usage = handle.Use();

        handle.Dispose();
        handle.Dispose();
        Assert.Equal(1, _cancelCount);
        Assert.Equal(0, _freeCount);
        Assert.Throws<ObjectDisposedException>(() => handle.Use());

        usage.Dispose();
        Assert.Equal(1, _freeCount);
    }

    // The first request is lost if the native library is not running yet
    [Fact]
    public void CancellationIsRepeatedAfterDisposing()
    {
        NativeHandle handle = CreateHandle();
        ProgressHandler progressHandler = new(this, handle, (_, _) => Status.Ok);

        using (NativeOperation operation = progressHandler.StartOperation(TestContext.Current.CancellationToken))
        {
            operation.RepeatCancellation();
            Assert.Equal(0, _cancelCount);

            handle.Dispose();
            operation.RepeatCancellation();
            Assert.Equal(2, _cancelCount);
        }

        handle.Cancel();
        Assert.Equal(2, _cancelCount);
        Assert.Equal(1, _freeCount);
    }

    [Fact]
    public void OnlyASingleOperationCanRun()
    {
        using NativeHandle handle = CreateHandle();
        ProgressHandler progressHandler = new(this, handle, (_, _) => Status.Ok);

        using (progressHandler.StartOperation(CancellationToken.None))
            Assert.Throws<StableDiffusionException>(() => progressHandler.StartOperation(CancellationToken.None));

        progressHandler.StartOperation(CancellationToken.None).Dispose();
    }

    private NativeHandle CreateHandle() => new(this, 1, _ => _freeCount++, _ => _cancelCount++);

    #endregion
}