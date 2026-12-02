using System.IO;

namespace Vanta.Core;

public static class Paths
{
    public static string DataDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Vanta");
    public static string StatePath => Path.Combine(DataDir, "state.json");
    public static string StateBak => Path.Combine(DataDir, "state.bak.json");
    public static string SettingsPath => Path.Combine(DataDir, "settings.json");
    public static string SnapshotDir => Path.Combine(DataDir, "snapshots");
    public static string BackupDir => Path.Combine(DataDir, "backups");
    public static string LogDir => Path.Combine(DataDir, "logs");
    public static string ResourceDir => Path.Combine(AppContext.BaseDirectory, "Resources");
    public static string LocalAppData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    public static string RoamingAppData => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    public static string ProgramFiles => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    public static string ProgramFilesX86 => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
    public static string WindowsDir => Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    public static string UserProfile => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public static void Ensure()
    {
        Directory.CreateDirectory(DataDir);
        Directory.CreateDirectory(SnapshotDir);
        Directory.CreateDirectory(BackupDir);
        Directory.CreateDirectory(LogDir);
    }

    public static string Expand(string path) => Environment.ExpandEnvironmentVariables(path);
}
