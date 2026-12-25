using System;
using System.Threading;

namespace StableDiffusion.NET;

// Only a single one can run at a time
internal sealed class NativeOperation : IDisposable
{
    #region Properties & Fields

    private readonly NativeHandle _handle;
    private readonly NativeUsage _usage;

    // ReSharper disable once NotAccessedField.Local - It is important, the callback can be collected if it's not referenced!
    private readonly ProgressHandler _progressHandler;

    private readonly CancellationToken _cancellationToken;
    private readonly CancellationTokenRegistration _registration;

    #endregion

    #region Constructors

    public NativeOperation(NativeHandle handle, ProgressHandler progressHandler, CancellationToken cancellationToken)
    {
        this._handle = handle;
        this._progressHandler = progressHandler;
        this._cancellationToken = cancellationToken;

        _usage = handle.Use();
        if (!handle.TrySetBusy())
        {
            _usage.Dispose();
            throw StableDiffusionException.CreateBusy();
        }

        _registration = cancellationToken.Register(handle.Cancel);
    }

    #endregion

    #region Methods

    // The native library ignores requests until it's really running
    public void RepeatCancellation()
    {
        if (_cancellationToken.IsCancellationRequested || _handle.IsDisposed)
            _handle.Cancel();
    }

    public void Dispose()
    {
        _registration.Dispose();
        _handle.ResetBusy();
        _usage.Dispose();
    }

    #endregion
}