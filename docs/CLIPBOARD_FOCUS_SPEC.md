# Clipboard panel: do not steal focus from the target app

## Problem
`ClipboardPanelView.TryShow()` calls `window.Show()`, `_window.Activate()` and `SearchBox.Focus()`. The panel becomes the foreground window, so the text caret and selection in the app the user was typing in disappear. Pasting still works (PasteBackHelper re-activates the target), but the experience is poor, and clicking elsewhere triggers `Deactivated` -> `ClosePanel()`.

Goal: opening the panel with the hotkey must leave the target app's caret/focus untouched (like Windows' own Win+V). The user can click a row to paste, scroll, hover to preview, and use the keyboard, without the panel ever becoming the foreground window, unless they explicitly choose to search.

## Design: passive (non-activating) by default, on-demand activation for search
1. **Non-activating window.** For the clipboard panel window only: `ShowActivated = false`, extended style `WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW` (apply on SourceInitialized via SetWindowLongPtr; keep Topmost so it stays above the target). Do not call `Activate()` or `SearchBox.Focus()` in the passive path. Mouse clicks on a WS_EX_NOACTIVATE window do not activate it, so row click paste, hover preview, inline Plain/Pin/Delete buttons and wheel scrolling keep working with the target still foreground. Do not change `PluginWindow` behavior for other plugins; add an opt-in (for example a `NoActivate` property or a small helper in the clipboard plugin).
2. **Keyboard while passive.** Install a `WH_KEYBOARD_LL` hook (plugin-local, App process, only while the panel is visible and passive; unhook on close/active/dispose). It swallows and routes ONLY: Up, Down, Home, End, PageUp, PageDown, Enter (paste), Ctrl+Enter (plain text), Esc (close), Delete, Ctrl+P (pin), Ctrl+1..9 and the configured slot keys, and `Ctrl+F` or `/` (enter search mode). Every other key, including normal typing, passes through to the target app untouched. Route the swallowed keys through the existing `ClipboardPanelKeys.Resolve` / action code on the UI thread (post with Dispatcher.BeginInvoke; the hook callback must return fast). Keep the resolver a pure, testable function.
3. **Search mode = explicit activation.** When the user clicks the search box, presses Ctrl+F or `/`, remove WS_EX_NOACTIVATE (or use SetWindowLong), `Activate()`, focus `SearchBox`, and unhook the passive keyboard hook. This is the only path that takes focus, so typing a query works. After a paste or Esc from search mode, existing PasteBackHelper logic restores the target as it does today.
4. **Paste when target is already foreground.** In `PasteBackHelper.PasteAsync`, the `GetForegroundWindow() != target.Handle` branch already skips SetForegroundWindow when the target is foreground. Keep that, and make sure passive-mode paste never calls SetForegroundWindow/Activate. Still call `EnsureTargetStillIntended`.
5. **Closing rules in passive mode.** `Deactivated` never fires, so close on: Esc, successful paste, a mouse click outside the panel (use a WinEvent `EVENT_SYSTEM_FOREGROUND` listener or the existing PasteTargetTracker: if the foreground window changes to a window that is not the panel and not the original target, close), the hotkey pressed again (already a toggle), and app exit. In search/active mode keep the current Deactivated close behavior.
6. **Fallbacks.** If the keyboard hook fails to install, or the target is higher integrity than this process (UIPI blocks hooks and input), fall back to the current active mode (Activate + focus search) so nothing regresses. Add a plugin setting `TakeFocusOnOpen` (Boolean, default false, with translations in all 7 languages under Plugins/ClipboardHistory/Resources/Translations/*/Plugin.json and a test updating the schema field count in ClipboardSettingsTests) that forces the old active behavior.
7. **Placement.** Keep `ClipboardPanelPlacement`. Optionally nudge the panel so it does not cover the caret (use `GetGUIThreadInfo` caret rect of the target thread when available); skip if it adds risk.
8. **Hints.** In passive mode the footer hint bar should show: Click paste, Up/Down + Enter, Ctrl+Enter plain text, Ctrl+F search, Esc close. Add translation keys for any new text in all 7 languages.

## Constraints
- Follow AGENTS.md (deletion over addition, no new dependencies, `ponytail:` notes for known ceilings). No emoji in XAML. Respect SourceSizeGate per-file limits (split a small helper file such as `ClipboardPanelFocus.cs` / `ClipboardPassiveKeyboard.cs` if needed). Keep all theme and localization keys.
- Use `D:\Dev\Toolchains\dotnet\dotnet.exe` only.

## Tests (MSTest, add to Tests/Plugins/ClipboardHistory)
- Pure resolver: passive-mode key map returns the expected action for each routed key and `None` (pass-through) for letters, Space, Backspace, Tab, Ctrl+C/V/X/A etc.
- Window style helper: after creation the clipboard window has WS_EX_NOACTIVATE|WS_EX_TOOLWINDOW (STA test, as other view tests); switching to search mode clears NOACTIVATE.
- Passive TryShow does not make the panel the foreground window and does not focus SearchBox (assert `IsActive == false`, `SearchBox.IsKeyboardFocused == false`).
- Foreground-change close decision as a pure function.
- Existing ClipboardPanelViewTests/KeysTests keep passing; update only where the intentional behavior changed.

## Verification
1. `dotnet build Lertaro.slnx` 0 errors; `dotnet test Tests/Tests.slnx -c Release` 0 failures; SourceSizeGate passes.
2. Do not install or commit yet. Report changed files and test counts.
