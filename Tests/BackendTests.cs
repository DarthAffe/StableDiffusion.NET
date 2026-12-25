using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Xunit;

namespace StableDiffusion.NET.Tests;

public class BackendTests : NativeTest
{
    [Fact]
    public async Task OnlyASingleLibraryCanBeUsed()
    {
        IBackend? loadedBackend = Backends.LoadedBackend;
        Assert.SkipWhen(loadedBackend == null, "A custom library is used.");

        bool isVulkanDownloaded = Backends.VulkanBackend.IsDownloaded;

        // Doesn't change anything
        await Backends.LoadAsync(cancellationToken: TestContext.Current.CancellationToken);
        await Backends.CpuBackend.LoadAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Same(Backends.CpuBackend, loadedBackend);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Backends.VulkanBackend.LoadAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Throws<InvalidOperationException>(() => StableDiffusionCpp.LoadNativeLibrary("other library"));
        Assert.Same(loadedBackend, Backends.LoadedBackend);

        // There is no reason to download something that can't be used
        Assert.Equal(isVulkanDownloaded, Backends.VulkanBackend.IsDownloaded);
    }

    [Fact]
    public void OldDownloadsAreDeleted()
    {
        string previousDirectory = Backends.DownloadDirectory;
        string directory = Directory.CreateTempSubdirectory("sd-net-tests-").FullName;
        try
        {
            string[] expected = [NativeRelease.TAG, "master", "my files", "master-1-abc-copy"];
            foreach (string name in (IEnumerable<string>)[.. expected, "master-1-0123abc", "master-1288-addada6"])
            {
                Directory.CreateDirectory(Path.Combine(directory, name));
                File.WriteAllText(Path.Combine(directory, name, "file"), "content");
            }

            Backends.DownloadDirectory = directory;
            Backends.DeleteOldDownloads();

            Assert.Equal(expected.Order(), Directory.EnumerateDirectories(directory).Select(x => Path.GetFileName(x)).Order());

            Backends.DownloadDirectory = Path.Combine(directory, "missing");
            Backends.DeleteOldDownloads();
        }
        finally
        {
            Backends.DownloadDirectory = previousDirectory;
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public void LoadedLibrariesAreNotDeleted()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Other systems are able to delete loaded libraries.");

        string previousDirectory = Backends.DownloadDirectory;
        string directory = Directory.CreateTempSubdirectory("sd-net-tests-").FullName;
        try
        {
            string version = Path.Combine(directory, "master-1-0123abc");
            Directory.CreateDirectory(version);
            File.WriteAllText(Path.Combine(version, "file"), "content");
            File.Copy(Path.Combine(Environment.SystemDirectory, "version.dll"), Path.Combine(version, "library.dll"));

            Backends.DownloadDirectory = directory;

            nint library = NativeLibrary.Load(Path.Combine(version, "library.dll"));
            try
            {
                Backends.DeleteOldDownloads();
                Assert.Equal(2, Directory.GetFiles(version).Length);
            }
            finally
            {
                NativeLibrary.Free(library);
            }

            Backends.DeleteOldDownloads();
            Assert.Empty(Directory.EnumerateFileSystemEntries(directory));
        }
        finally
        {
            Backends.DownloadDirectory = previousDirectory;
            Directory.Delete(directory, true);
        }
    }

    // The official library uses plugins for all devices, they have to be loaded with it
    [Fact]
    public void DevicesAreAvailable()
    {
        Device cpu = Assert.Single(StableDiffusionCpp.GetDevices(), x => x.Name == "CPU");

        Assert.NotEmpty(cpu.Description);
        Assert.Equal(cpu.Description.Trim(), cpu.Description);
        Assert.True(cpu.TotalMemory >= cpu.FreeMemory);
    }
}