using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;

namespace Easydict.UI;

internal static class TextActions
{
    internal static string ReadClipboard() => Clipboard.GetText().Trim();

    [DllImport("user32.dll")]
    internal static extern uint GetClipboardSequenceNumber();

    internal static void AutoCopy(string text)
    {
        try { Clipboard.SetText(text); }
        catch (COMException) { } // A busy clipboard should not interrupt the query.
    }

    internal static async void Copy(IconButton button, string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        try
        {
            Clipboard.SetText(text);
            button.Icon = "check";
            await Task.Delay(950);
            button.Icon = "copy";
        }
        catch (COMException) { button.Hint = "剪贴板正忙，请重试"; }
    }
}
