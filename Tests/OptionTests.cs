using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using HPPH;
using StableDiffusion.NET.Generator;
using Xunit;

namespace StableDiffusion.NET.Tests;

public class OptionTests : NativeTest
{
    #region Properties & Fields

    private static readonly IImage IMAGE = Image<ColorRGB>.Create(new ColorRGB[64], 8, 8);
    private static readonly Audio AUDIO = new([0f, 0.5f], 2, 44100);

    private static readonly string FILE = typeof(OptionTests).Assembly.Location; // Only has to exist

    public static TheoryData<string> Roots => [.. Repository.Model.Roots.Select(x => x.Name)];

    #endregion

    #region Methods

    [Fact]
    public void LibraryHasTheExpectedVersion() => Assert.StartsWith(StableDiffusionCpp.ExpectedSDCommit, StableDiffusionCpp.GetSDCommit());

    [Theory, MemberData(nameof(Roots))]
    public void AllPropertiesAreAccepted(string root)
    {
        ManagedClass type = GetRoot(root);

        List<string> errors = [];
        int count = 0;
        foreach (ManagedProperty property in type.GetAllProperties().Where(x => x.Spec.RemovedIn == null))
            foreach (object value in GetValues(property))
            {
                object parameter = CreateParameter(root);
                SetProperty(parameter, type, property, value);

                Exception? exception = Record.Exception(() => Write(parameter));
                if (exception != null)
                    errors.Add($"{property.Spec.Key} = {value}: {exception.Message}");

                count++;
            }

        Assert.Empty(errors);
        Assert.True(count > 0);
    }

    // Options of another operation reject everything that is sent
    [Theory, MemberData(nameof(Roots))]
    public void DefaultsAreNotSent(string root) => Write(CreateParameter(root), GetOtherOperation(root));

    [Theory, MemberData(nameof(Roots))]
    public void ChangedPropertiesAreSent(string root)
    {
        ManagedClass type = GetRoot(root);

        foreach (ManagedProperty property in type.GetAllProperties().Where(x => x.Spec.RemovedIn == null))
            foreach (object value in GetValues(property))
            {
                object parameter = CreateParameter(root);
                if (value.Equals(SetProperty(parameter, type, property, value))) continue;

                StableDiffusionException? exception = Record.Exception(() => Write(parameter, GetOtherOperation(root))) as StableDiffusionException;
                Assert.True(exception?.Status == Status.Unsupported, $"{property.Spec.Key} = {value} is not sent");
                Assert.Contains(property.Spec.Key, exception.Message);
            }
    }

    [Theory, MemberData(nameof(Roots))]
    public void WrongTypesAreRejected(string root)
    {
        ManagedClass type = GetRoot(root);

        foreach (OptionSpec option in GetOptions(type))
        {
            using NativeOptions options = CreateOptions(type.Operation);

            StableDiffusionException exception = Assert.Throws<StableDiffusionException>(() =>
            {
                if (option.Type == OptionType.Bool)
                    options.SetString(option.Key, "text");
                else
                    options.SetBool(option.Key, true);
            });

            Assert.Equal(Status.TypeMismatch, exception.Status);
            Assert.Contains(option.Key, exception.Message);
        }
    }

    [Theory, MemberData(nameof(Roots))]
    public void MinimumsMatchTheNativeOnes(string root)
    {
        ManagedClass type = GetRoot(root);

        foreach (OptionSpec option in GetOptions(type))
        {
            if (option.Min == null) continue;

            bool isExclusive = option.Min.StartsWith('>');
            double min = double.Parse(option.Min.TrimStart('>'), CultureInfo.InvariantCulture);
            double invalidValue = isExclusive ? min : min - 1;

            using NativeOptions options = CreateOptions(type.Operation);

            StableDiffusionException exception = Assert.Throws<StableDiffusionException>(() =>
            {
                if (option.Type == OptionType.Int)
                    options.SetInt(option.Key, (long)invalidValue);
                else
                    options.SetDouble(option.Key, invalidValue);
            });

            Assert.True(exception.Status == Status.OutOfRange, $"{option.Key}: {exception.Message}");
        }
    }

