using Nlock.Core;
using Nlock.Crypto.Password;
using Nlock.Journal.Schema;
using Nlock.Platform;
using Nlock.Setup;
using Nlock.Setup.Uninstall;

namespace Nlock.Setup.Tests;

public class UninstallRestoreTests
{
    [Fact]
    public void UninstallRestore_RestoresEveryLockedFolderWithoutPassword_AndProceeds()
    {
        using var layout = new Layout();
        var second = layout.NewFolder("second");
        File.WriteAllText(Path.Combine(layout.Folder, "a.txt"), "one");
        File.WriteAllText(Path.Combine(second, "b.txt"), "two");
        layout.Engine.QuickLock(layout.Folder, QuickLockAction.HideAndLock);
        layout.Engine.QuickLock(second, QuickLockAction.HideAndLock);

        var result = new UninstallRestore(PlatformServices.CreateDefault()).Run(layout.Recovery, layout.Data);

        Assert.Equal(UninstallDecision.Proceed, result.Decision);
        Assert.True(result.MayRemoveBinaries);
        Assert.False(result.LeaveRecoveryArtifacts);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal(2, result.RestoredPaths.Count);
        Assert.Equal("one", File.ReadAllText(Path.Combine(layout.Folder, "a.txt")));
        Assert.Equal("two", File.ReadAllText(Path.Combine(second, "b.txt")));
        Assert.False(layout.Engine.Platform.Access.LooksLocked(layout.Folder));
        Assert.False(layout.Engine.Platform.Access.LooksLocked(second));
    }

