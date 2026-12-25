using System;
using System.IO;
using StableDiffusion.NET.Generator;

namespace StableDiffusion.NET.Tests;

internal static class Repository
{
    #region Properties & Fields

    public static Layout Layout { get; } = Layout.Find(AppContext.BaseDirectory);
    public static Mapping Mapping { get; } = Mapping.Load(Layout.MappingFile);
    public static Upstream Upstream { get; } = Upstream.Load(Layout.HeaderDirectory);
    public static ManagedModel Model { get; } = new ModelBuilder(Mapping, Upstream, ObsoleteOptions.Load(Layout.ObsoleteFile)).Build();

    #endregion

    #region Methods

    public static string ReadHeader(string file) => File.ReadAllText(Path.Combine(Layout.HeaderDirectory, file)).ReplaceLineEndings("\n");

    #endregion
}