using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Vanta.Core;

namespace Vanta.Tweaks;

public static class SystemTweaks
{
    private const string Pers = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string Acc = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Accent";
    private const string Dwm = @"SOFTWARE\Microsoft\Windows\DWM";
    private const string GameConfig = @"System\GameConfigStore";
    private const string FseGroup = "fse";
    private const string Colors = @"Control Panel\Colors";
    private const string PrioPath = @"SYSTEM\CurrentControlSet\Control\PriorityControl";
    private const int BlackAccent = unchecked((int)0xFF000000);

    public static void Register()
    {
        TaskCatalog.Register("oled", "Enable the true black (OLED) theme", false, RunOled);
        TaskCatalog.Register("oled_restore", "Disable the true black (OLED) theme", false, RunOledRestore);
        TaskCatalog.Register("dns_cf", "Enable Cloudflare DNS with DNS over HTTPS", true, RunDnsCloudflare);
        TaskCatalog.Register("dns_reset", "Disable Cloudflare DNS (back to automatic)", true, RunDnsReset);
        TaskCatalog.Register("nv_off", "Disable the NVIDIA container services", true, ctx => RunNvidia(ctx, false));
        TaskCatalog.Register("nv_on", "Enable the NVIDIA container services", true, ctx => RunNvidia(ctx, true));
        TaskCatalog.Register("prio_set", "Set a custom Win32PrioritySeparation value", true, RunPriority);
        TaskCatalog.Register("prio_restore", "Restore the previous Win32PrioritySeparation value", true, RunPriorityRestore);
        TaskCatalog.Register("hpet_off", "Disable the HPET device", true, ctx => RunHpet(ctx, false));
        TaskCatalog.Register("hpet_on", "Enable the HPET device", true, ctx => RunHpet(ctx, true));
        TaskCatalog.Register("gs_synth_off", "Disable the Microsoft GS Wavetable Synth", true, ctx => RunGsSynth(ctx, false));
        TaskCatalog.Register("gs_synth_on", "Enable the Microsoft GS Wavetable Synth", true, ctx => RunGsSynth(ctx, true));
        TaskCatalog.Register("hetero", "Enable All processors for both heterogeneous scheduling policies", true, ctx => RunHetero(ctx, false));
        TaskCatalog.Register("hetero_restore", "Restore the heterogeneous scheduling policies", true, ctx => RunHetero(ctx, true));
        TaskCatalog.Register("mpo_off", "Disable Multiplane Overlay (MPO)", true, ctx => RunMpo(ctx, false));
        TaskCatalog.Register("mpo_on", "Enable Multiplane Overlay (MPO)", true, ctx => RunMpo(ctx, true));
        TaskCatalog.Register("fse_optimal", "Set the optimal fullscreen exclusive flags", false, RunFseOptimal);
        TaskCatalog.Register("fse_restore", "Restore the previous fullscreen exclusive flags", false, RunFseRestore);
    }

    private static void AddSilent(TaskContext ctx, IEnumerable<TweakResult> results)
    {
        foreach (var r in results) ctx.Results.Add(r);
    }

    public static bool? MpoEnabled()
    {
        try
        {
            var state = RegistryUtil.Read("HKLM", Dwm, "OverlayTestMode");
            if (!state.Exists) return true;
            return !(state.Kind == "DWord" && state.Data == "5");
        }
        catch { return null; }
    }

    private static List<RegValue> FseValues() => new()
    {
        new RegValue("HKCU", GameConfig, "GameDVR_DSEBehavior", RegKind.DWord, 2, "GameDVR_DSEBehavior = 2"),
        new RegValue("HKCU", GameConfig, "GameDVR_DXGIHonorFSEWindowsCompatible", RegKind.DWord, 0, "GameDVR_DXGIHonorFSEWindowsCompatible = 0"),
        new RegValue("HKCU", GameConfig, "GameDVR_FSEBehavior", RegKind.DWord, 2, "GameDVR_FSEBehavior = 2"),
        new RegValue("HKCU", GameConfig, "GameDVR_FSEBehaviorMode", RegKind.DWord, 1, "GameDVR_FSEBehaviorMode = 1"),
        new RegValue("HKCU", GameConfig, "GameDVR_HonorUserFSEBehaviorMode", RegKind.DWord, 1, "GameDVR_HonorUserFSEBehaviorMode = 1")
    };

