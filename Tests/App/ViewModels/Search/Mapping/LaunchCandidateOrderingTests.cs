using Lertaro.App.ViewModels.Search.Mapping;
using Lertaro.Core.SearchIndex;
using Lertaro.App.Helpers;
using Lertaro.App.ViewModels.Search;
using System.Collections.Specialized;

namespace Lertaro.App.Tests.ViewModels.Search.Mapping;

[TestClass]
public sealed class LaunchCandidateOrderingTests
{
    private static SearchResultMapper.RankedCandidate Candidate(string name, string path, double weight = .55,
        bool history = false, bool application = false, bool directory = false) => new(
            new AppSearchResult { Name = name, FullPath = path, IsDir = directory, ResultKind = application ? "Application" : "File" },
            history, history ? 0 : int.MaxValue, int.MaxValue, new MatchRank(0, 0, weight), path);

    [TestMethod]
    [DataRow("wechat", "WeChat", null)]
    [DataRow("微信", "微信", null)]
    [DataRow("chrom", "Google Chrome", null)]
    [DataRow("lash", "Clash Verge", null)]
    [DataRow("vscode", "Visual Studio Code", "vscode")]
    [DataRow("wx", "微信", "wx")]
    [DataRow("weix", "微信", "weixin")]
    public void StrongApplicationMatchesBeatSameStemFiles(string query, string title, string? alias)
    {
        var fuzzy = FuzzyQuery.Parse(query);
        var application = Candidate(title, @"shell:AppsFolder\app", application: true) with
        {
            Match = fuzzy.BestMatch(title, alias == null ? [] : [alias]),
            IsExactAliasMatch = query == alias,
            TypeRank = 1
        };
        var noise = new[] { ".json", ".log", ".png", ".txt", ".dll" }.Select(extension =>
        {
            var name = query + extension;
            return Candidate(name, @"C:\Users\User\AppData\Local\Cache\" + name, history: true)
                with { Match = fuzzy.Rank(name), TypeRank = 0 };
        });

        Assert.AreSame(application.Result, Order(query, [.. noise, application])[0].Result);
    }

    [TestMethod]
    [DataRow("chrome.json", "chrome.json")]
    [DataRow("wechat.log", "wechat.log")]
    [DataRow(".log", "wechat.log")]
    [DataRow(@"C:\Cache\chrome.json", "chrome.json")]
    [DataRow("Cache/chrome.json", "chrome.json")]
    public void ExplicitFileIntentKeepsTheRequestedFileFirst(string query, string fileName)
    {
        var file = Candidate(fileName, @"C:\Cache\" + fileName, .2);
        var app = Candidate(query, @"shell:AppsFolder\app", 1, history: true, application: true)
            with { IsExactAliasMatch = true };
        Assert.AreSame(file.Result, Order(query, app, file)[0].Result);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void LateApplicationRisesAboveAnEarlierFileWithoutResettingResults(bool automaticSelection)
    {
        const string query = "chrom";
        var fuzzy = FuzzyQuery.Parse(query);
        var file = Candidate("chrom.json", @"C:\Cache\chrom.json") with { Match = fuzzy.Rank("chrom.json") };
        var app = Candidate("Google Chrome", @"C:\Apps\chrome.exe", application: true)
            with { Match = fuzzy.Rank("Google Chrome") };
        var rows = new ObservableRangeCollection<AppSearchResult>();
        AppSearchResult? selected = null;
        var selectedByDefault = SearchResultsReconciler.Replace(rows, Order(query, file).Select(c => c.Result),
            selected, row => selected = row);
        Assert.IsTrue(selectedByDefault);
        Assert.AreSame(file.Result, selected);
        rows.CollectionChanged += (_, e) => Assert.AreNotEqual(NotifyCollectionChangedAction.Reset, e.Action);

        var refreshedFile = Candidate(file.Result.Name, file.Result.FullPath) with { Match = file.Match };
        var ranked = Order(query, refreshedFile, app);
        var followsTop = SearchResultsReconciler.Replace(rows, ranked.Select(c => c.Result), selected,
            row => selected = row, automaticSelection);

        Assert.AreSame(app.Result, rows[0]);
        Assert.AreSame(file.Result, rows[1]);
        Assert.AreSame(automaticSelection ? app.Result : file.Result, selected);
        Assert.AreEqual(automaticSelection, followsTop);
    }

    // Replay the same corpus for each typed query and pin both launch identity and extension intent.
    [TestMethod]
    [DataRow("CopperFinch", "星槐画板 CopperFinch", 1)]
    [DataRow("CopperFinch.exe", "CopperFinch.exe", 1)]
    [DataRow("星槐画板", "星槐画板 CopperFinch", 3)]
    public void ReplayLaunchRanking(string query, string target, int maximumRank)
    {
        var names = new[] { "CopperFinch", "CopperFinch.exe", "星槐画板 CopperFinch", "CopperFinch 说明.txt" };
        var paths = new[] { @"C:\Docs\CopperFinch", @"C:\Apps\CopperFinch.exe", @"C:\Programs\星槐画板.lnk", @"C:\Docs\CopperFinch 说明.txt" };
        var fuzzy = FuzzyQuery.Parse(query);
        var candidates = names.Select((name, i) => Candidate(name, paths[i], application: i == 2, directory: i == 0)
            with { Match = fuzzy.Rank(name) }).ToList();
        var results = LaunchCandidateOrdering.Order(candidates, query,
            path => path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? new(paths[1], "", "") : null);
        var position = results.ToList().FindIndex(row => row.Result.Name == target);
        Assert.IsTrue(position >= 0 && position < maximumRank, $"{query}: {string.Join(", ", results.Select(row => row.Result.Name))}");
    }

    [TestMethod]
    public void ExactSteamLaunchBeatsSameNamedFoldersWithTheDefaultFilesFirstOrder()
    {
        var fuzzy = FuzzyQuery.Parse("steam");
        var folder = Candidate("Steam", @"C:\Apps\Steam", directory: true, history: true)
            with { TypeRank = 0, Match = fuzzy.Rank("Steam") };
        var executable = Candidate("steam.exe", @"C:\Apps\Steam\steam.exe")
            with { TypeRank = 0, Match = fuzzy.Rank("steam.exe") };
        var shortcut = Candidate("Steam", @"C:\StartMenu\Steam.lnk", application: true)
            with { TypeRank = 1, Match = fuzzy.Rank("Steam") };
        var results = LaunchCandidateOrdering.Order(new() { folder, executable, shortcut }, "steam",
            _ => new(@"C:\Apps\Steam\steam.exe", "", @"C:\Apps\Steam"));
        Assert.AreSame(shortcut.Result, results[0].Result);
        Assert.AreSame(folder.Result, results[1].Result);
        Assert.HasCount(2, results);
    }

    [TestMethod]
    public void ExactExecutableBeatsSameNamedFolderEvenWithoutAnApplicationProvider()
    {
        var fuzzy = FuzzyQuery.Parse("steam");
        var folder = Candidate("Steam", @"C:\Apps\Steam", directory: true)
            with { Match = fuzzy.Rank("Steam") };
        var executable = Candidate("steam.exe", @"C:\Apps\Steam\steam.exe")
            with { Match = fuzzy.Rank("steam.exe") };
        Assert.AreSame(executable.Result, Order("steam", folder, executable)[0].Result);
    }

    [TestMethod]
    public void FilesFirstTypeOrderDoesNotOverrideLaunchPreferenceForSimilarMatches()
    {
        var file = Candidate("Editor notes", @"C:\Work\notes.txt") with { TypeRank = 0 };
        var application = Candidate("Editor Professional", @"shell:AppsFolder\editor", application: true)
            with { TypeRank = 1 };
        Assert.AreSame(application.Result, Order("edi", file, application)[0].Result);
    }

    [TestMethod]
    public void AStrongerFileMatchStillBeatsAFuzzyApplicationWithFilesOrderedLast()
    {
        var file = Candidate("Notes", @"C:\Work\Notes.txt", .85) with { TypeRank = 1 };
        var application = Candidate("Notes Tool", @"C:\Apps\NotesTool.exe", .4, application: true)
            with { TypeRank = 0, Match = new MatchRank(0, 0, .4, MatchRank.ShapeScattered) };
        Assert.AreSame(file.Result, Order("note", application, file)[0].Result);
    }

    [TestMethod]
    public void QQApplicationKeepsItsTitleAndLaunchCallbackInsteadOfTheIndexedShortcutRow()
    {
        var fuzzy = FuzzyQuery.Parse("qq");
        var link = Candidate("QQ.lnk", @"C:\StartMenu\QQ.lnk")
            with { TypeRank = 0, Match = fuzzy.Rank("QQ.lnk") };
        var application = Candidate("QQ", link.Result.FullPath, application: true)
            with { TypeRank = 1, Match = fuzzy.Rank("QQ") };
        application.Result.InstantResultOnExecute = () => { };
        var results = LaunchCandidateOrdering.Order(new() { link, application }, "qq",
            _ => new(@"C:\Apps\QQ\QQ.exe", "", @"C:\Apps\QQ"));
        Assert.AreSame(application.Result, Assert.ContainsSingle(results).Result);
        Assert.AreEqual("QQ", results[0].Result.Name);
        Assert.IsNotNull(results[0].Result.InstantResultOnExecute);
    }

    [TestMethod]
    public void CatalogApplicationWinsAnEquivalentCopiedShortcutEvenWhenItsPathIsLonger()
    {
        var link = Candidate("QQ.lnk", @"C:\Panel\QQ.lnk") with { TypeRank = 0 };
        var application = Candidate("QQ", @"C:\StartMenu\Programs\Tencent\QQ.lnk", application: true)
            with { TypeRank = 1 };
        var results = LaunchCandidateOrdering.Order(new() { link, application }, "qq",
            _ => new(@"C:\Apps\QQ\QQ.exe", "", ""));
        Assert.AreSame(application.Result, Assert.ContainsSingle(results).Result);
    }

    [TestMethod]
    public void FolderShortcutLabeledApplicationDoesNotTakeTheApplicationTitlePreference()
    {
        var file = Candidate("Workspace notes", @"C:\Work\notes.txt") with { TypeRank = 0 };
        var folder = Candidate("Workspace link", @"C:\Links\Workspace.lnk", application: true)
            with { TypeRank = 1 };
        var results = LaunchCandidateOrdering.Order(new() { folder, file }, "work",
            _ => new(@"C:\Work", "", ""));
        Assert.AreSame(file.Result, results[0].Result);
    }

    [TestMethod]
    [DataRow("wx", 0)]
    [DataRow("weixin", 2)]
    public void CompletePinyinAndInitialsMatchBeatsAnExactlyNamedFolder(string query, int tier)
    {
        var application = Candidate("微信", @"C:\StartMenu\Weixin.lnk", application: true)
            with { TypeRank = 1, Match = new MatchRank(tier, 0, 1) };
        var folder = Candidate(query, @"C:\Work\folder", 1, directory: true) with { TypeRank = 0 };
        var results = LaunchCandidateOrdering.Order(new() { folder, application }, query,
            _ => new(@"C:\Apps\Weixin.exe", "", ""));
        Assert.AreSame(application.Result, results[0].Result);
    }

    [TestMethod]
    public void ScatteredAliasDoesNotOverrideAnExactFileName()
    {
        var application = Candidate("微信工具", @"C:\Apps\WeixinTools.exe", .7, application: true)
            with { Match = new MatchRank(MatchRank.TierInitials, 0, .7, MatchRank.ShapeScattered) };
        var file = Candidate("wx", @"C:\Work\wx.txt", .7);
        Assert.AreSame(file.Result, Order("wx", application, file)[0].Result);
    }

    [TestMethod]
    public void FullAliasCoverageDoesNotOverrideAnExplicitFileExtension()
    {
        var application = Candidate("微信", @"C:\Apps\Weixin.exe", 1, application: true) with { IsExactAliasMatch = true };
        var file = Candidate("wx.txt", @"C:\Work\wx.txt", .7);
        Assert.AreSame(file.Result, Order("wx.txt", application, file)[0].Result);
    }

    [TestMethod]
    public void AnExplicitlyRequestedSupportApplicationBeatsItsSameNamedFolder()
    {
        var application = Candidate("Uninstall Editor", @"C:\Apps\unins000.exe", 1, application: true);
        var folder = Candidate("Uninstall Editor", @"C:\Work\Uninstall Editor", 1, directory: true);
        Assert.AreSame(application.Result, Order("Uninstall Editor", folder, application)[0].Result);
    }

    [TestMethod]
    public void CompleteMixedLanguageAliasKeepsItsExactPreferenceDespiteWordAveragedWeight()
    {
        var application = Candidate("Office 语言首选项", @"C:\Apps\OfficeLanguage.exe", .46, application: true)
            with { IsExactAliasMatch = true };
        var folder = Candidate("officeyysxx", @"C:\Work\officeyysxx", 1, directory: true);
        Assert.AreSame(application.Result, Order("officeyysxx", folder, application)[0].Result);
    }

    [TestMethod]
    [DataRow("Lertaro.App")]
    [DataRow("Battle.net Launcher")]
    public void DotInAnExactApplicationAliasIsNotMistakenForARequestedFileExtension(string query)
    {
        var application = Candidate("Friendly name", @"C:\Apps\launcher.exe", 1, application: true)
            with { IsExactAliasMatch = true };
        var folder = Candidate(query, @"C:\Work\folder", 1, directory: true);
        Assert.AreSame(application.Result, Order(query, folder, application)[0].Result);
    }

    [TestMethod]
    public void ExactDocumentBeatsFuzzyApplicationAndOldHistory()
    {
        var exact = Candidate("report.docx", @"C:\Work\report.docx", .4);
        var app = Candidate("Report Designer", @"C:\Apps\report.exe", .9, application: true);
        var history = Candidate("old report.docx", @"C:\Work\old report.docx", .9, history: true);
        Assert.AreSame(exact.Result, Order("report.docx", history, app, exact)[0].Result);
    }

    [TestMethod]
    public void SimilarMatchesPreferApplicationEntryThenExeThenFilesThenSupportTools()
    {
        var file = Candidate("Editor notes", @"C:\Work\notes.txt");
        var exe = Candidate("Editor", @"C:\Apps\editor.exe");
        var app = Candidate("Editor Professional", @"shell:AppsFolder\editor", application: true);
        var updater = Candidate("Editor Updater", @"C:\Apps\EditorUpdater.exe");
        var result = Order("edi", updater, file, exe, app);
        CollectionAssert.AreEqual(new[] { app.Result, exe.Result, file.Result, updater.Result }, result.Select(item => item.Result).ToArray());
    }

    [TestMethod]
    public void MuchBetterMatchBeatsApplicationPreferenceAndHistory()
    {
        var file = Candidate("Notes", @"C:\Work\Notes.txt", .85);
        var app = Candidate("Notes Tool", @"C:\Apps\NotesTool.exe", .4, history: true, application: true)
            with { Match = new MatchRank(0, 0, .4, MatchRank.ShapeScattered) };
        Assert.AreSame(file.Result, Order("note", app, file)[0].Result);
    }

    [TestMethod]
    public void HistoryHelpsCloseMatchesWithoutBeingAnAbsoluteTopTier()
    {
        var used = Candidate("Known", @"C:\Work\Known.txt", .51, history: true);
        var newFile = Candidate("Other", @"C:\Work\Other.txt", .59);
        Assert.AreSame(used.Result, Order("o", newFile, used)[0].Result);
    }

    [TestMethod]
    public void HabitCanPutAPortableExecutableAheadOfAnEquallyNamedInstalledApp()
    {
        var query = FuzzyQuery.Parse("editor");
        var portable = Candidate("Editor.exe", @"D:\Portable\Editor.exe") with { Match = query.Rank("Editor.exe") };
        var installed = Candidate("Editor", @"shell:AppsFolder\editor", application: true) with { Match = query.Rank("Editor") };
        var opens = new Dictionary<string, int> { [portable.NormalizedPath] = 12 };

        var ranked = LaunchCandidateOrdering.Order([installed, portable], "editor", _ => null, opens);

        Assert.AreSame(portable.Result, ranked[0].Result);
    }

    [TestMethod]
    public void EquivalentShortcutInheritsUsageFromItsExecutable()
    {
        var executable = Candidate("Editor.exe", @"D:\Apps\Editor.exe", history: true);
        var shortcut = Candidate("Launch Editor", @"C:\Links\Editor.lnk");
        var other = Candidate("Editor", @"shell:AppsFolder\editor", application: true);
        var opens = new Dictionary<string, int> { [executable.NormalizedPath] = 20, [other.NormalizedPath] = 3 };

        var ranked = LaunchCandidateOrdering.Order([other, shortcut, executable], "editor",
            _ => new(executable.Result.FullPath, "", ""), opens);

        Assert.AreSame(shortcut.Result, ranked[0].Result);
        Assert.HasCount(2, ranked);
    }

    [TestMethod]
    public void ExplicitFileNameIgnoresCatalogTitleAndKeepsTheBinary()
    {
        var executable = Candidate("Editor.exe", @"D:\Apps\Editor.exe");
        var catalog = Candidate("Editor.exe", @"C:\Links\Editor.lnk", history: true, application: true);

        var ranked = LaunchCandidateOrdering.Order([catalog, executable], "editor.exe",
            _ => throw new AssertFailedException("Explicit file searches do not resolve shortcuts."));

        Assert.AreSame(executable.Result, ranked[0].Result);
    }

    [TestMethod]
    public void FolderAndDocumentLinksAreNotTreatedAsApplications()
    {
        var row = Candidate("Workspace", @"C:\Links\Workspace.lnk", application: true).Result;
        Assert.AreEqual(2, LaunchCandidateOrdering.LaunchRank(row, new(@"C:\Work", "", "")));
        Assert.AreEqual(2, LaunchCandidateOrdering.LaunchRank(row, new(@"C:\Work\notes.docx", "", "")));
        Assert.AreEqual(2, LaunchCandidateOrdering.LaunchRank(row, null));
        Assert.AreEqual(0, LaunchCandidateOrdering.LaunchRank(row, new(@"C:\Apps\Editor.exe", "", "")));
    }

    [TestMethod]
    public void EquivalentShortcutReplacesExeButArgumentsAndWorkingDirectoriesRemainDistinct()
    {
        var exe = Candidate("Editor", @"C:\Apps\Editor.exe");
        var shortcut = Candidate("Editor", @"C:\Links\Editor.lnk");
        var args = Candidate("Editor safe", @"C:\Links\Safe.lnk");
        var work = Candidate("Editor project", @"C:\Links\Project.lnk");
        LaunchShortcut? Read(string path) => path == shortcut.Result.FullPath ? new(@"C:\Apps\Editor.exe", "", @"C:\Apps")
            : path == args.Result.FullPath ? new(@"C:\Apps\Editor.exe", "--safe", "")
            : path == work.Result.FullPath ? new(@"C:\Apps\Editor.exe", "", @"C:\Project") : null;
        var results = LaunchCandidateOrdering.Order(new() { exe, shortcut, args, work }, "edi", Read);
        Assert.HasCount(3, results);
        Assert.IsFalse(results.Any(item => ReferenceEquals(item.Result, exe.Result)));
        Assert.IsTrue(results.Any(item => ReferenceEquals(item.Result, shortcut.Result)));
        Assert.IsTrue(results.Any(item => ReferenceEquals(item.Result, args.Result)));
        Assert.IsTrue(results.Any(item => ReferenceEquals(item.Result, work.Result)));
        Assert.AreEqual(shortcut.Result.FullPath, results.First().Result.FullPath);
    }

    [TestMethod]
    public void ShortcutReplacementRetainsTheBetterExecutableMatch()
    {
        var exe = Candidate("Editor.exe", @"C:\Apps\Editor.exe", .9);
        var link = Candidate("Launch Editor", @"C:\Links\Launch Editor.lnk", .3);
        var document = Candidate("Editor notes", @"C:\Work\Editor notes.txt", .7);
        var result = LaunchCandidateOrdering.Order(new() { document, link, exe }, "Editor",
            _ => new(@"C:\Apps\Editor.exe", "", ""));
        Assert.HasCount(2, result);
        Assert.AreSame(link.Result, result[0].Result);
    }

    [TestMethod]
    public void SameNamedProgramsWithDifferentTargetsAreNotMerged()
    {
        var a = Candidate("Editor", @"C:\A\Editor.exe");
        var b = Candidate("Editor", @"C:\B\Editor.exe");
        Assert.HasCount(2, Order("edi", a, b));
    }

    [TestMethod]
    public void ExplicitExeExtensionKeepsTheRequestedExecutable()
    {
        var exe = Candidate("Editor.exe", @"C:\Apps\Editor.exe");
        var shortcut = Candidate("Editor", @"C:\Links\Editor.lnk");
        var result = LaunchCandidateOrdering.Order(new() { shortcut, exe }, "Editor.exe", _ => new(@"C:\Apps\Editor.exe", "", ""));
        Assert.AreSame(exe.Result, result[0].Result);
        Assert.HasCount(2, result);
    }

    [TestMethod]
    [DataRow(false, null, false, false, null, true)]
    [DataRow(true, null, false, false, null, false)]
    [DataRow(false, @"C:\Work", false, false, null, false)]
    [DataRow(false, null, true, false, null, false)]
    [DataRow(false, null, false, true, null, false)]
    [DataRow(false, null, false, false, "Files", false)]
    public void LaunchOrderingOnlyAppliesToUnscopedGlobalQueries(bool inline, string? scope, bool filtered,
        bool foldersOnly, string? trigger, bool expected)
        => Assert.AreEqual(expected, LaunchCandidateOrdering.Applies(inline, scope, filtered, foldersOnly, trigger));

    [TestMethod]
    public void SameExecutableWithDifferentParametersAndWorkingFoldersRemainsSelectable()
    {
        var normal = Candidate("Editor", @"C:\Apps\Editor.exe", application: true);
        var work = Candidate("Editor", normal.Result.FullPath, application: true);
        work.Result.ApplicationArguments = "--profile Work";
        var lower = Candidate("Editor", normal.Result.FullPath, application: true);
        lower.Result.ApplicationArguments = "--profile work";
        var folder = Candidate("Editor", normal.Result.FullPath, application: true);
        folder.Result.ApplicationWorkingDirectory = @"C:\Projects";
        Assert.HasCount(4, Order("Editor", normal, work, lower, folder));
    }

    [TestMethod]
    public void ShortcutWithCustomWorkingFolderRemainsSeparateFromDefaultLaunch()
    {
        var normal = Candidate("Editor", @"C:\Links\Editor.lnk", application: true);
        var custom = Candidate("Work editor", normal.Result.FullPath, application: true);
        custom.Result.ApplicationWorkingDirectory = @"C:\Projects";
        Assert.HasCount(2, LaunchCandidateOrdering.Order([normal, custom], "edi", _ => new(@"C:\Apps\Editor.exe", "", @"C:\Apps")));
    }

    [TestMethod]
    public void WholeWordFileBeatsScatteredApplicationWithoutChangingExactLaunchPreference()
    {
        var fuzzy = FuzzyQuery.Parse("atlas");
        var whole = Candidate("code-atlas", @"C:\Work\code-atlas.txt") with { Match = fuzzy.Rank("code-atlas") };
        var scattered = Candidate("AutofillStates", @"C:\Apps\AutofillStates.exe", application: true)
            with { Match = fuzzy.Rank("AutofillStates") };
        Assert.AreSame(whole.Result, Order("atlas", scattered, whole)[0].Result);
    }

    [TestMethod]
    public void ComparableFilesPreferRecentThenShallowPaths()
    {
        var old = Candidate("report-a", @"C:\Work\a.txt") with { RecencyBand = RankSignals.BandOlder, Depth = 1 };
        var deep = Candidate("report-b", @"C:\Work\Deep\b.txt") with { RecencyBand = RankSignals.BandToday, Depth = 9 };
        var shallow = Candidate("report-c", @"C:\Work\c.txt") with { RecencyBand = RankSignals.BandToday, Depth = 3 };
        var results = Order("rep", old, deep, shallow);
        Assert.AreSame(shallow.Result, results[0].Result);
        Assert.AreSame(deep.Result, results[1].Result);
        Assert.AreSame(old.Result, results[2].Result);
    }

    [TestMethod]
    public void LiteralApplicationNameBeatsAnotherProgramsSharedAlias()
    {
        var literal = Candidate("Code", @"C:\Apps\Code.exe", application: true);
        var alias = Candidate("Code Helper", @"C:\Apps\Tools.exe", application: true) with { IsExactAliasMatch = true };
        Assert.AreSame(literal.Result, Order("Code", alias, literal)[0].Result);
    }

    [TestMethod]
    public void ExecutableNameAliasKeepsTheCatalogTitleAheadOfARawShortcutAndOtherBinaries()
    {
        var main = Candidate("AutoCAD 2023", @"C:\Menu\AutoCAD.lnk", application: true) with { IsExactAliasMatch = true };
        var alternate = Candidate("acad.lnk", @"C:\Other\acad.lnk");
        var exe = Candidate("acad.exe", @"C:\Old\acad.exe");
        var ranked = LaunchCandidateOrdering.Order([alternate, exe, main], "acad", path =>
            new(@"C:\CAD\acad.exe", path == main.NormalizedPath ? "/language zh-CN" : "", ""));
        Assert.AreSame(main.Result, ranked[0].Result);
        Assert.HasCount(3, ranked);
    }

    [TestMethod]
    [DataRow("CopperFinch", "Copper Finch Studio")]
    [DataRow("Finch Copper", "Copper Finch Studio")]
    [DataRow("Desk", "Desk")]
    public void SharedLaunchTargetShowsTheNameThatExplainsTheQuery(string query, string title)
    {
        var desktop = Candidate("Desk", @"C:\Desk.lnk", application: true);
        var product = Candidate("Copper Finch Studio", @"C:\Menu\Copper Finch Studio.lnk", application: true);
        var exe = Candidate("CopperFinch.exe", @"C:\Apps\CopperFinch.exe");
        var ordered = LaunchCandidateOrdering.Order([desktop, product, exe], query,
            _ => new(exe.NormalizedPath, "", ""));
        Assert.AreEqual(title, Assert.ContainsSingle(ordered).Result.Name);
    }

    [TestMethod]
    public void IdenticalApplicationTitlesShowTheInstallationOrProfileThatDistinguishesThem()
    {
        var regular = Candidate("Editor", @"C:\Apps\Editor.exe", application: true);
        var work = Candidate("Editor", regular.NormalizedPath, application: true);
        work.Result.ApplicationArguments = "--profile Work";
        var other = Candidate("Viewer", @"C:\Apps\Viewer.exe", application: true);
        Assert.HasCount(3, Order("e", regular, work, other));
        Assert.AreEqual(regular.NormalizedPath, regular.Result.ParentDir);
        StringAssert.Contains(work.Result.ParentDir, "--profile Work");
        Assert.IsTrue(work.Result.HasPathSubtitle);
        Assert.IsFalse(other.Result.HasPathSubtitle);
    }

    private static List<SearchResultMapper.RankedCandidate> Order(string query, params SearchResultMapper.RankedCandidate[] candidates)
        => LaunchCandidateOrdering.Order(candidates.ToList(), query, _ => null);
}
