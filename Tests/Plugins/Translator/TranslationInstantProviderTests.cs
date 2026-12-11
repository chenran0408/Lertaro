using Lertaro.PluginSdk.Services;

namespace Lertaro.Plugins.Translator.Tests;

[TestClass]
[DoNotParallelize]
public sealed class TranslationInstantProviderTests
{
    private const string PluginId = "Lertaro.Plugins.Translator";

    [TestInitialize]
    public void Reset()
    {
        PluginSettingsService.GetSettingFunc = null;
        PluginSettingsService.NotifySettingChanged(PluginId, "TranslationTrigger");
    }

    [TestMethod]
    public void GetInstantResults_DefaultTriggerWithNoText_ReturnsPlaceholder()
    {
        var result = new TranslationInstantProvider().GetInstantResults("tr ").Single();

        Assert.AreEqual("None", result.ActionType);
    }

    [TestMethod]
    public void GetInstantResults_CustomTriggerWithNoText_ReturnsPlaceholder()
    {
        PluginSettingsService.GetSettingFunc = (pluginId, key, defaultValue) =>
            pluginId == PluginId && key == "TranslationTrigger" ? "translate" : defaultValue;
        PluginSettingsService.NotifySettingChanged(PluginId, "TranslationTrigger");

        var results = new TranslationInstantProvider().GetInstantResults("translate ").ToList();

        Assert.HasCount(1, results);
        Assert.AreEqual("None", results[0].ActionType);
    }

    [TestMethod]
    public void GetInstantResults_QueryWithoutTrigger_ReturnsNothing() =>
        Assert.IsEmpty(new TranslationInstantProvider().GetInstantResults("hello"));

    [TestMethod]
    public async Task GetInstantResults_SupersededFetchIsCanceledAndOnlyLatestTextIsCopied()
    {
        var firstStarted = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        var refreshed = new TaskCompletionSource<Func<string, bool>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var provider = new TranslationInstantProvider(async (text, language, token) =>
        {
            if (text == "first request")
            {
                firstStarted.SetResult(token);
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            }

            return new TranslationResponse("final translation", "en", language);
        });
        var timeout = TimeSpan.FromSeconds(5);
        SearchRefreshService.RefreshMatchingFunc = predicate => refreshed.TrySetResult(predicate);
        try
        {
            Assert.AreEqual("None", provider.GetInstantResults("tr first request").Single().ActionType);
            var supersededToken = await firstStarted.Task.WaitAsync(timeout);

            Assert.AreEqual("None", provider.GetInstantResults("tr final request").Single().ActionType);
            Assert.IsTrue(supersededToken.IsCancellationRequested);
            var shouldRefresh = await refreshed.Task.WaitAsync(timeout);
            Assert.IsFalse(shouldRefresh("tr first request"));
            Assert.IsTrue(shouldRefresh("tr final request "));

            var result = provider.GetInstantResults("tr final request").Single();
            Assert.AreEqual("Copy", result.ActionType);
            Assert.AreEqual("final translation", result.ActionArgument);
        }
        finally
        {
            SearchRefreshService.RefreshMatchingFunc = null;
        }
    }
}
