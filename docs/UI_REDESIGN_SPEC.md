# Lertaro UI & Interaction Redesign Specification
**Direction**: Fluent Glass (Direction A) × Apple HIG × Ant Design 5.x  
**Design Principle**: Zero "AI slop" — no neon gradients, no decorative rainbow icon boxes, no emoji in product chrome, no heavy outlines. Restrained neutral gray scale, single system-blue focal anchor, strict 4/8px spacing rhythm, concentric corner radii, native `Segoe Fluent Icons` (`AppIconFontFamily`), and crisp keyboard ergonomics.

---

## 1. Non-Negotiable Architecture & Compatibility Rules
1. **Preserve the 83-key Theme Contract**: Do NOT rename or remove any key in `Plugins/CoreExtensions/Resources/Themes/Light.xaml` or `Dark.xaml`. All 48 built-in themes share this contract.
2. **Do NOT touch business/search/service logic**: Keep `App/ViewModels/Search/Dispatch/**`, NTFS/USN services, IPC, and hotkeys intact. Only adjust XAML views, resource dictionaries, theme brushes, and minimal view/code-behind glue if strictly required.
3. **Preserve existing tests & file-line limits**: Do not break `UiMetrics` height calculations (especially `InlineSearchResultTemplate`, `QuickSearchWindow` layout math, and `QuickPanel` virtualization). Keep every modified file well under repo line-limit gates.
4. **Zero decorative emoji in XAML**: Use `AppIconFontFamily` (`Segoe Fluent Icons` / `Segoe MDL2 Assets`) or clean text only.

---

## 2. Color Palettes (Apple HIG Neutral × Ant Design 5.x)

### 2.1 `Plugins/CoreExtensions/Resources/Themes/Light.xaml`
Eliminate the legacy cold slate-blue `#F5F8FC` / harsh `#6D7B8E` border look. Shift to crisp Apple/Ant Design neutral surfaces with restrained system blue `#1677FF`:
- `ContentBg`: `#F7F8FA` (clean neutral canvas)
- `HeaderBg`: `#FCFCFD`
- `SidebarBg`: `#F2F4F7`
- `StatusBarBg`: `#F5F6F8`
- `CardBackground` / `SettingsCardBackground` / `ControlBackground` / `MenuBackground`: `#FFFFFF`
- `CardBorderBrush` / `BorderColor` / `SeparatorBrush` / `SettingsCardBorderBrush`: `#E6E8EC` (hairline neutral)
- `SettingsRowBorderBrush`: `#EEF0F3`
- `ControlBorderBrush`: `#D0D5DD` (soft neutral border instead of harsh `#6D7B8E`!)
- `WindowBorderBrush`: `#D5D9E0`
- `MenuBorderBrush`: `#DDE1E7`
- `TextPrimary` / `TextPrimary2` / `MenuText`: `#1D2129` (Ant Design / Apple high-contrast ink, ~88% black)
- `TextSecondary` / `TextSecondary2` / `WindowChromeText`: `#667085` (neutral secondary, ~55% ink)
- `IconMutedBrush` / `ShortcutColor`: `#6B7280`
- `ControlDisabledForeground` / `MenuDisabledText`: `#98A2B3`
- `AccentBlue` / `AccentColor` / `AccentBarColor` / `SidebarAccent` / `DefaultPluginIconColor`: `#1677FF` (Ant Design 5 system blue)
- `PrimaryButtonHoverBackground`: `#0958D9`
- `PrimaryButtonPressedBackground`: `#003EB3`
- `HoverBackground` / `ControlHoverBackground` / `ItemHover` / `WindowControlHover`: `#EFF1F5`
- `SidebarHover`: `#E8ECF2`
- `ItemSelected` / `SidebarSelected`: `#E6F0FF` (clean soft Apple/Ant selection wash — clearly distinct from `SidebarHover`!)
- `SidebarText`: `#344054`
- `SidebarTextActive`: `#0F172A`
- `HeaderColumnBg`: `#F4F5F7`
- `HeaderColumnText`: `#667085`
- `ActionsHeaderBg`: `#F7F8FA`
- `BadgeBackground`: `#F0F2F5`
- `BadgeBorderBrush`: `#E2E5EB`
- `BadgeText`: `#4E5969`
- `ScrollBarThumbBackground`: `#C4C9D4`, `Hover`: `#A8B0BF`, `Dragging`: `#8C95A6`

