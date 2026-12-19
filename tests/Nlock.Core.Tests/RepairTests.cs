using Nlock.Crypto.Password;
using Nlock.Journal.Schema;
using Nlock.Platform;
using Nlock.Platform.Access;

namespace Nlock.Core.Tests;

public class RepairTests
{
    [Fact]
    public void FailedUnlock_IsRecorded_StartReportsIt_AndRepairRestores()
    {
        using var t = new TestEngine();
        File.WriteAllText(Path.Combine(t.Folder, "a.txt"), "x");
        var locked = t.Engine.QuickLock(t.Folder, QuickLockAction.Lock);

        var defaults = PlatformServices.CreateDefault();
        var broken = new PlatformServices(
            new FailingRestoreStore(defaults.Access), defaults.Attributes, defaults.Volumes, defaults.Identity, defaults.Explorer);
        using (var engine = new NlockEngine(new NlockPaths(t.Data, t.Recovery), broken, kdf: KdfParameters.Testing))
        {
            Assert.Throws<Nlock.QuickLock.QuickLockException>(() => engine.UnlockWithPassword(t.Folder, TestEngine.Password));
            var record = engine.Snapshots.Read(locked.ItemId);
            Assert.Equal(ItemState.FailedNeedsRepair, record.State);
            Assert.False(string.IsNullOrEmpty(record.LastError));

            var report = engine.Start();
            Assert.Contains(t.Folder, report.NeedsAttention);
        }

        using var fixedEngine = t.NewEngine();
        var healed = fixedEngine.Start();
        Assert.Contains(t.Folder, healed.Repaired);
        Assert.False(fixedEngine.Platform.Access.LooksLocked(t.Folder));
        Assert.Equal("x", File.ReadAllText(Path.Combine(t.Folder, "a.txt")));
        Assert.Equal(ItemState.Unlocked, fixedEngine.Snapshots.Read(locked.ItemId).State);
    }

    [Fact]
    public void Repair_UnlocksFailedNeedsRepair()
    {
        using var t = new TestEngine();
        File.WriteAllText(Path.Combine(t.Folder, "a.txt"), "x");
        var locked = t.Engine.QuickLock(t.Folder, QuickLockAction.Lock);
        locked.State = ItemState.FailedNeedsRepair;
        t.Engine.Snapshots.Write(locked);

        t.Engine.Repair(locked.ItemId);
        Assert.False(t.Engine.Platform.Access.LooksLocked(t.Folder));
        Assert.Equal(ItemState.Unlocked, t.Engine.Snapshots.Read(locked.ItemId).State);
    }

    [Fact]
    public void Start_DoesNotThrow_WhenTheRecoveryFolderIsUnwritable()
    {
        if (OperatingSystem.IsWindows() || TestHost.IgnoresFilePermissions)
        {
            return;
        }

        using var t = new TestEngine();
        var locked = t.Engine.QuickLock(t.Folder, QuickLockAction.Lock);
        locked.State = ItemState.LockIntent;
        t.Engine.Snapshots.Write(locked);
        var snapshots = Path.Combine(t.Recovery, "snapshots");
        File.SetUnixFileMode(snapshots, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            using var engine = t.NewEngine();
            var report = engine.Start();
            Assert.NotNull(report);
        }
        finally
        {
            File.SetUnixFileMode(snapshots, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public void OrphanedItem_CanBeRelinkedToItsNewFolder()
    {
        using var t = new TestEngine();
        var locked = t.Engine.QuickLock(t.Folder, QuickLockAction.Lock);
        var moved = Path.Combine(t.Root, "moved-photos");
        Directory.Move(t.Folder, moved);

        var report = t.Engine.Start();
        Assert.Contains(t.Folder, report.Orphaned);
        Assert.Equal(ItemState.Orphaned, t.Engine.Snapshots.Read(locked.ItemId).State);

        var relinked = t.Engine.Relink(locked.ItemId, moved);
        Assert.Equal(moved, relinked.Path);
        t.Engine.UnlockWithPassword(moved, TestEngine.Password);
        Assert.Equal(ItemState.Unlocked, t.Engine.Snapshots.Read(locked.ItemId).State);
    }

    private sealed class FailingRestoreStore(IAccessControlStore inner) : IAccessControlStore
    {
        public bool IsNativeWindowsAcl => inner.IsNativeWindowsAcl;
        public AccessSnapshot Capture(string path) => inner.Capture(path);
        public IReadOnlyList<AccessSnapshot> CaptureTree(string rootPath) => inner.CaptureTree(rootPath);
        public void ApplyLockDacl(string path, bool isDirectory) => inner.ApplyLockDacl(path, isDirectory);
        public void ApplyLockDaclTree(string rootPath) => inner.ApplyLockDaclTree(rootPath);
        public void Restore(AccessSnapshot snapshot) => throw new UnauthorizedAccessException("simulated restore failure");
        public void RestoreTree(IReadOnlyList<AccessSnapshot> snapshots) => throw new UnauthorizedAccessException("simulated restore failure");
        public bool LooksLocked(string path) => inner.LooksLocked(path);
    }
}
