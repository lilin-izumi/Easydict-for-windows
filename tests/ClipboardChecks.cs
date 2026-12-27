using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Easydict.Preferences;
using Easydict.Translation;
using Easydict.UI;

namespace Easydict.Tests;

internal static class ClipboardChecks
{
    internal static void Run()
    {
        CheckPasting();
        CheckAutoCopy();
    }

    private static void CheckPasting()
    {
        var view = new QuerySurface();
        var submitted = new List<string>();
        view.Pasted += () => submitted.Add(view.Query);
        // Simulate the editor applying the change after the routed event.
        // Keep all paste data in memory, without touching the system clipboard.
        DataObjectPastingEventArgs Pasting(bool drop = false)
        {
            var data = new DataObject(DataFormats.UnicodeText, "sample");
            var args = new DataObjectPastingEventArgs(data, drop, DataFormats.UnicodeText);
            view.Editor.RaiseEvent(args);
            return args;
        }

        view.Editor.Text = "a sentence";
        view.Editor.Select(2, 0);
        Pasting();
        view.Editor.SelectedText = "sample ";
        Drain();
        if (submitted is not ["a sample sentence"])
            throw new Exception("Paste did not submit the updated editor text exactly once.");

        Pasting();
        Drain();
        Pasting().CancelCommand();
        view.Editor.Text = "typing";
        Drain();
        Pasting(drop: true);
        view.Editor.Text = "drop";
        Drain();
        Pasting();
        view.Editor.Text = "sample";
        view.Editor.Text = "new input";
        Drain();
        Pasting();
        view.Editor.Text = " ";
        Drain();
        if (submitted.Count != 1) throw new Exception("A stale or ignored paste launched a query.");
    }

    private static void CheckAutoCopy()
    {
        var view = new QuerySurface();
        view.Editor.Text = "example";
        uint sequence = 1;
        var copied = new List<string>();
        using var session = new QuerySession(view, _ => { }, _ => { }, () => sequence, copied.Add);
        var settings = new Settings { YoudaoEnabled = false, AutoCopyFirst = true };
        static Task<TranslationResult> Result(string text) => Task.FromResult(new TranslationResult(text));
        void Start(string text, bool enabled = true)
        {
            session.Submit(settings with { AutoCopyFirst = enabled });
            session.Add(new ResultCard("有道词典", "Youdao"), false, (_, _) => Result(text));
        }

        Start("disabled", false);
        Drain();
        Start("changed");
        sequence++;
        Drain();
        Start("opted out");
        session.DisableAutoCopy();
        Drain();
        Start("stale");
        Start("   ");
        Drain();
        if (copied.Count != 0) throw new Exception("A stale, disabled or empty result overwrote the clipboard.");

        session.Submit(settings);
        var first = new ResultCard("DeepSeek", "DeepSeek");
        int attempt = 0;
        session.Add(first, true, (partial, _) =>
        {
            partial("partial");
            if (++attempt == 1) throw new InvalidOperationException("simulated error");
            return Result("final");
        });
        session.Add(new ResultCard("有道词典", "Youdao"), false, (_, _) => Result("second"));
        Drain();
        if (copied.Count != 0) throw new Exception("Partial, failed or secondary results were copied.");
        first.RetryButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Drain();
        first.RetryButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Drain();
        if (copied is not ["final"]) throw new Exception("The first translation must be copied once.");
    }

    private static void Drain() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
}
