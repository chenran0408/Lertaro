using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Threading;

namespace Lertaro.Plugins.ClipboardHistory.View;

internal sealed class ClipboardPassiveInput : IDisposable
{
    private const int WhKeyboardLl = 13, WhMouseLl = 14;
    private const uint EventSystemForeground = 3;
    private const int GaRoot = 2, GwOwner = 4;
    private readonly nint _panel;
    private readonly nint _originalForeground;
    private readonly uint _targetThread;
    private readonly Dispatcher _dispatcher;
    private readonly Func<bool> _canRoute;
    private readonly Func<int, Key, ModifierKeys, bool, ClipboardPanelKeyResult> _resolve;
    private readonly Action<ClipboardPanelKeyResult> _route;
    private readonly Action _dismiss;
    private readonly HookCallback _keyboardCallback;
    private readonly HookCallback _mouseCallback;
    private readonly WinEventCallback _foregroundCallback;
    private readonly HashSet<int> _claimedKeys = [];
    private nint _keyboard, _mouse, _foreground;

    internal ClipboardPassiveInput(nint panel, nint originalForeground, Dispatcher dispatcher,
        Func<bool> canRoute, Func<int, Key, ModifierKeys, bool, ClipboardPanelKeyResult> resolve,
        Action<ClipboardPanelKeyResult> route, Action dismiss)
    {
        _panel = panel;
        _originalForeground = originalForeground;
        _targetThread = GetWindowThreadProcessId(originalForeground, 0);
        _dispatcher = dispatcher;
        _canRoute = canRoute;
        _resolve = resolve;
        _route = route;
        _dismiss = dismiss;
        _keyboardCallback = OnKeyboard;
        _mouseCallback = OnMouse;
        _foregroundCallback = OnForeground;
    }

    internal bool TryStart()
    {
        var module = GetModuleHandle(null);
        _keyboard = SetWindowsHookEx(WhKeyboardLl, _keyboardCallback, module, 0);
        _mouse = SetWindowsHookEx(WhMouseLl, _mouseCallback, module, 0);
        _foreground = SetWinEventHook(EventSystemForeground, EventSystemForeground, 0, _foregroundCallback, 0, 0, 0);
        return _keyboard != 0 && _mouse != 0 && _foreground != 0;
    }

    internal static bool ShouldCloseForForeground(nint foreground, nint panel, nint originalForeground) =>
        foreground != 0 && foreground != panel && foreground != originalForeground;

    private bool BelongsToPanel(nint hwnd)
    {
        // Stop at the panel before WPF's hidden owner for windows excluded from the taskbar.
        for (var window = GetAncestor(hwnd, GaRoot); window != 0; window = GetWindow(window, GwOwner))
            if (window == _panel) return true;
        return false;
    }

    private void OnForeground(nint hook, uint type, nint hwnd, int objectId, int childId, uint thread, uint time)
    {
        if (_canRoute() && ShouldCloseForForeground(hwnd, _panel, _originalForeground) && !BelongsToPanel(hwnd))
            Post(_dismiss);
    }

    private nint OnMouse(int code, nint message, nint data)
    {
        // A click in the original app leaves its foreground HWND unchanged. Observe the click
        // separately and let it continue to whichever window the user clicked.
        if (code >= 0 && (int)message is 0x0201 or 0x0204 or 0x0207 or 0x020B && _canRoute())
        {
            var point = Marshal.PtrToStructure<NativePoint>(data); // first field of MSLLHOOKSTRUCT
            if (!BelongsToPanel(WindowFromPoint(point))) Post(_dismiss);
        }
        return CallNextHookEx(0, code, message, data);
    }

    private nint OnKeyboard(int code, nint message, nint data)
    {
        if (code >= 0)
        {
            var vk = Marshal.ReadInt32(data); // first field of KBDLLHOOKSTRUCT
            if ((int)message is 0x0101 or 0x0105 && _claimedKeys.Remove(vk)) return 1;
            if ((int)message is 0x0100 or 0x0104 && _canRoute() && GetForegroundWindow() == _originalForeground)
            {
                var modifiers = (IsDown(0x11) ? ModifierKeys.Control : 0)
                    | (IsDown(0x10) ? ModifierKeys.Shift : 0) | (IsDown(0x12) ? ModifierKeys.Alt : 0)
                    | (IsDown(0x5B) || IsDown(0x5C) ? ModifierKeys.Windows : 0);
                var result = _resolve(vk, KeyInterop.KeyFromVirtualKey(vk), modifiers, IsSlash(vk, modifiers));
                if (result.Action != ClipboardPanelAction.None)
                {
                    _claimedKeys.Add(vk);
                    Post(() => _route(result));
                    return 1;
                }
                if (_claimedKeys.Contains(vk)) return 1;
            }
        }
        return CallNextHookEx(0, code, message, data);
    }

    private void Post(Action action) => _dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
    {
        if (_keyboard != 0 && _canRoute()) action();
    }));

    public void Dispose()
    {
        if (_keyboard != 0) UnhookWindowsHookEx(_keyboard);
        if (_mouse != 0) UnhookWindowsHookEx(_mouse);
        if (_foreground != 0) UnhookWinEvent(_foreground);
        _keyboard = _mouse = _foreground = 0;
    }

    private static bool IsDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    private bool IsSlash(int vk, ModifierKeys modifiers)
    {
        var slash = VkKeyScanEx('/', GetKeyboardLayout(_targetThread));
        if (slash == -1 || vk != (slash & 0xff)) return false;
        var required = ((slash & 0x100) != 0 ? ModifierKeys.Shift : 0)
            | ((slash & 0x200) != 0 ? ModifierKeys.Control : 0) | ((slash & 0x400) != 0 ? ModifierKeys.Alt : 0);
        return modifiers == required;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int X, Y; }
    private delegate nint HookCallback(int code, nint message, nint data);
    private delegate void WinEventCallback(nint hook, uint type, nint hwnd, int objectId, int childId, uint thread, uint time);

    [DllImport("user32.dll", EntryPoint = "SetWindowsHookExW")]
    private static extern nint SetWindowsHookEx(int type, HookCallback callback, nint module, uint thread);
    [DllImport("user32.dll")]
    private static extern nint CallNextHookEx(nint hook, int code, nint message, nint data);
    [DllImport("user32.dll")]
    private static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")]
    private static extern nint SetWinEventHook(uint first, uint last, nint module, WinEventCallback callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32.dll")]
    private static extern nint GetAncestor(nint hwnd, int flags);
    [DllImport("user32.dll")]
    private static extern nint GetWindow(nint hwnd, int command);
    [DllImport("user32.dll")]
    private static extern nint WindowFromPoint(NativePoint point);
    [DllImport("user32.dll")]
    internal static extern nint GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint hwnd, nint processId);
    [DllImport("user32.dll")]
    private static extern nint GetKeyboardLayout(uint thread);
    [DllImport("user32.dll", EntryPoint = "VkKeyScanExW", CharSet = CharSet.Unicode)]
    private static extern short VkKeyScanEx(char character, nint layout);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandle(string? name);
}
