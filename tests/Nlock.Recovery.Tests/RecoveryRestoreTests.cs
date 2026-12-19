using Nlock.Core;
using Nlock.Crypto.Password;
using Nlock.Journal.Schema;
using Nlock.Platform;
using Nlock.Recovery;

namespace Nlock.Recovery.Tests;

public class RecoveryRestoreTests
{
    [Fact]
    public void RecoveryCli_RestoresQuickLock_WithoutPassword()
    {
        var root = Path.Combine(Path.GetTempPath(), "nlock-rec-" + Guid.NewGuid().ToString("N"));
        var folder = Path.Combine(root, "docs-item");
        var data = Path.Combine(root, "data");
        var recovery = Path.Combine(root, "recovery");
        var keyPath = Path.Combine(root, "Nlock-Recovery.key");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "file.txt"), "recover-me");

        try
        {
            using var engine = new NlockEngine(
                new NlockPaths(data, recovery),
                PlatformServices.CreateDefault(),
                kdf: KdfParameters.Testing);
            var first = engine.BeginFirstRun("master-password", keyPath, recovery);
            engine.ConfirmRecoveryFile(keyPath);
            engine.ConfirmRecoveryCode(first.RecoveryCode);
            var locked = engine.QuickLock(folder, QuickLockAction.HideAndLock);
            Assert.True(engine.Platform.Access.LooksLocked(folder));

            var exit = Program.Run(["restore", "--recovery-folder", recovery, "--item", locked.ItemId]);
            Assert.Equal(0, exit);
            Assert.Equal("recover-me", File.ReadAllText(Path.Combine(folder, "file.txt")));
            Assert.False(engine.Platform.Access.LooksLocked(folder));
        }
        finally
        {
            try
            {
                if (!OperatingSystem.IsWindows() && Directory.Exists(folder))
                {
                    File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                }

                if (Directory.Exists(root))
                {
                    Directory.Delete(root, recursive: true);
                }
            }
            catch (Exception)
            {
            }
        }
    }

    [Fact]
    public void RecoveryCli_WorksWhenOperationalJournalIsGone()
    {
        var root = Path.Combine(Path.GetTempPath(), "nlock-rec2-" + Guid.NewGuid().ToString("N"));
        var folder = Path.Combine(root, "item");
        var data = Path.Combine(root, "data");
        var recovery = Path.Combine(root, "recovery");
        var keyPath = Path.Combine(root, "Nlock-Recovery.key");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "file.txt"), "still-here");

        try
        {
            using (var engine = new NlockEngine(
                new NlockPaths(data, recovery),
                PlatformServices.CreateDefault(),
                kdf: KdfParameters.Testing))
            {
                var first = engine.BeginFirstRun("master-password", keyPath, recovery);
                engine.ConfirmRecoveryFile(keyPath);
                engine.ConfirmRecoveryCode(first.RecoveryCode);
                engine.QuickLock(folder);
            }

            Directory.Delete(data, recursive: true);
            var exit = Program.Run(["restore", "--recovery-folder", recovery, "--path", folder]);
            Assert.Equal(0, exit);
            Assert.Equal("still-here", File.ReadAllText(Path.Combine(folder, "file.txt")));
        }
        finally
        {
            try
            {
                if (!OperatingSystem.IsWindows() && Directory.Exists(folder))
                {
                    File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                }

                if (Directory.Exists(root))
                {
                    Directory.Delete(root, recursive: true);
                }
            }
            catch (Exception)
            {
            }
        }
    }

    [Fact]
    public void UninstallRestore_RestoresEveryLockedFolderWithoutPassword()
    {
        var root = Path.Combine(Path.GetTempPath(), "nlock-uninst-" + Guid.NewGuid().ToString("N"));
        var folder = Path.Combine(root, "item");
        var data = Path.Combine(root, "data");
        var recovery = Path.Combine(root, "recovery");
        var keyPath = Path.Combine(root, "Nlock-Recovery.key");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "file.txt"), "uninstall-me");

        try
        {
            using var engine = new NlockEngine(
                new NlockPaths(data, recovery),
                PlatformServices.CreateDefault(),
                kdf: KdfParameters.Testing);
            var first = engine.BeginFirstRun("master-password", keyPath, recovery);
            engine.ConfirmRecoveryFile(keyPath);
            engine.ConfirmRecoveryCode(first.RecoveryCode);
            engine.QuickLock(folder, QuickLockAction.HideAndLock);

            var exit = Program.Run(["uninstall-restore", "--recovery-folder", recovery, "--data-folder", data, "--yes"]);
            Assert.Equal(0, exit);
            Assert.Equal("uninstall-me", File.ReadAllText(Path.Combine(folder, "file.txt")));
            Assert.False(engine.Platform.Access.LooksLocked(folder));
        }
        finally
        {
            try
            {
                if (!OperatingSystem.IsWindows() && Directory.Exists(folder))
                {
                    File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                }

                if (Directory.Exists(root))
                {
                    Directory.Delete(root, recursive: true);
                }
            }
            catch (Exception)
            {
            }
        }
    }
}
