using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace StableDiffusion.NET.Generator;

public static class SourceGenerator
{
    #region Properties & Fields

    private static readonly UTF8Encoding ENCODING = new(true);

    #endregion

    #region Methods

    // The keys are paths relative to the project
    public static IReadOnlyDictionary<string, string> Create(Upstream upstream, ManagedModel model)
    {
        ManagedEnum[] enums = [.. model.Enums.DistinctBy(x => x.Name)];

        Dictionary<string, string> files = new()
        {
            ["Native/Native.cs"] = new NativeWriter(upstream.Api, model).Write(),
            ["Native/NativeRelease.Assets.cs"] = AssetWriter.Write(upstream.Version, model.Assets),
            ["StableDiffusionCpp.Version.cs"] = VersionWriter.Write(upstream.Version),
            ["Extensions/EnumExtension.cs"] = EnumExtensionWriter.Write(enums)
        };

        foreach (ManagedEnum type in enums)
            files[$"Enums/{type.Name}.cs"] = EnumWriter.Write(type);

        foreach (ManagedClass type in model.Roots.Concat(model.Groups))
        {
            files[$"Models/Parameter/{type.Name}.cs"] = ParameterWriter.Write(type);
            files[$"Native/Options/{type.Name}Writer.cs"] = OptionWriter.Write(type);
        }

        foreach (ManagedClass type in model.Roots)
            files[$"Models/Parameter/Extensions/{type.Extension}.cs"] = ExtensionWriter.Write(type);

        return files.ToDictionary(x => x.Key, x => x.Value.ReplaceLineEndings("\r\n"));
    }

    // Everything that is missing, different or no longer generated
    public static IReadOnlyList<string> GetDifferences(string projectDirectory, IReadOnlyDictionary<string, string> files)
    {
        List<string> differences = [.. GetGeneratedFiles(projectDirectory).Except(files.Keys)];

        foreach ((string file, string content) in files)
            if (!IsUpToDate(Path.Combine(projectDirectory, file), content))
                differences.Add(file);

        return [.. differences.Order()];
    }

    public static void Write(string projectDirectory, IReadOnlyDictionary<string, string> files)
    {
        foreach ((string file, string content) in files)
        {
            string path = Path.Combine(projectDirectory, file);
            if (IsUpToDate(path, content)) continue;

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content, ENCODING);
        }

        foreach (string file in GetGeneratedFiles(projectDirectory).Except(files.Keys))
            File.Delete(Path.Combine(projectDirectory, file));
    }

    // Generated files are recognized by their first line, handwritten ones are never touched
    private static List<string> GetGeneratedFiles(string projectDirectory)
    {
        List<string> files = [];
        foreach (string path in Directory.EnumerateFiles(projectDirectory, "*.cs", SearchOption.AllDirectories))
        {
            string file = Path.GetRelativePath(projectDirectory, path).Replace('\\', '/');
            if (file.StartsWith("bin/", StringComparison.Ordinal) || file.StartsWith("obj/", StringComparison.Ordinal)) continue;

            string? firstLine = File.ReadLines(path).FirstOrDefault();
            if ((firstLine != null) && firstLine.StartsWith(CodeHelper.MARKER, StringComparison.Ordinal))
                files.Add(file);
        }

        return files;
    }

    // Line endings depend on the git-configuration
    private static bool IsUpToDate(string path, string content)
        => File.Exists(path) && (File.ReadAllText(path).ReplaceLineEndings("\n") == content.ReplaceLineEndings("\n"));

    #endregion
}