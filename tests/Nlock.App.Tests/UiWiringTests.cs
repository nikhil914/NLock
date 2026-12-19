using Nlock.App.Services;
using Nlock.App.ViewModels;
using Nlock.Core;
using Nlock.Crypto.Password;
using Nlock.Journal.Schema;
using Nlock.Platform;

namespace Nlock.App.Tests;

public class UiWiringTests
{
    [Fact]
    public void Onboarding_DoesNotOpenGateUntilFileAndCodeAreConfirmed()
    {
        using var fx = new UiFixture();
        var vm = fx.Onboarding;
        vm.Password = "master-password";
        vm.ConfirmPassword = "master-password";
        vm.ContinueFromPasswordCommand.Execute(null);
        Assert.Equal(2, vm.Step);

        fx.Ui.RecoveryKeySavePath = fx.KeyPath;
        vm.GenerateAndSaveRecoveryKeyCommand.Execute(null);
        Assert.False(fx.Engine.GateOpen);
        Assert.False(string.IsNullOrWhiteSpace(vm.RecoveryCode));

        vm.ContinueFromRecoveryCommand.Execute(null);
        Assert.Equal(2, vm.Step);
        Assert.Contains("Nothing locks", vm.Error, StringComparison.OrdinalIgnoreCase);

        vm.ConfirmSavedFileCommand.Execute(null);
        Assert.True(vm.FileConfirmed);
        Assert.False(fx.Engine.GateOpen);

        vm.TypedRecoveryCode = vm.RecoveryCode;
        vm.ConfirmTypedCodeCommand.Execute(null);
        Assert.True(vm.CodeConfirmed);
        Assert.True(fx.Engine.GateOpen);

        vm.ContinueFromRecoveryCommand.Execute(null);
        Assert.Equal(3, vm.Step);
    }

    [Fact]
    public async Task Dashboard_DropLockUnlockAndSearch_UseTheCoreEngine()
    {
        using var fx = new UiFixture();
        fx.CompleteOnboarding();
        File.WriteAllText(Path.Combine(fx.Folder, "secret.txt"), "keep me");

        var main = fx.CreateMain();
        await main.LockDroppedFoldersAsync([fx.Folder]);
        Assert.Single(main.VisibleItems);
        Assert.Equal("Quick Lock", main.VisibleItems[0].ModeLabel);
        Assert.True(main.VisibleItems[0].IsLocked);
        Assert.Equal(ItemState.Locked, fx.Engine.ListItems().Single(item => item.State != ItemState.Unlocked).State);

        main.SearchText = "no-such-folder";
        Assert.Empty(main.VisibleItems);
        main.SearchText = "photos";
        Assert.Single(main.VisibleItems);

        fx.Ui.UnlockResult = new UnlockPromptResult { Password = "master-password" };
        await main.ToggleLockCommand.ExecuteAsync(main.VisibleItems[0]);
        Assert.Equal("keep me", File.ReadAllText(Path.Combine(fx.Folder, "secret.txt")));
        Assert.False(main.VisibleItems[0].IsLocked);

        await main.LockAllCommand.ExecuteAsync(null);
        Assert.True(main.VisibleItems[0].IsLocked);
        Assert.True(fx.Engine.Platform.Access.LooksLocked(fx.Folder));
    }

