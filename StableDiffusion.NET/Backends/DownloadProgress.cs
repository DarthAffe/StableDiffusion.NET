using JetBrains.Annotations;

namespace StableDiffusion.NET;

/// <param name="File">file which is currently downloaded</param>
/// <param name="DownloadedBytes">sum of all files</param>
/// <param name="TotalBytes">sum of all files</param>
[PublicAPI]
public readonly record struct DownloadProgress(string File, long DownloadedBytes, long TotalBytes)
{
    #region Properties & Fields

    /// <summary>
    /// 0 to 1
    /// </summary>
    public double Progress => (double)DownloadedBytes / TotalBytes;

    #endregion
}