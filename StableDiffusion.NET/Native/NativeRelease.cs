using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace StableDiffusion.NET;

internal static partial class NativeRelease
{
    #region Constants

    private const string URL = "https://github.com/leejet/stable-diffusion.cpp/releases/download";
    private const int BUFFER_SIZE = 128 * 1024;
    private const int MOVE_ATTEMPTS = 10;

    #endregion

    #region Properties & Fields

    // Large files take longer than any reasonable timeout, only connections without any data are aborted
    private static readonly HttpClient HTTP_CLIENT = new(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(30) }) { Timeout = Timeout.InfiniteTimeSpan };

    internal static TimeSpan StallTimeout { get; set; } = TimeSpan.FromSeconds(60);

    private static readonly SemaphoreSlim SEMAPHORE = new(1, 1);

    // Not needed to use the library
    private static readonly HashSet<string> IGNORED_FILES = ["sd-cli", "sd-cli.exe", "sd-server", "sd-server.exe", "start-server.sh", "start-server.bat"];

    #endregion

    #region Methods

    public static NativeReleaseAsset? GetAsset(string backend) => ASSETS.FirstOrDefault(x => (x.Backend == backend) && x.Platforms.Contains(Native.Platform));

    public static string GetDirectory(NativeReleaseAsset asset) => Path.Combine(Backends.DownloadDirectory, TAG, Path.GetFileNameWithoutExtension(asset.Name));

    // The directory is moved to this location after everything is extracted, therefore it's always complete
    public static bool IsDownloaded(NativeReleaseAsset asset) => Directory.Exists(GetDirectory(asset));

    public static async Task DownloadAsync(IReadOnlyCollection<NativeReleaseAsset> assets, IProgress<DownloadProgress>? progress, CancellationToken cancellationToken)
    {
        await SEMAPHORE.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            NativeReleaseAsset[] missing = [.. assets.Where(x => !IsDownloaded(x))];
            long total = missing.Sum(x => x.Size);
            long finished = 0;

            foreach (NativeReleaseAsset asset in missing)
            {
                await DownloadAsync(asset, HTTP_CLIENT, $"{URL}/{TAG}/{asset.Name}", finished, total, progress, cancellationToken).ConfigureAwait(false);
                finished += asset.Size;
            }
        }
        finally
        {
            SEMAPHORE.Release();
        }
    }

    public static void DeleteOtherVersions()
    {
        if (!Directory.Exists(Backends.DownloadDirectory)) return;

        foreach (string directory in Directory.EnumerateDirectories(Backends.DownloadDirectory))
        {
            // The directory can be shared with something else
            string name = Path.GetFileName(directory);
            if ((name == TAG) || !GetTagRegex().IsMatch(name)) continue;

            try
            {
                if (IsInUse(directory)) continue;

                // Nobody should be able to load it while it's only partially deleted
                string temp = Path.Combine(Backends.DownloadDirectory, $".{Guid.NewGuid():N}");
                Directory.Move(directory, temp);
                Directory.Delete(temp, true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* This only wastes some space */ }
        }
    }

    // Windows allows to move loaded libraries, but fails to delete them. There are no such problems on other systems.
    private static bool IsInUse(string directory)
    {
        if (!OperatingSystem.IsWindows()) return false;

        foreach (string file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
        {
            try
            {
                using FileStream _ = new(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return true;
            }
        }

        return false;
    }

    internal static async Task DownloadAsync(NativeReleaseAsset asset,
                                             HttpClient client,
                                             string url,
                                             long finished,
                                             long total,
                                             IProgress<DownloadProgress>? progress,
                                             CancellationToken cancellationToken)
    {
        string directory = GetDirectory(asset);
        string temp = Path.Combine(Path.GetDirectoryName(directory)!, $".{Guid.NewGuid():N}");
        Directory.CreateDirectory(temp);
        try
        {
            string archive = Path.Combine(temp, "download.zip");
            await DownloadFileAsync(asset, client, url, archive, finished, total, progress, cancellationToken).ConfigureAwait(false);

            string content = Path.Combine(temp, "content");
            await ExtractAsync(archive, content, cancellationToken).ConfigureAwait(false);
            await MoveAsync(content, directory, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            try
            {
                Directory.Delete(temp, true);
            }
            catch { /* This only wastes some space */ }
        }
    }

    private static async Task DownloadFileAsync(NativeReleaseAsset asset,
                                                HttpClient client,
                                                string url,
                                                string path,
                                                long finished,
                                                long total,
                                                IProgress<DownloadProgress>? progress,
                                                CancellationToken cancellationToken)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(StallTimeout);

        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long size = 0;
        try
        {
            using HttpResponseMessage response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            await using Stream source = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            await using FileStream target = new(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, BUFFER_SIZE, true);

            byte[] buffer = new byte[BUFFER_SIZE];
            long percent = -1;
            int read;
            while ((read = await source.ReadAsync(buffer, timeout.Token).ConfigureAwait(false)) > 0)
            {
                size += read;
                if (size > asset.Size) break;

                hash.AppendData(buffer, 0, read);
                await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);

                long newPercent = ((finished + size) * 100) / total;
                if (newPercent != percent)
                    progress?.Report(new DownloadProgress(asset.Name, finished + size, total));

                percent = newPercent;
                timeout.CancelAfter(StallTimeout);
            }
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"The download of '{asset.Name}' was aborted because no data was received for {StallTimeout.TotalSeconds:N0} seconds.", ex);
        }

        string sha256 = Convert.ToHexString(hash.GetHashAndReset());
        if ((size != asset.Size) || !string.Equals(sha256, asset.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"The downloaded file '{asset.Name}' is incomplete or was modified.");
    }

    internal static async Task ExtractAsync(string archive, string directory, CancellationToken cancellationToken)
    {
        string root = Path.GetFullPath(directory) + Path.DirectorySeparatorChar;
        Directory.CreateDirectory(root);

        await using ZipArchive zip = await ZipFile.OpenReadAsync(archive, cancellationToken);
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if ((entry.Name.Length == 0) || IGNORED_FILES.Contains(entry.Name)) continue;

            string path = Path.GetFullPath(Path.Combine(root, entry.FullName));
            if (!path.StartsWith(root, StringComparison.Ordinal)) throw new InvalidDataException($"'{entry.FullName}' is not a valid path.");

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);

            // The type of the file is stored in the upper bits. ZipArchive extracts links as files containing the name of the target
            bool isLink = ((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000;
            if (isLink)
            {
                using StreamReader reader = new(await entry.OpenAsync(cancellationToken));
                string target = await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
                if (target != Path.GetFileName(target)) throw new InvalidDataException($"'{target}' is not a valid target for a link.");

                File.CreateSymbolicLink(path, target);
            }
            else
                await entry.ExtractToFileAsync(path, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task MoveAsync(string source, string target, CancellationToken cancellationToken)
    {
        for (int i = 1; ; i++)
        {
            try
            {
                Directory.Move(source, target);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Another process was faster
                if (Directory.Exists(target)) return;

                // Virus scanners tend to block new files for a short time
                if (i == MOVE_ATTEMPTS) throw;
                await Task.Delay(250, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    // master-1307-0a45f1e
    [GeneratedRegex(@"^master-\d+-[0-9a-f]+$")]
    private static partial Regex GetTagRegex();

    #endregion
}