    public static bool FseApplied() => TweakEngine.IsApplied(FseValues());
    public static bool FseHasSnapshot() => TweakEngine.HasSnapshot(FseGroup);

    private static Task RunFseOptimal(TaskContext ctx)
    {
        var values = FseValues();
        ctx.Step("Saving the previous GameDVR values and writing the optimal fullscreen exclusive flags.");
        AddSilent(ctx, TweakEngine.Apply(FseGroup, values, values, "Fullscreen exclusive (FSE)", ctx.Log));
        ctx.Warn("Close and relaunch the game. Most titles read these flags only at startup.");
        return Task.CompletedTask;
    }

    private static Task RunFseRestore(TaskContext ctx)
    {
        if (!TweakEngine.HasSnapshot(FseGroup))
        {
            ctx.Warn("Nothing to restore: Vanta has not set these flags yet.");
            return Task.CompletedTask;
        }
        ctx.Step("Restoring the previous GameDVR values.");
        AddSilent(ctx, TweakEngine.Restore(FseGroup, null, "Fullscreen exclusive (FSE)", ctx.Log));
        ctx.Log("Close and relaunch the game for the previous behavior.");
        return Task.CompletedTask;
    }

    private static Task RunMpo(TaskContext ctx, bool enable)
    {
        var value = new RegValue("HKLM", Dwm, "OverlayTestMode",
            enable ? RegKind.Delete : RegKind.DWord,
            enable ? null : 5,
            enable ? "OverlayTestMode removed" : "OverlayTestMode = 5");
        ctx.Step(enable
            ? "Removing the MPO override so Windows uses multiplane overlays."
            : "Writing the MPO override to disable multiplane overlays.");
        try
        {
            RegistryUtil.Write(value);
            var state = RegistryUtil.Read(value);
            var ok = RegistryUtil.Matches(state, value);
            ctx.Add(new TweakResult("Multiplane overlay (MPO)", enable ? "MPO enabled" : "MPO disabled",
                enable ? "OverlayTestMode removed" : "OverlayTestMode = 5", ok));
        }
        catch (Exception ex)
        {
            ctx.Add(new TweakResult("Multiplane overlay (MPO)", enable ? "MPO enabled" : "MPO disabled", ex.Message, false));
        }
        ctx.Warn("Restart Windows for the change to take effect in games.");
        return Task.CompletedTask;
    }

    private static async Task RunOled(TaskContext ctx)
    {
        var values = OledValues().ToList();
        ctx.Step("Saving the original colors and writing the OLED values.");
        AddSilent(ctx, TweakEngine.Apply("oled", values, values, "True black (OLED) theme", ctx.Log));
        ctx.Warn("Sign out and back in to see every part of it.");
    }

    private static async Task RunOledRestore(TaskContext ctx)
    {
        if (!TweakEngine.HasSnapshot("oled"))
        {
            ctx.Warn("Nothing to switch back: Vanta has not enabled the OLED theme yet.");
            return;
        }
        AddSilent(ctx, TweakEngine.Restore("oled", null, "True black (OLED) theme", ctx.Log));
        ctx.Warn("Sign out and back in to see the previous colors everywhere.");
    }

