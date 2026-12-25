namespace StableDiffusion.NET;

internal sealed record NativeReleaseAsset(string Backend, string[] Platforms, string Name, long Size, string Sha256);