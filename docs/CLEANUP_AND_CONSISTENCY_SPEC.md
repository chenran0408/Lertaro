# Lertaro Similar-Issue Sweep & Defensive Bloat Cleanup Specification

Follow `AGENTS.md` ("Ponytail, lazy senior dev mode: Deletion over addition. Boring over clever. Fewest files possible.").
Every change must preserve real OS/trust-boundary safety and pass all existing + new unit tests (`dotnet test Tests/Tests.slnx -c Release` and `SourceSizeGate`).

---

## 1. Fix Remaining Similar Hook / Blacklist / Hot-Path Bugs
1. **`Core/Hook/InlineSearch/KeyboardHookService.cs`**:
   - **Fix blacklisted/fullscreen/paused game conflict on Favorite Double-Tap**: Move `CheckFavoriteDoubleTap` BELOW the `shouldDisableAllHooks` gate (or gate it on `wakeTest == null && !shouldDisableAllHooks`) so favorite double-tap hotkeys NEVER fire or swallow keys inside blacklisted games, blocked fullscreen apps, or while hotkeys are paused! Add a unit test proving this.
   - **Eliminate 7x redundant per-keystroke Win32 process blacklist queries**: Compute `isGlobalBlacklisted` ONCE per keydown (and `isQuickPanelBlacklisted` ONCE only when QuickPanel hotkey check needs it). Remove the accidental copy-pasted `QuickPanel.BlacklistedProcesses` check from `ClipboardPanelHotkey` and `ClipboardQuickPasteSlot` (global blacklist already covers them via `shouldDisableAllHooks`).
2. **`Core/Hook/InlineSearch/MouseHookService.cs`**:
   - Eliminate duplicate `Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam)` calls in `HookCallback` — unmarshal once per `nCode >= 0` event and reuse it across `_panelGestures` and click/double-click/middle/right handlers.
3. **`Core/Hook/FullscreenHelper.cs` & `Core/Hook/Ipc/HookProcess.cs`**:
   - Audit for any remaining inconsistencies where `QuickNav` or `InlineSearch` or `QuickSwitch` misses blacklist/borderless-game gating or duplicates process lookup unnecessarily.

---

## 2. Fix Similar Settings UX Friction & Visual Inconsistencies
1. **Unwrap Silly 1-Line `SettingsDetailsExpander` Wrappers**:
   - In `App/Views/Settings/IndexSettings/ExclusionsTab.xaml` (3 sub-tabs), `App/Views/Settings/QuickLaunch/QuickLaunchSettingsPage.xaml`, and any other `App/Views/Settings/**/*.xaml` page where a short 1–2 line hint text is pointlessly hidden inside `<Expander Style="{DynamicResource SettingsDetailsExpander}">`, replace it with clean direct muted `SettingsHintText` (respecting any UI test assertions that look up named elements!).
2. **Replace Remaining Harsh `ControlBorderBrush` Section Dividers**:
   - In `App/Views/Settings/Hotkey/HotkeySettingsPage.xaml`, `App/Views/Settings/IndexSettings/ExclusionsTab.xaml`, and other settings pages, replace horizontal divider lines using `ControlBorderBrush` with subtle `SeparatorBrush`.
3. **Check `QuickLaunchSettingsPage.xaml` / `ExclusionsTab.xaml` UX**:
   - Ensure adding a new item supports pressing `Enter` in the input box consistently (check `ExclusionsTab` input `TextBox`es for `InputBindings` / Enter-to-add just like Blacklist!).

---

## 3. Clean Up GPT Defensive Garbage & Dead Bloat (Net Code Reduction!)
Systematically audit and delete dead/redundant GPT-generated defensive bloat across `App/`, `Core/`, and `Plugins/` (keep real Win32/IO/IPC/trust-boundary error handling intact!):
1. **Dead Legacy Dual-Write Properties in `App/ViewModels/Settings/HotkeySettingsViewModel.cs` & Broken SettingsSearch Link**:
   - Fix `App/Helpers/SettingsSearchIndex.cs` line 170 (`MouseWake_OtherApps`): it currently sets the dead property `vm.Hotkeys.MouseWakeExtraProgramsExpanded = true` instead of `vm.Hotkeys.QuickPanelWake.ExtraProgramsExpanded = true`!
   - Remove dead/unused legacy VM properties on `HotkeySettingsViewModel` (`QuickPanelMouseRightHold`, `QuickPanelMouseCircle`, `QuickPanelRightHoldMilliseconds`, `QuickPanelMouseAllowDesktop`, `MouseWakeExtraProgramsExpanded`, `QuickPanelAlternateHotkey`, `QuickPanelHotkey` — verify zero XAML/test consumers before deleting each; keep JSON `HotkeyPageSettings` backward-compatibility intact).
2. **Audit Bare / Swallowing `catch { }` Blocks**:
   - Definitely clean `App/Services/UiMetrics.cs` lines 174–187 (5 ridiculous `try { double = settings.X.Y; } catch { }` blocks around simple property assignments -> clean null-safe assignments!).
   - Inspect `App/Helpers/ConfigValueHelper.cs:66`, `App/Helpers/HotkeyActionTrigger.cs:26`, `App/Helpers/PluginLoaderHelper.cs:226,286`, `App/Services/QuickLookManagerPositioning.cs:54,83`, `App/Services/TranslationManager.cs:41,67`, `Core/Hook/FullscreenHelper.cs:88`, `Core/Services/UsnServicePipeServer.cs:168`: delete impossible/defensive `try/catch` blocks around operations that cannot fail or that silently swallow real bugs; keep only genuine Win32/COM/registry/filesystem boundary catches with concise intent.
3. **Unwrap All 8 Unnecessary `SettingsDetailsExpander` Hint Wrappers**:
   - `App/Views/Settings/IndexSettings/ExclusionsTab.xaml` (3), `App/Views/Settings/QuickLaunch/QuickLaunchSettingsPage.xaml` (1), `App/Views/Settings/General/GeneralSettingsLayoutTab.xaml` (1), `App/Views/Settings/General/GeneralSettingsPreviewProvidersTab.xaml` (2), `App/Views/Settings/General/GeneralSettingsQuickNavigationTab.xaml` (1) — replace 1–2 line collapsed hint expanders with clean direct `SettingsHintText` (and verify no UI tests expect an `Expander` there).
3. **Audit Redundant Defensive Guards & Over-Engineered Glue**:
   - Remove provably dead private methods, unused private fields, unreachable fallback branches, redundant double-validation / duplicate `.Trim()` / `.Where()` / `.Distinct()` pipelines, and bloated multi-paragraph GPT defensive comments that merely apologize for removed workarounds.
   - Verify whether any trivial 1-caller wrapper helpers introduced purely as defensive indirection can be safely simplified without violating `SourceSizeGate`.
   - Do NOT remove legitimate `ponytail:` ceiling notes or load-bearing WPF comments (e.g. virtualization/layout invariants).

---

## 4. Verification Gates
1. Use `D:\Dev\Toolchains\dotnet\dotnet.exe build Lertaro.slnx` → **0 errors**.
2. Use `D:\Dev\Toolchains\dotnet\dotnet.exe test Tests/Tests.slnx -c Release` → **0 failures** (including new `CheckFavoriteDoubleTap` blacklist/fullscreen regression tests and `SourceSizeGate`).
3. Verify `git diff --stat` shows clean, focused changes with **net reduction in redundant code** where bloat was cleaned. Do NOT git commit yet.
