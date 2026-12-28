using System;
using System.Windows;

namespace Easydict.Tests;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // Exercise startup, tray creation, the registered hotkey and shutdown without
        // sending keystrokes or accessing any other application's controls.
        if (Array.IndexOf(args, "--background") >= 0)
        {
            Velopack.VelopackApp.Build().SetAutoApplyOnStartup(false).Run();
            var desktop = new App();
            desktop.InitializeComponent();
            desktop.Startup += (_, _) => desktop.Dispatcher.InvokeAsync(() =>
            {
                var panel = (UI.QueryWindow)desktop.MainWindow;
                if (panel == null || panel.IsVisible) throw new Exception("Background launch failed");
                panel.Exiting = true;
                desktop.Shutdown();
            });
            desktop.Run();
            Console.WriteLine("Background startup and shutdown passed");
            return;
        }
        LayoutChecks.Run();
        TranslationChecks.Run();
        SettingsChecks.Run();
        Console.WriteLine("Translation and encrypted settings checks passed");
        SelectionChecks.Run();
        SelectionCopyChecks.Run();
        Console.WriteLine("Layout and selection checks passed");
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        SelectionReaderChecks.Run();
        IconChecks.Run();
        RegionCaptureChecks.Run();
        CaptureSessionChecks.Run();
        LocalOcrChecks.Run(Array.IndexOf(args, "--ocr") >= 0);
        TrayMenuChecks.Run(Array.IndexOf(args, "--render") >= 0);
        UpdateChecks.Run(args);
        ClipboardChecks.Run();
        PreferencesChecks.Run(Array.IndexOf(args, "--render") >= 0);
        SurfaceChecks.Run(Array.IndexOf(args, "--render") >= 0);
        Console.WriteLine("Query surface checks passed");
        bool live = Array.IndexOf(args, "--online") >= 0;
        if (live || Array.IndexOf(args, "--window") >= 0)
        {
            SelectionReaderChecks.Icons();
            WindowChecks.Run(live);
            ExpansionChecks.Run();
        }
        if (Array.IndexOf(args, "--input") >= 0)
        {
            TrayMenuChecks.Input();
            WindowChecks.Input();
        }
        app.Shutdown();
    }
}
