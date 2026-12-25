namespace StableDiffusion.NET.Generator;

internal static class VersionWriter
{
    public static string Write(UpstreamVersion version)
        => $$"""
             {{CodeHelper.CreateHeader("Use the update-command of the generator to change the version.")}}

             namespace StableDiffusion.NET;

             public static partial class StableDiffusionCpp
             {
                 #region Properties & Fields

                 /// <summary>
                 /// commit of stable-diffusion.cpp this library is made for
                 /// </summary>
                 public static string ExpectedSDCommit => "{{version.ShortCommit}}";

                 #endregion
             }
             """;
}