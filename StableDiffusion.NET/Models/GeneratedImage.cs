using System;
using System.Text.Json;
using HPPH;
using JetBrains.Annotations;

namespace StableDiffusion.NET;

/// <summary>
/// image and the settings used to generate it
/// </summary>
[PublicAPI]
public sealed class GeneratedImage
{
    #region Properties & Fields

    /// <summary>
    /// <see cref="ColorRGBA" /> if the model supports transparency, <see cref="ColorRGB" /> otherwise
    /// </summary>
    public IImage Image { get; }

    /// <summary>
    /// also set if a random one was used, -1 if it's unknown
    /// </summary>
    public long Seed { get; }

    /// <summary>
    /// all settings in the format used by the Stable Diffusion WebUI
    /// </summary>
    public string Infotext { get; }

    /// <summary>
    /// DGL-script used to generate the image, contains the paths of all models
    /// </summary>
    public string Script { get; }

    #endregion

    #region Constructors

    internal GeneratedImage(IImage image, long seed, string infotext, string script)
    {
        this.Image = image;
        this.Seed = seed;
        this.Infotext = infotext;
        this.Script = script;
    }

    #endregion

    #region Methods

    /// <summary>
    /// returns a copy of the PNG-file containing <see cref="Infotext" />, <see cref="StableDiffusionCpp.ReadMetadata" /> reads it again
    /// The script is optional since it contains the paths of all models.
    /// </summary>
    public byte[] AddMetadata(ReadOnlySpan<byte> png, bool includeScript = false)
    {
        byte[] result = PngHelper.AddText(png, ImageMetadata.INFOTEXT_KEY, Infotext);
        if (includeScript)
            result = PngHelper.AddText(result, ImageMetadata.SCRIPT_KEY, Script);

        return result;
    }

    internal static unsafe GeneratedImage FromNative(Native.Types.sd_result_t* result, int index)
    {
        IImage image = ImageHelper.ToImage(Native.sd_result_get_image(result, (nuint)index));

        string? script = Native.sd_result_get_generation_info(result, (nuint)index);
        string? metadata = Native.sd_get_generation_metadata(script);

        using JsonDocument json = JsonDocument.Parse(metadata ?? "{}");
        long seed = json.RootElement.TryGetProperty("seed", out JsonElement seedElement) ? seedElement.GetInt64() : -1;
        string? infotext = json.RootElement.TryGetProperty("infotext", out JsonElement infotextElement) ? infotextElement.GetString() : null;

        return new GeneratedImage(image, seed, infotext ?? string.Empty, script ?? string.Empty);
    }

    #endregion
}