using Lertaro.Core.Hook;
using Lertaro.Core.Hook.InlineSearch;
using Lertaro.PluginSdk.Abstractions.Plugins.WindowAdapters;

namespace Lertaro.Core.Tests.Hook.InlineSearch;

[TestClass]
public sealed class GlobalHotkeyDetectorTests
{
    [TestMethod]
    public void QuickPanelHotkey_RemainsAvailableAfterAnotherCtrlChord()
    {
        var settings = new UserSettings();
        settings.Hotkeys.QuickPanelHotkey = "Ctrl+F2";
        var detector = new GlobalHotkeyDetector(settings, new ExplorerTracker());

        detector.OnKeyDown(0xA2);
        Assert.IsFalse(detector.CheckQuickPanelHotkey(0x4E, out _));
        detector.OnKeyUp(0x4E);
        detector.OnKeyUp(0xA2);

        detector.OnKeyDown(0xA2);
        var triggered = detector.CheckQuickPanelHotkey(0x71, out var consumeKey);

        Assert.IsTrue(triggered);
        Assert.IsTrue(consumeKey);
    }

    [TestMethod]
    public void ClipboardPanelHotkey_DefaultConsumesAltVAndLeavesWinVToWindows()
    {
        var settings = new UserSettings();
        var detector = new GlobalHotkeyDetector(settings, new ExplorerTracker());

        detector.OnKeyDown(0xA4);
        Assert.IsTrue(detector.CheckClipboardPanelHotkey(0x56, out var consumeKey));
        Assert.IsTrue(consumeKey);
        detector.OnKeyUp(0xA4);

        detector.OnKeyDown(0x5B);
        Assert.IsFalse(detector.CheckClipboardPanelHotkey(0x56, out consumeKey));
        Assert.IsFalse(consumeKey);
    }

    [TestMethod]
    public void DisabledClipboardPluginLeavesWindowsShortcutsAvailable()
    {
        var settings = new UserSettings { DisabledPluginAssemblies = ["LERTARO.PLUGINS.CLIPBOARDHISTORY.DLL"] };
        var detector = new GlobalHotkeyDetector(settings, new ExplorerTracker());

        detector.OnKeyDown(0xA4);
        Assert.IsFalse(detector.CheckClipboardPanelHotkey(0x56, out var consumePanel));
        Assert.IsFalse(consumePanel);

        detector.OnKeyUp(0xA4);
        detector.OnKeyDown(0x5B);
        detector.OnKeyDown(0xA2);
        Assert.IsFalse(detector.CheckClipboardQuickPasteSlot(0x33, out var slot, out var consumeSlot));
        Assert.AreEqual(0, slot);
        Assert.IsFalse(consumeSlot);
    }

    [TestMethod]
    public void ClipboardQuickPaste_MatchesCtrlWinDigitAndConsumes()
    {
        var settings = new UserSettings();
        var detector = new GlobalHotkeyDetector(settings, new ExplorerTracker());

        detector.OnKeyDown(0x5B); // Win
        detector.OnKeyDown(0xA2); // Ctrl
        Assert.IsTrue(detector.CheckClipboardQuickPasteSlot(0x33, out var slot, out var consume));
        Assert.AreEqual(3, slot);
        Assert.IsTrue(consume);

        // Non-digits and unpressed modifiers do not match.
        Assert.IsFalse(detector.CheckClipboardQuickPasteSlot(0x41, out _, out _));
    }

    [TestMethod]
    public void ClipboardQuickPaste_SettingOff_DoesNotMatchOrConsume()
    {
        var settings = new UserSettings();
        settings.Hotkeys.ClipboardQuickPasteSlots = false;
        var detector = new GlobalHotkeyDetector(settings, new ExplorerTracker());

        detector.OnKeyDown(0x5B);
        detector.OnKeyDown(0xA2);
        Assert.IsFalse(detector.CheckClipboardQuickPasteSlot(0x33, out _, out var consume));
        Assert.IsFalse(consume);
    }

    [TestMethod]
    public void ToggleHotkey_RecognizesTrackedAltState()
    {
        var settings = new UserSettings();
        settings.Hotkeys.ToggleWindowHotkey = "Alt+Space";
        var detector = new GlobalHotkeyDetector(settings, new ExplorerTracker());

        detector.OnKeyDown(0xA4);
        var triggered = detector.CheckToggleWindowHotkey(0x20, 1000, out var consumeKey, null);

        Assert.IsTrue(triggered);
        Assert.IsTrue(consumeKey);
    }

