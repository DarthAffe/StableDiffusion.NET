using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HPPH;
using Xunit;

namespace StableDiffusion.NET.Tests;

public class DglTests : NativeTest
{
    [Fact]
    public void TensorsAreReturned()
    {
        using DglContext context = new();
        using DglResult result = context.Run("fn main() { return tensor::zeros([4, 3]) }");

        DglTensor tensor = result.Root.AsTensor();
        Assert.Equal(DglValueKind.Tensor, result.Root.Kind);
        Assert.Equal([4, 3], tensor.Shape);
        Assert.Equal(new float[12], tensor.AsSpan<float>().ToArray());
        Assert.Throws<InvalidOperationException>(() => tensor.AsSpan<int>().ToArray());
    }

    [Fact]
    public void TensorsSurviveARoundTrip()
    {
        float[] data = new float[24];
        for (int i = 0; i < data.Length; i++)
            data[i] = i / 7f;

        DglInput input = new("input", DglTensor.Create<float>(data, 2, 3, 4));

        using DglContext context = new();
        using DglResult result = context.Run("fn main(input) { return input }", input);

        DglTensor tensor = result.Root.AsTensor();
        Assert.Equal(DglTensorType.F32, tensor.Type);
        Assert.Equal([2, 3, 4], tensor.Shape);
        Assert.Equal(data, tensor.AsSpan<float>().ToArray());
    }

    [Fact]
    public void ImagesSurviveARoundTrip()
    {
        ColorRGB[] pixels = new ColorRGB[5 * 3];
        for (int i = 0; i < pixels.Length; i++)
            pixels[i] = new ColorRGB((byte)i, (byte)(i + 100), (byte)(255 - i));

        IImage image = Image<ColorRGB>.Create(pixels, 5, 3);
        IImage part = image.Slice(1, 1, 3, 2);

        using DglContext context = new();
        using DglResult result = context.Run("fn main(input, part) { return [input, part] }",
                                             new DglInput("input", image),
                                             new DglInput("part", part));

        Assert.True(image.ContentEquals(result.Root[0].AsImage()));
        Assert.True(part.ContentEquals(result.Root[1].AsImage()));
    }

    [Fact]
    public void StringsAndBytesSurviveARoundTrip()
    {
        using DglContext context = new();
        using DglResult result = context.Run("fn main(text, data) { return { text = text, data = data } }",
                                             new DglInput("text", "äöü ß 漢字 🐅"),
                                             new DglInput("data", [1, 0, 255]));

        Assert.Equal(DglValueKind.Dict, result.Root.Kind);
        Assert.Equal(2, result.Root.Count);
        Assert.Equal("äöü ß 漢字 🐅", result.Root["text"].AsString());
        Assert.Equal([1, 0, 255], result.Root["data"].AsBytes());
        Assert.False(result.Root.TryGet("missing", out _));
    }

    [Fact]
    public void ScalarsAndListsAreReturned()
    {
        using DglContext context = new();
        using DglResult result = context.Run("fn main() { return { flag = true, count = 42, factor = 0.5, list = [1, 2, 3] } }");

        Assert.True(result.Root["flag"].AsBool());
        Assert.Equal(42, result.Root["count"].AsInt());
        Assert.Equal(0.5, result.Root["factor"].AsNumber());
        Assert.Equal(DglValueKind.List, result.Root["list"].Kind);
        Assert.Equal([1, 2, 3], result.Root["list"].Select(x => x.AsInt()));

        Assert.Throws<StableDiffusionException>(() => result.Root["flag"].AsString());
        Assert.Throws<ArgumentOutOfRangeException>(() => result.Root["list"][3]);
    }

    [Fact]
    public void InvalidScriptsThrow()
    {
        Assert.Throws<StableDiffusionException>(() => DglContext.Check("fn main() { return does_not_exist() }"));
        Assert.Throws<StableDiffusionException>(() => DglContext.Check("fn main(input) { return input }"));
        DglContext.Check("fn main(input) { return input }", new DglInput("input", "text"));

        using DglContext context = new();
        StableDiffusionException exception = Assert.Throws<StableDiffusionException>(() => context.Run("fn main() { return does_not_exist() }"));
        Assert.Contains("does_not_exist", exception.Message);
    }

