using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;

using Lertaro.App.Helpers;
using Lertaro.App.Services;
namespace Lertaro.App.ViewModels.Settings;

/// <summary>
/// One editable list of process names: type-and-add, a row per entry, and the bulk text box for
/// pasting or exporting the lot. Extracted from <see cref="BlacklistSettingsViewModel"/> when the quick
/// panel's own list appeared beside the global one -- there is nothing about any of this that is
/// specific to which list is being edited, and the second one had no business being a bare text box
/// just because building the same thing twice was tedious.
/// </summary>
public class ProcessBlacklistEditorViewModel : ViewModelBase
{
    private readonly ProcessBlacklistEditorViewModel? _inherited;

    public ProcessBlacklistEditorViewModel(IEnumerable<string> initial, ProcessBlacklistEditorViewModel? inherited = null)
    {
        foreach (var value in initial.Where(x => !string.IsNullOrWhiteSpace(x)))
            AddUnique(value);
        RefreshBulkText();
        _inherited = inherited;
        if (_inherited != null) _inherited.Items.CollectionChanged += (_, _) => SyncRunningStates();

        AddProcessCommand = new RelayCommand(AddProcess, () => !string.IsNullOrWhiteSpace(NewProcessName));
        ApplyTextCommand = new RelayCommand(ApplyBulkText);
        ExportTextCommand = new RelayCommand(RefreshBulkText);
        RemoveProcessCommand = new RelayCommand<BlacklistProcessItem>(RemoveProcess);
        EditProcessCommand = new RelayCommand<BlacklistProcessItem>(EditProcess);
        CancelEditCommand = new RelayCommand(CancelEdit);
        Items.CollectionChanged += (_, _) => SyncRunningStates();
        RefreshProcessesCommand = new RelayCommand(() => _ = RefreshProcessesAsync(), () => !IsLoadingProcesses);
        AddSelectedProcessesCommand = new RelayCommand(AddSelectedProcesses, () => SelectedRunningCount > 0);
        ClearProcessSelectionCommand = new RelayCommand(() => { foreach (var choice in _runningChoices) choice.IsSelected = false; }, () => SelectedRunningCount > 0);
    }

    public ObservableCollection<BlacklistProcessItem> Items { get; } = new();

    public ICommand AddProcessCommand { get; }
    public ICommand ApplyTextCommand { get; }
    public ICommand ExportTextCommand { get; }
    public ICommand RemoveProcessCommand { get; }
    public ICommand EditProcessCommand { get; }
    public ICommand CancelEditCommand { get; }
    private string? _editingOriginal;
    public bool IsEditing => _editingOriginal != null;
    private string _manualError = string.Empty;
    public string ManualError { get => _manualError; private set => SetProperty(ref _manualError, value); }
    private bool _bulkTextDirty;
    public ICommand RefreshProcessesCommand { get; }
    public ICommand AddSelectedProcessesCommand { get; }
    public ICommand ClearProcessSelectionCommand { get; }
    public ObservableCollection<RunningProcessChoice> RunningProcesses { get; } = new();
    private readonly List<RunningProcessChoice> _runningChoices = new();
    public int SelectedRunningCount => _runningChoices.Count(x => x.IsSelected);

    private bool _isProcessPickerOpen;
    public bool IsProcessPickerOpen
    {
        get => _isProcessPickerOpen;
        set
        {
            if (SetProperty(ref _isProcessPickerOpen, value) && value) _ = RefreshProcessesAsync();
        }
    }

    private string _processSearch = string.Empty;
    public string ProcessSearch
    {
        get => _processSearch;
        set { if (SetProperty(ref _processSearch, value)) FilterProcesses(); }
    }

    private bool _showAllProcesses;
    public bool ShowAllProcesses
    {
        get => _showAllProcesses;
        set { if (SetProperty(ref _showAllProcesses, value)) FilterProcesses(); }
    }

    private bool _isLoadingProcesses;
    public bool IsLoadingProcesses
    {
        get => _isLoadingProcesses;
        private set { if (SetProperty(ref _isLoadingProcesses, value)) CommandManager.InvalidateRequerySuggested(); }
    }

    private string _processLoadError = string.Empty;
    public string ProcessLoadError
    {
        get => _processLoadError;
        private set => SetProperty(ref _processLoadError, value);
    }

    private async Task RefreshProcessesAsync()
    {
        if (IsLoadingProcesses) return;
        IsLoadingProcesses = true;
        ProcessLoadError = string.Empty;
        try { SetRunningProcesses(await Task.Run(RunningProcessCatalog.Capture)); }
        catch (Exception ex)
        {
            Core.Logger.Log($"[ProcessBlacklist] Process enumeration failed: {ex.Message}", Core.LogLevel.Warn);
            ProcessLoadError = TranslationManager.Instance["Blacklist_ProcessLoadFailed"];
        }
        finally { IsLoadingProcesses = false; }
    }