### 2.2 `Plugins/CoreExtensions/Resources/Themes/Dark.xaml`
Eliminate the muddy navy-blue `#181F2B / #8090A8` IDE tint. Shift to true Apple macOS neutral dark charcoal (`#1C1C1E` / `#242426` / `#2C2C2E`) with clean Apple/Ant dark blue `#4096FF`:
- `ContentBg`: `#1C1C1E`
- `HeaderBg`: `#222225`
- `SidebarBg`: `#18181A`
- `StatusBarBg`: `#1A1A1D`
- `CardBackground` / `SettingsCardBackground`: `#242427`
- `ControlBackground`: `#2A2A2E`
- `MenuBackground`: `#252528`
- `CardBorderBrush` / `BorderColor` / `SeparatorBrush` / `SettingsCardBorderBrush`: `#323236`
- `SettingsRowBorderBrush`: `#2C2C30`
- `ControlBorderBrush`: `#424248` (clean restrained dark hairline, replaces harsh `#8090A8`)
- `WindowBorderBrush`: `#3A3A40`
- `MenuBorderBrush`: `#3E3E44`
- `TextPrimary` / `TextPrimary2` / `MenuText`: `#F2F2F7`
- `TextSecondary` / `TextSecondary2` / `WindowChromeText`: `#98989F`
- `IconMutedBrush` / `ShortcutColor`: `#8E8E93`
- `ControlDisabledForeground` / `MenuDisabledText`: `#636366`
- `AccentBlue` / `AccentColor` / `AccentBarColor` / `SidebarAccent` / `DefaultPluginIconColor`: `#4096FF`
- `PrimaryButtonHoverBackground`: `#69B1FF`
- `PrimaryButtonPressedBackground`: `#1677FF`
- `HoverBackground` / `ControlHoverBackground` / `ItemHover` / `WindowControlHover`: `#2E2E33`
- `SidebarHover`: `#27272B`
- `ItemSelected` / `SidebarSelected`: `#1E334D` (calm translucent-feel blue wash, clearly distinct from `SidebarHover`)
- `SidebarText`: `#D1D1D6`
- `SidebarTextActive`: `#FFFFFF`
- `HeaderColumnBg`: `#222225`
- `HeaderColumnText`: `#98989F`
- `ActionsHeaderBg`: `#1F1F22`
- `BadgeBackground`: `#2E2E33`
- `BadgeBorderBrush`: `#3E3E45`
- `BadgeText`: `#C7C7CC`
- `ScrollBarThumbBackground`: `#55555C`, `Hover`: `#6C6C75`, `Dragging`: `#84848E`

---

## 3. Concentric Radii & Surface Tokens (`App/Resources/Styles/Tokens/`)
- **`Spacing.xaml`**:
  - `CornerRadiusWindow`: `12` (native Win11 DWM outer chrome)
  - `CornerRadiusWindowTop`: `11,11,0,0`
  - `CornerRadiusWindowBottom`: `0,0,11,11`
  - `CornerRadiusPopover`: `10`
  - `CornerRadiusControl`: `6` (Ant Design 5 standard 6px control/row radius)
- **`Colors.xaml`**:
  - Refine `PopoverShadowEffect`: `BlurRadius="20" ShadowDepth="6" Opacity="0.12"` (crisper, less muddy).
  - Refine `FluentFocusRing`: `RadiusX="7" RadiusY="7"` inner `RadiusX="6" RadiusY="6"` to stay concentric with `CornerRadiusControl=6`.

---

## 4. Component & Window Refinements

### 4.1 `QuickSearchWindow` + `StatusBarControl` + `SearchResultTemplate` + `ResultItemStyle`
1. **`App/Views/QuickSearchWindow/QuickSearchWindow.xaml`**:
   - Reduce outer `SearchContentFrame` margin from `12` to `8` (eliminates bulky "box-in-a-box" padding while preserving breathing room).
   - Refine `ResultsSeparator` margin to `4,6,4,2` with `Fill="{DynamicResource SeparatorBrush}"` (hairline 1px).
