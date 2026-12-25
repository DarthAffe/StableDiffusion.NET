using System;
using HPPH;

namespace StableDiffusion.NET;

/// <summary>
/// arguments of <see cref="DiffusionModel.Preview" />
/// </summary>
public sealed class StableDiffusionPreviewEventArgs(int step, bool isNoisy, Image<ColorRGB>[] frames) : EventArgs
{
    #region Properties & Fields

    /// <summary>
    /// number of finished steps
    /// </summary>
    public int Step { get; } = step;

    /// <summary>
    /// true if the frames still contain the noise of the current step
    /// </summary>
    public bool IsNoisy { get; } = isNoisy;

    /// <summary>
    /// a single one when generating images
    /// </summary>
    public Image<ColorRGB>[] Frames { get; } = frames;

    /// <summary>
    /// the first frame
    /// </summary>
    public Image<ColorRGB> Image => Frames[0];

    #endregion
}