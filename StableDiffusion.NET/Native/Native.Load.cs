using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace StableDiffusion.NET;

internal static unsafe partial class Native
{
    #region Constants

    internal const string LIB_NAME = "stable-diffusion";
    private const string LOAD_PLUGINS_FUNCTION = "ggml_backend_load_all_from_path";

    #endregion

    #region Properties & Fields

    private static readonly Lock LOCK = new();

    private static nint _loadedLibraryHandle;
    internal static bool IsLoaded => _loadedLibraryHandle != nint.Zero;

    internal static string? LoadedLibraryPath { get; private set; }

    internal static IBackend? LoadedBackend { get; private set; }

    internal static string Platform { get; } = GetPlatform();

    #endregion

    #region Constructors

    static Native()
    {
        NativeLibrary.SetDllImportResolver(typeof(Native).Assembly, ResolveDllImport);
    }

    #endregion

    #region Methods

    internal static bool LoadNativeLibrary(string libraryPath)
    {
        if (File.Exists(libraryPath))
            libraryPath = Path.GetFullPath(libraryPath);

        string? error = TryLoadLibrary(libraryPath);
        if (error != null)
        {
            StableDiffusionCpp.WriteLog(LogLevel.Error, error);
            return false;
        }

        if (libraryPath != LoadedLibraryPath)
            throw new InvalidOperationException($"{libraryPath} can't be used, {LoadedLibraryPath} is already loaded. It's not possible to change the library without restarting the application.");

        return true;
    }

    // Returns the reason if it's not possible, does nothing if there already is a library
    internal static string? TryLoadBackend(IBackend backend)
    {
        if (IsLoaded) return null;

        string? error = null;

        string? localLibrary = FindLocalLibrary(backend);
        if (localLibrary != null)
        {
            error = TryLoadLibrary(localLibrary, backend);
            if (error == null) return null;
        }

        if (backend is DownloadableBackend downloadable)
        {
            string? downloadedLibrary = downloadable.FindDownloadedLibrary();
            if (downloadedLibrary != null) return TryLoadLibrary(downloadedLibrary, backend, downloadable.RuntimeDirectory);

            error ??= downloadable.IsDownloadable ? "It is not downloaded." : $"There is no official version for {Platform} and no local library.";
        }

        return error ?? "There is no local library.";
    }

    private static string? TryLoadLibrary(string libraryPath, IBackend? backend = null, string? runtimeDirectory = null)
    {
        lock (LOCK)
        {
            if (IsLoaded) return null;

            // Windows is not able to find it in another directory if it's not already loaded
            if (runtimeDirectory != null)
                foreach (string file in Directory.EnumerateFiles(runtimeDirectory, "*.dll"))
                    NativeLibrary.TryLoad(file, out _);

            nint handle;
            try
            {
                handle = NativeLibrary.Load(libraryPath);
            }
            catch (Exception ex) when (ex is DllNotFoundException or BadImageFormatException)
            {
                return ex.Message;
            }

            // Versions older than the options-API, for example from the backend-packages of StableDiffusion.NET 7
            if (!NativeLibrary.TryGetExport(handle, "sd_ctx_opt_create", out _))
            {
                NativeLibrary.Free(handle);
                return $"{libraryPath} is not compatible, stable-diffusion.cpp {StableDiffusionCpp.ExpectedSDCommit} is required.";
            }

            if (File.Exists(libraryPath))
                LoadPlugins(handle, Path.GetDirectoryName(libraryPath)!);

            _loadedLibraryHandle = handle;
            LoadedLibraryPath = libraryPath;
            LoadedBackend = backend;
        }

        StableDiffusionCpp.RegisterLog();

        return null;
    }

    private static string? FindLocalLibrary(IBackend backend)
    {
        string filename = Path.Combine("runtimes", Platform, "native", backend.PathPart, GetFileName(LIB_NAME));

        IEnumerable<string> searchPaths = [.. Backends.SearchPaths, AppContext.BaseDirectory, Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? ""];
        foreach (string path in searchPaths)
        {
            string candidate = Path.GetFullPath(Path.Combine(path, filename));
            if (File.Exists(candidate))
                return candidate;
        }

        return null;
    }

    internal static bool CanLoad(string library)
    {
        if (!NativeLibrary.TryLoad(library, out nint handle)) return false;

        NativeLibrary.Free(handle);
        return true;
    }

    internal static string GetFileName(string library)
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return $"{library}.dll";
        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX)) return $"lib{library}.dylib";

        return $"lib{library}.so";
    }

    private static nint ResolveDllImport(string libraryname, Assembly _, DllImportSearchPath? __)
    {
        if (libraryname != LIB_NAME) return nint.Zero;

        if (IsLoaded) return _loadedLibraryHandle;

        List<string> errors = [];
        foreach (IBackend backend in Backends.ActiveBackends.OrderByDescending(x => x.Priority))
        {
            string? error = TryLoadBackend(backend);
            if (error == null) return _loadedLibraryHandle;

            errors.Add(Backends.CreateError(backend, error));
        }

        throw new DllNotFoundException($"There is no stable-diffusion library. Call 'await {nameof(Backends)}.{nameof(Backends.LoadAsync)}()' once to download it, or load your own version using {nameof(StableDiffusionCpp)}.{nameof(StableDiffusionCpp.LoadNativeLibrary)}.{Backends.JoinErrors(errors)}");
    }

    // The official versions load the devices as plugins, but only search them in the directory of the application. If they are already registered this search is skipped.
    private static void LoadPlugins(nint library, string directory)
    {
        if (!TryGetLoadPluginsFunction(library, directory, out nint function)) return;

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            LoadPluginDependencies(directory);

        fixed (byte* path = Encoding.UTF8.GetBytes($"{directory}\0"))
            ((delegate* unmanaged[Cdecl]<byte*, void>)function)(path);
    }

    private static bool TryGetLoadPluginsFunction(nint library, string directory, out nint function)
    {
        if (NativeLibrary.TryGetExport(library, LOAD_PLUGINS_FUNCTION, out function)) return true;

        // Other platforms search the dependencies of the library too. It would even be wrong to load them again, as they might be a copy using a different name.
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return false;

        string ggmlPath = Path.Combine(directory, GetFileName("ggml"));

        return NativeLibrary.TryLoad(ggmlPath, out nint ggml) && NativeLibrary.TryGetExport(ggml, LOAD_PLUGINS_FUNCTION, out function);
    }

    // ggml is not able to find the dependencies of plugins if they are not already loaded
    private static void LoadPluginDependencies(string directory)
    {
        foreach (string file in Directory.EnumerateFiles(directory, "ggml-*.dll"))
        {
            if (Path.GetFileName(file).StartsWith("ggml-cpu-", StringComparison.OrdinalIgnoreCase)) continue;

            NativeLibrary.TryLoad(file, out _);
        }
    }

    private static string GetPlatform()
    {
        string os;
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            os = "win";
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            os = "linux";
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            os = "osx";
        else
            throw new NotSupportedException("Your operating system is not supported.");

        return $"{os}-{RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant()}";
    }

    #endregion
}