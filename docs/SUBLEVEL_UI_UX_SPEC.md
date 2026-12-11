# Lertaro Sub-Level UI/UX Optimization Spec

## 1. Design System Mandate (Apple HIG × Ant Design 5.x × Fluent Glass)
All secondary windows, overlays, settings pages, dialogs, and plugin sub-views MUST adhere to the same visual language established in `docs/UI_REDESIGN_SPEC.md`:
- **Zero "AI Slop"**:
  - No neon or rainbow gradients, no decorative glowing borders, no multi-color icon badge boxes.
  - No emoji characters in XAML chrome or buttons; use `AppIconFontFamily` (`Segoe Fluent Icons` / `Segoe MDL2 Assets`) glyphs only.
  - Neutral gray canvas and card hierarchy; single system-blue focal accent (`AccentBrush` / `AccentHoverBrush` / `AccentActiveBrush`).
- **Concentric Corner Radii**:
  - Top-level floating windows & dialogs: `12px`
  - Settings section cards & inner panels: `10px`
  - Inputs, buttons, list items, tabs, combo boxes: `6px`
  - Keycap badges, small tags, status pills: `4px`
- **Borders & Elevation**:
  - Prefer 1px hairlines (`BorderBrush` / `SubtleBorderBrush` / `ControlBorderBrush`) and tonal surface shifts (`SurfaceBrush`, `CardBackgroundBrush`, `HoverBrush`) over heavy drop shadows or harsh dark dividers.
- **Typography & Spacing**:
  - 4px spacing grid (`4 / 8 / 12 / 16 / 20 / 24px`).
  - Clear visual hierarchy: Page Title `18-20px SemiBold`, Section Header `13-14px SemiBold`, Body/Label `13px Normal`, Helper/Caption `11.5-12px` with `TextSecondaryBrush` / `TextTertiaryBrush`.
  - Never crowd interactive rows: settings rows and list items should have comfortable vertical rhythm (`MinHeight="36-44"`, horizontal padding `12-16`).

## 2. Hard Invariants (Must Not Break)
1. **83-Key Theme Contract**: Never rename, remove, or change the semantic contract of keys in `Plugins/CoreExtensions/Resources/Themes/Light.xaml` or `Dark.xaml`. All 103 theme/contrast tests must stay green.
2. **Binding & Code-Behind Compatibility**: Preserve all existing `x:Name`, `Command`, `Binding`, `Click`, `SelectionChanged`, `Tag`, and event handler signatures so no runtime behavior or test breaks.
3. **7-Locale Parity**: Avoid adding new user-visible strings unless strictly necessary; if any new translation key is added, add it to all 7 locales (`en-US`, `es-ES`, `ja-JP`, `ko-KR`, `zh-CN`, `zh-HK`, `zh-TW`).
4. **SourceSizeGate**: All modified C# files must stay within `Tests/Tools/SourceSize` limits.
5. **Lazy Senior Dev Rule**: Prefer refining shared styles (`App/Resources/Styles/**`) over duplicating style overrides across dozens of pages.

## 3. Execution Waves

### Wave 1: Shared Controls + Core Secondary Windows & Overlays
- **Shared Controls** (`App/Resources/Styles/Controls/`):
  - `Button.xaml`: Crisp AntD/Apple primary, default, ghost, and danger button states with `6px` radius, balanced padding, subtle hover/pressed transitions, clear keyboard focus ring.
  - `TextBox.xaml`: Clean `6px` radius, hairline border, crisp blue focus ring (`AccentBrush`), clear placeholder contrast.
  - `Controls.xaml` (CheckBox, ToggleSwitch, RadioButton, TabControl): Consistent `6px` / pill geometry, smooth neutral-to-accent toggle states, clean segmented/underline tab styling.
  - `Menu.xaml`: macOS/Fluent context menu polish (`8-10px` popup radius, `6px` item radius, clean hover fill, muted shortcut column, subtle hairline separator).
  - `Slider.xaml` & `ScrollBar.xaml`: Slim, unobtrusive macOS-style scrollbars that stay subtle at rest and thicken smoothly on hover; clean circular thumb + neutral/accent track on sliders.
