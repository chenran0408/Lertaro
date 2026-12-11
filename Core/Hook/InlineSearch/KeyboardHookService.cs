using System.Runtime.InteropServices;
using System.Text;
namespace Lertaro.Core.Hook.InlineSearch;

public class KeyboardHookService : IDisposable
{
    private IntPtr _hookId = IntPtr.Zero;
    private KeyboardNativeMethods.LowLevelKeyboardProc? _proc;
    internal readonly ExplorerTracker _explorerTracker;

    internal UserSettings _settings;
    internal GlobalHotkeyDetector _hotkeyDetector;
    internal volatile bool IsHotkeyRecorderFocused;

    internal bool _hasPendingContextMenuTrigger;
    internal uint _lastContextMenuTriggerTime;
    internal const uint ContextMenuGraceMs = 400;

    public event Action? OnDoubleCtrl;
    public event Action? OnQuickPanelHotkey;
    public event Action? OnClipboardPanelHotkey;
    public event Action<int>? OnClipboardQuickPaste;
    internal event Action<string>? OnQuickPanelWakeRule;
    public event Action? OnQuickNavigationHotkey;
    public event Action<int>? OnFavoriteDoubleTapHotkey;
    /// <summary>A recognized Quick Switch, carrying the dialog it was aimed at. The subscriber must not do the
    /// navigation on this thread: see <see cref="QuickSwitchNavigator"/>.</summary>
    public event Action<IntPtr>? OnQuickSwitchRequested;
    public event Action<char>? OnCharacterTyped;
    public event Action<int, nint>? OnInlineInputStarted;
    internal readonly InlineInputHandoff InputHandoff = new();
    internal void BeginInputHandoff(nint owner, KeyboardNativeMethods.KBDLLHOOKSTRUCT key)
    {
        var generation = InputHandoff.Begin(owner, ToBufferedKey(key), Environment.TickCount64);
        OnInlineInputStarted?.Invoke(generation, owner);
    }
    internal static InlineInputHandoff.Key ToBufferedKey(KeyboardNativeMethods.KBDLLHOOKSTRUCT key) => new(
        (ushort)key.vkCode, (ushort)key.scanCode, (key.flags & 1) != 0,
        (KeyboardNativeMethods.GetAsyncKeyState(0x10) & 0x8000) != 0);

    public void CompleteInputHandoff(int generation, nint target, bool ready)
    {
        if (!ready && target != 0)
        {
            KeyboardNativeMethods.GetWindowThreadProcessId(target, out var targetPid);
            if (AppProcessId != 0 && targetPid == AppProcessId) InputHandoff.SetTarget(generation, target);
            return;
        }
        var foreground = KeyboardNativeMethods.GetForegroundWindow();
        KeyboardNativeMethods.GetWindowThreadProcessId(foreground, out var pid);
        var keys = InputHandoff.Take(generation, target, ready && target != 0 && foreground == target && AppProcessId != 0 && pid == AppProcessId, Environment.TickCount64);
        InlineInputHandoff.Replay(keys);
    }
    public event Action? OnBackspacePressed;
    public event Action? OnEscapePressed;
    public event Action? OnEnterPressed;
    public event Action? OnUpPressed;
    public event Action? OnDownPressed;
    public event Action? OnLeftPressed;
    public event Action? OnRightPressed;
    public event Action<int>? OnCtrlNumberPressed;

    internal void RaiseCharacterTyped(char ch) => OnCharacterTyped?.Invoke(ch);
    internal void RaiseBackspacePressed() => OnBackspacePressed?.Invoke();
    internal void RaiseEscapePressed() => OnEscapePressed?.Invoke();
    internal void RaiseEnterPressed() => OnEnterPressed?.Invoke();
    internal void RaiseUpPressed() => OnUpPressed?.Invoke();
    internal void RaiseDownPressed() => OnDownPressed?.Invoke();
    internal void RaiseLeftPressed() => OnLeftPressed?.Invoke();
    internal void RaiseRightPressed() => OnRightPressed?.Invoke();
    internal void RaiseCtrlNumberPressed(int num) => OnCtrlNumberPressed?.Invoke(num);

    public bool IsQuickSearchWindowVisible { get; set; }
    public bool IsInlineSearchVisible { get; set; }

