using System;

namespace StableDiffusion.NET;

/// <summary>
/// arguments of <see cref="DiffusionModel.Progress" />
/// </summary>
public class StableDiffusionProgressEventArgs(string stage, string detail, string unit, long step, long steps, float time, int samplePass, long bytesProcessed) : EventArgs
{
    #region Properties & Fields

    /// <summary>
    /// current operation, e.g. loading or sampling
    /// </summary>
    public string Stage { get; } = stage;

    /// <summary>
    /// additional information, empty for most stages
    /// </summary>
    public string Detail { get; } = detail;

    /// <summary>
    /// unit of the steps
    /// </summary>
    public string Unit { get; } = unit;

    /// <summary>
    /// number of finished steps
    /// </summary>
    public long Step { get; } = step;

    /// <summary>
    /// 0 if the number of steps is unknown
    /// </summary>
    public long Steps { get; } = steps;

    /// <summary>
    /// seconds per step while sampling, elapsed seconds while loading
    /// </summary>
    public float Time { get; } = time;

    /// <summary>
    /// number of the current sampling pass, 0 if not sampling
    /// </summary>
    public int SamplePass { get; } = samplePass;

    /// <summary>
    /// only set while loading
    /// </summary>
    public long BytesProcessed { get; } = bytesProcessed;

    /// <summary>
    /// 0 to 1, always 0 if the number of steps is unknown
    /// </summary>
    public double Progress => Steps > 0 ? (double)Step / Steps : 0;

    /// <summary>
    /// only set while sampling
    /// </summary>
    public float IterationsPerSecond => (SamplePass > 0) && (Time > 0) ? 1f / Time : 0;

    #endregion
}