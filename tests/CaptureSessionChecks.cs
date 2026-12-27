using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Easydict.Capture;
using Easydict.Preferences;

namespace Easydict.Tests;

internal static class CaptureSessionChecks
{
    internal static void Run()
    {
        // Fake both the capture and clipboard boundaries. Exercise the same routing as the app.
        var sample = BitmapSource.Create(16, 16, 96, 96, PixelFormats.Bgr32, null, new byte[1024], 64);
        sample.Freeze();
        uint sequence = 1;
        var warnings = new List<string>();
        var copies = new List<string>();
        var queries = new List<(string, bool)>();
        var image = Task.FromResult<BitmapSource?>(sample);
        var result = Task.FromResult("hello");
        int picks = 0, attempts = 0;
        var session = new CaptureSession(_ => { picks++; return image; },
            (text, auto) => queries.Add((text, auto)), warnings.Add)
        {
            Recognize = (_, _) => { attempts++; return result; },
            Copy = copies.Add,
            Sequence = () => sequence
        };
        var defaults = new Settings();
        void Run(bool silent = false, Settings? settings = null, BitmapSource? clipboard = null) =>
            session.RunAsync(settings ?? defaults, silent, clipboard).GetAwaiter().GetResult();

        Run(silent: true);
        if (copies is not ["hello"] || queries.Count != 0) throw new Exception("Silent OCR must only copy");
        Run();
        Run(settings: defaults with { AutoQueryOcrText = false, AutoCopyOcrText = true }, clipboard: sample);
        if (picks != 2 || copies.Count != 2 || queries is not [("hello", true), ("hello", false)])
            throw new Exception("Image routing ignored OCR preferences");

        result = Task.FromResult("https://example.org/help");
        Run();
        if (queries.Count != 3 || queries[^1].Item2) throw new Exception("A URL was sent for translation");

        // A second shortcut during drag must not open another picker.
        var pending = new TaskCompletionSource<BitmapSource?>();
        image = pending.Task;
        var drag = session.RunAsync(defaults, silent: false);
        Run(silent: true);
        if (!session.Selecting || picks != 4) throw new Exception("Reentrant selection");
        pending.SetResult(null);
        drag.GetAwaiter().GetResult();
        if (session.Selecting || attempts != 4) throw new Exception("Cancelled capture reached OCR");

        // Simulate an engine that returns after cancellation and a clipboard modified during OCR.
        var delayed = new TaskCompletionSource<string>();
        image = Task.FromResult<BitmapSource?>(sample);
        result = delayed.Task;
        var old = session.RunAsync(defaults, silent: false);
        var current = session.RunAsync(defaults, silent: true);
        sequence++;
        delayed.SetResult("late");
        Task.WaitAll(old, current);
        if (queries.Count != 3 || copies.Count != 2 || warnings.Count != 1)
            throw new Exception("A stale recognition result escaped cancellation");
        result = Task.FromException<string>(new InvalidOperationException("OCR error"));
        Run();
        if (warnings.Count != 2 || warnings[^1] != "OCR error" || queries.Count != 3 || copies.Count != 2)
            throw new Exception("Recognition failure reached the translator or clipboard");
        Console.WriteLine("Screenshot selection, OCR routing and cancellation passed");
    }
}
