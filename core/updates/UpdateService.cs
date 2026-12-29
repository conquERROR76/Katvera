using System.Net;
using System.Security.Cryptography;
using System.Text.Json;

namespace Katvera.Core;

internal sealed class UpdateService : IUpdateService
{
    private const string Repository = "conquERROR76/Katvera";
    private static readonly HttpClient Http = Create();

    private static HttpClient Create()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Katvera");
        return client;
    }

    public async Task<UpdateInfo?> CheckAsync(Version current, CancellationToken cancellationToken = default)
    {
        using var response = await Http.GetAsync($"https://api.github.com/repos/{Repository}/releases/latest", cancellationToken);
        // No release yet, or the repository is private.
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        return Parse(await response.Content.ReadAsStringAsync(cancellationToken), current);
    }

    internal static UpdateInfo? Parse(string json, Version current)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (!Version.TryParse(root.GetProperty("tag_name").GetString()?.TrimStart('v', 'V'), out var version)) return null;
        // 0.2.0 and 0.2.0.0 are the same release.
        static Version Three(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));
        if (Three(version) <= Three(current)) return null;
        foreach (var asset in root.GetProperty("assets").EnumerateArray())
        {
            var name = asset.GetProperty("name").GetString() ?? "";
            var url = asset.GetProperty("browser_download_url").GetString() ?? "";
            var digest = asset.TryGetProperty("digest", out var value) ? value.GetString() : null;
            if (name.StartsWith("Katvera-Setup", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                && url.StartsWith($"https://github.com/{Repository}/releases/download/", StringComparison.OrdinalIgnoreCase)
                && digest?.StartsWith("sha256:", StringComparison.Ordinal) == true)
                return new(Three(version), url, digest[7..], root.GetProperty("html_url").GetString() ?? "");
        }
        return null;
    }

    public async Task<string> DownloadAsync(UpdateInfo update, CancellationToken cancellationToken = default)
    {
        var folder = Directory.CreateTempSubdirectory("KatveraUpdate").FullName;
        var file = Path.Combine(folder, $"Katvera-Setup-{update.Version}.exe");
        await using (var source = await Http.GetStreamAsync(update.Url, cancellationToken))
        await using (var target = File.Create(file)) await source.CopyToAsync(target, cancellationToken);
        await using (var stream = File.OpenRead(file))
            if (Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken)).Equals(update.Sha256, StringComparison.OrdinalIgnoreCase)) return file;
        File.Delete(file);
        throw new InvalidDataException("İndirilen güncelleme doğrulanamadı.").WithText("İndirilen güncelleme doğrulanamadı.", "The downloaded update could not be verified.");
    }
}
