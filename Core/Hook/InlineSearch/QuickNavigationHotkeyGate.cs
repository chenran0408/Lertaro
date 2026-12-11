namespace Lertaro.Core.Hook.InlineSearch;

internal static class QuickNavigationHotkeyGate
{
    internal static bool ShouldSuppress(bool isFileOperationWindow, bool hotkeysDisabled, bool isBlacklisted, bool isFullscreenBlocking) =>
        !isFileOperationWindow && (hotkeysDisabled || isBlacklisted || isFullscreenBlocking);
}