    // "The inline window is on screen", which stays true after IsInlineSearchVisible is cleared by the
    // window taking focus for itself. Suppressions that must last as long as the window is up use this.
    public bool IsInlineWindowOnScreen { get; set; }
    public uint AppProcessId { get; set; }
    private volatile bool _isHotkeysDisabledTemporarily;
    private int _cancelPendingDoubleTaps;
    public bool IsHotkeysDisabledTemporarily
    {
        get => _isHotkeysDisabledTemporarily;
        set
        {
            _isHotkeysDisabledTemporarily = value;
            // IPC can change this on another thread. The hook owns the gesture state.
            if (value) Interlocked.Exchange(ref _cancelPendingDoubleTaps, 1);
        }
    }

    public KeyboardHookService(ExplorerTracker explorerTracker) : this(explorerTracker, UserSettings.Load()) { }

    internal KeyboardHookService(ExplorerTracker explorerTracker, UserSettings settings)
    {
        _settings = settings;
        _explorerTracker = explorerTracker;
        _hotkeyDetector = new GlobalHotkeyDetector(_settings, _explorerTracker, RequestQuickSwitch);
    }

    // The hook callback only recognizes the gesture and raises this: both halves of the work -- the tracker
    // lock and the cross-process navigation -- belong to whoever subscribes.
    private void RequestQuickSwitch(IntPtr dialogHwnd) => OnQuickSwitchRequested?.Invoke(dialogHwnd);

    public void ReloadSettings()
    {
        _settings = UserSettings.ForceReload();
        _hotkeyDetector = new GlobalHotkeyDetector(_settings, _explorerTracker, RequestQuickSwitch);
        Logger.Log("[KeyboardHookService] Hotkey settings reloaded.", LogLevel.Info);
    }

    internal void SetEligibleFavoriteDoubleTapOwners(IEnumerable<int> ownerIndices) =>
        _hotkeyDetector.SetEligibleFavoriteDoubleTapOwners(ownerIndices);
    // A context-menu mnemonic can arrive before Windows reports menu mode.
    public void NotifyRightButtonDown(uint time) => MarkPendingContextMenuTrigger(time);

    public void NotifyMouseButtonOrWheel() => _hotkeyDetector.CancelDoubleTaps();

