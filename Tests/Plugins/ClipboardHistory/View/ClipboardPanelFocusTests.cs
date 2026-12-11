using System.Windows;
using System.Windows.Interop;
using Lertaro.PluginSdk.Windows;
using Lertaro.Plugins.ClipboardHistory.View;

namespace Lertaro.Plugins.ClipboardHistory.Tests.View;

[TestClass]
[DoNotParallelize]
public sealed class ClipboardPanelFocusTests
{
    [STATestMethod]
    public void PassiveWindowStylesAreAppliedOnCreationAndSearchClearsNoActivate()
    {
        var window = new PluginWindow("Clipboard focus test");
        var panel = new ClipboardPanelView();
        window.ContentHostControl.Content = panel;
        ClipboardPanelView.ConfigurePassiveWindow(window);
        try
        {
            var hwnd = new WindowInteropHelper(window).EnsureHandle();
            const int passiveStyles = ClipboardPanelView.WsExNoActivate | ClipboardPanelView.WsExToolWindow;
            Assert.AreEqual(passiveStyles, ClipboardPanelView.ReadExtendedStyle(hwnd) & passiveStyles);
            window.Show();
            panel.EnterSearchMode();
            Assert.AreEqual(ClipboardPanelView.WsExToolWindow, ClipboardPanelView.ReadExtendedStyle(hwnd) & passiveStyles);
        }
        finally { window.Close(); }
    }

    [STATestMethod]
    public void TryShowKeepsForegroundAndSearchBoxFocusUntouched()
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var target = new Window { Title = "Clipboard focus target", Width = 200, Height = 100 };
        try
        {
            target.Show();
            var foreground = ClipboardPassiveInput.GetForegroundWindow();
            Assert.IsTrue(ClipboardPanelView.TryShow());
            var window = app.Windows.OfType<PluginWindow>().Single();
            var panel = (ClipboardPanelView)window.ContentHostControl.Content;
            Assert.IsTrue(panel.IsPassive);
            Assert.IsFalse(window.IsActive);
            Assert.IsFalse(panel.SearchBox.IsKeyboardFocused);
            Assert.AreEqual(foreground, ClipboardPassiveInput.GetForegroundWindow());
            Assert.IsTrue(ClipboardPanelView.TryShow());
            Assert.IsFalse(window.IsVisible);
            Assert.IsFalse(panel.IsPassive);
        }
        finally
        {
            ClipboardPanelView.CloseOpenPanel();
            target.Close();
            app.Shutdown();
        }
    }

    [TestMethod]
    [DataRow(0, false)]
    [DataRow(1, false)]
    [DataRow(2, false)]
    [DataRow(3, true)]
    public void ForegroundChangesDismissOnlyForAnotherWindow(int foreground, bool expected) =>
        Assert.AreEqual(expected, ClipboardPassiveInput.ShouldCloseForForeground(foreground, panel: 1, originalForeground: 2));
}
