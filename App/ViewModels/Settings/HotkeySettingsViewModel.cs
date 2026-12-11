using System.Windows.Input;
using Lertaro.App.Helpers;
using Lertaro.App.Services;
using Lertaro.App.Services.Favorites;
using Lertaro.App.Services.Notifications;
using Lertaro.Core;
using Lertaro.PluginSdk.Abstractions;
namespace Lertaro.App.ViewModels.Settings;

public class HotkeySettingsViewModel : ViewModelBase
{
    private readonly System.ComponentModel.PropertyChangedEventHandler _translationHandler;
    private readonly System.ComponentModel.PropertyChangedEventHandler _settingsPropertyHandler;

    private readonly UserSettings _userSettings;
    private readonly Func<uint, uint, bool> _combinationTaken;

    public HotkeySettingsViewModel(UserSettings userSettings, BlacklistSettingsViewModel blacklist, Func<uint, uint, bool>? combinationTaken = null)
    {
        _userSettings = userSettings;
        Blacklist = blacklist;
        _combinationTaken = combinationTaken ?? HotkeyConflictProbe.IsTaken;
        var hotkeys = _userSettings.Hotkeys;

        // Initialize local bindings from user settings
        _toggleHotkeyValue = hotkeys.ToggleWindowHotkey;
        _allowHotkeysInFullscreen = hotkeys.AllowHotkeysInFullscreen;
        _openFullWindowByDefault = hotkeys.OpenFullWindowByDefault;
        _quickSwitchHotkeyValue = hotkeys.QuickSwitchHotkey;

        _quickNavTriggerOnDoubleClick = hotkeys.QuickNavTriggerOnDoubleClick;
        _quickNavTriggerOnMiddleClick = hotkeys.QuickNavTriggerOnMiddleClick;

        _selectJumpModifier = hotkeys.SelectJumpModifier;
        _nextItemHotkey = hotkeys.NextItemHotkey;
        _previousItemHotkey = hotkeys.PreviousItemHotkey;
        _actionsMenuHotkey = hotkeys.ActionsMenuHotkey;
        _completeFromSelectionHotkey = hotkeys.CompleteFromSelectionHotkey;
        _quickLookHotkey = hotkeys.QuickLookHotkey;
        _keywordHistoryPreviousHotkey = hotkeys.KeywordHistoryPreviousHotkey;
        _keywordHistoryNextHotkey = hotkeys.KeywordHistoryNextHotkey;
        _keywordHistoryDeleteHotkey = hotkeys.KeywordHistoryDeleteHotkey;
        _openFullWindowHotkey = hotkeys.OpenFullWindowHotkey;
        _localSendSendWindowHotkey = hotkeys.LocalSendSendWindowHotkey;
        _stayOpenHotkey = hotkeys.StayOpenHotkey;
        _quickPanelHotkey = hotkeys.QuickPanelHotkey;
        _quickPanelAlternateHotkey = hotkeys.QuickPanelAlternateHotkey;
        _quickPanelMouseRightHold = hotkeys.QuickPanelMouseRightHold;
        _quickPanelMouseCircle = hotkeys.QuickPanelMouseCircle;
        _quickPanelRightHoldMilliseconds = Math.Clamp(hotkeys.QuickPanelRightHoldMilliseconds, 300, 2000);
        _quickPanelMouseAllowDesktop = hotkeys.QuickPanelMouseAllowDesktop;
        MouseWakeWhitelist = new ProcessBlacklistEditorViewModel(hotkeys.QuickPanelMouseAllowedProcesses ?? []);

        _quickNavigationHotkey = hotkeys.QuickNavigationHotkey;
        _clipboardPanelHotkey = hotkeys.ClipboardPanelHotkey;
        _clipboardQuickPasteSlots = hotkeys.ClipboardQuickPasteSlots;
        _quickSwitchBarEnabled = hotkeys.QuickSwitchBarEnabled;
        PluginActionGroups = HotkeyPluginActionGroupBuilder.Build(hotkeys.PluginActionHotkeys);
        QuickPanelWake = new QuickPanelWakeSettingsViewModel(this, userSettings, _combinationTaken);

        foreach (var item in PluginActionGroups.SelectMany(group => group.Items))
            item.PropertyChanged += PluginActionItemChanged;
        QuickPanelWake.BindingsChanged += RefreshConfiguredHotkeyConflictWarnings;
        _settingsPropertyHandler = (_, e) =>
        {
            if (e.PropertyName == null || HostHotkeyProperties.Contains(e.PropertyName)
                || e.PropertyName == nameof(SelectJumpModifier))
                RefreshConfiguredHotkeyConflictWarnings();
        };
        PropertyChanged += _settingsPropertyHandler;

        // Plugin action DisplayName/plugin Name are read live off the action/plugin objects, so they
        // need an explicit refresh on a runtime language switch (nothing else re-raises them).
        _translationHandler = (s, e) =>
        {
            foreach (var group in PluginActionGroups)
            {
                group.RefreshPluginName();
                foreach (var item in group.Items) item.RefreshDisplayName();
            }
            RefreshConfiguredHotkeyConflictWarnings();
        };
        TranslationManager.Instance.PropertyChanged += _translationHandler;
        RefreshConfiguredHotkeyConflictWarnings();

    }

