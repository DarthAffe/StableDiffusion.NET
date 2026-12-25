using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using HPPH;
using Xunit;

namespace StableDiffusion.NET.Tests;

public sealed class ModelTests : NativeTest, IDisposable
{
    #region Constants

    private const string MISSING_FILE = "gibt es nicht äöü 漢字.safetensors";
    private const string INVALID_FILE = "ungültig äöü 漢字.safetensors";

    #endregion

    #region Properties & Fields

    private readonly string _directory = Directory.CreateTempSubdirectory("sd-net-tests-").FullName;

    // Exists, but doesn't contain a model
    private string InvalidPath => Path.Combine(_directory, INVALID_FILE);

    #endregion

    #region Constructors

    public ModelTests()
    {
        File.WriteAllText(InvalidPath, "no model");
    }

    #endregion

    #region Methods

    [Fact]
    public void MissingFilesFailImmediately()
    {
        FileNotFoundException exception = Assert.Throws<FileNotFoundException>(() => new DiffusionModel(DiffusionModelParameter.Create().WithModelPath(MISSING_FILE)));
        Assert.Contains(MISSING_FILE, exception.Message);

        Assert.Throws<FileNotFoundException>(() => new UpscaleModel(UpscaleModelParameter.Create().WithModelPath(MISSING_FILE)));
    }

    [Fact]
    public async Task InvalidModelsFailWhenTheyAreUsed()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        ImageGenerationParameter image = ImageGenerationParameter.TextToImage("test");
        VideoGenerationParameter video = VideoGenerationParameter.TextToVideo("test");

        using DiffusionModel model = CreateModel();

        Assert.Throws<StableDiffusionException>(model.Preload);
        await Assert.ThrowsAsync<StableDiffusionException>(() => model.PreloadAsync(cancellationToken));

        StableDiffusionException exception = Assert.Throws<StableDiffusionException>(() => model.GenerateImage(image));
        Assert.Contains(INVALID_FILE, exception.Message);
        await Assert.ThrowsAsync<StableDiffusionException>(() => model.GenerateImageAsync(image, cancellationToken));
        await Assert.ThrowsAsync<StableDiffusionException>(() => model.GenerateImagesAsync(image, cancellationToken));

        Assert.Throws<StableDiffusionException>(() => model.GenerateVideo(video));
        await Assert.ThrowsAsync<StableDiffusionException>(() => model.GenerateVideoAsync(video, cancellationToken));

        Assert.False(model.SupportsImageGeneration);
        Assert.False(model.SupportsVideoGeneration);
        Assert.Equal("Unknown", model.ModelFamily);
    }

    [Fact]
    public void DisposedModelsThrow()
    {
        DiffusionModel model = CreateModel();
        DglContext context = model.DglContext;
        model.Dispose();
        model.Dispose();

        Assert.Throws<ObjectDisposedException>(() => model.GenerateImage(ImageGenerationParameter.TextToImage("test")));
        Assert.Throws<ObjectDisposedException>(() => model.Cancel());
        Assert.Throws<ObjectDisposedException>(model.Unload);
        Assert.Throws<ObjectDisposedException>(() => model.SupportsImageGeneration);
        Assert.Throws<ObjectDisposedException>(() => context.Run("fn main() { return 42 }"));
    }

    [Fact]
    public void ScriptsCanBeRunOnTheContextOfAModel()
    {
        using DiffusionModel model = CreateModel();
        model.DglContext.Dispose(); // Belongs to the model, this has to be ignored
        using DglResult result = model.DglContext.Run("fn main() { return 42 }");

        Assert.Equal(42, result.Root.AsInt());

        model.Unload();
    }

    [Fact]
    public void DisposingAModelCancelsItsScripts()
    {
        DiffusionModel model = CreateModel();
        model.DglContext.Progress += (_, _) => model.Dispose();

        Assert.Throws<OperationCanceledException>(() => model.DglContext.Run("fn main() { return 42 }"));
    }

    [Fact]
    public void ProgressAndPreviewCallbacksCanBeRegistered()
    {
        using DiffusionModel model = CreateModel();
        model.Progress += OnProgress;
        model.Preview += (_, _) => { };

        foreach (Preview mode in Enum.GetValues<Preview>())
        {
            model.EnablePreview(mode);

            StableDiffusionException exception = Assert.Throws<StableDiffusionException>(() => model.GenerateImage(ImageGenerationParameter.TextToImage("test")));
            Assert.Contains(INVALID_FILE, exception.Message);
        }

        model.Progress -= OnProgress;
        StableDiffusionException preloadException = Assert.Throws<StableDiffusionException>(model.Preload);
        Assert.Contains(INVALID_FILE, preloadException.Message);

        static void OnProgress(object? sender, StableDiffusionProgressEventArgs args) { }
    }

    [Fact]
    public void UpscaleModelsNeedAValidFile()
    {
        Assert.ThrowsAny<ArgumentException>(() => new UpscaleModel(UpscaleModelParameter.Create()));
        Assert.Throws<StableDiffusionException>(() =>
        {
            using UpscaleModel model = new(UpscaleModelParameter.Create().WithModelPath(InvalidPath));
            model.Upscale(Image<ColorRGB>.Create(new ColorRGB[64], 8, 8));
        });
    }

    [Fact]
    public void VaeAndTaesdAreMutuallyExclusive()
    {
        DiffusionModelParameter parameter = DiffusionModelParameter.Create().WithVaePath(InvalidPath).WithTaesdPath(InvalidPath);
        Assert.Throws<ArgumentException>(() => new DiffusionModel(parameter));

        using DiffusionModel _ = new(parameter.WithTaePreviewOnly());
    }

    [Fact]
    public void ConvertThrowsIfTheFileIsMissing()
        => Assert.Throws<StableDiffusionException>(() => StableDiffusionCpp.Convert(MISSING_FILE, Quantization.Q8_0, Path.Combine(_directory, "output.gguf")));

    [Fact]
    public void MessagesAreLogged()
    {
        ConcurrentQueue<StableDiffusionLogEventArgs> messages = [];

        StableDiffusionCpp.Log += OnLog;
        try
        {
            using DiffusionModel model = CreateModel();
            Assert.Throws<StableDiffusionException>(model.Preload);
        }
        finally
        {
            StableDiffusionCpp.Log -= OnLog;
        }

        Assert.Contains(messages, x => x.Text.Contains(INVALID_FILE));
        Assert.DoesNotContain(messages, x => x.Text.EndsWith('\n'));

        void OnLog(object? sender, StableDiffusionLogEventArgs args) => messages.Enqueue(args);
    }

    [Fact]
    public void SystemInformationIsAvailable()
    {
        // Called multiple times, as these strings must not be freed
        Assert.NotEmpty(StableDiffusionCpp.GetSystemInfo());
        Assert.Equal(StableDiffusionCpp.GetSystemInfo(), StableDiffusionCpp.GetSystemInfo());
        Assert.NotEmpty(StableDiffusionCpp.GetSDVersion());
        Assert.Equal(StableDiffusionCpp.GetSDVersion(), StableDiffusionCpp.GetSDVersion());
        Assert.True(StableDiffusionCpp.GetNumPhysicalCores() > 0);
    }

    private DiffusionModel CreateModel() => new(DiffusionModelParameter.Create().WithModelPath(InvalidPath));

    public void Dispose() => Directory.Delete(_directory, true);

    #endregion
}