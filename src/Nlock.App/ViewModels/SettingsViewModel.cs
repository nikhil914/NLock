using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nlock.App.Services;
using Nlock.Core;

namespace Nlock.App.ViewModels;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly NlockEngine _engine;
    private readonly UiSettingsStore _store;
    private readonly IUserInteraction _ui;

    public SettingsViewModel(NlockEngine engine, UiSettingsStore store, IUserInteraction ui)
    {
        _engine = engine;
        _store = store;
        _ui = ui;
        var settings = store.Load();
        Theme = settings.Theme;
        var config = engine.LoadConfig();
        RecoveryFolder = string.IsNullOrWhiteSpace(config.RecoveryFolder)
            ? engine.Snapshots.RecoveryFolder
            : config.RecoveryFolder;
        GateOpen = engine.GateOpen;
    }

    public event EventHandler<string>? ThemeChanged;
    public event EventHandler? Closed;

    public IReadOnlyList<string> ThemeChoices { get; } = ["System", "Light", "Dark"];

    [ObservableProperty]
    private string _theme = "System";

    [ObservableProperty]
    private string _recoveryFolder = string.Empty;

    [ObservableProperty]
    private bool _gateOpen;

    [ObservableProperty]
    private string _recoveryCode = string.Empty;

    [ObservableProperty]
    private string _newPassword = string.Empty;

    [ObservableProperty]
    private string _confirmPassword = string.Empty;

    [ObservableProperty]
    private string _status = string.Empty;

    [ObservableProperty]
    private string _error = string.Empty;

    public string QuickLockLimit => UiCopy.QuickLockLimit;
    public string HiddenExplorerLimit => UiCopy.HiddenExplorerLimit;
    public string SearchCacheLimit => UiCopy.SearchCacheLimit;
    public string DeepLockLimit => UiCopy.DeepLockUnavailable;

    [RelayCommand]
    private void SaveTheme()
    {
        var settings = _store.Load();
        settings.Theme = Theme;
        _store.Save(settings);
        ThemeChanged?.Invoke(this, Theme);
        Status = "Theme saved.";
    }

    [RelayCommand]
    private void ResetPassword()
    {
        Error = string.Empty;
        Status = string.Empty;
        if (string.IsNullOrWhiteSpace(NewPassword) || NewPassword.Length < 8)
        {
            Error = "Use a new master password of at least 8 characters.";
            return;
        }

        if (!string.Equals(NewPassword, ConfirmPassword, StringComparison.Ordinal))
        {
            Error = "The password confirmation does not match.";
            return;
        }

        try
        {
            _engine.ResetPassword(RecoveryCode, NewPassword);
            RecoveryCode = string.Empty;
            NewPassword = string.Empty;
            ConfirmPassword = string.Empty;
            Status = "Master password updated.";
        }
        catch (Exception ex)
        {
            Error = ex.Message;
        }
    }

    [RelayCommand]
    private void Close() => Closed?.Invoke(this, EventArgs.Empty);

    partial void OnThemeChanged(string value) => SaveTheme();
}
