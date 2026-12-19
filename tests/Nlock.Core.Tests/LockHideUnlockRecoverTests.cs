using Nlock.Core;
using Nlock.Crypto.Password;
using Nlock.Journal.Schema;
using Nlock.Platform;

namespace Nlock.Core.Tests;

public class LockHideUnlockRecoverTests
{
    [Fact]
    public void NothingLocksUntilRecoveryFileAndCodeAreConfirmed()
    {
        using var fx = new EngineFixture();
        var first = fx.Engine.BeginFirstRun("master-password", fx.KeyPath, fx.Recovery);
        Assert.False(fx.Engine.GateOpen);
        var blocked = Assert.Throws<InvalidOperationException>(() => fx.Engine.QuickLock(fx.Folder));
        Assert.Contains("recovery key", blocked.Message, StringComparison.OrdinalIgnoreCase);

        fx.Engine.ConfirmRecoveryFile(fx.KeyPath);
        Assert.False(fx.Engine.GateOpen);
        Assert.Throws<InvalidOperationException>(() => fx.Engine.QuickLock(fx.Folder));

        fx.Engine.ConfirmRecoveryCode(first.RecoveryCode);
        Assert.True(fx.Engine.GateOpen);
    }

    [Fact]
    public void FolderCanBeLockedHiddenUnlockedAndRecoveredWithRecoveryKey()
    {
        using var fx = new EngineFixture();
        File.WriteAllText(Path.Combine(fx.Folder, "secret.txt"), "keep me");
        var first = fx.OpenGate();

        var locked = fx.Engine.QuickLock(fx.Folder, QuickLockAction.HideAndLock);
        Assert.Equal(ItemState.Locked, locked.State);
        Assert.True(fx.Engine.Platform.Access.LooksLocked(fx.Folder));
        var attrs = fx.Engine.Platform.Attributes.Get(fx.Folder);
        Assert.True(attrs.HasFlag(FileAttributes.Hidden));
        Assert.True(attrs.HasFlag(FileAttributes.System));
        if (!TestHost.IgnoresFilePermissions)
        {
            Assert.ThrowsAny<Exception>(() => Directory.GetFiles(fx.Folder));
        }

        Assert.Throws<UnauthorizedAccessException>(() => fx.Engine.UnlockWithPassword(fx.Folder, "wrong"));
        fx.Engine.UnlockWithPassword(fx.Folder, "master-password");
        Assert.Equal("keep me", File.ReadAllText(Path.Combine(fx.Folder, "secret.txt")));
        Assert.False(fx.Engine.Platform.Attributes.Get(fx.Folder).HasFlag(FileAttributes.Hidden));

        fx.Engine.QuickLock(fx.Folder, QuickLockAction.HideAndLock);
        fx.Engine.UnlockWithRecoveryCode(fx.Folder, first.RecoveryCode);
        Assert.Equal("keep me", File.ReadAllText(Path.Combine(fx.Folder, "secret.txt")));

        fx.Engine.QuickLock(fx.Folder, QuickLockAction.HideAndLock);
        fx.Engine.UnlockWithRecoveryKeyFile(fx.Folder, fx.KeyPath);
        Assert.Equal("keep me", File.ReadAllText(Path.Combine(fx.Folder, "secret.txt")));
    }

    [Fact]
    public void QuickLockRestore_WorksWithoutMasterPassword()
    {
        using var fx = new EngineFixture();
        File.WriteAllText(Path.Combine(fx.Folder, "a.txt"), "data");
        fx.OpenGate();
        var locked = fx.Engine.QuickLock(fx.Folder);

        // Recovery path never authenticates.
        fx.Engine.PasswordFreeRestore.RestoreItem(locked.ItemId);
        Assert.Equal("data", File.ReadAllText(Path.Combine(fx.Folder, "a.txt")));
        Assert.False(fx.Engine.Platform.Access.LooksLocked(fx.Folder));
    }

    [Fact]
    public void CrashSelfHeal_FinishesLockIntent()
    {
        using var fx = new EngineFixture();
        fx.OpenGate();
        var locked = fx.Engine.QuickLock(fx.Folder);
        locked.State = ItemState.LockIntent;
        fx.Engine.Snapshots.Write(locked);

        var report = fx.Engine.Start();
        Assert.Contains(locked.Path, report.Repaired);
        var after = fx.Engine.Snapshots.Read(locked.ItemId);
        Assert.Equal(ItemState.Locked, after.State);
    }

    [Fact]
    public void RefusesVolumeRootAndNlockDirectories()
    {
        using var fx = new EngineFixture();
        fx.OpenGate();
        var root = Path.GetPathRoot(fx.Folder)!;
        Assert.Throws<InvalidOperationException>(() => fx.Engine.QuickLock(root));
        Assert.Throws<InvalidOperationException>(() => fx.Engine.QuickLock(fx.Recovery));
    }

    [Fact]
    public void DeepLock_IsGatedAndStubbed()
    {
        using var fx = new EngineFixture();
        Assert.Throws<InvalidOperationException>(() => fx.Engine.DeepLock(fx.Folder));
        fx.OpenGate();
        var ex = Assert.Throws<InvalidOperationException>(() => fx.Engine.DeepLock(fx.Folder));
        Assert.Contains("Phase 3", ex.Message);
    }

    [Fact]
    public void PasswordReset_WithRecoveryCode_AllowsNewPasswordUnlock()
    {
        using var fx = new EngineFixture();
        var first = fx.OpenGate();
        fx.Engine.QuickLock(fx.Folder);
        fx.Engine.ResetPassword(first.RecoveryCode, "new-password");
        Assert.Throws<UnauthorizedAccessException>(() => fx.Engine.UnlockWithPassword(fx.Folder, "master-password"));
        fx.Engine.UnlockWithPassword(fx.Folder, "new-password");
        Assert.True(Directory.Exists(fx.Folder));
    }

    private sealed class EngineFixture : IDisposable
    {
        public EngineFixture()
        {
            Root = Path.Combine(Path.GetTempPath(), "nlock-core-" + Guid.NewGuid().ToString("N"));
            Folder = Path.Combine(Root, "photos");
            Data = Path.Combine(Root, "data");
            Recovery = Path.Combine(Root, "recovery");
            KeyPath = Path.Combine(Root, "Nlock-Recovery.key");
            Directory.CreateDirectory(Folder);
            Engine = new NlockEngine(
                new NlockPaths(Data, Recovery),
                PlatformServices.CreateDefault(),
                kdf: KdfParameters.Testing);
        }

        public string Root { get; }
        public string Folder { get; }
        public string Data { get; }
        public string Recovery { get; }
        public string KeyPath { get; }
        public NlockEngine Engine { get; }

        public FirstRun.FirstRunResult OpenGate()
        {
            var first = Engine.BeginFirstRun("master-password", KeyPath, Recovery);
            Engine.ConfirmRecoveryFile(KeyPath);
            Engine.ConfirmRecoveryCode(first.RecoveryCode);
            return first;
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