    [TestMethod]
    public void GlobalToggleAndQuickNavigationAcceptDoubleTapOfAnyKey()
    {
        var settings = new UserSettings();
        settings.Hotkeys.ToggleWindowHotkey = "DoubleTap:F2";
        settings.Hotkeys.QuickNavigationHotkey = "DoubleTap:F3";
        var detector = new GlobalHotkeyDetector(settings, new ExplorerTracker());

        detector.OnKeyDown(0x71);
        Assert.IsFalse(detector.CheckToggleWindowHotkey(0x71, 100, out var consumeToggle, null));
        Assert.IsFalse(consumeToggle);
        detector.OnKeyUp(0x71);
        detector.OnKeyDown(0x71);
        Assert.IsTrue(detector.CheckToggleWindowHotkey(0x71, 250, out consumeToggle, null));
        Assert.IsTrue(consumeToggle);
        detector.OnKeyUp(0x71);

        detector.OnKeyDown(0x72);
        Assert.IsFalse(detector.CheckQuickNavigationHotkey(0x72, out var consumeNavigation, 500));
        Assert.IsFalse(consumeNavigation);
        detector.OnKeyUp(0x72);
        detector.OnKeyDown(0x72);
        Assert.IsTrue(detector.CheckQuickNavigationHotkey(0x72, out consumeNavigation, 650));
        Assert.IsTrue(consumeNavigation);
    }

    [TestMethod]
    [DataRow(true, false, false)]
    [DataRow(false, true, false)]
    [DataRow(false, false, true)]
    [DataRow(false, false, false)]
    public void KeyboardHookFavoriteDoubleTapOnlyFiresAndConsumesWhenAllowed(bool blacklisted, bool fullscreenBlocked, bool paused)
    {
        var settings = new UserSettings();
        settings.Favorites = [new FavoriteItemSetting { Hotkey = "DoubleTap:F2" }];
        using var hook = new KeyboardHookService(new ExplorerTracker(), settings);
        var fired = new List<int>();
        hook.OnFavoriteDoubleTapHotkey += fired.Add;
        const int key = 0x71;

        hook._hotkeyDetector.OnKeyDown(key);
        Assert.IsFalse(hook.TryHandleFavoriteDoubleTap(key, 100, false, false));
        hook._hotkeyDetector.OnKeyUp(key);
        hook._hotkeyDetector.OnKeyDown(key);
        hook.IsHotkeysDisabledTemporarily = paused;

        var allowed = !blacklisted && !fullscreenBlocked && !paused;
        Assert.AreEqual(allowed, hook.TryHandleFavoriteDoubleTap(key, 250, blacklisted, fullscreenBlocked));
        CollectionAssert.AreEqual(allowed ? new[] { 0 } : Array.Empty<int>(), fired);
    }

    [TestMethod]
    public void FavoriteDoubleTapPassesFirstKeyAndMatchesSecondReleasedPress()
    {
        var settings = new UserSettings();
        settings.Favorites = [new FavoriteItemSetting { Hotkey = "DoubleTap:F2" }];
        var detector = new GlobalHotkeyDetector(settings, new ExplorerTracker());

        detector.OnKeyDown(0x71);
        Assert.IsFalse(detector.CheckFavoriteDoubleTap(0x71, 100, out _));
        detector.OnKeyUp(0x71);
        detector.OnKeyDown(0x71);
        Assert.IsTrue(detector.CheckFavoriteDoubleTap(0x71, 250, out var ownerIndex));
        Assert.AreEqual(0, ownerIndex);
    }

    [TestMethod]
    public void QuickPanelDoubleTap_OtherKeyBetweenTapsStartsANewSequence()
    {
        var settings = new UserSettings();
        settings.Hotkeys.QuickPanelHotkey = "DoubleTap:F8";
        settings.Hotkeys.QuickPanelWakeBindings = [new() { Id = "double-tap", Kind = QuickPanelWakeKind.Keyboard, Key = "DoubleTap:F8" }];
        var detector = new GlobalHotkeyDetector(settings, new ExplorerTracker());

        detector.OnKeyDown(0x77);
        Assert.IsFalse(detector.CheckQuickPanelHotkey(0x77, out _, 100));
        detector.OnKeyUp(0x77);
        detector.OnKeyDown(0x78);
        detector.OnKeyUp(0x78);
        detector.OnKeyDown(0x77);
        Assert.IsFalse(detector.CheckQuickPanelHotkey(0x77, out _, 200));
        detector.OnKeyUp(0x77);
        detector.OnKeyDown(0x77);
        Assert.IsTrue(detector.CheckQuickPanelHotkey(0x77, out _, 250));
    }

