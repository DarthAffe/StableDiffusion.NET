using System;
using System.Linq;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using JetBrains.Annotations;

namespace StableDiffusion.NET;

/// <summary>
/// settings stored in an image- or video-file
/// </summary>
[PublicAPI]
public sealed class ImageMetadata
{
    #region Constants

    internal const string INFOTEXT_KEY = "parameters";
    internal const string SCRIPT_KEY = "dgl";

    private static readonly XNamespace XMP_NAMESPACE = "https://github.com/leejet/stable-diffusion.cpp/ns/1.0/";

    #endregion

    #region Properties & Fields

    /// <inheritdoc cref="GeneratedImage.Infotext" />
    public string? Infotext { get; }

    /// <inheritdoc cref="GeneratedImage.Script" />
    public string? Script { get; }

    #endregion

    #region Constructors

    private ImageMetadata(string? infotext, string? script)
    {
        this.Infotext = infotext;
        this.Script = script;
    }

    #endregion

    #region Methods

    internal static ImageMetadata? FromReport(string report)
    {
        using JsonDocument json = JsonDocument.Parse(report);

        string? script = GetString(json.RootElement.GetProperty("dgl"), "source");
        string? infotext = null;
        foreach (JsonElement entry in json.RootElement.GetProperty("entries").EnumerateArray())
            if (entry.TryGetProperty("data", out JsonElement data))
                infotext ??= GetInfotext(data);

        if ((infotext == null) && (script == null)) return null;

        return new ImageMetadata(infotext, script);
    }

    private static string? GetInfotext(JsonElement data)
    {
        // PNG and JPEG
        if ((GetString(data, "keyword") == INFOTEXT_KEY) || (GetString(data, "label") == INFOTEXT_KEY))
            return GetString(data, "text");

        // WebP
        if (GetString(data, "type") == "XMP")
            return GetXmpInfotext(GetString(data, "xml") ?? string.Empty);

        // JPEG and WebP created by the WebUI
        if (data.TryGetProperty("ifds", out JsonElement directories))
            return GetUserComment(directories);

        return null;
    }

    private static string? GetXmpInfotext(string xml)
    {
        // Other applications are using XMP too, it doesn't matter if their data is invalid
        try
        {
            return XDocument.Parse(xml).Descendants(XMP_NAMESPACE + INFOTEXT_KEY).FirstOrDefault()?.Value;
        }
        catch (XmlException)
        {
            return null;
        }
    }

    private static string? GetUserComment(JsonElement directories)
    {
        foreach (JsonElement directory in directories.EnumerateArray())
        {
            foreach (JsonElement tag in directory.GetProperty("tags").EnumerateArray())
                // Cameras often add an empty one
                if ((GetString(tag, "name") == "UserComment") && !string.IsNullOrWhiteSpace(GetString(tag, "value")))
                    return GetString(tag, "value");

            if (directory.TryGetProperty("children", out JsonElement children) && (GetUserComment(children) is { } comment))
                return comment;
        }

        return null;
    }

    private static string? GetString(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object) return null;
        if (!element.TryGetProperty(name, out JsonElement value)) return null;
        if (value.ValueKind != JsonValueKind.String) return null;

        return value.GetString();
    }

    #endregion
}