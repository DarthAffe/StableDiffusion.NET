using HPPH;
using JetBrains.Annotations;
using System;
using System.Threading.Tasks;

namespace StableDiffusion.NET;

/// <summary>
/// increases the size of images
/// </summary>
[PublicAPI]
public sealed unsafe class UpscaleModel : IDisposable
{
    #region Properties & Fields

    /// <summary>
    /// changes have no effect after the model is created
    /// </summary>
    public UpscaleModelParameter ModelParameter { get; }

    private readonly NativeHandle _handle;
    private readonly ProgressHandler _progressHandler;

    private readonly Native.Types.sd_upscaler_t* _ctx;

    /// <summary>
    /// factor of a single pass, defined by the model
    /// </summary>
    public int Scale
    {
        get
        {
            using NativeUsage _ = _handle.Use();

            return Native.sd_upscaler_get_scale(_ctx);
        }
    }

    #endregion

    #region Events

    /// <summary>
    /// raised on the thread running the upscaling
    /// </summary>
    public event EventHandler<StableDiffusionProgressEventArgs>? Progress
    {
        add => _progressHandler.Progress += value;
        remove => _progressHandler.Progress -= value;
    }

    #endregion

    #region Constructors

    /// <summary>
    /// loads the model
    /// </summary>
    public UpscaleModel(UpscaleModelParameter modelParameter)
    {
        ArgumentNullException.ThrowIfNull(modelParameter, nameof(modelParameter));

        modelParameter.Validate();

        this.ModelParameter = modelParameter;

        using NativeOptions options = NativeOptions.CreateUpscaler();
        modelParameter.Write(options);

        Status status = Native.sd_upscaler_create(options.Handle, out _ctx);
        StableDiffusionException.ThrowIfFailed(status, "Initializing the upscale-model");

        _handle = new NativeHandle(this, (nint)_ctx, x => Native.sd_upscaler_free((Native.Types.sd_upscaler_t*)x));
        _progressHandler = new ProgressHandler(this, _handle, (callback, progressOptions) => Native.sd_upscaler_set_progress_callback(_ctx, callback, null, progressOptions));
    }

    #endregion

    #region Methods

    /// <summary>
    /// Each repeat multiplies the size by <see cref="Scale" />.
    /// </summary>
    public Image<ColorRGB> Upscale(IImage image, int repeats = 1)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(repeats);

        using NativeOperation _ = _progressHandler.StartOperation();
        using NativeOptions options = NativeOptions.CreateUpscale();
        options.SetImage("image", image);
        options.SetInt("repeats", repeats);

        Status status = Native.sd_upscale(_ctx, options.Handle, out Native.Types.sd_result_t* result);
        StableDiffusionException.ThrowIfFailed(status, "Upscaling the image");

        try
        {
            return ImageHelper.ToImage(Native.sd_result_get_image(result, 0)).ToRGB();
        }
        finally
        {
            Native.sd_result_free(result);
        }
    }

    /// <summary>
    /// Each repeat multiplies the size by <see cref="Scale" />. stable-diffusion.cpp is not able to cancel it.
    /// </summary>
    public Task<Image<ColorRGB>> UpscaleAsync(IImage image, int repeats = 1) => TaskHelper.RunAsync(() => Upscale(image, repeats));

    /// <summary>
    /// The memory is freed as soon as a running operation is finished.
    /// </summary>
    public void Dispose() => _handle.Dispose();

    #endregion
}