    private void MarkPendingContextMenuTrigger(uint time)
    {
        _hasPendingContextMenuTrigger = true;
        _lastContextMenuTriggerTime = time;
    }
    public void Start()
    {
        if (_hookId != IntPtr.Zero) return;
        _proc = HookCallback;
        var hMod = KeyboardNativeMethods.GetModuleHandle(null);
        _hookId = KeyboardNativeMethods.SetWindowsHookEx(KeyboardNativeMethods.WH_KEYBOARD_LL, _proc, hMod, 0);
        if (_hookId == IntPtr.Zero)
        {
            Logger.Log($"[KeyboardHookService] Failed to install keyboard hook! Error={Marshal.GetLastWin32Error()}", LogLevel.Error);
        }
    }
    public void Stop()
    {
        _hotkeyDetector.ResetDoubleTaps();
        if (_hookId != IntPtr.Zero)
        {
            KeyboardNativeMethods.UnhookWindowsHookEx(_hookId);
            _hookId = IntPtr.Zero;
        }
    }
    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        // Catch-all around the whole callback: an exception escaping a native low-level hook callback
        // terminates the process (taking every global hook down with it). The body includes plugin
        // reclassification and other fallible work -- log and let the keystroke pass through instead.
        try
        {
            return HookCallbackCore(nCode, wParam, lParam,
                static key => (KeyboardNativeMethods.GetAsyncKeyState(key) & 0x8000) != 0);
        }
        catch (Exception ex)
        {
            Logger.Log($"[KeyboardHookService] Hook callback error: {ex.Message}", LogLevel.Error);
            return KeyboardNativeMethods.CallNextHookEx(_hookId, nCode, wParam, lParam);
        }
    }

    internal IntPtr HookCallbackCore(int nCode, IntPtr wParam, IntPtr lParam, Func<int, bool> isKeyDown)
    {
        if (Interlocked.Exchange(ref _cancelPendingDoubleTaps, 0) != 0) _hotkeyDetector.CancelDoubleTaps();
        var hookStruct = nCode >= 0 ? Marshal.PtrToStructure<KeyboardNativeMethods.KBDLLHOOKSTRUCT>(lParam) : default;
        var isKeyUp = wParam == (IntPtr)KeyboardNativeMethods.WM_KEYUP || wParam == (IntPtr)KeyboardNativeMethods.WM_SYSKEYUP;
        if (nCode >= 0 && (isKeyUp || wParam == (IntPtr)KeyboardNativeMethods.WM_KEYDOWN || wParam == (IntPtr)KeyboardNativeMethods.WM_SYSKEYDOWN))
        {
            var vkCode = (int)hookStruct.vkCode;
            var time = hookStruct.time;
            _hotkeyDetector.SynchronizeModifierState(vkCode, time, isKeyUp, isKeyDown);
            // Remote input is injected too (#567). Track all transitions; purity is decided on release.
            if (isKeyUp) _hotkeyDetector.OnKeyUp(vkCode);
            else _hotkeyDetector.OnKeyDown(vkCode);
            if (isKeyUp && !_hotkeyDetector.IsDoubleTapKey(vkCode))
                return KeyboardNativeMethods.CallNextHookEx(_hookId, nCode, wParam, lParam);
            var fgHwnd = KeyboardNativeMethods.GetForegroundWindow();
            var fgThread = KeyboardNativeMethods.GetWindowThreadProcessId(fgHwnd, out var fgPid);
            if (IsHotkeyRecorderFocused && AppProcessId != 0 && fgPid == AppProcessId)
            {
                _hotkeyDetector.ResetDoubleTaps();
                return KeyboardNativeMethods.CallNextHookEx(_hookId, nCode, wParam, lParam);
            }

            var wakeTest = QuickPanelWakeTestSession.Current;
            if (!isKeyUp && wakeTest?.Request.Binding is { Kind: QuickPanelWakeKind.Keyboard } testRule
                && _hotkeyDetector.MatchesWakeTest(testRule.Key, vkCode, time))
            {
                if (!_hotkeyDetector.QuickPanelKeyRepeated)
                {
                    var process = ProcessNameResolver.GetNameWithoutExtension(fgPid);
                    var reason = QuickPanelMouseWakePolicy.Reason(_settings, IsHotkeysDisabledTemporarily, false,
                        process, process, FullscreenHelper.IsWindowFullScreen(fgHwnd), keyboard: true);
                    QuickPanelWakeTestSession.Report(wakeTest, reason ?? "Wake_TestSuccess");
                }
                return (nint)1;
            }

            string? foregroundProcess = null;
            var isGlobalBlacklisted = IsBlacklisted(_settings.BlacklistedProcesses);

            bool IsBlacklisted(List<string>? processes) => processes is { Count: > 0 }
                && ProcessNameFilter.Matches(foregroundProcess ??= ForegroundProcessGate.GetProcessName(fgPid), processes);

            var isFullscreenBlocking = !_settings.Hotkeys.AllowHotkeysInFullscreen && FullscreenHelper.IsWindowFullScreen(fgHwnd);
            if (!isKeyUp && wakeTest == null && TryHandleFavoriteDoubleTap(vkCode, time, isGlobalBlacklisted, isFullscreenBlocking))
                return (nint)1;

            // The Menu key and Shift+F10 need the same grace period as a right-click.
            var isShiftF10 = vkCode == KeyboardNativeMethods.VK_F10
                && (KeyboardNativeMethods.GetAsyncKeyState(KeyboardNativeMethods.VK_SHIFT) & 0x8000) != 0;
            if (!isKeyUp && (vkCode == KeyboardNativeMethods.VK_APPS || isShiftF10))
            {
                MarkPendingContextMenuTrigger(time);
            }

            // The inline card can leave its host focused. Suppress the host's system chords
            // while the card is on screen, except chords that summon or focus Lertaro.
            var isAltDown = (hookStruct.flags & KeyboardNativeMethods.LLKHF_ALTDOWN) != 0;
            if (!isKeyUp && IsInlineWindowOnScreen && isAltDown
                && (vkCode == KeyboardNativeMethods.VK_SPACE || vkCode == KeyboardNativeMethods.VK_F4)
                && !_hotkeyDetector.IsToggleWindowComboDown(vkCode)
                && !_hotkeyDetector.IsQuickPanelComboDown(vkCode))
            {
                return (IntPtr)1;
            }

            var hotkeysBlocked = IsHotkeysDisabledTemporarily || isGlobalBlacklisted || isFullscreenBlocking;
            var shouldDisableAllHooks = hotkeysBlocked && !_explorerTracker.IsActiveWindowDialog;
            if (shouldDisableAllHooks)
            {
                _hotkeyDetector.CancelDoubleTaps();
                if (isKeyUp) _hotkeyDetector.ResetDoubleTaps();
            }
            // A shared toggle chord focuses the inline card before it can open Quick Panel.
            var checkPanelHotkeys = !isKeyUp && wakeTest == null && !shouldDisableAllHooks && !isGlobalBlacklisted
                && !(IsInlineWindowOnScreen && _hotkeyDetector.IsToggleWindowComboDown(vkCode));
            if (checkPanelHotkeys
                && _hotkeyDetector.CheckQuickPanelHotkey(vkCode, out var consumeQuickPanel, time)
                && !IsBlacklisted(_settings.QuickPanel.BlacklistedProcesses))
            {
                if (!_hotkeyDetector.QuickPanelKeyRepeated)
                {
                    OnQuickPanelHotkey?.Invoke();
                    OnQuickPanelWakeRule?.Invoke(_hotkeyDetector.MatchedQuickPanelRuleId!);
                }
                if (consumeQuickPanel) return (IntPtr)1;
            }
            if (checkPanelHotkeys
                && _hotkeyDetector.CheckClipboardPanelHotkey(vkCode, out var consumeClipboardPanel))
            {
                if (!_hotkeyDetector.QuickPanelKeyRepeated)
                {
                    OnClipboardPanelHotkey?.Invoke();
                    if (consumeClipboardPanel) return (IntPtr)1;
                }
            }
            if (checkPanelHotkeys
                && _hotkeyDetector.CheckClipboardQuickPasteSlot(vkCode, out var quickPasteSlot, out var consumeQuickPaste))
            {
                if (!_hotkeyDetector.QuickPanelKeyRepeated)
                {
                    OnClipboardQuickPaste?.Invoke(quickPasteSlot);
                    if (consumeQuickPaste) return (IntPtr)1;
                }
            }
            if (!shouldDisableAllHooks && _hotkeyDetector.CheckToggleWindowHotkey(vkCode, time, out var consumeToggleKey, OnDoubleCtrl, isKeyUp))
            {
                if (consumeToggleKey)
                {
                    return (IntPtr)1;
                }
            }
            // 2. Filter key inputs for Inline Search
            if (IsQuickSearchWindowVisible)
            {
                return KeyboardNativeMethods.CallNextHookEx(_hookId, nCode, wParam, lParam);
            }
            if (!isKeyUp && InputHandoff.IsPending && (hookStruct.flags & KeyboardNativeMethods.LLKHF_INJECTED) == 0)
            {
                if (_hotkeyDetector.HasControlAltOrWindowsDown || vkCode is 0x1B or 0x09)
                    InputHandoff.Cancel();
                else if (InlineInputHandoff.IsPrintableKey(vkCode) || vkCode is 0x08 or 0x0D or 0x20 or >= 0x23 and <= 0x28 or 0x2E)
                {
                    if (InputHandoff.TryAppend(fgHwnd, ToBufferedKey(hookStruct), Environment.TickCount64))
                        return (IntPtr)1;
                }
            }
            if (fgHwnd != IntPtr.Zero)
            {
                if (ShouldBypassOwnWindow(fgPid, fgHwnd, AppProcessId, _explorerTracker))
                {
                    // Search/settings keep normal input. A recognized own picker also keeps native
                    // typing below, but must first be allowed to use Quick Switch/Quick Navigation.
                    return KeyboardNativeMethods.CallNextHookEx(_hookId, nCode, wParam, lParam);
                }
                var rootFg = ExplorerNativeHooks.GetAncestor(fgHwnd, ExplorerNativeHooks.GA_ROOTOWNER);
                if (rootFg == IntPtr.Zero) rootFg = fgHwnd;
                if (_explorerTracker.ActiveHwnd != IntPtr.Zero && rootFg != _explorerTracker.ActiveHwnd)
                {
                    if (!IsDescendantOrOwned(_explorerTracker.ActiveHwnd, fgHwnd) && !IsImeWindow(fgHwnd))
                    {
                        // Refresh stale WinEvent state before Quick Navigation and Quick Switch.
                        // Bound the work to avoid Windows dropping the low-level hook on timeout.
                        _explorerTracker.ReclassifyActiveWindowBounded(fgHwnd);
                    }
                }
            }

            // File dialogs and recognized file managers remain eligible even when their process is on the
            // blacklist or the window is fullscreen. Other foreground processes honor both protections.
            var shouldDisableQuickNavigation = QuickNavigationHotkeyGate.ShouldSuppress(
                _explorerTracker.IsActiveWindowDialog || _explorerTracker.ActiveInlineAdapter?.IsFileExplorer == true,
                IsHotkeysDisabledTemporarily, isGlobalBlacklisted, isFullscreenBlocking);
            if (!isKeyUp && !shouldDisableQuickNavigation && _hotkeyDetector.CheckQuickNavigationHotkey(vkCode, out var consumeQuickNavigation, time))
            {
                OnQuickNavigationHotkey?.Invoke();
                if (consumeQuickNavigation) return (IntPtr)1;
            }
            // 3. Detect and handle Quick Switch Hotkey
            if ((!hotkeysBlocked || _explorerTracker.IsActiveWindowDialog) && _hotkeyDetector.CheckAndHandleQuickSwitch(vkCode, time, out var consumeQuickSwitchKey, isKeyUp))
            {
                if (consumeQuickSwitchKey)
                {
                    return (IntPtr)1;
                }
            }
            if (isKeyUp)
                return KeyboardNativeMethods.CallNextHookEx(_hookId, nCode, wParam, lParam);
            // If text input is focused, bypass
            if (fgHwnd != IntPtr.Zero && InputFocusEvaluator.IsForegroundTextInputFocused(fgHwnd))
            {
                return KeyboardNativeMethods.CallNextHookEx(_hookId, nCode, wParam, lParam);
            }
            if (_explorerTracker.IsActiveWindowDialog)
            {
                return KeyboardNativeMethods.CallNextHookEx(_hookId, nCode, wParam, lParam);
            }
            // 4. Handle Inline Search key events
            if (!hotkeysBlocked && this.HandleInlineSearchKeys(vkCode, hookStruct, fgHwnd, fgThread, fgPid))
            {
                return (IntPtr)1;
            }
        }
        return KeyboardNativeMethods.CallNextHookEx(_hookId, nCode, wParam, lParam);
    }
    internal bool TryHandleFavoriteDoubleTap(int vkCode, uint time, bool isGlobalBlacklisted, bool isFullscreenBlocking)
    {
        if (IsHotkeysDisabledTemporarily || isGlobalBlacklisted || isFullscreenBlocking
            || !_hotkeyDetector.CheckFavoriteDoubleTap(vkCode, time, out var favoriteIndex)) return false;

        OnFavoriteDoubleTapHotkey?.Invoke(favoriteIndex);
        return true;
    }

    public void Dispose() => Stop();

    internal static bool ShouldBypassOwnWindow(uint foregroundPid, nint foreground, uint appPid, ExplorerTracker tracker) =>
        (foregroundPid == (uint)Environment.ProcessId || (appPid != 0 && foregroundPid == appPid))
        && !(tracker.IsActiveWindowDialog && foreground != 0 && tracker.ActiveHwnd == foreground);

    private bool IsDescendantOrOwned(IntPtr parent, IntPtr child)
    {
        if (parent == IntPtr.Zero || child == IntPtr.Zero) return false;
        if (parent == child) return true;

        var current = child;
        while (current != IntPtr.Zero)
        {
            if (current == parent) return true;
            var temp = ExplorerNativeHooks.GetParent(current);
            if (temp == IntPtr.Zero || temp == current) break;
            current = temp;
        }
        var rootOwner = ExplorerNativeHooks.GetAncestor(child, ExplorerNativeHooks.GA_ROOTOWNER);
        if (rootOwner == parent) return true;

        return false;
    }
    private bool IsImeWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return false;
        var sbClass = new StringBuilder(256);
        ExplorerNativeHooks.GetClassName(hwnd, sbClass, sbClass.Capacity);
        var fgClass = sbClass.ToString();
        return fgClass.Contains("IME", StringComparison.OrdinalIgnoreCase) ||
               fgClass.Contains("Candidate", StringComparison.OrdinalIgnoreCase) ||
               fgClass.Contains("InputTip", StringComparison.OrdinalIgnoreCase) ||
               fgClass.Contains("InputSwitch", StringComparison.OrdinalIgnoreCase);
    }
}
