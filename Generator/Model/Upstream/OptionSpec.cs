using System.Collections.Generic;

namespace StableDiffusion.NET.Generator;

public sealed record OptionSpec
{
    public required string Key { get; init; }
    public required OptionType Type { get; init; }
    public required Operations Operations { get; init; }

    // Exclusive if it starts with '>'
    public string? Min { get; init; }
    public string? Max { get; init; }
    public bool Is64Bit { get; init; }

    public string? ParseFunction { get; init; }
    public bool AllowAuto { get; init; }
    public bool IsVideoTensor { get; init; }

    // Used to look up the defaults, e.g. image.sample_params.eta
    public IReadOnlyList<string> ConfigPaths { get; init; } = [];

    public string? Deprecation { get; init; }
    public string? RemovedIn { get; init; }

    public bool IsObsolete => (Deprecation != null) || (RemovedIn != null);

    public string TypeDescription
    {
        get
        {
            string type = Type.ToString().ToLowerInvariant();

            if (ParseFunction != null)
                type += $" ({ParseFunction})";

            if ((Min != null) || (Max != null))
                type += $" [{Min ?? "-"}..{Max ?? "-"}]";

            return type;
        }
    }
}