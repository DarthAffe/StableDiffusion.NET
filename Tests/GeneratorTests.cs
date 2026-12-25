using System.Collections.Generic;
using System.IO;
using System.Linq;
using StableDiffusion.NET.Generator;
using Xunit;

namespace StableDiffusion.NET.Tests;

public class GeneratorTests
{
    [Fact]
    public void GeneratedFilesAreUpToDate()
    {
        IReadOnlyDictionary<string, string> files = SourceGenerator.Create(Repository.Upstream, Repository.Model);

        Assert.Empty(SourceGenerator.GetDifferences(Repository.Layout.ProjectDirectory, files));
    }

    [Fact]
    public void RegistryMatchesDocumentation() => Assert.Empty(Repository.Upstream.GetDocumentationMismatches());

    [Theory]
    [InlineData("vae_path", "VaePath")]
    [InlineData("t5xxl_path", "T5xxlPath")]
    [InlineData("attn_scale", "AttentionScale")]
    [InlineData("wtype", "Quantization")]
    [InlineData("n_threads", "ThreadCount")]
    [InlineData("taylorseer_n_derivatives", "TaylorseerDerivativeCount")]
    [InlineData("dpm++2m_sde", "Dpmpp2MSde")]
    [InlineData("dpm++2mv2", "Dpmpp2Mv2")]
    [InlineData("Q4_0", "Q4_0")]
    [InlineData("4x_scale", "_4XScale")]
    public void NamesAreDerived(string nativeName, string expected) => Assert.Equal(expected, new NameBuilder(Repository.Mapping).ToMemberName(nativeName));

    // Updates have to work without changing the mapping
    [Fact]
    public void NewOptionsNeedNoMapping()
    {
        string source = Repository.ReadHeader("options.cpp").Replace("ctx.number(\"attn_scale\"", "ctx.number(\"new_group.n_new_options\"");
        Upstream current = CreateUpstream(OptionReader.Read(source, Repository.Upstream.Config));

        ManagedModel model = new ModelBuilder(Repository.Mapping, current, []).Build();
        IReadOnlyDictionary<string, string> files = SourceGenerator.Create(current, model);

        Assert.Contains("float NewOptionCount { get; set; } = 0f;", files["Models/Parameter/NewGroupParameter.cs"]);
        Assert.Contains("WithNewGroupNewOptionCount(", files["Models/Parameter/Extensions/DiffusionModelParameterExtension.cs"]);
    }

    [Theory]
    [InlineData("width", "512", "default: 512")]
    [InlineData("strength", "0.75f", "default: 0.75")]
    [InlineData("circular_x", "false", "default: false")]
    [InlineData("sample.method", "SampleMethod.Auto", "default: Auto")]
    [InlineData("control_type", "ControlType.None", "default: None")]
    [InlineData("sample.eta", null, "default: automatic")] // not fixed
    [InlineData("sample.steps", null, "default: 20, some models have their own")]
    [InlineData("prompt", null, null)]
    public void DefaultsAreRead(string key, string? expected, string? doc)
    {
        ManagedProperty property = Repository.Model.Roots.Single(x => x.Operation == Operations.Image).GetAllProperties().Single(x => x.Spec.Key == key);

        Assert.Equal(expected, property.Default);
        Assert.Equal(doc, property.Doc);
        Assert.Equal(expected == null, property.Type.EndsWith('?'));
    }

    // Shared by images and videos
    [Fact]
    public void DifferentDefaultsAreNotUsed()
    {
        Upstream current = CreateUpstream([
            .. Repository.Upstream.Options.Select(x =>
                x.Key == "sample.guidance.distilled_guidance"
                    ? x with { ConfigPaths = [.. x.ConfigPaths, "video.fps"] }
                    : x)
        ]);

        ManagedModel model = new ModelBuilder(Repository.Mapping, current, []).Build();
        Assert.Contains("float? DistilledGuidance { get; set; }", SourceGenerator.Create(current, model)["Models/Parameter/GuidanceParameter.cs"]);
    }

    [Fact]
    public void AllBackendsCanBeDownloaded() => Assert.Empty(Repository.Model.MissingAssets);

    [Fact]
    public void AllOptionsHaveAProperty()
    {
        foreach (ManagedClass root in Repository.Model.Roots)
        {
            IEnumerable<string> expected = Repository.Upstream.Options.Where(x => x.Operations.HasFlag(root.Operation)).Select(x => x.Key);
            IEnumerable<string> actual = root.GetAllProperties().Where(x => x.Spec.RemovedIn == null).Select(x => x.Spec.Key);

            Assert.Equal(expected.Order(), actual.Order());
        }
    }

