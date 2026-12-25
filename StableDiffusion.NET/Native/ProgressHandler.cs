using System;
using System.Runtime.InteropServices;
using System.Threading;
using HPPH;

namespace StableDiffusion.NET;

internal sealed unsafe class ProgressHandler
{
    #region Properties & Fields

    private readonly object _sender;
    private readonly NativeHandle _handle;
    private readonly RegisterCallback _register;
    private readonly Native.sd_generation_progress_cb_t _progressCallback; // The delegate can be collected if it's not stored!

    private NativeOperation? _operation;

    private Preview _previewMode = NET.Preview.None;
    private int _previewInterval;
    private bool _previewDenoised;
    private bool _previewNoisy;

    #endregion

    #region Events

    public event EventHandler<StableDiffusionProgressEventArgs>? Progress;
    public event EventHandler<StableDiffusionPreviewEventArgs>? Preview;

    #endregion

    #region Constructors

    public ProgressHandler(object sender, NativeHandle handle, RegisterCallback register)
    {
        this._sender = sender;
        this._handle = handle;
        this._register = register;

        _progressCallback = OnNativeProgress;
    }

    #endregion

    #region Methods

    public void EnablePreview(Preview mode, int interval, bool denoised, bool noisy)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(interval);
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode));

        _previewMode = mode;
        _previewInterval = interval;
        _previewDenoised = denoised;
        _previewNoisy = noisy;
    }

    // The operation is running until it's disposed
    public NativeOperation StartOperation(CancellationToken cancellationToken = default)
    {
        NativeOperation operation = new(_handle, this, cancellationToken);
        try
        {
            Register();
        }
        catch
        {
            operation.Dispose();
            throw;
        }

        _operation = operation;

        return operation;
    }

    // Always needed, the native library writes the progress to the console if there is no callback
    private void Register()
    {
        bool isPreviewEnabled = (Preview != null) && (_previewMode != NET.Preview.None);

        Preview mode = isPreviewEnabled ? _previewMode : NET.Preview.None;
        nint modePtr = Marshal.StringToCoTaskMemUTF8(mode.ToNativeName());
        try
        {
            Native.Types.sd_preview_options_t previewOptions = new()
            {
                mode = (byte*)modePtr,
                interval = _previewInterval,
                denoised = (sbyte)(isPreviewEnabled && _previewDenoised ? 1 : 0),
                noisy = (sbyte)(isPreviewEnabled && _previewNoisy ? 1 : 0)
            };

            Native.Types.sd_progress_options_t options = new()
            {
                console_progress = 0,
                preview = previewOptions
            };

            StableDiffusionException.ThrowIfFailed(_register(_progressCallback, &options), "Registering the progress-callback");
        }
        finally
        {
            Marshal.FreeCoTaskMem(modePtr);
        }
    }

    private void OnNativeProgress(Native.Types.sd_generation_progress_t* progress, void* data)
    {
        // An exception would end in native code and crash the process
        try
        {
            _operation?.RepeatCancellation();

            if ((Progress == null) && (Preview == null)) return;

            string stage = ToManaged(progress->stage);

            Native.Types.sd_sampling_progress_t sampling = new();
            if ((stage == "sampling") && (progress->stage_data != null))
                sampling = *(Native.Types.sd_sampling_progress_t*)progress->stage_data;

            Native.Types.sd_loading_progress_t loading = new();
            if ((stage == "loading") && (progress->stage_data != null))
                loading = *(Native.Types.sd_loading_progress_t*)progress->stage_data;

            OnProgress(new StableDiffusionProgressEventArgs(stage,
                                                            ToManaged(progress->detail),
                                                            ToManaged(progress->unit),
                                                            progress->completed,
                                                            progress->total,
                                                            sampling.step_seconds + loading.elapsed_seconds,
                                                            sampling.sample_pass,
                                                            (long)loading.bytes_processed));

            OnPreview((int)progress->completed, sampling.noisy, true);
            OnPreview((int)progress->completed, sampling.denoised, false);
        }
        catch { /**/ }
    }

    private void OnProgress(StableDiffusionProgressEventArgs args)
    {
        try
        {
            Progress?.Invoke(_sender, args);
        }
        catch { /**/ }
    }

    private void OnPreview(int step, Native.Types.sd_progress_frames_t frames, bool isNoisy)
    {
        if (Preview == null) return;
        if ((frames.frame_count <= 0) || (frames.frames == null)) return;

        Image<ColorRGB>[] images = new Image<ColorRGB>[frames.frame_count];
        for (int i = 0; i < images.Length; i++)
            images[i] = ImageHelper.ToImage(frames.frames[i]).ToRGB();

        Preview?.Invoke(_sender, new StableDiffusionPreviewEventArgs(step, isNoisy, images));
    }

    private static string ToManaged(byte* text) => Marshal.PtrToStringUTF8((nint)text) ?? string.Empty;

    #endregion

    public delegate Status RegisterCallback(Native.sd_generation_progress_cb_t callback, Native.Types.sd_progress_options_t* options);
}