using HPPH;

namespace StableDiffusion.NET;

public static partial class ImageGenerationParameterExtension
{
    extension(ImageGenerationParameter parameter)
    {
        /// <summary>
        /// null keeps the current value
        /// </summary>
        public ImageGenerationParameter WithSize(int? width = null, int? height = null)
        {
            if (width != null)
                parameter.Width = width.Value;

            if (height != null)
                parameter.Height = height.Value;

            return parameter;
        }

        /// <summary>
        /// short form of <see cref="WithGuidanceTxtCfg" />
        /// </summary>
        public ImageGenerationParameter WithCfg(float cfg) => parameter.WithGuidanceTxtCfg(cfg);

        /// <summary>
        /// short form of <see cref="WithSampleMethod" />
        /// </summary>
        public ImageGenerationParameter WithSampler(SampleMethod method) => parameter.WithSampleMethod(method);

        /// <summary>
        /// short form of <see cref="WithSampleSteps" />
        /// </summary>
        public ImageGenerationParameter WithSteps(int steps) => parameter.WithSampleSteps(steps);

        /// <summary>
        /// requires a control net model, a strength of null keeps the current value
        /// </summary>
        public ImageGenerationParameter WithControlNet(IImage image, float? strength = null)
        {
            parameter.ControlImage = image;

            if (strength != null)
                parameter.ControlStrength = strength.Value;

            return parameter;
        }
    }
}