using System.Collections.Generic;

namespace StableDiffusion.NET.Generator;

public sealed record NativeFunction(string Name, NativeType ReturnType, IReadOnlyList<NativeParameter> Parameters, string? Section)
{
    public override string ToString() => $"{ReturnType} {Name}({string.Join(", ", Parameters)})";
}