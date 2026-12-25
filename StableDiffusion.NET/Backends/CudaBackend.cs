using System;
using System.Runtime.InteropServices;
using JetBrains.Annotations;

namespace StableDiffusion.NET;

/// <summary>
/// requires a driver supporting CUDA 12, the CUDA runtime is downloaded if it is not installed
/// </summary>
[PublicAPI]
public class CudaBackend : DownloadableBackend
{
    #region Properties & Fields

    /// <inheritdoc />
    public override int Priority { get; set; } = 10;

    /// <inheritdoc />
    // Drivers support all older versions
    public override bool IsAvailable => (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                                      || RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
                                     && (RuntimeInformation.ProcessArchitecture == Architecture.X64)
                                     && (CudaVersion >= 12);

    /// <inheritdoc />
    public override string PathPart => "cuda12";

    private readonly Lazy<int> _cudaVersion = new(GetCudaMajorVersion);
    /// <summary>
    /// highest major version supported by the installed driver, -1 if there is none
    /// </summary>
    public int CudaVersion => _cudaVersion.Value;

    private protected override string AssetName => "cuda";

    // The runtime is part of the CUDA toolkit, but not of the driver
    private readonly Lazy<bool> _isRuntimeInstalled = new(() => Native.CanLoad("cublas64_12.dll"));
    private protected override NativeReleaseAsset? RuntimeAsset => _isRuntimeInstalled.Value ? null : NativeRelease.GetAsset("cuda-runtime");

    #endregion

    #region Constructors

    internal CudaBackend()
    { }

    #endregion

    #region Methods

    private static unsafe int GetCudaMajorVersion()
    {
        string driver = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "nvcuda.dll" : "libcuda.so.1";
        if (!NativeLibrary.TryLoad(driver, out nint handle)) return -1;

        try
        {
            if (!NativeLibrary.TryGetExport(handle, "cuDriverGetVersion", out nint function)) return -1;

            int version;
            int result = ((delegate* unmanaged<int*, int>)function)(&version);
            if (result != 0) return -1;

            return version / 1000;
        }
        finally
        {
            NativeLibrary.Free(handle);
        }
    }

    #endregion
}