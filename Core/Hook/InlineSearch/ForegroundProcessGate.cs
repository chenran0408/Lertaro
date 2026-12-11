namespace Lertaro.Core.Hook.InlineSearch;

internal static class ForegroundProcessGate
{
    public static bool IsForegroundProcessBlacklisted(List<string>? blacklistedProcesses)
    {
        if (blacklistedProcesses is not { Count: > 0 }) return false;

        var foreground = KeyboardNativeMethods.GetForegroundWindow();
        KeyboardNativeMethods.GetWindowThreadProcessId(foreground, out var processId);
        return ProcessNameFilter.Matches(GetProcessName(processId), blacklistedProcesses);
    }

    internal static string GetProcessName(uint processId)
    {
        if (processId == 0) return string.Empty;
        if (ProcessNameResolver.TryGetImagePath(processId, out var fullPath))
            return Path.GetFileName(fullPath); // Returns name with extension, e.g. "cmd.exe"

        // Fallback to .NET Process class (in case OpenProcess fails or limited info is not available, though unlikely)
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById((int)processId);
            return process.ProcessName; // Returns name without extension, e.g. "cmd"
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return string.Empty;
        }
    }
}
