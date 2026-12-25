using HPPH;
using JetBrains.Annotations;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace StableDiffusion.NET;

/// <summary>
/// generates images and videos, only a single generation can run at a time
/// </summary>
[PublicAPI]
public sealed unsafe class DiffusionModel : IDisposable
{
    #region Properties & Fields

    /// <summary>
    /// changes have no effect after the model is created
    /// </summary>
    public DiffusionModelParameter ModelParameter { get; }

    private readonly NativeHandle _handle;
    private readonly ProgressHandler _progressHandler;

    private readonly Native.Types.sd_ctx_t* _ctx;

    /// <summary>
    /// family detected by stable-diffusion.cpp, e.g. "SDXL" or "Flux", "Unknown" if the model can't be read
    /// </summary>
    public string ModelFamily
    {
        get
        {
            using NativeUsage _ = _handle.Use();

            return Native.sd_get_model_version_name(_ctx) ?? "Unknown";
        }
    }

    /// <summary>
    /// true if the model is able to generate images
    /// </summary>
    public bool SupportsImageGeneration
    {
        get
        {
            using NativeUsage _ = _handle.Use();

            return Native.sd_ctx_supports_image_generation(_ctx);
        }
    }

    /// <summary>
    /// true if the model is able to generate videos
    /// </summary>
    public bool SupportsVideoGeneration
    {
        get
        {
            using NativeUsage _ = _handle.Use();

            return Native.sd_ctx_supports_video_generation(_ctx);
        }
    }

    /// <summary>
    /// shares the loaded components with this model, can only be used while the model is not generating
    /// </summary>
    public DglContext DglContext
    {
        get
        {
            using NativeUsage _ = _handle.Use();

            return field ??= new DglContext(_handle, Native.sd_ctx_get_dgl_ctx(_ctx));
        }
    }

    #endregion

    #region Events

    /// <summary>
    /// raised on the thread running the generation
    /// </summary>
    public event EventHandler<StableDiffusionProgressEventArgs>? Progress
    {
        add => _progressHandler.Progress += value;
        remove => _progressHandler.Progress -= value;
    }

    /// <summary>
    /// raised on the thread running the generation, requires <see cref="EnablePreview" />
    /// </summary>
    public event EventHandler<StableDiffusionPreviewEventArgs>? Preview
    {
        add => _progressHandler.Preview += value;
        remove => _progressHandler.Preview -= value;
    }

    #endregion

    #region Constructors

    /// <summary>
    /// The model is loaded on first use, call <see cref="Preload()" /> to do it earlier.
    /// </summary>
    public DiffusionModel(DiffusionModelParameter modelParameter)
    {
        ArgumentNullException.ThrowIfNull(modelParameter, nameof(modelParameter));

        modelParameter.Validate();

        this.ModelParameter = modelParameter;

        using NativeOptions options = NativeOptions.CreateContext();
        modelParameter.Write(options);

        Status status = Native.sd_ctx_create(options.Handle, out _ctx);
        StableDiffusionException.ThrowIfFailed(status, "Initializing the diffusion-model");

        _handle = new NativeHandle(this, (nint)_ctx, x => Native.sd_ctx_free((Native.Types.sd_ctx_t*)x), x => CancelAll((Native.Types.sd_ctx_t*)x));
        _progressHandler = new ProgressHandler(this, _handle, (callback, progressOptions) => Native.sd_ctx_set_progress_callback(_ctx, callback, null, progressOptions));
    }

    #endregion

    #region Methods

    /// <summary>
    /// loads the model now instead of on first use, not possible if <see cref="DiffusionModelParameter.RunOnce" /> is set
    /// </summary>
    public void Preload() => Preload(CancellationToken.None);

    /// <inheritdoc cref="Preload()" />
    public Task PreloadAsync(CancellationToken cancellationToken = default) => TaskHelper.RunAsync(() => Preload(cancellationToken), cancellationToken);

    private void Preload(CancellationToken cancellationToken)
    {
        using NativeOperation _ = _progressHandler.StartOperation(cancellationToken);

        Status status = Native.sd_ctx_preload_models(_ctx);
        StableDiffusionException.ThrowIfFailed(status, "Loading the diffusion-model");
    }

    /// <summary>
    /// frees the memory used by the model, it's loaded again when needed
    /// </summary>
    public void Unload()
    {
        using NativeUsage _ = _handle.Use();

        Status status = Native.sd_dgl_ctx_unload_models(Native.sd_ctx_get_dgl_ctx(_ctx));
        StableDiffusionException.ThrowIfFailed(status, "Unloading the diffusion-model");
    }

