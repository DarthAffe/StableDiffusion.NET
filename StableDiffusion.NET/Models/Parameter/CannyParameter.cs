using HPPH;
using JetBrains.Annotations;

namespace StableDiffusion.NET;

/// <summary>
/// settings of <see cref="StableDiffusionCpp.PreprocessCanny" />
/// </summary>
[PublicAPI]
public sealed class CannyParameter
{
    /// <summary>
    /// the image to process
    /// </summary>
    public IImage? Image { get; set; } = null;

    /// <summary>
    /// fraction of the strongest edge above which edges are always kept
    /// </summary>
    public float HighThreshold { get; set; } = 0.08f;

    /// <summary>
    /// fraction of the high threshold below which edges are removed
    /// Edges in between are only kept if they are connected to a strong one.
    /// </summary>
    public float LowThreshold { get; set; } = 0.08f;

    /// <summary>
    /// temporary value of edges between the thresholds, has to be different from <see cref="Strong" />
    /// </summary>
    public float Weak { get; set; } = 0.8f;

    /// <summary>
    /// brightness of the edges (0-1)
    /// </summary>
    public float Strong { get; set; } = 1.0f;

    /// <summary>
    /// swap black and white
    /// </summary>
    public bool Inverse { get; set; } = false;
    
    /// <summary>
    /// uses the default values
    /// </summary>
    public static CannyParameter Create() => new();
}