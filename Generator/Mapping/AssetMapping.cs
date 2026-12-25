using System.Collections.Generic;

namespace StableDiffusion.NET.Generator;

public sealed class AssetMapping
{
    public required string File { get; init; }
    public required string Backend { get; init; }
    public required List<string> Platforms { get; init; }
}