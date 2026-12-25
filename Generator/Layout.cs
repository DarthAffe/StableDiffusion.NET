using System.IO;

namespace StableDiffusion.NET.Generator;

public sealed record Layout(string Root)
{
    #region Constants

    private const string SOLUTION_FILE = "StableDiffusion.NET.slnx";

    #endregion

    #region Properties & Fields

    public string HeaderDirectory => Path.Combine(Root, "Header");
    public string ProjectDirectory => Path.Combine(Root, "StableDiffusion.NET");
    public string MappingFile => Path.Combine(Root, "Generator", "mapping.json");
    public string ObsoleteFile => Path.Combine(Root, "Generator", "obsolete.json");

    #endregion

    #region Methods

    public static Layout Find(string? start = null)
    {
        DirectoryInfo? directory = new(start ?? Directory.GetCurrentDirectory());
        while (directory != null)
        {
            if (File.Exists(Path.Combine(directory.FullName, SOLUTION_FILE)))
                return new Layout(directory.FullName);

            directory = directory.Parent;
        }

        throw new GeneratorException($"{SOLUTION_FILE} not found, run the generator inside of the repository.");
    }

    #endregion
}