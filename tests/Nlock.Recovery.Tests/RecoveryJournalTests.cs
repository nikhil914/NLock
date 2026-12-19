using Nlock.Core;
using Nlock.Crypto.Password;
using Nlock.Journal.Schema;
using Nlock.Platform;
using Nlock.Recovery;

namespace Nlock.Recovery.Tests;

public class RecoveryJournalTests
{
    [Fact]
    public void FolderRestoredByTheCli_StaysUnlockedAfterAppRestart()
    {
        using var t = new Layout();
        var other = t.NewFolder("other");
        var locked = t.Engine.QuickLock(t.Folder, QuickLockAction.Lock);

        Assert.Equal(0, Program.Run(["restore", "--recovery-folder", t.Recovery, "--data-folder", t.Data, "--item", locked.ItemId]));
        t.Engine.QuickLock(other, QuickLockAction.Lock);

        using var restarted = t.NewEngine();
        var report = restarted.Start();
        Assert.DoesNotContain(t.Folder, report.Repaired);
        Assert.False(restarted.Platform.Access.LooksLocked(t.Folder));
        Assert.True(restarted.Platform.Access.LooksLocked(other));
    }

    [Fact]
    public void FolderRestoredByTheCli_StaysUnlockedEvenWhenTheJournalWasNotUpdated()
    {
        using var t = new Layout();
        var other = t.NewFolder("other");
        var locked = t.Engine.QuickLock(t.Folder, QuickLockAction.Lock);

        // No --data-folder pointing at the app's data: the journal keeps saying Locked.
        Assert.Equal(0, Program.Run(["restore", "--recovery-folder", t.Recovery, "--data-folder", Path.Combine(t.Root, "nowhere"), "--item", locked.ItemId]));
        t.Engine.QuickLock(other, QuickLockAction.Lock);

        using var restarted = t.NewEngine();
        restarted.Start();
        Assert.False(restarted.Platform.Access.LooksLocked(t.Folder));
    }

    [Fact]
    public void OneDamagedSnapshot_DoesNotStopTheOthers()
    {
        using var t = new Layout();
        var b = t.NewFolder("b");
        var c = t.NewFolder("c");
        t.Engine.QuickLock(t.Folder, QuickLockAction.Lock);
        t.Engine.QuickLock(b, QuickLockAction.Lock);
        t.Engine.QuickLock(c, QuickLockAction.Lock);
        File.WriteAllText(Path.Combine(t.Recovery, "snapshots", new string('a', 32) + ".json"), "{ broken");

        var exit = Program.Run(["restore", "--recovery-folder", t.Recovery, "--data-folder", t.Data, "--all", "--yes"]);
        Assert.Equal(3, exit);
        Assert.False(t.Engine.Platform.Access.LooksLocked(t.Folder));
        Assert.False(t.Engine.Platform.Access.LooksLocked(b));
        Assert.False(t.Engine.Platform.Access.LooksLocked(c));
        Assert.Equal(3, Program.Run(["list", "--recovery-folder", t.Recovery]));
    }

    [Fact]
    public void RestoreNeedsAnExplicitTarget_AndAllAsksFirst()
    {
        using var t = new Layout();
        t.Engine.QuickLock(t.Folder, QuickLockAction.Lock);

        Assert.Equal(1, Program.Run(["restore", "--recovery-folder", t.Recovery]));
        Assert.Equal(1, Program.Run(["restore", "--recovery-folder", t.Recovery, "--all"], new StringReader("no\n")));
        Assert.True(t.Engine.Platform.Access.LooksLocked(t.Folder));

        Assert.Equal(0, Program.Run(["restore", "--recovery-folder", t.Recovery, "--all"], new StringReader("yes\n")));
        Assert.False(t.Engine.Platform.Access.LooksLocked(t.Folder));
    }

    [Fact]
    public void RestoreRejectsMalformedItemIds()
    {
        using var t = new Layout();
        Assert.Equal(1, Program.Run(["restore", "--recovery-folder", t.Recovery, "--item", "../../etc/passwd"]));
    }

    private sealed class Layout : IDisposable
    {
        public Layout()
        {
            Root = Path.Combine(Path.GetTempPath(), "nlock-rj-" + Guid.NewGuid().ToString("N"));
            Folder = NewFolder("photos");
            Data = Path.Combine(Root, "data");
            Recovery = Path.Combine(Root, "recovery");
            var keyPath = Path.Combine(Root, "Nlock-Recovery.key");
            Engine = NewEngine();
            var first = Engine.BeginFirstRun("master-password", keyPath, Recovery);
            Engine.ConfirmRecoveryFile(keyPath);
            Engine.ConfirmRecoveryCode(first.RecoveryCode);
        }

        public string Root { get; }
        public string Folder { get; }
        public string Data { get; }
        public string Recovery { get; }
        public NlockEngine Engine { get; }

        public NlockEngine NewEngine() => new(
            new NlockPaths(Data, Recovery),
            PlatformServices.CreateDefault(),
            kdf: KdfParameters.Testing);

        public string NewFolder(string name)
        {
            var path = Path.Combine(Root, name);
            Directory.CreateDirectory(path);
            return path;
        }

        public void Dispose()
        {
            Engine.Dispose();
            try
            {
                if (!OperatingSystem.IsWindows())
                {
                    foreach (var dir in Directory.EnumerateDirectories(Root))
                    {
                        File.SetUnixFileMode(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                    }
                }

                Directory.Delete(Root, recursive: true);
            }
            catch (Exception)
            {
            }
        }
    }
}
