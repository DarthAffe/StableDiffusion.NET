using System.Collections.Generic;

namespace StableDiffusion.NET.Generator;

public sealed record NativeStruct(string Name, bool IsUnion, int Size, IReadOnlyList<NativeField> Fields, IReadOnlyList<NativeStruct> NestedTypes);