using System.IO;
using System.Net.Http;
using System.Security.Cryptography;

namespace Vanta.Core;

public static class Downloader
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Vanta/1.0");
        return c;
    }

    public static async Task<long> DownloadAsync(string url, string destination, Action<string> log, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength ?? 0;
        await using (var input = await response.Content.ReadAsStreamAsync(ct))
        await using (var output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
        {
            var buffer = new byte[81920];
            long read = 0, lastReport = 0;
            int n;
            while ((n = await input.ReadAsync(buffer, ct)) > 0)
            {
                await output.WriteAsync(buffer.AsMemory(0, n), ct);
                read += n;
                if (read - lastReport > 8 * 1024 * 1024)
                {
                    lastReport = read;
                    log(total > 0 ? $"Downloaded {read / 1048576.0:F1} of {total / 1048576.0:F1} MB" : $"Downloaded {read / 1048576.0:F1} MB");
                }
            }
            lastReport = read;
        }
        var length = new FileInfo(destination).Length;
        log($"Downloaded {length / 1048576.0:F1} MB.");
        return length;
    }

    public static string Sha256(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    public static async Task<bool> IsValidInstallerAsync(string path, long minBytes = 200 * 1024)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length < minBytes) return false;
            await using var fs = File.OpenRead(path);
            int b0 = fs.ReadByte(), b1 = fs.ReadByte();
            return b0 == 'M' && b1 == 'Z' || path.EndsWith(".msi", StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    public static async Task<(bool Ok, string Detail)> VerifySignatureAsync(string path, string publisherPattern, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(publisherPattern)) return (true, "signature not checked");
        var safe = path.Replace("'", "''");
        var script = "$s = Get-AuthenticodeSignature -LiteralPath '" + safe + "'; $who = ''; if ($s.SignerCertificate) { $who = $s.SignerCertificate.Subject }; [pscustomobject]@{ Status = [string]$s.Status; Who = $who } | ConvertTo-Json -Compress";
        try
        {
            var r = await ProcessRunner.PowerShellAsync(script, ct);
            using var doc = System.Text.Json.JsonDocument.Parse(r.Output);
            var status = doc.RootElement.GetProperty("Status").GetString() ?? "";
            var who = doc.RootElement.GetProperty("Who").GetString() ?? "";
            var ok = status.Equals("Valid", StringComparison.OrdinalIgnoreCase) && System.Text.RegularExpressions.Regex.IsMatch(who, publisherPattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            return (ok, ok ? "valid signature from " + publisherPattern : status + (string.IsNullOrWhiteSpace(who) ? "" : " (" + who + ")"));
        }
        catch (Exception ex) { return (false, ex.Message); }
    }
}
