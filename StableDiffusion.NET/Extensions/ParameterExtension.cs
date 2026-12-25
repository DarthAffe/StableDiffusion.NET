#pragma warning disable CA2208

using JetBrains.Annotations;
using System;

namespace StableDiffusion.NET;

/// <summary>
/// methods to check parameters
/// </summary>
[PublicAPI]
public static class ParameterExtension
{
    extension(UpscaleModelParameter parameter)
    {
        /// <summary>
        /// throws if the path of the model is missing
        /// </summary>
        public void Validate()
        {
            ArgumentNullException.ThrowIfNull(parameter, nameof(parameter));
            ArgumentException.ThrowIfNullOrWhiteSpace(parameter.ModelPath, nameof(UpscaleModelParameter.ModelPath));
        }
    }

    extension(DiffusionModelParameter parameter)
    {
        /// <summary>
        /// throws if parameters contradict each other
        /// </summary>
        public void Validate()
        {
            ArgumentNullException.ThrowIfNull(parameter, nameof(parameter));

            if (!string.IsNullOrWhiteSpace(parameter.VaePath) && !string.IsNullOrWhiteSpace(parameter.TaesdPath) && !parameter.TaePreviewOnly)
                throw new ArgumentException("VAE and TAESD are mutually exclusive if TAESD is not only used for previews.");
        }
    }

    extension(CannyParameter parameter)
    {
        /// <summary>
        /// throws if the image is missing or a value is negative
        /// </summary>
        public void Validate()
        {
            ArgumentNullException.ThrowIfNull(parameter, nameof(parameter));

            ArgumentNullException.ThrowIfNull(parameter.Image);

            ArgumentOutOfRangeException.ThrowIfNegative(parameter.HighThreshold, nameof(CannyParameter.HighThreshold));
            ArgumentOutOfRangeException.ThrowIfNegative(parameter.LowThreshold, nameof(CannyParameter.LowThreshold));
            ArgumentOutOfRangeException.ThrowIfNegative(parameter.Weak, nameof(CannyParameter.Weak));
            ArgumentOutOfRangeException.ThrowIfNegative(parameter.Strong, nameof(CannyParameter.Strong));
        }
    }
}