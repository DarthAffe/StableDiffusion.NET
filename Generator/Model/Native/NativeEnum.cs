using System.Collections.Generic;

namespace StableDiffusion.NET.Generator;

public sealed record NativeEnum(string Name, IReadOnlyList<NativeEnumMember> Members);