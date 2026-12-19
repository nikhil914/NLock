using Nlock.Core.Policy;
using Nlock.Journal.Schema;
using Nlock.Platform;

namespace Nlock.Core.Tests;

public class LockSafetyTests
{
    [Fact]
    public void RefusesParentOfRecoveryAndDataFolders()
    {
        using var t = new TestEngine();
        var ex = Assert.Throws<InvalidOperationException>(() => t.Engine.QuickLock(t.Root));
        Assert.Contains("refuses", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.True(Directory.Exists(Path.Combine(t.Recovery, "snapshots")));
        Assert.Empty(t.Engine.ListItems());
    }

    [Fact]
    public void RefusesFoldersInsideNlockFolders()
    {
        using var t = new TestEngine();
        var insideData = Path.Combine(t.Data, "inner");
        var insideRecovery = Path.Combine(t.Recovery, "inner");
        Directory.CreateDirectory(insideData);
        Directory.CreateDirectory(insideRecovery);
        Assert.Throws<InvalidOperationException>(() => t.Engine.QuickLock(insideData));
        Assert.Throws<InvalidOperationException>(() => t.Engine.QuickLock(insideRecovery));
    }

    [Fact]
    public void RefusesAppDataItsParentsAndItsChildren()
    {
        using var t = new TestEngine();
        var policy = new PathPolicy(PlatformServices.CreateDefault(), new NlockPaths(t.Data, t.Recovery));
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        Assert.False(string.IsNullOrWhiteSpace(local));
        Assert.NotNull(policy.RefusalReason(local));
        Assert.NotNull(policy.RefusalReason(Path.Combine(local, "SomeApp")));
        var parent = Path.GetDirectoryName(local);
        if (!string.IsNullOrEmpty(parent))
        {
            Assert.NotNull(policy.RefusalReason(parent));
        }

        Assert.NotNull(policy.RefusalReason(Path.GetPathRoot(t.Folder)!));
    }

    [Fact]
    public void RefusesFoldersInsideCloudSyncRoots()
    {
        using var t = new TestEngine();
        var policy = new PathPolicy(PlatformServices.CreateDefault(), new NlockPaths(t.Data, t.Recovery));
        var oneDrive = Path.Combine(t.Root, "OneDrive");
        Directory.CreateDirectory(Path.Combine(oneDrive, "Photos"));
        var previous = Environment.GetEnvironmentVariable("OneDriveConsumer");
        try
        {
            Environment.SetEnvironmentVariable("OneDriveConsumer", oneDrive);
            Assert.NotNull(policy.RefusalReason(Path.Combine(oneDrive, "Photos")));
            Assert.Null(policy.RefusalReason(t.Folder));
        }
        finally
        {
            Environment.SetEnvironmentVariable("OneDriveConsumer", previous);
        }
    }

    [Fact]
    public void RefusesSecondLockOfTheSameFolder()
    {
        using var t = new TestEngine();
        File.WriteAllText(Path.Combine(t.Folder, "a.txt"), "x");
        var first = t.Engine.QuickLock(t.Folder, QuickLockAction.Lock);
        var ex = Assert.Throws<InvalidOperationException>(() => t.Engine.QuickLock(t.Folder, QuickLockAction.Lock));
        Assert.Contains("already", ex.Message, StringComparison.OrdinalIgnoreCase);

        t.Engine.UnlockWithPassword(t.Folder, TestEngine.Password);
        Assert.Equal("x", File.ReadAllText(Path.Combine(t.Folder, "a.txt")));

        using var restarted = t.NewEngine();
        restarted.Start();
        Assert.False(restarted.Platform.Access.LooksLocked(t.Folder));
        Assert.Equal(ItemState.Unlocked, t.Engine.Snapshots.Read(first.ItemId).State);
    }

    [Fact]
    public void FolderCanBeLockedAgainAfterUnlock()
    {
        using var t = new TestEngine();
        t.Engine.QuickLock(t.Folder, QuickLockAction.Lock);
        t.Engine.UnlockWithPassword(t.Folder, TestEngine.Password);
        var again = t.Engine.QuickLock(t.Folder, QuickLockAction.Lock);
        Assert.Equal(ItemState.Locked, again.State);
        t.Engine.UnlockWithPassword(t.Folder, TestEngine.Password);
        Assert.False(t.Engine.Platform.Access.LooksLocked(t.Folder));
    }

    [Fact]
    public void SecondFirstRunIsRefusedAndKeepsThePassword()
    {
        using var t = new TestEngine();
        t.Engine.QuickLock(t.Folder, QuickLockAction.Lock);
        Assert.Throws<InvalidOperationException>(() =>
            t.Engine.BeginFirstRun("someone-else", Path.Combine(t.Root, "other.key"), t.Recovery));
        Assert.True(t.Engine.GateOpen);
        Assert.Throws<UnauthorizedAccessException>(() => t.Engine.UnlockWithPassword(t.Folder, "someone-else"));
        t.Engine.UnlockWithPassword(t.Folder, TestEngine.Password);
    }

    [Fact]
    public void ChangePasswordNeedsTheCurrentPassword()
    {
        using var t = new TestEngine();
        t.Engine.QuickLock(t.Folder, QuickLockAction.Lock);
        Assert.Throws<UnauthorizedAccessException>(() => t.Engine.ChangePassword("wrong", "new-password"));
        t.Engine.ChangePassword(TestEngine.Password, "new-password");
        Assert.Throws<UnauthorizedAccessException>(() => t.Engine.UnlockWithPassword(t.Folder, TestEngine.Password));
        t.Engine.UnlockWithPassword(t.Folder, "new-password");
    }
}
