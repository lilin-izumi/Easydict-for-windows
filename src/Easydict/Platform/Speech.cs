using System;
using System.Runtime.InteropServices;

namespace Easydict.Platform;

internal sealed class Speech : IDisposable
{
    private dynamic? _voice;

    internal void Read(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        var type = Type.GetTypeFromProgID("SAPI.SpVoice") ?? throw new InvalidOperationException();
        _voice ??= Activator.CreateInstance(type);
        if (_voice == null) throw new InvalidOperationException();
        // SAPI language ids are hexadecimal. Speak only as plain text, even for XML input.
        bool chinese = UI.Languages.Resolve(text, null, null, false).Item1 == "zh-CN";
        dynamic voices = _voice.GetVoices(chinese ? "Language=804" : "Language=409", "");
        if (voices.Count > 0) _voice.Voice = voices.Item(0);
        _voice.Speak(text, 1 | 2 | 16);
    }

    public void Dispose()
    {
        if (_voice == null) return;
        Marshal.FinalReleaseComObject(_voice);
        _voice = null;
    }
}
