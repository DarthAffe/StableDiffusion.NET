using System;
using System.Threading.Tasks;
using Xunit;

namespace StableDiffusion.NET.Tests;

[Collection("Native")]
public abstract class NativeTest : IAsyncLifetime
{
    #region Constants

    // Path of the library to test, the official CPU version is used if it's not set
    private const string LIBRARY_VARIABLE = "SDNET_NATIVE_LIBRARY";

    #endregion

    #region Methods

    public async ValueTask InitializeAsync()
    {
        string? path = Environment.GetEnvironmentVariable(LIBRARY_VARIABLE);

        if (string.IsNullOrEmpty(path))
            await Backends.CpuBackend.LoadAsync(cancellationToken: TestContext.Current.CancellationToken);
        else
            Assert.True(StableDiffusionCpp.LoadNativeLibrary(path), $"Failed to load '{path}'.");
    }

    public ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        return ValueTask.CompletedTask;
    }

    #endregion
}