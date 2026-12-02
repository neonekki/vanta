using System.Diagnostics;
using System.IO;
using System.Text;

namespace Vanta.Core;

public static class ProcessRunner
{
    public sealed record Result(int Code, string Output);

    public static async Task<Result> CaptureAsync(string exe, IEnumerable<string> args, CancellationToken ct = default)
    {
        var sb = new StringBuilder();
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = new Process { StartInfo = psi };
        p.OutputDataReceived += (_, e) => { if (e.Data is not null) lock (sb) sb.AppendLine(e.Data); };
        p.ErrorDataReceived += (_, e) => { if (e.Data is not null) lock (sb) sb.AppendLine(e.Data); };
        p.Start();
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        await p.WaitForExitAsync(ct);
        return new Result(p.ExitCode, sb.ToString().TrimEnd());
    }

    public static async Task<int> RunAsync(string exe, IEnumerable<string> args, Action<string>? log, CancellationToken ct = default)
    {
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = new Process { StartInfo = psi };
        p.OutputDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) log?.Invoke(e.Data); };
        p.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) log?.Invoke(e.Data); };
        p.Start();
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        try { await p.WaitForExitAsync(ct); }
        catch (OperationCanceledException) { try { p.Kill(true); } catch { } throw; }
        return p.ExitCode;
    }

    public static async Task<int> RunElevatedAsync(string exe, string arguments, Action<string>? log, CancellationToken ct = default)
    {
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = true,
            Verb = "runas",
            Arguments = arguments,
            WorkingDirectory = Path.GetDirectoryName(exe) ?? Environment.CurrentDirectory
        };
        using var p = Process.Start(psi) ?? throw new InvalidOperationException("The elevated process did not start.");
        log?.Invoke("Windows is asking for administrator permission.");
        await p.WaitForExitAsync(ct);
        return p.ExitCode;
    }

    public static async Task<int> RunVisibleAsync(string exe, string arguments, Action<string>? log, CancellationToken ct = default, int timeoutMinutes = 30)
    {
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = true,
            Arguments = arguments,
            WorkingDirectory = Path.GetDirectoryName(exe) ?? Environment.CurrentDirectory
        };
        using var p = Process.Start(psi) ?? throw new InvalidOperationException("The installer did not start.");
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromMinutes(timeoutMinutes));
        try
        {
            await p.WaitForExitAsync(cts.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            log?.Invoke("The installer did not finish in time. It may still be open.");
            return -1;
        }
        return p.ExitCode;
    }

    public static async Task<Result> PowerShellAsync(string script, CancellationToken ct = default)
    {
        return await CaptureAsync("powershell.exe", new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", script }, ct);
    }
}
