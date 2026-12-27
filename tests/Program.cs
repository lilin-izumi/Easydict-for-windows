using System;
using System.Windows;

namespace Easydict.Tests;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        LayoutChecks.Run();
        TranslationChecks.Run();
        SettingsChecks.Run();
        Console.WriteLine("Translation and encrypted settings checks passed");
        SelectionChecks.Run();
        Console.WriteLine("Layout and selection checks passed");
        var app = new Application();
        SurfaceChecks.Run(Array.IndexOf(args, "--render") >= 0);
        Console.WriteLine("Query surface checks passed");
        app.Shutdown();
    }
}
