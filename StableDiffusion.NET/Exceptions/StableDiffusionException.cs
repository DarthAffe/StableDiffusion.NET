using System;
using JetBrains.Annotations;

namespace StableDiffusion.NET;

/// <summary>
/// error reported by stable-diffusion.cpp, cancelled operations throw an <see cref="OperationCanceledException" /> instead
/// </summary>
[PublicAPI]
public class StableDiffusionException(Status status, string message) : Exception(message)
{
    #region Properties & Fields

    /// <summary>
    /// reason of the error
    /// </summary>
    public Status Status { get; } = status;

    #endregion

    #region Methods

    // The error is only available until the next native call on the same thread, therefore this has to be called directly after the failing one
    internal static void ThrowIfFailed(Status status, string operation)
    {
        if (status == Status.Ok) return;

        throw Create(status, operation);
    }

    internal static Exception Create(Status status, string operation)
    {
        if (status == Status.Busy) return CreateBusy();

        string? error = Native.sd_get_last_error();
        string message = string.IsNullOrWhiteSpace(error)
                             ? $"{operation} failed ({status})."
                             : $"{operation} failed ({status}): {error}";

        return status == Status.Cancelled
                   ? new OperationCanceledException(message)
                   : new StableDiffusionException(status, message);
    }

    internal static StableDiffusionException CreateBusy() => new(Status.Busy, "Another operation is still running, only a single one is possible at a time.");

    #endregion
}