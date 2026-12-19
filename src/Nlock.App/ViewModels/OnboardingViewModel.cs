using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nlock.App.Services;
using Nlock.Core;
using Nlock.Core.FirstRun;
using Nlock.Crypto.RecoveryKey;
using Nlock.Platform.Paths;

namespace Nlock.App.ViewModels;

public sealed partial class OnboardingViewModel : ObservableObject
{
    private readonly NlockEngine _engine;
    private readonly IUserInteraction _ui;

    public OnboardingViewModel(NlockEngine engine, IUserInteraction ui)
    {
        _engine = engine;
        _ui = ui;
        RecoveryFolder = engine.LoadConfig().RecoveryFolder;
        if (string.IsNullOrWhiteSpace(RecoveryFolder))
        {
            RecoveryFolder = KnownFolders.DefaultRecoveryDirectory;
        }

        ResumeFromConfig();
    }

    public event EventHandler? Completed;

    [ObservableProperty]
    private int _step = 1;

    [ObservableProperty]
    private string _password = string.Empty;

    [ObservableProperty]
    private string _confirmPassword = string.Empty;

    [ObservableProperty]
    private string _recoveryFolder = string.Empty;

    [ObservableProperty]
    private string _recoveryKeyFilePath = string.Empty;

    [ObservableProperty]
    private string _recoveryCode = string.Empty;

    [ObservableProperty]
    private string _typedRecoveryCode = string.Empty;

    [ObservableProperty]
    private bool _fileConfirmed;

    [ObservableProperty]
    private bool _codeConfirmed;

    [ObservableProperty]
    private bool _codeVisible;

    [ObservableProperty]
    private string _firstFolderPath = string.Empty;

    [ObservableProperty]
    private string _status = string.Empty;

    [ObservableProperty]
    private string _error = string.Empty;

    [ObservableProperty]
    private bool _isBusy;

    public bool GateOpen => _engine.GateOpen;

    public bool CanLock => _engine.GateOpen && !IsBusy;

    public string StepTitle => Step switch
    {
        1 => "Create a master password",
        2 => "Save your recovery key",
        _ => "Lock your first folder"
    };

    public void ResumeFromConfig()
    {
        var config = _engine.LoadConfig();
        FileConfirmed = config.RecoveryFileConfirmed;
        CodeConfirmed = config.RecoveryCodeConfirmed;
        if (config.PasswordWrap is null)
        {
            Step = 1;
            return;
        }

        if (!config.GateOpen)
        {
            Step = 2;
            Status = "Confirm the recovery key file and type the recovery code you saved. Nlock cannot show the code again.";
            return;
        }

        Step = 3;
    }

    [RelayCommand]
    private void BrowseRecoveryFolder()
    {
        var picked = _ui.PickFolder("Choose the Nlock recovery folder");
        if (!string.IsNullOrWhiteSpace(picked))
        {
            RecoveryFolder = picked;
        }
    }

    [RelayCommand]
    private void ContinueFromPassword()
    {
        Error = string.Empty;
        if (string.IsNullOrWhiteSpace(Password) || Password.Length < 8)
        {
            Error = "Use a master password of at least 8 characters.";
            return;
        }

        if (!string.Equals(Password, ConfirmPassword, StringComparison.Ordinal))
        {
            Error = "The password confirmation does not match.";
            return;
        }

        Step = 2;
        Status = UiCopy.RecoveryNotStored;
    }

