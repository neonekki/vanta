namespace Vanta.Apps;

public sealed class CardAction
{
    public required string TaskId { get; init; }
    public required string Text { get; init; }
    public string Glyph { get; init; } = "\uE896";
    public bool Primary { get; init; }
}

public sealed class ToolCard
{
    public required string Title { get; init; }
    public required string Kind { get; init; }
    public required string Tagline { get; init; }
    public required string Description { get; init; }
    public string Glyph { get; init; } = "\uE8B7";
    public List<string> Chips { get; init; } = new();
    public List<CardAction> Actions { get; init; } = new();
    public bool IsSystem { get; init; }
    public bool IsPriority { get; init; }
}

public static class CardCatalog
{
    public static readonly List<ToolCard> Apps = new()
    {
        new ToolCard
        {
            Title = "Steam", Kind = "Game client", Glyph = "\uE7FC",
            Tagline = "Steam store and game launcher.",
            Chips = new() { "Official installer", "Client preferences", "Backup first" },
            Description = "Installed from Valve's signed setup. Apply settings closes Steam, backs up the affected files and writes client options for each account and the Steam registry key: broadcast and Remote Play prompts off, reduced motion, PlayStation controller support, and web view and DPI fixes.",
            Actions = new()
            {
                new CardAction { TaskId = "steam_install", Text = "Install Steam" },
                new CardAction { TaskId = "steam", Text = "Apply settings", Glyph = "\uE713", Primary = true }
            }
        },
        new ToolCard
        {
            Title = "Discord", Kind = "Chat client", Glyph = "\uE8BD",
            Tagline = "Text, voice and video chat client.",
            Chips = new() { "OpenAsar", "Equicord", "Client preference" },
            Description = "Discord's desktop client, installed from the official signed build. OpenAsar replaces app.asar with an alternative build. Equicord installs client modifications through Equilotl. Apply settings disables hardware acceleration. Discord updates replace client mods, so run them again after an update. Client mods are not permitted by Discord's terms of service.",
            Actions = new()
            {
                new CardAction { TaskId = "discord_install", Text = "Install Discord" },
                new CardAction { TaskId = "openasar", Text = "OpenAsar", Glyph = "\uE7B8" },
                new CardAction { TaskId = "equicord", Text = "Equicord", Glyph = "\uE7B8" },
                new CardAction { TaskId = "discord", Text = "Apply settings", Glyph = "\uE713", Primary = true }
            }
        },
        new ToolCard
        {
            Title = "Spotify", Kind = "Music client", Glyph = "\uE8D6",
            Tagline = "Music and podcast client.",
            Chips = new() { "Startup behaviour", "Hardware acceleration", "Backup first" },
            Description = "The Spotify desktop client. Apply settings closes Spotify, prevents it from starting with Windows, disables hardware acceleration and volume normalisation, hides the home takeover, and makes the close button exit instead of minimising to the tray. Each prefs file is copied to .bak first.",
            Actions = new()
            {
                new CardAction { TaskId = "spotify", Text = "Apply settings", Glyph = "\uE713", Primary = true }
            }
        },
        new ToolCard
        {
            Title = "Thorium", Kind = "Web browser", Glyph = "\uE774",
            Tagline = "Chromium-based browser distributed by gz83.",
            Chips = new() { "AVX2 build", "Performance flags", "OLED Black theme" },
            Description = "Install downloads the current Windows release and selects the AVX2 build when the processor supports it. Apply settings enables dark mode, hides tab outlines, removes the custom tab icons, disables Chrome Labs, enables parallel downloads, GPU rasterization, zero-copy and the GPU blocklist override, turns on Memory Saver and background tab freezing, stops background apps, and adds --process-per-site to the Thorium shortcuts. The OLED theme writes a pure black unpacked theme and opens the extensions page.",
            Actions = new()
            {
                new CardAction { TaskId = "thorium", Text = "Install / update" },
                new CardAction { TaskId = "thorium_flags", Text = "Apply settings", Glyph = "\uE713", Primary = true },
                new CardAction { TaskId = "thorium_theme", Text = "OLED theme", Glyph = "\uE790" }
            }
        },
        new ToolCard
        {
            Title = "mpv", Kind = "Video player", Glyph = "\uE714",
            Tagline = "Video player based on FFmpeg.",
            Chips = new() { "uosc interface", "Timeline previews", "Marked config blocks" },
            Description = "Install tries winget first, then a portable GitHub build, then Chocolatey. The uosc interface adds a neutral black and white control bar and thumbfast adds timeline previews. Apply settings writes playback, subtitle and screenshot defaults into marked blocks. Restore removes only the blocks and skin files Vanta added.",
            Actions = new()
            {
                new CardAction { TaskId = "mpv_install", Text = "Install mpv" },
                new CardAction { TaskId = "mpv_skin", Text = "Add uosc interface", Glyph = "\uE790" },
                new CardAction { TaskId = "mpv_tweaks", Text = "Apply settings", Glyph = "\uE713", Primary = true },
                new CardAction { TaskId = "mpv_restore", Text = "Restore", Glyph = "\uE777" }
            }
        },
        new ToolCard
        {
            Title = "MSI Afterburner + RivaTuner", Kind = "GPU tools", Glyph = "\uE9D9",
            Tagline = "GPU monitoring, fan control and on-screen display.",
            Chips = new() { "Afterburner profile", "RTSS overlay", "Restore" },
            Description = "MSI Afterburner provides GPU clock, fan and monitoring controls; RivaTuner Statistics Server provides the on-screen display. Install uses winget for both. Apply settings closes both applications and writes the tuned profile, RTSS global profile, overlay layout and fr33thy overlay. Existing files are backed up first; Restore puts the newest copies back.",
            Actions = new()
            {
                new CardAction { TaskId = "ab_install", Text = "Install both" },
                new CardAction { TaskId = "ab_settings", Text = "Apply settings", Glyph = "\uE713", Primary = true },
                new CardAction { TaskId = "ab_restore", Text = "Restore", Glyph = "\uE777" }
            }
        },
        new ToolCard
        {
            Title = "NVIDIA Control Panel", Kind = "Graphics settings", Glyph = "\uE7F4",
            Tagline = "NVIDIA display settings.",
            Chips = new() { "Store package", "All users", "Driver settings" },
            Description = "Recent NVIDIA drivers no longer include the Control Panel. Install downloads the current package from the Microsoft Store delivery service, registers it for this account and provisions it for other accounts, so it remains after driver updates. The NVIDIA driver and container services must be running for it to open.",
            Actions = new()
            {
                new CardAction { TaskId = "nvcp_install", Text = "Install Control Panel", Primary = true },
                new CardAction { TaskId = "nvcp_open", Text = "Open", Glyph = "\uE8E5" }
            }
        },
        new ToolCard
        {
            Title = "Notepad++", Kind = "Text editor", Glyph = "\uE70F",
            Tagline = "Text and source code editor.",
            Chips = new() { "Dark mode", "File associations", "Restore" },
            Description = "Install uses winget, then the official GitHub release with checksum and signature checks, then Chocolatey. Apply settings closes Notepad++ normally, enables dark mode with the DarkModeDefault theme, and associates common text and source files with it. Default apps opens the page where each association can be confirmed.",
            Actions = new()
            {
                new CardAction { TaskId = "npp_install", Text = "Install Notepad++" },
                new CardAction { TaskId = "npp", Text = "Apply settings", Glyph = "\uE713", Primary = true },
                new CardAction { TaskId = "npp_defaults", Text = "Default apps", Glyph = "\uE8A7" },
                new CardAction { TaskId = "npp_restore", Text = "Restore", Glyph = "\uE777" }
            }
        },
        new ToolCard
        {
            Title = "Chocolatey", Kind = "Package manager", Glyph = "\uE7B8",
            Tagline = "Package manager used when winget is unavailable.",
            Chips = new() { "System-wide", "Upgrade in place", "Install fallback" },
            Description = "The package manager used as a fallback for application installs. Installing it system-wide lets the other installers use Chocolatey when winget cannot finish. Running it again upgrades the existing installation in place.",
            Actions = new()
            {
                new CardAction { TaskId = "choco_install", Text = "Install Chocolatey", Primary = true }
            }
        },
        new ToolCard
        {
            Title = "Equalizer APO", Kind = "Audio processor", Glyph = "\uE9E9",
            Tagline = "System-wide audio equalizer.",
            Chips = new() { "Parametric EQ", "SourceForge", "Restart required" },
            Description = "A parametric equalizer that processes audio in the Windows audio pipeline. The installer is obtained from the official SourceForge project. In the Configurator, select the playback devices to process, then restart Windows. Peace requires this package.",
            Actions = new()
            {
                new CardAction { TaskId = "eapo_install", Text = "Install Equalizer APO", Primary = true }
            }
        },
        new ToolCard
        {
            Title = "Peace", Kind = "EQ interface", Glyph = "\uE9E9",
            Tagline = "Graphical interface for Equalizer APO.",
            Chips = new() { "31 bands", "AutoEQ", "Presets" },
            Description = "A graphical interface for Equalizer APO with 31 bands per channel, AutoEQ headphone profiles, effects and hotkeys. Install after Equalizer APO and a restart. Import presets copies the Fifine K688 and ATK N9 Pro profiles into the APO config folder; an existing file with the same name is backed up first.",
            Actions = new()
            {
                new CardAction { TaskId = "peace_install", Text = "Install Peace" },
                new CardAction { TaskId = "peace_presets", Text = "Import presets", Glyph = "\uE8B5", Primary = true }
            }
        },
        new ToolCard
        {
            Title = "Spotifast", Kind = "Music client", Glyph = "\uE8D6",
            Tagline = "Native Spotify client by paolino.",
            Chips = new() { "Native client", "OLED theme", "Own title bar" },
            Description = "A native Spotify client by paolino. Install downloads the newest Windows MSI from the official GitHub release, checks the SHA-256 GitHub lists and installs it silently for your user. The OLED theme writes a true black palette, selects it in settings.json and switches Spotifast to its own title bar. Open Spotifast once before applying the theme so its settings file exists.",
            Actions = new()
            {
                new CardAction { TaskId = "spotifast_install", Text = "Install / update" },
                new CardAction { TaskId = "spotifast_theme", Text = "OLED theme", Glyph = "\uE790", Primary = true },
                new CardAction { TaskId = "spotifast_open", Text = "Open", Glyph = "\uE8E5" }
            }
        },
        new ToolCard
        {
            Title = "Tuck", Kind = "Video editor", Glyph = "\uE8B3",
            Tagline = "Video trimming, compression and upscaling tool.",
            Chips = new() { "Official setup", "SHA-256 checked", "FFmpeg included" },
            Description = "A video editor for trimming, compressing and upscaling clips. It includes FFmpeg. Install downloads the current Windows setup from the GitHub release, verifies the published SHA-256 and runs the setup without prompts. The setup is not code-signed, which is why the hash is verified first.",
            Actions = new()
            {
                new CardAction { TaskId = "tuck_install", Text = "Install latest release", Primary = true },
                new CardAction { TaskId = "tuck_open", Text = "Open", Glyph = "\uE8E5" },
                new CardAction { TaskId = "tuck_page", Text = "Releases page", Glyph = "\uE8A7" }
            }
        },
        new ToolCard
        {
            Title = "Voidstrap", Kind = "Roblox bootstrapper", Glyph = "\uE7FC",
            Tagline = "Roblox bootstrapper.",
            Chips = new() { "FPS limit", "FastFlags", "Themes" },
            Description = "A Roblox bootstrapper and launcher with an FPS limit control, graphics and FastFlag options, themes and a server browser. Install downloads the current Voidstrap.exe from GitHub and runs the setup without prompts. Roblox is installed from within Voidstrap.",
            Actions = new()
            {
                new CardAction { TaskId = "voidstrap_install", Text = "Install Voidstrap", Primary = true },
                new CardAction { TaskId = "voidstrap_open", Text = "Open", Glyph = "\uE8E5" }
            }
        },
        new ToolCard
        {
            Title = "Grimoire", Kind = "Mod manager", Glyph = "\uE82D",
            Tagline = "Mod manager for Deadlock.",
            Chips = new() { "GameBanana", "Hero skins", "Steam" },
            Description = "A mod manager and launcher for Deadlock. It browses GameBanana, enables and orders mods, reports conflicts, organizes hero skins, edits the crosshair and autoexec settings, and starts the game with or without mods. Install uses the current signed stable setup from GitHub. Deadlock must be installed through Steam.",
            Actions = new()
            {
                new CardAction { TaskId = "grimoire_install", Text = "Install Grimoire", Primary = true }
            }
        }
    };

