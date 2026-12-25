using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using HPPH;

namespace StableDiffusion.NET;

// Values which are null or the default are not set, all others are copied by the native library
// Some options are rejected by models not supporting them, even if they are set to the default
internal sealed unsafe class NativeOptions : IDisposable
{
    #region Properties & Fields

    private bool _disposed;

    public Native.Types.sd_opt_t* Handle { get; private set; }

    #endregion

    #region Constructors

    private NativeOptions(Native.Types.sd_opt_t* handle)
    {
        if (handle == null) throw StableDiffusionException.Create(Status.OutOfMemory, "Creating the options");

        this.Handle = handle;
    }

    ~NativeOptions() => Dispose();

    #endregion

    #region Methods

    public static NativeOptions CreateContext() => new(Native.sd_ctx_opt_create());
    public static NativeOptions CreateImage() => new(Native.sd_img_gen_opt_create());
    public static NativeOptions CreateVideo() => new(Native.sd_vid_gen_opt_create());
    public static NativeOptions CreateUpscaler() => new(Native.sd_upscaler_opt_create());
    public static NativeOptions CreateUpscale() => new(Native.sd_upscale_opt_create());

    public void Set(string key, object value)
    {
        switch (value)
        {
            case bool boolValue:
                SetBool(key, boolValue);
                break;

            case sbyte or byte or short or ushort or int or uint or long:
                SetInt(key, Convert.ToInt64(value, CultureInfo.InvariantCulture));
                break;

            case float floatValue:
                SetFloat(key, floatValue);
                break;

            case double doubleValue:
                SetDouble(key, doubleValue);
                break;

            case string text:
                SetString(key, text);
                break;

            case IImage image:
                SetImage(key, image);
                break;

            case IEnumerable<float> floats:
                SetFloats(key, floats);
                break;

            case IEnumerable<int> ints:
                SetInts(key, ints);
                break;

            case IEnumerable<IImage> images:
                SetImages(key, [.. images]);
                break;

            case IEnumerable<Lora> loras:
                SetLoras(key, [.. loras]);
                break;

            case IEnumerable<Embedding> embeddings:
                SetEmbeddings(key, [.. embeddings]);
                break;

            case IEnumerable<Audio> audios:
                SetAudios(key, [.. audios]);
                break;

            case IEnumerable<Video> videos:
                SetVideos(key, [.. videos]);
                break;

            case Enum:
                throw new ArgumentException($"The option '{key}' is set to an enum. Use the native name (string) of the value instead.", nameof(value));

            default:
                throw new ArgumentException($"The option '{key}' has the unsupported type '{value?.GetType().Name ?? "null"}'.", nameof(value));
        }
    }

    public void SetBool(string key, bool? value, bool? defaultValue = null)
    {
        if ((value == null) || (value == defaultValue)) return;

        ThrowIfFailed(Native.sd_opt_set_bool(Handle, key, value.Value), key);
    }

    public void SetInt(string key, long? value, long? defaultValue = null)
    {
        if ((value == null) || (value == defaultValue)) return;

        ThrowIfFailed(Native.sd_opt_set_int(Handle, key, value.Value), key);
    }

    public void SetFloat(string key, float? value, float? defaultValue = null)
    {
        if ((value == null) || (value == defaultValue)) return;

        // Casting a float to a double changes the number (0.99f becomes 0.9900000095...), which is enough to violate the limits of some options
        string text = value.Value.ToString("R", CultureInfo.InvariantCulture);
        SetDouble(key, double.Parse(text, CultureInfo.InvariantCulture));
    }

    public void SetDouble(string key, double? value)
    {
        if (value == null) return;

        ThrowIfFailed(Native.sd_opt_set_float(Handle, key, value.Value), key);
    }

    public void SetString(string key, string? value, string? defaultValue = null)
    {
        if ((value == null) || (value == defaultValue)) return;

        ThrowIfFailed(Native.sd_opt_set_string(Handle, key, value), key);
    }

    // Models are loaded when they are used the first time, an error would be reported too late
    public void SetPath(string key, string? path)
    {
        ThrowIfMissing(key, path);
        SetString(key, path);
    }

    public void SetFloats(string key, IEnumerable<float> values)
    {
        float[] array = [.. values];
        fixed (float* ptr = array)
            ThrowIfFailed(Native.sd_opt_set_floats(Handle, key, ptr, (nuint)array.Length), key);
    }

    public void SetInts(string key, IEnumerable<int> values)
    {
        int[] array = [.. values];
        fixed (int* ptr = array)
            ThrowIfFailed(Native.sd_opt_set_ints(Handle, key, ptr, (nuint)array.Length), key);
    }

    public void SetImage(string key, IImage? image)
    {
        if (image == null) return;

        using NativeTensor tensor = image.ToTensor();
        ThrowIfFailed(Native.sd_opt_set_tensor(Handle, key, tensor.Handle), key);
    }

    public void SetMask(string key, IImage? image)
    {
        if (image == null) return;

        using NativeTensor tensor = image.ToMonochromeTensor();
        ThrowIfFailed(Native.sd_opt_set_tensor(Handle, key, tensor.Handle), key);
    }

    // The frames of a video are a single tensor
    public void SetFrames(string key, IReadOnlyList<IImage> frames)
    {
        using NativeTensor tensor = frames.ToTensor();
        ThrowIfFailed(Native.sd_opt_set_tensor(Handle, key, tensor.Handle), key);
    }

