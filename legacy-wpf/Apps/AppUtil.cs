using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Win32;
using Vanta.Core;

namespace Vanta.Apps;

public sealed record UninstallEntry(string Name, string? Location, string? Icon, string? Uninstall);

public sealed class DownloadCheck
{
    public required string Path { get; init; }
    public bool Ok { get; init; }
    public bool HashOk { get; init; }
    public required string HashDetail { get; init; }
    public bool SigOk { get; init; }
    public required string SigDetail { get; init; }
}

public static class AppUtil
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static void CloseProcesses(Action<string> log, params string[] prefixes)
    {
        var closed = new List<string>();
        foreach (var prefix in prefixes)
        {
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (!p.ProcessName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!closed.Contains(p.ProcessName, StringComparer.OrdinalIgnoreCase)) closed.Add(p.ProcessName);
                    try { if (!p.CloseMainWindow()) p.Kill(); } catch { try { p.Kill(); } catch { } }
                }
                catch { }
                finally { p.Dispose(); }
            }
        }
        log(closed.Count > 0 ? "Closed " + string.Join(", ", closed) + "." : "Nothing was running.");
        if (closed.Count > 0) Thread.Sleep(1500);
    }

    public static string TempFile(string name) => Path.Combine(Path.GetTempPath(), "Vanta", name);

    public static string EnsureTemp()
    {
        var dir = Path.Combine(Path.GetTempPath(), "Vanta");
        Directory.CreateDirectory(dir);
        return dir;
    }

    public static string? Existing(params string[] paths)
        => paths.FirstOrDefault(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p));

    public static IEnumerable<UninstallEntry> UninstallEntries()
    {
        var roots = new (RegistryKey Root, string Path)[]
        {
            (Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
            (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"),
            (Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall")
        };
        foreach (var (root, path) in roots)
        {
            using var key = root.OpenSubKey(path, false);
            if (key is null) continue;
            foreach (var name in key.GetSubKeyNames())
            {
                UninstallEntry? entry = null;
                try
                {
                    using var sub = key.OpenSubKey(name, false);
                    if (sub is null) continue;
                    entry = new UninstallEntry(
                        Convert.ToString(sub.GetValue("DisplayName")) ?? "",
                        Convert.ToString(sub.GetValue("InstallLocation")),
                        Convert.ToString(sub.GetValue("DisplayIcon")),
                        Convert.ToString(sub.GetValue("UninstallString")));
                }
                catch { }
                if (entry is not null) yield return entry;
            }
        }
    }

    public static string? FindInstalled(string exeName, params string[] displayPrefixes)
    {
        foreach (var e in UninstallEntries())
        {
            if (!displayPrefixes.Any(p => e.Name.StartsWith(p, StringComparison.OrdinalIgnoreCase))) continue;
            if (!string.IsNullOrWhiteSpace(e.Location))
            {
                var candidate = Path.Combine(e.Location.Trim().Trim('"'), exeName);
                if (File.Exists(candidate)) return candidate;
            }
            if (!string.IsNullOrWhiteSpace(e.Icon))
            {
                var icon = e.Icon.Trim().Trim('"');
                var comma = icon.LastIndexOf(',');
                if (comma > 0) icon = icon[..comma];
                icon = icon.Trim().Trim('"');
                if (icon.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(icon)) return icon;
            }
            if (!string.IsNullOrWhiteSpace(e.Uninstall))
            {
                var u = e.Uninstall.Trim();
                string? parent = null;
                if (u.StartsWith('"'))
                {
                    var end = u.IndexOf('"', 1);
                    if (end > 1) parent = Path.GetDirectoryName(u[1..end]);
                }
                else
                {
                    var space = u.IndexOf(' ');
                    var exe = space > 0 ? u[..space] : u;
                    parent = Path.GetDirectoryName(exe);
                }
                if (parent is not null)
                {
                    var candidate = Path.Combine(parent, exeName);
                    if (File.Exists(candidate)) return candidate;
                }
            }
        }
        return null;
    }

    public static void BackupCopy(string path)
    {
        try { if (File.Exists(path)) File.Copy(path, path + ".bak", true); } catch { }
    }

    public static string ReadText(string path) => File.ReadAllText(path, Encoding.UTF8);

    public static void WriteTextNoBom(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text, new UTF8Encoding(false));
    }

    public static JsonNode? ReadJson(string path)
    {
        try { return JsonNode.Parse(File.ReadAllText(path, Encoding.UTF8)); }
        catch { return null; }
    }

    public static void WriteJson(string path, JsonNode node)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, node.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
    }

    public static JsonNode? JsonPath(JsonNode? root, string dotted)
    {
        var node = root;
        foreach (var part in dotted.Split('.'))
        {
            if (node is not JsonObject obj) return null;
            if (!obj.TryGetPropertyValue(part, out node)) return null;
        }
        return node;
    }

    public static void SetJsonPath(JsonObject root, string dotted, JsonNode? value)
    {
        var parts = dotted.Split('.');
        var node = root;
        for (var i = 0; i < parts.Length - 1; i++)
        {
            if (node[parts[i]] is not JsonObject next)
            {
                next = new JsonObject();
                node[parts[i]] = next;
            }
            node = next;
        }
        node[parts[^1]] = value;
    }

    public static void SetPrefs(string path, IEnumerable<KeyValuePair<string, string>> prefs)
    {
        var lines = new List<string>();
        if (File.Exists(path))
        {
            foreach (var line in File.ReadAllLines(path)) if (line.Length > 0) lines.Add(line);
            BackupCopy(path);
        }
        foreach (var pref in prefs)
        {
            var index = lines.FindIndex(l => l.StartsWith(pref.Key + "=", StringComparison.Ordinal));
            var entry = pref.Key + "=" + pref.Value;
            if (index >= 0) lines[index] = entry;
            else lines.Add(entry);
        }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllLines(path, lines, new UTF8Encoding(false));
    }

    public static string? GetPref(string path, string key)
    {
        if (!File.Exists(path)) return null;
        foreach (var line in File.ReadAllLines(path))
            if (line.StartsWith(key + "=", StringComparison.Ordinal)) return line[(key.Length + 1)..];
        return null;
    }

    public static async Task<DownloadCheck> DownloadChecked(
        GitHubAsset asset, string what, string? publisher, bool requireHash, TaskContext ctx, bool allowUnsigned = false)
    {
        var dst = TempFile(Guid.NewGuid().ToString("N") + Path.GetExtension(asset.Name));
        ctx.Log("Downloading " + asset.Name + " (" + (asset.Size / 1048576.0).ToString("F1") + " MB).");
        await Downloader.DownloadAsync(asset.Url, dst, ctx.Log, ctx.Cancellation);

        var hashOk = true;
        var hashDetail = "GitHub lists no checksum for this file";
        if (!string.IsNullOrWhiteSpace(asset.Sha256))
        {
            var have = Downloader.Sha256(dst);
            hashOk = have.Equals(asset.Sha256, StringComparison.OrdinalIgnoreCase);
            hashDetail = hashOk ? "SHA-256 matches the one GitHub lists" : "SHA-256 does not match";
        }
        else if (requireHash)
        {
            hashOk = false;
            hashDetail = "GitHub lists no checksum for this file, so it was not run";
        }

        var sigOk = true;
        var sigDetail = "not checked";
        if (!string.IsNullOrWhiteSpace(publisher) && hashOk)
        {
            var sig = await Downloader.VerifySignatureAsync(dst, publisher, ctx.Cancellation);
            sigOk = sig.Ok;
            sigDetail = sig.Detail;
        }

        if (!hashOk || (!sigOk && !allowUnsigned))
        {
            try { File.Delete(dst); } catch { }
        }
        return new DownloadCheck
        {
            Path = dst,
            Ok = hashOk && sigOk,
            HashOk = hashOk,
            HashDetail = hashDetail,
            SigOk = sigOk,
            SigDetail = sigDetail
        };
    }

    public static async Task<(bool Ok, string Detail)> SourceForgeNewest(TaskContext ctx, string project, string pattern, string what)
    {
        var url = "https://sourceforge.net/projects/" + project + "/rss?path=/";
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("curl/8.0");
        var xml = await http.GetStringAsync(url, ctx.Cancellation);
        var doc = System.Xml.Linq.XDocument.Parse(xml);
        foreach (var item in doc.Descendants("item"))
        {
            var title = item.Element("title")?.Value ?? "";
            if (!System.Text.RegularExpressions.Regex.IsMatch(title, pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase)) continue;
            var link = item.Element("link")?.Value ?? "";
            if (string.IsNullOrWhiteSpace(link)) continue;
            var name = title.Split('/').Last();
            var dst = TempFile(name);
            ctx.Log("Downloading " + name + ".");
            using var response = await http.GetAsync(link, HttpCompletionOption.ResponseHeadersRead, ctx.Cancellation);
            response.EnsureSuccessStatusCode();
            await using (var input = await response.Content.ReadAsStreamAsync(ctx.Cancellation))
            await using (var output = File.Create(dst))
                await input.CopyToAsync(output, ctx.Cancellation);
            var info = new FileInfo(dst);
            await using (var fs = File.OpenRead(dst))
            {
                var b0 = fs.ReadByte();
                var b1 = fs.ReadByte();
                if (info.Length <= 200 * 1024 || b0 != 'M' || b1 != 'Z')
                {
                    fs.Close();
                    try { File.Delete(dst); } catch { }
                    ctx.Warn("The download was not an installer (the site sent a web page instead).");
                    return (false, dst);
                }
            }
            ctx.Log("Downloaded " + name + " (" + (info.Length / 1048576.0).ToString("F1") + " MB).");
            return (true, dst);
        }
        return (false, "");
    }

    public static void OpenFolder(string path) => Win32.OpenFolder(path);
}
