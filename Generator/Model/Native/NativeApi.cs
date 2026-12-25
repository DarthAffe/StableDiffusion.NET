using System.Collections.Generic;

namespace StableDiffusion.NET.Generator;

public sealed record NativeApi(IReadOnlyList<NativeConstant> Constants,
                               IReadOnlyList<NativeAlias> Aliases,
                               IReadOnlyList<NativeEnum> Enums,
                               IReadOnlyList<NativeStruct> Structs,
                               IReadOnlyList<string> Handles,
                               IReadOnlyList<NativeDelegate> Delegates,
                               IReadOnlyList<NativeFunction> Functions);