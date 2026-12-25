using JetBrains.Annotations;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace StableDiffusion.NET;

/// <summary>
/// selects and loads the version of stable-diffusion.cpp to use
/// </summary>
[PublicAPI]
public static class Backends
{
    #region Properties & Fields

    /// <summary>
    /// works on all systems, but is slow without Metal
    /// </summary>
    public static CpuBackend CpuBackend { get; } = new();

    /// <summary>
    /// for NVIDIA GPUs
    /// </summary>
    public static CudaBackend CudaBackend { get; } = new();

    /// <summary>
    /// for AMD GPUs
    /// </summary>
    public static RocmBackend RocmBackend { get; } = new();

    /// <summary>
    /// for Intel GPUs
    /// </summary>
    public static SyclBackend SyclBackend { get; } = new();

    /// <summary>
    /// for all GPUs supporting Vulkan
    /// </summary>
    public static VulkanBackend VulkanBackend { get; } = new();

    private static readonly List<IBackend> CUSTOM_BACKENDS = [];

    /// <summary>
    /// backends added by <see cref="RegisterBackend" />
    /// </summary>
    public static IReadOnlyList<IBackend> CustomBackends => CUSTOM_BACKENDS.AsReadOnly();

    /// <summary>
    /// default and custom backends
    /// </summary>
    public static IEnumerable<IBackend> RegisteredBackends => [CpuBackend, CudaBackend, RocmBackend, SyclBackend, VulkanBackend, .. CUSTOM_BACKENDS];

    /// <summary>
    /// backends supported by this system
    /// </summary>
    public static IEnumerable<IBackend> AvailableBackends => RegisteredBackends.Where(x => x.IsAvailable);

    /// <summary>
    /// available backends which are enabled
    /// </summary>
    public static IEnumerable<IBackend> ActiveBackends => AvailableBackends.Where(x => x.IsEnabled);

    /// <summary>
    /// null if nothing is loaded yet or <see cref="StableDiffusionCpp.LoadNativeLibrary" /> was used
    /// </summary>
    public static IBackend? LoadedBackend => Native.LoadedBackend;

    /// <summary>
    /// additional directories to search for local libraries
    /// </summary>
    public static List<string> SearchPaths { get; } = [];

    /// <summary>
    /// contains a subdirectory for each version of stable-diffusion.cpp
    /// </summary>
    public static string DownloadDirectory { get; set; } = GetDefaultDownloadDirectory();

    #endregion

    #region Methods

    /// <summary>
    /// returns false if the backend is already registered
    /// </summary>
    public static bool RegisterBackend(IBackend backend)
    {
        if (backend is NET.CpuBackend or NET.CudaBackend or NET.RocmBackend or NET.SyclBackend or NET.VulkanBackend)
            throw new ArgumentException("Default backends can't be registered again.");

        if (CUSTOM_BACKENDS.Contains(backend))
            return false;

        CUSTOM_BACKENDS.Add(backend);
        return true;
    }

    /// <summary>
    /// returns false if the backend is not registered
    /// </summary>
    public static bool UnregisterBackend(IBackend backend)
        => CUSTOM_BACKENDS.Remove(backend);

    /// <summary>
    /// loads the active backend with the highest priority that works, missing files are downloaded
    /// Reasons to skip a backend are written to <see cref="StableDiffusionCpp.Log" />.
    /// </summary>
    public static async Task LoadAsync(IProgress<DownloadProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        List<string> errors = [];
        foreach (IBackend backend in ActiveBackends.OrderByDescending(x => x.Priority))
        {
            string? error = await TryLoadAsync(backend, progress, cancellationToken).ConfigureAwait(false);
            if (error == null) return;

            errors.Add(CreateError(backend, error));
            StableDiffusionCpp.WriteLog(LogLevel.Warn, errors[^1]);
        }

        if (Native.IsLoaded) return;

        throw new DllNotFoundException($"None of the enabled backends can be loaded on this system. Use {nameof(StableDiffusionCpp)}.{nameof(StableDiffusionCpp.LoadNativeLibrary)} to load your own version.{JoinErrors(errors)}");
    }

    /// <summary>
    /// deletes downloaded files made for other versions of stable-diffusion.cpp, except the ones in use
    /// Applications which still need them have to download them again.
    /// </summary>
    public static void DeleteOldDownloads() => NativeRelease.DeleteOtherVersions();

    // Returns the reason if it's not possible
    internal static async Task<string?> TryLoadAsync(IBackend backend, IProgress<DownloadProgress>? progress, CancellationToken cancellationToken)
    {
        string? error = Native.TryLoadBackend(backend);
        if (error == null) return null;

        if (backend is not DownloadableBackend downloadable) return error;
        if (!downloadable.IsDownloadable || downloadable.IsDownloaded) return error;

        await downloadable.DownloadAsync(progress, cancellationToken).ConfigureAwait(false);

        return Native.TryLoadBackend(backend);
    }

    internal static string CreateError(IBackend backend, string error) => $"{backend.GetType().Name} can't be used: {error}";

    internal static string JoinErrors(IEnumerable<string> errors) => string.Concat(errors.Select(x => $"{Environment.NewLine}- {x}"));

    private static string GetDefaultDownloadDirectory()
    {
        string directory = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify);

        // Not available for some service-accounts
        if (string.IsNullOrEmpty(directory))
            directory = AppContext.BaseDirectory;

        return Path.Combine(directory, "StableDiffusion.NET");
    }

    #endregion
}