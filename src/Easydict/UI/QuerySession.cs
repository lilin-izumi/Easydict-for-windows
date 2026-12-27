using System;
using System.Threading;
using System.Threading.Tasks;
using Easydict.Preferences;
using Easydict.Translation;

namespace Easydict.UI;

// View/Query/Session/QuerySession.swift: responses belong to one text and language pair.
// Cancel and retire the whole session before a later selection can reuse the panel.
internal sealed class QuerySession : IDisposable
{
    private readonly QuerySurface _view;
    private readonly Action<bool> _resize;
    private readonly Action<string> _read;
    private CancellationTokenSource? _current;

    internal QuerySession(QuerySurface view, Action<bool> resize, Action<string> read)
    {
        _view = view;
        _read = read;
        _resize = resize;
    }

    internal void Cancel()
    {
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
        var token = _current.Token;
        var (from, to) = _view.Direction;
        _view.Viewport.ScrollToHome();
        if (settings.YoudaoEnabled)
            Add(new ResultCard("有道词典", "Youdao"), false, _ => Translator.YoudaoAsync(text, from, to, token), token);
        if (settings.ApiKey.Length != 0)
            Add(new ResultCard("DeepSeek", "DeepSeek", settings.Model), true, partial =>
                Translator.DeepSeekAsync(text, from, to, settings.ApiKey, settings.Model, partial, token), token);
        _resize(false);
    }

    private void Add(ResultCard card, bool streaming, Func<Action<string>,Task<TranslationResult>> request, CancellationToken token)
    {
        _view.Cards.Children.Add(card);
        card.Speak += _read;
        card.Toggled += () => _resize(false);
        card.Retry += () => _ = StartAsync();
        _ = StartAsync();

        async Task StartAsync()
        {
            if (token.IsCancellationRequested) return;
            card.Display("", loading:true);
            _resize(false);
            bool finished = false;
            void Publish(string partial)
            {
                _ = _view.Dispatcher.InvokeAsync(() =>
                {
                    if (token.IsCancellationRequested || finished) return;
                    card.Display(partial, loading:true);
                    _resize(true);
                });
            }
            TranslationResult result;
            bool error = false;
            try { result = await request(Publish).ConfigureAwait(false); }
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
                _resize(streaming);
            });
        }
    }

    public void Dispose() => Cancel();
}
