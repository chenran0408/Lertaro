using System.Runtime.InteropServices;

namespace Lertaro.Core.Hook.InlineSearch;

public class MouseHookService : IDisposable
{
    internal const uint DeferredClickReplayMessage = 0x8003;

    private delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PeekMessage(out MSG message, IntPtr hwnd, uint min, uint max, uint remove);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostThreadMessage(uint threadId, uint message, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int x;
        public int y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public POINT pt;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSLLHOOKSTRUCT
    {
        public POINT pt;
        public uint mouseData;
        public uint flags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    private const int WH_MOUSE_LL = 14;
    private const int WM_LBUTTONDOWN = 0x0201;
    private const int WM_RBUTTONDOWN = 0x0204;
    private const int WM_MBUTTONDOWN = 0x0207;

    private const int SM_CXDOUBLECLK = 36;
    private const int SM_CYDOUBLECLK = 37;

    [DllImport("user32.dll")]
    private static extern uint GetDoubleClickTime();

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    private IntPtr _hookId = IntPtr.Zero;
    private LowLevelMouseProc? _proc;
    private uint _hookThreadId;

    private int _lastClickTime;
    private int _lastClickX;
    private int _lastClickY;

    public event Action<int, int>? OnMouseClick;
    public event Action<int, int>? OnMouseDoubleClick;
    public event Action<int, int>? OnMouseMiddleClick;
    // Separate from OnMouseClick (which also fires for this same button, for the existing
    // click-outside-closes-menu wiring) -- carries the raw hook timestamp so KeyboardHookService can
    // measure real elapsed time against a keystroke's own timestamp, not our processing latency.
    public event Action<uint>? OnRightButtonDown;
    public event Action? OnMouseButtonOrWheel;

    private readonly QuickPanelMouseGestureHook? _panelGestures;
    internal event Action<nint, string>? OnQuickPanelMouseGesture;

    public MouseHookService() { }

    internal MouseHookService(Func<UserSettings> settings, Func<bool> suspended)
    {
        _panelGestures = new QuickPanelMouseGestureHook(settings, suspended, deferCompleteClick: DeferCompleteClick);
        _panelGestures.Triggered += (root, rule) => OnQuickPanelMouseGesture?.Invoke(root, rule);
    }

    public void Start()
    {
        if (_hookId != IntPtr.Zero) return;
        _hookThreadId = GetCurrentThreadId();
        // PostThreadMessage requires a queue before the first message-loop call.
        PeekMessage(out _, IntPtr.Zero, 0, 0, 0);
        _proc = HookCallback;
        var hMod = GetModuleHandle(null);
        _hookId = SetWindowsHookEx(WH_MOUSE_LL, _proc, hMod, 0);
        if (_hookId == IntPtr.Zero)
        {
            Logger.Log($"[MouseHookService] Failed to install mouse hook! Error={Marshal.GetLastWin32Error()}", LogLevel.Error);
        }
    }

    internal bool ProcessThreadMessage(uint message, IntPtr wParam)
    {
        if (message != DeferredClickReplayMessage) return false;
        var button = (QuickPanelWakeButton)wParam.ToInt32();
        if (Enum.IsDefined(button)) QuickPanelMouseGestureHook.Replay(button, true);
        return true;
    }

    private void DeferCompleteClick(QuickPanelWakeButton button)
    {
        if (!PostThreadMessage(_hookThreadId, DeferredClickReplayMessage, (IntPtr)(int)button, IntPtr.Zero))
        {
            Logger.Log($"[MouseHookService] Failed to queue right-click replay! Error={Marshal.GetLastWin32Error()}", LogLevel.Warn);
            QuickPanelMouseGestureHook.Replay(button, true);
        }
    }

    public void Stop()
    {
        _panelGestures?.Dispose();
        if (_hookId != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hookId);
            _hookId = IntPtr.Zero;
        }
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        // Catch-all around the whole callback: an exception escaping a native low-level hook callback
        // terminates the process (taking every global hook down with it), and the handlers invoked
        // here include disk/IPC-adjacent work. Log and keep the hook chain flowing either way.
        try
        {
            if (nCode >= 0)
            {
                NotifyButtonOrWheel((int)wParam);
                var hookStruct = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
                if (_panelGestures != null && hookStruct.dwExtraInfo != (nint)QuickPanelMouseGestureHook.ReplayMarker
                    && _panelGestures.Process((int)wParam, hookStruct.pt.x, hookStruct.pt.y, hookStruct.time, hookStruct.mouseData)) return (nint)1;
                if (wParam == (IntPtr)WM_LBUTTONDOWN)
                {
                    var clickTime = (int)hookStruct.time;
                    var doubleClickTime = (int)GetDoubleClickTime();
                    var dx = Math.Abs(hookStruct.pt.x - _lastClickX);
                    var dy = Math.Abs(hookStruct.pt.y - _lastClickY);

                    if (clickTime - _lastClickTime <= doubleClickTime &&
                        dx <= GetSystemMetrics(SM_CXDOUBLECLK) &&
                        dy <= GetSystemMetrics(SM_CYDOUBLECLK))
                    {
                        OnMouseDoubleClick?.Invoke(hookStruct.pt.x, hookStruct.pt.y);
                    }

                    _lastClickTime = clickTime;
                    _lastClickX = hookStruct.pt.x;
                    _lastClickY = hookStruct.pt.y;
                    OnMouseClick?.Invoke(hookStruct.pt.x, hookStruct.pt.y);
                }
                else if (wParam == (IntPtr)WM_MBUTTONDOWN)
                {
                    OnMouseMiddleClick?.Invoke(hookStruct.pt.x, hookStruct.pt.y);
                }
                else if (wParam == (IntPtr)WM_RBUTTONDOWN)
                {
                    OnRightButtonDown?.Invoke(hookStruct.time);
                    OnMouseClick?.Invoke(hookStruct.pt.x, hookStruct.pt.y);
                }
            }
        }
        catch (Exception ex)
        {
            Logger.Log($"[MouseHookService] Hook callback error: {ex.Message}", LogLevel.Error);
        }

        return CallNextHookEx(_hookId, nCode, wParam, lParam);
    }

    public void Dispose() => Stop();

    internal void NotifyButtonOrWheel(int message)
    {
        // Button down/up (including X buttons), vertical wheel, and horizontal wheel. Motion is harmless.
        if (message is >= 0x0201 and <= 0x020E) OnMouseButtonOrWheel?.Invoke();
    }
}