    [Fact]
    public void UnknownOptionsAreRejected()
    {
        ImageGenerationParameter parameter = ImageGenerationParameter.Create().WithOption("does_not_exist", 1);

        StableDiffusionException exception = Assert.Throws<StableDiffusionException>(() => Write(parameter));
        Assert.Equal(Status.UnknownKey, exception.Status);
    }

    [Fact]
    public void AdditionalOptionsSupportAllTypes()
    {
        Write(ImageGenerationParameter.Create()
                                      .WithOption("width", 512)
                                      .WithOption("seed", 42L)
                                      .WithOption("strength", 0.5f)
                                      .WithOption("control_strength", 0.5)
                                      .WithOption("circular_x", true)
                                      .WithOption("prompt", "test")
                                      .WithOption("init_image", IMAGE)
                                      .WithOption("ref_images", new[] { IMAGE })
                                      .WithOption("sample.sigmas", new[] { 1f, 0f })
                                      .WithOption("loras", new List<Lora> { new("lora.safetensors") }));

        Assert.Throws<ArgumentException>(() => Write(ImageGenerationParameter.Create().WithOption("sample.method", SampleMethod.Euler)));
        Assert.Throws<ArgumentException>(() => Write(ImageGenerationParameter.Create().WithOption("width", DateTime.Now)));
    }

    [Fact]
    public void AllImageFormatsAreAccepted()
    {
        Write(ImageGenerationParameter.Create().WithInitImage(IMAGE.ConvertTo<ColorBGRA>()).WithMaskImage(IMAGE.ConvertTo<ColorRGBA>()));

        // Parts of images are not contiguous
        Write(ImageGenerationParameter.Create().WithInitImage(IMAGE.Slice(1, 1, 4, 4)).WithMaskImage(IMAGE.Slice(1, 1, 4, 4)));
    }

    [Fact]
    public void FramesNeedTheSameSize()
    {
        VideoGenerationParameter parameter = VideoGenerationParameter.Create().WithControlFrames(IMAGE, IMAGE.Slice(0, 0, 4, 4));

        Assert.Throws<ArgumentException>(() => Write(parameter));
    }

    [Fact]
    public void EmptyListsAreAccepted()
    {
        Write(ImageGenerationParameter.Create().WithRefImages().WithSampleSigmas());
        Write(VideoGenerationParameter.Create().WithControlFrames());
    }

    // The native library would report them with the first generation
    [Theory, MemberData(nameof(Roots))]
    public void MissingFilesAreRejected(string root)
    {
        ManagedClass type = GetRoot(root);

        foreach (ManagedProperty property in type.GetAllProperties().Where(x => x.IsPath || (x.Spec.Type == OptionType.Embeddings)))
        {
            object parameter = CreateParameter(root);
            SetProperty(parameter, type, property, property.IsPath ? "ä.safetensors" : new Embedding("name", "ä.safetensors"));

            FileNotFoundException exception = Assert.Throws<FileNotFoundException>(() => Write(parameter));
            Assert.Equal("ä.safetensors", exception.FileName);
            Assert.Contains(property.Spec.Key, exception.Message);
        }
    }

    [Fact]
    public void DirectoriesAndEmptyPathsAreAccepted()
        => Write(DiffusionModelParameter.Create().WithModelPath(AppContext.BaseDirectory).WithVaePath(""));

    [Fact]
    public void EmbeddingsNeedAPath()
    {
        DiffusionModelParameter parameter = DiffusionModelParameter.Create().WithEmbedding(new Embedding("name", ""));

        StableDiffusionException exception = Assert.Throws<StableDiffusionException>(() => Write(parameter));
        Assert.Equal(Status.InvalidArgument, exception.Status);
    }

    private static ManagedClass GetRoot(string name) => Repository.Model.Roots.Single(x => x.Name == name);

    private static IEnumerable<OptionSpec> GetOptions(ManagedClass type) => type.GetAllProperties().Select(x => x.Spec).Where(x => x.RemovedIn == null);

    private static Type GetLibraryType(string name) => typeof(DiffusionModel).Assembly.GetType($"StableDiffusion.NET.{name}", true)!;

