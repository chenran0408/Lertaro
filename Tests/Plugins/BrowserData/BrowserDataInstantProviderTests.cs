using Lertaro.Plugins.BrowserData.Readers;
using Lertaro.PluginSdk.Services;

namespace Lertaro.Plugins.BrowserData.Tests;

[TestClass]
[DoNotParallelize]
public sealed class BrowserDataInstantProviderTests
{
    [TestInitialize]
    public void ResetBefore()
    {
        FuzzyMatchService.IsMatchFunc = null;
        FuzzyMatchService.GetHighlightMaskFunc = null;
        PluginSettingsService.GetSettingFunc = null;
    }

    [TestCleanup]
    public void ResetAfter()
    {
        FuzzyMatchService.IsMatchFunc = null;
        FuzzyMatchService.GetHighlightMaskFunc = null;
        PluginSettingsService.GetSettingFunc = null;
    }

    private static ProfileEntries CreateProfile(string name, params BrowserEntry[] entries)
    {
        var profile = new ProfileEntries
        {
            Profile = new BrowserProfileConfig { Name = name, Path = "C:\\dummy" },
            Family = BrowserFamily.Chromium
        };
        profile.Bookmarks.AddRange(entries.Where(e => e.IsBookmark));
        profile.History.AddRange(entries.Where(e => !e.IsBookmark));
        return profile;
    }

    [TestMethod]
    public void FormatDescription_BookmarkWithProfileName_ReturnsProfileAndUrl()
    {
        var entry = new BrowserEntry("Example", "https://example.com", isBookmark: true, sortKey: 0);
        var profile = CreateProfile("Chrome", entry);

        var description = BrowserDataInstantProvider.FormatDescription(entry, profile);

        Assert.AreEqual("Chrome · https://example.com", description);
    }

    [TestMethod]
    public void FormatDescription_BookmarkWithoutProfileName_ReturnsUrlOnly()
    {
        var entry = new BrowserEntry("Example", "https://example.com", isBookmark: true, sortKey: 0);
        var profile = CreateProfile(string.Empty, entry);

        var description = BrowserDataInstantProvider.FormatDescription(entry, profile);

        Assert.AreEqual("https://example.com", description);
    }

    [TestMethod]
    public void FormatDescription_HistoryWithTimeAndProfileName_ReturnsTimeProfileAndUrl()
    {
        var chromiumTicks = (new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero) - new DateTimeOffset(1601, 1, 1, 0, 0, 0, TimeSpan.Zero)).Ticks / 10;
        var entry = new BrowserEntry("Example", "https://example.com", isBookmark: false, sortKey: chromiumTicks);
        var profile = CreateProfile("Chrome", entry);

        var description = BrowserDataInstantProvider.FormatDescription(entry, profile);

