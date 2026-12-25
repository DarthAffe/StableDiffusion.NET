using System;
using JetBrains.Annotations;

namespace StableDiffusion.NET;

/// <summary>
/// The values can't be used after disposing the result.
/// </summary>
[PublicAPI]
public sealed unsafe class DglResult : IDisposable
{
    #region Properties & Fields

    private readonly NativeHandle _handle;

    /// <summary>
    /// can only be used until the result is disposed
    /// </summary>
    public DglValue Root { get; }

    #endregion

    #region Constructors

    internal DglResult(Native.Types.sd_dgl_result_t* result)
    {
        _handle = new NativeHandle(this, (nint)result, x => Native.sd_dgl_result_free((Native.Types.sd_dgl_result_t*)x));

        Root = new DglValue(_handle, Native.sd_dgl_result_root(result));
    }

    #endregion

    #region Methods

    /// <summary>
    /// releases all values
    /// </summary>
    public void Dispose() => _handle.Dispose();

    #endregion
}