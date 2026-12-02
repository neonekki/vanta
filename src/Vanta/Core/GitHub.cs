using System.Net.Http;
using System.Text.Json;

namespace Vanta.Core;

public sealed record GitHubAsset(string Name, string Url, string? Sha256, long Size);
public sealed record GitHubRelease(string Tag, string Name, bool Prerelease, bool Draft, List<GitHubAsset> Assets);

public static class GitHub
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Vanta/1.0");
        c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return c;
    }

    public static async Task<List<GitHubRelease>> ReleasesAsync(string repo, int count = 15, CancellationToken ct = default)
    {
        var json = await Http.GetStringAsync($"https://api.github.com/repos/{repo}/releases?per_page={count}", ct);
        using var doc = JsonDocument.Parse(json);
        var list = new List<GitHubRelease>();
        foreach (var r in doc.RootElement.EnumerateArray())
        {
            var assets = new List<GitHubAsset>();
            if (r.TryGetProperty("assets", out var arr))
            {
                foreach (var a in arr.EnumerateArray())
                {
                    var name = a.GetProperty("name").GetString() ?? "";
                    var url = a.GetProperty("browser_download_url").GetString() ?? "";
                    var size = a.TryGetProperty("size", out var s) ? s.GetInt64() : 0;
                    string? hash = null;
                    if (a.TryGetProperty("digest", out var d) && d.ValueKind == JsonValueKind.String)
                    {
                        var digest = d.GetString() ?? "";
                        if (digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) hash = digest[7..].ToLowerInvariant();
                    }
                    assets.Add(new GitHubAsset(name, url, hash, size));
                }
            }
            list.Add(new GitHubRelease(
                r.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "",
                r.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "",
                r.TryGetProperty("prerelease", out var p) && p.GetBoolean(),
                r.TryGetProperty("draft", out var dr) && dr.GetBoolean(),
                assets));
        }
        return list;
    }

    public static async Task<GitHubRelease?> LatestAsync(string repo, CancellationToken ct = default)
    {
        try
        {
            var json = await Http.GetStringAsync($"https://api.github.com/repos/{repo}/releases/latest", ct);
            using var doc = JsonDocument.Parse(json);
            return ParseOne(doc.RootElement);
        }
        catch { return null; }
    }

    private static GitHubRelease ParseOne(JsonElement r)
    {
        var assets = new List<GitHubAsset>();
        if (r.TryGetProperty("assets", out var arr))
        {
            foreach (var a in arr.EnumerateArray())
            {
                var name = a.GetProperty("name").GetString() ?? "";
                var url = a.GetProperty("browser_download_url").GetString() ?? "";
                var size = a.TryGetProperty("size", out var s) ? s.GetInt64() : 0;
                string? hash = null;
                if (a.TryGetProperty("digest", out var d) && d.ValueKind == JsonValueKind.String)
                {
                    var digest = d.GetString() ?? "";
                    if (digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) hash = digest[7..].ToLowerInvariant();
                }
                assets.Add(new GitHubAsset(name, url, hash, size));
            }
        }
        return new GitHubRelease(
            r.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "",
            r.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "",
            r.TryGetProperty("prerelease", out var p) && p.GetBoolean(),
            r.TryGetProperty("draft", out var dr) && dr.GetBoolean(),
            assets);
    }
}