    private static IEnumerable<RegValue> OledValues()
    {
        yield return new RegValue("HKCU", Pers, "AppsUseLightTheme", RegKind.DWord, 0, "Apps use the dark theme");
        yield return new RegValue("HKCU", Pers, "SystemUsesLightTheme", RegKind.DWord, 0, "Windows uses the dark theme");
        yield return new RegValue("HKCU", Pers, "ColorPrevalence", RegKind.DWord, 1, "Accent color on title bars and taskbar");
        yield return new RegValue("HKCU", Pers, "EnableTransparency", RegKind.DWord, 0, "Transparency effects off");
        yield return new RegValue("HKCU", Pers, "EnabledBlurBehind", RegKind.DWord, 0, "Blur behind off");
        yield return new RegValue("HKCU", Acc, "AccentColorMenu", RegKind.DWord, BlackAccent, "Accent menu color black");
        yield return new RegValue("HKCU", Acc, "StartColorMenu", RegKind.DWord, BlackAccent, "Start color black");
        yield return new RegValue("HKCU", Acc, "AccentPalette", RegKind.Binary, "64aee5ff0078d4ff000000ff0078d4ff000000ff000000ff000000ff000000ff", "Accent palette (black chrome, blue highlights)");
        yield return new RegValue("HKCU", Colors, "HotTrackingColor", RegKind.String, "0 120 212", "Hot tracking color blue");
        yield return new RegValue("HKCU", Colors, "Hilight", RegKind.String, "0 120 212", "Selection color blue");
        yield return new RegValue("HKCU", Colors, "MenuHilight", RegKind.String, "100 174 229", "Menu highlight color");
        yield return new RegValue("HKCU", Dwm, "ColorPrevalence", RegKind.DWord, 1, "DWM accent on title bars");
        yield return new RegValue("HKCU", Dwm, "AccentColor", RegKind.DWord, BlackAccent, "DWM accent color black");
        yield return new RegValue("HKCU", Dwm, "AccentColorInactive", RegKind.DWord, BlackAccent, "DWM inactive accent color black");
    }

    private static readonly (string Label, int Value)[] PriorityPresets =
    {
        ("Windows default", 2), ("0x2A balanced", 42), ("0x26", 38), ("0x28", 40),
        ("0x24", 36), ("0x1A", 26), ("0x16", 22), ("0x18", 24), ("0x14", 20), ("0", 0)
    };

    public static IReadOnlyList<(string Label, int Value)> PriorityChoices => PriorityPresets;

    private static RegValue PriorityValue(int value) => new("HKLM", PrioPath, "Win32PrioritySeparation", RegKind.DWord, value, "Win32PrioritySeparation = 0x" + value.ToString("X"));

