using JetBrains.Annotations;

namespace StableDiffusion.NET;

/// <param name="Name">used by options like <see cref="DiffusionModelParameter.Backend" />, e.g. CUDA0</param>
/// <param name="Description">name of the hardware</param>
/// <param name="FreeMemory">bytes, 0 if it's unknown</param>
/// <param name="TotalMemory">bytes, 0 if it's unknown</param>
[PublicAPI]
public sealed record Device(string Name, string Description, long FreeMemory, long TotalMemory);