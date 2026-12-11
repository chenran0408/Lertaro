# Lertaro UX, Bugfix & Frontend-Backend Consistency Specification

**Scope**: Fix the borderless blacklisted game right-click conflict bug, overhaul Clipboard / Blacklist / Hotkey Settings UX for effortless smoothness (far surpassing Windows Win+V), and eliminate frontend-backend state drift.  
**Design Rules**: Keep Apple HIG × Ant Design 5.x restraint (zero emoji in XAML, native `AppIconFontFamily` glyphs, concentric 12/8/6/4px radii, respect repo `SourceSizeGate` per-file line limits, preserve all 83 theme keys).

---

## 1. CRITICAL BUG FIX: Right-Click Hold vs Borderless Blacklisted Games
**Target Files**: `Core/Hook/InlineSearch/QuickPanelMouseGestureHook.cs`, `Core/Hook/InlineSearch/QuickPanelMouseWakePolicy.cs`, `Core/Hook/InlineSearch/MouseHookService.cs` (and tests).

### Root Cause
In `QuickPanelMouseGestureHook.Process(...)`:
- On mouse-down (`WM_RBUTTONDOWN` / `0x0204`), the hook skips policy checks and immediately swallows the button press (`return true`) globally on EVERY window — including borderless fullscreen games on the blacklist (e.g. `Overwatch.exe`, `cs2.exe`).
- When `TimerTick` fires 600ms later and `_allowed(...)` returns `false`, it executes `_press.CancelPendingHold(); return;` **without replaying the swallowed press**, permanently eating the user's right-click in-game (and moving > 6px replays a synthetic `SendInput` which causes lag or drops in borderless games).

### Required Fix
1. **Zero-Swallow Down-Edge Gate**:
   - On `isDown` (when `test == null`), **immediately evaluate `_allowed(root, settings, test, time)` BEFORE starting `_press.BeginHold` or swallowing the event**.
   - If `_allowed(...)` is `false` (i.e., cursor is NOT on Desktop & NOT on a whitelisted app, OR target/foreground process is in either Global or QuickPanel blacklist, OR blocked by fullscreen policy), **immediately `return false`** — zero swallow, zero timer, zero synthetic `SendInput`!
   - To keep the low-level mouse hook ultra-fast (< 0.05ms, zero stutter), add a lightweight short-lived per-HWND cache (e.g. `lastRootHwnd` / `lastFgHwnd` + timestamp window ~200–300ms, invalidated on settings change) for `ProcessOf(hwnd)` and `IsDesktopWindow(hwnd)` (keeping testability intact when a custom `allowed` delegate is injected in unit tests).
2. **Safe Timer Fallback**:
   - In `TimerTick`, if the foreground/target window became disallowed *during* the 600ms hold, call `ReturnPressToSystem()` (not bare `CancelPendingHold()`) if `test == null` so a real right-button hold is never silently swallowed into a black hole.
3. **Verify Blacklist Consistency**:
   - Confirm `QuickPanelTabSelection.IsBlocked` checks BOTH `settings.BlacklistedProcesses` AND `settings.QuickPanel.BlacklistedProcesses` for BOTH `targetProcess` (window under cursor) AND `foregroundProcess` (active window, e.g., borderless game even if cursor momentarily hits another monitor/desktop edge!).
4. **Unit Tests**:
   - Add MSTest cases in `Tests/` verifying:
     - When `allowed` returns `false` (e.g. borderless blacklisted game or non-desktop non-whitelisted window), `Process(WM_RBUTTONDOWN, ...)` returns `false` (pass-through), does NOT start a hold, and does NOT call `replay` on release.
     - When `allowed` returns `true` on desktop and holds, behavior works normally; if `allowed` flips to `false` by `TimerTick`, `ReturnPressToSystem` replays button-down rather than eating it.

---

## 2. Clipboard Panel UX Overhaul (Keep Single-Click Paste, Beat Windows Win+V!)
**Target Files**: `Plugins/ClipboardHistory/View/ClipboardPanelView.xaml`, `ClipboardPanelView.xaml.cs`, `ClipboardPanelActions.cs`, `ClipboardPanelRows.cs`, `ClipboardPanelKeys.cs`, `ClipboardPanelLabels.cs` (respecting file line limits!).

