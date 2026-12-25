using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace StableDiffusion.NET.Tests;

[Collection("Native")] // The download-directory is shared
public sealed class DownloadTests : IDisposable
{
    #region Properties & Fields

    private readonly string _previousDirectory = Backends.DownloadDirectory;
    private readonly string _directory = Directory.CreateTempSubdirectory("sd-net-tests-").FullName;

    #endregion

    #region Constructors

    public DownloadTests()
    {
        Backends.DownloadDirectory = _directory;
    }

    #endregion

    #region Methods

    [Fact]
    public async Task FilesAreDownloadedAndExtracted()
    {
        byte[] archive = CreateArchive(("bin/library.dll", "content"), ("sd-cli.exe", "not needed"));
        NativeReleaseAsset asset = CreateAsset(archive);
        TestProgress progress = new();

        Assert.False(NativeRelease.IsDownloaded(asset));
        await Download(asset, archive, progress);

        Assert.True(NativeRelease.IsDownloaded(asset));
        Assert.Equal("content", await File.ReadAllTextAsync(Path.Combine(NativeRelease.GetDirectory(asset), "bin", "library.dll")));
        Assert.False(File.Exists(Path.Combine(NativeRelease.GetDirectory(asset), "sd-cli.exe")));
        Assert.Equal(1, progress.Values[^1].Progress);
        AssertNoTemporaryFiles();
    }

    [Fact]
    public async Task ModifiedFilesAreRejected()
    {
        byte[] archive = CreateArchive(("library.dll", "content"));
        NativeReleaseAsset asset = CreateAsset(archive);

        byte[] modified = [.. archive];
        modified[^30] ^= 1;

        await Assert.ThrowsAsync<InvalidDataException>(() => Download(asset, modified));
        await Assert.ThrowsAsync<InvalidDataException>(() => Download(asset, archive[..^10]));
        await Assert.ThrowsAsync<InvalidDataException>(() => Download(asset, [.. archive, 0]));
        await Assert.ThrowsAsync<HttpRequestException>(() => Download(asset, (byte[]?)null));

        Assert.False(NativeRelease.IsDownloaded(asset));
        AssertNoTemporaryFiles();
    }

    [Fact]
    public async Task CancelledDownloadsLeaveNothingBehind()
    {
        byte[] archive = CreateArchive(("library.dll", "content"));
        NativeReleaseAsset asset = CreateAsset(archive);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Download(asset, archive, cancellationToken: new CancellationToken(true)));

