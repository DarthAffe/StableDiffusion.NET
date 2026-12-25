using System.Diagnostics.CodeAnalysis;

namespace StableDiffusion.NET;

/// <summary>
/// small addition to a model, for example to change its style
/// </summary>
public sealed class Lora
{
    /// <summary>
    /// apply to the high noise model instead of the normal one
    /// </summary>
    public bool IsHighNoise { get; set; } = false;

    /// <summary>
    /// strength to apply the lora
    /// </summary>
    public float Multiplier { get; set; } = 1f;

    /// <summary>
    /// path to the lora
    /// </summary>
    public required string Path { get; init; }

    /// <summary>
    /// requires <see cref="Path" /> to be set
    /// </summary>
    public Lora() { }

    /// <summary>
    /// applied with full strength
    /// </summary>
    [SetsRequiredMembers]
    public Lora(string path)
    {
        this.Path = path;
    }
}