using System.Collections.Generic;

namespace StableDiffusion.NET.Generator;

public sealed record ManagedAsset(string Backend, IReadOnlyList<string> Platforms, ReleaseAsset Asset);