### Core Interaction Requirements (User explicitly chose **Single-Click = Instant Paste**)
1. **Hover-to-Preview (Zero-Click Inspection)**:
   - Keep **left single-click on a row = instant paste** (fast like Win+V!).
   - Add **hover-to-preview**: hovering the mouse over a clipboard row updates the right-side Preview Pane (or selects/previews the hovered item smoothly without closing the window), so users can scan full text/images/files just by gliding the cursor before single-clicking to paste!
   - Keep keyboard ↑/↓ navigation updating selection & preview immediately + `Enter` = paste, `Ctrl+Enter` = paste plain text.
2. **Buttery-Smooth Native Mouse-Wheel Scrolling**:
   - Remove the wheel hijack in `Lst_PreviewMouseWheel` (`NavigateWheel`) that forced 1-row-per-notch sluggish stepping. Let WPF `ScrollViewer` handle smooth native scrolling over the list!
3. **Zero-Flicker Instant Search**:
   - Fix `RebuildRows` / `FilterRowsAsync`: do NOT disable `Lst` (`Lst.IsEnabled = false`) and do NOT flash `EmptyText = "Searching..."` on every keystroke!
   - For typical history sizes (e.g. `scoped.Length <= 500`), filter synchronously in < 1ms for instant zero-flicker results. For larger sets, keep existing rows visible while filtering asynchronously and swap results cleanly when ready.
4. **Inline Hover Quick-Actions (1-Click Plain Text / Pin / Delete)**:
   - On each row, show subtle, crisp inline icon buttons (`AppIconFontFamily`) on hover (aligned beside the shortcut badge):
     - Plain-text paste (`&#xE8D2;` or `&#xE77F;` — only for text/HTML entries)
     - Pin / Unpin (`&#xE718;` / `&#xE77A;` — always visible when pinned, hover-visible otherwise)
     - Delete (`&#xE74D;`)
   - **CRITICAL**: Clicking an inline action button must mark `e.Handled = true` on `PreviewMouseLeftButtonDown`/`Up` so it executes that action WITHOUT triggering row single-click paste!
5. **Clear `Ctrl+1`~`Ctrl+9` Badges & Apple/Ant Polish**:
   - Display quick-paste slot badges clearly as `Ctrl+1` .. `Ctrl+9` (matching actual behavior when SearchBox has focus!) rather than ambiguous bare `1`..`9`.
   - Upgrade category tabs (`TypeFilters`) to a clean Apple/Ant Segmented Control (`BadgeBackground` track + `CardBackground` active pill).
   - Upgrade bottom bar to concise keycap hints (`单击/↵ 粘贴` · `Ctrl+↵ 纯文本` · `Ctrl+P 置顶` · `Del 删除`) alongside clean Copy/Paste buttons.

---

## 3. Blacklist Settings UX & Inheritance Clarity
**Target Files**: `App/Views/Settings/Hotkey/HotkeyBlacklistTabSection.xaml`, `App/ViewModels/Settings/BlacklistSettingsViewModel.cs`, `App/ViewModels/Settings/ProcessBlacklistEditorViewModel.cs`, `App/Resources/Styles/Windows/SettingsWindow.xaml` (where `ProcessListEditorTemplate` lives), `App/Views/Settings/RunningProcessPicker.xaml`.

1. **Clear Inheritance Banner on QuickPanel Blacklist**:
   - In the QuickPanel blacklist tab, display a clean subtle info banner showing: *"已自动继承全局黑名单（N 项），无需重复添加"* (localized via existing/added zh-CN & en-US strings or clean bound summary) and show inherited global process chips read-only or warn clearly if the user tries to add a process already covered by Global Blacklist.
2. **Flatten Adding Flow (No Deep Expander Nesting)**:
   - Surface the quick manual input box (`输入进程名如 cs2.exe，回车添加`) + `"从运行中程序选择"` toggle button directly at the top of `ProcessListEditorTemplate` (instead of burying manual input inside an `Expander`!).
   - Keep "批量导入/导出" (`BulkText`) as a secondary collapsible section so daily single-add and running-process picking are 1-click fast.
   - Auto-normalize common inputs cleanly (e.g., trim quotes/paths; preserve existing `ProcessNameFilter` matching semantics).

