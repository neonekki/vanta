# Vanta

**Flip model switcher and Windows tweaks** — a standalone native Windows app. Rebuilt from the old `AetherToolkit v3.bat` as a modern WinUI 3 application on .NET 10, dropping the .bat machinery and bloat.

[![GitHub release](https://img.shields.io/github/v/release/neonekki/vanta?include_prereleases)](https://github.com/neonekki/vanta/releases/latest)

---

## What it does

Vanta is a lightweight, data-driven utility with two pages:

### Flip page — fullscreen presentation-path switcher

Per-executable control of how fullscreen games present their frames. Every change is written per executable and can be restored.

| Mode | Value | Behavior |
|------|-------|----------|
| Legacy Flip | `0x211` | DWM composition is bypassed |
| Independent Flip | `0x11` | MPO on: Hardware Composed · MPO off: Hardware |
| Custom value | `1`–`FFFF` | Any hex value; undocumented bits, verify with PresentMon |

- Game scan from Steam/library paths
- Manual `.exe` add, search, select/apply/restore
- Disable fullscreen optimizations + High DPI override checkboxes
- Evidence notes and experimental warnings on risky modes

**System row on the Flip page:**

- **Multiplane overlay (MPO)** on/off toggle — writes/deletes `HKLM\SOFTWARE\Microsoft\Windows\Dwm\OverlayTestMode` (admin; restart Windows to take effect)
- **Set optimal FSE flags** — writes five GameDVR values that prefer true exclusive fullscreen over borderless flip:
  - `GameDVR_DSEBehavior = 2`
  - `GameDVR_DXGIHonorFSEWindowsCompatible = 0`
  - `GameDVR_FSEBehavior = 2`
  - `GameDVR_FSEBehaviorMode = 1`
  - `GameDVR_HonorUserFSEBehaviorMode = 1`
  - Includes per-group snapshot/restore

### Tweaks page — app and system tweaks

15 app cards and 7 system cards, each with install/apply/restore actions, filter chips, priority presets, and status pills.

**Apps:** Steam, Discord, Spotify, Thorium, mpv, MSI Afterburner + RTSS, NVIDIA Control Panel, Notepad++, Chocolatey, Equalizer APO, Peace, Spotifast, Tuck, Voidstrap, Grimoire.

**System tweaks:** OLED true-black theme, Cloudflare DNS with DoH, NVIDIA container services, Win32PrioritySeparation scheduler priority, HPET, Microsoft GS Wavetable Synth, heterogeneous scheduling.

### Settings

Native `ContentDialog` with System/Dark/Light theme toggle and data/log folder buttons. Mica Fluent visual style: Mica backdrop, translucent cards, Segoe UI Variable, blue accent, rounded corners, native WinUI controls and animations.

### Elevation

The UI runs unelevated. Only admin tasks elevate via `Vanta.exe --elevated-task <request>` with a UAC prompt.

---

## Download

Get the latest release from the [Releases page](https://github.com/neonekki/vanta/releases):

- `Vanta.zip` — self-contained publish folder (`win-x64`). Extract and run `Vanta.exe`; no .NET or Windows App SDK install required on the target machine.

---

## Build from source

Requires the .NET 10 SDK and the Windows 10 SDK (19041). The SDK is not expected to be on PATH.

```powershell
& 'C:\Users\neon\.dotnet\dotnet.exe' publish src\Vanta\Vanta.csproj -c Release -r win-x64 -p:Platform=x64 --self-contained true -p:WindowsAppSDKSelfContained=true -o dist\Vanta
```

Output lands in `dist\Vanta\` as a folder (not a single-file exe). Copy that folder to any Windows 10 machine and run `Vanta.exe`.

---

## Data & state

- App state (`Theme`, `Page`, window size/position, default priority) is stored in `%LOCALAPPDATA%\Vanta`
- Flip tracking and tweak snapshots live in `%LOCALAPPDATA%\Vanta\snapshots`
- Logs go to `%LOCALAPPDATA%\Vanta\logs`
- The old `%LOCALAPPDATA%\FlipSwitcher` state is intentionally **not** imported

---

## Caveats

- Flip flags are undocumented; evidence labels and experimental warnings stay in the UI
- Admin tasks (MPO, DNS, NVIDIA services, etc.) require a UAC prompt
- MPO and FSE changes require a Windows restart / game relaunch to take effect
- No automated test suite; tested manually

---

## Project structure

```
src/Vanta/          # Active WinUI 3 app
legacy-wpf/         # Prior WPF version, preserved for reference
scratch/WinUiTest/  # Early WinUI test project
dist/               # Build output (gitignored)
```

Built with WinUI 3, WindowsAppSDK 2.7.0, .NET 10.
