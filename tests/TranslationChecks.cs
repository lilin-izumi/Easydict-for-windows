using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Easydict.Preferences;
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

        CheckBingAndGoogle();
        CheckQueryTextProcessing();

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
        Throws<InvalidOperationException>(() =>
            Translator.ValidateDeepSeekAsync("", "deepseek-flash", default).GetAwaiter().GetResult());
        // The embedded space also prevents network access if the model check regresses.
        try
        {
            Translator.ValidateDeepSeekAsync("invalid key", "", default).GetAwaiter().GetResult();
            throw new Exception("Empty model unexpectedly validated");
        }
        catch (InvalidOperationException error) { Check(error.Message == "请先选择 DeepSeek 模型"); }
        Throws<InvalidOperationException>(() =>
            Translator.FetchDeepSeekModelsAsync("", default).GetAwaiter().GetResult());
        Check(Translator.ParseOpenAIModels("""{"data":[{"id":"deepseek-chat"},{"id":"deepseek-reasoner"},{"id":"DEEPSEEK-CHAT"}]}""")
            .SequenceEqual(["deepseek-chat", "deepseek-reasoner"]));
        Throws<InvalidOperationException>(() => Translator.ParseOpenAIModels("""{"data":[]}"""));
        Throws<OperationCanceledException>(() =>
            Translator.YoudaoAsync("Hi", "en", "zh-CN", new CancellationToken(true)).GetAwaiter().GetResult());
        Throws<OperationCanceledException>(() =>
            Translator.BingAsync("Hi", "en", "zh-CN", new CancellationToken(true)).GetAwaiter().GetResult());
        Throws<OperationCanceledException>(() =>
            Translator.GoogleAsync("Hi", "en", "zh-CN", new CancellationToken(true)).GetAwaiter().GetResult());
    }

    private static void CheckBingAndGoogle()
    {
        const string bingHtml = """
            <script>var a = {IG:"8E24D5A82C32",x:1}; var params_AbusePreventionHelper = [1700000000000,"tok_abc123",3600000];</script>
            <div data-iid="translator.5029"></div>
            """;
        var cfg = Translator.ParseBingConfig(bingHtml);
        Check(cfg == ("8E24D5A82C32", "translator.5029", "1700000000000", "tok_abc123", 3600000));
        Throws<InvalidOperationException>(() => Translator.ParseBingConfig("<html>empty</html>"));

        var bingOk = Translator.ParseBingTranslate("""[{"translations":[{"text":"你好世界","to":"zh-Hans"}]}]""");
        Check(bingOk == ("你好世界", false));
        var bingExpired = Translator.ParseBingTranslate("""{"statusCode":205,"errorMessage":"expired"}""");
        Check(bingExpired == (null, true));
        Throws<InvalidOperationException>(() => Translator.ParseBingTranslate("[]"));

        const string bingLookup = """
            [{"translations":[
              {"posTag":"ADJ","displayTarget":"好"},
              {"posTag":"ADJ","displayTarget":"优秀"},
              {"posTag":"NOUN","displayTarget":"好处"}
            ]}]
            """;
        Check(Translator.ParseBingLookup(bingLookup, fromChinese: false) == "adj. 好；优秀\nn. 好处");
        Check(Translator.ParseBingLookup("[]", fromChinese: false) == null);

        const string googleSentence = """
            {"sentences":[{"trans":"Hello ","orig":"你好"},{"trans":"world","orig":"世界"}]}
            """;
        Check(Translator.ParseGoogleResponse(googleSentence, "你好世界", allowDict: false, fromChinese: true)
            is { Text: "Hello world", Headword: null });

        const string googleWord = """
            {"sentences":[{"trans":"好"}],
             "dict":[{"pos":"adjective","terms":["好","良好"]},{"pos":"noun","terms":["好处"]}]}
            """;
        Check(Translator.ParseGoogleResponse(googleWord, "good", allowDict: true, fromChinese: false)
            is { Text: "adj. 好；良好\nn. 好处", Headword: "good" });
        Throws<InvalidOperationException>(() =>
            Translator.ParseGoogleResponse("{}", "empty", allowDict: false, fromChinese: false));
    }

    private static void CheckQueryTextProcessing()
    {
        var defaults = new Settings();
        Check(QueryText.Process("good", defaults) == "good");
        Check(QueryText.Process("HTTP", defaults) == "HTTP");
        Check(QueryText.Process("This is a short sentence.", defaults) == "This is a short sentence.");
        Check(QueryText.Process("key_value", defaults) == "key value");
        Check(QueryText.Process("anchoredDraggableState", defaults) == "anchored Draggable State");
        Check(QueryText.Process("GetHTTPCode", defaults) == "Get HTTP Code");
        Check(QueryText.Process("\"quoted\"", defaults) == "quoted");
        Check(QueryText.Process("key_value", defaults with { AutoSplitWords = false }) == "key_value");

        Check(QueryText.Process("// first line\n// second line", defaults) == "first line second line");
        Check(QueryText.Process("/* block\n * comment */", defaults) == "block comment");
        Check(QueryText.Process("// keep raw", defaults with { RemoveCodeComments = false }) == "// keep raw");

        Check(QueryText.Process("line1\nline2", defaults) == "line1\nline2");
        Check(QueryText.Process("line1\r\nline2\nline3", defaults with { ReplaceNewlineWithSpace = true }) == "line1 line2 line3");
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