    public void SetImages(string key, IReadOnlyList<IImage> images)
    {
        List<NativeTensor> tensors = [];
        Native.Types.sd_tensor_t** values = stackalloc Native.Types.sd_tensor_t*[images.Count];
        try
        {
            for (int i = 0; i < images.Count; i++)
            {
                tensors.Add(images[i].ToTensor());
                values[i] = tensors[i].Handle;
            }

            ThrowIfFailed(Native.sd_opt_set_tensors(Handle, key, values, (nuint)images.Count), key);
        }
        finally
        {
            Free(tensors);
        }
    }

    public void SetLoras(string key, IReadOnlyList<Lora> loras)
    {
        Native.Types.sd_lora_t* values = stackalloc Native.Types.sd_lora_t[loras.Count];
        new Span<Native.Types.sd_lora_t>(values, loras.Count).Clear();
        try
        {
            for (int i = 0; i < loras.Count; i++)
            {
                Lora lora = loras[i];
                values[i] = new Native.Types.sd_lora_t
                {
                    is_high_noise = (sbyte)(lora.IsHighNoise ? 1 : 0),
                    multiplier = lora.Multiplier,
                    path = (byte*)Marshal.StringToCoTaskMemUTF8(lora.Path)
                };
            }

            ThrowIfFailed(Native.sd_opt_set_loras(Handle, key, values, (nuint)loras.Count), key);
        }
        finally
        {
            for (int i = 0; i < loras.Count; i++)
                Marshal.FreeCoTaskMem((nint)values[i].path);
        }
    }

    public void SetEmbeddings(string key, IReadOnlyList<Embedding> embeddings)
    {
        Native.Types.sd_embedding_t* values = stackalloc Native.Types.sd_embedding_t[embeddings.Count];
        new Span<Native.Types.sd_embedding_t>(values, embeddings.Count).Clear();
        try
        {
            for (int i = 0; i < embeddings.Count; i++)
            {
                Embedding embedding = embeddings[i];
                ThrowIfMissing(key, embedding.Path);

                values[i] = new Native.Types.sd_embedding_t
                {
                    name = (byte*)Marshal.StringToCoTaskMemUTF8(embedding.Name),
                    path = (byte*)Marshal.StringToCoTaskMemUTF8(embedding.Path)
                };
            }

            ThrowIfFailed(Native.sd_opt_set_embeddings(Handle, key, values, (nuint)embeddings.Count), key);
        }
        finally
        {
            for (int i = 0; i < embeddings.Count; i++)
            {
                Marshal.FreeCoTaskMem((nint)values[i].name);
                Marshal.FreeCoTaskMem((nint)values[i].path);
            }
        }
    }

    public void SetAudios(string key, IReadOnlyList<Audio> audios)
    {
        List<NativeTensor> tensors = [];
        Native.Types.sd_audio_t* values = stackalloc Native.Types.sd_audio_t[audios.Count];
        try
        {
            for (int i = 0; i < audios.Count; i++)
                values[i] = ToNative(audios[i], tensors);

            ThrowIfFailed(Native.sd_opt_set_audios(Handle, key, values, (nuint)audios.Count), key);
        }
        finally
        {
            Free(tensors);
        }
    }

    public void SetVideos(string key, IReadOnlyList<Video> videos)
    {
        List<NativeTensor> tensors = [];
        Native.Types.sd_video_t* values = stackalloc Native.Types.sd_video_t[videos.Count];
        try
        {
            for (int i = 0; i < videos.Count; i++)
            {
                Video video = videos[i];

                NativeTensor frames = video.Frames.ToTensor();
                tensors.Add(frames);

                values[i] = new Native.Types.sd_video_t
                {
                    data = frames.Handle,
                    fps = video.Fps,
                    audio = video.Audio == null ? new Native.Types.sd_audio_t() : ToNative(video.Audio, tensors)
                };
            }

            ThrowIfFailed(Native.sd_opt_set_videos(Handle, key, values, (nuint)videos.Count), key);
        }
        finally
        {
            Free(tensors);
        }
    }

    private static Native.Types.sd_audio_t ToNative(Audio audio, List<NativeTensor> tensors)
    {
        NativeTensor samples = NativeTensor.Create<float>(audio.Samples, audio.ChannelCount, audio.Samples.Length / audio.ChannelCount);
        tensors.Add(samples);

        return new Native.Types.sd_audio_t
        {
            sample_rate = (uint)audio.SampleRate,
            data = samples.Handle
        };
    }

    private static void Free(List<NativeTensor> tensors)
    {
        foreach (NativeTensor tensor in tensors)
            tensor.Dispose();
    }

    // Some models consist of multiple files in a directory
    private static void ThrowIfMissing(string key, string? path)
    {
        if (string.IsNullOrEmpty(path) || File.Exists(path) || Directory.Exists(path)) return;

        throw new FileNotFoundException($"The file '{path}' used by the option '{key}' does not exist.", path);
    }

    private static void ThrowIfFailed(Status status, string key) => StableDiffusionException.ThrowIfFailed(status, $"Setting the option '{key}'");

    public void Dispose()
    {
        if (_disposed) return;

        if (Handle != null)
            Native.sd_opt_free(Handle);

        Handle = null;

        GC.SuppressFinalize(this);
        _disposed = true;
    }

    #endregion
}