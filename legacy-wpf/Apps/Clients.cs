using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Vanta.Core;
using Vanta.Tweaks;

namespace Vanta.Apps;

public static class Clients
{
    private static readonly (string Scope, string Key, string Value, string Label)[] SteamSettings =
    {
        ("Broadcast", "Permissions", "0", "Broadcasting off"),
        ("Broadcast", "FirstTimeComplete", "1", "Broadcast setup prompt skipped"),
        ("system", "InGameOverlayRestoreBrowserTabs", "0", "Overlay browser tabs not restored"),
        ("system", "NetworkingAllowShareIP", "1", "Direct connections (share IP) allowed"),
        ("streaming_v2", "EnableStreaming", "0", "Remote Play off"),
        ("news", "NotifyAvailableGames", "0", "Game-available notifications off"),
        ("root", "LibraryDisableCommunityContent", "1", "Library community content hidden"),
        ("root", "ReadyToPlayIncludesStreaming", "0", "Ready to Play excludes streaming"),
        ("root", "SteamController_Enable_Chord", "0", "Guide button chord disabled"),
        ("root", "Controller_CheckGuideButton", "0", "Guide button check disabled"),
        ("root", "SteamController_PSSupport", "1", "PlayStation controller support on"),
        ("Accessibility", "ReduceMotion", "1", "Reduce motion on")
    };

    private static readonly (string Name, int Value, string Label)[] SteamRegistry =
    {
        ("SmoothScrollWebViews", 0, "Smooth scrolling in web views off"),
        ("StartupMode", 0, "Startup mode 0"),
        ("H264HWAccel", 0, "H.264 hardware decode off"),
        ("DPIScaling", 1, "DPI scaling on"),
        ("GPUAccelWebViews", 0, "GPU-accelerated web views off")
    };

