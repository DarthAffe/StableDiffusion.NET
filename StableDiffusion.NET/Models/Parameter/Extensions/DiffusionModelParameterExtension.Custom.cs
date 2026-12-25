using System;

namespace StableDiffusion.NET;

public static partial class DiffusionModelParameterExtension
{
    extension(DiffusionModelParameter parameter)
    {
        /// <summary>
        /// uses a single thread
        /// </summary>
        public DiffusionModelParameter WithoutMultithreading()
        {
            parameter.ThreadCount = 1;

            return parameter;
        }

        /// <summary>
        /// uses all logical cores if the count is 0
        /// </summary>
        public DiffusionModelParameter WithMultithreading(int threadCount = 0)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(threadCount, 0, nameof(threadCount));

            if (threadCount == 0) threadCount = Environment.ProcessorCount;

            parameter.ThreadCount = threadCount;

            return parameter;
        }

        /// <summary>
        /// keeps the weights in RAM and only moves them to the GPU when needed
        /// </summary>
        public DiffusionModelParameter WithOffloadedParamsToCPU(bool offloadParamsToCPU = true)
        {
            parameter.ParamsBackend = offloadParamsToCPU ? "cpu" : null;

            return parameter;
        }
    }
}