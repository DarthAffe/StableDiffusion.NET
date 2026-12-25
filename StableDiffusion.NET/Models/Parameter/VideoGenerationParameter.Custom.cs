namespace StableDiffusion.NET;

public sealed partial class VideoGenerationParameter
{
    /// <summary>
    /// starting point to chain the With-methods
    /// </summary>
    public static VideoGenerationParameter Create() => new();

    /// <summary>
    /// only uses the prompt
    /// </summary>
    public static VideoGenerationParameter TextToVideo(string prompt) => Create().WithPrompt(prompt);
}