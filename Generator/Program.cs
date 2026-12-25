using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;

namespace StableDiffusion.NET.Generator;

public static class Program
{
    #region Constants

    private const string USAGE = """
                                 Usage:
                                   update [--ref <latest|tag|commit>] [--report <file>]   Downloads another version of stable-diffusion.cpp and generates the code for it.
                                   generate [--check]                                     Generates the code for the current version (Header/). With --check nothing is written, but outdated files are an error.
                                 """;

    #endregion

    #region Methods

    public static async Task<int> Main(string[] args)
    {
        try
        {
            string command = args.FirstOrDefault() ?? string.Empty;
            string[] arguments = [.. args.Skip(1)];

            if ((command == "update") && TryParse(arguments, ["--ref", "--report"], [], out Dictionary<string, string?> updateOptions))
            {
                await UpdateAsync(updateOptions.GetValueOrDefault("--ref") ?? "latest", updateOptions.GetValueOrDefault("--report"));
                return 0;
            }

            if ((command == "generate") && TryParse(arguments, [], ["--check"], out Dictionary<string, string?> generateOptions))
                return Generate(generateOptions.ContainsKey("--check"));

            await Console.Error.WriteLineAsync(USAGE);
            return 2;
        }
        catch (Exception ex) when (ex is GeneratorException or IOException or HttpRequestException)
        {
            await Console.Error.WriteLineAsync($"Error: {ex.Message}");
            return 1;
        }
    }

    private static async Task UpdateAsync(string reference, string? reportFile)
    {
        Layout layout = Layout.Find();
        Upstream? previous = Upstream.Exists(layout.HeaderDirectory) ? Upstream.Load(layout.HeaderDirectory) : null;

        // Nothing is changed unless the new version can be processed
        string tempDirectory = Directory.CreateTempSubdirectory("sd-net-generator-").FullName;
        try
        {
            using UpstreamDownloader downloader = new();
            await downloader.DownloadAsync(reference, tempDirectory);

            Upstream current = Upstream.Load(tempDirectory);
            Mapping mapping = Mapping.Load(layout.MappingFile);

            IReadOnlyList<OptionSpec> obsolete = ObsoleteOptions.Load(layout.ObsoleteFile);
            if (previous != null)
                obsolete = ObsoleteOptions.Update(obsolete, previous, current);

            ManagedModel model = new ModelBuilder(mapping, current, obsolete).Build();
            IReadOnlyDictionary<string, string> files = SourceGenerator.Create(current, model);

            Directory.CreateDirectory(layout.HeaderDirectory);
            foreach (string file in Directory.EnumerateFiles(tempDirectory))
                File.Copy(file, Path.Combine(layout.HeaderDirectory, Path.GetFileName(file)), true);

            if ((obsolete.Count > 0) || File.Exists(layout.ObsoleteFile))
                ObsoleteOptions.Save(layout.ObsoleteFile, obsolete);

            SourceGenerator.Write(layout.ProjectDirectory, files);

            string report = Report.Create(previous, current, GetWarnings(current, model));
            if (reportFile != null)
                await File.WriteAllTextAsync(reportFile, report);

            Console.WriteLine(report);
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    private static int Generate(bool check)
    {
        Layout layout = Layout.Find();
        Upstream upstream = Upstream.Load(layout.HeaderDirectory);
        Mapping mapping = Mapping.Load(layout.MappingFile);
        ManagedModel model = new ModelBuilder(mapping, upstream, ObsoleteOptions.Load(layout.ObsoleteFile)).Build();

        foreach (string warning in GetWarnings(upstream, model))
            Console.WriteLine($"Warning: {warning}");

        IReadOnlyDictionary<string, string> files = SourceGenerator.Create(upstream, model);
        IReadOnlyList<string> differences = SourceGenerator.GetDifferences(layout.ProjectDirectory, files);

        foreach (string file in differences)
            Console.WriteLine(check ? $"Outdated: {file}" : $"Updated: {file}");

        if (check && (differences.Count > 0)) return 1;

        if (!check)
            SourceGenerator.Write(layout.ProjectDirectory, files);

        Console.WriteLine($"{files.Count} files for {upstream.Version.Tag} are up to date.");
        return 0;
    }

    private static List<string> GetWarnings(Upstream upstream, ManagedModel model)
        => [.. upstream.GetDocumentationMismatches(), .. model.MissingAssets, .. model.UnusedAssets.Select(x => $"{x} is not used")];

    private static bool TryParse(string[] arguments, string[] valueOptions, string[] flags, out Dictionary<string, string?> options)
    {
        options = [];

        for (int i = 0; i < arguments.Length; i++)
        {
            string argument = arguments[i];

            if (flags.Contains(argument))
                options[argument] = null;
            else if (valueOptions.Contains(argument) && ((i + 1) < arguments.Length))
                options[argument] = arguments[++i];
            else
                return false;
        }

        return true;
    }

    #endregion
}