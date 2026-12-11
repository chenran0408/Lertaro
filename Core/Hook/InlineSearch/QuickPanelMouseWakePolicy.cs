namespace Lertaro.Core.Hook.InlineSearch;

internal static class QuickPanelMouseWakePolicy
{
    // ponytail: each hook retains only its last target and foreground identities for 250ms.
    // Fullscreen stays live because a window can resize without changing its handle.
    internal readonly record struct WindowIdentity(nint Handle, uint Time, string? Process, bool IsDesktop)
    {
        internal WindowIdentity Read(nint handle, uint time, bool checkDesktop)
        {
            if (handle == 0) return default;
            if (handle == Handle && unchecked(time - Time) < 250) return this;
            ExplorerNativeHooks.GetWindowThreadProcessId(handle, out var pid);
            return new(handle, time, pid == 0 ? null : ForegroundProcessGate.GetProcessNameWithoutExtension(pid),
                checkDesktop && ExplorerNativeHooks.IsDesktopWindow(handle, out _));
        }
    }

    internal static bool Allows(UserSettings settings, bool suspended, bool isDesktop, string? targetProcess,
        string? foregroundProcess, bool fullscreen)
        => Reason(settings, suspended, isDesktop, targetProcess, foregroundProcess, fullscreen) is null;

    internal static string? Reason(UserSettings settings, bool suspended, bool isDesktop, string? targetProcess,
        string? foregroundProcess, bool fullscreen, QuickPanelWakeTestRequest? test = null, bool keyboard = false)
    {
        if (suspended) return "Wake_TestPaused";
        if (!settings.QuickPanel.Enabled) return "Wake_TestDisabled";
        if (!settings.Hotkeys.AllowHotkeysInFullscreen && fullscreen) return "Wake_TestFullscreen";
        if (QuickPanelTabSelection.IsBlocked(targetProcess, settings)
            || QuickPanelTabSelection.IsBlocked(foregroundProcess, settings)) return "Wake_TestBlacklisted";
        if (keyboard) return null;
        return (isDesktop ? test?.AllowDesktop ?? settings.Hotkeys.QuickPanelMouseAllowDesktop
            : ProcessNameFilter.Matches(targetProcess, test?.AllowedProcesses ?? settings.Hotkeys.QuickPanelMouseAllowedProcesses))
            ? null : "Wake_TestLocation";
    }
}
