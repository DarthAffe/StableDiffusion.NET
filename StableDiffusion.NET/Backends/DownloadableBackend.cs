using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JetBrains.Annotations;

namespace StableDiffusion.NET;

/// <summary>
/// backend using the official releases of stable-diffusion.cpp
/// </summary>
[PublicAPI]
public abstract class DownloadableBackend : IBackend
{
    #region Properties & Fields

    /// <inheritdoc />
    public bool IsEnabled { get; set; } = true;

    /// <inheritdoc />
    public abstract int Priority { get; set; }

    /// <inheritdoc />
    public abstract bool IsAvailable { get; }

    /// <inheritdoc />
    public abstract string PathPart { get; }

    /// <summary>
    /// false if there is no official version for the current platform
    /// </summary>
    public bool IsDownloadable => Asset != null;

    /// <summary>
    /// true if all required files exist
    /// </summary>
    public bool IsDownloaded => IsDownloadable && RequiredAssets.All(NativeRelease.IsDownloaded);

    /// <summary>
    /// number of bytes which still need to be downloaded
    /// </summary>
    public long DownloadSize => RequiredAssets.Where(x => !NativeRelease.IsDownloaded(x)).Sum(x => x.Size);

    /// <summary>
    /// null if there is no official version for the current platform
    /// </summary>
    public string? DownloadDirectory => Asset != null ? NativeRelease.GetDirectory(Asset) : null;

    private protected abstract string AssetName { get; }

    private protected virtual NativeReleaseAsset? RuntimeAsset => null;

    internal string? RuntimeDirectory
    {
        get
        {
            NativeReleaseAsset? runtimeAsset = RuntimeAsset;

            return runtimeAsset != null ? NativeRelease.GetDirectory(runtimeAsset) : null;
        }
    }

    private NativeReleaseAsset? Asset => NativeRelease.GetAsset(AssetName);

    private List<NativeReleaseAsset> RequiredAssets
    {
        get
        {
            List<NativeReleaseAsset> assets = [];

            NativeReleaseAsset? asset = Asset;
            if (asset != null)
                assets.Add(asset);

            NativeReleaseAsset? runtimeAsset = RuntimeAsset;
            if (runtimeAsset != null)
                assets.Add(runtimeAsset);

            return assets;
        }
    }

    #endregion

    #region Constructors

    private protected DownloadableBackend()
    { }

    #endregion

    #region Methods

    /// <summary>
    /// only downloads missing files
    /// </summary>
    public Task DownloadAsync(IProgress<DownloadProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        if (!IsDownloadable)
            throw new PlatformNotSupportedException($"There is no official {GetType().Name} for {Native.Platform}. Use {nameof(StableDiffusionCpp)}.{nameof(StableDiffusionCpp.LoadNativeLibrary)} to load your own version.");

        return NativeRelease.DownloadAsync(RequiredAssets, progress, cancellationToken);
    }

    /// <summary>
    /// loads this backend, missing files are downloaded if there is no local library
    /// Throws if a different one is already loaded, only one can be used at a time.
    /// </summary>
    public async Task LoadAsync(IProgress<DownloadProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        string? error = await Backends.TryLoadAsync(this, progress, cancellationToken).ConfigureAwait(false);
        if (error != null) throw new DllNotFoundException(Backends.CreateError(this, error));

        if (Backends.LoadedBackend != this)
            throw new InvalidOperationException($"{GetType().Name} can't be used, {Native.LoadedLibraryPath} is already loaded. It's not possible to change the library without restarting the application.");
    }

    // The structure of the archives is different
    internal string? FindDownloadedLibrary()
        => IsDownloaded ? Directory.EnumerateFiles(DownloadDirectory!, Native.GetFileName(Native.LIB_NAME), SearchOption.AllDirectories).FirstOrDefault() : null;

    #endregion
}