    [Fact]
    public async Task Dashboard_RefusesLockWhileGateIsClosed()
    {
        using var fx = new UiFixture();
        var main = fx.CreateMain();
        await main.LockDroppedFoldersAsync([fx.Folder]);
        Assert.Contains("Nothing locks", main.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(fx.Engine.ListItems());
    }

    [Fact]
    public async Task Onboarding_LocksFirstFolderThroughTheEngine()
    {
        using var fx = new UiFixture();
        fx.CompleteOnboarding();
        var vm = fx.Onboarding;
        vm.ContinueFromRecoveryCommand.Execute(null);
        vm.FirstFolderPath = fx.Folder;
        var completed = false;
        vm.Completed += (_, _) => completed = true;
        await vm.LockFirstFolderCommand.ExecuteAsync(null);
        Assert.True(completed);
        Assert.True(fx.Engine.Platform.Access.LooksLocked(fx.Folder));
    }

    [Fact]
    public async Task Dashboard_RepairsFailedNeedsRepair()
    {
        using var fx = new UiFixture();
        fx.CompleteOnboarding();
        File.WriteAllText(Path.Combine(fx.Folder, "secret.txt"), "keep me");
        var locked = fx.Engine.QuickLock(fx.Folder, QuickLockAction.HideAndLock);
        locked.State = ItemState.FailedNeedsRepair;
        fx.Engine.Snapshots.Write(locked);

        var main = fx.CreateMain();
        Assert.Single(main.VisibleItems);
        Assert.True(main.VisibleItems[0].CanToggle);
        Assert.Equal("Needs repair", main.VisibleItems[0].StateLabel);

        fx.Ui.UnlockResult = new UnlockPromptResult { Password = "master-password" };
        await main.ToggleLockCommand.ExecuteAsync(main.VisibleItems[0]);
        Assert.Equal("keep me", File.ReadAllText(Path.Combine(fx.Folder, "secret.txt")));
        Assert.False(main.VisibleItems[0].IsLocked);
        Assert.Equal(ItemState.Unlocked, fx.Engine.ListItems().Single(item => item.ItemId == locked.ItemId).State);
    }

    [Fact]
    public void Settings_RestoreAllForUninstall_DoesNotNeedThePassword()
    {
        using var fx = new UiFixture();
        fx.CompleteOnboarding();
        File.WriteAllText(Path.Combine(fx.Folder, "secret.txt"), "keep me");
        fx.Engine.QuickLock(fx.Folder, QuickLockAction.HideAndLock);

        var settings = new SettingsViewModel(fx.Engine, fx.Settings, fx.Ui);
        settings.RestoreAllForUninstallCommand.Execute(null);
        Assert.Contains("Restored", settings.Status, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("keep me", File.ReadAllText(Path.Combine(fx.Folder, "secret.txt")));
        Assert.False(fx.Engine.Platform.Access.LooksLocked(fx.Folder));
    }

    [Fact]
    public void Settings_ResetPassword_UsesRecoveryCode()
    {
        using var fx = new UiFixture();
        var first = fx.CompleteOnboarding();
        fx.Engine.QuickLock(fx.Folder);

        var settings = new SettingsViewModel(fx.Engine, fx.Settings, fx.Ui);
        settings.RecoveryCode = first.RecoveryCode;
        settings.NewPassword = "new-password";
        settings.ConfirmPassword = "new-password";
        settings.ResetPasswordCommand.Execute(null);
        Assert.Equal("Master password updated.", settings.Status);

        fx.Engine.UnlockWithPassword(fx.Folder, "new-password");
        Assert.True(Directory.Exists(fx.Folder));
    }

    private sealed class UiFixture : IDisposable
    {
        public UiFixture()
        {
            Root = Path.Combine(Path.GetTempPath(), "nlock-ui-" + Guid.NewGuid().ToString("N"));
            Folder = Path.Combine(Root, "photos");
            Data = Path.Combine(Root, "data");
            Recovery = Path.Combine(Root, "recovery");
            KeyPath = Path.Combine(Root, "Nlock-Recovery.key");
            Directory.CreateDirectory(Folder);
            Engine = new NlockEngine(
                new NlockPaths(Data, Recovery),
                PlatformServices.CreateDefault(),
                kdf: KdfParameters.Testing);
            Ui = new FakeUserInteraction { RecoveryKeySavePath = KeyPath, FolderToPick = Folder };
            Settings = new UiSettingsStore(Path.Combine(Data, "settings"));
            Onboarding = new OnboardingViewModel(Engine, Ui) { RecoveryFolder = Recovery };
        }

        public string Root { get; }
        public string Folder { get; }
        public string Data { get; }
        public string Recovery { get; }
        public string KeyPath { get; }
        public NlockEngine Engine { get; }
        public FakeUserInteraction Ui { get; }
        public UiSettingsStore Settings { get; }
        public OnboardingViewModel Onboarding { get; }

        public MainViewModel CreateMain() => new(Engine, Ui, Settings);

        public Nlock.Core.FirstRun.FirstRunResult CompleteOnboarding()
        {
            Onboarding.Password = "master-password";
            Onboarding.ConfirmPassword = "master-password";
            Onboarding.ContinueFromPasswordCommand.Execute(null);
            Onboarding.GenerateAndSaveRecoveryKeyCommand.Execute(null);
            Onboarding.ConfirmSavedFileCommand.Execute(null);
            Onboarding.TypedRecoveryCode = Onboarding.RecoveryCode;
            Onboarding.ConfirmTypedCodeCommand.Execute(null);
            return new Nlock.Core.FirstRun.FirstRunResult
            {
                RecoveryKey = [],
                RecoveryCode = Onboarding.RecoveryCode,
                RecoveryKeyFilePath = KeyPath,
                RecoveryFolder = Recovery
            };
        }

        public void Dispose()
        {
            Engine.Dispose();
            try
            {
                if (Directory.Exists(Folder) && !OperatingSystem.IsWindows())
                {
                    try
                    {
                        File.SetUnixFileMode(Folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                    }
                    catch (Exception)
                    {
                    }
                }

                if (Directory.Exists(Root))
                {
                    foreach (var dir in Directory.EnumerateDirectories(Root, "*", SearchOption.AllDirectories))
                    {
                        try
                        {
                            if (!OperatingSystem.IsWindows())
                            {
                                File.SetUnixFileMode(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                            }
                        }
                        catch (Exception)
                        {
                        }
                    }

                    Directory.Delete(Root, recursive: true);
                }
            }
            catch (Exception)
            {
            }
        }
    }
}
