namespace StableDiffusion.NET.Generator;

public sealed record ManagedProperty
{
    public required OptionSpec Spec { get; init; }
    public required string Name { get; init; }
    public required string Type { get; init; }
    public string? ItemType { get; init; }
    public bool IsSingleItem { get; init; }
    public string? Doc { get; init; }

    // Only set if there is a fixed one, the property is nullable otherwise
    public string? Default { get; init; }
    public string? NativeDefault { get; init; }

    public required string With { get; init; }
    public bool IsMask { get; init; }
    public ManagedEnum? Enum { get; init; }

    public bool IsImage => (Type == "IImage?") || (ItemType == "IImage");
    public bool IsValueType => (Enum != null) || Spec.Type is OptionType.Bool or OptionType.Int or OptionType.Float;
    public bool IsPath => Spec.Key.EndsWith("_path");
}