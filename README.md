# StableDiffusion.NET
[![GitHub release (latest by date)](https://img.shields.io/github/v/release/DarthAffe/StableDiffusion.NET?style=for-the-badge)](https://github.com/DarthAffe/StableDiffusion.NET/releases)
[![Nuget](https://img.shields.io/nuget/v/StableDiffusion.NET?style=for-the-badge)](https://www.nuget.org/packages/StableDiffusion.NET)
[![GitHub](https://img.shields.io/github/license/DarthAffe/StableDiffusion.NET?style=for-the-badge)](https://github.com/DarthAffe/StableDiffusion.NET/blob/master/LICENSE)
[![GitHub Repo stars](https://img.shields.io/github/stars/DarthAffe/StableDiffusion.NET?style=for-the-badge)](https://github.com/DarthAffe/StableDiffusion.NET/stargazers)

Based on https://github.com/leejet/stable-diffusion.cpp

## Usage
### Setup
Install the [StableDiffusion.NET](https://www.nuget.org/packages/StableDiffusion.NET)-Nuget (requires .NET 10 or newer) and load the native library before using anything else:
```csharp
await Backends.LoadAsync();
```
This selects the best backend for the system and downloads it from the [official stable-diffusion.cpp release](https://github.com/leejet/stable-diffusion.cpp/releases) if it's not already there. The version always matches the one StableDiffusion.NET is made for and the files are verified after the download. If GPU-support is available it will prefer this over CPU.   

| Backend | Windows (x64) | Linux (x64) | macOS 26+ | Selected if |
|---|---|---|---|---|
| `CpuBackend` | 21 MB | 36 MB | 49 MB (includes Metal) | nothing else is available |
| `VulkanBackend` | 33 MB | 49 MB | - | Vulkan is installed (part of most GPU drivers) |
| `CudaBackend` | 450 MB, 1 GB without an installed CUDA 12 toolkit | only local versions | - | the NVIDIA driver supports CUDA 12 |
| `RocmBackend` | 297 MB | 341 MB | - | ROCm is installed |
| `SyclBackend` | only local versions | only local versions | - | it's enabled manually |

#### Select a specific backend
```csharp
await Backends.CudaBackend.LoadAsync(new Progress<DownloadProgress>(x => Console.WriteLine($"{x.File}: {x.Progress:P0}")));
```
Use `IsEnabled` and `Priority` to customize the automatic selection instead.   

Only one backend can be used per process, loading a different one throws an exception. `Backends.LoadedBackend` is the one in use and `StableDiffusionCpp.GetDevices()` lists its devices. The reasons why a backend was skipped are written to `StableDiffusionCpp.Log`.   

#### Use your own version
```csharp
StableDiffusionCpp.LoadNativeLibrary(@"<path to stable-diffusion.dll>");
```
It has to be compatible with the version in [upstream.json](https://github.com/DarthAffe/StableDiffusion.NET/blob/master/Header/upstream.json).   
Libraries in `runtimes/<platform>/native/<backend>` next to the application or in one of the `Backends.SearchPaths` are found automatically.   

#### Systems without internet access
Files are stored in `Backends.DownloadDirectory`, by default `StableDiffusion.NET` in the local application data of the user. Call `DownloadAsync()` of a backend while creating your installer or container and deploy that directory with your application.   

Files of older versions are kept as other applications could use them. Call `Backends.DeleteOldDownloads()` to delete them.   

### Example
#### 1. Create a model

stable diffusion:
```csharp
// Load the native library (only needed once)
await Backends.LoadAsync();

// (optional) Capture the output of stable-diffusion.cpp
StableDiffusionCpp.Log += (_, args) => Console.WriteLine($"LOG [{args.Level}]: {args.Text}");

Image<ColorRGB> treeWithTiger;
// Load a StableDiffusion model in a using block to unload it again after the two images are created
using (DiffusionModel sd = new(DiffusionModelParameter.Create()
                                                       .WithModelPath(@"<path to model>")
											        // .WithVaePath(@"<optional path to vae>")
                                                       .WithMultithreading()
                                                       .WithFlashAttention()))
{
    // (optional) Show the progress of the model
    sd.Progress += (_, args) => Console.WriteLine($"{args.Stage} {args.Step} / {args.Steps} ({(args.Progress * 100):N2} %) {args.IterationsPerSecond:N2} it/s");

    // Create a image from a prompt
    Image<ColorRGB> tree = sd.GenerateImage(ImageGenerationParameter.TextToImage("A beautiful tree standing on a small hill").WithSize(1024, 1024));
    // (optional) Save the image (requires one of the HPPH-extensions listed below)
    File.WriteAllBytes("image1.png", tree.ToPng());

    // Use the previously created image for an image-to-image creation
    treeWithTiger = sd.GenerateImage(ImageGenerationParameter.ImageToImage("A cute tiger in front of a tree on a small hill", tree));
    File.WriteAllBytes("image2.png", treeWithTiger.ToPng());
}

// Load the qwen image edit model
using DiffusionModel qwenContext = new(DiffusionModelParameter.Create()
                                                              .WithDiffusionModelPath(@"<Qwen-Image-Edit-2509-path>")
                                                              .WithLlmPath(@"<Qwen2.5-VL-7B-Instruct-path>")
                                                              .WithLlmVisionPath(@"<Qwen2.5-VL-7B-Instruct.mmproj-path>")
                                                              .WithVaePath(@"<qwen_image_vae-path>")
                                                              .WithMultithreading()
                                                              .WithFlashAttention()
                                                              .WithOffloadedParamsToCPU());

// Perform an edit on the previously created image
Image<ColorRGB> tigerOnMoon = qwenContext.GenerateImage(ImageGenerationParameter.TextToImage("Remove the background and place the tree and the tiger on the moon.")
                                                                                .WithSize(1024, 1024)
                                                                                .WithCfg(2.5f)
                                                                                .WithSampleFlowShift(3)
                                                                                .WithSampler(SampleMethod.Euler)
                                                                                .WithRefImages(treeWithTiger));
File.WriteAllBytes("image3.png", tigerOnMoon.ToPng());
```

Properties contain the default values of stable-diffusion.cpp. The ones without a fixed default, for example because it depends on the model, are `null`.   
Models are loaded when they are used the first time. Call `Preload()` to load them in advance and `Unload()` to free the memory without disposing the model.   
If something fails a `StableDiffusionException` containing the message of stable-diffusion.cpp is thrown.   

#### 2. Settings for your model
The defaults are 512x512, 20 steps and a CFG of 7. The best values depend on the model, these are good starting points:

| Model | `WithSize` | `WithSteps` | `WithCfg` |
|---|---|---|---|
| SD 1.x | 512, 512 | 20 | 7 |
| SDXL | 1024, 1024 | 20 | 7 |
| SD 3.5 Large | 1024, 1024 | 20 | 4.5 |
| FLUX.1 dev | 1024, 1024 | 20 | 1 |
| FLUX.1 schnell | 1024, 1024 | 4 | 1 |
| FLUX.2 klein | 1024, 1024 | 4 | 1 |
| Z-Image Turbo | 1024, 1024 | 8 | 1 |
| Qwen-Image | 1024, 1024 | 20 | 2.5 |

The [guides of stable-diffusion.cpp](https://github.com/leejet/stable-diffusion.cpp/tree/master/docs/models) list the required files and settings for all supported models.   
Sampler and scheduler are selected automatically. `ImageToImage` uses the size of the image. `DiffusionModel.ModelFamily` contains the detected type of the model.   
Distilled models like Turbo, Lightning or FLUX.1 need `WithCfg(1)`. Higher values take twice as long and lead to blurry or oversaturated images.   

#### 3. Seeds and batches
`GenerateImages` returns all images of a batch together with the seed and settings used to create them:
```csharp
foreach (GeneratedImage image in sd.GenerateImages(ImageGenerationParameter.TextToImage("A beautiful tree").WithSize(1024, 1024).WithSeed(-1).WithBatchCount(4)))
{
    File.WriteAllBytes($"{image.Seed}.png", image.AddMetadata(image.Image.ToPng()));
    Console.WriteLine(image.Infotext);
}
```
`AddMetadata` stores the settings in the PNG-file, in the same format as the Stable Diffusion WebUI. They can be read again from PNG-, JPEG- and WebP-files:
```csharp
ImageMetadata? metadata = StableDiffusionCpp.ReadMetadata(File.ReadAllBytes("42.png"));
Console.WriteLine(metadata?.Infotext);
```
`AddMetadata(png, includeScript: true)` also stores the executed [DGL-script](https://github.com/leejet/stable-diffusion.cpp/blob/master/docs/dgl.md). It contains the paths of all models, keep that in mind if you share the image.   

#### 4. Async and cancellation
All long-running methods have an async version:
```csharp
using CancellationTokenSource cancellation = new(TimeSpan.FromMinutes(1));
Image<ColorRGB> tree = await sd.GenerateImageAsync(ImageGenerationParameter.TextToImage("A beautiful tree").WithSize(1024, 1024), cancellation.Token);
```
A model can only run one generation at a time, starting another one throws an exception. Upscaling can't be cancelled.   

#### 5. Generate videos
```csharp
Video video = wan.GenerateVideo(VideoGenerationParameter.TextToVideo("A cute tiger").WithSize(832, 480).WithVideoFrames(33).WithSteps(20));
```
The result contains the frames, the frame rate and the sound if the model supports it.   

#### 6. Use options without a property
Options added by a newer version of stable-diffusion.cpp can be used by their [native name](https://github.com/leejet/stable-diffusion.cpp/blob/master/docs/guides/c_api.md):
```csharp
ImageGenerationParameter.TextToImage("A beautiful tree").WithOption("native_key", 42);
```

#### 7. Run DGL-scripts
[DGL](https://github.com/leejet/stable-diffusion.cpp/blob/master/docs/dgl.md) is the scripting language of stable-diffusion.cpp. Inputs are the parameters of the `main`-function:
```csharp
using DglContext context = new(); // or use the DglContext-property of a DiffusionModel to share the loaded models
using DglResult result = context.Run("fn main(input) { return image::canny(input) }", new DglInput("input", tree));

IImage edges = result.Root.AsImage();
```

To process the resulting image further you can write your own extensions or install one of the [HPPH](https://github.com/DarthAffe/HPPH)-extension sets (version 2.0 or newer):   
[HPPH.SkiaSharp](https://www.nuget.org/packages/HPPH.SkiaSharp)   
[HPPH.System.Drawing](https://www.nuget.org/packages/HPPH.System.Drawing)   
[HPPH.WPF](https://www.nuget.org/packages/HPPH.WPF)

## Development
### Update stable-diffusion.cpp
The native bindings, parameters, enums and `With…`-methods are generated from the files in `Header`:
```
dotnet run --project Generator -- update --ref latest
```
`--ref` can be a release-tag, a commit or `latest`. The command shows a report of everything that changed. The workflow `update-sdcpp` does the same when it's started manually and opens a pull request.

- Generated files start with a comment and are always overwritten. Everything handwritten belongs in the `.Custom.cs`-files next to them.
- Names are derived from the native ones, the rules are in `Generator/NameBuilder.cs`. The documentation consists of the native comments and default values.
- `Generator/mapping.json` only contains the few things which can't be derived, new options don't need an entry. Run `dotnet run --project Generator -- generate` after changing it.
- Options marked as deprecated in the documentation of stable-diffusion.cpp are `[Obsolete]`.
- Options removed upstream are kept as `[Obsolete]` and listed in `Generator/obsolete.json`. Remove them from that file with the next major version.
- The names and checksums of the files to download are part of `Header/upstream.json`. If the commit has no official release, users have to provide their own library.

### Tests
```
dotnet test --project Tests
```
The official CPU version is downloaded to run the tests, no model is needed. Set the environment-variable `SDNET_NATIVE_LIBRARY` to the path of another library to test that one instead.

### Example
The project `Example` generates an image or video with a real model. Run it with a few models before a release, the tests don't cover this:
```
dotnet run --project Example -- image width=1024 height=1024 cfg=1 "diffusion_model_path=<path>" "vae_path=<path>" "clip_l_path=<path>" "t5xxl_path=<path>" params_backend=cpu
```
Use `video` instead of `image` for video models. `prompt`, `width`, `height`, `steps`, `cfg`, `flow_shift`, `seed` and `frames` change the generation, everything else is a [native option](https://github.com/leejet/stable-diffusion.cpp/blob/master/docs/guides/c_api.md) of the model. `params_backend=cpu` is needed if the model doesn't fit into the memory of the GPU.
