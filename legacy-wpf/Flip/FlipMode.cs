namespace Vanta.Flip;

public sealed class FlipMode
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public int? Flags { get; init; }
    public required string Reports { get; init; }
    public required string Evidence { get; init; }
    public required string Note { get; init; }
    public required string About { get; init; }
    public bool Fso { get; init; }
    public bool Risky { get; init; }
    public string Hex => Flags is null ? "" : "0x" + Flags.Value.ToString("X");
    public string ShortName => Name.Replace("Legacy Flip, minimal flag", "Legacy minimal").Replace("Custom value", "Custom");
}

public static class FlipModes
{
    public static readonly List<FlipMode> All = new()
    {
        new FlipMode
        {
            Id = "legacy", Name = "Legacy Flip", Flags = 0x211,
            Reports = "Hardware: Legacy Flip", Evidence = "Observed with PresentMon",
            Note = "DWM composition is bypassed", Fso = true,
            About = "Writes the value associated with the legacy flip presentation path. The desktop compositor does not compose the game's frames in this mode. Overlays may not appear and Alt+Tab may take longer. Many Direct3D 12 games ignore this setting."
        },
        new FlipMode
        {
            Id = "indep", Name = "Independent Flip", Flags = 0x11,
            Reports = "Hardware Composed: Independent Flip", Evidence = "Observed with PresentMon",
            Note = "DWM remains available for overlays", Fso = false,
            About = "Writes the value used when fullscreen optimizations are enabled. Frames use the independent flip path when the display and swap chain allow it. Alt+Tab and overlays continue to work. PresentMon reports Hardware: Independent Flip when MPO is unavailable or VSync is off."
        },
        new FlipMode
        {
            Id = "alt200", Name = "Legacy Flip, minimal flag", Flags = 0x200,
            Reports = "Hardware: Legacy Flip (reported)", Evidence = "One user report",
            Note = "Reported to behave like Legacy Flip", Fso = true, Risky = true,
            About = "Writes 0x200, which one user report described as Legacy Flip. The result has not been confirmed on other systems. Windows may replace values below 0x200."
        },
        new FlipMode
        {
            Id = "v13", Name = "Windows variant", Flags = 0x13,
            Reports = "Not confirmed (fullscreen optimization path)", Evidence = "Older forum reports",
            Note = "Behavior not confirmed", Fso = false, Risky = true,
            About = "A value observed as the default on some games. Some reports state that changing it to 0x11 removed stutter. The entry is provided so an existing value can be identified and changed."
        },
        new FlipMode
        {
            Id = "custom", Name = "Custom value", Flags = null,
            Reports = "depends on the value written", Evidence = "Requires local testing",
            Note = "Check the result in PresentMon", Fso = true, Risky = true,
            About = "Writes any hexadecimal value from 1 to FFFF. The bits are undocumented. Check the result in PresentMon and restore the previous value if the game stutters, flickers or shows a black screen."
        }
    };

    public static FlipMode? ById(string id) => All.FirstOrDefault(m => m.Id == id);
    public static FlipMode? ByFlags(int flags) => All.FirstOrDefault(m => m.Flags == flags);

    public static bool TryParseCustom(string text, out int value)
    {
        value = 0;
        var t = text.Trim();
        if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) t = t[2..];
        return int.TryParse(t, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out value) && value is >= 1 and <= 0xFFFF;
    }

    public static readonly (string Name, string About)[] Guide =
    {
        ("Hardware: Legacy Flip", "Reached with the Legacy Flip mode. The desktop compositor is bypassed."),
        ("Hardware: Independent Flip", "Independent Flip reported when MPO is unavailable or VSync is off."),
        ("Hardware Composed: Independent Flip", "Independent Flip with MPO and VSync active. Reached with the Independent Flip mode."),
        ("Composed: Flip", "Windowed or borderless presentation composed by DWM. Adds latency. Selected by the window and swap chain, not by a flag."),
        ("Hardware: Legacy Copy to front buffer", "Legacy blt-model exclusive fullscreen. Selected by the game's swap chain, not by this tool."),
        ("Composed: Copy with GPU GDI", "Blt-model window copied by the GPU through GDI, then composed by DWM."),
        ("Composed: Copy with CPU GDI", "CPU copies each frame through GDI.")
    };
}
