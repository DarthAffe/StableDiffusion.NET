namespace StableDiffusion.NET;

public static partial class VideoGenerationParameterExtension
{
    extension(VideoGenerationParameter parameter)
    {
        /// <summary>
        /// null keeps the current value
        /// </summary>
        public VideoGenerationParameter WithSize(int? width = null, int? height = null)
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
        public VideoGenerationParameter WithCfg(float cfg) => parameter.WithGuidanceTxtCfg(cfg);

        /// <summary>
        /// short form of <see cref="WithSampleMethod" />
        /// </summary>
        public VideoGenerationParameter WithSampler(SampleMethod method) => parameter.WithSampleMethod(method);

        /// <summary>
        /// short form of <see cref="WithSampleSteps" />
        /// </summary>
        public VideoGenerationParameter WithSteps(int steps) => parameter.WithSampleSteps(steps);
    }
}