using System.Collections.Generic;

namespace StableDiffusion.NET.Generator;

public sealed record NativeDelegate(string Name, NativeType ReturnType, IReadOnlyList<NativeParameter> Parameters);