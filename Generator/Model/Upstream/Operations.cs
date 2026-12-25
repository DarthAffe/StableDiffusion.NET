using System;

namespace StableDiffusion.NET.Generator;

[Flags]
public enum Operations
{
    None = 0,
    Context = 1 << 0,
    Image = 1 << 1,
    Video = 1 << 2,
    Upscaler = 1 << 3,
    Upscale = 1 << 4
}