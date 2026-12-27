using System;

namespace Easydict.Tests;

internal static class Program
{
    [STAThread]
    public static void Main()
    {
        LayoutChecks.Run();
        Console.WriteLine("Layout checks passed");
    }
}
