using System;

namespace StableDiffusion.NET;

internal static partial class EnumExtension
{
    extension(Preview preview)
    {
        public string ToNativeName()
            => preview switch
            {
                Preview.None => "none",
                Preview.Proj => "proj",
                Preview.TAE => "tae",
                Preview.VAE => "vae",
                _ => throw new ArgumentOutOfRangeException(nameof(preview), preview, null)
            };
    }
}