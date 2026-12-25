namespace StableDiffusion.NET;

/// <summary>
/// method used to create previews
/// </summary>
public enum Preview
{
    /// <summary>
    /// no previews
    /// </summary>
    None,

    /// <summary>
    /// fast approximation, does not need an additional model
    /// </summary>
    Proj,

    /// <summary>
    /// requires <see cref="DiffusionModelParameter.TaesdPath" />
    /// </summary>
    TAE,

    /// <summary>
    /// best quality, but slow
    /// </summary>
    VAE
}