    internal void SetRunningProcesses(IEnumerable<RunningProcessInfo> processes)
    {
        var selected = _runningChoices.Where(x => x.IsSelected).Select(x => x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _runningChoices.Clear();
        foreach (var process in RunningProcessCatalog.Normalize(processes))
        {
            var choice = new RunningProcessChoice(process) { IsSelected = selected.Contains(process.Name) };
            choice.PropertyChanged += (_, _) => OnPropertyChanged(nameof(SelectedRunningCount));
            _runningChoices.Add(choice);
        }
        SyncRunningStates();
        FilterProcesses();
        OnPropertyChanged(nameof(SelectedRunningCount));
        CommandManager.InvalidateRequerySuggested();
    }

    private void SyncRunningStates()
    {
        foreach (var choice in _runningChoices)
            choice.IsAdded = IsInherited(choice.Name) || Core.ProcessNameFilter.Matches(choice.Name, Items.Select(x => x.Value));
        OnPropertyChanged(nameof(SelectedRunningCount));
        CommandManager.InvalidateRequerySuggested();
    }

    private void FilterProcesses()
    {
        RunningProcesses.Clear();
        foreach (var choice in _runningChoices.Where(x => RunningProcessCatalog.Matches(x.Process, ProcessSearch, ShowAllProcesses)))
            RunningProcesses.Add(choice);
    }

    private void AddSelectedProcesses()
    {
        // Merge pending bulk edits first: adding from the picker must not silently discard them.
        ApplyBulkText();
        foreach (var choice in _runningChoices.Where(x => x.IsSelected))
        {
            if (!IsInherited(choice.Name)) AddUnique(choice.Name);
            choice.IsSelected = false;
        }
        RefreshBulkText();
    }

    private string _newProcessName = string.Empty;
    public string NewProcessName
    {
        get => _newProcessName;
        set
        {
            if (SetProperty(ref _newProcessName, value))
            {
                ManualError = string.Empty;
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    private string _bulkText = string.Empty;
    public string BulkText
    {
        get => _bulkText;
        set { if (SetProperty(ref _bulkText, value)) _bulkTextDirty = true; }
    }

    /// <summary>The list as it should be stored: trimmed, blanks and repeats dropped.</summary>
    public List<string> ToSettingsList()
    {
        ApplyBulkText();
        return Items.Select(x => x.Value.Trim())
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private void AddProcess()
    {
        ApplyBulkText();
        var normalized = NormalizeProcessName(NewProcessName);
        if (normalized.Length == 0) return;
        if (IsInherited(normalized))
        {
            ManualError = TranslationManager.Instance["Blacklist_InheritedDuplicate"];
            return;
        }
        var original = Items.FirstOrDefault(x => string.Equals(x.Value, _editingOriginal, StringComparison.OrdinalIgnoreCase));
        if (Core.ProcessNameFilter.Matches(normalized, Items.Where(x => x != original).Select(x => x.Value)))
        {
            ManualError = TranslationManager.Instance["Blacklist_Duplicate"];
            return;
        }
        if (original != null) Items[Items.IndexOf(original)] = new BlacklistProcessItem(normalized);
        else AddUnique(normalized);
        CancelEdit();
        RefreshBulkText();
    }

    private void CancelEdit()
    {
        _editingOriginal = null;
        NewProcessName = string.Empty;
        ManualError = string.Empty;
        OnPropertyChanged(nameof(IsEditing));
    }

    private void AddUnique(string value)
    {
        var normalized = NormalizeProcessName(value);
        if (normalized.Length == 0 || Core.ProcessNameFilter.Matches(normalized, Items.Select(x => x.Value)))
            return;
        Items.Add(new BlacklistProcessItem(normalized));
    }

    private bool IsInherited(string name) => Core.ProcessNameFilter.Matches(name, _inherited?.Items.Select(x => x.Value));

    private static string NormalizeProcessName(string value) =>
        Path.GetFileName(value.Trim().Trim('"').Trim()).Trim();

    private void RemoveProcess(BlacklistProcessItem? item)
    {
        if (item == null) return;
        ApplyBulkText();
        var current = Items.FirstOrDefault(x => string.Equals(x.Value, item.Value, StringComparison.OrdinalIgnoreCase));
        if (current != null) Items.Remove(current);
        if (string.Equals(_editingOriginal, item.Value, StringComparison.OrdinalIgnoreCase)) CancelEdit();
        RefreshBulkText();
    }

    private void EditProcess(BlacklistProcessItem? item)
    {
        if (item == null) return;
        ApplyBulkText();
        if (!Items.Any(x => string.Equals(x.Value, item.Value, StringComparison.OrdinalIgnoreCase))) return;
        _editingOriginal = item.Value;
        NewProcessName = item.Value;
        ManualError = string.Empty;
        IsProcessPickerOpen = false;
        OnPropertyChanged(nameof(IsEditing));
    }

    private void ApplyBulkText()
    {
        if (!_bulkTextDirty) return;
        Items.Clear();
        ManualError = string.Empty;
        foreach (var line in BulkText.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.None))
        {
            var normalized = NormalizeProcessName(line);
            if (IsInherited(normalized)) ManualError = TranslationManager.Instance["Blacklist_InheritedDuplicate"];
            else AddUnique(normalized);
        }
        RefreshBulkText();
    }

    private void RefreshBulkText()
    {
        SetProperty(ref _bulkText, string.Join(Environment.NewLine, Items.Select(x => x.Value)), nameof(BulkText));
        _bulkTextDirty = false;
    }
}
