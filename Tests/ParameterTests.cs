using System;
using HPPH;
using Xunit;

namespace StableDiffusion.NET.Tests;

public class ParameterTests
{
    #region Methods

    [Fact]
    public void ImageToImageUsesTheSizeOfTheImage()
    {
        Image<ColorRGB> image = Image<ColorRGB>.Create(new ColorRGB[1024 * 256], 1024, 256);

        ImageGenerationParameter parameter = ImageGenerationParameter.ImageToImage("test", image);
        Assert.Same(image, parameter.InitImage);
        Assert.Equal((1024, 256), (parameter.Width, parameter.Height));

        parameter.WithSize(512, 128);
        Assert.Equal((512, 128), (parameter.Width, parameter.Height));

        Assert.Throws<ArgumentNullException>(() => ImageGenerationParameter.ImageToImage("test", null!));
    }

    // Most models don't support ImgCfg, stable-diffusion.cpp rejects it as soon as it is set
    [Fact]
    public void CfgOnlySetsTxtCfg()
    {
        ImageGenerationParameter image = ImageGenerationParameter.Create().WithCfg(3.5f);
        Assert.Equal(3.5f, image.Sample.Guidance.TxtCfg);
        Assert.Null(image.Sample.Guidance.ImgCfg);

        VideoGenerationParameter video = VideoGenerationParameter.Create().WithCfg(3.5f);
        Assert.Equal(3.5f, video.Sample.Guidance.TxtCfg);
        Assert.Null(video.Sample.Guidance.ImgCfg);
    }

    #endregion
}