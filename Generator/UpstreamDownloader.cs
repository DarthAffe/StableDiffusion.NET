using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading.Tasks;

namespace StableDiffusion.NET.Generator;

internal sealed class UpstreamDownloader : IDisposable
{
    #region Constants

    private const string REPOSITORY = "leejet/stable-diffusion.cpp";

    #endregion

    #region Properties & Fields

    private static readonly string[] FILES =
    [
        "include/stable-diffusion.h",
        "src/api/options.cpp",
        "src/config.h",
        "src/config.cpp",
        "src/core/option_types.h",
        "src/core/option_types.cpp",
        "docs/guides/c_api.md"
    ];

    private readonly HttpClient _client = new();

    #endregion

    #region Constructors

    public UpstreamDownloader()
    {
        _client.DefaultRequestHeaders.UserAgent.ParseAdd("sd-net-generator");
    }

    #endregion

    #region Methods

    // The reference is either 'latest', a release-tag or a commit
    public async Task DownloadAsync(string reference, string directory)
    {
        JsonElement? release = reference == "latest"
                                   ? await GetAsync("releases/latest", reference)
                                   : await TryGetAsync($"releases/tags/{Uri.EscapeDataString(reference)}", reference);

        string commitReference = release == null ? reference : GetString(release.Value, "tag_name");
        string commit = GetString(await GetAsync($"commits/{Uri.EscapeDataString(commitReference)}", reference), "sha");

        release ??= await FindReleaseAsync(commit, reference);

        UpstreamVersion version = release == null
                                      ? new UpstreamVersion(reference, commit, [])
                                      : new UpstreamVersion(GetString(release.Value, "tag_name"), commit, GetAssets(release.Value));

        // Download everything first to not end up with a mix of versions if something fails
        string[] contents = await Task.WhenAll(FILES.Select(x => DownloadFileAsync(x, version)));

        Directory.CreateDirectory(directory);
        for (int i = 0; i < FILES.Length; i++)
            await File.WriteAllTextAsync(Path.Combine(directory, Path.GetFileName(FILES[i])), contents[i]);

        await File.WriteAllTextAsync(Path.Combine(directory, Upstream.VERSION_FILE), JsonSerializer.Serialize(version, Upstream.JsonOptions));
    }

    // Every release contains the commit in its name. Older ones than the listed ones have to be specified by their tag
    private async Task<JsonElement?> FindReleaseAsync(string commit, string reference)
    {
        JsonElement releases = await GetAsync("releases?per_page=100", reference);
        foreach (JsonElement release in releases.EnumerateArray())
            if (GetString(release, "tag_name").EndsWith($"-{commit[..7]}", StringComparison.Ordinal))
                return release;

        return null;
    }

    private async Task<string> DownloadFileAsync(string file, UpstreamVersion version)
    {
        using HttpResponseMessage response = await _client.GetAsync($"https://raw.githubusercontent.com/{REPOSITORY}/{version.Commit}/{file}");
        if (!response.IsSuccessStatusCode)
            throw new GeneratorException($"{file} does not exist in {version.Tag}. Either it was moved or the version is older than the options-API (532d2c15).");

        return await response.Content.ReadAsStringAsync();
    }

    private async Task<JsonElement> GetAsync(string path, string reference)
        => await TryGetAsync(path, reference) ?? throw new GeneratorException($"'{reference}' does not exist.");

    private async Task<JsonElement?> TryGetAsync(string path, string reference)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, $"https://api.github.com/repos/{REPOSITORY}/{path}");

        // Only used to prevent running into the rate-limit on shared CI-machines
        string? token = Environment.GetEnvironmentVariable("GITHUB_TOKEN");
        if (!string.IsNullOrEmpty(token))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using HttpResponseMessage response = await _client.SendAsync(request);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.UnprocessableEntity) return null;
        if (!response.IsSuccessStatusCode) throw new GeneratorException($"Unable to resolve '{reference}' ({(int)response.StatusCode} {response.ReasonPhrase}).");

        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private static List<ReleaseAsset> GetAssets(JsonElement release)
    {
        List<ReleaseAsset> assets = [];
        foreach (JsonElement asset in release.GetProperty("assets").EnumerateArray())
        {
            string name = GetString(asset, "name");
            string? digest = asset.GetProperty("digest").GetString();
            if ((digest == null) || !digest.StartsWith("sha256:", StringComparison.Ordinal)) throw new GeneratorException($"There is no SHA-256 for {name}.");

            assets.Add(new ReleaseAsset(name, asset.GetProperty("size").GetInt64(), digest["sha256:".Length..]));
        }

        return [.. assets.OrderBy(x => x.Name, StringComparer.Ordinal)];
    }

    private static string GetString(JsonElement element, string property) => element.GetProperty(property).GetString()!;

    public void Dispose() => _client.Dispose();

    #endregion
}