    public static string SteamRoot()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam", false);
            if (key?.GetValue("SteamPath") is string path && !string.IsNullOrWhiteSpace(path))
                return path.Replace('/', '\\');
        }
        catch { }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam");
    }

    public static async Task SteamApply(TaskContext ctx)
    {
        ctx.Step("Closing Steam.");
        AppUtil.CloseProcesses(ctx.Log, "steam");
        var root = SteamRoot();
        var configs = new List<string>();
        try
        {
            var userdata = Path.Combine(root, "userdata");
            if (Directory.Exists(userdata))
                foreach (var dir in Directory.GetDirectories(userdata))
                {
                    var config = Path.Combine(dir, "config", "localconfig.vdf");
                    if (File.Exists(config)) configs.Add(config);
                }
        }
        catch (Exception ex) { ctx.Warn(ex.Message); }

        ctx.Step("Writing Steam user settings.");
        if (configs.Count == 0) ctx.Warn("No localconfig.vdf found. Start Steam once, then run this again.");
        foreach (var path in configs)
        {
            try
            {
                var tree = Vdf.Parse(AppUtil.ReadText(path));
                if (!tree.Name.Equals("UserLocalConfigStore", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Add(new TweakResult("Steam user settings", Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(path))!), "unexpected root key " + tree.Name, false));
                    continue;
                }
                foreach (var setting in SteamSettings)
                {
                    var node = setting.Scope.Equals("root", StringComparison.OrdinalIgnoreCase) ? tree : tree.Ensure(setting.Scope);
                    node.Set(setting.Key, setting.Value);
                }
                AppUtil.BackupCopy(path);
                var tmp = path + ".tmp";
                File.WriteAllText(tmp, Vdf.Write(tree), new UTF8Encoding(false));
                File.Move(tmp, path, true);

                var check = Vdf.Parse(AppUtil.ReadText(path));
                var account = Regex.Match(path, @"userdata[\\/](\d+)[\\/]") is { Success: true } m ? m.Groups[1].Value : path;
                foreach (var setting in SteamSettings)
                {
                    var node = setting.Scope.Equals("root", StringComparison.OrdinalIgnoreCase) ? check : check.Node(setting.Scope);
                    var actual = node?.Value(setting.Key);
                    ctx.Add(new TweakResult("Steam account " + account, setting.Label, setting.Key + " = " + setting.Value, actual == setting.Value));
                }
            }
            catch (Exception ex)
            {
                ctx.Add(new TweakResult("Steam user settings", path, ex.Message, false));
            }
        }

        ctx.Step("Writing Steam registry values.");
        foreach (var (name, value, label) in SteamRegistry)
        {
            try
            {
                RegistryUtil.Write(new RegValue("HKCU", @"Software\Valve\Steam", name, RegKind.DWord, value, label));
                var state = RegistryUtil.Read("HKCU", @"Software\Valve\Steam", name);
                ctx.Add(new TweakResult("Steam registry", label, name + " = " + value, state.Exists && state.Data == value.ToString()));
            }
            catch (Exception ex) { ctx.Add(new TweakResult("Steam registry", label, ex.Message, false)); }
        }
        if (configs.Count > 0) ctx.Log("Backups were saved next to each localconfig.vdf as .bak.");
    }

    public static async Task SpotifyApply(TaskContext ctx)
    {
        ctx.Step("Closing Spotify.");
        AppUtil.CloseProcesses(ctx.Log, "spotify");

        var roots = new List<string>();
        var roaming = Path.Combine(Paths.RoamingAppData, "Spotify");
        if (Directory.Exists(roaming)) roots.Add(roaming);
        try
        {
            var packages = Path.Combine(Paths.LocalAppData, "Packages");
            if (Directory.Exists(packages))
                foreach (var dir in Directory.GetDirectories(packages, "SpotifyAB.SpotifyMusic_*"))
                {
                    var root = Path.Combine(dir, "LocalState", "Spotify");
                    if (Directory.Exists(root)) roots.Add(root);
                }
        }
        catch { }

        var global = new (string Key, string Value, string Label)[]
        {
            ("app.autostart-configured", "true", "Autostart marked as configured"),
            ("app.autostart-mode", "\"off\"", "Do not launch with Windows"),
            ("network.proxy.mode", "1", "Proxy: no proxy"),
            ("ui.hardware_acceleration", "false", "Hardware acceleration off")
        };
        var user = new (string Key, string Value, string Label)[]
        {
            ("ui.hide_hpto", "true", "Home page takeover hidden"),
            ("audio.normalize_v2", "false", "Volume normalization off"),
            ("ui.minimize_to_tray", "false", "Minimize to tray off")
        };

        var targets = new List<(string Section, string Path, (string Key, string Value, string Label)[] Prefs)>();
        foreach (var root in roots)
        {
            targets.Add(("Spotify (global)", Path.Combine(root, "prefs"), global));
            try
            {
                var users = Path.Combine(root, "Users");
                if (!Directory.Exists(users)) continue;
                foreach (var u in Directory.GetDirectories(users))
                {
                    var prefs = Path.Combine(u, "prefs");
                    if (File.Exists(prefs)) targets.Add(("Spotify account " + Path.GetFileName(u), prefs, user));
                }
            }
            catch { }
        }

        ctx.Step("Writing Spotify preferences.");
        if (targets.Count == 0) ctx.Warn("Spotify was not found. Open it once, then run this again.");
        foreach (var target in targets)
        {
            try
            {
                AppUtil.SetPrefs(target.Path, target.Prefs.Select(p => new KeyValuePair<string, string>(p.Key, p.Value)));
                foreach (var pref in target.Prefs)
                {
                    var actual = AppUtil.GetPref(target.Path, pref.Key);
                    ctx.Add(new TweakResult(target.Section, pref.Label, pref.Key + " = " + pref.Value, actual == pref.Value));
                }
            }
            catch (Exception ex) { ctx.Add(new TweakResult(target.Section, "prefs", ex.Message, false)); }
        }
        if (targets.Count > 0) ctx.Log("Each prefs file was copied to prefs.bak first.");
    }

    private static IEnumerable<string> DiscordSettingsFiles()
    {
        foreach (var name in new[] { "discord", "discordptb", "discordcanary" })
        {
            var file = Path.Combine(Paths.RoamingAppData, name, "settings.json");
            if (File.Exists(file)) yield return file;
        }
    }

    public static async Task DiscordApply(TaskContext ctx)
    {
        ctx.Step("Closing Discord.");
        AppUtil.CloseProcesses(ctx.Log, "Discord");
        var files = DiscordSettingsFiles().ToList();
        ctx.Step("Writing Discord settings.");
        if (files.Count == 0) ctx.Warn("No Discord settings.json found. Start Discord once first.");
        foreach (var file in files)
        {
            try
            {
                var root = AppUtil.ReadJson(file) as JsonObject
                    ?? throw new InvalidDataException("settings.json is not a JSON object.");
                root["enableHardwareAcceleration"] = false;
                AppUtil.BackupCopy(file);
                AppUtil.WriteJson(file, root);
                var check = AppUtil.ReadJson(file) as JsonObject;
                var actual = check?["enableHardwareAcceleration"]?.GetValue<bool>();
                ctx.Add(new TweakResult("Discord (" + Path.GetFileName(Path.GetDirectoryName(file)) + ")", "Hardware acceleration off", "enableHardwareAcceleration = false", actual == false));
            }
            catch (Exception ex) { ctx.Add(new TweakResult("Discord", file, ex.Message, false)); }
        }
    }

    private static string? DiscordResources()
    {
        var root = Path.Combine(Paths.LocalAppData, "Discord");
        try
        {
            if (!Directory.Exists(root)) return null;
            var dirs = Directory.GetDirectories(root, "app-*")
                .Select(d => (Dir: d, Version: Version.TryParse(Path.GetFileName(d)[4..], out var v) ? v : new Version(0, 0)))
                .OrderByDescending(x => x.Version);
            foreach (var dir in dirs)
            {
                var res = Path.Combine(dir.Dir, "resources");
                if (Directory.Exists(res)) return res;
            }
        }
        catch { }
        return null;
    }

    private static string? DiscordAsar(string resources)
    {
        foreach (var name in new[] { "_app.asar", "app.orig.asar", "app.asar" })
        {
            var path = Path.Combine(resources, name);
            if (File.Exists(path)) return path;
        }
        return null;
    }

    private static bool IsOpenAsar(string path)
    {
        try { return new FileInfo(path).Length is > 0 and < 1024 * 1024; } catch { return false; }
    }

    public static async Task OpenAsar(TaskContext ctx)
    {
        ctx.Step("Closing Discord.");
        AppUtil.CloseProcesses(ctx.Log, "Discord");
        var res = DiscordResources();
        if (res is null)
        {
            ctx.Add(new TweakResult("OpenAsar", "Discord installation found", "no app-* folder under Discord", false));
            return;
        }

        var dst = AppUtil.TempFile("openasar-app.asar");
        ctx.Step("Downloading OpenAsar.");
        await Downloader.DownloadAsync("https://github.com/GooseMod/OpenAsar/releases/download/nightly/app.asar", dst, ctx.Log, ctx.Cancellation);
        ctx.Log("Downloaded " + (new FileInfo(dst).Length / 1024) + " KB.");

        ctx.Step("Installing OpenAsar.");
        var target = DiscordAsar(res);
        if (target is null)
        {
            ctx.Add(new TweakResult("OpenAsar", "OpenAsar installed", "no app.asar found", false));
            return;
        }
        if (new FileInfo(target).Length > 1024 * 1024) File.Copy(target, target + ".backup", true);
        File.Copy(dst, target, true);
        try { File.Delete(dst); } catch { }

        ctx.Add(new TweakResult("OpenAsar", "OpenAsar in place (small asar)", target + " (" + (new FileInfo(target).Length / 1024) + " KB)", IsOpenAsar(target)));
        ctx.Add(new TweakResult("OpenAsar", "Original Discord asar backed up", target + ".backup", File.Exists(target + ".backup")));
    }

    public static async Task Equicord(TaskContext ctx)
    {
        ctx.Step("Closing Discord.");
        AppUtil.CloseProcesses(ctx.Log, "Discord");

        ctx.Step("Downloading Equilotl CLI.");
        var release = await GitHub.LatestAsync("Equicord/Equilotl", ctx.Cancellation);
        var asset = release?.Assets.FirstOrDefault(a => a.Name.Contains("Cli", StringComparison.OrdinalIgnoreCase) && a.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));
        if (asset is null)
        {
            ctx.Add(new TweakResult("Equicord", "Equilotl downloaded", "no Windows CLI .exe in the latest release", false));
            return;
        }
        var tool = AppUtil.TempFile("EquilotlCli.exe");
        await Downloader.DownloadAsync(asset.Url, tool, ctx.Log, ctx.Cancellation);
        ctx.Log("Downloaded " + asset.Name + " (" + release!.Tag + ").");
        ctx.Add(new TweakResult("Equicord", "Equilotl downloaded", release.Tag + ", " + asset.Name, true));

        var res = DiscordResources();
        var appAsar = res is null ? null : Path.Combine(res, "app.asar");
        var swapped = false;
        var aside = AppUtil.TempFile("openasar-keep.asar");
        if (res is not null && appAsar is not null && File.Exists(appAsar) && IsOpenAsar(appAsar)
            && !File.Exists(Path.Combine(res, "_app.asar")) && !File.Exists(Path.Combine(res, "app.orig.asar")))
        {
            var backup = appAsar + ".backup";
            if (File.Exists(backup) && new FileInfo(backup).Length > 1024 * 1024)
            {
                File.Copy(appAsar, aside, true);
                File.Copy(backup, appAsar, true);
                swapped = true;
                ctx.Log("OpenAsar set aside so Equilotl can inject.");
            }
            else ctx.Warn("OpenAsar is installed but its original backup is missing. Equilotl may fail.");
        }

        ctx.Step("Injecting Equicord.");
        var code = await ProcessRunner.RunAsync(tool, new[] { "-install", "-branch", "stable" }, ctx.Log, ctx.Cancellation);
        try { File.Delete(tool); } catch { }
        ctx.Add(new TweakResult("Equicord", "Equilotl finished without error", "exit code " + code, code == 0));

        if (swapped)
        {
            res = DiscordResources();
            var inner = res is null ? null : DiscordAsar(res);
            var patched = res is not null && (File.Exists(Path.Combine(res, "_app.asar")) || File.Exists(Path.Combine(res, "app.orig.asar")));
            if (inner is not null && File.Exists(aside))
            {
                if (new FileInfo(inner).Length > 1024 * 1024) File.Copy(inner, inner + ".backup", true);
                File.Copy(aside, inner, true);
                ctx.Log(patched ? "OpenAsar re-applied under Equicord." : "Equicord did not inject; OpenAsar was put back.");
            }
            try { File.Delete(aside); } catch { }
        }

        res = DiscordResources();
        var renamed = res is not null && (File.Exists(Path.Combine(res, "_app.asar")) || File.Exists(Path.Combine(res, "app.orig.asar")));
        ctx.Add(new TweakResult("Equicord", "Discord asar patched (original kept)", res ?? "Discord not found", renamed));
    }

    private static string? SpotifastExe() => AppUtil.Existing(
        Path.Combine(Paths.LocalAppData, "Programs", "Spotifast", "spotifast.exe"),
        Path.Combine(Paths.ProgramFiles, "Spotifast", "spotifast.exe"));

    private const string SpotifastTheme = """
{
  "base": "dark",
  "colors": {
    "window": "#000000",
    "panel": "#000000",
    "surface": "#0a0a0a",
    "surface_hover": "#141414",
    "surface_active": "#1c1c1c",
    "outline": "#1a1a1a",
    "text": "#ffffff",
    "secondary": "#a0a0a0",
    "dim": "#5c5c5c",
    "accent": "#ffffff",
    "accent_hover": "#ffffff",
    "on_accent": "#000000",
    "danger": "#ff453a",
    "warning": "#ffb020"
  }
}
""";

    public static async Task SpotifastThemeApply(TaskContext ctx)
    {
        ctx.Step("Closing Spotifast.");
        AppUtil.CloseProcesses(ctx.Log, "spotifast");
        var config = Path.Combine(Paths.RoamingAppData, "paolino", "spotifast", "config");
        var themes = Path.Combine(config, "themes");
        var settings = Path.Combine(config, "settings.json");
        var themePath = Path.Combine(themes, "OLED.json");

        ctx.Step("Writing the OLED palette.");
        Directory.CreateDirectory(themes);
        AppUtil.WriteTextNoBom(themePath, SpotifastTheme.Trim() + "\r\n");
        ctx.Add(new TweakResult("Spotifast OLED theme", "OLED palette written", themePath, File.Exists(themePath)));

        ctx.Step("Selecting the palette in Spotifast.");
        var selected = false;
        if (!File.Exists(settings))
        {
            ctx.Warn("settings.json not found. Open Spotifast once, then run this again.");
        }
        else
        {
            try
            {
                var root = AppUtil.ReadJson(settings) as JsonObject ?? throw new InvalidDataException("settings.json is not a JSON object.");
                File.Copy(settings, settings + ".neo.bak", true);
                var palette = new JsonObject
                {
                    ["dark"] = true,
                    ["window"] = new JsonArray(0, 0, 0, 255),
                    ["panel"] = new JsonArray(0, 0, 0, 255),
                    ["surface"] = new JsonArray(10, 10, 10, 255),
                    ["surface_hover"] = new JsonArray(20, 20, 20, 255),
                    ["surface_active"] = new JsonArray(28, 28, 28, 255),
                    ["outline"] = new JsonArray(26, 26, 26, 255),
                    ["text"] = new JsonArray(255, 255, 255, 255),
                    ["secondary"] = new JsonArray(160, 160, 160, 255),
                    ["dim"] = new JsonArray(92, 92, 92, 255),
                    ["accent"] = new JsonArray(255, 255, 255, 255),
                    ["accent_hover"] = new JsonArray(255, 255, 255, 255),
                    ["on_accent"] = new JsonArray(0, 0, 0, 255),
                    ["danger"] = new JsonArray(255, 69, 58, 255),
                    ["warning"] = new JsonArray(255, 176, 32, 255),
                    ["overlay"] = new JsonArray(20, 20, 20, 255),
                    ["shadow"] = new JsonArray(0, 0, 0, 140),
                    ["tint"] = new JsonArray(0, 0, 0, 0)
                };
                root["theme"] = "dark";
                root["custom_theme"] = "OLED.json";
                root["custom_theme_cache"] = new JsonObject { ["filename"] = "OLED.json", ["palette"] = palette };
                root["custom_titlebar"] = true;
                AppUtil.WriteJson(settings, root);
                selected = true;
                ctx.Log("settings.json updated; the previous copy is settings.json.neo.bak.");
            }
            catch (Exception ex)
            {
                ctx.Add(new TweakResult("Spotifast OLED theme", "settings.json", ex.Message, false));
            }
        }

        var check = AppUtil.ReadJson(settings);
        var selectedOk = check?["custom_theme"]?.GetValue<string>() == "OLED.json";
        var titlebarOk = check?["custom_titlebar"]?.GetValue<bool>() == true;
        ctx.Add(new TweakResult("Spotifast OLED theme", "OLED selected in Spotifast", check is null ? "settings.json not found" : "custom_theme = " + check["custom_theme"], selectedOk));
        ctx.Add(new TweakResult("Spotifast OLED theme", "Spotifast own title bar on", check is null ? "settings.json not found" : "custom_titlebar = " + check["custom_titlebar"], titlebarOk));
        if (!selected && !selectedOk) ctx.Warn("The palette is in place; open Spotifast once and run the theme again to select it.");
    }

    public static async Task SpotifastOpen(TaskContext ctx)
    {
        var exe = SpotifastExe();
        if (exe is null)
        {
            ctx.Add(new TweakResult("Spotifast", "Spotifast opened", "not installed", false));
            return;
        }
        var settings = Path.Combine(Paths.RoamingAppData, "paolino", "spotifast", "config", "settings.json");
        var titleOk = false;
        if (File.Exists(settings))
        {
            try
            {
                var root = AppUtil.ReadJson(settings) as JsonObject ?? new JsonObject();
                if (root["custom_titlebar"]?.GetValue<bool>() != true)
                {
                    File.Copy(settings, settings + ".neo.bak", true);
                    root["custom_titlebar"] = true;
                    AppUtil.WriteJson(settings, root);
                }
                titleOk = true;
            }
            catch (Exception ex) { ctx.Warn("Own title bar: " + ex.Message); }
        }
        Win32.Open(exe);
        ctx.Add(new TweakResult("Spotifast", "Spotifast opened", exe, true));
        if (!titleOk) ctx.Warn("settings.json does not exist yet; the title bar is set after the first run.");
    }

    public static async Task SpotifastInstall(TaskContext ctx)
    {
        ctx.Step("Looking up the newest Spotifast release.");
        var release = await GitHub.LatestAsync("crmne/spotifast", ctx.Cancellation);
        if (release is null) throw new InvalidOperationException("GitHub returned no Spotifast release.");
        var asset = release.Assets.FirstOrDefault(a => Regex.IsMatch(a.Name, @"^spotifast-v.+-x86_64-pc-windows-msvc\.msi$", RegexOptions.IgnoreCase))
            ?? throw new InvalidOperationException("The release has no x64 Windows MSI.");
        ctx.Log(release.Tag + ", " + asset.Name);

        ctx.Step("Downloading and checking the installer.");
        var file = await AppUtil.DownloadChecked(asset, "the Spotifast installer", null, true, ctx);
        ctx.Add(new TweakResult("Spotifast installer", "Installer downloaded and checked", file.HashDetail, file.HashOk));
        if (!file.Ok) return;

        ctx.Step("Closing Spotifast.");
        AppUtil.CloseProcesses(ctx.Log, "spotifast");
        ctx.Step("Running the installer.");
        var code = await ProcessRunner.RunAsync("msiexec.exe", new[] { "/i", file.Path, "/qn", "/norestart" }, ctx.Log, ctx.Cancellation);
        ctx.Log("Installer finished (exit code " + code + ").");
        try { File.Delete(file.Path); } catch { }
        var exe = SpotifastExe();
        ctx.Add(new TweakResult("Spotifast installer", "Spotifast installed", exe ?? "spotifast.exe not found", (code is 0 or 1641 or 3010) && exe is not null));
    }

    public static async Task SteamInstall(TaskContext ctx)
    {
        ctx.Step("Downloading the Steam installer.");
        var dst = AppUtil.TempFile("SteamSetup.exe");
        if (!await DownloadFirst(ctx, new[]
        {
            "https://cdn.fastly.steamstatic.com/client/installer/SteamSetup.exe",
            "https://steamcdn-a.akamaihd.net/client/installer/SteamSetup.exe"
        }, dst, 1024 * 1024)) throw new InvalidOperationException("Could not download the Steam installer.");
        ctx.Log("Downloaded " + (new FileInfo(dst).Length / 1048576.0).ToString("F1") + " MB.");

        ctx.Step("Checking the signature.");
        var sig = await Downloader.VerifySignatureAsync(dst, "Valve", ctx.Cancellation);
        ctx.Add(new TweakResult("Steam installer", "Installer is signed by Valve", sig.Detail, sig.Ok));
        if (!sig.Ok) { try { File.Delete(dst); } catch { } return; }

        ctx.Step("Closing Steam.");
        AppUtil.CloseProcesses(ctx.Log, "steam");
        ctx.Step("Running the installer (click through its window).");
        await ctx.RunVisibleAsync(dst, "", 15);
        var exe = Path.Combine(SteamRoot(), "steam.exe");
        for (var i = 0; i < 30 && !File.Exists(exe); i++)
        {
            await Task.Delay(2000, ctx.Cancellation);
            exe = Path.Combine(SteamRoot(), "steam.exe");
        }
        try { File.Delete(dst); } catch { }
        ctx.Add(new TweakResult("Steam installer", "Steam installed", File.Exists(exe) ? exe : "steam.exe not found", File.Exists(exe)));
    }

    public static async Task DiscordInstall(TaskContext ctx)
    {
        ctx.Step("Downloading the Discord installer.");
        var dst = AppUtil.TempFile("DiscordSetup.exe");
        if (!await DownloadFirst(ctx, new[]
        {
            "https://discord.com/api/downloads/distributions/app/installers/latest?channel=stable&platform=win&arch=x64",
            "https://discord.com/api/downloads/distributions/app/installers/latest?channel=stable&platform=win&arch=x64&format=exe"
        }, dst, 1024 * 1024)) throw new InvalidOperationException("Could not download the Discord installer.");
        ctx.Log("Downloaded " + (new FileInfo(dst).Length / 1048576.0).ToString("F1") + " MB.");

        ctx.Step("Checking the signature.");
        var sig = await Downloader.VerifySignatureAsync(dst, "Discord", ctx.Cancellation);
        ctx.Add(new TweakResult("Discord installer", "Installer is signed by Discord", sig.Detail, sig.Ok));
        if (!sig.Ok) { try { File.Delete(dst); } catch { } return; }

        ctx.Step("Closing Discord.");
        AppUtil.CloseProcesses(ctx.Log, "Discord");
        ctx.Step("Running the installer.");
        await ctx.RunVisibleAsync(dst, "", 10);
        var update = Path.Combine(Paths.LocalAppData, "Discord", "Update.exe");
        var apps = 0;
        for (var i = 0; i < 45 && (!File.Exists(update) || apps == 0); i++)
        {
            await Task.Delay(2000, ctx.Cancellation);
            try { apps = Directory.Exists(Path.Combine(Paths.LocalAppData, "Discord")) ? Directory.GetDirectories(Path.Combine(Paths.LocalAppData, "Discord"), "app-*").Length : 0; } catch { }
        }
        try { File.Delete(dst); } catch { }
        ctx.Add(new TweakResult("Discord installer", "Discord installed", File.Exists(update) ? update : "Update.exe not found", File.Exists(update)));
        ctx.Add(new TweakResult("Discord installer", "Discord app files present", apps > 0 ? apps + " app folder(s)" : "no app folder yet", apps > 0));
    }

    private static async Task<bool> DownloadFirst(TaskContext ctx, string[] urls, string dst, long minBytes)
    {
        try { File.Delete(dst); } catch { }
        foreach (var url in urls)
        {
            try
            {
                await Downloader.DownloadAsync(url, dst, ctx.Log, ctx.Cancellation);
                if (File.Exists(dst) && new FileInfo(dst).Length > minBytes) return true;
            }
            catch (Exception ex) { ctx.Warn("Download failed: " + ex.Message); }
        }
        return false;
    }
}
