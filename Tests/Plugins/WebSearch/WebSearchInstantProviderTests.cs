using Lertaro.PluginSdk.Services;

namespace Lertaro.Plugins.WebSearch.Tests;

[TestClass]
public sealed class WebSearchInstantProviderTests
{
    [TestMethod]
    public void BuildUrl_PercentSPlaceholder_ReplacesWithEncodedTerm() =>
        Assert.AreEqual("https://x.com/?q=hello%20world", WebSearchInstantProvider.BuildUrl("https://x.com/?q=%s", "hello world"));

    [TestMethod]
    public void BuildUrl_Format0Placeholder_ReplacesWithEncodedTerm() =>
        Assert.AreEqual("https://x.com/?q=hello%20world", WebSearchInstantProvider.BuildUrl("https://x.com/?q={0}", "hello world"));

    [TestMethod]
    public void FormatPlaceholder_PreservesOtherLiteralBracesAndEscapedFormatStrings()
    {
        Assert.AreEqual("https://x/?q=a%20b&options={name}", WebSearchInstantProvider.BuildUrl("https://x/?q={0}&options={name}", "a b"));
        Assert.AreEqual("https://x/?q=a&options={name}", WebSearchInstantProvider.BuildUrl("https://x/?q={0}&options={{name}}", "a"));
    }

    [TestMethod]
    public void Suggestions_UseTriggerSeparatorsAndReturnOnlyDistinctDisplayableRows()
    {
        var request = new WebSearchSuggestionFetcher.Request("g", "https://x", "天气", "zh-CN");
        Assert.IsTrue(request.Matches("G　天气"));
        Assert.IsFalse(request.Matches("g 天气预报"));
        var json = """["天气",[" 天气 "," "," A ","a","B","C","D","E","F"]]""";
        CollectionAssert.AreEqual(new[] { "A", "B", "C", "D", "E" }, WebSearchSuggestionFetcher.ParseOpenSearchSuggestions(json, "天气"));
        Assert.AreNotEqual(request, request with { Endpoint = "https://y" });
        Assert.AreNotEqual(request, request with { Culture = "en-US" });
    }

    [TestMethod]
    public async Task Suggestions_CancelInFlightRequestAsSoonAsQueryChanges()
    {
        using var handler = new PendingSuggestionHandler();
        using var http = new System.Net.Http.HttpClient(handler);
        var fetcher = new WebSearchSuggestionFetcher(http);
        var request = new WebSearchSuggestionFetcher.Request("g", "https://test.invalid/?q=%s", "first", "en-US");
        var deadline = TimeSpan.FromSeconds(3);

        Assert.IsEmpty(fetcher.GetOrFetch(request));
        await handler.Started.Task.WaitAsync(deadline);
        fetcher.GetOrFetch(request with { Term = "second" });
        await handler.Cancelled.Task.WaitAsync(deadline);
        fetcher.GetOrFetch(null);
    }

    private sealed class PendingSuggestionHandler : System.Net.Http.HttpMessageHandler
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Cancelled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<System.Net.Http.HttpResponseMessage> SendAsync(
            System.Net.Http.HttpRequestMessage request, CancellationToken cancellationToken)
        {
            using var registration = cancellationToken.Register(() => Cancelled.TrySetResult());
            Started.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            throw new InvalidOperationException();
        }
    }

    [TestMethod]
    public void BuildUrl_NoPlaceholder_AppendsEncodedTermToEnd() =>
        Assert.AreEqual("https://x.com/search/hello", WebSearchInstantProvider.BuildUrl("https://x.com/search/", "hello"));

    [TestMethod]
    public void BuildUrl_TermWithReservedChars_IsPercentEncoded() =>
        Assert.AreEqual("https://x.com/?q=a%26b", WebSearchInstantProvider.BuildUrl("https://x.com/?q=%s", "a&b"));
}

// PluginSettingsService.GetSettingFunc is a shared static delegate, and WebSearchInstantProvider caches
// what it loads in a private static field with no public reset -- NotifySettingChanged is the only
// available seam to bust that cache between tests (it's exactly the mechanism the host itself uses when
// settings are saved). [DoNotParallelize] keeps tests in this class from racing on either.
[TestClass]
[DoNotParallelize]
public sealed class WebSearchInstantProviderSettingsTests
{
    private const string PluginId = "Lertaro.Plugins.WebSearch";

    [TestInitialize]
    public void Reset()
    {
        PluginSettingsService.GetSettingFunc = null;
        PluginSettingsService.NotifySettingChanged(PluginId, "SearchSources");
    }

    private static void ConfigureSources(List<WebSearchInstantProvider.SearchSourceItem> sources) =>
        PluginSettingsService.GetSettingFunc = (pluginId, key, defaultValue) =>
            pluginId == PluginId && key == "SearchSources" ? sources : defaultValue;

    private static WebSearchInstantProvider.SearchSourceItem MakeSource(string keyword = "g", string url = "https://x.com/?q=%s", string suggestUrl = "") =>
        new() { Name = "TestEngine", Keyword = keyword, Url = url, SuggestUrl = suggestUrl };

