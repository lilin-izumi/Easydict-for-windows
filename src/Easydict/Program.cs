using System;
using Easydict.Preferences;
using Velopack;

namespace Easydict;

internal static class Program
{
    [STAThread]
    public static void Main()
    {
        // Installation hooks must exit before WPF, the single-instance signal or hotkeys.
        VelopackApp.Build()
            .SetAutoApplyOnStartup(false)
            .OnBeforeUninstallFastCallback(_ => Settings.RemoveOwnStartup())
            .Run();

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