        Assert.False(NativeRelease.IsDownloaded(asset));
        AssertNoTemporaryFiles();
    }

    [Fact]
    public async Task StalledDownloadsAreAborted()
    {
        byte[] archive = CreateArchive(("library.dll", "content"));
        NativeReleaseAsset asset = CreateAsset(archive);

        TimeSpan previousTimeout = NativeRelease.StallTimeout;
        NativeRelease.StallTimeout = TimeSpan.FromMilliseconds(200);
        try
        {
            await Assert.ThrowsAsync<TimeoutException>(() => Download(asset, new StalledStream(archive)));
        }
        finally
        {
            NativeRelease.StallTimeout = previousTimeout;
        }

        Assert.False(NativeRelease.IsDownloaded(asset));
        AssertNoTemporaryFiles();
    }

    [Fact]
    public async Task ProgressIsOnlyReportedOncePerPercent()
    {
        byte[] archive = RandomNumberGenerator.GetBytes(64 * 1024 * 1024);
        TestProgress progress = new();

        // The content is no valid archive, but this doesn't matter for the download
        await Assert.ThrowsAsync<InvalidDataException>(() => Download(CreateAsset(archive), archive, progress));

        Assert.InRange(progress.Values.Count, 90, 101);
        Assert.Equal(1, progress.Values[^1].Progress);
    }

    [Fact]
    public async Task ParallelDownloadsDoNotFail()
    {
        byte[] archive = CreateArchive(("library.dll", "content"));
        NativeReleaseAsset asset = CreateAsset(archive);

        // Skips the lock on purpose, this happens if multiple processes are started at the same time
        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => Download(asset, archive))));

        Assert.True(NativeRelease.IsDownloaded(asset));
        AssertNoTemporaryFiles();
    }

    [Theory]
    [InlineData("../outside.dll")]
    [InlineData("bin/../../outside.dll")]
    public async Task PathsOutsideOfTheDirectoryAreRejected(string path)
    {
        byte[] archive = CreateArchive((path, "content"));

        await Assert.ThrowsAsync<InvalidDataException>(() => Download(CreateAsset(archive), archive));
        Assert.Empty(Directory.EnumerateFiles(_directory, "outside.dll", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task LinksAreRestored()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Creating links requires additional permissions on Windows, only the files for Linux contain them.");

        byte[] archive = CreateArchive(("libggml.so.1.0.0", "content"), ("libggml.so.1", "->libggml.so.1.0.0"));
        NativeReleaseAsset asset = CreateAsset(archive);
        await Download(asset, archive);

        FileInfo link = new(Path.Combine(NativeRelease.GetDirectory(asset), "libggml.so.1"));
        Assert.Equal("libggml.so.1.0.0", link.LinkTarget);
        Assert.Equal("content", await File.ReadAllTextAsync(link.FullName));
    }

    [Fact]
    public async Task LinksToOtherDirectoriesAreRejected()
    {
        byte[] archive = CreateArchive(("library.so", "->../outside.so"));
        await Assert.ThrowsAsync<InvalidDataException>(() => Download(CreateAsset(archive), archive));
    }

    [Fact]
    public void AllPlatformsAreSupported()
    {
        foreach (string platform in (string[])["win-x64", "linux-x64", "osx-arm64", "osx-x64"])
            Assert.Contains(NativeRelease.ASSETS, x => (x.Backend == "cpu") && x.Platforms.Contains(platform));

        // Each combination has to be unique
        Assert.All(NativeRelease.ASSETS.SelectMany(x => x.Platforms.Select(p => (x.Backend, p))).GroupBy(x => x), x => Assert.Single(x));

        Assert.EndsWith(StableDiffusionCpp.ExpectedSDCommit, NativeRelease.TAG);
    }

    // Doesn't access the network
    private static Task Download(NativeReleaseAsset asset, byte[]? response, IProgress<DownloadProgress>? progress = null, CancellationToken? cancellationToken = null)
        => Download(asset, response != null ? new MemoryStream(response) : null, progress, cancellationToken);

    private static async Task Download(NativeReleaseAsset asset, Stream? response, IProgress<DownloadProgress>? progress = null, CancellationToken? cancellationToken = null)
    {
        using HttpClient client = new(new TestHandler(response));
        await NativeRelease.DownloadAsync(asset, client, "https://localhost/file.zip", 0, asset.Size, progress, cancellationToken ?? TestContext.Current.CancellationToken);
    }

    private static NativeReleaseAsset CreateAsset(byte[] archive)
    {
        string sha256 = Convert.ToHexString(SHA256.HashData(archive));

        return new NativeReleaseAsset("test", [], "test.zip", archive.Length, sha256);
    }

    // Contents starting with -> are links
    private static byte[] CreateArchive(params (string path, string content)[] files)
    {
        using MemoryStream stream = new();
        using (ZipArchive archive = new(stream, ZipArchiveMode.Create, true))
        {
            foreach ((string path, string content) in files)
            {
                bool isLink = content.StartsWith("->");

                ZipArchiveEntry entry = archive.CreateEntry(path);
                if (isLink)
                    entry.ExternalAttributes = 0xA1FF << 16;

                using StreamWriter writer = new(entry.Open());
                writer.Write(isLink ? content[2..] : content);
            }
        }

        return stream.ToArray();
    }

    private void AssertNoTemporaryFiles() => Assert.Empty(Directory.EnumerateDirectories(_directory, ".*", SearchOption.AllDirectories));

    public void Dispose()
    {
        Backends.DownloadDirectory = _previousDirectory;
        Directory.Delete(_directory, true);
    }

    #endregion

    private sealed class TestHandler(Stream? response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            HttpResponseMessage message = new(response == null ? HttpStatusCode.NotFound : HttpStatusCode.OK);
            if (response != null)
                message.Content = new StreamContent(response);

            return Task.FromResult(message);
        }
    }

    // Only returns the first half
    private sealed class StalledStream(byte[] data) : MemoryStream(data, 0, data.Length / 2)
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            int read = await base.ReadAsync(buffer, cancellationToken);
            if (read == 0)
                await Task.Delay(Timeout.Infinite, cancellationToken);

            return read;
        }
    }

    // Progress<T> raises its event asynchronously
    private sealed class TestProgress : IProgress<DownloadProgress>
    {
        public List<DownloadProgress> Values { get; } = [];

        public void Report(DownloadProgress value) => Values.Add(value);
    }
}