- **Core Secondary Windows**:
  - `QuickLookWindow.xaml` & `MediaPreviewControl.xaml`: Refined floating preview chrome (`12px` outer radius), clean translucent header with file title/meta and subtle action buttons, unobtrusive media controls.
  - `InlineSearchWindow.xaml` & `App/Resources/DataTemplates/InlineSearchResult.xaml`: Align with `QuickSearchWindow` — clean `12px` shell, `6px` result rows, inset `2.5px` accent indicator on selection, zero empty pill outlines, crisp path/match typography.
  - `QuickSwitchBarWindow.xaml`: Compact, refined floating switcher bar (`10-12px` radius, clean icon/label pills, clear active highlight).
  - `SpaceAnalyzerView.xaml`: Clean top toolbar + breadcrumb bar, structured summary/filter row, refined treemap/list split with clear card borders and readable size bars.
- **Plugin Secondary Views**:
  - `Plugins/Calendar/View/CalendarView.xaml` & `AlmanacPanel.xaml`: Crisp Apple Calendar-like day grid, clean today/selected circular or `6px` accent highlight, muted weekend/out-of-month days, tidy almanac card without visual clutter.
  - `Plugins/FileUnlocker/FileOccupationView.xaml`: Structured process lock list with clear process name/PID/path hierarchy and clean primary/secondary action buttons.

### Wave 2: Settings Shell & All Remaining Settings Pages
- **Shared Settings Styles** (`App/Resources/Styles/Windows/`):
  - `SettingsWindow.xaml`, `SettingsSidebar.xaml`, `SettingsComboBox.xaml`:
    - Refined Apple-style left navigation rail (`6px` item pills, subtle active fill + inset accent bar, clean group labels, comfortable item height).
    - Standardized settings section cards (`10px` radius, subtle `1px` border, `16px` padding, consistent vertical gap between cards, clean row dividers).
    - Crisp `ComboBox` (`6px` radius, clean dropdown popup `8px` radius, consistent item padding).
- **Settings Shell** (`App/Views/Settings/SettingsWindow.xaml`):
  - Clean title/header region, balanced sidebar width, sticky/clear search bar in sidebar or top bar, clean content scroll padding (`MaxWidth` or balanced margins so wide windows don't stretch controls awkwardly).
- **All Remaining Settings Pages**:
  - `General/*` tabs, `AppearanceSettingsPage` + `AppearanceThemeCardTemplate` + `BackgroundSettingsSection` + `TaskbarSettingsSection`
  - `IndexSettingsPage` + `IndexSettings/*` tabs & `Templates.xaml`
  - `Plugins/*` (`PluginManagementSettingsPage`, `PluginCard`, `PluginConfigSection`, `PluginRuntimeStatusView`, `FieldRowTemplate`, `Templates`, `CustomControlStyles`)
  - `QuickPanel/*` & `QuickLaunch/*`
  - `FavoritesSettingsPage`, `HistorySettingsPage`, `ServiceSettingsPage`, `AboutSettingsPage`, `LocalSend/LocalSendSettingsPage`, `LocalSend/LocalSendSendCard`, `RunningProcessPicker`, `PathEntryEditor`
  - UX improvements: consistent card grouping, readable helper descriptions, aligned right-hand controls, clear hover/focus states, zero clipped text in Chinese (`zh-CN`) and English (`en-US`).

### Wave 3: LocalSend, Notifications, Onboarding & Dialogs
- **LocalSend**: `App/Resources/Styles/Windows/LocalSendWindow.xaml` + `App/Views/LocalSend/*` — unified `12px` window chrome, clean device radar/list cards (`10px`), clear file queue items (`6px`), clean progress bar & primary/cancel button hierarchy.
- **Notifications**: `NotificationCardWindow.xaml` & `NotificationNoticeWindow.xaml` — sleek macOS-style toast cards (`12px` radius, hairline border, crisp icon + title + body rhythm, subtle close button on hover).
- **Onboarding**: `OnboardingWindow.xaml` & `TipCardWindow.xaml` — clean, airy welcome/tip cards without gimmicky gradients, clear step indicator and primary CTA.
- **Dialogs**: `CustomMessageBoxWindow.xaml`, `PluginFieldPromptWindow.xaml`, `UpdateDialogWindow.xaml` — consistent `12px` modal chrome, clear title/message hierarchy, right-aligned AntD/macOS button bar (secondary on left, primary on right), comfortable padding.