    public static readonly List<ToolCard> System = new()
    {
        new ToolCard
        {
            Title = "True black (OLED) theme", Kind = "Appearance", Glyph = "\uE793", IsSystem = true,
            Tagline = "Deep black chrome with one blue accent.",
            Chips = new() { "Dark apps", "Black accents", "Snapshotted" },
            Description = "Turns on dark apps and Windows, removes transparency and blur, and sets the accent, title bar and selection colors to black with blue highlights. The previous values are saved, so Restore brings the old palette back. Sign out and in to see all of it.",
            Actions = new()
            {
                new CardAction { TaskId = "oled", Text = "Enable", Primary = true },
                new CardAction { TaskId = "oled_restore", Text = "Restore", Glyph = "\uE777" }
            }
        },
        new ToolCard
        {
            Title = "Cloudflare DNS", Kind = "Network", Glyph = "\uE968", IsSystem = true,
            Tagline = "1.1.1.1 with DNS over HTTPS.",
            Chips = new() { "IPv4 + IPv6", "DoH", "Admin" },
            Description = "Points every active network adapter at Cloudflare's resolver for IPv4 and IPv6 and registers DNS over HTTPS, then flushes the cache. Reset returns both stacks to automatic (DHCP). Requires administrator rights.",
            Actions = new()
            {
                new CardAction { TaskId = "dns_cf", Text = "Enable", Primary = true },
                new CardAction { TaskId = "dns_reset", Text = "Reset", Glyph = "\uE777" }
            }
        },
        new ToolCard
        {
            Title = "NVIDIA container services", Kind = "Services", Glyph = "\uE7F4", IsSystem = true,
            Tagline = "Display container and telemetry services.",
            Chips = new() { "NVDisplay", "Telemetry", "Admin" },
            Description = "Stops and disables NVDisplay.ContainerLocalSystem and NvTelemetryContainer, or sets them back to Automatic and starts them. The NVIDIA Control Panel will not open while the display container service is disabled.",
            Actions = new()
            {
                new CardAction { TaskId = "nv_on", Text = "Enable", Primary = true },
                new CardAction { TaskId = "nv_off", Text = "Disable", Glyph = "\uE7E8" }
            }
        },
        new ToolCard
        {
            Title = "Scheduler priority", Kind = "CPU", Glyph = "\uE9D2", IsSystem = true, IsPriority = true,
            Tagline = "Win32PrioritySeparation value.",
            Chips = new() { "Presets", "Custom value", "Admin" },
            Description = "Changes how Windows splits CPU time between the foreground program and background work. Pick a preset or type any value from 0 to 63. The previous value is saved; Restore puts it back. Restart Windows for the change to apply everywhere.",
            Actions = new()
            {
                new CardAction { TaskId = "prio_set", Text = "Apply", Primary = true },
                new CardAction { TaskId = "prio_restore", Text = "Restore", Glyph = "\uE777" }
            }
        },
        new ToolCard
        {
            Title = "High precision event timer", Kind = "Device", Glyph = "\uE916", IsSystem = true,
            Tagline = "The HPET device in Device Manager.",
            Chips = new() { "Device Manager", "Restart", "Admin" },
            Description = "Disables or enables the ACPI high precision event timer device node. Some systems report lower latency with it off; others behave better with it on. Restart Windows after changing it.",
            Actions = new()
            {
                new CardAction { TaskId = "hpet_on", Text = "Enable", Primary = true },
                new CardAction { TaskId = "hpet_off", Text = "Disable", Glyph = "\uE7E8" }
            }
        },
        new ToolCard
        {
            Title = "GS Wavetable Synth", Kind = "Audio device", Glyph = "\uE8D6", IsSystem = true,
            Tagline = "The built-in Microsoft MIDI synth.",
            Chips = new() { "Device Manager", "MIDI", "Admin" },
            Description = "Disables the Microsoft GS Wavetable Synth device the same way Device Manager does, so Windows does not reinstall it, or enables it again. On Windows versions where the synth is only a MIDI port and not a device, there is nothing to change and the task says so.",
            Actions = new()
            {
                new CardAction { TaskId = "gs_synth_on", Text = "Enable", Primary = true },
                new CardAction { TaskId = "gs_synth_off", Text = "Disable", Glyph = "\uE7E8" }
            }
        },
        new ToolCard
        {
            Title = "Heterogeneous scheduling", Kind = "Power plan", Glyph = "\uE945", IsSystem = true,
            Tagline = "All processors for both thread policies.",
            Chips = new() { "Power plan", "Plugged in + battery", "Admin" },
            Description = "Sets the active power plan's heterogeneous thread scheduling policy and short running thread policy to 0 (All processors) for both plugged in and battery. The previous values are saved for Restore. Requires administrator rights.",
            Actions = new()
            {
                new CardAction { TaskId = "hetero", Text = "Enable", Primary = true },
                new CardAction { TaskId = "hetero_restore", Text = "Restore", Glyph = "\uE777" }
            }
        }
    };
}
