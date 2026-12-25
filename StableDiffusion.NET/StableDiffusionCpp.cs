using HPPH;
using JetBrains.Annotations;
using System;
using System.Collections.Generic;
using System.Text;

namespace StableDiffusion.NET;

/// <summary>
/// general functions of stable-diffusion.cpp
/// </summary>
[PublicAPI]
public static unsafe partial class StableDiffusionCpp
{
    #region Properties & Fields

    // ReSharper disable once NotAccessedField.Local - It is important, the delegate can be collected if it's not stored!
    private static Native.sd_log_cb_t? _logCallback;

    #endregion

    #region Events

    /// <summary>
    /// raised on the thread writing the message
    /// </summary>
    public static event EventHandler<StableDiffusionLogEventArgs>? Log;

    #endregion

    #region Methods

    /// <summary>
    /// loads a custom version of stable-diffusion.cpp, returns false if it can't be used (the reason is written to <see cref="Log" />)
    /// Throws if a different library is already loaded, only one can be used at a time.
    /// </summary>
    public static bool LoadNativeLibrary(string libraryPath) => Native.LoadNativeLibrary(libraryPath);

    /// <summary>
    /// writes a gguf-file, or safetensors depending on the extension of the output path
    /// </summary>
    public static void Convert(string modelPath, Quantization quantization, string outputPath, string? vaePath = null, bool convertName = false, string? tensorTypeRules = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        if (!Enum.IsDefined(quantization)) throw new ArgumentOutOfRangeException(nameof(quantization));

        if (!Native.convert(modelPath, vaePath ?? string.Empty, outputPath, quantization, tensorTypeRules ?? string.Empty, convertName))
            throw StableDiffusionException.Create(Status.GenerationFailed, "Converting the model");
    }

    /// <summary>
    /// devices supported by the loaded library
    /// </summary>
    public static IReadOnlyList<Device> GetDevices()
    {
        byte[] buffer = new byte[(int)Native.sd_list_devices(null, 0) + 1];
        fixed (byte* ptr = buffer)
            Native.sd_list_devices(ptr, (nuint)buffer.Length);

        // Each line contains name and description
        string[] lines = Encoding.UTF8.GetString(buffer, 0, buffer.Length - 1).Split('\n', StringSplitOptions.RemoveEmptyEntries);

        List<Device> devices = [];
        foreach (string line in lines)
        {
            string[] parts = line.Split('\t', 2);
            Native.sd_device_memory(parts[0], out nuint free, out nuint total);

            devices.Add(new Device(parts[0], parts[^1].Trim(), (long)free, (long)total));
        }

        return devices;
    }

    /// <summary>
    /// CPU features used by the loaded library
    /// </summary>
    public static string GetSystemInfo() => Native.sd_get_system_info() ?? string.Empty;

    /// <summary>
    /// default for <see cref="DiffusionModelParameter.ThreadCount" />
    /// </summary>
    public static int GetNumPhysicalCores() => Native.sd_get_num_physical_cores();

    /// <summary>
    /// commit of the loaded library, see <see cref="ExpectedSDCommit" />
    /// </summary>
    public static string GetSDCommit() => Native.sd_commit() ?? string.Empty;

    /// <summary>
    /// version of the loaded library, not set by all builds
    /// </summary>
    public static string GetSDVersion() => Native.sd_version() ?? string.Empty;

    /// <summary>
    /// detects the edges of an image, for example to use them with a control net
    /// </summary>
    public static Image<ColorRGB> PreprocessCanny(CannyParameter parameter)
    {
        parameter.Validate();

        string script = FormattableString.Invariant($$"""
                                                      fn main(input) {
                                                          return image::canny(input,
                                                                              high_threshold = {{parameter.HighThreshold}},
                                                                              low_threshold = {{parameter.LowThreshold}},
                                                                              weak = {{parameter.Weak}},
                                                                              strong = {{parameter.Strong}},
                                                                              invert = {{(parameter.Inverse ? "true" : "false")}})
                                                      }
                                                      """);

        using DglContext context = new();
        using DglResult result = context.Run(script, new DglInput("input", parameter.Image!));

        return result.Root.AsImage().ToRGB();
    }

    /// <summary>
    /// reads the settings stored in a PNG-, JPEG- or WebP-file, returns null if there are none
    /// Files of the Stable Diffusion WebUI are supported too. Videos only contain the script.
    /// </summary>
    public static ImageMetadata? ReadMetadata(ReadOnlySpan<byte> data)
    {
        string? report;
        fixed (byte* ptr = data)
            report = Native.sd_read_media_metadata(ptr, (nuint)data.Length, false);

        if (report == null) throw StableDiffusionException.Create(Status.LoadFailed, "Reading the metadata");

        return ImageMetadata.FromReport(report);
    }

    // Called as soon as the library is loaded, an event-handler can be added earlier
    internal static void RegisterLog() => Native.sd_set_log_callback(_logCallback = OnNativeLog, null, false);

    internal static void WriteLog(LogLevel level, string text) => Log?.Invoke(null, new StableDiffusionLogEventArgs(level, text));

    private static void OnNativeLog(LogLevel level, string? text, void* data)
    {
        // An exception would end in native code and crash the process
        try
        {
            WriteLog(level, text?.TrimEnd('\r', '\n') ?? string.Empty);
        }
        catch { /**/ }
    }

    #endregion
}