    [TestMethod]
    public void FavoriteDoubleTapCollisionLeavesTheHostDoubleTapInControl()
    {
        var settings = new UserSettings();
        settings.Hotkeys.ToggleWindowHotkey = "DoubleTap:F2";
        settings.Favorites = [new FavoriteItemSetting { Hotkey = "DoubleTap:F2" }];
        var detector = new GlobalHotkeyDetector(settings, new ExplorerTracker());

        detector.OnKeyDown(0x71);
        Assert.IsFalse(detector.CheckFavoriteDoubleTap(0x71, 100, out _));
        Assert.IsFalse(detector.CheckToggleWindowHotkey(0x71, 100, out _, null));
        detector.OnKeyUp(0x71);
        detector.OnKeyDown(0x71);
        Assert.IsFalse(detector.CheckFavoriteDoubleTap(0x71, 250, out _));
        Assert.IsTrue(detector.CheckToggleWindowHotkey(0x71, 250, out var consumeKey, null));
        Assert.IsTrue(consumeKey);
    }

    [TestMethod]
    public void ReservedDoubleTapWinIsNeverMatchedAsAFavorite()
    {
        var settings = new UserSettings();
        settings.Favorites = [new FavoriteItemSetting { Hotkey = "DoubleTap:Win" }];
        var detector = new GlobalHotkeyDetector(settings, new ExplorerTracker());

        detector.OnKeyDown(0x5B);
        Assert.IsFalse(detector.CheckFavoriteDoubleTap(0x5B, 100, out _));
        detector.OnKeyUp(0x5B);
        detector.OnKeyDown(0x5B);
        Assert.IsFalse(detector.CheckFavoriteDoubleTap(0x5B, 250, out _));
    }

    [TestMethod]
    public void DuplicateFavoriteDoubleTapRoutesOnlyToTheFirstFavorite()
    {
        var settings = new UserSettings();
        settings.Favorites =
        [
            new FavoriteItemSetting { Hotkey = "DoubleTap:F2" },
            new FavoriteItemSetting { Hotkey = "DoubleTap:F2" }
        ];
        var detector = new GlobalHotkeyDetector(settings, new ExplorerTracker());

        for (uint start = 100; start < 500; start += 200)
        {
            detector.OnKeyDown(0x71);
            Assert.IsFalse(detector.CheckFavoriteDoubleTap(0x71, start, out _));
            detector.OnKeyUp(0x71);
            detector.OnKeyDown(0x71);
            Assert.IsTrue(detector.CheckFavoriteDoubleTap(0x71, start + 100, out var ownerIndex));
            Assert.AreEqual(0, ownerIndex);
            detector.OnKeyUp(0x71);
        }
    }

    [TestMethod]
    public void QuickPanelHotkey_RecognizesMultipleTrackedModifiers()
    {
        var settings = new UserSettings();
        settings.Hotkeys.QuickPanelHotkey = "Ctrl+Alt+Shift+Win+F2";
        var detector = new GlobalHotkeyDetector(settings, new ExplorerTracker());

        detector.OnKeyDown(0xA2);
        detector.OnKeyDown(0xA4);
        detector.OnKeyDown(0xA0);
        detector.OnKeyDown(0x5B);

        var triggered = detector.CheckQuickPanelHotkey(0x71, out var consumeKey);

        Assert.IsTrue(triggered);
        Assert.IsTrue(consumeKey);
    }

    // The chord predicates the inline window's Alt+Space suppression consults: they must answer for a
    // configured summon chord without consuming it or moving the double-tap detectors' state, because
    // the detection that will consume it runs later on the same keystroke.
    [TestMethod]
    public void ToggleComboPredicate_AnswersTheChordWithoutTouchingTapState()
    {
        var settings = new UserSettings();
        settings.Hotkeys.ToggleWindowHotkey = "Alt+Space";
        var detector = new GlobalHotkeyDetector(settings, new ExplorerTracker());

        Assert.IsFalse(detector.IsToggleWindowComboDown(0x20));
        detector.OnKeyDown(0xA4);
        Assert.IsTrue(detector.IsToggleWindowComboDown(0x20));
        // The modifiers are an exact match: Alt held is the combination, Alt plus anything else is not.
        detector.OnKeyDown(0xA2);
        Assert.IsFalse(detector.IsToggleWindowComboDown(0x20));
        Assert.IsFalse(detector.IsToggleWindowComboDown(0x71));
    }

