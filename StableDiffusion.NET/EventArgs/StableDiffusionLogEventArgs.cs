using System;

namespace StableDiffusion.NET;

/// <summary>
/// arguments of <see cref="StableDiffusionCpp.Log" />
/// </summary>
public class StableDiffusionLogEventArgs(LogLevel level, string text) : EventArgs
{
    #region Properties & Fields

    /// <summary>
    /// severity of the message
    /// </summary>
    public LogLevel Level { get; } = level;

    /// <summary>
    /// the message
    /// </summary>
    public string Text { get; } = text;

    #endregion
}