    private static IEnumerable<object> GetValues(ManagedProperty property)
    {
        if (property.Enum != null) return Enum.GetValues(GetLibraryType(property.Enum.Name)).Cast<object>();

        switch (property.Spec.Type)
        {
            case OptionType.Bool:
                return [true, false];

            case OptionType.Int when property.Spec.Is64Bit:
                return GetNumbers(property.Spec).Select(x => (object)(long)x);

            case OptionType.Int:
                return GetNumbers(property.Spec).Select(x => (object)(int)x);

            case OptionType.Float:
                return GetNumbers(property.Spec).Select(x => (object)(float)x);

            // These are validated as soon as they are set
            case OptionType.String when property.Spec.Key is "attn_type" or "linear_type":
                return ["auto"];

            case OptionType.String:
                return [property.IsPath ? FILE : "ä"];

            case OptionType.Tensor when !property.Spec.IsVideoTensor:
                return [IMAGE];

            case OptionType.Tensor:
            case OptionType.Tensors:
                return [new[] { IMAGE, IMAGE }];

            case OptionType.Floats:
                return [new[] { 1f, 0.3f, 0f }];

            case OptionType.Ints:
                return [new[] { 1, 2 }];

            case OptionType.Loras:
                return [new Lora("ä.safetensors"), new Lora("b") { IsHighNoise = true, Multiplier = 0.1f }];

            case OptionType.Embeddings:
                return [new Embedding("name", FILE)];

            case OptionType.Audios:
                return [AUDIO];

            case OptionType.Videos:
                return [new Video([IMAGE, IMAGE], 24), new Video([IMAGE], 24, AUDIO)];

            default:
                throw new NotSupportedException($"There is no value for {property.Spec.Type}.");
        }
    }

    // The limits are the most interesting values, floats could exceed them due to rounding errors
    private static List<double> GetNumbers(OptionSpec option)
    {
        List<double> numbers = [];

        if (double.TryParse(option.Min, CultureInfo.InvariantCulture, out double min))
            numbers.Add(min);

        if (double.TryParse(option.Max, CultureInfo.InvariantCulture, out double max))
            numbers.Add(max);

        if (numbers.Count == 0)
            numbers.Add(1);

        return numbers;
    }

    private static object CreateParameter(string name) => Activator.CreateInstance(GetLibraryType(name))!;

    // Returns the previous value
    private static object? SetProperty(object parameter, ManagedClass type, ManagedProperty property, object value)
    {
        foreach (ManagedGroup group in type.Groups)
            if (group.Class.GetAllProperties().Contains(property))
            {
                object groupParameter = parameter.GetType().GetProperty(group.Property)!.GetValue(parameter)!;
                return SetProperty(groupParameter, group.Class, property, value);
            }

        PropertyInfo info = parameter.GetType().GetProperty(property.Name)!;
        object? previousValue = info.GetValue(parameter);

        if (info.CanWrite)
            info.SetValue(parameter, value);
        else if (value is Array values)
            foreach (object item in values)
                ((IList)previousValue!).Add(item);
        else
            ((IList)previousValue!).Add(value);

        return previousValue;
    }

    private static Operations GetOtherOperation(string root) => GetRoot(root).Operation is Operations.Image or Operations.Video ? Operations.Context : Operations.Image;

    private static void Write(object parameter) => Write(parameter, GetRoot(parameter.GetType().Name).Operation);

    private static void Write(object parameter, Operations operation)
    {
        using NativeOptions options = CreateOptions(operation);

        switch (parameter)
        {
            case DiffusionModelParameter diffusionModelParameter:
                diffusionModelParameter.Write(options);
                break;

            case UpscaleModelParameter upscaleModelParameter:
                upscaleModelParameter.Write(options);
                break;

            case ImageGenerationParameter imageGenerationParameter:
                imageGenerationParameter.Write(options);
                break;

            case VideoGenerationParameter videoGenerationParameter:
                videoGenerationParameter.Write(options);
                break;

            default:
                throw new NotSupportedException();
        }
    }

    private static NativeOptions CreateOptions(Operations operation)
        => operation switch
        {
            Operations.Context => NativeOptions.CreateContext(),
            Operations.Image => NativeOptions.CreateImage(),
            Operations.Video => NativeOptions.CreateVideo(),
            Operations.Upscaler => NativeOptions.CreateUpscaler(),
            _ => throw new NotSupportedException()
        };

    #endregion
}