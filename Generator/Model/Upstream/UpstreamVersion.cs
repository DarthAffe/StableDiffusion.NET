using System.Collections.Generic;

namespace StableDiffusion.NET.Generator;

public sealed record UpstreamVersion(string Tag, string Commit, IReadOnlyList<ReleaseAsset> Assets)
{
    public string ShortCommit => Commit[..7];
}