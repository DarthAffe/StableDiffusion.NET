using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HPPH.SkiaSharp;

namespace StableDiffusion.NET.Example;

public static class Program
{
    #region Constants

    private const string USAGE = """
                                 Usage: <image|video> <option>=<value> [<option>=<value> ...]
                                   Generation: prompt, width, height, steps, cfg, flow_shift, seed, frames (only videos)
                                   Model:      all native text options, e.g. model_path, diffusion_model_path, vae_path, clip_l_path, t5xxl_path or params_backend
                                 """;

    private const string PROMPT = "A cute tiger in front of a tree on a small hill";

    #endregion

    #region Properties & Fields

    // Everything else is an option of the model
    private static readonly Dictionary<string, (string key, Func<string, object> parse)> GENERATION_OPTIONS = new()
    {
        ["prompt"] = ("prompt", x => x),
        ["width"] = ("width", x => int.Parse(x)),
        ["height"] = ("height", x => int.Parse(x)),
        ["steps"] = ("sample.steps", x => int.Parse(x)),
        ["cfg"] = ("sample.guidance.txt_cfg", x => float.Parse(x, CultureInfo.InvariantCulture)),
        ["flow_shift"] = ("sample.flow_shift", x => float.Parse(x, CultureInfo.InvariantCulture)),
        ["seed"] = ("seed", x => long.Parse(x)),
        ["frames"] = ("video_frames", x => int.Parse(x))
    };

    #endregion

    #region Methods

    public static async Task<int> Main(string[] args)
    {
        string mode = args.FirstOrDefault() ?? string.Empty;
        string[] options = [.. args.Skip(1)];

        if ((options.Length == 0) || options.Any(x => !x.Contains('=')) || (mode is not ("image" or "video")))
        {
            await Console.Error.WriteLineAsync(USAGE);
            return 2;
        }

        using CancellationTokenSource cancellation = new();
        Console.CancelKeyPress += (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            cancellation.Cancel();
        };

        try
        {
            await RunAsync(mode, options, cancellation.Token);
            return 0;
        }
        catch (OperationCanceledException)
        {
            await Console.Error.WriteLineAsync("Cancelled");
            return 1;
        }
        catch (Exception ex) when (ex is StableDiffusionException or IOException or DllNotFoundException or FormatException)
        {
            await Console.Error.WriteLineAsync($"Error: {ex.Message}");
            return 1;
        }
    }

    private static async Task RunAsync(string mode, string[] options, CancellationToken cancellationToken)
    {
        StableDiffusionCpp.Log += OnLog;

        await Backends.LoadAsync(new Progress<DownloadProgress>(x => Console.WriteLine($"{x.File}: {x.Progress:P0}")), cancellationToken);

        Console.WriteLine($"Backend: {Backends.LoadedBackend?.GetType().Name}");
        foreach (Device device in StableDiffusionCpp.GetDevices())
            Console.WriteLine($"Device:  {device.Name} ({device.Description})");

        DiffusionModelParameter modelParameter = DiffusionModelParameter.Create().WithMultithreading().WithFlashAttention();
        ImageGenerationParameter imageParameter = ImageGenerationParameter.TextToImage(PROMPT);
        VideoGenerationParameter videoParameter = VideoGenerationParameter.TextToVideo(PROMPT);
        foreach (string option in options)
        {
            string[] parts = option.Split('=', 2);
            if (GENERATION_OPTIONS.TryGetValue(parts[0], out (string key, Func<string, object> parse) generationOption))
            {
                object value = generationOption.parse(parts[1]);
                imageParameter.WithOption(generationOption.key, value);
                videoParameter.WithOption(generationOption.key, value);
            }
            else
                modelParameter.WithOption(parts[0], parts[1]);
        }

        using DiffusionModel model = new(modelParameter);
        model.Progress += OnProgress;

        Console.WriteLine($"Model:   {model.ModelFamily}");
        await model.PreloadAsync(cancellationToken);

        string directory = Path.Combine(AppContext.BaseDirectory, "output");
        Directory.CreateDirectory(directory);

        if (mode == "video")
            await GenerateVideoAsync(model, videoParameter, directory, cancellationToken);
        else
            await GenerateImageAsync(model, imageParameter, directory, cancellationToken);

        Console.WriteLine($"Saved to {directory}");
    }

    private static async Task GenerateImageAsync(DiffusionModel model, ImageGenerationParameter parameter, string directory, CancellationToken cancellationToken)
    {
        foreach (GeneratedImage image in await model.GenerateImagesAsync(parameter, cancellationToken))
        {
            Console.WriteLine($"Seed:    {image.Seed}");
            await File.WriteAllBytesAsync(Path.Combine(directory, $"{image.Seed}.png"), image.AddMetadata(image.Image.ToPng()), cancellationToken);
        }
    }

    private static async Task GenerateVideoAsync(DiffusionModel model, VideoGenerationParameter parameter, string directory, CancellationToken cancellationToken)
    {
        Video video = await model.GenerateVideoAsync(parameter, cancellationToken);
        Console.WriteLine($"Video:   {video.Frames.Length} frames, {video.Fps} fps");

        for (int i = 0; i < video.Frames.Length; i++)
            await File.WriteAllBytesAsync(Path.Combine(directory, $"video_{i:D3}.png"), video.Frames[i].ToPng(), cancellationToken);
    }

    private static void OnLog(object? sender, StableDiffusionLogEventArgs args)
    {
        if (args.Level is LogLevel.Warn or LogLevel.Error)
            Console.WriteLine($"[{args.Level}] {args.Text}");
    }

    private static void OnProgress(object? sender, StableDiffusionProgressEventArgs args)
    {
        if (args.Stage == "sampling")
            Console.WriteLine($"Step {args.Step} / {args.Steps} ({args.IterationsPerSecond:N2} it/s)");
    }

    #endregion
}