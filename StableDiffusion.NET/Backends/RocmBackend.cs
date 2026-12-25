using System;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using JetBrains.Annotations;

namespace StableDiffusion.NET;

/// <summary>
/// requires ROCm or the HIP SDK to be installed
/// </summary>
[PublicAPI]
public partial class RocmBackend : DownloadableBackend
{
    #region Properties & Fields

    /// <inheritdoc />
    public override int Priority { get; set; } = 10;

    /// <inheritdoc />
    public override bool IsAvailable => (RocmVersion > 0) && (RuntimeInformation.ProcessArchitecture == Architecture.X64);

    /// <inheritdoc />
    public override string PathPart => $"rocm{RocmVersion}";

    private readonly Lazy<int> _rocmVersion = new(GetRocmMajorVersion);
    /// <summary>
    /// installed major version, -1 if there is none
    /// </summary>
    public int RocmVersion => _rocmVersion.Value;

    private protected override string AssetName => "rocm";

    #endregion

    #region Constructors

    internal RocmBackend()
    { }

    #endregion

    #region Methods

    private static int GetRocmMajorVersion()
    {
        try
        {
            string version = "";
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                string? rocmPath = Environment.GetEnvironmentVariable("HIP_PATH");
                if (rocmPath == null) return -1;

                Match match = GetWindowsVersionRegex().Match(rocmPath);
                if (match.Success)
                    version = match.Groups["version"].Value;
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            {
                string? hipconfig = ProcessHelper.RunCommand("hipconfig");
                if (hipconfig == null) return -1;

                Match match = GetLinuxVersionRegex().Match(hipconfig);
                if (match.Success)
                    version = match.Groups["version"].Value;
            }

            if (string.IsNullOrEmpty(version))
                return -1;

            version = version.Split('.')[0];
            if (int.TryParse(version, out int majorVersion))
                return majorVersion;
        }
        catch { /* No version or error */ }

        return -1;
    }

    [GeneratedRegex(@".*?\\(?<version>\d+.\d*)\\")]
    private static partial Regex GetWindowsVersionRegex();

    [GeneratedRegex(@"HIP version\s*:\s*(?<version>[\d.]+(?:-\w+)?)")]
    private static partial Regex GetLinuxVersionRegex();

    #endregion
}