    [TestMethod]
    public void ToggleComboPredicate_IsFalseForTheBareModifierForm()
    {
        var settings = new UserSettings();
        settings.Hotkeys.ToggleWindowHotkey = "Ctrl";
        var detector = new GlobalHotkeyDetector(settings, new ExplorerTracker());

        detector.OnKeyDown(0xA2);
        Assert.IsFalse(detector.IsToggleWindowComboDown(0x20));
    }

    [TestMethod]
    public void QuickPanelComboPredicate_AnswersItsOwnCombination()
    {
        var settings = new UserSettings();
        settings.Hotkeys.QuickPanelHotkey = "Ctrl+F2";
        var detector = new GlobalHotkeyDetector(settings, new ExplorerTracker());

        detector.OnKeyDown(0xA2);
        Assert.IsTrue(detector.IsQuickPanelComboDown(0x71));
        Assert.IsFalse(detector.IsQuickPanelComboDown(0x20));
    }

    [TestMethod]
    [DataRow("toggle")]
    [DataRow("panel")]
    [DataRow("navigation")]
    [DataRow("switch")]
    public void ConfiguredHighFunctionChord_CancelsPendingDoubleTaps(string action)
    {
        var settings = new UserSettings();
        settings.Hotkeys.ToggleWindowHotkey = action == "toggle" ? "Ctrl+F13" : "Ctrl";
        settings.Hotkeys.QuickSwitchHotkey = action == "switch" ? "Ctrl+F13" : "Ctrl";
        settings.Hotkeys.QuickPanelHotkey = "Ctrl+F13";
        settings.Hotkeys.QuickNavigationHotkey = "Ctrl+F13";
        using var tracker = new ExplorerTracker { IsActiveWindowDialog = true, ActiveAdapter = new DialogAdapter() };
        tracker.UpdatePath(@"D:\Work", false, isDialog: false);
        var detector = new GlobalHotkeyDetector(settings, tracker, _ => { });

        bool Control(uint time, bool isUp)
        {
            if (isUp) detector.OnKeyUp(0xA2);
            else detector.OnKeyDown(0xA2);
            return detector.CheckToggleWindowHotkey(0xA2, time, out _, null, isUp)
                | detector.CheckAndHandleQuickSwitch(0xA2, time, out _, isUp);
        }

        Assert.IsFalse(Control(1000, isUp: false));
        Assert.IsFalse(Control(1010, isUp: true));
        Assert.IsFalse(Control(1150, isUp: false));
        detector.OnKeyDown(0x7C);
        var consume = false;
        var matched = action switch
        {
            "toggle" => detector.CheckToggleWindowHotkey(0x7C, 1152, out consume, null),
            "panel" => detector.CheckQuickPanelHotkey(0x7C, out consume),
            "navigation" => detector.CheckQuickNavigationHotkey(0x7C, out consume),
            _ => detector.CheckAndHandleQuickSwitch(0x7C, 1152, out consume)
        };
        Assert.IsTrue(matched);
        Assert.IsTrue(consume);
        detector.OnKeyUp(0x7C);

        Assert.IsFalse(Control(1160, isUp: true), "The recognized chord must cancel the second tap.");
        Assert.IsFalse(Control(1300, isUp: false));
        Assert.IsFalse(Control(1310, isUp: true), "The cancelled chord must not prime a new pair.");
        Assert.IsFalse(Control(1450, isUp: false));
        Assert.IsTrue(Control(1460, isUp: true), "A fresh double tap must still work.");
    }

    private sealed class DialogAdapter : IFileDialogAdapter
    {
        public bool CanHandle(IntPtr hwnd, string className, string processName) => true;
        public string? GetCurrentPath(IntPtr hwnd) => null;
        public bool GetDockBounds(IntPtr hwnd, out AdapterRect rect) { rect = default; return false; }
        public bool RestoreFocus(IntPtr hwnd) => true;
        public bool NavigateTo(IntPtr hwnd, string targetPath) => true;
    }
}