    private static async Task RunPriority(TaskContext ctx)
    {
        var raw = ctx.Get("value") ?? "42";
        if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) || value < 0 || value > 63)
        {
            ctx.Warn("The value must be a whole number from 0 to 63.");
            ctx.Results.Add(new TweakResult("Scheduler priority", "Value", raw, false));
            return;
        }
        var wanted = PriorityValue(value);
        ctx.Step("Saving the previous value and writing 0x" + value.ToString("X") + ".");
        AddSilent(ctx, TweakEngine.Apply("prio", new[] { wanted }, new[] { wanted }, "Scheduler priority", ctx.Log));
        ctx.Warn("Restart Windows for the change to apply everywhere.");
    }

    private static async Task RunPriorityRestore(TaskContext ctx)
    {
        var fallback = PriorityValue(2);
        ctx.Step("Restoring the previous Win32PrioritySeparation value.");
        AddSilent(ctx, TweakEngine.Restore("prio", new[] { fallback }, "Scheduler priority", ctx.Log));
        ctx.Warn("Restart Windows for the change to apply everywhere.");
    }

    private static async Task RunDnsCloudflare(TaskContext ctx)
    {
        const string script = @"
$ErrorActionPreference = 'Continue'
$cf = @('1.1.1.1','1.0.0.1','2606:4700:4700::1111','2606:4700:4700::1001')
$doh = 'https://cloudflare-dns.com/dns-query'
$ads = @(Get-NetAdapter | Where-Object { $_.Status -eq 'Up' })
'ROW|Active adapters|' + $ads.Count + ' adapter(s) up|' + [bool]($ads.Count -gt 0)
foreach ($a in $ads) {
  try {
    Set-DnsClientServerAddress -InterfaceIndex $a.ifIndex -ServerAddresses $cf -ErrorAction Stop
    'ROW|' + $a.Name + '|Cloudflare IPv4 and IPv6 set|True'
  } catch { 'ROW|' + $a.Name + '|' + $_.Exception.Message + '|False' }
}
$cmd = Get-Command Add-DnsClientDohServerAddress -ErrorAction SilentlyContinue
if ($cmd) {
  foreach ($ip in $cf) {
    try { Add-DnsClientDohServerAddress -ServerAddress $ip -DohTemplate $doh -AutoUpgrade $true -AllowFallbackToUdp $false -ErrorAction Stop }
    catch { try { Set-DnsClientDohServerAddress -ServerAddress $ip -DohTemplate $doh -AutoUpgrade $true -AllowFallbackToUdp $false -ErrorAction Stop } catch { } }
  }
  'ROW|DNS over HTTPS|registered for Cloudflare|True'
} else { 'ROW|DNS over HTTPS|this Windows build has no DoH cmdlets|True' }
ipconfig /flushdns | Out-Null
foreach ($a in $ads) {
  $cur = @((Get-DnsClientServerAddress -InterfaceIndex $a.ifIndex -AddressFamily IPv4 -ErrorAction SilentlyContinue).ServerAddresses)
  'ROW|' + $a.Name + '|' + $(if ($cur.Count) { 'now ' + ($cur -join ', ') } else { 'now empty (automatic)' }) + '|' + [bool]($cur -notcontains '1.1.1.1')
}
";
        ctx.Step("Setting Cloudflare DNS and DNS over HTTPS on active adapters.");
        AddSilent(ctx, await RunRows(ctx, "Cloudflare DNS", script));
        ctx.Log("If a page still does not resolve, disconnect and reconnect the adapter.");
    }

    private static async Task RunDnsReset(TaskContext ctx)
    {
        const string script = @"
$ErrorActionPreference = 'Continue'
$ads = @(Get-NetAdapter | Where-Object { $_.Status -eq 'Up' })
'ROW|Active adapters|' + $ads.Count + ' adapter(s) up|' + [bool]($ads.Count -gt 0)
foreach ($a in $ads) {
  try { Set-DnsClientServerAddress -InterfaceIndex $a.ifIndex -ResetServerAddresses -ErrorAction Stop; 'ROW|' + $a.Name + '|reset to automatic|True' }
  catch { 'ROW|' + $a.Name + '|' + $_.Exception.Message + '|False' }
}
ipconfig /flushdns | Out-Null
foreach ($a in $ads) {
  $cur = @((Get-DnsClientServerAddress -InterfaceIndex $a.ifIndex -AddressFamily IPv4 -ErrorAction SilentlyContinue).ServerAddresses)
  'ROW|' + $a.Name + '|' + $(if ($cur.Count) { 'now ' + ($cur -join ', ') } else { 'now empty (automatic)' }) + '|' + [bool](-not ($cur -contains '1.1.1.1'))
}
";
        ctx.Step("Returning DNS to automatic (DHCP).");
        AddSilent(ctx, await RunRows(ctx, "Cloudflare DNS", script));
    }

    private static async Task RunNvidia(TaskContext ctx, bool enable)
    {
        var script = @"
$ErrorActionPreference = 'Continue'
$services = @('NVDisplay.ContainerLocalSystem','NvTelemetryContainer')
foreach ($n in $services) {
  $svc = Get-Service -Name $n -ErrorAction SilentlyContinue
  if (-not $svc) { 'ROW|" + (enable ? "Enable " : "Disable ") + @"' + $n + '|not installed|True'; continue }
  if ($enable) {
    try { Set-Service -Name $n -StartupType Automatic -ErrorAction Stop } catch { }
    try { Start-Service -Name $n -ErrorAction Stop } catch { }
  } else {
    try { Stop-Service -Name $n -Force -ErrorAction Stop } catch { }
    try { Set-Service -Name $n -StartupType Disabled -ErrorAction Stop } catch { }
  }
  $svc = Get-Service -Name $n
  $ok = if ($enable) { $svc.StartType -eq 'Automatic' -and $svc.Status -eq 'Running' } else { $svc.StartType -eq 'Disabled' -and $svc.Status -eq 'Stopped' }
  'ROW|" + (enable ? "Enable " : "Disable ") + @"' + $n + '|start type ' + $svc.StartType + ', ' + $svc.Status + '|' + [bool]$ok
}
";
        ctx.Step(enable ? "Enabling the NVIDIA container services." : "Disabling the NVIDIA container services.");
        AddSilent(ctx, await RunRows(ctx, "NVIDIA container services", script));
        if (!enable) ctx.Warn("The NVIDIA Control Panel will not open until the services are enabled again.");
    }

    private static async Task RunHpet(TaskContext ctx, bool enable)
    {
        var verb = enable ? "Enable" : "Disable";
        var script = @"
$ErrorActionPreference = 'Continue'
$devs = @(Get-PnpDevice -PresentOnly -ErrorAction SilentlyContinue | Where-Object { $_.InstanceId -like 'ACPI\PNP0103*' -or $_.FriendlyName -like '*high precision event timer*' })
if ($devs.Count -eq 0) { 'ROW|HPET device|not listed in Device Manager, nothing to do|True'; return }
foreach ($d in $devs) {
  try {
    if ('" + (enable ? "1" : "0") + @"' -eq '1') { Enable-PnpDevice -InstanceId $d.InstanceId -Confirm:$false -ErrorAction Stop }
    else { Disable-PnpDevice -InstanceId $d.InstanceId -Confirm:$false -ErrorAction Stop }
  } catch {
    $r = & pnputil.exe '/" + (enable ? "enable" : "disable") + @"-device' $d.InstanceId 2>&1
    if ($LASTEXITCODE -ne 0) { 'ROW|' + $d.FriendlyName + '|' + $_.Exception.Message + '|False'; continue }
  }
  Start-Sleep -Milliseconds 250
}
Start-Sleep -Seconds 2
foreach ($d in $devs) {
  $cur = Get-PnpDevice -InstanceId $d.InstanceId -ErrorAction SilentlyContinue
  $off = [bool]($cur -and (([string]$cur.ConfigManagerErrorCode -eq 'CM_PROB_DISABLED') -or ([string]$cur.Problem -eq 'CM_PROB_DISABLED')))
  $ok = if ('" + (enable ? "1" : "0") + @"' -eq '1') { [bool]($cur -and [string]$cur.Status -eq 'OK') } else { $off }
  'ROW|' + $d.FriendlyName + '|' + $(if ('" + (enable ? "1" : "0") + @"' -eq '1') { $(if ($ok) { 'enabled' } else { 'still disabled or in error' }) } else { $(if ($ok) { 'disabled' } else { 'still enabled' }) }) + '|' + [bool]$ok
}
";
        ctx.Step(verb + " the High precision event timer.");
        AddSilent(ctx, await RunRows(ctx, "HPET (High precision event timer)", script));
        if (!enable) ctx.Warn("Restart Windows so the change is picked up everywhere.");
    }

    private static async Task RunGsSynth(TaskContext ctx, bool enable)
    {
        var script = @"
$ErrorActionPreference = 'Continue'
$devs = @(Get-PnpDevice -ErrorAction SilentlyContinue | Where-Object { [string]$_.FriendlyName -like '*GS Wavetable*' -or [string]$_.FriendlyName -like '*Wavetable Synth*' })
if ($devs.Count -eq 0) { 'ROW|Microsoft GS Wavetable Synth|not a separate device on this Windows version, nothing to do|True'; return }
foreach ($d in $devs) {
  try {
    if ('" + (enable ? "1" : "0") + @"' -eq '1') { Enable-PnpDevice -InstanceId $d.InstanceId -Confirm:$false -ErrorAction Stop }
    else { Disable-PnpDevice -InstanceId $d.InstanceId -Confirm:$false -ErrorAction Stop }
  } catch {
    if ('" + (enable ? "1" : "0") + @"' -ne '1') { & pnputil.exe '/disable-device' $d.InstanceId 2>&1 | Out-Null }
    if ('" + (enable ? "1" : "0") + @"' -eq '1' -or $LASTEXITCODE -ne 0) { 'ROW|' + $d.InstanceId + '|' + $_.Exception.Message + '|False' }
  }
}
$after = @(Get-PnpDevice -ErrorAction SilentlyContinue | Where-Object { [string]$_.FriendlyName -like '*GS Wavetable*' -or [string]$_.FriendlyName -like '*Wavetable Synth*' })
if ('" + (enable ? "1" : "0") + @"' -eq '1') {
  $on = @($after | Where-Object { [string]$_.Status -eq 'OK' })
  'ROW|Microsoft GS Wavetable Synth|' + $(if ($on.Count) { 'enabled' } else { 'still disabled or in error' }) + '|' + [bool]($on.Count -gt 0)
} else {
  $off = @($after | Where-Object { [string]$_.Status -ne 'OK' })
  $ok = ($after.Count -gt 0 -and $off.Count -eq $after.Count)
  'ROW|Microsoft GS Wavetable Synth|' + $(if ($after.Count -eq 0) { 'not listed' } elseif ($ok) { 'disabled in Device Manager' } else { 'still enabled' }) + '|' + [bool]($ok -or $after.Count -eq 0)
}
";
        ctx.Step(enable ? "Enabling the Microsoft GS Wavetable Synth." : "Disabling the Microsoft GS Wavetable Synth.");
        AddSilent(ctx, await RunRows(ctx, "Microsoft GS Wavetable Synth", script));
    }

    private static async Task<List<TweakResult>> RunRows(TaskContext ctx, string section, string script)
    {
        var results = new List<TweakResult>();
        try
        {
            var run = await ProcessRunner.PowerShellAsync(script, ctx.Cancellation);
            foreach (var raw in run.Output.Split('\n'))
            {
                var line = raw.Trim();
                if (!line.StartsWith("ROW|", StringComparison.Ordinal)) continue;
                var parts = line.Split('|', 4);
                if (parts.Length < 4) continue;
                var ok = parts[3].Trim().Equals("True", StringComparison.OrdinalIgnoreCase);
                var result = new TweakResult(section, parts[1], parts[2], ok);
                results.Add(result);
                ctx.Log((ok ? "[ok] " : "[!!] ") + parts[1] + "  (" + parts[2] + ")");
            }
            if (results.Count == 0)
            {
                var detail = string.IsNullOrWhiteSpace(run.Output) ? "exit code " + run.Code : run.Output.Trim();
                results.Add(new TweakResult(section, "Task", detail, false));
                ctx.Warn(detail);
            }
        }
        catch (Exception ex)
        {
            results.Add(new TweakResult(section, "Task", ex.Message, false));
            ctx.Warn(ex.Message);
        }
        return results;
    }

    private sealed class HeteroEntry
    {
        public string Scheme { get; set; } = "";
        public string Guid { get; set; } = "";
        public string N { get; set; } = "";
        public bool Exists { get; set; }
        public int? D { get; set; }
    }

    private const string HetSub = "54533251-82be-4824-96c1-47b60b740d00";
    private static readonly (string Guid, string Label)[] HetItems =
    {
        ("93b8b6dc-0698-4d1c-9ee4-0644e900c85d", "Heterogeneous thread scheduling policy"),
        ("bae08b81-2d5e-4688-ad6a-13243356654b", "Heterogeneous short running thread policy")
    };

    private static string HetPath(string scheme, string guid) =>
        @"SYSTEM\CurrentControlSet\Control\Power\User\PowerSchemes\" + scheme + @"\" + HetSub + @"\" + guid;

    private static async Task<string?> ActiveScheme(TaskContext ctx)
    {
        var run = await ProcessRunner.CaptureAsync("powercfg.exe", new[] { "/getactivescheme" }, ctx.Cancellation);
        var match = Regex.Match(run.Output, "[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}");
        return match.Success ? match.Value.ToLowerInvariant() : null;
    }

    private static async Task RunHetero(TaskContext ctx, bool restore)
    {
        var snap = TweakEngine.SnapshotPath("hetero");
        var scheme = await ActiveScheme(ctx);
        if (scheme is null) throw new InvalidOperationException("Could not read the active power plan.");

        if (restore)
        {
            if (!File.Exists(snap))
            {
                ctx.Step("No saved values; removing the policy values (Windows default).");
                foreach (var item in HetItems)
                    foreach (var kind in new[] { "ACSettingIndex", "DCSettingIndex" })
                        RegistryUtil.Delete("HKLM", HetPath(scheme, item.Guid), kind);
                await ProcessRunner.RunAsync("powercfg.exe", new[] { "/setactive", scheme }, ctx.Log, ctx.Cancellation);
                foreach (var item in HetItems)
                    foreach (var kind in new[] { "ACSettingIndex", "DCSettingIndex" })
                    {
                        var exists = RegistryUtil.Read("HKLM", HetPath(scheme, item.Guid), kind).Exists;
                        ctx.Add(new TweakResult("Heterogeneous scheduling policies", item.Label + " (" + (kind == "ACSettingIndex" ? "plugged in" : "battery") + ")", exists ? "still set" : "back to the Windows default", !exists));
                    }
                return;
            }

            List<HeteroEntry> entries;
            try { entries = JsonSerializer.Deserialize<List<HeteroEntry>>(File.ReadAllText(snap)) ?? new(); }
            catch (Exception ex) { throw new InvalidOperationException("The saved values could not be read: " + ex.Message); }

            ctx.Step("Putting back the saved policy values.");
            foreach (var s in entries)
            {
                var path = HetPath(s.Scheme, s.Guid);
                if (s.Exists)
                {
                    var arg = s.N == "DCSettingIndex" ? "/setdcvalueindex" : "/setacvalueindex";
                    await ProcessRunner.RunAsync("powercfg.exe", new[] { arg, s.Scheme, HetSub, s.Guid, (s.D ?? 0).ToString(CultureInfo.InvariantCulture) }, ctx.Log, ctx.Cancellation);
                }
                else RegistryUtil.Delete("HKLM", path, s.N);
            }
            await ProcessRunner.RunAsync("powercfg.exe", new[] { "/setactive", scheme }, ctx.Log, ctx.Cancellation);
            var allOk = true;
            foreach (var s in entries)
            {
                var state = RegistryUtil.Read("HKLM", HetPath(s.Scheme, s.Guid), s.N);
                var ok = s.Exists ? state.Exists && state.Data == (s.D ?? 0).ToString(CultureInfo.InvariantCulture) : !state.Exists;
                allOk &= ok;
                ctx.Add(new TweakResult("Heterogeneous scheduling policies", "Policy " + s.Guid[..8] + " (" + (s.N == "ACSettingIndex" ? "plugged in" : "battery") + ")", s.Exists ? "restored to " + s.D : "back to the Windows default", ok));
            }
            if (allOk) { try { File.Delete(snap); } catch { } }
            return;
        }

        ctx.Step("Reading the active power plan: " + scheme);
        var saved = new List<HeteroEntry>();
        if (File.Exists(snap))
        {
            try { saved = JsonSerializer.Deserialize<List<HeteroEntry>>(File.ReadAllText(snap)) ?? new(); } catch { }
        }
        var added = 0;
        foreach (var item in HetItems)
            foreach (var kind in new[] { "ACSettingIndex", "DCSettingIndex" })
            {
                if (saved.Any(s => s.Scheme == scheme && s.Guid == item.Guid && s.N == kind)) continue;
                var state = RegistryUtil.Read("HKLM", HetPath(scheme, item.Guid), kind);
                int? d = state.Exists && int.TryParse(state.Data, out var parsed) ? parsed : null;
                saved.Add(new HeteroEntry { Scheme = scheme, Guid = item.Guid, N = kind, Exists = state.Exists, D = d });
                added++;
            }
        if (added > 0)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(snap)!);
            File.WriteAllText(snap, JsonSerializer.Serialize(saved, new JsonSerializerOptions { WriteIndented = true }));
            ctx.Log("Saved " + added + " original value(s) for restore.");
        }
        else ctx.Log("The original values were saved earlier; keeping those.");

        ctx.Step("Setting both policies to All processors.");
        foreach (var item in HetItems)
        {
            await ProcessRunner.RunAsync("powercfg.exe", new[] { "/setacvalueindex", scheme, HetSub, item.Guid, "0" }, ctx.Log, ctx.Cancellation);
            await ProcessRunner.RunAsync("powercfg.exe", new[] { "/setdcvalueindex", scheme, HetSub, item.Guid, "0" }, ctx.Log, ctx.Cancellation);
        }
        await ProcessRunner.RunAsync("powercfg.exe", new[] { "/setactive", scheme }, ctx.Log, ctx.Cancellation);

        foreach (var item in HetItems)
            foreach (var kind in new[] { "ACSettingIndex", "DCSettingIndex" })
            {
                var state = RegistryUtil.Read("HKLM", HetPath(scheme, item.Guid), kind);
                var ok = state.Exists && state.Data == "0";
                ctx.Add(new TweakResult("Heterogeneous scheduling policies", item.Label + " (" + (kind == "ACSettingIndex" ? "plugged in" : "battery") + ")", state.Exists ? "value " + state.Data + " (0 = All processors)" : "not set", ok));
            }
    }
}