    // Tab navigation
    private string _selectedTab = "Global";
    public string SelectedTab
    {
        get => _selectedTab;
        set => SetProperty(ref _selectedTab, value);
    }

    private ICommand? _selectTabCommand;
    public ICommand SelectTabCommand => _selectTabCommand ??= new RelayCommand<string>(tab => SelectedTab = tab);

    // Process blacklist, nested here as a third tab (Global/PluginActions/Blacklist share this page now).
    public BlacklistSettingsViewModel Blacklist { get; }

    public List<PluginActionGroupViewModel> PluginActionGroups { get; }

    private void PluginActionItemChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PluginActionHotkeyItemViewModel.HotkeyValue))
            RefreshConfiguredHotkeyConflictWarnings();
    }

    internal static readonly string[] HostHotkeyProperties =
    [
        nameof(ToggleHotkeyValue), nameof(QuickSwitchComboHotkey), nameof(QuickNavigationHotkey),
        nameof(ClipboardPanelHotkey),
        nameof(NextItemHotkey), nameof(PreviousItemHotkey), nameof(ActionsMenuHotkey),
        nameof(CompleteFromSelectionHotkey), nameof(QuickLookHotkey), nameof(KeywordHistoryPreviousHotkey),
        nameof(KeywordHistoryNextHotkey), nameof(KeywordHistoryDeleteHotkey), nameof(OpenFullWindowHotkey),
        nameof(LocalSendSendWindowHotkey), nameof(StayOpenHotkey)
    ];

    private (string Property, string Value, string LabelKey)[] GetHostHotkeyValues() =>
    [
        (nameof(ToggleHotkeyValue), ToggleHotkeyValue, "Hotkeys_ToggleLabel"),
        (nameof(QuickSwitchComboHotkey), QuickSwitchComboHotkey, "Hotkeys_QuickSwitchLabel"),
        (nameof(QuickNavigationHotkey), QuickNavigationHotkey, "Hotkeys_QuickNavHotkey"),
        (nameof(ClipboardPanelHotkey), ClipboardPanelHotkey, "Hotkeys_ClipboardPanelHotkey"),
        (nameof(NextItemHotkey), NextItemHotkey, "Hotkeys_SelectNextItem"),
        (nameof(PreviousItemHotkey), PreviousItemHotkey, "Hotkeys_SelectPreviousItem"),
        (nameof(ActionsMenuHotkey), ActionsMenuHotkey, "Hotkeys_SelectActions"),
        (nameof(CompleteFromSelectionHotkey), CompleteFromSelectionHotkey, "Hotkeys_SelectComplete"),
        (nameof(QuickLookHotkey), QuickLookHotkey, "Hotkeys_SelectQuickLook"),
        (nameof(KeywordHistoryPreviousHotkey), KeywordHistoryPreviousHotkey, "Hotkeys_KeywordHistoryPrevious"),
        (nameof(KeywordHistoryNextHotkey), KeywordHistoryNextHotkey, "Hotkeys_KeywordHistoryNext"),
        (nameof(KeywordHistoryDeleteHotkey), KeywordHistoryDeleteHotkey, "Hotkeys_KeywordHistoryDelete"),
        (nameof(OpenFullWindowHotkey), OpenFullWindowHotkey, "Hotkeys_OpenFullWindow"),
        (nameof(LocalSendSendWindowHotkey), LocalSendSendWindowHotkey, "Hotkeys_LocalSendSendWindow"),
        (nameof(StayOpenHotkey), StayOpenHotkey, "Hotkeys_StayOpen"),
    ];

    private string GetHostHotkeyConflictWarning(string propertyName)
    {
        var host = GetHostHotkeyValues();
        var current = host.First(hotkey => hotkey.Property == propertyName).Value;
        if (string.IsNullOrWhiteSpace(current)) return string.Empty;

        return DescribeConflict(current, HostConflictCandidates(host.Where(hotkey => hotkey.Property != propertyName))
            .Concat(PluginActionGroups.SelectMany(group => group.Items).Select(item => (item.HotkeyValue, item.DisplayName)))) ?? string.Empty;
    }

    private IEnumerable<(string Value, string Label)> HostConflictCandidates(
        IEnumerable<(string Property, string Value, string LabelKey)> host, bool includeWake = true)
    {
        var tr = TranslationManager.Instance;
        foreach (var hotkey in host) yield return (hotkey.Value, tr[hotkey.LabelKey]);
        foreach (var favorite in _userSettings.Favorites)
            yield return (favorite.Hotkey, string.IsNullOrWhiteSpace(favorite.Name) ? favorite.Path : favorite.Name);
        if (includeWake)
            foreach (var row in QuickPanelWake.Rows.Where(row => row.Enabled && row.IsKeyboard))
                yield return (row.Key, tr["Hotkeys_QuickPanel"]);
        if (!string.IsNullOrWhiteSpace(SelectJumpModifier))
            for (var number = 1; number <= 9; number++)
            {
                yield return ($"{SelectJumpModifier}+D{number}", tr["Hotkeys_SelectJumpItem"]);
                yield return ($"{SelectJumpModifier}+NumPad{number}", tr["Hotkeys_SelectJumpItem"]);
            }
        foreach (var value in FavoriteHotkeyConflicts.DynamicPluginHotkeys(_userSettings))
            yield return (value, HotkeyStringFormat.ToDisplayText(value));
    }

    internal string? GetWakeConflictWarning(string value) => DescribeConflict(value,
        HostConflictCandidates(GetHostHotkeyValues(), includeWake: false)
            .Concat(PluginActionGroups.SelectMany(group => group.Items).Select(item => (item.HotkeyValue, item.DisplayName)))
            .Concat(_userSettings.Hotkeys.PluginActionHotkeys.Values.SelectMany(actions => actions.Values)
                .Select(key => (key, HotkeyStringFormat.ToDisplayText(key)))));

    private static string? DescribeConflict(string value, IEnumerable<(string Value, string Label)> candidates)
    {
        foreach (var candidate in candidates)
            if (QuickPanelWakeBindings.SameKey(value, candidate.Value))
            {
                var format = TranslationManager.Instance.TryGet("Hotkey_ConflictWith", out var translated)
                    ? translated : "Conflicts with \"{0}\"";
                return string.Format(format, candidate.Label);
            }
        return null;
    }

    private void RefreshConfiguredHotkeyConflictWarnings()
    {
        var items = PluginActionGroups.SelectMany(group => group.Items).ToArray();
        var host = HostConflictCandidates(GetHostHotkeyValues()).ToArray();
        foreach (var item in items)
            item.SetConflictWarning(DescribeConflict(item.HotkeyValue, items.Where(other => !ReferenceEquals(item, other))
                .Select(other => (other.HotkeyValue, other.DisplayName)).Concat(host)) ?? string.Empty);

        foreach (var property in HostHotkeyProperties)
            OnPropertyChanged($"{property}ConflictWarning");
    }

    internal static bool HasConfiguredHotkeyConflict(string hotkey, IEnumerable<string> otherHotkeys) =>
        otherHotkeys.Any(other => QuickPanelWakeBindings.SameKey(hotkey, other));

    // Quick Navigation properties
    private bool _quickNavTriggerOnDoubleClick;
    public bool QuickNavTriggerOnDoubleClick
    {
        get => _quickNavTriggerOnDoubleClick;
        set => SetProperty(ref _quickNavTriggerOnDoubleClick, value);
    }

    private bool _quickNavTriggerOnMiddleClick;
    public bool QuickNavTriggerOnMiddleClick
    {
        get => _quickNavTriggerOnMiddleClick;
        set => SetProperty(ref _quickNavTriggerOnMiddleClick, value);
    }

    // Toggle Window hotkey: a single recorder value stored verbatim in the flat format described by
    // HotkeyStringFormat. A bare modifier (e.g. "Ctrl") means "double-tap this modifier"; a full combo
    // (e.g. "Alt+Space") means a literal key combination.
    private string _toggleHotkeyValue;
    public string ToggleHotkeyValue
    {
        get => _toggleHotkeyValue;
        set
        {
            if (SetProperty(ref _toggleHotkeyValue, value))
                OnPropertyChanged(nameof(IsToggleModifierClick));
        }
    }
    public string ToggleHotkeyValueConflictWarning => GetHostHotkeyConflictWarning(nameof(ToggleHotkeyValue));

    // Whether the toggle hotkey is currently a bare modifier (double-tap mode) -- drives the
    // "(Double Tap)" hint shown next to the recorder.
    public bool IsToggleModifierClick => HotkeyStringFormat.IsBareModifier(_toggleHotkeyValue, out _);

    // Opts every global hotkey (this one, Quick Switch, inline search) out of the automatic
    // fullscreen-app exemption -- see KeyboardHookService's shouldDisableAllHooks gate.
    private bool _allowHotkeysInFullscreen;
    public bool AllowHotkeysInFullscreen
    {
        get => _allowHotkeysInFullscreen;
        set => SetProperty(ref _allowHotkeysInFullscreen, value);
    }

    // When true, the toggle hotkey opens the full SearchWindow instead of the QuickSearchWindow.
    private bool _openFullWindowByDefault;
    public bool OpenFullWindowByDefault
    {
        get => _openFullWindowByDefault;
        set => SetProperty(ref _openFullWindowByDefault, value);
    }

    // Quick Switch: same flat format, bound directly to the recorder (combo-only in the current UI).
    private string _quickSwitchHotkeyValue;
    public string QuickSwitchComboHotkey
    {
        get => _quickSwitchHotkeyValue;
        set => SetProperty(ref _quickSwitchHotkeyValue, value);
    }
    public string QuickSwitchComboHotkeyConflictWarning => GetHostHotkeyConflictWarning(nameof(QuickSwitchComboHotkey));

    // Function key shortcuts, each stored directly in HotkeyRecorderControl's own combo format
    private string _selectJumpModifier;
    public string SelectJumpModifier
    {
        get => _selectJumpModifier;
        set => SetProperty(ref _selectJumpModifier, value);
    }

    private string _nextItemHotkey;
    public string NextItemHotkey
    {
        get => _nextItemHotkey;
        set => SetProperty(ref _nextItemHotkey, value);
    }
    public string NextItemHotkeyConflictWarning => GetHostHotkeyConflictWarning(nameof(NextItemHotkey));

    private string _previousItemHotkey;
    public string PreviousItemHotkey
    {
        get => _previousItemHotkey;
        set => SetProperty(ref _previousItemHotkey, value);
    }
    public string PreviousItemHotkeyConflictWarning => GetHostHotkeyConflictWarning(nameof(PreviousItemHotkey));

    private string _actionsMenuHotkey;
    public string ActionsMenuHotkey
    {
        get => _actionsMenuHotkey;
        set => SetProperty(ref _actionsMenuHotkey, value);
    }
    public string ActionsMenuHotkeyConflictWarning => GetHostHotkeyConflictWarning(nameof(ActionsMenuHotkey));

    private string _completeFromSelectionHotkey;
    public string CompleteFromSelectionHotkey
    {
        get => _completeFromSelectionHotkey;
        set => SetProperty(ref _completeFromSelectionHotkey, value);
    }
    public string CompleteFromSelectionHotkeyConflictWarning => GetHostHotkeyConflictWarning(nameof(CompleteFromSelectionHotkey));

    private string _quickLookHotkey;
    public string QuickLookHotkey
    {
        get => _quickLookHotkey;
        set => SetProperty(ref _quickLookHotkey, value);
    }
    public string QuickLookHotkeyConflictWarning => GetHostHotkeyConflictWarning(nameof(QuickLookHotkey));

    private string _keywordHistoryPreviousHotkey;
    public string KeywordHistoryPreviousHotkey
    {
        get => _keywordHistoryPreviousHotkey;
        set => SetProperty(ref _keywordHistoryPreviousHotkey, value);
    }
    public string KeywordHistoryPreviousHotkeyConflictWarning => GetHostHotkeyConflictWarning(nameof(KeywordHistoryPreviousHotkey));

    private string _keywordHistoryNextHotkey;
    public string KeywordHistoryNextHotkey
    {
        get => _keywordHistoryNextHotkey;
        set => SetProperty(ref _keywordHistoryNextHotkey, value);
    }
    public string KeywordHistoryNextHotkeyConflictWarning => GetHostHotkeyConflictWarning(nameof(KeywordHistoryNextHotkey));

    private string _keywordHistoryDeleteHotkey;
    public string KeywordHistoryDeleteHotkey
    {
        get => _keywordHistoryDeleteHotkey;
        set => SetProperty(ref _keywordHistoryDeleteHotkey, value);
    }
    public string KeywordHistoryDeleteHotkeyConflictWarning => GetHostHotkeyConflictWarning(nameof(KeywordHistoryDeleteHotkey));

    private string _openFullWindowHotkey;
    public string OpenFullWindowHotkey
    {
        get => _openFullWindowHotkey;
        set => SetProperty(ref _openFullWindowHotkey, value);
    }
    public string OpenFullWindowHotkeyConflictWarning => GetHostHotkeyConflictWarning(nameof(OpenFullWindowHotkey));

    private string _quickPanelHotkey;

    /// <summary>Global, detected by the hook service rather than by a focused window.</summary>
    public string QuickPanelHotkey
    {
        get => _quickPanelHotkey;
        set => SetProperty(ref _quickPanelHotkey, value);
    }

    public ProcessBlacklistEditorViewModel MouseWakeWhitelist { get; }
    public QuickPanelWakeSettingsViewModel QuickPanelWake { get; }
    private bool _mouseWakeExtraProgramsExpanded;
    public bool MouseWakeExtraProgramsExpanded { get => _mouseWakeExtraProgramsExpanded; set => SetProperty(ref _mouseWakeExtraProgramsExpanded, value); }
    private string _quickPanelAlternateHotkey;
    public string QuickPanelAlternateHotkey { get => _quickPanelAlternateHotkey; set => SetProperty(ref _quickPanelAlternateHotkey, value); }
    private bool _quickPanelMouseRightHold;
    public bool QuickPanelMouseRightHold { get => _quickPanelMouseRightHold; set => SetProperty(ref _quickPanelMouseRightHold, value); }
    private bool _quickPanelMouseCircle;
    public bool QuickPanelMouseCircle { get => _quickPanelMouseCircle; set => SetProperty(ref _quickPanelMouseCircle, value); }
    private int _quickPanelRightHoldMilliseconds;
    public int QuickPanelRightHoldMilliseconds { get => _quickPanelRightHoldMilliseconds; set => SetProperty(ref _quickPanelRightHoldMilliseconds, Math.Clamp(value, 300, 2000)); }
    private bool _quickPanelMouseAllowDesktop;
    public bool QuickPanelMouseAllowDesktop { get => _quickPanelMouseAllowDesktop; set => SetProperty(ref _quickPanelMouseAllowDesktop, value); }

    private string _quickNavigationHotkey;
    public string QuickNavigationHotkey
    {
        get => _quickNavigationHotkey;
        set => SetProperty(ref _quickNavigationHotkey, value);
    }
    public string QuickNavigationHotkeyConflictWarning => GetHostHotkeyConflictWarning(nameof(QuickNavigationHotkey));

    private string _clipboardPanelHotkey;
    public string ClipboardPanelHotkey
    {
        get => _clipboardPanelHotkey;
        set => SetProperty(ref _clipboardPanelHotkey, value);
    }

    private bool _clipboardQuickPasteSlots;
    public bool ClipboardQuickPasteSlots { get => _clipboardQuickPasteSlots; set => SetProperty(ref _clipboardQuickPasteSlots, value); }

    private bool _quickSwitchBarEnabled;
    public bool QuickSwitchBarEnabled { get => _quickSwitchBarEnabled; set => SetProperty(ref _quickSwitchBarEnabled, value); }
    public string ClipboardPanelHotkeyConflictWarning => GetHostHotkeyConflictWarning(nameof(ClipboardPanelHotkey));

    private string _stayOpenHotkey;
    public string StayOpenHotkey
    {
        get => _stayOpenHotkey;
        set => SetProperty(ref _stayOpenHotkey, value);
    }
    public string StayOpenHotkeyConflictWarning => GetHostHotkeyConflictWarning(nameof(StayOpenHotkey));

    private string _localSendSendWindowHotkey;
    public string LocalSendSendWindowHotkey
    {
        get => _localSendSendWindowHotkey;
        set => SetProperty(ref _localSendSendWindowHotkey, value);
    }
    public string LocalSendSendWindowHotkeyConflictWarning => GetHostHotkeyConflictWarning(nameof(LocalSendSendWindowHotkey));

    public void Apply()
    {
        var hotkeys = _userSettings.Hotkeys;
        QuickPanelWake.StopTest();
        var useBindings = QuickPanelWake.IsDirty || hotkeys.QuickPanelWakeBindings != null;
        if (useBindings && !QuickPanelWake.Validate(probeSystem: true))
            throw new InvalidOperationException(QuickPanelWake.Error);

        // The four global combinations are probed before anything is written. One the OS refuses is
        // owned by the system or another program, and saving it would ship a hotkey that only sometimes
        // fires: the low-level hook sees the key first, but on every path where it stands down -- a
        // blacklisted foreground, a fullscreen app, a text input that wants the key -- the keystroke
        // goes to whoever registered the combination. Those go back to their defaults here and the user
        // is told below, the way the favorites page reports the registration failures of its own rows.
        var taken = ProbeGlobalCombinations();

        hotkeys.ToggleWindowHotkey = ToggleHotkeyValue;
        hotkeys.AllowHotkeysInFullscreen = AllowHotkeysInFullscreen;
        hotkeys.OpenFullWindowByDefault = OpenFullWindowByDefault;
        hotkeys.QuickSwitchHotkey = QuickSwitchComboHotkey;

        hotkeys.QuickNavTriggerOnDoubleClick = QuickNavTriggerOnDoubleClick;
        hotkeys.QuickNavTriggerOnMiddleClick = QuickNavTriggerOnMiddleClick;

        hotkeys.SelectJumpModifier = SelectJumpModifier;
        hotkeys.NextItemHotkey = NextItemHotkey;
        hotkeys.PreviousItemHotkey = PreviousItemHotkey;
        hotkeys.ActionsMenuHotkey = ActionsMenuHotkey;
        hotkeys.CompleteFromSelectionHotkey = CompleteFromSelectionHotkey;
        hotkeys.QuickLookHotkey = QuickLookHotkey;
        hotkeys.KeywordHistoryPreviousHotkey = KeywordHistoryPreviousHotkey;
        hotkeys.KeywordHistoryNextHotkey = KeywordHistoryNextHotkey;
        hotkeys.KeywordHistoryDeleteHotkey = KeywordHistoryDeleteHotkey;
        hotkeys.OpenFullWindowHotkey = OpenFullWindowHotkey;
        hotkeys.LocalSendSendWindowHotkey = LocalSendSendWindowHotkey;
        hotkeys.StayOpenHotkey = StayOpenHotkey;
        hotkeys.QuickPanelHotkey = QuickPanelHotkey;
        hotkeys.QuickPanelAlternateHotkey = QuickPanelAlternateHotkey;
        hotkeys.QuickPanelMouseRightHold = QuickPanelMouseRightHold;
        hotkeys.QuickPanelMouseCircle = QuickPanelMouseCircle;
        hotkeys.QuickPanelRightHoldMilliseconds = QuickPanelRightHoldMilliseconds;
        hotkeys.QuickPanelMouseAllowDesktop = QuickPanelMouseAllowDesktop;
        hotkeys.ClipboardQuickPasteSlots = ClipboardQuickPasteSlots;
        hotkeys.QuickSwitchBarEnabled = QuickSwitchBarEnabled;
        hotkeys.QuickPanelMouseAllowedProcesses = MouseWakeWhitelist.ToSettingsList();
        hotkeys.QuickPanelWakeBindings = useBindings ? QuickPanelWake.Export()
            : QuickPanelWakeBindings.Get(hotkeys).Select(b => b.Copy()).ToList();
        if (useBindings)
        {
            var keys = hotkeys.QuickPanelWakeBindings.Where(b => b.Enabled && b.Kind == QuickPanelWakeKind.Keyboard).ToList();
            hotkeys.QuickPanelHotkey = keys.FirstOrDefault()?.Key ?? "";
            hotkeys.QuickPanelAlternateHotkey = keys.Skip(1).FirstOrDefault()?.Key ?? "";
            var hold = hotkeys.QuickPanelWakeBindings.FirstOrDefault(b => b.Enabled && b.Kind == QuickPanelWakeKind.Hold && b.Button == QuickPanelWakeButton.Right);
            hotkeys.QuickPanelMouseRightHold = hold != null;
            hotkeys.QuickPanelRightHoldMilliseconds = hold?.HoldMilliseconds ?? 600;
            hotkeys.QuickPanelMouseCircle = hotkeys.QuickPanelWakeBindings.Any(b => b.Enabled && b.Kind == QuickPanelWakeKind.Circle);
        }

        hotkeys.QuickNavigationHotkey = QuickNavigationHotkey;
        hotkeys.ClipboardPanelHotkey = ClipboardPanelHotkey;

        var pluginActionHotkeys = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in PluginActionGroups)
        {
            foreach (var item in group.Items)
            {
                if (item.HotkeyValue == item.DefaultHotkey) continue; // matches the built-in default -- no override needed
                if (!pluginActionHotkeys.TryGetValue(item.PluginId, out var pluginOverrides))
                {
                    pluginOverrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    pluginActionHotkeys[item.PluginId] = pluginOverrides;
                }
                pluginOverrides[item.ActionId] = item.HotkeyValue;
            }
        }
        hotkeys.PluginActionHotkeys = pluginActionHotkeys;

        // The settings owner saves every page first, then tells the Hook to reload the persisted file.

        if (taken.Count > 0)
        {
            // Shown after the save, so the card reports what was done rather than what is about to be.
            NotificationService.Show(new NotificationRequest
            {
                Id = "settings-global-hotkey-taken",
                Title = TranslationManager.Instance["Settings_HotkeyTakenTitle"],
                Message = string.Format(
                    TranslationManager.Instance["Settings_HotkeyTakenBody"],
                    string.Join(", ", taken)),
                Level = NotificationLevel.Error,
            }, typeof(HotkeySettingsViewModel).Assembly);
        }
    }

    /// <summary>
    /// Probes the four hook-processed global hotkeys, resetting each one the OS refuses to its default
    /// -- on these very properties, which the assignments in <see cref="Apply"/> then save -- and
    /// returning the display text of the refused combinations.
    /// </summary>
    /// <remarks>
    /// A bare modifier or explicit double-tap gesture registers nothing with the OS, so it cannot be
    /// taken; an unparsable value is left alone, for the same reason the recorder would not have
    /// produced one.
    /// </remarks>
    internal List<string> ProbeGlobalCombinations()
    {
        var defaults = new HotkeyPageSettings();
        var taken = new List<string>();

        ToggleHotkeyValue = ProbeGlobalCombination(ToggleHotkeyValue, defaults.ToggleWindowHotkey, taken);
        QuickSwitchComboHotkey = ProbeGlobalCombination(QuickSwitchComboHotkey, defaults.QuickSwitchHotkey, taken);
        if (!QuickPanelWake.IsDirty && _userSettings.Hotkeys.QuickPanelWakeBindings == null)
        {
            QuickPanelHotkey = ProbeGlobalCombination(QuickPanelHotkey, defaults.QuickPanelHotkey, taken);
            QuickPanelAlternateHotkey = ProbeGlobalCombination(QuickPanelAlternateHotkey, defaults.QuickPanelAlternateHotkey, taken);
        }
        QuickNavigationHotkey = ProbeGlobalCombination(QuickNavigationHotkey, defaults.QuickNavigationHotkey, taken);
        ClipboardPanelHotkey = ProbeGlobalCombination(ClipboardPanelHotkey, defaults.ClipboardPanelHotkey, taken);
        return taken;
    }

    private string ProbeGlobalCombination(string value, string defaultValue, List<string> taken)
    {
        if (string.IsNullOrWhiteSpace(value)
            || HotkeyStringFormat.IsBareModifier(value, out _)
            || HotkeyStringFormat.IsDoubleTap(value, out _))
            return value;

        // The favorites' own builder: the recorder's flat format is shared with them, and this one
        // refuses -- rather than mis-maps -- anything a registration could not fire on (F12, a name
        // with no virtual key behind it).
        if (!FavoriteHotkeyFormat.TryBuild(value, out var virtualKey, out var modifiers))
            return value;

        if (!_combinationTaken(modifiers, virtualKey))
            return value;

        taken.Add(HotkeyStringFormat.ToDisplayText(value));
        return defaultValue;
    }

    public void Cleanup()
    {
        QuickPanelWake.Dispose();
        QuickPanelWake.BindingsChanged -= RefreshConfiguredHotkeyConflictWarnings;
        PropertyChanged -= _settingsPropertyHandler;
        foreach (var item in PluginActionGroups.SelectMany(group => group.Items))
            item.PropertyChanged -= PluginActionItemChanged;
        TranslationManager.Instance.PropertyChanged -= _translationHandler;
    }
}
