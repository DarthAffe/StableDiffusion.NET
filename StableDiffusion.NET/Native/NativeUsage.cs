using System;

namespace StableDiffusion.NET;

internal readonly struct NativeUsage(NativeHandle handle) : IDisposable
{
    public void Dispose() => handle.DangerousRelease();
}