using System;
using System.Threading;
using System.Threading.Tasks;
using Easydict.Preferences;
using Easydict.Translation;

namespace Easydict.UI;

internal enum ResultChange { Batch, Stream, Toggle }

// View/Query/Session/QuerySession.swift: responses belong to one text and language pair.
// Cancel and retire the whole session before a later selection can reuse the panel.
internal sealed class QuerySession : IDisposable
{
    private readonly QuerySurface _view;
    private readonly Action<ResultChange> _resize;
    private readonly Action<string> _read;
    private readonly Func<uint> _clipboardSequence;
    private readonly Action<string> _copy;
    private uint _copySequence;
    private CancellationTokenSource? _current;

    internal QuerySession(QuerySurface view, Action<ResultChange> resize, Action<string> read,
                          Func<uint>? clipboardSequence = null, Action<string>? copy = null)
    {
        _view = view;
        _read = read;
        _resize = resize;
        _clipboardSequence = clipboardSequence ?? TextActions.GetClipboardSequenceNumber;
        _copy = copy ?? TextActions.AutoCopy;
    }

    internal void DisableAutoCopy() => _copySequence = 0;

    internal void Cancel()
    {
        DisableAutoCopy();
        _current?.Cancel();
        _current?.Dispose();
        _current = null;
    }

    internal void Submit(Settings settings)
    {
        Cancel();
        var text = _view.Query;
        _view.Cards.Children.Clear();
        if (text.Length == 0) return;
        _current = new CancellationTokenSource();
        if (settings.AutoCopyFirst) _copySequence = _clipboardSequence();
        var (from, to) = _view.Direction;
        _view.Viewport.ScrollToHome();
        if (settings.YoudaoEnabled)
            Add(new ResultCard("有道词典", "Youdao"), false, (_, token) => Translator.YoudaoAsync(text, from, to, token));
        if (settings.ApiKey.Length != 0)
            Add(new ResultCard("DeepSeek", "DeepSeek", settings.Model), true, (partial, token) =>
                Translator.DeepSeekAsync(text, from, to, settings.ApiKey, settings.Model, partial, token));
        _resize(ResultChange.Batch);
    }

    internal void Add(ResultCard card, bool streaming, Func<Action<string>, CancellationToken, Task<TranslationResult>> request)
    {
        if (_current == null) return;
        var token = _current.Token;
        _view.Cards.Children.Add(card);
        card.Speak += _read;
        card.Toggled += () => _resize(ResultChange.Toggle);
        card.Retry += () => _ = StartAsync();
        _ = StartAsync();

        async Task StartAsync()
        {
            if (token.IsCancellationRequested) return;
            card.Display("", loading:true);
            _resize(ResultChange.Batch);
            bool finished = false;
            void Publish(string partial)
            {
                _ = _view.Dispatcher.InvokeAsync(() =>
                {
                    if (token.IsCancellationRequested || finished) return;
                    card.Display(partial, loading:true);
                    _resize(ResultChange.Stream);
                });
            }
            TranslationResult result;
            bool error = false;
            try { result = await request(Publish, token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                error = true;
                result = new TranslationResult(ex is InvalidOperationException ? ex.Message : "查询失败，请重试");
            }
            if (token.IsCancellationRequested) return;
            _ = _view.Dispatcher.InvokeAsync(() =>
            {
                finished = true;
                if (token.IsCancellationRequested) return;
                card.Display(result.Text, result.Headword, result.Phonetic, error:error);
                // QueryResults.receive: only the first service's completed translation
                // is eligible. A newer clipboard value always belongs to the user.
                if (!error && _copySequence != 0 && _view.Cards.Children.IndexOf(card) == 0 &&
                    !string.IsNullOrWhiteSpace(result.Text))
                {
                    var expected = _copySequence;
                    DisableAutoCopy();
                    if (_clipboardSequence() == expected) _copy(result.Text);
                }
                _resize(streaming ? ResultChange.Stream : ResultChange.Batch);
            });
        }
    }

    public void Dispose() => Cancel();
}