    /// <summary>
    /// used for all following generations, <see cref="NET.Preview.None" /> to disable it
    /// interval is the number of steps between previews, 0 for a single one after the last step of the first pass.
    /// </summary>
    public void EnablePreview(Preview mode, int interval = 1, bool denoised = true, bool noisy = false) => _progressHandler.EnablePreview(mode, interval, denoised, noisy);

    /// <summary>
    /// only returns the first image, use <see cref="GenerateImages(ImageGenerationParameter)" /> for batches or to get the seed
    /// </summary>
    public Image<ColorRGB> GenerateImage(ImageGenerationParameter parameter) => GenerateImages(parameter)[0].Image.ToRGB();

    /// <summary>
    /// only returns the first image, use <see cref="GenerateImagesAsync" /> for batches or to get the seed
    /// </summary>
    public Task<Image<ColorRGB>> GenerateImageAsync(ImageGenerationParameter parameter, CancellationToken cancellationToken = default)
        => TaskHelper.RunAsync(() => GenerateImages(parameter, cancellationToken)[0].Image.ToRGB(), cancellationToken);

    /// <summary>
    /// returns all images of the batch together with their seeds
    /// </summary>
    public GeneratedImage[] GenerateImages(ImageGenerationParameter parameter) => GenerateImages(parameter, CancellationToken.None);

    /// <inheritdoc cref="GenerateImages(ImageGenerationParameter)" />
    public Task<GeneratedImage[]> GenerateImagesAsync(ImageGenerationParameter parameter, CancellationToken cancellationToken = default)
        => TaskHelper.RunAsync(() => GenerateImages(parameter, cancellationToken), cancellationToken);

    private GeneratedImage[] GenerateImages(ImageGenerationParameter parameter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(parameter);

        using NativeOperation _ = _progressHandler.StartOperation(cancellationToken);
        using NativeOptions options = NativeOptions.CreateImage();
        parameter.Write(options);

        Status status = Native.sd_generate_image(_ctx, options.Handle, out Native.Types.sd_result_t* result);
        StableDiffusionException.ThrowIfFailed(status, "Generating the image");

        try
        {
            GeneratedImage[] images = new GeneratedImage[(int)Native.sd_result_get_image_count(result)];
            if (images.Length == 0) throw new StableDiffusionException(Status.GenerationFailed, "The generation did not return an image.");

            for (int i = 0; i < images.Length; i++)
                images[i] = GeneratedImage.FromNative(result, i);

            return images;
        }
        finally
        {
            Native.sd_result_free(result);
        }
    }

    /// <summary>
    /// The audio is null if the model does not generate any.
    /// </summary>
    public Video GenerateVideo(VideoGenerationParameter parameter) => GenerateVideo(parameter, CancellationToken.None);

    /// <inheritdoc cref="GenerateVideo(VideoGenerationParameter)" />
    public Task<Video> GenerateVideoAsync(VideoGenerationParameter parameter, CancellationToken cancellationToken = default)
        => TaskHelper.RunAsync(() => GenerateVideo(parameter, cancellationToken), cancellationToken);

    private Video GenerateVideo(VideoGenerationParameter parameter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(parameter);

        using NativeOperation _ = _progressHandler.StartOperation(cancellationToken);
        using NativeOptions options = NativeOptions.CreateVideo();
        parameter.Write(options);

        Status status = Native.sd_generate_video(_ctx, options.Handle, out Native.Types.sd_result_t* result);
        StableDiffusionException.ThrowIfFailed(status, "Generating the video");

        try
        {
            return Video.FromNative(result);
        }
        finally
        {
            Native.sd_result_free(result);
        }
    }

    /// <summary>
    /// can be called from any thread, the generation throws an <see cref="OperationCanceledException" /> if there are no finished images to return
    /// </summary>
    public void Cancel(CancelMode mode = CancelMode.All)
    {
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode));

        using NativeUsage _ = _handle.Use();

        Native.sd_cancel_generation(_ctx, mode);
    }

    // Scripts using the context of the model are not cancelled by sd_cancel_generation
    private static void CancelAll(Native.Types.sd_ctx_t* ctx)
    {
        Native.sd_cancel_generation(ctx, CancelMode.All);
        Native.sd_dgl_ctx_cancel(Native.sd_ctx_get_dgl_ctx(ctx));
    }

    /// <summary>
    /// cancels a running generation, the memory is freed as soon as it stopped
    /// </summary>
    public void Dispose() => _handle.Dispose();

    #endregion
}