using Lertaro.App.Services;

namespace Lertaro.App.Tests.Services.InlineSearch;

[TestClass]
public sealed class InlineSearchManagerTests
{
    [TestMethod]
    [DataRow(0)]
    [DataRow(200)]
    public void LogoDismissal_BlocksAutomaticRefreshUntilLeavingTheHost(int nextHost)
    {
        var summon = new InlineSearchWindowCreationSupport(InlineSearchManager.Instance);
        summon.DismissForHost(100);
        summon.ObserveHost(100);
        Assert.IsFalse(summon.AllowsAutomaticSummon(100));
        summon.ObserveHost(nextHost);
        Assert.AreEqual(nextHost != 0, summon.AllowsAutomaticSummon(nextHost));
        summon.ObserveHost(100);
        Assert.IsTrue(summon.AllowsAutomaticSummon(100));
    }
}
