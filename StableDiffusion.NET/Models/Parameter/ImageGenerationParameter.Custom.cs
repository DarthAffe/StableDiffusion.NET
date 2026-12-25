using System;
using HPPH;

namespace StableDiffusion.NET;

public sealed partial class ImageGenerationParameter
{
    /// <summary>
    /// starting point to chain the With-methods
    /// </summary>
    public static ImageGenerationParameter Create() => new();

    /// <summary>
    /// only uses the prompt
    /// </summary>
    public static ImageGenerationParameter TextToImage(string prompt) => Create().WithPrompt(prompt);

    /// <summary>
    /// uses the image as <see cref="InitImage" /> and its size for the result
    /// </summary>
    public static ImageGenerationParameter ImageToImage(string prompt, IImage image)
    {
        ArgumentNullException.ThrowIfNull(image);

        return Create().WithPrompt(prompt).WithInitImage(image).WithSize(image.Width, image.Height);
    }
}