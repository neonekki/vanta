using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace Vanta.Core;

public static class ThemeManager
{
    public sealed record Palette(
        string Bg, string Rail, string Surface, string Surface2, string Surface3,
        string Hover, string Pressed, string Line, string LineStrong,
        string Text, string TextMid, string TextDim,
        string Accent, string AccentHover, string AccentSoft,
        string Success, string SuccessSoft, string Warning, string WarningSoft, string Danger, string DangerSoft);

    private static readonly Palette Dark = new(
        "#000000", "#050505", "#0A0A0A", "#121212", "#181818",
        "#161616", "#202020", "#1E1E1E", "#2C2C2C",
        "#F2F2F2", "#B4B4B4", "#8A8A8A",
        "#4C8DFF", "#6DA3FF", "#14233D",
        "#6FCF8A", "#0F2415", "#E3B341", "#2A2210", "#FF7B72", "#2A1210");

    private static readonly Palette Light = new(
        "#F5F5F6", "#ECECEE", "#FFFFFF", "#F4F5F7", "#EAEBEE",
        "#EDEEF0", "#E2E4E8", "#E0E1E4", "#C9CBD0",
        "#17191C", "#4A4F57", "#71767E",
        "#0F6CBD", "#0C5AA3", "#E7F0FB",
        "#1E7B34", "#E6F4E9", "#8A6100", "#FBF3DF", "#B3261E", "#FCEAE8");

    public static bool IsDark { get; private set; } = true;

    public static bool SystemUsesLight()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return Convert.ToInt32(key?.GetValue("AppsUseLightTheme") ?? 0) == 1;
        }
        catch { return false; }
    }

    public static bool ResolveDark(string theme) => theme switch
    {
        "dark" => true,
        "light" => false,
        _ => !SystemUsesLight()
    };

    public static void Apply(string theme)
    {
        IsDark = ResolveDark(theme);
        var p = IsDark ? Dark : Light;
        var res = Application.Current.Resources;
        void B(string key, string hex)
        {
            var color = (Color)ColorConverter.ConvertFromString(hex);
            if (res[key] is SolidColorBrush brush)
            {
                if (brush.IsFrozen) { var b = new SolidColorBrush(color); res[key] = b; }
                else brush.Color = color;
            }
            else res[key] = new SolidColorBrush(color);
        }
        B("Bg", p.Bg); B("Rail", p.Rail); B("Surface", p.Surface); B("Surface2", p.Surface2); B("Surface3", p.Surface3);
        B("Hover", p.Hover); B("Pressed", p.Pressed); B("Line", p.Line); B("LineStrong", p.LineStrong);
        B("Text", p.Text); B("TextMid", p.TextMid); B("TextDim", p.TextDim);
        B("Accent", p.Accent); B("AccentHover", p.AccentHover); B("AccentSoft", p.AccentSoft);
        B("Success", p.Success); B("SuccessSoft", p.SuccessSoft); B("Warning", p.Warning); B("WarningSoft", p.WarningSoft);
        B("Danger", p.Danger); B("DangerSoft", p.DangerSoft);
        foreach (Window w in Application.Current.Windows) Win32.ApplyWindowTheme(w, IsDark);
    }
}