---

## 4. Hotkey Settings UX & Flattened QuickPanel Wake Config
**Target Files**: `App/Views/Settings/Hotkey/HotkeyQuickPanelWakeSection.xaml`, `App/Views/Settings/Hotkey/HotkeyGlobalTabSection.xaml`, `App/Views/Controls/HotkeyRecorderControl.xaml`, `App/Views/Controls/HotkeyRecorderControl.xaml.cs`, `App/ViewModels/Settings/HotkeySettingsViewModel.cs`.

1. **Specific Conflict Attribution**:
   - Upgrade conflict warnings in `HotkeySettingsViewModel` so instead of a vague `"快捷键冲突"`, it names the **exact conflicting shortcut** (e.g., `与「打开完整窗口」冲突` / `Conflicts with "Open full window"`). Keep existing translation keys fallback-safe so existing tests don't break.
2. **Clear Recording Visual State in `HotkeyRecorderControl`**:
   - When `HotkeyBox` is keyboard-focused (recording), show an unmistakable Apple/Ant recording state: accented border + clear placeholder/hint when empty or active (`"按下快捷键… (Esc 取消)"`).
   - Keep `RequireModifier`, `AllowBareModifier`, `ModifierOnly`, and `DoubleTap` behaviors intact, and keep recording state synced via `SetHotkeyRecorderFocused`.
3. **Flatten `HotkeyQuickPanelWakeSection` (Eliminate 4-Level Expander Nesting)**:
   - Replace the 3-level nested `Expander`s (`RowMouseScope` -> `SettingsDetailsExpander` -> `ExtraProgramsExpanded` -> `SettingsDetailsExpander`) with clean, flat, readable cards:
     - Card 1: Wake triggers list (with inline enabled toggle, summary, Edit/Test/Remove) + quick add preset row.
     - Card 2: Mouse wake scope (always visible when mouse trigger exists, or cleanly expanded by default): direct `CheckBox` for `"允许在桌面空白处触发"`, concise 1-line hint text (no nested `Expander` around a 1-line hint!), and a clean single collapsible section for `"额外允许的应用白名单"`.

---

## 5. Frontend-Backend Consistency Audit & Fixes
1. **Dynamic Keyboard Hints in `QuickSearchWindow` Footer (`StatusBarControl`)**:
   - Currently `StatusBarControl.xaml` hardcodes `Ctrl+O` and `Alt+P`!
   - Bind those footer keycap badges dynamically to the active `UserSettings.Hotkeys.ActionsMenuHotkey` and `UserSettings.Hotkeys.QuickLookHotkey` (formatted via `HotkeyStringFormat.ToDisplayText`), and refresh them immediately in `OpenSearchWindowRefresher.AfterSettingsSaved()` when the user saves Hotkey settings! Hide a hint badge automatically if the user clears/disables that hotkey.
2. **Single Source of Truth on Save & Live Hot-Reload**:
   - Verify `SettingsViewModel.ApplyAsync()` updates `_userSettings`, notifies Hook (`IpcMessageId.ReloadSettings`), refreshes open search windows (`OpenSearchWindowRefresher.AfterSettingsSaved()`), and notifies `ClipboardPanelView` / `ClipboardRuntime` if clipboard hotkey/slot settings changed — so changes take effect immediately without restart.

---

## 6. Verification Gates
1. Build full solution (`D:\Dev\Toolchains\dotnet\dotnet.exe build Lertaro.slnx`) with **0 errors**.
2. Run full test suite (`D:\Dev\Toolchains\dotnet\dotnet.exe test Tests/Tests.slnx -c Release`) including `SourceSizeGate`, `App`, `Core` (with new right-click borderless game tests!), `ClipboardHistory` tests — **0 failures**.
3. Do NOT git commit yet; leave clean unstaged changes on `feat/ui-redesign-apple-ant` and summarize all changed files & test counts.