    [Theory]
    [InlineData("ctx.number(\"attn_scale\"", "ctx.unknown_method(\"attn_scale\"")] // unknown way to register an option
    [InlineData("ctx.number(\"attn_scale\"", "other.number(\"attn_scale\"")] // unknown group
    [InlineData("integer_parameter(\n        \"fps\"", "special_parameter(\n        \"fps\"")] // unknown function
    [InlineData("static void add_context_specs", "static void add_renamed_specs")] // unknown structure
    public void UnknownRegistryPatternsAreAnError(string oldText, string newText)
    {
        string source = Repository.ReadHeader("options.cpp");
        Assert.Contains(oldText, source);

        Assert.Throws<GeneratorException>(() => OptionReader.Read(source.Replace(oldText, newText), Repository.Upstream.Config));
    }

    [Theory]
    [InlineData("context. Deprecated alias for `new_key`: `true` is `off`", "Deprecated alias for 'new_key': 'true' is 'off'")]
    [InlineData("Deprecated.", "Deprecated")]
    [InlineData("context", null)]
    [InlineData("context. Replaces the deprecated `old_key`", null)]
    public void DeprecationsAreReadFromTheDocumentation(string notes, string? expected)
        => Assert.Equal(expected, new DocumentationReader($"| `key` | `bool` | {notes} |").GetDeprecation("key"));

    [Fact]
    public void DeprecatedOptionsAreObsolete()
    {
        Upstream current = CreateUpstream([
            .. Repository.Upstream.Options.Select(x =>
                x.Key == "sample.eta" ? x with { Deprecation = "Deprecated, use \"other\"" } : x)
        ]);

        ManagedModel model = new ModelBuilder(Repository.Mapping, current, []).Build();
        IReadOnlyDictionary<string, string> files = SourceGenerator.Create(current, model);

        const string attribute = "[Obsolete(\"Deprecated, use \\\"other\\\"\")]";
        Assert.Contains(attribute, files["Models/Parameter/SampleParameter.cs"]);
        Assert.Contains(attribute, files["Models/Parameter/Extensions/ImageGenerationParameterExtension.cs"]);
        Assert.Contains("\"sample.eta\"", files["Native/Options/SampleParameterWriter.cs"]);

        Assert.Contains("### Deprecated options", Report.Create(Repository.Upstream, current, []));
        Assert.DoesNotContain("### Deprecated options", Report.Create(current, current, []));
    }

    [Fact]
    public void RemovedOptionsAreKeptAsObsolete()
    {
        Upstream current = CreateUpstreamWithout("sample.eta", "fps");

        IReadOnlyList<OptionSpec> obsolete = ObsoleteOptions.Update([], Repository.Upstream, current);
        Assert.Equal(["fps", "sample.eta"], obsolete.Select(x => x.Key).Order());

        ManagedModel model = new ModelBuilder(Repository.Mapping, current, obsolete).Build();
        IReadOnlyDictionary<string, string> files = SourceGenerator.Create(current, model);
        Assert.Contains("[Obsolete(", files["Models/Parameter/SampleParameter.cs"]);
        Assert.Contains("\"sample.eta\"", files["Native/Options/SampleParameterWriter.cs"]);

        // They are available again if upstream reverts the change
        Assert.Empty(ObsoleteOptions.Update(obsolete, current, Repository.Upstream));
    }

    [Fact]
    public void ObsoleteOptionsCanBeSavedAndLoaded()
    {
        string[] allKeys = [.. Repository.Upstream.Options.Select(x => x.Key)];
        IReadOnlyList<OptionSpec> options = ObsoleteOptions.Update([], Repository.Upstream, CreateUpstreamWithout(allKeys));

        string path = Path.GetTempFileName();
        try
        {
            ObsoleteOptions.Save(path, options);
            IReadOnlyList<OptionSpec> loaded = ObsoleteOptions.Load(path);

            // Records compare lists by reference
            string[] noPaths = [];
            Assert.All(loaded, x => Assert.Empty(x.ConfigPaths));
            Assert.Equal(options.Select(x => x with { ConfigPaths = noPaths }), loaded.Select(x => x with { ConfigPaths = noPaths }));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ReportContainsChangedOptions()
    {
        string report = Report.Create(CreateUpstreamWithout("sample.eta"), Repository.Upstream, []);

        Assert.Contains("sample.eta", report);
        Assert.DoesNotContain("sample.steps", report);
    }

    private static Upstream CreateUpstreamWithout(params string[] keys) => CreateUpstream([
        .. Repository.Upstream.Options.Where(x => !keys.Contains(x.Key))
    ]);

    private static Upstream CreateUpstream(IReadOnlyList<OptionSpec> options)
        => new()
        {
            Version = new UpstreamVersion("test", "0123456789", Repository.Upstream.Version.Assets),
            Api = Repository.Upstream.Api,
            Options = options,
            Config = Repository.Upstream.Config,
            Values = Repository.Upstream.Values,
            Documentation = Repository.Upstream.Documentation
        };
}