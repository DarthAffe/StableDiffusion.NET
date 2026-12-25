namespace StableDiffusion.NET;

public sealed partial class DiffusionModelParameter
{
    /// <summary>
    /// starting point to chain the With-methods
    /// </summary>
    public static DiffusionModelParameter Create() => new();
}