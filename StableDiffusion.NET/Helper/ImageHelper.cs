using HPPH;
using System;
using System.Collections.Generic;

namespace StableDiffusion.NET;

// Tensors of images use the dimensions [channels, width, height], the ones of videos [channels, width, height, frames]
internal static class ImageHelper
{
    extension(IImage image)
    {
        public NativeTensor ToTensor()
        {
            byte[] data = new byte[image.Width * image.Height * 3];
            image.ConvertTo<ColorRGB>(data, image.Width * 3);

            return NativeTensor.Create<byte>(data, 3, image.Width, image.Height);
        }

        public NativeTensor ToMonochromeTensor()
        {
            byte[] data = image.Execute<MonochromeOperation, byte[]>(default);

            return NativeTensor.Create<byte>(data, 1, image.Width, image.Height);
        }

        public Image<ColorRGB> ToRGB() => image as Image<ColorRGB> ?? image.ConvertTo<ColorRGB>();
    }

    extension(IReadOnlyList<IImage> frames)
    {
        public NativeTensor ToTensor()
        {
            if (frames.Count == 0) throw new ArgumentException("At least one frame is required.", nameof(frames));

            int width = frames[0].Width;
            int height = frames[0].Height;
            int frameSize = width * height * 3;

            byte[] data = new byte[checked(frameSize * frames.Count)];
            for (int i = 0; i < frames.Count; i++)
            {
                IImage frame = frames[i];
                if ((frame.Width != width) || (frame.Height != height)) throw new ArgumentException("All frames need to have the same size.", nameof(frames));

                frame.ConvertTo<ColorRGB>(data.AsSpan(i * frameSize, frameSize), width * 3);
            }

            return NativeTensor.Create<byte>(data, 3, width, height, frames.Count);
        }
    }

    public static unsafe IImage ToImage(Native.Types.sd_tensor_t* tensor)
    {
        if (tensor == null) throw StableDiffusionException.Create(Status.InvalidArgument, "Reading the image");

        long[] shape = NativeTensor.GetShape(tensor);
        if ((shape.Length != 3) || (Native.sd_tensor_type(tensor) != Native.SD_TENSOR_U8)) throw new NotSupportedException("The tensor is not an image.");

        return ToImage(NativeTensor.GetData<byte>(tensor), (int)shape[0], (int)shape[1], (int)shape[2]);
    }

    private static IImage ToImage(ReadOnlySpan<byte> data, int bpp, int width, int height)
    {
        switch (bpp)
        {
            case 4:
                return Image<ColorRGBA>.Create(data, width, height, width * bpp);

            case 3:
                return Image<ColorRGB>.Create(data, width, height, width * bpp);

            case 1:
                {
                    ColorRGB[] pixels = new ColorRGB[width * height];

                    for (int i = 0; i < pixels.Length; i++)
                    {
                        byte c = data[i];
                        pixels[i] = new ColorRGB(c, c, c);
                    }

                    return Image<ColorRGB>.Create(pixels, width, height);
                }

            default:
                throw new NotSupportedException($"Image-BPP of {bpp} is not supported");
        }
    }

    private readonly struct MonochromeOperation : IImageOperation<byte[]>
    {
        // DarthAffe 16.08.2025: HPPH does currently not support monochrome images, that's why we need to convert it here. We're going for the simple conversion as the source image is supposed to be monochrome anyway.
        public byte[] Execute<T>(RefImage<T> image)
            where T : unmanaged, IColor<T>
        {
            byte[] data = new byte[image.Width * image.Height];

            int index = 0;
            foreach (T color in image)
            {
                data[index] = (byte)Math.Round((color.R + color.G + color.B) / 3.0);
                index++;
            }

            return data;
        }
    }
}