    [TestMethod]
    [DataRow("bili", "search.bilibili.com", "keyword=")]
    [DataRow("zh", "www.zhihu.com", "q=")]
    [DataRow("douban", "www.douban.com", "q=")]
    [DataRow("jd", "search.jd.com", "keyword=")]
    public void BuiltInSitesPublishTheirKeywordAndExecuteAnEncodedQuery(string keyword, string host, string parameter)
    {
        ConfigureSources(WebSearchPlugin.GetDefaultSearchSources());
        var provider = new WebSearchInstantProvider();
        CollectionAssert.Contains(provider.QueryTriggerKeywords.ToList(), keyword);
        var result = provider.GetInstantResults(keyword + " 动画 & C++").Single();
        var target = new Uri(result.ActionArgument!);
        Assert.AreEqual(host, target.Host);
        StringAssert.Contains(target.Query, parameter + Uri.EscapeDataString("动画 & C++"));
        Assert.AreEqual("Execute", result.ActionType);
    }

    [TestMethod]
    public void GetInstantResults_EmptyQuery_ReturnsNothing() =>
        Assert.IsEmpty(new WebSearchInstantProvider().GetInstantResults(""));

    [TestMethod]
    public void GetInstantResults_NoConfiguredSources_ReturnsNothing() =>
        Assert.IsEmpty(new WebSearchInstantProvider().GetInstantResults("g hello"));

    [TestMethod]
    public void GetInstantResults_NonMatchingKeyword_ReturnsNothing()
    {
        ConfigureSources(new() { MakeSource(keyword: "g") });

        Assert.IsEmpty(new WebSearchInstantProvider().GetInstantResults("b hello"));
    }

    [TestMethod]
    public void GetInstantResults_MatchingKeywordWithTerm_ReturnsExecuteResultWithBuiltUrl()
    {
        ConfigureSources(new() { MakeSource(keyword: "g", url: "https://x.com/?q=%s") });

        var result = new WebSearchInstantProvider().GetInstantResults("g hello world").Single();

        Assert.AreEqual("Execute", result.ActionType);
        Assert.AreEqual("https://x.com/?q=hello%20world", result.ActionArgument);
    }

    [TestMethod]
    public void GetInstantResults_MatchingKeywordNoTerm_ReturnsPlaceholderWithNoAction()
    {
        // The keyword match requires "keyword " (with the trailing space) -- a bare "g" with no
        // space never matches at all, so the empty-term case is "g " (trimmed term is empty).
        ConfigureSources(new() { MakeSource(keyword: "g") });

        var result = new WebSearchInstantProvider().GetInstantResults("g ").Single();

        Assert.AreEqual("None", result.ActionType);
    }

    [TestMethod]
    public void GetInstantResults_KeywordMatchIsCaseInsensitive()
    {
        ConfigureSources(new() { MakeSource(keyword: "Google") });

        Assert.HasCount(1, new WebSearchInstantProvider().GetInstantResults("google hello").ToList());
    }

    [TestMethod]
    public void GetInstantResults_NoSuggestUrl_YieldsOnlyTheMainResult()
    {
        ConfigureSources(new() { MakeSource(keyword: "g", suggestUrl: "") });

        var results = new WebSearchInstantProvider().GetInstantResults("g hello").ToList();

        Assert.HasCount(1, results);
    }

    [TestMethod]
    public void GetHighlightMask_NonMatchingKeyword_ReturnsNull()
    {
        ConfigureSources(new() { MakeSource(keyword: "g") });

        Assert.IsNull(new WebSearchInstantProvider().GetHighlightMask("some title", "b hello"));
    }

    [TestMethod]
    public void GetHighlightMask_MatchingKeywordNoSearchTerm_ReturnsAllFalseMask()
    {
        ConfigureSources(new() { MakeSource(keyword: "g") });

        var mask = new WebSearchInstantProvider().GetHighlightMask("some title", "g ");

        Assert.IsNotNull(mask);
        Assert.IsTrue(mask.All(b => !b));
    }

    [TestMethod]
    public void GetHighlightMask_EmptyQuery_ReturnsNull() =>
        Assert.IsNull(new WebSearchInstantProvider().GetHighlightMask("text", ""));

    // A keyword saved with padding used to be invisible to this provider (it compared against "keyword +
    // one space") while the host stripped the TRIMMED word off the file search: no engine row, and no way
    // to search files for that text either. Both sides now read the same normalized word.
    [TestMethod]
    public void PaddedKeyword_IsPublishedTrimmedAndStillMatches()
    {
        ConfigureSources(new() { MakeSource(keyword: "  g  ") });
        var provider = new WebSearchInstantProvider();

        Assert.AreEqual("g", provider.QueryTriggerKeywords.Single());
        Assert.HasCount(1, provider.GetInstantResults("g hello").ToList());
    }

    // Two sources on one keyword is a real config accident waiting to happen; the list order decides, and
    // it decides the SAME way on both sides of the strip.
    [TestMethod]
    public void DuplicateKeywords_FirstSourceInListOrderWins()
    {
        ConfigureSources(new()
        {
            new WebSearchInstantProvider.SearchSourceItem { Name = "First", Keyword = "g", Url = "https://a/?q=%s" },
            new WebSearchInstantProvider.SearchSourceItem { Name = "Second", Keyword = "g", Url = "https://b/?q=%s" },
        });

        var item = new WebSearchInstantProvider().GetInstantResults("g x").Single();

        Assert.AreEqual("https://a/?q=x", item.ActionArgument);
    }

    [TestMethod]
    public void GetInstantResults_FullWidthSeparator_MatchesTheSameSource()
    {
        ConfigureSources(new() { MakeSource(keyword: "g") });

        Assert.HasCount(1, new WebSearchInstantProvider().GetInstantResults("g　hello").ToList());
    }
}