2. **`App/Views/Controls/StatusBarControl.xaml`**:
   - Upgrade from single plain text line to a **restrained Apple/Ant Design keyboard action footer**:
     - Left: 6px status indicator dot (`SuccessBrush`) + `TxtStatusInfo` (`FontSize="11.5"`, `SecondaryForegroundBrush`).
     - Right (`DockPanel` or `Grid Column="1"`): subtle, low-contrast keycap hints (using `BadgeBackground` + `BadgeBorderBrush` 1px border + `CornerRadius="4"` + `FontSize="11"`):
       - `↵` 打开
       - `Ctrl+O` 操作
       - `Alt+P` 预览
       - `Ctrl+F` 完整窗
     - Keep it compact (`Margin="10,6,10,4"`), subtle opacity (`0.88`), top hairline divider `BorderBrush="{DynamicResource SeparatorBrush}" BorderThickness="0,1,0,0"`, auto-collapsing secondary hints gracefully if width is narrow.
3. **`App/Resources/DataTemplates.xaml` (`SearchResultTemplate`)**:
   - **Section Headers (`IsSearchSectionHeader`)**: Change from loud `FontSize="14"` `AccentBlue` to understated `FontSize="11.5"` `FontWeight="SemiBold"` `SecondaryForegroundBrush` (`Margin="2,4,0,2"`).
   - **Type Tag (`EXE` / `应用` / `快捷方式`)**: Wrap in a restrained neutral pill (`Border CornerRadius="4" Padding="5,1" Background="{DynamicResource BadgeBackground}" BorderBrush="{DynamicResource BadgeBorderBrush}" BorderThickness="1"`), `FontSize="10.5"` `BadgeText`, hidden when collapsed (no bright colors, zero visual clutter).
   - **Keep native system file/app icons bare & crisp** (do NOT wrap result list icons in colored squares).
4. **`App/Resources/Styles/Controls/ListBox.xaml` (`ResultItemStyle`)**:
   - Keep `AccentBar` sleek and restrained (`Width="2.5"`, `Margin="8,9,0,9"`), subtle `SelectionOverlay` with `CornerRadius="{StaticResource CornerRadiusControl}"` (`Margin="4,1.5,4,1.5"`), clean padding `12,0,10,0`.
5. **`App/Resources/DataTemplates/ShortcutHintBadge.xaml`**:
   - Give the keycap badge a crisp, restrained Apple/Ant keycap look: `BorderBrush="{DynamicResource BadgeBorderBrush}"` (`Opacity="0.8"` on overlay border), `Padding="6,2,6,2"`, `CornerRadius="4"`.

### 4.2 `QuickSearchLaunchPanel.xaml`
1. **Unclutter Icon Tiles**:
   - Move the shortcut keycap badge (`ShortcutHint`) from `HorizontalAlignment="Center" VerticalAlignment="Bottom"` (which overlaps the bottom of the app icon!) to `HorizontalAlignment="Right" VerticalAlignment="Top"` inside the tile (`Margin="0,4,5,0"`), styled as a tiny subtle keycap (`FontSize="10"`, `Padding="4,1"`, `BadgeBackground` + `BadgeBorderBrush` 1px).
   - Refine tile label typography: `FontSize="12.5"` (instead of oversized `14px` that collides with neighboring tiles), `Margin="0,6,0,0"`, `Height="24"`.
   - Keep hover/selection clean with `CornerRadius="8"` and subtle border on selection (`ItemSelected` + `1px` soft border).
2. **Segmented Control for Source Tabs**:
   - Wrap `LaunchSourceTabs` in a restrained Ant Design / Apple macOS **Segmented Control** pill track (`Background="{DynamicResource BadgeBackground}"`, `CornerRadius="8"`, `Padding="3"`).
   - Selected source button gets elevated `Background="{DynamicResource CardBackground}"`, `Foreground="{DynamicResource TextPrimary}"` (or `AccentBlue`), `FontWeight="SemiBold"`, `CornerRadius="6"`. Unselected buttons stay transparent with muted `TextSecondary`.

