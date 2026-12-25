using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace StableDiffusion.NET.Generator;

public sealed class Mapping
{
    #region Properties & Fields

    private static readonly JsonSerializerOptions JSON_OPTIONS = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public Dictionary<string, string> Operations { get; init; } = [];
    public Dictionary<string, string> Words { get; init; } = [];
    public Dictionary<string, string> Names { get; init; } = [];
    public Dictionary<string, string> OptionEnums { get; init; } = [];
    public List<string> ModelDefaults { get; init; } = [];
    public List<string> PublicEnums { get; init; } = [];
    public List<AssetMapping> Assets { get; init; } = [];

    #endregion

    #region Methods

    public static Mapping Load(string path)
        => JsonSerializer.Deserialize<Mapping>(File.ReadAllText(path), JSON_OPTIONS) ?? throw new GeneratorException("mapping.json is empty.");

    #endregion
}