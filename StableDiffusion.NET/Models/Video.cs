using System;
using HPPH;
using JetBrains.Annotations;

namespace StableDiffusion.NET;

/// <summary>
/// frames with optional sound
/// </summary>
[PublicAPI]
public sealed class Video
{
    #region Properties & Fields

    /// <summary>
    /// all frames need to have the same size
    /// </summary>
    public IImage[] Frames { get; }

    /// <summary>
    /// frames per second
    /// </summary>
    public int Fps { get; }

    /// <summary>
    /// null if there is no sound
    /// </summary>
    public Audio? Audio { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// fps is the number of frames per second, the audio is optional
    /// </summary>
    public Video(IImage[] frames, int fps, Audio? audio = null)
    {
        ArgumentNullException.ThrowIfNull(frames);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(fps);

        this.Frames = frames;
        this.Fps = fps;
        this.Audio = audio;
    }

    #endregion

    #region Methods

    // The native library would create an additional copy of all frames if the video is read at once
    internal static unsafe Video FromNative(Native.Types.sd_result_t* result)
    {
        IImage[] frames = new IImage[(int)Native.sd_result_get_image_count(result)];
        if (frames.Length == 0) throw new StableDiffusionException(Status.GenerationFailed, "The generation did not return a video.");

        for (int i = 0; i < frames.Length; i++)
            frames[i] = ImageHelper.ToImage(Native.sd_result_get_image(result, (nuint)i));

        return new Video(frames, Native.sd_result_get_fps(result), Audio.FromNative(Native.sd_result_get_audio(result)));
    }

    #endregion
}