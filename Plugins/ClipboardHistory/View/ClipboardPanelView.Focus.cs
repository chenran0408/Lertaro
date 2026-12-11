using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace Lertaro.Plugins.ClipboardHistory.View;

public partial class ClipboardPanelView
{
    private const int GwlExStyle = -20;
    internal const int WsExNoActivate = 0x08000000, WsExToolWindow = 0x00000080;
    private static (int VirtualKey, ModifierKeys Modifiers) _wakeShortcut;
    private ClipboardPassiveInput? _passiveInput;
    internal bool IsPassive => _passiveInput != null;

    internal static void ConfigurePassiveWindow(Window window)
    {
        window.ShowActivated = false;
        window.ShowInTaskbar = false;
        window.Topmost = true;
        window.SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            SetPassiveStyle(hwnd, true);
            HwndSource.FromHwnd(hwnd).AddHook(PreventMouseActivation);
        };
    }

    private static nint PreventMouseActivation(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message != 0x0021 || (ReadExtendedStyle(hwnd) & WsExNoActivate) == 0) return 0;
        handled = true;
        return 3; // MA_NOACTIVATE delivers the click without activating the window.
    }

    private bool StartPassiveInput(Window window, nint foreground)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        var input = new ClipboardPassiveInput(hwnd, foreground, Dispatcher,
            () => !_dialogOpen && !_closing, ResolvePassiveShortcut, RunKeyAction, ClosePanel);
        if (!input.TryStart())
        {
            input.Dispose();
            return false;
        }
        _passiveInput = input;
        ClipboardPanelLabels.SetKeyHints(this);
        _actions.UpdateHintBar();
        return true;
    }

    private static ClipboardPanelKeyResult ResolvePassiveShortcut(int virtualKey, Key key, ModifierKeys modifiers, bool isSlash)
    {
        // The service owns the wake shortcut and receives it through the next hook in the chain.
        if (_wakeShortcut == (virtualKey, modifiers)) return ClipboardPanelAction.None;
        if (isSlash) return ClipboardPanelKeys.Resolve(Key.Oem2, ModifierKeys.None, ClipboardPanelFocus.Passive, false);
        if (key == Key.Oem2) return ClipboardPanelAction.None;
        return ClipboardPanelKeys.Resolve(key, modifiers, ClipboardPanelFocus.Passive, false, _globalSlotsEnabled);
    }

    private void StopPassiveInput()
    {
        _passiveInput?.Dispose();
        _passiveInput = null;
    }

    private void SearchBox_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (IsPassive) EnterSearchMode();
    }

    internal void EnterSearchMode()
    {
        if (_closing || Window.GetWindow(this) is not { } window) return;
        var hwnd = new WindowInteropHelper(window).Handle;
        var hasPassiveStyle = (ReadExtendedStyle(hwnd) & WsExNoActivate) != 0;
        if (hasPassiveStyle) SetPassiveStyle(hwnd, false);
        if (!window.Activate() && IsPassive)
        {
            SetPassiveStyle(hwnd, true);
            return;
        }
        StopPassiveInput();
        SearchBox.Focus();
        ClipboardPanelLabels.SetKeyHints(this);
        _actions.UpdateHintBar();
    }

    private void DismissWithKeyboard()
    {
        if (!IsPassive && Window.GetWindow(this) is { } window)
            PasteBackHelper.RestoreFromPanel(new WindowInteropHelper(window).Handle, PasteTarget);
        ClosePanel();
    }

    internal static void CloseOpenPanel()
    {
        if (_instance is not { } view) return;
        if (view.Dispatcher.CheckAccess()) view.ClosePanel();
        else if (!view.Dispatcher.HasShutdownStarted) view.Dispatcher.Invoke(view.ClosePanel);
    }

    internal static int ReadExtendedStyle(nint hwnd) => (int)GetWindowLongPtr(hwnd, GwlExStyle);

    internal static void SetPassiveStyle(nint hwnd, bool passive)
    {
        var style = ReadExtendedStyle(hwnd);
        style = passive ? style | WsExNoActivate | WsExToolWindow : style & ~WsExNoActivate;
        SetWindowLongPtr(hwnd, GwlExStyle, style);
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowLongPtr(nint hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern nint SetWindowLongPtr(nint hwnd, int index, nint value);
}
