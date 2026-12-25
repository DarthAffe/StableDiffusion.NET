using JetBrains.Annotations;

namespace StableDiffusion.NET;

/// <summary>
/// version of stable-diffusion.cpp for a specific kind of device
/// </summary>
[PublicAPI]
public interface IBackend
{
    /// <summary>
    /// disabled backends are never loaded automatically
    /// </summary>
    bool IsEnabled { get; set; }

    /// <summary>
    /// higher values are preferred
    /// </summary>
    public int Priority { get; set; }

    /// <summary>
    /// true if the backend is supported by this system
    /// </summary>
    bool IsAvailable { get; }

    /// <summary>
    /// name of the directory containing the local library: runtimes/[platform]/native/[PathPart]
    /// </summary>
    string PathPart { get; }
}