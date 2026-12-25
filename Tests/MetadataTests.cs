using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using HPPH;
using Xunit;

namespace StableDiffusion.NET.Tests;

public class MetadataTests : NativeTest
{
    #region Constants

    private const string INFOTEXT = "a tiger, äöü 漢字 🐅 <b> & \"quotes\"\nNegative prompt: blurry\nSteps: 20, Seed: 42";
    private const string SCRIPT = "fn main() { return \"C:/models/äöü.gguf\" }";

    // Never executed, stable-diffusion.cpp only reads the settings from it
    private const string GENERATION_SCRIPT = """
                                             fn main() {
                                                 prompt = "a tiger & 漢字 <b>"
                                                 seed = 42
                                                 return sample(seed)
                                             }
                                             """;

    #endregion

    #region Methods

    [Fact]
    public void InfotextSurvivesARoundTrip()
    {
        byte[] png = Encode("png");
        byte[] result = CreateImage().AddMetadata(png);

        ImageMetadata? metadata = StableDiffusionCpp.ReadMetadata(result);

        Assert.NotNull(metadata);
        Assert.Equal(INFOTEXT, metadata.Infotext);
        Assert.Null(metadata.Script);
        Assert.DoesNotContain("C:/models", Encoding.UTF8.GetString(result));
    }

    [Fact]
    public void ScriptIsOptional()
    {
        ImageMetadata? metadata = StableDiffusionCpp.ReadMetadata(CreateImage().AddMetadata(Encode("png"), true));

        Assert.NotNull(metadata);
        Assert.Equal(INFOTEXT, metadata.Infotext);
        Assert.Equal(SCRIPT, metadata.Script);
    }

    // Same source and text have to lead to the same file, this also covers the checksums
    [Fact]
    public void FilesAreIdenticalToTheNativeOnes()
    {
        byte[] expected = Encode("png", GENERATION_SCRIPT);
        ImageMetadata? metadata = StableDiffusionCpp.ReadMetadata(expected);
        Assert.NotNull(metadata);

        GeneratedImage image = new(CreatePixels(), 42, metadata.Infotext!, metadata.Script!);
        byte[] actual = image.AddMetadata(Encode("png"), true);

        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("png")]
    [InlineData("jpeg")]
    [InlineData("webp")]
    public void NativeFilesCanBeRead(string format)
    {
        ImageMetadata? metadata = StableDiffusionCpp.ReadMetadata(Encode(format, GENERATION_SCRIPT));

        Assert.NotNull(metadata);
        Assert.Equal(GENERATION_SCRIPT, metadata.Script);
        Assert.StartsWith("a tiger & 漢字 <b>", metadata.Infotext);
        Assert.Contains("Seed: 42", metadata.Infotext);
    }

    [Fact]
    public void EmptyTextsAreIgnored()
    {
        byte[] png = Encode("png");
        byte[] jpeg = Encode("jpeg");

        Assert.Equal(png, new GeneratedImage(CreatePixels(), 42, string.Empty, string.Empty).AddMetadata(png, true));
        Assert.Null(StableDiffusionCpp.ReadMetadata([.. jpeg[..2], .. CreateExifSegment("  "), .. jpeg[2..]]));
    }

    // The WebUI stores the text of JPEG-files as UTF-16 in the EXIF-data
    [Fact]
    public void WebUIFilesCanBeRead()
    {
        byte[] jpeg = Encode("jpeg");
        byte[] file = [.. jpeg[..2], .. CreateExifSegment(INFOTEXT), .. jpeg[2..]];

        ImageMetadata? metadata = StableDiffusionCpp.ReadMetadata(file);

        Assert.NotNull(metadata);
        Assert.Equal(INFOTEXT, metadata.Infotext);
        Assert.Null(metadata.Script);
    }

    [Theory]
    [InlineData("png")]
    [InlineData("jpeg")]
    [InlineData("webp")]
    public void FilesWithoutMetadataReturnNull(string format) => Assert.Null(StableDiffusionCpp.ReadMetadata(Encode(format)));

    [Fact]
    public void InvalidFilesAreHandled()
    {
        byte[] png = Encode("png");

        Assert.Null(StableDiffusionCpp.ReadMetadata([]));
        Assert.Null(StableDiffusionCpp.ReadMetadata([1, 2, 3, 4]));
        Assert.Throws<StableDiffusionException>(() => StableDiffusionCpp.ReadMetadata(png.AsSpan(0, png.Length / 2)));

        Assert.Throws<ArgumentException>(() => CreateImage().AddMetadata([]));
        Assert.Throws<ArgumentException>(() => CreateImage().AddMetadata(Encode("jpeg")));
    }

    private static GeneratedImage CreateImage() => new(CreatePixels(), 42, INFOTEXT, SCRIPT);

    private static Image<ColorRGB> CreatePixels() => Image<ColorRGB>.Create(Enumerable.Range(0, 64).Select(x => new ColorRGB((byte)x, 100, 200)).ToArray(), 8, 8);

    // No metadata is written if the script is empty
    private static byte[] Encode(string format, string script = "")
    {
        using DglContext context = new();
        using DglResult result = context.Run("fn main(input, format, script) { return image::encode(input, format = format, metadata = script) }",
                                             new DglInput("input", CreatePixels()),
                                             new DglInput("format", format),
                                             new DglInput("script", script));

        return result.Root["data"].AsBytes();
    }

    private static byte[] CreateExifSegment(string text)
    {
        byte[] comment = [.. "UNICODE\0"u8, .. Encoding.BigEndianUnicode.GetBytes(text)];

        List<byte> tiff = [.. "MM\0*"u8, .. UInt32(8)];
        tiff.AddRange([0, 1, 0x87, 0x69, 0, 4, .. UInt32(1), .. UInt32(26), .. UInt32(0)]); // IFD0 with a pointer to the EXIF-directory
        tiff.AddRange([0, 1, 0x92, 0x86, 0, 7, .. UInt32(comment.Length), .. UInt32(44), .. UInt32(0)]); // UserComment
        tiff.AddRange(comment);

        int length = tiff.Count + 8;
        return [0xFF, 0xE1, (byte)(length >> 8), (byte)length, .. "Exif\0\0"u8, .. tiff];
    }

    private static byte[] UInt32(int value)
    {
        byte[] data = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(data, value);

        return data;
    }

    #endregion
}