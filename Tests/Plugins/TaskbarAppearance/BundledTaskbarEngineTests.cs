using System.Text.Json.Nodes;

namespace Lertaro.Plugins.TaskbarAppearance.Tests;

[TestClass]
public sealed class BundledTaskbarEngineTests
{
    [TestMethod]
    [DataRow("../outside.exe")]
    [DataRow("..\\outside.exe")]
    [DataRow(@"C:\outside.exe")]
    public void ManifestCannotEscapeItsRoot(string path)
        => Assert.Throws<InvalidDataException>(() => BundledTaskbarEngine.SafePath(@"D:\Runtime", path));

    [TestMethod]
    public void ManifestKeepsNestedAssetsInsideRuntime()
        => Assert.AreEqual(@"D:\Runtime\Assets\SplashScreen.jpeg", BundledTaskbarEngine.SafePath(@"D:\Runtime", "Assets/SplashScreen.jpeg"));

    [TestMethod]
    public void BundledEngineHidesItsTrayButExternalConfigurationKeepsUserChoice()
    {
        var bundled = JsonNode.Parse(TaskbarConfiguration.Build("{}", new() { Enabled = true, IsBundled = true }))!;
        Assert.IsTrue(bundled["hide_tray"]!.GetValue<bool>());
        var external = JsonNode.Parse(TaskbarConfiguration.Build("{\"hide_tray\":false}", new() { Enabled = true }))!;
        Assert.IsFalse(external["hide_tray"]!.GetValue<bool>());
    }

    [TestMethod]
    public void ManagedEnginePathDetectsBundledVersionsAndExcludesExternal()
    {
        var root = @"C:\Users\demo\AppData\Local\Lertaro\Taskbar";
        Assert.IsTrue(TaskbarEngine.IsManagedEnginePath($@"{root}\2026.2-x64\TranslucentTB.exe", root));
        Assert.IsTrue(TaskbarEngine.IsManagedEnginePath($@"{root}\2026.4-x64\TranslucentTB.exe", root));
        Assert.IsFalse(TaskbarEngine.IsManagedEnginePath(@"C:\Program Files\TranslucentTB\TranslucentTB.exe", root));
        Assert.IsFalse(TaskbarEngine.IsManagedEnginePath($@"{root}Other\TranslucentTB.exe", root));
        Assert.IsFalse(TaskbarEngine.IsManagedEnginePath(null, root));
    }
}