    [Fact]
    public void UninstallRestore_AbortsWhenAnyRestoreFails_AndLeavesOtherWorkDone()
    {
        using var layout = new Layout();
        var missing = layout.NewFolder("gone");
        File.WriteAllText(Path.Combine(layout.Folder, "keep.txt"), "keep");
        layout.Engine.QuickLock(layout.Folder, QuickLockAction.HideAndLock);
        layout.Engine.QuickLock(missing, QuickLockAction.HideAndLock);
        layout.UnlockUnix(missing);
        Directory.Delete(missing, recursive: true);

        var result = new UninstallRestore(PlatformServices.CreateDefault()).Run(layout.Recovery, layout.Data);

        Assert.Equal(UninstallDecision.Abort, result.Decision);
        Assert.False(result.MayRemoveBinaries);
        Assert.True(result.LeaveRecoveryArtifacts);
        Assert.Equal(3, result.ExitCode);
        Assert.Contains(result.Failures, f => f.Path == missing || f.Error.Contains("missing", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("keep", File.ReadAllText(Path.Combine(layout.Folder, "keep.txt")));
        Assert.False(layout.Engine.Platform.Access.LooksLocked(layout.Folder));
        Assert.True(Directory.Exists(layout.Recovery));
    }

    [Fact]
    public void UninstallRestore_AbortsWhenSnapshotIsDamaged()
    {
        using var layout = new Layout();
        var locked = layout.Engine.QuickLock(layout.Folder, QuickLockAction.HideAndLock);
        var snapshot = Path.Combine(layout.Recovery, "snapshots", locked.ItemId + ".json");
        File.WriteAllText(snapshot, "{ this is not a snapshot");

        var result = new UninstallRestore(PlatformServices.CreateDefault()).Run(layout.Recovery, layout.Data);

        Assert.Equal(UninstallDecision.Abort, result.Decision);
        Assert.False(result.MayRemoveBinaries);
        Assert.True(layout.Engine.Platform.Access.LooksLocked(layout.Folder));
    }

    [Fact]
    public void UninstallRestore_UsesSavedRecoveryFolderWhenJournalIsGone()
    {
        using var layout = new Layout();
        File.WriteAllText(Path.Combine(layout.Folder, "file.txt"), "from-snapshot");
        layout.Engine.QuickLock(layout.Folder, QuickLockAction.HideAndLock);
        layout.Engine.Dispose();
        Directory.Delete(layout.Data, recursive: true);

        var result = new UninstallRestore(PlatformServices.CreateDefault()).Run(layout.Recovery, layout.Data);

        Assert.Equal(UninstallDecision.Proceed, result.Decision);
        Assert.Equal("from-snapshot", File.ReadAllText(Path.Combine(layout.Folder, "file.txt")));
    }

    [Fact]
    public void UninstallRestore_ReadsCustomRecoveryFolderFromConfig()
    {
        using var layout = new Layout();
        File.WriteAllText(Path.Combine(layout.Folder, "file.txt"), "custom-folder");
        layout.Engine.QuickLock(layout.Folder, QuickLockAction.HideAndLock);

        var resolved = SetupFolders.ResolveRecoveryFolder(layout.Data, recoveryFolder: null);
        Assert.Equal(Path.GetFullPath(layout.Recovery), resolved);

        var result = new UninstallRestore(PlatformServices.CreateDefault()).Run(recoveryFolder: null, dataFolder: layout.Data);
        Assert.Equal(UninstallDecision.Proceed, result.Decision);
        Assert.Equal("custom-folder", File.ReadAllText(Path.Combine(layout.Folder, "file.txt")));
    }

    [Fact]
    public void UninstallRestore_AbortsWhenConfigIsUnreadable()
    {
        using var layout = new Layout();
        layout.Engine.QuickLock(layout.Folder, QuickLockAction.HideAndLock);
        File.WriteAllText(Path.Combine(layout.Data, "settings", "config.json"), "{ not-json");

        var result = new UninstallRestore(PlatformServices.CreateDefault()).Run(recoveryFolder: null, dataFolder: layout.Data);

        Assert.Equal(UninstallDecision.Abort, result.Decision);
        Assert.Contains("unreadable", result.AbortReason, StringComparison.OrdinalIgnoreCase);
        Assert.True(layout.Engine.Platform.Access.LooksLocked(layout.Folder));
    }

    [Fact]
    public void SetupCli_UninstallRestore_ExitCodesMatchTheDecision()
    {
        using var layout = new Layout();
        File.WriteAllText(Path.Combine(layout.Folder, "file.txt"), "cli");
        layout.Engine.QuickLock(layout.Folder, QuickLockAction.HideAndLock);

        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var proceed = Program.Run(
            ["uninstall-restore", "--recovery-folder", layout.Recovery, "--data-folder", layout.Data],
            stdout,
            stderr);
        Assert.Equal(0, proceed);
        Assert.Equal("cli", File.ReadAllText(Path.Combine(layout.Folder, "file.txt")));

        var missing = layout.NewFolder("missing");
        layout.Engine.QuickLock(missing, QuickLockAction.Lock);
        layout.UnlockUnix(missing);
        Directory.Delete(missing, recursive: true);

        stdout = new StringWriter();
        stderr = new StringWriter();
        var abort = Program.Run(
            ["uninstall-restore", "--recovery-folder", layout.Recovery, "--data-folder", layout.Data],
            stdout,
            stderr);
        Assert.Equal(3, abort);
        Assert.Contains("aborted", stderr.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ExeUninstall_LeavesInstallDirectoryWhenRestoreFails()
    {
        using var layout = new Layout();
        var source = Path.Combine(layout.Root, "publish");
        var install = Path.Combine(layout.Root, "install");
        Directory.CreateDirectory(source);
        File.WriteAllText(Path.Combine(source, "Nlock.Setup.exe"), "stub");
        Assert.Equal(0, Program.Run(["install", "--source", source, "--install-dir", install]));
        Assert.True(File.Exists(Path.Combine(install, "Nlock.Setup.exe")));

        layout.Engine.QuickLock(layout.Folder, QuickLockAction.HideAndLock);
        layout.UnlockUnix(layout.Folder);
        Directory.Delete(layout.Folder, recursive: true);

        var exit = Program.Run([
            "uninstall",
            "--install-dir", install,
            "--recovery-folder", layout.Recovery,
            "--data-folder", layout.Data
        ]);

        Assert.Equal(3, exit);
        Assert.True(Directory.Exists(install));
        Assert.True(File.Exists(Path.Combine(install, "Nlock.Setup.exe")));
        Assert.True(Directory.Exists(layout.Recovery));
    }

    [Fact]
    public void ExeUninstall_RemovesInstallDirectoryAfterSuccessfulRestore()
    {
        using var layout = new Layout();
        var source = Path.Combine(layout.Root, "publish");
        var install = Path.Combine(layout.Root, "install");
        Directory.CreateDirectory(source);
        File.WriteAllText(Path.Combine(source, "Nlock.exe"), "stub");
        Assert.Equal(0, Program.Run(["install", "--source", source, "--install-dir", install]));

        File.WriteAllText(Path.Combine(layout.Folder, "file.txt"), "uninstall-ok");
        layout.Engine.QuickLock(layout.Folder, QuickLockAction.HideAndLock);

        var exit = Program.Run([
            "uninstall",
            "--install-dir", install,
            "--recovery-folder", layout.Recovery,
            "--data-folder", layout.Data
        ]);

        Assert.Equal(0, exit);
        Assert.False(Directory.Exists(install));
        Assert.Equal("uninstall-ok", File.ReadAllText(Path.Combine(layout.Folder, "file.txt")));
        Assert.True(Directory.Exists(layout.Recovery));
    }

    [Fact]
    public void ExistingRecoveryUninstallRestoreCommand_StillRestoresWithoutPassword()
    {
        using var layout = new Layout();
        File.WriteAllText(Path.Combine(layout.Folder, "file.txt"), "recovery-cli");
        layout.Engine.QuickLock(layout.Folder, QuickLockAction.HideAndLock);

        var exit = Nlock.Recovery.Program.Run([
            "uninstall-restore",
            "--recovery-folder", layout.Recovery,
            "--data-folder", layout.Data,
            "--yes"
        ]);

        Assert.Equal(0, exit);
        Assert.Equal("recovery-cli", File.ReadAllText(Path.Combine(layout.Folder, "file.txt")));
        Assert.False(layout.Engine.Platform.Access.LooksLocked(layout.Folder));
    }

    private sealed class Layout : IDisposable
    {
        public Layout()
        {
            Root = Path.Combine(Path.GetTempPath(), "nlock-setup-" + Guid.NewGuid().ToString("N"));
            Folder = Path.Combine(Root, "item");
            Data = Path.Combine(Root, "data");
            Recovery = Path.Combine(Root, "recovery");
            var keyPath = Path.Combine(Root, "Nlock-Recovery.key");
            Directory.CreateDirectory(Folder);
            Engine = new NlockEngine(
                new NlockPaths(Data, Recovery),
                PlatformServices.CreateDefault(),
                kdf: KdfParameters.Testing);
            var first = Engine.BeginFirstRun("master-password", keyPath, Recovery);
            Engine.ConfirmRecoveryFile(keyPath);
            Engine.ConfirmRecoveryCode(first.RecoveryCode);
        }

        public string Root { get; }
        public string Folder { get; }
        public string Data { get; }
        public string Recovery { get; }
        public NlockEngine Engine { get; }

        public string NewFolder(string name)
        {
            var path = Path.Combine(Root, name);
            Directory.CreateDirectory(path);
            return path;
        }

        public void UnlockUnix(string path)
        {
            if (OperatingSystem.IsWindows() || !Directory.Exists(path))
            {
                return;
            }

            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            foreach (var child in Directory.EnumerateFileSystemEntries(path, "*", SearchOption.AllDirectories))
            {
                try
                {
                    if (Directory.Exists(child))
                    {
                        File.SetUnixFileMode(child, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                    }
                    else
                    {
                        File.SetUnixFileMode(child, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                    }
                }
                catch (Exception)
                {
                }
            }
        }

        public void Dispose()
        {
            Engine.Dispose();
            try
            {
                if (!OperatingSystem.IsWindows() && Directory.Exists(Root))
                {
                    foreach (var dir in Directory.EnumerateDirectories(Root, "*", SearchOption.AllDirectories).Prepend(Root))
                    {
                        try
                        {
                            File.SetUnixFileMode(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                        }
                        catch (Exception)
                        {
                        }
                    }
                }

                if (Directory.Exists(Root))
                {
                    Directory.Delete(Root, recursive: true);
                }
            }
            catch (Exception)
            {
            }
        }
    }
}