    [RelayCommand]
    private void GenerateAndSaveRecoveryKey()
    {
        Error = string.Empty;
        try
        {
            var suggested = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                RecoveryKeyFile.DefaultFileName);
            var saved = _ui.SaveRecoveryKeyFile(suggested);
            if (string.IsNullOrWhiteSpace(saved))
            {
                Error = "Save the recovery key file before continuing.";
                return;
            }

            var firstRun = _engine.BeginFirstRun(Password, saved, RecoveryFolder);
            RecoveryKeyFilePath = firstRun.RecoveryKeyFilePath;
            RecoveryCode = firstRun.RecoveryCode;
            CodeVisible = true;
            FileConfirmed = false;
            CodeConfirmed = false;
            Status = "Recovery key written. Confirm the file and the code. Locking stays disabled until both are confirmed.";
        }
        catch (Exception ex)
        {
            Error = ex.Message;
        }
    }

    [RelayCommand]
    private void ConfirmSavedFile()
    {
        Error = string.Empty;
        try
        {
            var path = RecoveryKeyFilePath;
            if (string.IsNullOrWhiteSpace(path) || !System.IO.File.Exists(path))
            {
                path = _ui.PickRecoveryKeyFile() ?? string.Empty;
            }

            if (string.IsNullOrWhiteSpace(path))
            {
                Error = "Choose the saved recovery key file.";
                return;
            }

            _engine.ConfirmRecoveryFile(path);
            RecoveryKeyFilePath = path;
            FileConfirmed = true;
            RefreshGate();
        }
        catch (Exception ex)
        {
            FileConfirmed = false;
            Error = ex.Message;
        }
    }

    [RelayCommand]
    private void ConfirmTypedCode()
    {
        Error = string.Empty;
        try
        {
            _engine.ConfirmRecoveryCode(TypedRecoveryCode);
            CodeConfirmed = true;
            RefreshGate();
        }
        catch (Exception ex)
        {
            CodeConfirmed = false;
            Error = ex.Message;
        }
    }

    [RelayCommand]
    private void CopyRecoveryCode()
    {
        if (!string.IsNullOrWhiteSpace(RecoveryCode))
        {
            _ui.CopyText(RecoveryCode);
            Status = "Recovery code copied. Clear the clipboard after you store it.";
        }
    }

    [RelayCommand]
    private void ContinueFromRecovery()
    {
        Error = string.Empty;
        if (!_engine.GateOpen)
        {
            Error = UiCopy.GateClosed;
            return;
        }

        Step = 3;
        Status = UiCopy.QuickLockLimit;
    }

    [RelayCommand]
    private void BrowseFirstFolder()
    {
        var picked = _ui.PickFolder("Choose the first folder to protect");
        if (!string.IsNullOrWhiteSpace(picked))
        {
            FirstFolderPath = picked;
        }
    }

    [RelayCommand]
    private async Task LockFirstFolderAsync()
    {
        Error = string.Empty;
        if (!_engine.GateOpen)
        {
            Error = UiCopy.GateClosed;
            return;
        }

        if (string.IsNullOrWhiteSpace(FirstFolderPath))
        {
            Error = "Choose a folder to lock.";
            return;
        }

        IsBusy = true;
        try
        {
            await Task.Run(() => _engine.QuickLock(FirstFolderPath)).ConfigureAwait(true);
            Completed?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            Error = ex.Message;
        }
        finally
        {
            IsBusy = false;
            OnPropertyChanged(nameof(CanLock));
        }
    }

    [RelayCommand]
    private void SkipFirstLock()
    {
        if (!_engine.GateOpen)
        {
            Error = UiCopy.GateClosed;
            return;
        }

        Completed?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void StartOver()
    {
        RecoveryCode = string.Empty;
        TypedRecoveryCode = string.Empty;
        RecoveryKeyFilePath = string.Empty;
        FileConfirmed = false;
        CodeConfirmed = false;
        CodeVisible = false;
        Step = 1;
        Status = string.Empty;
        Error = string.Empty;
    }

    private void RefreshGate()
    {
        OnPropertyChanged(nameof(GateOpen));
        OnPropertyChanged(nameof(CanLock));
        if (_engine.GateOpen)
        {
            Status = "Recovery key file and code are confirmed. Locking is now available.";
        }
        else if (FileConfirmed && !CodeConfirmed)
        {
            Status = "File confirmed. Confirm the recovery code next.";
        }
        else if (!FileConfirmed && CodeConfirmed)
        {
            Status = "Code confirmed. Confirm the recovery key file next.";
        }
    }

    partial void OnStepChanged(int value) => OnPropertyChanged(nameof(StepTitle));

    partial void OnIsBusyChanged(bool value) => OnPropertyChanged(nameof(CanLock));
}
