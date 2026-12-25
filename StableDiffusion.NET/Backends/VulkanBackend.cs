using System;
using System.Runtime.InteropServices;
using JetBrains.Annotations;

namespace StableDiffusion.NET;

/// <summary>
/// requires a driver supporting Vulkan
/// </summary>
[PublicAPI]
public class VulkanBackend : DownloadableBackend
{
    #region Properties & Fields

    /// <inheritdoc />
    public override int Priority { get; set; } = 5;

    private readonly Lazy<bool> _isVulkanInstalled = new(CheckVulkan);

    /// <inheritdoc />
    public override bool IsAvailable => (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                                      || RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
                                     && (RuntimeInformation.ProcessArchitecture == Architecture.X64)
                                     && _isVulkanInstalled.Value;

    /// <inheritdoc />
    public override string PathPart => "vulkan";

    private protected override string AssetName => "vulkan";

    #endregion

    #region Constructors

    internal VulkanBackend()
    { }

    #endregion

    #region Methods

    private static bool CheckVulkan() => Native.CanLoad(RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "vulkan-1.dll" : "libvulkan.so.1");

    #endregion
}