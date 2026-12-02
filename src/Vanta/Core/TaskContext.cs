using System.Collections.Concurrent;

namespace Vanta.Core;

public sealed class TaskContext
{
    public required string TaskId { get; init; }
    public required Dictionary<string, string> Payload { get; init; }
    public required bool Elevated { get; init; }
    public required CancellationToken Cancellation { get; init; }
    public required Action<string> Write { get; init; }
    public List<Tweaks.TweakResult> Results { get; } = new();

    private readonly ConcurrentDictionary<string, string> _values = new(StringComparer.OrdinalIgnoreCase);

    public string? Get(string key) => _values.TryGetValue(key, out var value) ? value : null;
    public void Set(string key, string value) => _values[key] = value;

    public void Log(string line) => Write(line);

    public void Ok(string line) => Write("[ok] " + line);
    public void Warn(string line) => Write("[!!] " + line);
    public void Step(string line) => Write("-- " + line);

    public void Add(Tweaks.TweakResult result)
    {
        Results.Add(result);
        Write((result.Ok ? "[ok] " : "[!!] ") + result.Label + (string.IsNullOrWhiteSpace(result.Detail) ? "" : "  (" + result.Detail + ")"));
    }

    public void AddRange(IEnumerable<Tweaks.TweakResult> results)
    {
        foreach (var r in results) Add(r);
    }

    public async Task<int> RunAsync(string exe, params string[] args) => await ProcessRunner.RunAsync(exe, args, Log, Cancellation);

    public async Task<int> RunVisibleAsync(string exe, string args = "", int timeoutMinutes = 30)
        => await ProcessRunner.RunVisibleAsync(exe, args, Log, Cancellation, timeoutMinutes);

    public async Task<string> PowerShellAsync(string script)
    {
        var result = await ProcessRunner.PowerShellAsync(script, Cancellation);
        if (!string.IsNullOrWhiteSpace(result.Output)) Log(result.Output);
        return result.Output;
    }

    public async Task<bool> DownloadAsync(string url, string destination, long minBytes = 0)
    {
        var length = await Downloader.DownloadAsync(url, destination, Log, Cancellation);
        if (length < minBytes) throw new InvalidOperationException("The download was smaller than expected.");
        return true;
    }

    public bool IsAdmin => Elevated || Win32.IsAdmin();
}
