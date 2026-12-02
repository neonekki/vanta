using System.Windows;
using Vanta.Core;

namespace Vanta;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var index = Array.IndexOf(e.Args, "--elevated-task");
        if (index >= 0 && index + 1 < e.Args.Length)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var code = ElevationHost.Run(e.Args[index + 1]);
            Shutdown(code);
            return;
        }

        Paths.Ensure();
        SettingsStore.Load();
        ThemeManager.Apply(SettingsStore.Current.Theme);
        Flip.FlipStore.Load();
        TaskCatalog.EnsureReady();

        var window = new MainWindow();
        MainWindow = window;
        window.Show();
    }
}