        Assert.Contains("Chrome · https://example.com", description);
        Assert.Contains(BrowserHistoryTime.Format(entry.VisitTime!.Value), description);
    }

    [TestMethod]
    public void CollectMatches_SingleCharacter_MatchesTitleAtTierZero()
    {
        var entry = new BrowserEntry("GitHub", "https://example.com", isBookmark: true, sortKey: 100);
        var profile = CreateProfile("Chrome", entry);
        var matches = new List<(BrowserEntry Entry, ProfileEntries Profile, string Description, int Tier)>();

        BrowserDataInstantProvider.CollectMatches(new List<BrowserEntry> { entry }, profile, "G", matches);

        Assert.HasCount(1, matches);
        Assert.AreEqual(0, matches[0].Tier);
    }

    [TestMethod]
    public void CollectMatches_TitleFuzzyMatch_ReturnsTierTwo()
    {
        var entry = new BrowserEntry("Visual Studio Code", "https://example.com", isBookmark: true, sortKey: 100);
        var profile = CreateProfile("Browser", entry);
        var matches = new List<(BrowserEntry Entry, ProfileEntries Profile, string Description, int Tier)>();

        FuzzyMatchService.IsMatchFunc = (pattern, text) => pattern == "vsc" && text == "Visual Studio Code";

        BrowserDataInstantProvider.CollectMatches(new List<BrowserEntry> { entry }, profile, "vsc", matches);

        Assert.HasCount(1, matches);
        Assert.AreEqual(2, matches[0].Tier);
    }

    [TestMethod]
    public void CollectMatches_MultiWordFuzzyAcrossTimeAndUrl_ReturnsTierThree()
    {
        var chromiumTicks = (new DateTimeOffset(new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Local)) - new DateTimeOffset(1601, 1, 1, 0, 0, 0, TimeSpan.Zero)).Ticks / 10;
        var entry = new BrowserEntry("Internal", "https://lan.example.internal/ui/#/proxies", isBookmark: false, sortKey: chromiumTicks);
        var profile = CreateProfile("Chrome", entry);
        var matches = new List<(BrowserEntry Entry, ProfileEntries Profile, string Description, int Tier)>();

        // Simulates fzf multi-word matching where "2026" and "01" are separated by space
        FuzzyMatchService.IsMatchFunc = (pattern, text) =>
            pattern == "2026 01" && text.Contains("2026") && text.Contains("01");

        BrowserDataInstantProvider.CollectMatches(new List<BrowserEntry> { entry }, profile, "2026 01", matches);

        Assert.HasCount(1, matches);
        Assert.AreEqual(3, matches[0].Tier);
    }

    [TestMethod]
    public void CollectMatches_CrossLineTitleAndSourceMatch_ReturnsTierThree()
    {
        var entry = new BrowserEntry("Proxy Settings", "https://example.com", isBookmark: true, sortKey: 100);
        var profile = CreateProfile("Chrome", entry);
        var matches = new List<(BrowserEntry Entry, ProfileEntries Profile, string Description, int Tier)>();

        // Simulates matching title "Proxy" and source "Chrome" simultaneously
        FuzzyMatchService.IsMatchFunc = (pattern, text) =>
            pattern == "Chrome Proxy" && text.Contains("Chrome") && text.Contains("Proxy");

        BrowserDataInstantProvider.CollectMatches(new List<BrowserEntry> { entry }, profile, "Chrome Proxy", matches);

        Assert.HasCount(1, matches);
        Assert.AreEqual(3, matches[0].Tier);
    }

    [TestMethod]
    public void CollectMatches_LiteralSubstringInProfileName_ReturnsTierThree()
    {
        var entry = new BrowserEntry("Dashboard", "https://corp.internal", isBookmark: true, sortKey: 100);
        var profile = CreateProfile("Chrome", entry);
        var matches = new List<(BrowserEntry Entry, ProfileEntries Profile, string Description, int Tier)>();

        BrowserDataInstantProvider.CollectMatches(new List<BrowserEntry> { entry }, profile, "Chrome", matches);

        Assert.HasCount(1, matches);
        Assert.AreEqual(3, matches[0].Tier);
    }

    [TestMethod]
    public void RankMatches_KeepsBestMatchPerUrlBeforeTakingLimit()
    {
        var titleMatch = new BrowserEntry("Dashboard", "https://example.com/ard", true, 1);
        var duplicate = new BrowserEntry("Home", titleMatch.Url, true, 10);
        var urlMatch = new BrowserEntry("Work", "https://work.example/ard", true, 2);
        var fuzzyMatch = new BrowserEntry("A Road", "https://road.example", true, 20);
        var chrome = CreateProfile("Chrome", duplicate, urlMatch, fuzzyMatch);
        var firefox = CreateProfile("Firefox", titleMatch);
        var matches = new List<(BrowserEntry Entry, ProfileEntries Profile, string Description, int Tier)>();
        FuzzyMatchService.IsMatchFunc = (query, text) => query == "ard" && text == "A Road";

        BrowserDataInstantProvider.CollectMatches(chrome.Bookmarks, chrome, "ard", matches);
        BrowserDataInstantProvider.CollectMatches(firefox.Bookmarks, firefox, "ard", matches);

        var ranked = BrowserDataInstantProvider.RankMatches(matches, BrowserDataSearchScope.Bookmarks, 2);
        CollectionAssert.AreEqual(new[] { titleMatch, urlMatch }, ranked.Select(match => match.Entry).ToArray());
    }

    [TestMethod]
    public void RankMatches_UsesVisitTimeAcrossBrowserFamilies()
    {
        var chrome = new BrowserEntry("Older", "https://example.com", false, 13411699200000000);
        var firefox = new BrowserEntry("Newer", chrome.Url, false, 1767312000000000, BrowserFamily.Firefox);
        var matches = new List<(BrowserEntry Entry, ProfileEntries Profile, string Description, int Tier)>
        {
            (chrome, CreateProfile("Chrome", chrome), string.Empty, 0),
            (firefox, CreateProfile("Firefox", firefox), string.Empty, 0)
        };

        var ranked = BrowserDataInstantProvider.RankMatches(matches, BrowserDataSearchScope.History, 8);
        Assert.AreSame(firefox, ranked.Single().Entry);
    }

    [TestMethod]
    public void CollectMatches_EmptyQuery_MatchesAllWithTierZero()
    {
        var e1 = new BrowserEntry("A", "https://a.com", isBookmark: true, sortKey: 10);
        var e2 = new BrowserEntry("B", "https://b.com", isBookmark: true, sortKey: 20);
        var profile = CreateProfile("Chrome", e1, e2);
        var matches = new List<(BrowserEntry Entry, ProfileEntries Profile, string Description, int Tier)>();

        BrowserDataInstantProvider.CollectMatches(new List<BrowserEntry> { e1, e2 }, profile, string.Empty, matches);

        Assert.HasCount(2, matches);
        Assert.AreEqual(0, matches[0].Tier);
        Assert.AreEqual(0, matches[1].Tier);
    }

    [TestMethod]
    public void GetHighlightMask_SingleCharacterTerm_ReturnsMaskFromService()
    {
        FuzzyMatchService.GetHighlightMaskFunc = (text, term) => new bool[text.Length];
        var provider = new BrowserDataInstantProvider();

        var mask = provider.GetHighlightMask("Example Title", "bb E");

        Assert.IsNotNull(mask);
        Assert.HasCount("Example Title".Length, mask);
    }

    [TestMethod]
    public void GetHighlightMask_EmptySearchTerm_ReturnsNull()
    {
        var provider = new BrowserDataInstantProvider();

        var mask = provider.GetHighlightMask("Example Title", "bb ");

        Assert.IsNull(mask);
    }
}
