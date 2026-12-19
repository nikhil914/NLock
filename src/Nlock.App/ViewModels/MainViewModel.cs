using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nlock.App.Services;
using Nlock.Core;
using Nlock.Journal.Schema;

namespace Nlock.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    private readonly NlockEngine _engine;
    private readonly IUserInteraction _ui;
    private readonly List<FolderItemViewModel> _allItems = [];

    public MainViewModel(NlockEngine engine, IUserInteraction ui, UiSettingsStore settingsStore)
    {
        _engine = engine;
        _ui = ui;
        SettingsStore = settingsStore;
        RefreshFromEngine();
    }

    public UiSettingsStore SettingsStore { get; }

    public ObservableCollection<FolderItemViewModel> VisibleItems { get; } = [];

    public event EventHandler? SettingsRequested;
    public event EventHandler<string>? ThemeChanged;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private string _status = string.Empty;

    [ObservableProperty]
    private string _error = string.Empty;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private bool _showOnboarding;

    [ObservableProperty]
    private bool _isDropTargetActive;

    public bool GateOpen => _engine.GateOpen;

    public bool CanLock => GateOpen && !IsBusy;

    public string QuickLockLimit => UiCopy.QuickLockLimit;

    public string EmptyState => GateOpen
        ? "Drop a folder here, or use Add folder. Quick Lock is the default."
        : UiCopy.GateClosed;

    public void RefreshFromEngine()
    {
        var latestByPath = _engine.ListItems()
            .GroupBy(item => System.IO.Path.GetFullPath(item.Path), StringComparer.OrdinalIgnoreCase)
            .Select(group => group.OrderByDescending(item => item.UpdatedUtc == default ? item.CreatedUtc : item.UpdatedUtc).First())
            .OrderBy(item => item.Path, StringComparer.OrdinalIgnoreCase)
            .ToList();

        _allItems.Clear();
        foreach (var snapshot in latestByPath)
        {
            _allItems.Add(new FolderItemViewModel(snapshot));
        }

        ApplyFilter();
        OnPropertyChanged(nameof(GateOpen));
        OnPropertyChanged(nameof(CanLock));
        OnPropertyChanged(nameof(EmptyState));
        ShowOnboarding = !_engine.GateOpen;
    }

    public void ApplySelfHeal(Nlock.Core.SelfHeal.SelfHealReport report)
    {
        if (report.Repaired.Count > 0 || report.Orphaned.Count > 0 || report.Failed.Count > 0 || report.NeedsAttention.Count > 0)
        {
            Status = $"Startup repair: {report.Repaired.Count} repaired, {report.Orphaned.Count} missing, {report.Failed.Count} failed, {report.NeedsAttention.Count} still need repair.";
        }
    }

    [RelayCommand]
    private void OpenSettings() => SettingsRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void BrowseAndLock()
    {
        var picked = _ui.PickFolder("Choose a folder to protect");
        if (!string.IsNullOrWhiteSpace(picked))
        {
            _ = LockDroppedFoldersAsync([picked]);
        }
    }

    public async Task LockDroppedFoldersAsync(IEnumerable<string> paths)
    {
        Error = string.Empty;
        if (!_engine.GateOpen)
        {
            Error = UiCopy.GateClosed;
            ShowOnboarding = true;
            return;
        }

        var folders = paths
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(path => path.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (folders.Count == 0)
        {
            return;
        }

        IsBusy = true;
        try
        {
            foreach (var folder in folders)
            {
                if (!System.IO.Directory.Exists(folder))
                {
                    Error = "Only folders can be protected: " + folder;
                    continue;
                }

                await Task.Run(() => _engine.QuickLock(folder, QuickLockAction.HideAndLock)).ConfigureAwait(true);
            }

            RefreshFromEngine();
            Status = folders.Count == 1
                ? "Folder locked with Quick Lock."
                : $"{folders.Count} folders locked with Quick Lock.";
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            RefreshFromEngine();
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ToggleLockAsync(FolderItemViewModel? item)
    {
        if (item is null)
        {
            return;
        }

        Error = string.Empty;
        if (!_engine.GateOpen)
        {
            Error = UiCopy.GateClosed;
            item.IsLocked = item.State != ItemState.Unlocked;
            return;
        }

        if (item.State == ItemState.Unlocked)
        {
            await RelockItemAsync(item).ConfigureAwait(true);
            return;
        }

        if (item.CanToggle)
        {
            await UnlockItemAsync(item).ConfigureAwait(true);
        }
    }

    [RelayCommand]
    private async Task LockAllAsync()
    {
        Error = string.Empty;
        if (!_engine.GateOpen)
        {
            Error = UiCopy.GateClosed;
            return;
        }

        var unlocked = _allItems.Where(item => item.State == ItemState.Unlocked).ToList();
        if (unlocked.Count == 0)
        {
            Status = "Every listed folder is already locked.";
            return;
        }

        IsBusy = true;
        try
        {
            foreach (var item in unlocked)
            {
                await Task.Run(() => _engine.QuickLock(item.Path, QuickLockAction.HideAndLock)).ConfigureAwait(true);
            }

            RefreshFromEngine();
            Status = unlocked.Count == 1 ? "Locked 1 folder." : $"Locked {unlocked.Count} folders.";
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            RefreshFromEngine();
        }
        finally
        {
            IsBusy = false;
        }
    }

    public void NotifyThemeChanged(string theme) => ThemeChanged?.Invoke(this, theme);

    private async Task RelockItemAsync(FolderItemViewModel item)
    {
        item.IsBusy = true;
        IsBusy = true;
        try
        {
            await Task.Run(() => _engine.QuickLock(item.Path, item.Action)).ConfigureAwait(true);
            RefreshFromEngine();
            Status = "Folder locked.";
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            item.IsLocked = false;
        }
        finally
        {
            item.IsBusy = false;
            IsBusy = false;
        }
    }

    private async Task UnlockItemAsync(FolderItemViewModel item)
    {
        var prompt = _ui.PromptUnlock(item.Name);
        if (prompt is null)
        {
            item.IsLocked = item.State != ItemState.Unlocked;
            return;
        }

        var repairing = item.NeedsRepair;
        item.IsBusy = true;
        IsBusy = true;
        try
        {
            await Task.Run(() => UnlockOrRepair(item, prompt)).ConfigureAwait(true);
            RefreshFromEngine();
            Status = repairing ? "Folder repaired and unlocked." : "Folder unlocked.";
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            item.IsLocked = true;
        }
        finally
        {
            item.IsBusy = false;
            IsBusy = false;
        }
    }

    private void UnlockOrRepair(FolderItemViewModel item, UnlockPromptResult prompt)
    {
        if (item.NeedsRepair)
        {
            Authenticate(prompt);
            _engine.Repair(item.ItemId);
            return;
        }

        UnlockWithPrompt(item.Path, prompt);
    }

    private void Authenticate(UnlockPromptResult prompt)
    {
        if (!string.IsNullOrWhiteSpace(prompt.Password))
        {
            _engine.AuthenticatePassword(prompt.Password);
            return;
        }

        if (!string.IsNullOrWhiteSpace(prompt.RecoveryCode))
        {
            _engine.AuthenticateRecoveryCode(prompt.RecoveryCode);
            return;
        }

        if (!string.IsNullOrWhiteSpace(prompt.RecoveryKeyFilePath))
        {
            _engine.AuthenticateRecoveryKeyFile(prompt.RecoveryKeyFilePath);
            return;
        }

        throw new InvalidOperationException("Enter the master password or a recovery key.");
    }

    private void UnlockWithPrompt(string path, UnlockPromptResult prompt)
    {
        if (!string.IsNullOrWhiteSpace(prompt.Password))
        {
            _engine.UnlockWithPassword(path, prompt.Password);
            return;
        }

        if (!string.IsNullOrWhiteSpace(prompt.RecoveryCode))
        {
            _engine.UnlockWithRecoveryCode(path, prompt.RecoveryCode);
            return;
        }

        if (!string.IsNullOrWhiteSpace(prompt.RecoveryKeyFilePath))
        {
            _engine.UnlockWithRecoveryKeyFile(path, prompt.RecoveryKeyFilePath);
            return;
        }

        throw new InvalidOperationException("Enter the master password or a recovery key.");
    }

    private void ApplyFilter()
    {
        VisibleItems.Clear();
        foreach (var item in _allItems.Where(item => item.Matches(SearchText)))
        {
            VisibleItems.Add(item);
        }
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    partial void OnIsBusyChanged(bool value) => OnPropertyChanged(nameof(CanLock));
}
