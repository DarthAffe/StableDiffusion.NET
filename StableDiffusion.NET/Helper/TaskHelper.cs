using System;
using System.Threading;
using System.Threading.Tasks;

namespace StableDiffusion.NET;

internal static class TaskHelper
{
    // Awaiting is important, the task would be faulted instead of cancelled if the native library reports the cancellation
    public static async Task<T> RunAsync<T>(Func<T> function, CancellationToken cancellationToken = default)
        => await Task.Run(function, cancellationToken).ConfigureAwait(false);

    public static async Task RunAsync(Action action, CancellationToken cancellationToken = default)
        => await Task.Run(action, cancellationToken).ConfigureAwait(false);
}