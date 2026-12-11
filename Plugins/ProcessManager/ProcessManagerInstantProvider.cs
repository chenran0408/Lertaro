using System.Diagnostics;
using System.Runtime.InteropServices;
using Lertaro.PluginSdk.Abstractions.Plugins;
using Lertaro.PluginSdk.Services;

namespace Lertaro.Plugins.ProcessManager;

public class ProcessManagerInstantProvider : IInstantResultProvider
{
    public string Name => TranslationService.Get("ProcessManager_Name");
    // The word the user types to invoke this provider, published for the host so it can strip it before
    // matching/highlighting file names. Read live from the plugin's own settings: the host never keeps a
    // copy, and changing the word in Settings takes effect on the next keystroke.
    public IReadOnlyList<string> QueryTriggerKeywords => [GetTriggerKeyword()];

    // CharSet.Unicode is required, not cosmetic: without it this binds to SendMessageTimeoutA, whose
    // WM_GETTEXT path writes ANSI bytes that PtrToStringUni then decodes as mojibake for any title
    // outside 7-bit ASCII (same reasoning WindowEnumerator documents for its own declaration).
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeoutMs, out IntPtr result);

    private const uint WM_GETTEXTLENGTH = 0x000E;
    private const uint WM_GETTEXT = 0x000D;
    private const uint SMTO_ABORTIFHUNG = 0x0002;
    private const uint GetTextTimeoutMs = 150;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    private static Dictionary<int, List<string>> GetVisibleWindowTitles()
    {
        var titles = new Dictionary<int, List<string>>();
        try
        {
            EnumWindows((hWnd, _) =>
            {
                if (!IsWindowVisible(hWnd)) return true;

                var title = GetWindowTitle(hWnd);
                if (string.IsNullOrWhiteSpace(title)) return true;

                GetWindowThreadProcessId(hWnd, out var processId);
                if (processId != 0)
                {
                    var pid = (int)processId;
                    if (!titles.TryGetValue(pid, out var processTitles))
                    {
                        processTitles = [];
                        titles.Add(pid, processTitles);
                    }

                    if (!processTitles.Contains(title, StringComparer.Ordinal)) processTitles.Add(title);
                }
                return true;
            }, IntPtr.Zero);
        }
        catch
        {
            // A failed title snapshot only removes title matching; processes remain searchable by name and PID.
        }

        return titles;
    }

    private static string GetWindowTitle(IntPtr hWnd)
    {
        // Cross-process GetWindowText/GetWindowTextLength send WM_GETTEXT to the owning thread and
        // block with no deadline -- one hung window anywhere froze this provider on every keystroke
        // (this runs on the UI thread inside GetInstantResults). SendMessageTimeout with
        // SMTO_ABORTIFHUNG bounds each read, the same defense WindowEnumerator uses.
        var titleLength = SafeGetWindowTextLength(hWnd);
        if (titleLength <= 0)
            return string.Empty;

        return SafeGetWindowText(hWnd, titleLength);
    }

    private static int SafeGetWindowTextLength(IntPtr hWnd) =>
        SendMessageTimeout(hWnd, WM_GETTEXTLENGTH, IntPtr.Zero, IntPtr.Zero, SMTO_ABORTIFHUNG, GetTextTimeoutMs, out var result) == IntPtr.Zero
            ? 0
            : result.ToInt32();

    private static string SafeGetWindowText(IntPtr hWnd, int titleLength)
    {
        var capacity = titleLength + 1;
        var buffer = Marshal.AllocHGlobal(capacity * sizeof(char));
        try
        {
            if (SendMessageTimeout(hWnd, WM_GETTEXT, new IntPtr(capacity), buffer, SMTO_ABORTIFHUNG, GetTextTimeoutMs, out var result) == IntPtr.Zero)
                return string.Empty;
            return Marshal.PtrToStringUni(buffer, result.ToInt32()) ?? string.Empty;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    // Falls back to the default even if an empty string was already persisted before RequireNonEmpty
    // started enforcing this at save time -- an empty keyword should never silently make this
    // unreachable.
    private static string GetTriggerKeyword()
    {
        var value = PluginSettingsService.GetSetting("Lertaro.Plugins.ProcessManager", "TriggerKeyword", "ps");
        return TriggerWord.Normalize(value) is { Length: > 0 } word ? word : "ps";
    }

    private static string GetProcessPath(Process proc)
    {
        try
        {
            return proc.MainModule?.FileName ?? string.Empty;
        }
        catch
        {
            return TranslationService.Get("ProcessManager_AccessDenied");
        }
    }

    internal static int? GetMatchTier(string processName, string pid, string windowTitle, string searchTerm)
    {
        if (pid == searchTerm)
            return -1;
        if (processName.Contains(searchTerm, StringComparison.OrdinalIgnoreCase))
            return 0;
        if (pid.Contains(searchTerm, StringComparison.OrdinalIgnoreCase))
            return 1;
        if (!string.IsNullOrEmpty(windowTitle) && windowTitle.Contains(searchTerm, StringComparison.OrdinalIgnoreCase))
            return 2;
        if (FuzzyMatchService.IsMatch(searchTerm, processName))
            return 3;
        if (!string.IsNullOrEmpty(windowTitle) && FuzzyMatchService.IsMatch(searchTerm, windowTitle))
            return 3;

        return null;
    }

    internal static int? GetMatchTier(string processName, string pid, IEnumerable<string> windowTitles, string searchTerm)
    {
        var bestTier = GetMatchTier(processName, pid, string.Empty, searchTerm);
        if (bestTier is < 3) return bestTier;
        foreach (var windowTitle in windowTitles)
        {
            if (windowTitle.Contains(searchTerm, StringComparison.OrdinalIgnoreCase)) return 2;
            if (bestTier is null && windowTitle.Length > 0 && FuzzyMatchService.IsMatch(searchTerm, windowTitle))
                bestTier = 3;
        }

        return bestTier;
    }

    internal static string FormatMemory(long bytes) => bytes >= (1L << 30)
        ? $"{bytes / (double)(1L << 30):0.#} GB"
        : $"{bytes / (double)(1L << 20):0.#} MB";

    public IEnumerable<InstantResultItem> GetInstantResults(string query)
    {
        if (string.IsNullOrWhiteSpace(query))
            return [];

        var keyword = GetTriggerKeyword();
        // Bare "ps" activates and lists every process; with a term it filters. One shared tokenizing rule
        // with the host's own word-stripping, so a keyword padded in its settings entry cannot be stripped
        // from the file search while going unrecognised here.
        if (!TriggerWord.TryMatch(query, keyword, out var searchTerm))
            return [];

        Process[] processes;
        try
        {
            processes = Process.GetProcesses();
        }
        catch
        {
            return [];
        }

        // Eager body with a finally, rather than an iterator: every entry in `processes` wraps an
        // open process handle, and this provider runs per keystroke -- leaking hundreds of handles
        // to finalization each time. Building the list up front (bounded at 100) lets all of them
        // be released before returning.
        try
        {
            var windowTitles = GetVisibleWindowTitles();
            var matches = new List<(Process Process, int Pid, string Name, long Memory, int Tier)>();

            foreach (var proc in processes)
            {
                try
                {
                    var pid = proc.Id;
                    var name = proc.ProcessName;
                    var tier = searchTerm.Length == 0 ? 0
                        : GetMatchTier(name, pid.ToString(), windowTitles.GetValueOrDefault(pid, []), searchTerm);
                    if (tier.HasValue)
                        matches.Add((proc, pid, name, proc.WorkingSet64, tier.Value));
                }
                catch
                {
                    // Process might have already exited
                }
            }

            var results = matches.OrderBy(m => m.Tier).ThenByDescending(m => m.Memory).ThenBy(m => m.Pid).Take(100);

            var pathKey = TranslationService.Get("ProcessManager_Path");
            var windowKey = TranslationService.Get("ProcessManager_Window");
            var items = new List<InstantResultItem>();

            foreach (var (proc, pid, processName, memory, _) in results)
            {
                var windowTitle = windowTitles.GetValueOrDefault(pid)?.FirstOrDefault();
                var path = GetProcessPath(proc);
                var title = $"{processName} (PID: {pid}) · {FormatMemory(memory)}";
                var desc = string.IsNullOrWhiteSpace(windowTitle)
                    ? $"{pathKey}: {path}"
                    : $"{pathKey}: {path} | {windowKey}: {windowTitle}";

                var hasRealIcon = !string.IsNullOrEmpty(path) && !path.StartsWith("[");

                items.Add(new InstantResultItem
                {
                    Title = title,
                    Description = desc,
                    IconData = hasRealIcon ? $"path:{path}" : "M19.14 12.94c.04-.3.06-.61.06-.94 0-.32-.02-.64-.07-.94l2.03-1.58c.18-.14.23-.41.12-.61l-1.92-3.32c-.12-.22-.37-.29-.59-.22l-2.39.96c-.5.38-1.03.7-1.62.94l-.36-2.54c-.04-.24-.24-.41-.48-.41h-3.84c-.24 0-.43.17-.47.41l-.36 2.54c-.59.24-1.13.57-1.62.94l-2.39-.96c-.22-.08-.47 0-.59.22L2.74 8.87c-.12.21-.08.47.12.61l2.03 1.58c-.05.3-.09.63-.09.94s.02.64.07.94l-2.03 1.58c-.18.14-.23.41-.12.61l1.92 3.32c.12.22.37.29.59.22l2.39-.96c.5.38 1.03.7 1.62.94l.36 2.54c.05.24.24.41.48.41h3.84c.24 0 .44-.17.47-.41l.36-2.54c.59-.24 1.13-.56 1.62-.94l2.39.96c.22.08.47 0 .59-.22l1.92-3.32c.12-.22.07-.47-.12-.61l-2.01-1.58zM12 15.6c-1.98 0-3.6-1.62-3.6-3.6s1.62-3.6 3.6-3.6 3.6 1.62 3.6 3.6-1.62 3.6-3.6 3.6z",
                    IconColor = hasRealIcon ? null : "AccentRed",
                    ActionType = "Execute",
                    ActionArgument = $"kill:{pid}",
                    TabCompletion = $"{keyword} {processName}"
                });
            }

            return items;
        }
        finally
        {
            foreach (var proc in processes)
                proc.Dispose();
        }
    }

    public bool[]? GetHighlightMask(string text, string query)
    {
        if (string.IsNullOrEmpty(query)) return null;
        var keyword = GetTriggerKeyword();
        if (string.IsNullOrWhiteSpace(keyword)) return null;
        var trimmed = query.Trim();
        var mask = new bool[text.Length];
        if (!trimmed.StartsWith(keyword + " ", StringComparison.OrdinalIgnoreCase)) return mask;

        var searchTerm = trimmed.Substring(keyword.Length + 1).Trim();
        if (string.IsNullOrEmpty(searchTerm)) return mask;

        return FuzzyMatchService.GetHighlightMask(text, searchTerm) ?? mask;
    }
}
