using System.Text.Json;
using Lertaro.PluginSdk.Services;

namespace Lertaro.Plugins.WebSearch;

internal sealed class WebSearchSuggestionFetcher(HttpClient httpClient)
{
    private static readonly TimeSpan SuggestionDebounce = TimeSpan.FromMilliseconds(200);

    internal static WebSearchSuggestionFetcher Shared { get; } = CreateDefault();
    internal sealed record Request(string Keyword, string Endpoint, string Term, string Culture)
    {
        internal bool Matches(string query) => TriggerWord.TryMatchInvoked(query, Keyword, out var term)
            && string.Equals(term, Term, StringComparison.OrdinalIgnoreCase);
    }

    private const int CacheCapacity = 128;
    private readonly Dictionary<Request, List<string>> _cache = [];
    private readonly Queue<Request> _cacheOrder = new();
    private Request? _pendingKey;
    private CancellationTokenSource? _pendingRequest;

    private static WebSearchSuggestionFetcher CreateDefault()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };
        // Wikipedia requires a User-Agent header.
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/125.0.0.0 Safari/537.36 Edg/125.0.0.0");
        return new(client);
    }

    internal IReadOnlyList<string> GetOrFetch(Request? key)
    {
        lock (_cache)
        {
            if (_pendingKey == key) return [];
            _pendingRequest?.Cancel();
            _pendingKey = null;
            _pendingRequest = null;
            if (key is null) return [];
            if (_cache.TryGetValue(key, out var suggestions)) return suggestions;
            _pendingKey = key;
            _pendingRequest = new CancellationTokenSource();
            _ = FetchAndRefreshAsync(key, _pendingRequest);
        }
        return [];
    }

    private async Task FetchAndRefreshAsync(Request key, CancellationTokenSource pending)
    {
        try
        {
            await Task.Delay(SuggestionDebounce, pending.Token).ConfigureAwait(false);
            var suggestions = await FetchSuggestionsAsync(key, pending.Token).ConfigureAwait(false);
            lock (_cache)
            {
                if (pending.IsCancellationRequested) return;
                if (_cache.Count == CacheCapacity) _cache.Remove(_cacheOrder.Dequeue());
                _cache.Add(key, suggestions);
                _cacheOrder.Enqueue(key);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException
            or FormatException or InvalidOperationException or NotSupportedException)
        {
            // The main search result still works. The next user query can retry this endpoint.
            return;
        }
        finally
        {
            lock (_cache)
            {
                if (_pendingRequest == pending)
                {
                    _pendingKey = null;
                    _pendingRequest = null;
                }
                pending.Dispose();
            }
        }
        SearchRefreshService.RefreshIfMatches(key.Matches);
    }

    private async Task<List<string>> FetchSuggestionsAsync(Request key, CancellationToken cancellationToken)
    {
        var url = WebSearchInstantProvider.BuildUrl(key.Endpoint, key.Term);
        using var request = new HttpRequestMessage(HttpMethod.Get, url);

        if (System.Net.Http.Headers.StringWithQualityHeaderValue.TryParse(key.Culture, out var language))
            request.Headers.AcceptLanguage.Add(language);

        using var response = await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        return ParseOpenSearchSuggestions(json, key.Term);
    }

    internal static List<string> ParseOpenSearchSuggestions(string json, string term)
    {
        var result = new List<string>();
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() < 2)
            return result;

        var suggestionsElement = root[1];
        if (suggestionsElement.ValueKind != JsonValueKind.Array)
            return result;

        foreach (var item in suggestionsElement.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String)
                continue;

            var text = item.GetString()!.Trim();
            if (text.Length == 0 || string.Equals(term, text, StringComparison.OrdinalIgnoreCase)
                || result.Contains(text, StringComparer.OrdinalIgnoreCase)) continue;
            result.Add(text);
            if (result.Count == 5) break;
        }
        return result;
    }
}
