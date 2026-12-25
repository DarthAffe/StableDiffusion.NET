using System.Collections.Generic;

namespace StableDiffusion.NET.Generator;

public sealed record ManagedEnum(string Name, string NativeName, bool IsInternal, string? NameFunction, bool HasNativeNames, IReadOnlyList<ManagedEnumMember> Members);