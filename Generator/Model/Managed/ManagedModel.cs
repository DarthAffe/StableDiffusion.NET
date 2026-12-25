using System.Collections.Generic;

namespace StableDiffusion.NET.Generator;

public sealed record ManagedModel(IReadOnlyList<ManagedClass> Roots,
                                  IReadOnlyList<ManagedClass> Groups,
                                  IReadOnlyList<ManagedEnum> Enums,
                                  IReadOnlyList<ManagedAsset> Assets,
                                  IReadOnlyList<string> MissingAssets,
                                  IReadOnlyList<string> UnusedAssets);