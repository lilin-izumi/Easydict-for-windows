using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Easydict.Translation;

namespace Easydict.Tests;

public static class TranslationChecks
{
    public static void Run()
    {
        const string ec = """
            {"ec":{"word":[{"usphone":"wɝːd","ukphone":"wɜːd","trs":[
            {"tr":[{"l":{"i":["n. 单词"]}}]},{"tr":[{"l":{"i":["v. 措辞"]}}]}]}]}}
            """;
        var entry = Translator.ParseYoudaoDictionary(ec, "word", false);
        Check(entry is { Headword: "word", Text: "n. 单词\nv. 措辞", Phonetic: "英 /wɜːd/    美 /wɝːd/" });
        const string ce = """
            {"ce":{"word":[{"trs":[{"tr":[{"l":{"i":["",{"#text":"good"}," ",{"#text":"morning"}]}}]}]}]}}
            """;
        Check(Translator.ParseYoudaoDictionary(ce, "早上好", true)?.Text == "good morning");
        Check(Translator.ParseYoudaoDictionary("{}", "absent", false) == null);
        var page = """
            <ul><li>菜单</li></ul><ul id="translateResult">
            <li>Tom &amp; Lucy</li><li>3 &lt; 5<br/>4 &gt; 2</li></ul><li>footer</li>
            """;
        Check(Translator.ParseYoudaoPage(page) == "Tom & Lucy\n3 < 5\n4 > 2");
        Throws<InvalidOperationException>(() => Translator.ParseYoudaoPage("<html>no match</html>"));
        var longInput = new string('a', 599) + "🐈\n" + new string('云', 320) + "。结束";
        var chunks = Translator.SplitYoudaoText(longInput).ToArray();
        Check(string.Concat(chunks) == longInput);
        Check(chunks.All(s => Encoding.UTF8.GetByteCount(s) is > 0 and <= 600 && !char.IsHighSurrogate(s[^1])));

        const string events = """
            : keep-alive

            data: {"choices":[{"delta":{"reasoning_content":"hidden"}}]}

            data: {"choices":[{"delta":{"content":"你"}}]}

            data: {"choices":[{"delta":{"content":"好"},"finish_reason":"stop"}]}

            data: [DONE]


            """;
        var output = new List<string>();
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(events));
        var result = Translator.ReadDeepSeekAsync(stream, output.Add, default).GetAwaiter().GetResult();
        Check(result.Text == "你好" && output.SequenceEqual(["你", "你好"]));
        using var truncated = new MemoryStream(Encoding.UTF8.GetBytes(events[..events.IndexOf("好", StringComparison.Ordinal)]));
        Throws<InvalidOperationException>(() =>
            Translator.ReadDeepSeekAsync(truncated, _ => { }, default).GetAwaiter().GetResult());
        Throws<InvalidOperationException>(() =>
            Translator.DeepSeekAsync("Hi", "en", "zh-CN", "", "", _ => { }, default).GetAwaiter().GetResult());
        Throws<OperationCanceledException>(() =>
            Translator.YoudaoAsync("Hi", "en", "zh-CN", new CancellationToken(true)).GetAwaiter().GetResult());
    }

    private static void Check(bool condition)
    {
        if (!condition) throw new InvalidOperationException("Unexpected translation result.");
    }

    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }
}
