using Microsoft.UI.Dispatching;

namespace Vanta.Core;

public static class Ui
{
    public static DispatcherQueue? Dispatcher { get; set; }

    public static void Post(Action action)
    {
        var dispatcher = Dispatcher;
        if (dispatcher is null || dispatcher.HasThreadAccess) action();
        else dispatcher.TryEnqueue(() => action());
    }
}
