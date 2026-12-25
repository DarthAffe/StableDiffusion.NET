using System;
using JetBrains.Annotations;

namespace StableDiffusion.NET;

/// <summary>
/// sound of a video
/// </summary>
[PublicAPI]
public sealed class Audio
{
    #region Properties & Fields

    /// <summary>
    /// samples of all channels, interleaved
    /// </summary>
    public float[] Samples { get; }

    /// <summary>
    /// 1 for mono, 2 for stereo
    /// </summary>
    public int ChannelCount { get; }

    /// <summary>
    /// samples per second and channel
    /// </summary>
    public int SampleRate { get; }

    /// <summary>
    /// length of the sound
    /// </summary>
    public TimeSpan Duration => TimeSpan.FromSeconds((double)Samples.Length / ChannelCount / SampleRate);

    #endregion

    #region Constructors

    /// <summary>
    /// The samples need to be interleaved if there are multiple channels.
    /// </summary>
    public Audio(float[] samples, int channelCount, int sampleRate)
    {
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(channelCount);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sampleRate);
        if ((samples.Length % channelCount) != 0) throw new ArgumentException("The number of samples has to be a multiple of the number of channels.", nameof(samples));

        this.Samples = samples;
        this.ChannelCount = channelCount;
        this.SampleRate = sampleRate;
    }

    #endregion

    #region Methods

    internal static unsafe Audio? FromNative(Native.Types.sd_audio_t* audio)
    {
        if ((audio == null) || (audio->data == null)) return null;

        float[] samples = [.. NativeTensor.GetData<float>(audio->data)];
        int channelCount = (int)Native.sd_tensor_dim(audio->data, 0);

        return new Audio(samples, channelCount, (int)audio->sample_rate);
    }

    #endregion
}