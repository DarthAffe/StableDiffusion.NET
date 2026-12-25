using System;
using System.Threading;
using System.Threading.Tasks;
using JetBrains.Annotations;

namespace StableDiffusion.NET;

/// <summary>
/// runs scripts written in DGL, the scripting language of stable-diffusion.cpp
/// </summary>
[PublicAPI]
public sealed unsafe class DglContext : IDisposable
{
    #region Properties & Fields

    private readonly bool _isShared;

    private readonly NativeHandle _handle;
    private readonly ProgressHandler _progressHandler;

    private readonly Native.Types.sd_dgl_ctx_t* _ctx;

    #endregion

    #region Events

    /// <summary>
    /// raised on the thread running the script
    /// </summary>
    public event EventHandler<StableDiffusionProgressEventArgs>? Progress
    {
        add => _progressHandler.Progress += value;
        remove => _progressHandler.Progress -= value;
    }

    /// <summary>
    /// raised on the thread running the script, requires <see cref="EnablePreview" />
    /// </summary>
    public event EventHandler<StableDiffusionPreviewEventArgs>? Preview
    {
        add => _progressHandler.Preview += value;
        remove => _progressHandler.Preview -= value;
    }

    #endregion

    #region Constructors

    /// <summary>
    /// Loaded models are reused by the following scripts if they are kept, otherwise they are released after their last use.
    /// </summary>
    public DglContext(bool keepModels = true)
        : this(null, keepModels ? Native.sd_dgl_ctx_create() : Native.sd_dgl_ctx_create_once())
    { }

    // The context belongs to a model if there already is a handle
    internal DglContext(NativeHandle? handle, Native.Types.sd_dgl_ctx_t* ctx)
    {
        if (ctx == null) throw StableDiffusionException.Create(Status.OutOfMemory, "Creating the DGL-context");

        this._ctx = ctx;

        _isShared = handle != null;
        _handle = handle ?? new NativeHandle(this, (nint)ctx, x => Native.sd_dgl_ctx_free((Native.Types.sd_dgl_ctx_t*)x), x => Native.sd_dgl_ctx_cancel((Native.Types.sd_dgl_ctx_t*)x));
        _progressHandler = new ProgressHandler(this, _handle, (callback, options) => Native.sd_dgl_ctx_set_progress_callback(_ctx, callback, null, options));
    }

    #endregion

    #region Methods

    /// <summary>
    /// throws if the script is invalid or does not match the inputs, no models are loaded
    /// </summary>
    public static void Check(string source, params DglInput[] inputs)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(inputs);

        using NativeDglInputs nativeInputs = new(inputs);

        Status status = Native.sd_dgl_check_inputs(source, nativeInputs.Handle, nativeInputs.Count);
        StableDiffusionException.ThrowIfFailed(status, "Checking the script");
    }

    /// <summary>
    /// Each parameter of the main-function needs an input.
    /// </summary>
    public DglResult Run(string source, params DglInput[] inputs) => Run(source, inputs, CancellationToken.None);

    /// <inheritdoc cref="Run(string, DglInput[])" />
    public Task<DglResult> RunAsync(string source, DglInput[] inputs, CancellationToken cancellationToken = default)
        => TaskHelper.RunAsync(() => Run(source, inputs, cancellationToken), cancellationToken);

    internal DglResult Run(string source, DglInput[] inputs, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(inputs);

        using NativeOperation _ = _progressHandler.StartOperation(cancellationToken);
        using NativeDglInputs nativeInputs = new(inputs);

        Status status = Native.sd_dgl_run(_ctx, source, nativeInputs.Handle, nativeInputs.Count, out Native.Types.sd_dgl_result_t* result);
        StableDiffusionException.ThrowIfFailed(status, "Running the script");

        return new DglResult(result);
    }

    /// <summary>
    /// sets a native option, e.g. max_vram or n_threads
    /// </summary>
    public void Set(string key, string value)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(value);

        using NativeUsage _ = _handle.Use();

        if (!Native.sd_dgl_ctx_set(_ctx, key, value))
            throw StableDiffusionException.Create(Status.InvalidArgument, $"Setting '{key}'");
    }

    /// <summary>
    /// used for all following scripts, <see cref="NET.Preview.None" /> to disable it
    /// interval is the number of steps between previews, 0 for a single one after the last step of the first pass.
    /// <see cref="NET.Preview.TAE" /> and <see cref="NET.Preview.VAE" /> need a decoder provided by the script.
    /// </summary>
    public void EnablePreview(Preview mode, int interval = 1, bool denoised = true, bool noisy = false) => _progressHandler.EnablePreview(mode, interval, denoised, noisy);

    /// <summary>
    /// releases all kept models, they are loaded again when needed
    /// </summary>
    public void UnloadModels()
    {
        using NativeUsage _ = _handle.Use();

        StableDiffusionException.ThrowIfFailed(Native.sd_dgl_ctx_unload_models(_ctx), "Unloading the models");
    }

    /// <summary>
    /// can be called from any thread, the script throws an <see cref="OperationCanceledException" />
    /// </summary>
    public void Cancel()
    {
        using NativeUsage _ = _handle.Use();

        StableDiffusionException.ThrowIfFailed(Native.sd_dgl_ctx_cancel(_ctx), "Cancelling the script");
    }

    /// <summary>
    /// cancels a running script, does nothing if the context belongs to a <see cref="DiffusionModel" />
    /// </summary>
    public void Dispose()
    {
        if (_isShared) return;

        _handle.Dispose();
    }

    #endregion
}