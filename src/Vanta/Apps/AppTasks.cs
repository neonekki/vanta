using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Runtime.Intrinsics.X86;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Vanta.Core;
using Vanta.Tweaks;

namespace Vanta.Apps;

public static class AppTasks
{
    private const string ThoriumRepo = "gz83/thorium";
    private const string NppRepo = "notepad-plus-plus/notepad-plus-plus";
    private const string NvcpName = "NVIDIACorp.NVIDIAControlPanel";
    private const string NvcpPfn = "NVIDIACorp.NVIDIAControlPanel_56jybvy8sckqj";
    private const string TuckRepo = "aechXIII/Tuck";
    private const string TuckPage = "https://github.com/aechXIII/Tuck/releases";
    private const string VoidstrapRepo = "KloBraticc/Voidstrap";
    private const string GrimoireRepo = "Slush97/grimoire";

    public static void Register()
    {
        TaskCatalog.Register("thorium", "Install or update Thorium", false, ThoriumInstall);
        TaskCatalog.Register("thorium_flags", "Apply the Thorium settings", false, ThoriumFlags);
        TaskCatalog.Register("thorium_theme", "Install the Thorium OLED theme", false, ThoriumTheme);
        TaskCatalog.Register("mpv_install", "Install mpv", false, MpvInstall);
        TaskCatalog.Register("mpv_skin", "Add the uosc interface to mpv", false, MpvSkin);
        TaskCatalog.Register("mpv_tweaks", "Apply the mpv settings", false, MpvTweaks);
        TaskCatalog.Register("mpv_restore", "Restore the mpv configuration", false, MpvRestore);
        TaskCatalog.Register("ab_install", "Install MSI Afterburner and RivaTuner", false, AbInstall);
        TaskCatalog.Register("ab_settings", "Apply the MSI Afterburner and RivaTuner profile", true, AbSettings);
        TaskCatalog.Register("ab_restore", "Restore the MSI Afterburner and RivaTuner profile", true, AbRestore);
        TaskCatalog.Register("nvcp_install", "Install the NVIDIA Control Panel", true, NvcpInstall);
        TaskCatalog.Register("nvcp_open", "Open the NVIDIA Control Panel", false, NvcpOpen);
        TaskCatalog.Register("npp_install", "Install Notepad++", false, NppInstall);
        TaskCatalog.Register("npp", "Apply the Notepad++ settings", false, NppTweaks);
        TaskCatalog.Register("npp_restore", "Restore the Notepad++ settings", false, NppRestore);
        TaskCatalog.Register("npp_defaults", "Open the default apps page for Notepad++", false, NppDefaults);
        TaskCatalog.Register("choco_install", "Install or upgrade Chocolatey", true, ChocoInstall);
        TaskCatalog.Register("eapo_install", "Install Equalizer APO", false, EapoInstall);
        TaskCatalog.Register("peace_install", "Install Peace", false, PeaceInstall);
        TaskCatalog.Register("peace_presets", "Import the Peace presets", true, PeacePresets);
        TaskCatalog.Register("tuck_install", "Install Tuck", false, TuckInstall);
        TaskCatalog.Register("tuck_open", "Open Tuck", false, TuckOpen);
        TaskCatalog.Register("tuck_page", "Open the Tuck releases page", false, TuckPageOpen);
        TaskCatalog.Register("voidstrap_install", "Install Voidstrap", false, VoidstrapInstall);
        TaskCatalog.Register("voidstrap_open", "Open Voidstrap", false, VoidstrapOpen);
        TaskCatalog.Register("grimoire_install", "Install Grimoire", false, GrimoireInstall);
    }

    // ---------------------------------------------------------------- helpers

    private static string? Existing(params string[] paths)
    {
        foreach (var p in paths)
        {
            if (!string.IsNullOrWhiteSpace(p) && File.Exists(p)) return p;
        }
        return null;
    }

    private static string StartMenu => Path.Combine(Paths.RoamingAppData, "Microsoft", "Windows", "Start Menu", "Programs");

    private static bool StartApp(string exe, string? args = null)
    {
        try
        {
            var psi = new ProcessStartInfo(exe) { UseShellExecute = true };
            if (!string.IsNullOrWhiteSpace(args)) psi.Arguments = args;
            Process.Start(psi);
            return true;
        }
        catch { return false; }
    }

    private static string? WhereExe(string name)
    {
        try
        {
            var run = ProcessRunner.CaptureAsync("where.exe", new[] { name }).GetAwaiter().GetResult();
            if (run.Code != 0) return null;
            return run.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
        }
        catch { return null; }
    }

    private static string? UninstallExe(string displayPrefix, params string[] exeNames)
    {
        foreach (var name in exeNames)
        {
            var found = AppUtil.FindInstalled(name, displayPrefix);
            if (found is not null) return found;
        }
        return null;
    }

    private static async Task<bool> DownloadAsync(TaskContext ctx, string url, string path, long minimum = 1)
    {
        try
        {
            await Downloader.DownloadAsync(url, path, ctx.Log, ctx.Cancellation);
            var info = new FileInfo(path);
            if (info.Exists && info.Length >= minimum) return true;
            ctx.Warn("The download was smaller than expected.");
        }
        catch (Exception ex) { ctx.Warn("Download failed: " + ex.Message); }
        return false;
    }

