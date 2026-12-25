using JetBrains.Annotations;
using System.Runtime.InteropServices;

namespace StableDiffusion.NET;

/// <summary>
/// also contains Metal on macOS
/// </summary>
[PublicAPI]
public class CpuBackend : DownloadableBackend
{
    #region Properties & Fields

    /// <inheritdoc />
    public override int Priority { get; set; } = 0;

    /// <inheritdoc />
    public override bool IsAvailable => RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                                     || RuntimeInformation.IsOSPlatform(OSPlatform.Linux)
                                     || RuntimeInformation.IsOSPlatform(OSPlatform.OSX);

    /// <inheritdoc />
    public override string PathPart => "";

    private protected override string AssetName => "cpu";

    #endregion

    #region Constructors

    internal CpuBackend()
    { }

    #endregion
}