namespace StableDiffusion.NET.Generator;

public sealed record NativeParameter(string Name, NativeType Type)
{
    public override string ToString() => $"{Type} {Name}";
}