    [Fact]
    public void ValuesCanNotBeUsedAfterDispose()
    {
        using DglContext context = new();
        DglResult result = context.Run("fn main() { return 42 }");
        DglValue value = result.Root;
        result.Dispose();

        Assert.Throws<ObjectDisposedException>(() => value.AsInt());
    }

    // The memory is freed by the garbage collector, this must not happen while it's read
    [Fact]
    public async Task ResultsDoNotNeedToBeDisposed()
    {
        const int size = 1024;

        ColorRGB[] pixels = new ColorRGB[size * size];
        Array.Fill(pixels, new ColorRGB(10, 200, 30));
        Image<ColorRGB> image = Image<ColorRGB>.Create(pixels, size, size);

        using DglContext context = new();
        using CancellationTokenSource source = new();
        Task collector = Task.Run(() =>
        {
            while (!source.IsCancellationRequested)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
        }, TestContext.Current.CancellationToken);

        for (int i = 0; i < 50; i++)
            Assert.True(image.ContentEquals((await context.RunAsync("fn main(input) { return input }", [new DglInput("input", image)], source.Token)).Root.AsImage()));

        await source.CancelAsync();
        await collector;
    }

    [Fact]
    public async Task ScriptsCanBeCancelled()
    {
        using DglContext context = new();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => context.RunAsync("fn main() { return 42 }", [], new CancellationToken(true)));

        // Requested before the native library is running
        Assert.Throws<OperationCanceledException>(() => context.Run("fn main() { return 42 }", [], new CancellationToken(true)));

        using CancellationTokenSource source = new();
        context.Progress += Cancel;
        Task<DglResult> task = context.RunAsync("fn main() { return 42 }", [], source.Token);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        Assert.True(task.IsCanceled);
        context.Progress -= Cancel;

        // Doesn't affect the next one
        using DglResult result = await context.RunAsync("fn main() { return 42 }", [], TestContext.Current.CancellationToken);
        Assert.Equal(42, result.Root.AsInt());

        void Cancel(object? sender, StableDiffusionProgressEventArgs args) => source.Cancel();
    }

    [Fact]
    public void DisposingCancelsARunningScript()
    {
        DglContext context = new();
        context.Progress += (_, _) => context.Dispose();

        Assert.Throws<OperationCanceledException>(() => context.Run("fn main() { return 42 }"));
        Assert.Throws<ObjectDisposedException>(() => context.Run("fn main() { return 42 }"));
    }

    [Fact]
    public void OnlyASingleScriptCanRun()
    {
        Exception? exception = null;

        using DglContext context = new();
        context.Progress += (_, _) => exception = Record.Exception(() => context.Run("fn main() { return 1 }"));

        using DglResult result = context.Run("fn main() { return 42 }");

        Assert.Equal(42, result.Root.AsInt());
        Assert.Equal(Status.Busy, Assert.IsType<StableDiffusionException>(exception).Status);
        Assert.Contains("still running", exception.Message);
    }

    [Fact]
    public void SettingsAreValidated()
    {
        using DglContext context = new();
        context.Set("n_threads", "2");
        Assert.Throws<StableDiffusionException>(() => context.Set("does_not_exist", "2"));
        context.UnloadModels();
        context.Cancel();
    }

    [Fact]
    public void CannyFindsEdges()
    {
        ColorRGB[] pixels = new ColorRGB[64 * 64];
        for (int y = 16; y < 48; y++)
            for (int x = 16; x < 48; x++)
                pixels[(y * 64) + x] = new ColorRGB(255, 255, 255);

        CannyParameter parameter = CannyParameter.Create();
        parameter.Image = Image<ColorRGB>.Create(pixels, 64, 64);

        Image<ColorRGB> edges = StableDiffusionCpp.PreprocessCanny(parameter);

        Assert.Equal(64, edges.Width);
        Assert.Equal(64, edges.Height);
        Assert.Equal(0, edges[32, 32].R);
        Assert.Equal(0, edges[4, 4].R);
        Assert.Contains(Enumerable.Range(12, 8), x => edges[x, 32].R > 128);
    }
}