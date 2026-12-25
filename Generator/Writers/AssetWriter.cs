using System.Collections.Generic;
using System.Linq;

namespace StableDiffusion.NET.Generator;

internal static class AssetWriter
{
    public static string Write(UpstreamVersion version, IReadOnlyList<ManagedAsset> assets)
        => $$"""
             {{CodeHelper.CreateHeader("Edit Generator/mapping.json instead.")}}

             namespace StableDiffusion.NET;

             internal static partial class NativeRelease
             {
                 #region Constants

                 internal const string TAG = "{{version.Tag}}";

                 #endregion

                 #region Properties & Fields

                 internal static readonly NativeReleaseAsset[] ASSETS =
                 [
             {{CodeHelper.Indent(string.Join(",\n", assets.Select(GenerateAsset)), 2)}}
                 ];

                 #endregion
             }
             """;

    private static string GenerateAsset(ManagedAsset asset)
    {
        string platforms = string.Join(", ", asset.Platforms.Select(x => $"\"{x}\""));

        return $"new(\"{asset.Backend}\", [{platforms}], \"{asset.Asset.Name}\", {asset.Asset.Size}, \"{asset.Asset.Sha256}\")";
    }
}