### 4.3 `SearchWindow` (Full Search Window) & `SearchSidebarControl`
1. **`App/Views/SearchWindow/SearchWindow.xaml` — Unified Single-Row Top Header**:
   - Collapse the legacy 2-row header (36px title row + separate search row) into a **clean, Apple-style unified single-row top bar** (`Height="52"`):
     - Left (`Column 0`, Auto): subtle brand mark / title (`Search_Title`, `FontSize="13"`, `FontWeight="SemiBold"`, `Margin="14,0,12,0"`).
     - Center (`Column 1`, `*`): integrated `SearchFieldChrome` (`Height="34"`, `MaxWidth="640"`, `HorizontalAlignment="Stretch"`, `Margin="0,8,12,8"`), preserving `x:Name="SearchBox"` and all bindings!
     - Right (`Column 2`, Auto): filter controls (`BtnClearFilters`, `BtnToggleFilters`, back-to-quick-search) + subtle 1px vertical divider + window controls (`Min / Max / Close`), vertically centered!
   - Keep `HeaderDragArea` (`MouseLeftButtonDown="Header_MouseLeftButtonDown"`) on the outer grid so dragging the empty header still works seamlessly.
   - Keep `CornerRadiusWindowTop` / `CornerRadiusWindowBottom` intact.
2. **`App/Resources/Styles/Windows/SearchWindow.xaml` & `App/Views/Controls/SearchSidebarControl.xaml`**:
   - Fix `SidebarFilterItemStyle`: checked state MUST use `SidebarSelected` (not `SidebarHover`!), with tighter Apple/Ant row padding `Padding="12,7"` (`Margin="8,1.5,8,1.5"`).
   - In `SearchSidebarControl.xaml`:
     - Replace heavy `Fill="{DynamicResource ControlBorderBrush}"` divider with subtle `Fill="{DynamicResource SeparatorBrush}"` (`Margin="16,10,16,8"`).
     - Change group header `Header` from `FontSize="14" FontWeight="Bold"` to restrained `FontSize="12" FontWeight="SemiBold"` `SecondaryForegroundBrush` (`Margin="18,4,14,4"`).
     - Change item `DisplayName` from `FontSize="14"` to `FontSize="13"` for crisp hierarchy and better fit in the fixed sidebar width.
     - Style `CountText` cleanly (`FontSize="11"`, muted right-aligned tabular readout).

### 4.4 `QuickPanel` (`App/Views/QuickPanel/`)
1. **`QuickPanelWindow.xaml`**:
   - Refine top drag pill: `Height="3"`, `MaxWidth="32"`, `CornerRadius="1.5"`, `Background="{DynamicResource SeparatorBrush}"` (subtle instead of thick dark bar).
   - Tighten top chrome margins (`Margin="12,12,12,4"`), give `StickyGroupHeader` subtle `Background="{DynamicResource HeaderBg}"` + `SeparatorBrush` bottom hairline so sticky headers don't bleed transparently over scrolling tiles!
2. **`QuickPanelChromeResources.xaml` & `QuickPanelGroupResources.xaml` & `QuickPanelTabStrip.xaml` & `QuickPanelSearchBox.xaml`**:
   - Align control corner radii to `CornerRadiusControl` (`6px`), replace harsh `ControlBorderBrush` dividers with `SeparatorBrush`, refine group header typography (`FontSize="12"`, `FontWeight="SemiBold"`, muted secondary) and hover/selected tile surfaces to match the Apple × Ant Design neutral palette.

---

## 5. Verification Gates
1. `dotnet build` of `Lertaro.sln` (or `App/App.csproj` + `Plugins/CoreExtensions`) succeeds with **0 errors**.
2. Existing theme contract tests and App/UI unit tests (`dotnet test`) pass with **0 regressions**.
3. `git diff --stat` confirms only intended UI/theme/spec files were modified and no business logic or unrelated files were disturbed.
