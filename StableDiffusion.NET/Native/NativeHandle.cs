using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace StableDiffusion.NET;

// The native object is released as soon as nothing uses it anymore, this can be later than the call of Dispose
internal sealed class NativeHandle : SafeHandle
{
    #region Properties & Fields

    private readonly object _owner;
    private readonly Action<nint> _free;
    private readonly Action<nint>? _cancel;

    private int _isBusy;

    private volatile bool _isDisposed;
    public bool IsDisposed => _isDisposed;

    public override bool IsInvalid => handle == nint.Zero;

    #endregion

    #region Constructors

    public NativeHandle(object owner, nint handle, Action<nint> free, Action<nint>? cancel = null)
        : base(nint.Zero, true)
    {
        this._owner = owner;
        this._free = free;
        this._cancel = cancel;

        SetHandle(handle);
    }

    #endregion

    #region Methods

    // Has to be disposed after the last access to the native object
    public NativeUsage Use()
    {
        ObjectDisposedException.ThrowIf(_isDisposed, _owner);

        bool isAdded = false;
        DangerousAddRef(ref isAdded);

        return new NativeUsage(this);
    }

    public bool TrySetBusy() => Interlocked.Exchange(ref _isBusy, 1) == 0;

    public void ResetBusy() => Volatile.Write(ref _isBusy, 0);

    // Also has to work for operations which are still running after the handle was disposed
    public void Cancel()
    {
        bool isAdded = false;
        try
        {
            DangerousAddRef(ref isAdded);
            _cancel?.Invoke(handle);
        }
        catch (ObjectDisposedException) { /* Nothing is running */ }
        finally
        {
            if (isAdded)
                DangerousRelease();
        }
    }

    protected override bool ReleaseHandle()
    {
        _free(handle);

        return true;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_isDisposed)
        {
            _isDisposed = true;
            Cancel();
        }

        base.Dispose(disposing);
    }

    #endregion
}