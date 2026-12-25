using System.Diagnostics.CodeAnalysis;

namespace StableDiffusion.NET;

/// <summary>
/// textual inversion, only supported by SD 1.x, SD 2.x and SDXL
/// </summary>
public sealed class Embedding
{
    /// <summary>
    /// trigger word used in the prompt
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// path to the embedding
    /// </summary>
    public required string Path { get; init; }

    /// <summary>
    /// requires <see cref="Name" /> and <see cref="Path" /> to be set
    /// </summary>
    public Embedding() { }

    /// <summary>
    /// uses the name as trigger word in the prompt
    /// </summary>
    [SetsRequiredMembers]
    public Embedding(string name, string path)
    {
        this.Name = name;
        this.Path = path;
    }
}