    private static async Task<string?> GetTextAsync(string url, TaskContext ctx)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(45) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Vanta/1.0");
            return await http.GetStringAsync(url, ctx.Cancellation);
        }
        catch { return null; }
    }

    private static async Task<List<TweakResult>> RunRowsAsync(TaskContext ctx, string section, string script)
    {
        var results = new List<TweakResult>();
        try
        {
            var run = await ProcessRunner.PowerShellAsync(script, ctx.Cancellation);
            foreach (var raw in run.Output.Split('\n'))
            {
                var line = raw.Trim();
                if (!line.StartsWith("ROW|", StringComparison.Ordinal)) continue;
                var parts = line.Split('|', 3);
                if (parts.Length < 3) continue;
                var ok = parts[2].Trim().Equals("True", StringComparison.OrdinalIgnoreCase);
                var result = new TweakResult(section, parts[1], "", ok);
                results.Add(result);
                ctx.Log((ok ? "[ok] " : "[!!] ") + parts[1]);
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

    // ---------------------------------------------------------------- Thorium

    private static string ThoriumDir => Path.Combine(Paths.LocalAppData, "Thorium");
    private static string ThoriumExe => Path.Combine(ThoriumDir, "Application", "thorium.exe");
    private static string ThoriumState => Path.Combine(ThoriumDir, "User Data", "Local State");

    private static readonly string[] ThoriumFlagEntries =
    {
        "force-dark-mode",
        "force-disable-tab-outlines",
        "disable-thorium-icons",
        "disable-chrome-labs",
        "enable-parallel-downloading@1",
        "enable-gpu-rasterization@1",
        "ignore-gpu-blocklist@1",
        "enable-zero-copy@1"
    };

    private static readonly (string Label, string Entry)[] ThoriumFlagLabels =
    {
        ("Dark mode enabled", "force-dark-mode"),
        ("Tab outlines disabled", "force-disable-tab-outlines"),
        ("Thorium custom icons disabled", "disable-thorium-icons"),
        ("Chrome Labs disabled", "disable-chrome-labs"),
        ("Parallel downloading enabled", "enable-parallel-downloading@1"),
        ("GPU rasterization enabled", "enable-gpu-rasterization@1"),
        ("GPU blocklist override enabled", "ignore-gpu-blocklist@1"),
        ("Zero-copy rasterizer enabled", "enable-zero-copy@1")
    };

    private static readonly (string Path, JsonNode Value, string Label)[] ThoriumPrefs =
    {
        ("performance_tuning.high_efficiency_mode.state", JsonValue.Create(2)!, "Memory Saver on"),
        ("performance_tuning.high_efficiency_mode.aggressiveness", JsonValue.Create(1)!, "Memory Saver aggressiveness: balanced"),
        ("performance_tuning.high_efficiency_mode.time_before_discard_in_minutes", JsonValue.Create(60)!, "Discard inactive tabs after 60 minutes"),
        ("performance_tuning.tab_freezing.enabled", JsonValue.Create(true)!, "Background tab freezing on"),
        ("background_mode.enabled", JsonValue.Create(false)!, "Background apps when Thorium is closed off")
    };

    private static string[] ThoriumBuilds()
    {
        if (Avx2.IsSupported) return new[] { "AVX2", "AVX", "SSE4" };
        if (Avx.IsSupported) return new[] { "AVX", "SSE4" };
        return new[] { "SSE4", "SSE3" };
    }

    private static void CloseThorium(Action<string> log)
    {
        try
        {
            var procs = Process.GetProcessesByName("thorium");
            foreach (var p in procs) { try { p.Kill(); } catch { } finally { p.Dispose(); } }
            if (procs.Length > 0) { log("Thorium closed."); Thread.Sleep(1500); }
        }
        catch { }
    }

    private static async Task ThoriumInstall(TaskContext ctx)
    {
        ctx.Step("Finding the newest Windows installer from gz83.");
        var builds = ThoriumBuilds();
        GitHubRelease? release = null;
        GitHubAsset? asset = null;
        string? build = null;
        try
        {
            var releases = await GitHub.ReleasesAsync(ThoriumRepo, 30, ctx.Cancellation);
            foreach (var pre in new[] { false, true })
            {
                if (asset is not null) break;
                foreach (var rel in releases)
                {
                    if (rel.Draft || rel.Prerelease != pre) continue;
                    foreach (var b in builds)
                    {
                        var hit = rel.Assets.FirstOrDefault(a => a.Name.Equals("thorium_" + b + "_mini_installer.exe", StringComparison.OrdinalIgnoreCase));
                        if (hit is null) continue;
                        release = rel; asset = hit; build = b; break;
                    }
                    if (asset is not null) break;
                }
            }
        }
        catch (Exception ex) { ctx.Warn("GitHub: " + ex.Message); }
        if (release is null || asset is null)
            throw new InvalidOperationException("No Windows installer was found at github.com/" + ThoriumRepo + "/releases.");

        ctx.Log(release.Tag + ", " + build + " build.");
        ctx.Step("Downloading " + asset.Name + ".");
        var dst = AppUtil.TempFile("thorium_" + release.Tag + "_" + build + ".exe");
        await Downloader.DownloadAsync(asset.Url, dst, ctx.Log, ctx.Cancellation);
        var size = new FileInfo(dst).Length;
        var hashOk = true;
        var hashDetail = "GitHub lists no checksum; size check only";
        if (!string.IsNullOrWhiteSpace(asset.Sha256))
        {
            var have = Downloader.Sha256(dst);
            hashOk = have.Equals(asset.Sha256, StringComparison.OrdinalIgnoreCase);
            hashDetail = hashOk ? "SHA-256 matches the one GitHub lists" : "SHA-256 does not match";
        }
        ctx.Add(new TweakResult("Thorium installer", "Installer downloaded and intact", hashDetail, hashOk && size > 1024 * 1024));
        if (!hashOk || size <= 1024 * 1024)
        {
            try { File.Delete(dst); } catch { }
            return;
        }

        ctx.Step("Closing Thorium.");
        CloseThorium(ctx.Log);
        ctx.Step("Running the installer.");
        await ctx.RunVisibleAsync(dst, "", 20);
        var exe = ThoriumExe;
        for (var i = 0; i < 30 && !File.Exists(exe); i++) await Task.Delay(2000, ctx.Cancellation);
        try { File.Delete(dst); } catch { }

        var haveExe = File.Exists(exe);
        ctx.Add(new TweakResult("Thorium installer", "Thorium installed", haveExe ? exe : "thorium.exe not found", haveExe));
        if (haveExe)
        {
            var version = FileVersionInfo.GetVersionInfo(exe).FileVersion ?? "";
            var wanted = release.Tag.TrimStart('M');
            ctx.Add(new TweakResult("Thorium installer", "Version is " + wanted, "installed " + (version.Length > 0 ? version : "unknown"), version.StartsWith(wanted, StringComparison.OrdinalIgnoreCase)));
        }
    }

    private static async Task ThoriumFlags(TaskContext ctx)
    {
        ctx.Step("Closing Thorium.");
        CloseThorium(ctx.Log);
        var existed = File.Exists(ThoriumState);
        if (!existed)
        {
            if (!File.Exists(ThoriumExe)) throw new InvalidOperationException("Thorium is not installed yet. Use Install first.");
            Directory.CreateDirectory(Path.GetDirectoryName(ThoriumState)!);
            File.WriteAllText(ThoriumState, "{\"browser\":{}}", new UTF8Encoding(false));
            ctx.Log("Local State did not exist yet, so it was created.");
        }
        else
        {
            File.Copy(ThoriumState, ThoriumState + ".neo.bak", true);
            ctx.Log("The previous Local State was saved as Local State.neo.bak.");
        }

        ctx.Step("Writing the flags.");
        var parsed = true;
        try
        {
            var root = JsonNode.Parse(File.ReadAllText(ThoriumState, Encoding.UTF8)) as JsonObject
                ?? throw new InvalidDataException("Local State is not a JSON object.");
            var browser = root["browser"] as JsonObject;
            if (browser is null)
            {
                browser = new JsonObject();
                root["browser"] = browser;
            }
            var names = ThoriumFlagEntries.Select(e => e.Split('@')[0]).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var keep = new JsonArray();
            if (browser["enabled_labs_experiments"] is JsonArray current)
            {
                foreach (var item in current)
                {
                    var text = item?.GetValue<string>() ?? "";
                    if (!names.Contains(text.Split('@')[0])) keep.Add(text);
                }
            }
            foreach (var entry in ThoriumFlagEntries) keep.Add(entry);
            browser["enabled_labs_experiments"] = keep;
            File.WriteAllText(ThoriumState, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        }
        catch (Exception ex)
        {
            parsed = false;
            ctx.Warn("The new Local State could not be written: " + ex.Message);
            try { if (existed) File.Copy(ThoriumState + ".neo.bak", ThoriumState, true); } catch { }
        }
        ctx.Add(new TweakResult("Thorium flags", "Local State is valid JSON", parsed ? "parsed" : "original restored", parsed));

        var written = new HashSet<string>(StringComparer.Ordinal);
        if (parsed)
        {
            try
            {
                var check = JsonNode.Parse(File.ReadAllText(ThoriumState, Encoding.UTF8)) as JsonObject;
                if (check?["browser"]?["enabled_labs_experiments"] is JsonArray labs)
                    foreach (var item in labs) written.Add(item?.GetValue<string>() ?? "");
            }
            catch { }
        }
        foreach (var flag in ThoriumFlagLabels)
            ctx.Add(new TweakResult("Thorium flags", flag.Label, flag.Entry, written.Contains(flag.Entry)));

        ctx.Step("Writing the performance settings into the Thorium profiles.");
        var profiles = 0;
        var changed = 0;
        var rootDir = Path.Combine(ThoriumDir, "User Data");
        try
        {
            if (Directory.Exists(rootDir))
            {
                foreach (var dir in Directory.GetDirectories(rootDir))
                {
                    var name = Path.GetFileName(dir);
                    if (!name.Equals("Default", StringComparison.OrdinalIgnoreCase) && !name.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase)) continue;
                    var file = Path.Combine(dir, "Preferences");
                    if (!File.Exists(file)) continue;
                    profiles++;
                    try
                    {
                        var prefs = JsonNode.Parse(File.ReadAllText(file, Encoding.UTF8)) as JsonObject;
                        if (prefs is null) continue;
                        var needs = ThoriumPrefs.Any(p => AppUtil.JsonPath(prefs, p.Path)?.ToJsonString() != p.Value.ToJsonString());
                        if (!needs) continue;
                        var bak = file + ".neo.bak";
                        if (!File.Exists(bak)) File.Copy(file, bak, true);
                        foreach (var pref in ThoriumPrefs) AppUtil.SetJsonPath(prefs, pref.Path, pref.Value.DeepClone());
                        AppUtil.WriteJson(file, prefs);
                        changed++;
                    }
                    catch (Exception ex) { ctx.Warn("Preferences could not be read: " + file + " (" + ex.Message + ")"); }
                }
            }
        }
        catch (Exception ex) { ctx.Warn(ex.Message); }

        if (profiles == 0)
        {
            ctx.Warn("No profile Preferences found. Open Thorium once, then run this again for the performance settings.");
            ctx.Add(new TweakResult("Thorium flags", "Performance settings", "no profile Preferences found", false));
        }
        else
        {
            ctx.Log(profiles + " profile(s), " + changed + " updated.");
            foreach (var dir in Directory.GetDirectories(rootDir))
            {
                var name = Path.GetFileName(dir);
                if (!name.Equals("Default", StringComparison.OrdinalIgnoreCase) && !name.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase)) continue;
                var file = Path.Combine(dir, "Preferences");
                if (!File.Exists(file)) continue;
                JsonObject? check = null;
                try { check = JsonNode.Parse(File.ReadAllText(file, Encoding.UTF8)) as JsonObject; } catch { }
                foreach (var pref in ThoriumPrefs)
                {
                    var actual = check is null ? null : AppUtil.JsonPath(check, pref.Path)?.ToJsonString();
                    ctx.Add(new TweakResult("Thorium flags", pref.Label + " (" + name + ")", pref.Path + " = " + actual, actual == pref.Value.ToJsonString()));
                }
            }
        }

        ctx.Step("Adding --process-per-site to the Thorium shortcuts.");
        var shortcuts = ThoriumShortcuts();
        var missing = 0;
        var updated = 0;
        foreach (var lnk in shortcuts)
        {
            try
            {
                Win32.SetShortcutArguments(lnk, args =>
                {
                    if (Regex.IsMatch(args, @"(^|\s)--process-per-site(\s|$)")) return args;
                    updated++;
                    return (args.Trim() + " --process-per-site").Trim();
                });
            }
            catch { }
        }
        foreach (var lnk in shortcuts)
        {
            try
            {
                var target = Win32.ResolveShortcut(lnk);
                if (target is null) { missing++; continue; }
                var type = Type.GetTypeFromProgID("WScript.Shell");
                if (type is null) { missing++; continue; }
                dynamic shell = Activator.CreateInstance(type)!;
                dynamic shortcut = shell.CreateShortcut(lnk);
                string args = shortcut.Arguments;
                if (!Regex.IsMatch(args, @"(^|\s)--process-per-site(\s|$)")) missing++;
            }
            catch { missing++; }
        }
        if (shortcuts.Count == 0)
        {
            ctx.Warn("No Thorium shortcut was found on the desktop, in the Start menu or on the taskbar, so --process-per-site was not applied.");
            ctx.Add(new TweakResult("Thorium flags", "--process-per-site on the Thorium shortcuts", "no shortcut found", false));
        }
        else
        {
            ctx.Add(new TweakResult("Thorium flags", "--process-per-site on the Thorium shortcuts", shortcuts.Count + " shortcut(s), " + updated + " updated", missing == 0));
        }

        ctx.Warn("Memory Saver, background tab freezing and the background-app setting are written into each profile; --process-per-site is added to the shortcuts. A flag this build does not have is dropped on the next start.");
    }

    private static List<string> ThoriumShortcuts()
    {
        var roots = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
            StartMenu,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft", "Windows", "Start Menu", "Programs"),
            Path.Combine(Paths.RoamingAppData, "Microsoft", "Internet Explorer", "Quick Launch", "User Pinned", "TaskBar")
        };
        var result = new List<string>();
        foreach (var root in roots)
        {
            if (!Directory.Exists(root)) continue;
            try
            {
                foreach (var lnk in Directory.EnumerateFiles(root, "*.lnk", SearchOption.AllDirectories))
                {
                    try
                    {
                        var target = Win32.ResolveShortcut(lnk);
                        if (target is not null && Path.GetFileName(target).Equals("thorium.exe", StringComparison.OrdinalIgnoreCase))
                            result.Add(lnk);
                    }
                    catch { }
                }
            }
            catch { }
        }
        return result;
    }

    private static async Task ThoriumTheme(TaskContext ctx)
    {
        ctx.Step("Writing the OLED Black theme files.");
        var dir = Path.Combine(Paths.DataDir, "ThoriumTheme");
        Directory.CreateDirectory(dir);
        var manifest = Path.Combine(dir, "manifest.json");
        try
        {
            var bytes = Res.LoadBytes("Thorium/oled-chrome/manifest.json");
            File.WriteAllBytes(manifest, bytes);
            var pak = Res.LoadBytes("Thorium/oled-chrome/Cached Theme.pak");
            File.WriteAllBytes(Path.Combine(dir, "Cached Theme.pak"), pak);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException("The embedded theme files could not be read: " + ex.Message);
        }
        try { File.Delete(Path.Combine(dir, "ntp_bg.png")); } catch { }

        ctx.Add(new TweakResult("Thorium theme", "manifest.json is a valid theme", File.Exists(manifest) ? "written" : "missing", File.Exists(manifest)));
        ctx.Step("Copying the folder path to the clipboard.");
        try
        {
            Vanta.Core.Win32.SetClipboardText(dir);
            ctx.Log("The theme folder path is on the clipboard.");
        }
        catch { ctx.Warn("Could not use the clipboard. Type this path yourself: " + dir); }

        ctx.Step("Opening Thorium at chrome://extensions.");
        var launched = File.Exists(ThoriumExe) && StartApp(ThoriumExe, "chrome://extensions");
        if (!launched) ctx.Warn("Thorium is not installed yet. Use Install first, then Apply theme again.");
        ctx.Add(new TweakResult("Thorium theme", "Thorium opened on the extensions page", launched ? "ready for Load unpacked" : "not opened", launched));
        ctx.Log("Finish in Thorium (one time): turn on Developer mode, click Load unpacked, paste the path, and press Select Folder.");
        ctx.Warn("The theme only applies after you finish Load unpacked in Thorium; this task cannot do that step for you.");
    }

    // ---------------------------------------------------------------- mpv

    private static string MpvPortable => Path.Combine(Paths.LocalAppData, "Programs", "mpv");

    private static string? MpvExe()
    {
        var direct = WhereExe("mpv.exe");
        if (direct is not null) return direct;
        var dirs = new List<string> { MpvPortable, Path.Combine(Paths.ProgramFiles, "mpv"), Path.Combine(Paths.LocalAppData, "Microsoft", "WinGet", "Links") };
        var x86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        if (!string.IsNullOrWhiteSpace(x86)) dirs.Add(Path.Combine(x86, "mpv"));
        dirs.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "chocolatey", "bin"));
        foreach (var e in AppUtil.UninstallEntries())
        {
            if (e.Name.StartsWith("mpv", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(e.Location))
                dirs.Add(e.Location.Trim().Trim('"'));
        }
        foreach (var d in dirs)
        {
            try
            {
                var candidate = Path.Combine(d, "mpv.exe");
                if (File.Exists(candidate)) return candidate;
            }
            catch { }
        }
        return null;
    }

    private static string MpvConfig()
    {
        var exe = MpvExe();
        if (exe is not null)
        {
            var portable = Path.Combine(Path.GetDirectoryName(exe)!, "portable_config");
            if (Directory.Exists(portable)) return portable;
        }
        return Path.Combine(Paths.RoamingAppData, "mpv");
    }

    private static string? FindExtractor()
    {
        var seven = Path.Combine(Paths.ProgramFiles, "7-Zip", "7z.exe");
        if (File.Exists(seven)) return seven;
        var z = WhereExe("7z.exe");
        if (z is not null) return z;
        var tar = Path.Combine(Paths.WindowsDir, "System32", "tar.exe");
        return File.Exists(tar) ? tar : null;
    }

    private static async Task<bool> MpvFromGitHub(TaskContext ctx)
    {
        ctx.Step("Downloading a portable mpv build from GitHub.");
        var patterns = Avx2.IsSupported
            ? new[] { @"^mpv-x86_64-v3-\d{8}-git-.+\.7z$", @"^mpv-x86_64-\d{8}-git-.+\.7z$" }
            : new[] { @"^mpv-x86_64-\d{8}-git-.+\.7z$" };
        GitHubAsset? asset = null;
        string? repoUsed = null;
        foreach (var repo in new[] { "zhongfly/mpv-winbuild", "shinchiro/mpv-winbuild-cmake" })
        {
            try
            {
                var releases = await GitHub.ReleasesAsync(repo, 30, ctx.Cancellation);
                foreach (var rel in releases)
                {
                    if (rel.Draft) continue;
                    foreach (var pattern in patterns)
                    {
                        asset = rel.Assets.FirstOrDefault(a => Regex.IsMatch(a.Name, pattern, RegexOptions.IgnoreCase));
                        if (asset is null) continue;
                        repoUsed = repo;
                        break;
                    }
                    if (asset is not null) break;
                }
                if (asset is not null) break;
            }
            catch (Exception ex) { ctx.Warn("Could not read the release list of " + repo + ": " + ex.Message); }
        }
        if (asset is null || repoUsed is null)
        {
            ctx.Warn("No mpv build was found on GitHub.");
            return false;
        }

        ctx.Log(asset.Name + " from " + repoUsed + ".");
        var archive = AppUtil.TempFile(asset.Name);
        if (!await DownloadAsync(ctx, asset.Url, archive, 5 * 1024 * 1024)) return false;
        var hashOk = true;
        var hashDetail = "GitHub lists no checksum for this file";
        if (!string.IsNullOrWhiteSpace(asset.Sha256))
        {
            var have = Downloader.Sha256(archive);
            hashOk = have.Equals(asset.Sha256, StringComparison.OrdinalIgnoreCase);
            hashDetail = hashOk ? "SHA-256 matches the one GitHub lists" : "SHA-256 does not match";
        }
        ctx.Add(new TweakResult("mpv installer", "Build checksum", hashDetail, hashOk));
        if (!hashOk) { try { File.Delete(archive); } catch { } return false; }

        var extractor = FindExtractor();
        if (extractor is null)
        {
            ctx.Warn("Nothing here can unpack .7z files (7-Zip or tar.exe).");
            return false;
        }
        var tmp = Path.Combine(Path.GetTempPath(), "Vanta", "mpv-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        try
        {
            var code = extractor.EndsWith("tar.exe", StringComparison.OrdinalIgnoreCase)
                ? await ProcessRunner.RunAsync(extractor, new[] { "-xf", archive, "-C", tmp }, ctx.Log, ctx.Cancellation)
                : await ProcessRunner.RunAsync(extractor, new[] { "x", archive, "-o" + tmp, "-y" }, ctx.Log, ctx.Cancellation);
            var found = Directory.EnumerateFiles(tmp, "mpv.exe", SearchOption.AllDirectories).FirstOrDefault();
            if (found is null)
            {
                ctx.Warn("Unpacking failed (exit code " + code + ").");
                return false;
            }
            foreach (var p in Process.GetProcessesByName("mpv")) { try { p.Kill(); } catch { } finally { p.Dispose(); } }
            Directory.CreateDirectory(MpvPortable);
            foreach (var file in Directory.EnumerateFiles(Path.GetDirectoryName(found)!, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(Path.GetDirectoryName(found)!, file);
                var dst = Path.Combine(MpvPortable, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                File.Copy(file, dst, true);
            }
            ctx.Log("Installed to " + MpvPortable + ".");
            var lnk = Path.Combine(StartMenu, "mpv.lnk");
            var made = false;
            try
            {
                var type = Type.GetTypeFromProgID("WScript.Shell");
                if (type is not null)
                {
                    dynamic shell = Activator.CreateInstance(type)!;
                    dynamic shortcut = shell.CreateShortcut(lnk);
                    shortcut.TargetPath = Path.Combine(MpvPortable, "mpv.exe");
                    shortcut.WorkingDirectory = MpvPortable;
                    shortcut.Save();
                    made = true;
                }
            }
            catch { }
            ctx.Add(new TweakResult("mpv installer", "Start menu shortcut", made ? "mpv" : "could not create it", made));
            return true;
        }
        catch (Exception ex)
        {
            ctx.Warn("The GitHub install failed: " + ex.Message);
            return false;
        }
        finally
        {
            try { Directory.Delete(tmp, true); } catch { }
            try { File.Delete(archive); } catch { }
        }
    }

    private static async Task MpvInstall(TaskContext ctx)
    {
        ctx.Step("Looking for an existing mpv.");
        var before = MpvExe();
        ctx.Log(before is not null ? "Found " + before + "." : "Not installed yet.");

        var done = File.Exists(Path.Combine(MpvPortable, "mpv.exe"));
        if (before is not null && !done) done = true;

        if (!done)
        {
            ctx.Step("Installing with winget.");
            var winget = WhereExe("winget.exe");
            if (winget is not null)
            {
                var args = new[] { "install", "--id", "shinchiro.mpv", "--exact", "--source", "winget", "--accept-package-agreements", "--accept-source-agreements", "--silent" };
                var code = await ProcessRunner.RunAsync(winget, args, ctx.Log, ctx.Cancellation);
                if (code != 0 && code != -1978335189)
                {
                    ctx.Log("Trying the default scope.");
                    code = await ProcessRunner.RunAsync(winget, new[] { "install", "--id", "shinchiro.mpv", "--exact", "--source", "winget", "--accept-package-agreements", "--accept-source-agreements", "--silent" }, ctx.Log, ctx.Cancellation);
                }
                if (MpvExe() is not null)
                {
                    done = true;
                    ctx.Log("winget finished (exit code " + code + ").");
                }
                else ctx.Warn("winget did not install it (exit code " + code + "). Trying the next source.");
            }
            else ctx.Log("winget is not available.");
        }

        if (!done)
        {
            ctx.Step("Installing the portable build from GitHub.");
            done = await MpvFromGitHub(ctx);
            if (!done) ctx.Warn("GitHub did not work. Trying Chocolatey next.");
        }

        if (!done)
        {
            ctx.Step("Installing with Chocolatey.");
            var choco = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "chocolatey", "bin", "choco.exe");
            if (File.Exists(choco))
            {
                var code = await ProcessRunner.RunAsync(choco, new[] { "upgrade", "mpv", "-y", "--no-progress", "--limit-output" }, ctx.Log, ctx.Cancellation);
                done = MpvExe() is not null;
                if (!done) ctx.Warn("Chocolatey did not install mpv (exit code " + code + ").");
            }
            else ctx.Log("Chocolatey is not available.");
        }

        var exe = MpvExe();
        ctx.Add(new TweakResult("mpv installer", "mpv installed", exe ?? "mpv.exe not found, every source failed", exe is not null));
    }

    private static string Nl(string text) => text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : text.Length == 0 ? "\r\n" : "\n";

    private static string DropBlockText(string text, string name)
    {
        var pattern = @"(?s)(\r?\n)?# >>> Vanta: " + Regex.Escape(name) + @"[^\r\n]*\r?\n.*?# <<< Vanta: " + Regex.Escape(name) + @"[ \t]*(\r?\n)?";
        return Regex.Replace(text, pattern, "");
    }

    private static bool HasBlock(string path, string name)
    {
        try { return File.Exists(path) && File.ReadAllText(path).Contains("# >>> Vanta: " + name, StringComparison.Ordinal); }
        catch { return false; }
    }

    private static void SetBlock(string path, string name, IEnumerable<string> lines)
    {
        var old = File.Exists(path) ? File.ReadAllText(path) : "";
        var nl = Nl(old);
        var text = DropBlockText(old, name);
        var block = "# >>> Vanta: " + name + " (managed by Vanta, edit outside this block)" + nl
                    + string.Join(nl, lines) + nl
                    + "# <<< Vanta: " + name + nl;
        if (text.Length > 0)
        {
            if (!text.EndsWith('\n')) text += nl;
            text += nl;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text + block, new UTF8Encoding(false));
    }

    private static bool DropBlock(string path, string name)
    {
        if (!File.Exists(path)) return false;
        var old = File.ReadAllText(path);
        var text = DropBlockText(old, name);
        if (text == old) return false;
        if (text.Trim().Length == 0) File.Delete(path);
        else File.WriteAllText(path, text, new UTF8Encoding(false));
        return true;
    }

    private static string MpvBackup(string conf)
    {
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        var root = Path.Combine(Paths.BackupDir, "mpv");
        var dir = Path.Combine(root, stamp);
        var any = false;
        foreach (var rel in new[] { "mpv.conf", "input.conf", Path.Combine("script-opts", "uosc.conf") })
        {
            var src = Path.Combine(conf, rel);
            if (!File.Exists(src)) continue;
            Directory.CreateDirectory(dir);
            File.Copy(src, Path.Combine(dir, rel.Replace('\\', '_')), true);
            any = true;
        }
        try
        {
            if (Directory.Exists(root))
                foreach (var old in Directory.GetDirectories(root).OrderByDescending(d => Path.GetFileName(d)).Skip(10))
                    try { Directory.Delete(old, true); } catch { }
        }
        catch { }
        return any ? dir : "";
    }

    private static string MpvOwnedPath => Path.Combine(Paths.DataDir, "mpv-owned.txt");

    private static bool IsOwned(string key)
    {
        try { return File.Exists(MpvOwnedPath) && File.ReadAllLines(MpvOwnedPath).Contains(key); }
        catch { return false; }
    }

    private static void MarkOwned(string key)
    {
        if (IsOwned(key)) return;
        Directory.CreateDirectory(Paths.DataDir);
        File.AppendAllText(MpvOwnedPath, key + Environment.NewLine);
    }

    private static void UnmarkOwned(string key)
    {
        try
        {
            if (!File.Exists(MpvOwnedPath)) return;
            var keep = File.ReadAllLines(MpvOwnedPath).Where(l => l != key).ToList();
            if (keep.Count == 0) File.Delete(MpvOwnedPath);
            else File.WriteAllLines(MpvOwnedPath, keep);
        }
        catch { }
    }

    private static async Task MpvSkin(TaskContext ctx)
    {
        var exe = MpvExe();
        if (exe is not null) ctx.Log("mpv found: " + exe);
        else ctx.Warn("mpv was not found. The skin is installed anyway; install mpv to see it.");
        var conf = MpvConfig();
        foreach (var d in new[] { conf, Path.Combine(conf, "scripts"), Path.Combine(conf, "fonts"), Path.Combine(conf, "script-opts") })
            Directory.CreateDirectory(d);
        var backup = MpvBackup(conf);
        ctx.Log("Config folder: " + conf);
        if (backup.Length > 0) ctx.Log("Backup copy: " + backup);
        ctx.Add(new TweakResult("mpv skin (uosc, black and white)", "Config folder", conf, true));

        ctx.Step("Downloading uosc.");
        var zip = AppUtil.TempFile("uosc.zip");
        if (!await DownloadAsync(ctx, "https://github.com/tomasklaen/uosc/releases/latest/download/uosc.zip", zip, 50000))
            throw new InvalidOperationException("Could not download uosc from github.com/tomasklaen/uosc.");

        ctx.Step("Installing uosc.");
        var tmp = Path.Combine(Path.GetTempPath(), "Vanta", "uosc-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(tmp);
            ZipFile.ExtractToDirectory(zip, tmp, true);
            if (!File.Exists(Path.Combine(tmp, "scripts", "uosc", "main.lua")))
                throw new InvalidDataException("The uosc archive has an unexpected layout.");
            var hadUosc = Directory.Exists(Path.Combine(conf, "scripts", "uosc"));
            foreach (var old in new[] { Path.Combine("scripts", "uosc"), Path.Combine("scripts", "uosc_shared"), Path.Combine("scripts", "uosc.lua") })
            {
                var op = Path.Combine(conf, old);
                if (Directory.Exists(op)) Directory.Delete(op, true);
                else if (File.Exists(op)) File.Delete(op);
            }
            foreach (var src in Directory.EnumerateFiles(Path.Combine(tmp, "scripts"), "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(Path.Combine(tmp, "scripts"), src);
                var dst = Path.Combine(conf, "scripts", rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                File.Copy(src, dst, true);
            }
            var fontSrc = Path.Combine(tmp, "fonts");
            if (Directory.Exists(fontSrc))
                foreach (var src in Directory.EnumerateFiles(fontSrc))
                    File.Copy(src, Path.Combine(conf, "fonts", Path.GetFileName(src)), true);
            if (!hadUosc) MarkOwned("uosc");
            ctx.Log("Scripts and fonts copied.");
        }
        finally
        {
            try { Directory.Delete(tmp, true); } catch { }
            try { File.Delete(zip); } catch { }
        }

        var mainOk = File.Exists(Path.Combine(conf, "scripts", "uosc", "main.lua"));
        var fontOk = File.Exists(Path.Combine(conf, "fonts", "uosc_icons.otf"));
        ctx.Add(new TweakResult("mpv skin (uosc, black and white)", "uosc script installed", mainOk ? "scripts\\uosc" : "main.lua is missing", mainOk));
        ctx.Add(new TweakResult("mpv skin (uosc, black and white)", "uosc icon font installed", fontOk ? "fonts\\uosc_icons.otf" : "font is missing", fontOk));

        ctx.Step("Adding thumbfast (timeline previews).");
        var tf = Path.Combine(conf, "scripts", "thumbfast.lua");
        var hadTf = File.Exists(tf);
        var tfTmp = AppUtil.TempFile("thumbfast.lua");
        var tfOk = await DownloadAsync(ctx, "https://raw.githubusercontent.com/po5/thumbfast/master/thumbfast.lua", tfTmp, 3000);
        if (tfOk)
        {
            File.Copy(tfTmp, tf, true);
            if (!hadTf) MarkOwned("thumbfast");
        }
        else ctx.Warn("thumbfast could not be downloaded. The skin works without it, only the timeline previews are missing.");
        try { File.Delete(tfTmp); } catch { }
        ctx.Add(new TweakResult("mpv skin (uosc, black and white)", "thumbfast (timeline previews)", tfOk ? "scripts\\thumbfast.lua" : "not installed", tfOk || hadTf));

        ctx.Step("Writing the black and white theme.");
        SetBlock(Path.Combine(conf, "script-opts", "uosc.conf"), "skin", new[]
        {
            "color=foreground=ffffff,foreground_text=000000,background=0d0d0d,background_text=ffffff,window_border=000000,curtain=000000,success=d4d4d4,error=ff6b6b,match=ffffff,heatmap=bfbfbf",
            "controls=menu,gap,<video>subtitles,<has_many_audio>audio,space,prev,cycle:play_arrow:pause:no=pause/yes=play_arrow?Play/Pause,next,space,speed,gap,<video>fullscreen",
            "timeline_style=line",
            "timeline_line_width=4",
            "timeline_size=36",
            "timeline_persistency=paused",
            "controls_persistency=paused",
            "progress=always",
            "progress_size=3",
            "border_radius=6",
            "font_bold=yes"
        });
        SetBlock(Path.Combine(conf, "mpv.conf"), "skin", new[]
        {
            "# uosc draws the whole interface, so the built-in one and the window frame go",
            "border=no",
            "osc=no",
            "osd-bar=no",
            "# true black behind the video, white text with a black outline",
            "background-color=\"#000000\"",
            "osd-font=\"Segoe UI Semibold\"",
            "osd-color=\"#FFFFFF\"",
            "osd-border-color=\"#000000\"",
            "osd-border-size=2"
        });
        SetBlock(Path.Combine(conf, "input.conf"), "skin", new[]
        {
            "# uosc integration: flashing indicators, menu on right click",
            "space cycle pause; script-binding uosc/flash-pause-indicator",
            "right seek 5",
            "left seek -5",
            "shift+right seek 30; script-binding uosc/flash-timeline",
            "shift+left seek -30; script-binding uosc/flash-timeline",
            "m no-osd cycle mute; script-binding uosc/flash-volume",
            "up no-osd add volume 10; script-binding uosc/flash-volume",
            "down no-osd add volume -10; script-binding uosc/flash-volume",
            "[ no-osd add speed -0.25; script-binding uosc/flash-speed",
            "] no-osd add speed 0.25; script-binding uosc/flash-speed",
            "\\ no-osd set speed 1; script-binding uosc/flash-speed",
            "> script-binding uosc/next; script-message-to uosc flash-elements top_bar,timeline",
            "< script-binding uosc/prev; script-message-to uosc flash-elements top_bar,timeline",
            "menu script-binding uosc/menu",
            "mbtn_right script-binding uosc/menu"
        });
        ctx.Add(new TweakResult("mpv skin (uosc, black and white)", "uosc.conf: colours, seek bar and button layout", "script-opts\\uosc.conf", HasBlock(Path.Combine(conf, "script-opts", "uosc.conf"), "skin")));
        ctx.Add(new TweakResult("mpv skin (uosc, black and white)", "mpv.conf: borderless, black background", "mpv.conf", HasBlock(Path.Combine(conf, "mpv.conf"), "skin")));
        ctx.Add(new TweakResult("mpv skin (uosc, black and white)", "input.conf: uosc key bindings", "input.conf", HasBlock(Path.Combine(conf, "input.conf"), "skin")));
    }

    private static async Task MpvTweaks(TaskContext ctx)
    {
        var conf = MpvConfig();
        Directory.CreateDirectory(conf);
        var backup = MpvBackup(conf);
        ctx.Log("Config folder: " + conf);
        if (backup.Length > 0) ctx.Log("Backup copy: " + backup);
        ctx.Step("Writing the settings.");
        SetBlock(Path.Combine(conf, "mpv.conf"), "tweaks", new[]
        {
            "# playback",
            "hwdec=auto-safe",
            "# audio is the clock: display-resample speeds playback up and down by a few percent to match the screen, which looks like stutter and fast-forwarding",
            "video-sync=audio",
            "keep-open=yes",
            "save-position-on-quit=yes",
            "autofit-larger=90%x90%",
            "# subtitles",
            "sub-font=\"Segoe UI Semibold\"",
            "sub-font-size=46",
            "sub-color=\"#FFFFFF\"",
            "sub-border-color=\"#000000\"",
            "sub-border-size=2.4",
            "sub-shadow-offset=0",
            "# screenshots (S key) go to the desktop as PNG",
            "screenshot-format=png",
            "screenshot-directory=\"~~desktop/\""
        });
        ctx.Add(new TweakResult("mpv settings", "mpv.conf: playback, subtitle and screenshot settings", Path.Combine(conf, "mpv.conf"), HasBlock(Path.Combine(conf, "mpv.conf"), "tweaks")));
    }

    private static async Task MpvRestore(TaskContext ctx)
    {
        var conf = MpvConfig();
        var backup = MpvBackup(conf);
        if (backup.Length > 0) ctx.Log("Backup copy: " + backup);
        ctx.Step("Removing the blocks added by Vanta.");
        var targets = new[]
        {
            (File: "mpv.conf", Names: new[] { "skin", "tweaks" }),
            (File: "input.conf", Names: new[] { "skin" }),
            (File: Path.Combine("script-opts", "uosc.conf"), Names: new[] { "skin" })
        };
        foreach (var target in targets)
        {
            var removed = false;
            foreach (var name in target.Names)
                if (DropBlock(Path.Combine(conf, target.File), name)) removed = true;
            ctx.Add(new TweakResult("mpv restore", target.File + ": Vanta blocks", removed ? "removed" : "nothing to remove", true));
        }

        ctx.Step("Removing the skin files installed by Vanta.");
        if (IsOwned("uosc"))
        {
            foreach (var rel in new[] { Path.Combine("scripts", "uosc"), Path.Combine("scripts", "uosc_shared"), Path.Combine("scripts", "uosc.lua"), Path.Combine("fonts", "uosc_icons.otf"), Path.Combine("fonts", "uosc_textures.ttf") })
            {
                var path = Path.Combine(conf, rel);
                if (Directory.Exists(path)) Directory.Delete(path, true);
                else if (File.Exists(path)) File.Delete(path);
            }
            UnmarkOwned("uosc");
            ctx.Add(new TweakResult("mpv restore", "uosc skin", "removed", true));
        }
        else ctx.Log("uosc was present before Vanta and is left in place.");
        if (IsOwned("thumbfast"))
        {
            var tf = Path.Combine(conf, "scripts", "thumbfast.lua");
            if (File.Exists(tf)) File.Delete(tf);
            UnmarkOwned("thumbfast");
            ctx.Add(new TweakResult("mpv restore", "thumbfast", "removed", true));
        }

        var left = targets.Any(t => t.Names.Any(n => HasBlock(Path.Combine(conf, t.File), n)));
        ctx.Add(new TweakResult("mpv restore", "No Vanta blocks remain in the mpv config", conf, !left));
    }

    // ---------------------------------------------------------------- Afterburner

    private static string AbRoot
    {
        get
        {
            var x86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            return string.IsNullOrWhiteSpace(x86) ? Paths.ProgramFiles : x86;
        }
    }

    private static readonly string[] AbFiles =
    {
        Path.Combine("MSI Afterburner", "Profiles", "MSIAfterburner.cfg"),
        Path.Combine("RivaTuner Statistics Server", "Plugins", "Client", "Overlays", "fr33thy.ovl"),
        Path.Combine("RivaTuner Statistics Server", "Plugins", "Client", "HotkeyHandler.cfg"),
        Path.Combine("RivaTuner Statistics Server", "Plugins", "Client", "OverlayEditor.cfg"),
        Path.Combine("RivaTuner Statistics Server", "Profiles", "Config"),
        Path.Combine("RivaTuner Statistics Server", "Profiles", "Global"),
        Path.Combine("RivaTuner Statistics Server", "DesktopOverlayHost.cfg")
    };

    private static void StopAbApps()
    {
        var names = new[] { "MSIAfterburner", "RTSS", "RTSSHooksLoader64", "RTSSHooksLoader", "DesktopOverlayHost", "EncoderServer" };
        foreach (var name in names)
            foreach (var p in Process.GetProcessesByName(name))
            {
                try { p.CloseMainWindow(); } catch { }
                finally { p.Dispose(); }
            }
        Thread.Sleep(900);
        foreach (var name in names)
            foreach (var p in Process.GetProcessesByName(name))
            {
                try { p.Kill(); } catch { }
                finally { p.Dispose(); }
            }
        Thread.Sleep(300);
    }

    private static async Task AbInstall(TaskContext ctx)
    {
        ctx.Step("Checking winget.");
        var winget = WhereExe("winget.exe") ?? throw new InvalidOperationException("winget was not found. Update App Installer from the Microsoft Store, then try again.");
        var apps = new[] { (Id: "Guru3D.Afterburner", Name: "MSI Afterburner"), (Id: "Guru3D.RTSS", Name: "RivaTuner Statistics Server") };
        foreach (var app in apps)
        {
            ctx.Step("Installing " + app.Name + ".");
            var args = new[] { "install", "--id", app.Id, "--exact", "--source", "winget", "--scope", "machine", "--accept-package-agreements", "--accept-source-agreements", "--silent" };
            var code = await ProcessRunner.RunAsync(winget, args, ctx.Log, ctx.Cancellation);
            if (code != 0 && code != -1978335189)
                code = await ProcessRunner.RunAsync(winget, new[] { "install", "--id", app.Id, "--exact", "--source", "winget", "--accept-package-agreements", "--accept-source-agreements", "--silent" }, ctx.Log, ctx.Cancellation);
            var ok = code is 0 or -1978335189;
            ctx.Add(new TweakResult("MSI Afterburner and RivaTuner installer", app.Name, ok ? "winget" : "exit code " + code, ok));
        }
    }

    private static byte[] ReplaceBytes(byte[] input, byte[] find, byte replace)
    {
        var output = new List<byte>(input.Length);
        for (var i = 0; i < input.Length; i++)
        {
            if (i + find.Length <= input.Length)
            {
                var match = true;
                for (var j = 0; j < find.Length; j++)
                    if (input[i + j] != find[j]) { match = false; break; }
                if (match) { output.Add(replace); i += find.Length - 1; continue; }
            }
            output.Add(input[i]);
        }
        return output.ToArray();
    }

    private static async Task AbSettings(TaskContext ctx)
    {
        var root = AbRoot;
        var haveAb = Directory.Exists(Path.Combine(root, "MSI Afterburner"));
        var haveRt = Directory.Exists(Path.Combine(root, "RivaTuner Statistics Server"));
        if (!haveAb && !haveRt)
            throw new InvalidOperationException("MSI Afterburner and RivaTuner are not installed yet. Use Install both first.");

        ctx.Step("Closing MSI Afterburner and RivaTuner.");
        StopAbApps();

        ctx.Step("Saving the current profile files.");
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        var bak = Path.Combine(Paths.BackupDir, "afterburner", stamp);
        var created = new List<string>();
        var saved = 0;
        foreach (var rel in AbFiles)
        {
            var src = Path.Combine(root, rel);
            if (File.Exists(src))
            {
                var dst = Path.Combine(bak, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                File.Copy(src, dst, true);
                saved++;
            }
            else created.Add(rel);
        }
        Directory.CreateDirectory(bak);
        if (created.Count > 0) File.WriteAllLines(Path.Combine(bak, "created.txt"), created, new UTF8Encoding(false));
        try
        {
            var rootDir = Path.Combine(Paths.BackupDir, "afterburner");
            foreach (var old in Directory.GetDirectories(rootDir).OrderByDescending(d => Path.GetFileName(d)).Skip(10))
                try { Directory.Delete(old, true); } catch { }
        }
        catch { }
        ctx.Log(saved + " file(s) saved.");

        ctx.Step("Writing the profile.");
        var marker = Encoding.ASCII.GetBytes("{DEG}");
        var written = 0;
        foreach (var rel in AbFiles)
        {
            var dst = Path.Combine(root, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            byte[] bytes;
            try { bytes = Res.LoadBytes("Afterburner/" + rel); }
            catch (Exception ex)
            {
                ctx.Add(new TweakResult("MSI Afterburner and RivaTuner settings", rel, ex.Message, false));
                continue;
            }
            bytes = ReplaceBytes(bytes, marker, 0xB0);
            var body = new byte[bytes.Length + 2];
            Buffer.BlockCopy(bytes, 0, body, 0, bytes.Length);
            body[^2] = 0x0D;
            body[^1] = 0x0A;
            File.WriteAllBytes(dst, body);
            var ok = File.Exists(dst);
            if (ok) written++;
            ctx.Add(new TweakResult("MSI Afterburner and RivaTuner settings", rel, ok ? "written" : "could not be written", ok));
        }
        ctx.Log(written + " of " + AbFiles.Length + " file(s) written.");
    }

    private static async Task AbRestore(TaskContext ctx)
    {
        var bakRoot = Path.Combine(Paths.BackupDir, "afterburner");
        if (!Directory.Exists(bakRoot)) throw new InvalidOperationException("No saved MSI Afterburner or RivaTuner profile exists yet.");
        var latest = Directory.GetDirectories(bakRoot).OrderByDescending(d => Path.GetFileName(d)).FirstOrDefault();
        if (latest is null) throw new InvalidOperationException("No saved MSI Afterburner or RivaTuner profile exists yet.");

        ctx.Step("Closing MSI Afterburner and RivaTuner.");
        StopAbApps();
        ctx.Step("Putting back the profile from " + Path.GetFileName(latest) + ".");
        var root = AbRoot;
        var manifest = Path.Combine(latest, "created.txt");
        if (File.Exists(manifest))
            foreach (var rel in File.ReadAllLines(manifest))
            {
                if (string.IsNullOrWhiteSpace(rel)) continue;
                try { File.Delete(Path.Combine(root, rel)); } catch { }
            }
        foreach (var file in Directory.EnumerateFiles(latest, "*", SearchOption.AllDirectories))
        {
            if (Path.GetFileName(file).Equals("created.txt", StringComparison.OrdinalIgnoreCase)) continue;
            var rel = Path.GetRelativePath(latest, file);
            var dst = Path.Combine(root, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            File.Copy(file, dst, true);
            ctx.Add(new TweakResult("MSI Afterburner and RivaTuner settings", rel, "restored", File.Exists(dst)));
        }
        if (ctx.Results.Count == 0)
            ctx.Add(new TweakResult("MSI Afterburner and RivaTuner settings", "Saved profile", "nothing to restore", true));
    }

    // ---------------------------------------------------------------- NVIDIA Control Panel

    private static async Task<(string Name, string Url, Version Version, string Type)> NvcpStorePackage(TaskContext ctx)
    {
        const string ua = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/122.0.0.0 Safari/537.36";
        using var handler = new HttpClientHandler { CookieContainer = new CookieContainer(), UseCookies = true };
        using var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(90) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd(ua);
        string? html = null;
        string? last = null;
        for (var attempt = 0; attempt < 3 && html is null; attempt++)
        {
            try
            {
                using (var warm = await http.GetAsync("https://store.rg-adguard.net/", ctx.Cancellation)) { }
                using var request = new HttpRequestMessage(HttpMethod.Post, "https://store.rg-adguard.net/api/GetFiles");
                request.Headers.TryAddWithoutValidation("Accept", "application/json, text/javascript, */*; q=0.01");
                request.Headers.TryAddWithoutValidation("X-Requested-With", "XMLHttpRequest");
                request.Headers.TryAddWithoutValidation("Origin", "https://store.rg-adguard.net");
                request.Headers.TryAddWithoutValidation("Referer", "https://store.rg-adguard.net/");
                request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["type"] = "PackageFamilyName",
                    ["url"] = NvcpPfn,
                    ["ring"] = "Retail",
                    ["lang"] = "en-US"
                });
                using var response = await http.SendAsync(request, ctx.Cancellation);
                response.EnsureSuccessStatusCode();
                var text = await response.Content.ReadAsStringAsync(ctx.Cancellation);
                if (text.Contains("NVIDIACorp.NVIDIAControlPanel_", StringComparison.Ordinal)) html = text;
                else last = "the Microsoft Store did not list the package";
            }
            catch (Exception ex) { last = ex.Message; }
            if (html is null) await Task.Delay(2000, ctx.Cancellation);
        }
        if (html is null) throw new InvalidOperationException(last ?? "The Microsoft Store lookup failed.");

        var items = new List<(string Name, string Url, Version Version, string Type, string Arch)>();
        foreach (Match m in Regex.Matches(html, "<a href=\"(?<url>[^\"]+)\"[^>]*>(?<name>[^<]+)</a>"))
        {
            var file = WebUtility.HtmlDecode(m.Groups["name"].Value.Trim());
            if (!file.StartsWith("NVIDIACorp.NVIDIAControlPanel_", StringComparison.OrdinalIgnoreCase)) continue;
            var type = Path.GetExtension(file).ToLowerInvariant();
            if (type is not (".msixbundle" or ".appxbundle" or ".msix" or ".appx")) continue;
            var version = new Version(0, 0);
            var vm = Regex.Match(file, "_([0-9]+(?:\\.[0-9]+){1,3})_");
            if (vm.Success) { try { version = new Version(vm.Groups[1].Value); } catch { } }
            var arch = "neutral";
            var am = Regex.Match(file, "_(x64|arm64|x86)_");
            if (am.Success) arch = am.Groups[1].Value;
            items.Add((file, WebUtility.HtmlDecode(m.Groups["url"].Value), version, type, arch));
        }
        if (items.Count == 0) throw new InvalidOperationException("No NVIDIA Control Panel package was listed.");
        var cpu = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture == System.Runtime.InteropServices.Architecture.Arm64 ? "arm64" : "x64";
        var rank = new Dictionary<string, int> { [".msixbundle"] = 0, [".appxbundle"] = 1, [".msix"] = 2, [".appx"] = 3 };
        var pick = items
            .OrderByDescending(i => i.Version)
            .ThenBy(i => rank[i.Type])
            .ThenBy(i => i.Arch == cpu ? 0 : i.Arch == "neutral" ? 1 : 2)
            .First();
        return (pick.Name, pick.Url, pick.Version, pick.Type);
    }

    private static async Task NvcpInstall(TaskContext ctx)
    {
        ctx.Step("Finding the newest package in the Microsoft Store.");
        var pkg = await NvcpStorePackage(ctx);
        ctx.Log(pkg.Name + " (" + pkg.Version + ").");
        ctx.Step("Downloading the package.");
        var dst = AppUtil.TempFile(pkg.Name);
        await Downloader.DownloadAsync(pkg.Url, dst, ctx.Log, ctx.Cancellation);
        if (!File.Exists(dst) || new FileInfo(dst).Length < 200 * 1024)
            throw new InvalidOperationException("The NVIDIA Control Panel package could not be downloaded.");

        ctx.Step("Installing for every account.");
        var safe = dst.Replace("'", "''");
        var script = @"
$ErrorActionPreference = 'Continue'
$pkg = '" + safe + @"'
$prov = $null
try { $prov = Add-AppxProvisionedPackage -Online -PackagePath $pkg -SkipLicense -ErrorAction Stop; 'ROW|Provisioned for every account|True' }
catch { 'ROW|Provision skipped: ' + $_.Exception.Message + '|False' }
try { Add-AppxPackage -Path $pkg -ForceUpdateFromAnyVersion -ForceApplicationShutdown -ErrorAction Stop; 'ROW|Registered for this account|True' }
catch { 'ROW|Register failed: ' + $_.Exception.Message + '|False' }
$app = Get-AppxPackage -Name '" + NvcpName + @"' -ErrorAction SilentlyContinue | Select-Object -First 1
if ($app) { 'ROW|NVIDIA Control Panel installed, version ' + $app.Version + '|True' } else { 'ROW|NVIDIA Control Panel is not installed|False' }
";
        var rows = await RunRowsAsync(ctx, "NVIDIA Control Panel installer", script);
        foreach (var row in rows) ctx.Add(row);
        try { File.Delete(dst); } catch { }
    }

    private static async Task NvcpOpen(TaskContext ctx)
    {
        ctx.Step("Finding the installed Control Panel.");
        var script = @"
$app = Get-StartApps | Where-Object { $_.Name -like 'NVIDIA Control Panel*' } | Select-Object -First 1
if ($app) { 'ROW|' + $app.Name + '|' + $app.AppID + '|True' } else { 'ROW|not found||False' }
";
        var run = await ProcessRunner.PowerShellAsync(script, ctx.Cancellation);
        var line = run.Output.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith("ROW|", StringComparison.Ordinal));
        var parts = (line ?? "").Split('|', 4);
        string? appId = parts.Length >= 3 && parts[2].Length > 0 ? parts[2] : null;
        if (appId is null)
        {
            var installed = await ProcessRunner.PowerShellAsync("if (Get-AppxPackage -Name '" + NvcpName + "' -ErrorAction SilentlyContinue) { 'yes' } else { 'no' }", ctx.Cancellation);
            if (!installed.Output.Contains("yes", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("NVIDIA Control Panel is not installed yet. Use Install Control Panel first.");
            appId = NvcpPfn + "!" + NvcpName;
        }
        ctx.Log(parts.Length >= 2 ? parts[1] : "NVIDIA Control Panel");
        Win32.Open("shell:AppsFolder\\" + appId);
        ctx.Add(new TweakResult("NVIDIA Control Panel", "NVIDIA Control Panel opened", appId, true));
    }

    // ---------------------------------------------------------------- Notepad++

    private const string NppProg = "NeonekkiToolbox.NotepadPP";
    private static readonly string[] NppExts = { "txt", "log", "ini", "cfg", "conf", "md", "json", "yaml", "yml", "toml", "lua" };

    private static string? NppExe()
    {
        foreach (var sub in new[] { @"SOFTWARE\Notepad++", @"SOFTWARE\WOW6432Node\Notepad++" })
        {
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(sub, false);
                if (key?.GetValue("") is string dir && !string.IsNullOrWhiteSpace(dir))
                {
                    var candidate = Path.Combine(dir, "notepad++.exe");
                    if (File.Exists(candidate)) return candidate;
                }
            }
            catch { }
        }
        var x86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        return Existing(
            Path.Combine(Paths.ProgramFiles, "Notepad++", "notepad++.exe"),
            string.IsNullOrWhiteSpace(x86) ? "" : Path.Combine(x86, "Notepad++", "notepad++.exe"),
            Path.Combine(Paths.LocalAppData, "Programs", "Notepad++", "notepad++.exe"));
    }

    private static string NppConfigDir(string exe)
    {
        var install = Path.GetDirectoryName(exe)!;
        return File.Exists(Path.Combine(install, "doLocalConf.xml")) ? install : Path.Combine(Paths.RoamingAppData, "Notepad++");
    }

    private static void CloseNpp()
    {
        var procs = Process.GetProcessesByName("notepad++");
        if (procs.Length == 0) return;
        foreach (var p in procs) { try { p.CloseMainWindow(); } catch { } finally { p.Dispose(); } }
        for (var i = 0; i < 20; i++)
        {
            if (Process.GetProcessesByName("notepad++").Length == 0) return;
            Thread.Sleep(1000);
        }
        if (Process.GetProcessesByName("notepad++").Length > 0)
            throw new InvalidOperationException("Notepad++ is still open (it may be asking you to save a file, or it sits in the tray). Close it yourself and run this again.");
    }

    private sealed class NppDarkSnapshot
    {
        public string? DarkMode { get; set; }
        public string? StylerTheme { get; set; }
        public bool ThemeCreated { get; set; }
        public bool ConfigExisted { get; set; }
    }

    private static string NppDarkSnapshotPath => Path.Combine(Paths.DataDir, "npp-dark.json");

    private static System.Xml.Linq.XElement EnsureGui(System.Xml.Linq.XElement root, string name)
    {
        var ns = root.Name.Namespace;
        var guis = root.Element(ns + "GUIConfigs");
        if (guis is null) { guis = new System.Xml.Linq.XElement(ns + "GUIConfigs"); root.Add(guis); }
        var node = guis.Elements(ns + "GUIConfig").FirstOrDefault(e => (string?)e.Attribute("name") == name);
        if (node is null) { node = new System.Xml.Linq.XElement(ns + "GUIConfig", new System.Xml.Linq.XAttribute("name", name)); guis.Add(node); }
        return node;
    }

    private static System.Xml.Linq.XElement? Gui(System.Xml.Linq.XElement root, string name)
        => root.Descendants().FirstOrDefault(e => e.Name.LocalName == "GUIConfig" && (string?)e.Attribute("name") == name);

    private static void SaveXml(System.Xml.Linq.XDocument doc, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var settings = new System.Xml.XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(false) };
        using var writer = System.Xml.XmlWriter.Create(path, settings);
        doc.Save(writer);
    }

    private static async Task NppInstall(TaskContext ctx)
    {
        ctx.Step("Looking for an existing Notepad++.");
        var before = NppExe();
        ctx.Log(before is not null ? "Found " + before + "." : "Not installed yet.");
        ctx.Step("Closing Notepad++.");
        CloseNpp();

        var installed = false;
        var winget = WhereExe("winget.exe");
        if (winget is not null)
        {
            ctx.Step("Installing with winget.");
            var args = new[] { "install", "--id", "Notepad++.Notepad++", "--exact", "--source", "winget", "--scope", "machine", "--accept-package-agreements", "--accept-source-agreements", "--silent" };
            var code = await ProcessRunner.RunAsync(winget, args, ctx.Log, ctx.Cancellation);
            if (code != 0 && code != -1978335189)
                code = await ProcessRunner.RunAsync(winget, new[] { "install", "--id", "Notepad++.Notepad++", "--exact", "--source", "winget", "--accept-package-agreements", "--accept-source-agreements", "--silent" }, ctx.Log, ctx.Cancellation);
            if (NppExe() is not null && code is 0 or -1978335189 or -1978335135)
            {
                installed = true;
                ctx.Log("winget finished (exit code " + code + ").");
            }
            else ctx.Warn("winget did not finish the install (exit code " + code + "). Trying the GitHub download instead.");
        }

        if (!installed)
        {
            ctx.Step("Downloading and installing from GitHub.");
            try
            {
                var releases = await GitHub.ReleasesAsync(NppRepo, 10, ctx.Cancellation);
                GitHubRelease? release = null;
                GitHubAsset? asset = null;
                foreach (var rel in releases)
                {
                    if (rel.Prerelease || rel.Draft) continue;
                    asset = rel.Assets.FirstOrDefault(a => Regex.IsMatch(a.Name, @"^npp\.[0-9.]+\.Installer\.x64\.exe$", RegexOptions.IgnoreCase));
                    if (asset is null) continue;
                    release = rel;
                    break;
                }
                if (release is null || asset is null) throw new InvalidOperationException("No Notepad++ installer was found on GitHub.");
                ctx.Log(asset.Name + " (" + release.Tag + ").");
                var file = await AppUtil.DownloadChecked(asset, "the Notepad++ installer", @"Notepad\+\+|Don HO", false, ctx);
                ctx.Add(new TweakResult("Notepad++ installer", "Installer checksum", file.HashDetail, file.HashOk));
                if (!file.HashOk) return;
                ctx.Add(new TweakResult("Notepad++ installer", "Installer is signed by Notepad++", file.SigDetail, file.SigOk));
                if (!file.Ok) return;
                ctx.Step("Running the installer.");
                await ctx.RunVisibleAsync(file.Path, "/S /ALLUSERS", 10);
                for (var i = 0; i < 20 && NppExe() is null; i++) await Task.Delay(1000, ctx.Cancellation);
                installed = NppExe() is not null;
                try { File.Delete(file.Path); } catch { }
            }
            catch (Exception ex) { ctx.Warn("The GitHub install failed: " + ex.Message); }
        }

        if (!installed)
        {
            var choco = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "chocolatey", "bin", "choco.exe");
            if (File.Exists(choco))
            {
                ctx.Step("Trying Chocolatey.");
                var code = await ProcessRunner.RunAsync(choco, new[] { "upgrade", "notepadplusplus", "-y", "--no-progress", "--limit-output" }, ctx.Log, ctx.Cancellation);
                installed = NppExe() is not null;
                if (!installed) ctx.Warn("Chocolatey did not install it (exit code " + code + ").");
            }
            else ctx.Log("Chocolatey is not available.");
        }

        var exe = NppExe();
        var version = "";
        if (exe is not null)
        {
            try { version = FileVersionInfo.GetVersionInfo(exe).ProductVersion ?? ""; } catch { }
        }
        ctx.Add(new TweakResult("Notepad++ installer", "Notepad++ installed", exe is null ? "notepad++.exe not found" : exe + (version.Length > 0 ? " (version " + version + ")" : ""), exe is not null));
    }

    private static List<TweakResult> NppDarkApply(TaskContext ctx)
    {
        var results = new List<TweakResult>();
        var exe = NppExe() ?? throw new InvalidOperationException("Notepad++ is not installed yet. Use Install Notepad++ first.");
        ctx.Step("Closing Notepad++.");
        CloseNpp();

        var cfgDir = NppConfigDir(exe);
        var cfg = Path.Combine(cfgDir, "config.xml");
        var themeSrc = Path.Combine(Path.GetDirectoryName(exe)!, "themes", "DarkModeDefault.xml");
        var themeDst = Path.Combine(cfgDir, "themes", "DarkModeDefault.xml");
        var themeMade = false;
        if (File.Exists(themeDst)) ctx.Log("DarkModeDefault is already in the Notepad++ settings.");
        else if (File.Exists(themeSrc))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(themeDst)!);
            File.Copy(themeSrc, themeDst, true);
            themeMade = true;
            ctx.Log("DarkModeDefault was copied into the Notepad++ settings.");
        }
        else
        {
            themeDst = "";
            ctx.Warn("The DarkModeDefault theme file was not found, so only the dark interface is switched on.");
        }

        ctx.Step("Writing the Notepad++ settings.");
        var existed = File.Exists(cfg);
        System.Xml.Linq.XDocument doc;
        if (existed) doc = System.Xml.Linq.XDocument.Load(cfg);
        else doc = new System.Xml.Linq.XDocument(new System.Xml.Linq.XElement("NotepadPlus"));
        var root = doc.Root ?? throw new InvalidOperationException("config.xml has no NotepadPlus section. It was left untouched.");
        if (root.Name.LocalName != "NotepadPlus") throw new InvalidOperationException("config.xml has no NotepadPlus section. It was left untouched.");

        var snap = NppDarkSnapshotPath;
        if (File.Exists(snap)) ctx.Log("The original settings were saved earlier; keeping those.");
        else
        {
            var dm = Gui(root, "DarkMode");
            var st = Gui(root, "stylerTheme");
            var data = new NppDarkSnapshot
            {
                DarkMode = dm?.ToString(System.Xml.Linq.SaveOptions.DisableFormatting),
                StylerTheme = st?.ToString(System.Xml.Linq.SaveOptions.DisableFormatting),
                ThemeCreated = themeMade,
                ConfigExisted = existed
            };
            Paths.Ensure();
            File.WriteAllText(snap, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
            if (existed) File.Copy(cfg, Path.Combine(Paths.DataDir, "npp_config_original.xml"), true);
        }

        var dmNode = EnsureGui(root, "DarkMode");
        dmNode.SetAttributeValue("enable", "yes");
        dmNode.SetAttributeValue("colorTone", "0");
        if (themeDst.Length > 0) EnsureGui(root, "stylerTheme").SetAttributeValue("path", themeDst);
        SaveXml(doc, cfg);

        var check = System.Xml.Linq.XDocument.Load(cfg).Root!;
        var d2 = Gui(check, "DarkMode");
        results.Add(new TweakResult("Notepad++ dark mode", "Dark mode on (black tone)", cfg, d2 is not null && (string?)d2.Attribute("enable") == "yes" && (string?)d2.Attribute("colorTone") == "0"));
        if (themeDst.Length > 0)
        {
            var s2 = Gui(check, "stylerTheme");
            results.Add(new TweakResult("Notepad++ dark mode", "Editor theme: DarkModeDefault", themeDst, s2 is not null && (string?)s2.Attribute("path") == themeDst && File.Exists(themeDst)));
        }
        return results;
    }

    private static List<TweakResult> NppDarkRestore(TaskContext ctx)
    {
        var results = new List<TweakResult>();
        var snap = NppDarkSnapshotPath;
        if (!File.Exists(snap)) return results;
        NppDarkSnapshot? saved;
        try { saved = JsonSerializer.Deserialize<NppDarkSnapshot>(File.ReadAllText(snap)); }
        catch (Exception ex) { throw new InvalidOperationException("The saved Notepad++ settings could not be read: " + ex.Message); }
        if (saved is null) return results;

        ctx.Step("Closing Notepad++.");
        CloseNpp();
        var exe = NppExe();
        if (exe is null) throw new InvalidOperationException("Notepad++ is not installed anymore.");
        var cfgDir = NppConfigDir(exe);
        var cfg = Path.Combine(cfgDir, "config.xml");
        System.Xml.Linq.XDocument doc;
        if (File.Exists(cfg)) doc = System.Xml.Linq.XDocument.Load(cfg);
        else doc = new System.Xml.Linq.XDocument(new System.Xml.Linq.XElement("NotepadPlus"));
        var root = doc.Root!;
        foreach (var pair in new[] { ("DarkMode", saved.DarkMode), ("stylerTheme", saved.StylerTheme) })
        {
            var current = Gui(root, pair.Item1);
            current?.Remove();
            if (!string.IsNullOrWhiteSpace(pair.Item2))
            {
                var node = System.Xml.Linq.XElement.Parse(pair.Item2);
                EnsureGui(root, pair.Item1).Parent!.Add(node);
            }
        }
        SaveXml(doc, cfg);
        if (saved.ThemeCreated)
        {
            var themeDst = Path.Combine(cfgDir, "themes", "DarkModeDefault.xml");
            try { File.Delete(themeDst); } catch { }
        }

        var check = System.Xml.Linq.XDocument.Load(cfg).Root!;
        foreach (var pair in new[] { ("DarkMode", saved.DarkMode), ("stylerTheme", saved.StylerTheme) })
        {
            var current = Gui(check, pair.Item1);
            var ok = string.IsNullOrWhiteSpace(pair.Item2) ? current is null : current is not null && current.ToString(System.Xml.Linq.SaveOptions.DisableFormatting) == pair.Item2;
            results.Add(new TweakResult("Notepad++ dark mode restore", "config.xml: " + pair.Item1, string.IsNullOrWhiteSpace(pair.Item2) ? "removed (it did not exist before)" : "restored", ok));
        }
        if (results.All(r => r.Ok)) File.Delete(snap);
        return results;
    }

    private static List<TweakResult> NppAssocApply(TaskContext ctx)
    {
        var exe = NppExe() ?? throw new InvalidOperationException("Notepad++ is not installed yet. Use Install Notepad++ first.");
        var cmd = "\"" + exe + "\" \"%1\"";
        var values = new List<RegValue>
        {
            new("HKCU", @"Software\Classes\" + NppProg, "", RegKind.String, "Text Document (Notepad++)", "Notepad++ file type"),
            new("HKCU", @"Software\Classes\" + NppProg + @"\DefaultIcon", "", RegKind.String, "\"" + exe + "\",0", "Notepad++ file icon"),
            new("HKCU", @"Software\Classes\" + NppProg + @"\shell", "", RegKind.String, "", "Notepad++ shell"),
            new("HKCU", @"Software\Classes\" + NppProg + @"\shell\open", "", RegKind.String, "", "Notepad++ open"),
            new("HKCU", @"Software\Classes\" + NppProg + @"\shell\open\command", "", RegKind.String, cmd, "Notepad++ open command"),
            new("HKCU", @"Software\Classes\Applications\notepad++.exe\shell\open\command", "", RegKind.String, cmd, "Notepad++ as an Open with app"),
            new("HKCU", @"Software\Classes\*\OpenWithList\notepad++.exe", "", RegKind.String, "", "Notepad++ in the Open with list")
        };
        foreach (var ext in NppExts)
            values.Add(new RegValue("HKCU", @"Software\Classes\." + ext, "", RegKind.String, NppProg, "." + ext + " opens with Notepad++"));

        var results = TweakEngine.Apply("npp", values, values, "Notepad++: default text editor", ctx.Log);
        Win32.NotifyAssociations();
        var choice = RegistryUtil.Read("HKCU", @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\.txt\UserChoice", "ProgId");
        if (choice.Exists && choice.Data != NppProg)
            results.Add(new TweakResult("Notepad++: default text editor", ".txt opens with Notepad++", "Windows still has a saved choice for .txt (" + choice.Data + "). Use Open default apps to switch it.", false));
        else
            results.Add(new TweakResult("Notepad++: default text editor", ".txt opens with Notepad++", "no saved Windows choice in the way", true));
        return results;
    }

    private static async Task NppTweaks(TaskContext ctx)
    {
        var results = new List<TweakResult>();
        ctx.Step("Turning on dark mode.");
        try { results.AddRange(NppDarkApply(ctx)); }
        catch (Exception ex) { results.Add(new TweakResult("Notepad++ dark mode", "Dark mode", ex.Message, false)); }
        ctx.Step("Associating the text file types.");
        try { results.AddRange(NppAssocApply(ctx)); }
        catch (Exception ex) { results.Add(new TweakResult("Notepad++: default text editor", "Associations", ex.Message, false)); }
        foreach (var r in results) ctx.Add(r);
    }

    private static async Task NppRestore(TaskContext ctx)
    {
        var results = new List<TweakResult>();
        try { results.AddRange(NppDarkRestore(ctx)); }
        catch (Exception ex) { results.Add(new TweakResult("Notepad++ dark mode restore", "Dark mode", ex.Message, false)); }
        ctx.Step("Restoring the file associations.");
        results.AddRange(TweakEngine.Restore("npp", null, "Notepad++: default text editor", ctx.Log));
        Win32.NotifyAssociations();
        foreach (var r in results) ctx.Add(r);
    }

    private static async Task NppDefaults(TaskContext ctx)
    {
        if (NppExe() is null) throw new InvalidOperationException("Notepad++ is not installed yet. Use Install Notepad++ first.");
        Win32.Open("ms-settings:defaultapps");
        ctx.Add(new TweakResult("Notepad++ default apps", "Default apps page opened", "search for .txt (or Notepad++) and pick Notepad++", true));
    }

    // ---------------------------------------------------------------- Chocolatey

    private static async Task ChocoInstall(TaskContext ctx)
    {
        var choco = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "chocolatey", "bin", "choco.exe");
        ctx.Step("Looking for an existing Chocolatey.");
        if (File.Exists(choco))
        {
            ctx.Log("Found " + choco + ".");
            ctx.Step("Upgrading Chocolatey.");
            await ProcessRunner.RunAsync(choco, new[] { "upgrade", "chocolatey", "-y", "--no-progress", "--limit-output" }, ctx.Log, ctx.Cancellation);
        }
        else
        {
            ctx.Step("Running the official Chocolatey install script.");
            await ProcessRunner.PowerShellAsync("Set-ExecutionPolicy Bypass -Scope Process -Force; iex ((New-Object System.Net.WebClient).DownloadString('https://community.chocolatey.org/install.ps1'))", ctx.Cancellation);
        }

        var ok = File.Exists(choco);
        ctx.Add(new TweakResult("Chocolatey installer", "choco.exe present", ok ? choco : "choco.exe not found", ok));
        if (!ok) return;
        var sig = await Downloader.VerifySignatureAsync(choco, "Chocolatey", ctx.Cancellation);
        ctx.Add(new TweakResult("Chocolatey installer", "choco.exe is signed by Chocolatey", sig.Detail, sig.Ok));
        var run = await ProcessRunner.CaptureAsync(choco, new[] { "--version" }, ctx.Cancellation);
        ctx.Add(new TweakResult("Chocolatey installer", "choco runs", run.Code == 0 ? "version " + run.Output.Trim() : "exit code " + run.Code, run.Code == 0));
    }

    // ---------------------------------------------------------------- Equalizer APO and Peace

    private static string? EapoDir()
    {
        foreach (var sub in new[] { @"SOFTWARE\EqualizerAPO", @"SOFTWARE\WOW6432Node\EqualizerAPO" })
        {
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(sub, false);
                if (key?.GetValue("InstallPath") is string dir && !string.IsNullOrWhiteSpace(dir))
                {
                    dir = dir.TrimEnd('\\');
                    if (File.Exists(Path.Combine(dir, "Configurator.exe"))) return dir;
                }
            }
            catch { }
        }
        var fallback = Path.Combine(Paths.ProgramFiles, "EqualizerAPO");
        return File.Exists(Path.Combine(fallback, "Configurator.exe")) ? fallback : null;
    }

    private static string? PeaceExe()
    {
        var found = UninstallExe("Peace", "Peace.exe");
        if (found is not null) return found;
        var candidates = new List<string>
        {
            Path.Combine(Paths.ProgramFiles, "Peace", "Peace.exe")
        };
        var x86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        if (!string.IsNullOrWhiteSpace(x86)) candidates.Add(Path.Combine(x86, "Peace", "Peace.exe"));
        var eapo = EapoDir();
        if (eapo is not null)
        {
            candidates.Add(Path.Combine(eapo, "Peace.exe"));
            candidates.Add(Path.Combine(eapo, "config", "Peace", "Peace.exe"));
        }
        return Existing(candidates.ToArray());
    }

    private static async Task EapoInstall(TaskContext ctx)
    {
        ctx.Step("Looking for an existing Equalizer APO.");
        var before = EapoDir();
        ctx.Log(before is not null ? "Found " + before + " (it will be updated)." : "Not installed yet.");

        ctx.Step("Finding the newest release on SourceForge.");
        var (found, file) = await AppUtil.SourceForgeNewest(ctx, "equalizerapo", @"(^|/)EqualizerAPO-x64-[0-9.]+\.exe$", "the Equalizer APO installer");
        if (!found)
        {
            Win32.Open("https://sourceforge.net/projects/equalizerapo/");
            throw new InvalidOperationException("No Equalizer APO installer was found. The SourceForge page was opened so you can download it by hand.");
        }
        ctx.Log("Downloaded " + Path.GetFileName(file) + ".");
        ctx.Step("Running the installer. Tick the playback devices in the Configurator, then restart Windows.");
        await ctx.RunVisibleAsync(file, "", 30);
        for (var i = 0; i < 20 && EapoDir() is null; i++) await Task.Delay(1000, ctx.Cancellation);
        try { File.Delete(file); } catch { }
        var dir = EapoDir();
        ctx.Add(new TweakResult("Equalizer APO installer", "Equalizer APO installed", dir ?? "Configurator.exe not found", dir is not null));
        if (dir is not null) ctx.Warn("Restart Windows before using it. If a device does not get the effect, run Configurator.exe from that folder and tick the device.");
    }

    private static async Task PeaceInstall(TaskContext ctx)
    {
        ctx.Step("Checking that Equalizer APO is installed.");
        var eapo = EapoDir() ?? throw new InvalidOperationException("Equalizer APO is not installed yet. Use Install Equalizer APO first (and restart Windows afterwards).");
        ctx.Log(eapo);
        var before = PeaceExe();
        if (before is not null) ctx.Log("Peace found at " + before + " (it will be updated).");

        ctx.Step("Finding the newest release on SourceForge.");
        var (found, file) = await AppUtil.SourceForgeNewest(ctx, "peace-equalizer-apo-extension", @"(?i)(^|/)[^/]*peace[^/]*\.exe$", "the Peace installer");
        if (!found)
        {
            Win32.Open("https://sourceforge.net/projects/peace-equalizer-apo-extension/");
            throw new InvalidOperationException("No Peace installer was found. The SourceForge page was opened so you can download it by hand.");
        }
        ctx.Log("Downloaded " + Path.GetFileName(file) + ".");
        ctx.Step("Running the installer.");
        await ctx.RunVisibleAsync(file, "", 30);
        for (var i = 0; i < 20 && PeaceExe() is null; i++) await Task.Delay(1000, ctx.Cancellation);
        try { File.Delete(file); } catch { }
        var exe = PeaceExe();
        ctx.Add(new TweakResult("Peace installer", "Peace installed", exe ?? "Peace.exe not found", exe is not null));
    }

    private static async Task PeacePresets(TaskContext ctx)
    {
        ctx.Step("Finding the Equalizer APO config folder.");
        var dir = EapoDir() ?? throw new InvalidOperationException("Equalizer APO is not installed yet. Use Install Equalizer APO first.");
        var cfg = Path.Combine(dir, "config");
        Directory.CreateDirectory(cfg);
        ctx.Log(cfg);

        var presets = new[] { (Resource: "Peace/Fifine K688.peace", Target: "Fifine_K688.peace"), (Resource: "Peace/ATK N9 Pro.peace", Target: "ATK_N9_Pro.peace") };
        ctx.Step("Copying the presets.");
        foreach (var preset in presets)
        {
            var bytes = Res.LoadBytes(preset.Resource);
            var target = Path.Combine(cfg, preset.Target);
            if (File.Exists(target))
            {
                var old = File.ReadAllBytes(target);
                if (!old.SequenceEqual(bytes))
                {
                    var backup = target + ".bak-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                    File.Copy(target, backup, true);
                    ctx.Log("Backed up the existing " + preset.Target + " to " + Path.GetFileName(backup) + ".");
                }
            }
            File.WriteAllBytes(target, bytes);
            ctx.Log("Wrote " + preset.Target + ".");
        }
        foreach (var preset in presets)
        {
            var target = Path.Combine(cfg, preset.Target);
            var ok = File.Exists(target) && File.ReadAllBytes(target).SequenceEqual(Res.LoadBytes(preset.Resource));
            ctx.Add(new TweakResult("Peace presets", preset.Target, ok ? target : "not written correctly", ok));
        }
        ctx.Log("In Peace: open the menu, choose Load config, and pick the preset from the config folder.");
    }

    // ---------------------------------------------------------------- Tuck

    private static string? TuckExe()
    {
        var known = Existing(
            Path.Combine(Paths.LocalAppData, "Tuck", "Tuck.exe"),
            Path.Combine(Paths.LocalAppData, "Programs", "Tuck", "Tuck.exe"),
            Path.Combine(Paths.ProgramFiles, "Tuck", "Tuck.exe"));
        if (known is not null) return known;
        return UninstallExe("Tuck", "Tuck.exe");
    }

    private static async Task<GitHubAsset?> TuckLatest(TaskContext ctx)
    {
        try
        {
            var release = await GitHub.LatestAsync(TuckRepo, ctx.Cancellation);
            var asset = release?.Assets.FirstOrDefault(a => a.Name.StartsWith("Tuck-Setup-", StringComparison.OrdinalIgnoreCase) && a.Name.EndsWith("-x64.exe", StringComparison.OrdinalIgnoreCase));
            if (asset is not null) return asset;
        }
        catch { }
        var json = await GetTextAsync("https://github.com/" + TuckRepo + "/releases/latest/download/latest.json", ctx);
        if (json is null) return null;
        try
        {
            var root = JsonNode.Parse(json) as JsonObject;
            var url = root?["platforms"]?["windows-x86_64"]?["url"]?.GetValue<string>();
            if (string.IsNullOrWhiteSpace(url)) return null;
            var name = url.Split('/').Last();
            string? hash = null;
            var sha = await GetTextAsync("https://github.com/" + TuckRepo + "/releases/latest/download/" + name + ".sha256", ctx);
            if (sha is not null)
            {
                var m = Regex.Match(sha, "([0-9a-fA-F]{64})");
                if (m.Success) hash = m.Groups[1].Value.ToLowerInvariant();
            }
            return new GitHubAsset(name, url, hash, 0);
        }
        catch { return null; }
    }

    private static async Task TuckInstall(TaskContext ctx)
    {
        ctx.Step("Looking for an existing Tuck.");
        var before = TuckExe();
        ctx.Log(before is not null ? "Found " + before + "." : "Not installed yet.");
        ctx.Step("Finding the newest release.");
        var asset = await TuckLatest(ctx) ?? throw new InvalidOperationException("Could not reach GitHub. Download the Windows setup from " + TuckPage + " instead.");
        ctx.Log(asset.Name + ".");

        ctx.Step("Downloading and checking.");
        var file = await AppUtil.DownloadChecked(asset, "the Tuck setup", null, true, ctx);
        ctx.Add(new TweakResult("Tuck installer", "Setup checksum", file.HashDetail, file.HashOk));
        if (!file.HashOk) return;
        ctx.Warn("The Tuck setup is not code signed. The file was checked against the SHA-256 published with the release.");

        ctx.Step("Closing Tuck and running the setup.");
        foreach (var p in Process.GetProcessesByName("Tuck")) { try { p.Kill(); } catch { } finally { p.Dispose(); } }
        await ctx.RunVisibleAsync(file.Path, "/S", 10);
        for (var i = 0; i < 60 && TuckExe() is null; i++) await Task.Delay(2000, ctx.Cancellation);
        try { File.Delete(file.Path); } catch { }
        var exe = TuckExe();
        var detail = exe is null ? "Tuck.exe was not found afterwards. Run the setup by hand from " + TuckPage : exe;
        if (exe is not null)
        {
            try
            {
                var version = FileVersionInfo.GetVersionInfo(exe).ProductVersion;
                if (!string.IsNullOrWhiteSpace(version)) detail = exe + " (" + version + ")";
            }
            catch { }
        }
        ctx.Add(new TweakResult("Tuck installer", "Tuck installed", detail, exe is not null));
    }

    private static async Task TuckOpen(TaskContext ctx)
    {
        var exe = TuckExe() ?? throw new InvalidOperationException("Tuck is not installed yet. Use Install latest release first.");
        if (!StartApp(exe)) throw new InvalidOperationException("Tuck did not start.");
        ctx.Add(new TweakResult("Tuck", "Tuck opened", exe, true));
    }

    private static async Task TuckPageOpen(TaskContext ctx)
    {
        Win32.Open(TuckPage);
        ctx.Add(new TweakResult("Tuck", "Releases page", TuckPage, true));
    }

    // ---------------------------------------------------------------- Voidstrap

    private static string? VoidstrapExe()
    {
        var known = Existing(
            Path.Combine(Paths.LocalAppData, "Voidstrap", "Voidstrap.exe"),
            Path.Combine(Paths.LocalAppData, "Programs", "Voidstrap", "Voidstrap.exe"),
            Path.Combine(Paths.ProgramFiles, "Voidstrap", "Voidstrap.exe"));
        if (known is not null) return known;
        return UninstallExe("Voidstrap", "Voidstrap.exe");
    }

    private static async Task VoidstrapInstall(TaskContext ctx)
    {
        ctx.Step("Looking for an existing Voidstrap.");
        var before = VoidstrapExe();
        ctx.Log(before is not null ? "Found " + before + "." : "Not installed yet.");
        ctx.Step("Finding the newest release.");
        GitHubAsset? asset = null;
        try
        {
            var release = await GitHub.LatestAsync(VoidstrapRepo, ctx.Cancellation);
            asset = release?.Assets.FirstOrDefault(a => a.Name.Equals("Voidstrap.exe", StringComparison.OrdinalIgnoreCase));
            if (asset is not null) ctx.Log(asset.Name + " (" + release!.Tag + ").");
        }
        catch { }
        asset ??= new GitHubAsset("Voidstrap.exe", "https://github.com/" + VoidstrapRepo + "/releases/latest/download/Voidstrap.exe", null, 0);

        ctx.Step("Downloading and checking.");
        var file = await AppUtil.DownloadChecked(asset, "the Voidstrap installer", "Voidstrap", false, ctx, true);
        ctx.Add(new TweakResult("Voidstrap installer", "Installer checksum", file.HashDetail, file.HashOk));
        if (!file.HashOk) return;
        if (!file.SigOk) ctx.Warn("The installer is not signed (" + file.SigDetail + "). It is still run because you chose it.");

        ctx.Step("Closing Voidstrap and installing.");
        foreach (var p in Process.GetProcessesByName("Voidstrap")) { try { p.Kill(); } catch { } finally { p.Dispose(); } }
        await ctx.RunVisibleAsync(file.Path, "/S /ALLUSERS", 10);
        for (var i = 0; i < 60 && VoidstrapExe() is null; i++) await Task.Delay(1000, ctx.Cancellation);
        try { File.Delete(file.Path); } catch { }
        var exe = VoidstrapExe();
        ctx.Add(new TweakResult("Voidstrap installer", "Voidstrap installed", exe ?? "Voidstrap.exe not found. Open the installer by hand if SmartScreen blocked it.", exe is not null));
    }

    private static async Task VoidstrapOpen(TaskContext ctx)
    {
        var exe = VoidstrapExe() ?? throw new InvalidOperationException("Voidstrap is not installed yet. Use Install Voidstrap first.");
        if (!StartApp(exe)) throw new InvalidOperationException("Voidstrap did not start.");
        ctx.Add(new TweakResult("Voidstrap", "Voidstrap opened", exe, true));
    }

    // ---------------------------------------------------------------- Grimoire

    private static string? GrimoireExe()
    {
        var known = Existing(
            Path.Combine(Paths.LocalAppData, "Programs", "Grimoire", "Grimoire.exe"),
            Path.Combine(Paths.ProgramFiles, "Grimoire", "Grimoire.exe"));
        if (known is not null) return known;
        return UninstallExe("Grimoire", "Grimoire.exe");
    }

    private static async Task GrimoireInstall(TaskContext ctx)
    {
        ctx.Step("Looking for an existing Grimoire.");
        var before = GrimoireExe();
        ctx.Log(before is not null ? "Found " + before + "." : "Not installed yet.");
        ctx.Step("Finding the newest stable release.");
        var releases = await GitHub.ReleasesAsync(GrimoireRepo, 10, ctx.Cancellation);
        GitHubRelease? release = null;
        GitHubAsset? asset = null;
        foreach (var rel in releases)
        {
            if (rel.Prerelease || rel.Draft) continue;
            asset = rel.Assets.FirstOrDefault(a => Regex.IsMatch(a.Name, @"^Grimoire-Setup-.+\.exe$", RegexOptions.IgnoreCase));
            if (asset is null) continue;
            release = rel;
            break;
        }
        if (release is null || asset is null)
            throw new InvalidOperationException("No Grimoire installer was found at github.com/" + GrimoireRepo + "/releases.");
        ctx.Log(asset.Name + " (" + release.Tag + ").");

        ctx.Step("Downloading.");
        var file = await AppUtil.DownloadChecked(asset, "the Grimoire installer", null, true, ctx);
        ctx.Add(new TweakResult("Grimoire installer", "Installer checksum", file.HashDetail, file.HashOk));
        if (!file.Ok) return;

        ctx.Step("Closing Grimoire and installing.");
        foreach (var p in Process.GetProcessesByName("Grimoire")) { try { p.Kill(); } catch { } finally { p.Dispose(); } }
        await ctx.RunVisibleAsync(file.Path, "/S /ALLUSERS", 10);
        for (var i = 0; i < 30 && GrimoireExe() is null; i++) await Task.Delay(1000, ctx.Cancellation);
        try { File.Delete(file.Path); } catch { }
        var exe = GrimoireExe();
        var detail = exe ?? "Grimoire.exe not found";
        if (exe is not null)
        {
            try
            {
                var version = FileVersionInfo.GetVersionInfo(exe).ProductVersion;
                if (!string.IsNullOrWhiteSpace(version)) detail += " (version " + version + ")";
            }
            catch { }
        }
        ctx.Add(new TweakResult("Grimoire installer", "Grimoire installed", detail, exe is not null));
    }
}
