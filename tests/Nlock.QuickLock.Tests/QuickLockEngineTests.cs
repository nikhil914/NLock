using Nlock.Crypto.Dpapi;
using Nlock.Journal.Operational;
using Nlock.Journal.Schema;
using Nlock.Journal.Snapshots;
using Nlock.Platform;
using Nlock.QuickLock.Locking;
using Nlock.QuickLock.Restore;

namespace Nlock.QuickLock.Tests;

public class QuickLockEngineTests
{
    [Fact]
    public void SnapshotIsWrittenBeforeLock_AndPasswordFreeRestoreWorks()
    {
        using var fx = new Fixture();
        File.WriteAllText(Path.Combine(fx.Folder, "note.txt"), "plaintext stays");
        Directory.CreateDirectory(Path.Combine(fx.Folder, "child"));
        File.WriteAllText(Path.Combine(fx.Folder, "child", "nested.txt"), "nested");

        var snapshot = fx.Engine.Lock(fx.Folder, QuickLockAction.HideAndLock);
        Assert.Equal(ItemState.Locked, snapshot.State);
        Assert.True(File.Exists(fx.Snapshots.SnapshotPath(snapshot.ItemId)));
        Assert.True(fx.Platform.Access.LooksLocked(fx.Folder));
        Assert.True(fx.Platform.Attributes.Get(fx.Folder).HasFlag(FileAttributes.Hidden));
        Assert.True(fx.Platform.Attributes.Get(fx.Folder).HasFlag(FileAttributes.System));

        if (!TestHost.IgnoresFilePermissions)
        {
            Assert.ThrowsAny<Exception>(() => Directory.GetFileSystemEntries(fx.Folder));
        }

        var restore = new PasswordFreeRestore(fx.Platform, fx.Snapshots);
        restore.RestoreItem(snapshot.ItemId);

        Assert.False(fx.Platform.Access.LooksLocked(fx.Folder));
        Assert.Equal("plaintext stays", File.ReadAllText(Path.Combine(fx.Folder, "note.txt")));
        Assert.Equal("nested", File.ReadAllText(Path.Combine(fx.Folder, "child", "nested.txt")));
        Assert.False(fx.Platform.Attributes.Get(fx.Folder).HasFlag(FileAttributes.Hidden));
    }

    [Fact]
    public void HideOnly_SetsHiddenSystem_WithoutDeny()
    {
        using var fx = new Fixture();
        var snapshot = fx.Engine.Lock(fx.Folder, QuickLockAction.Hide);
        Assert.True(fx.Platform.Attributes.Get(fx.Folder).HasFlag(FileAttributes.Hidden | FileAttributes.System));
        Assert.False(fx.Platform.Access.LooksLocked(fx.Folder));
        fx.Engine.Unlock(snapshot);
        Assert.False(fx.Platform.Attributes.Get(fx.Folder).HasFlag(FileAttributes.Hidden));
    }

    [WindowsOnlyFact]
    public void WindowsOnly_NativeAclAndAttributes()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var fx = new Fixture(CreateWindowsPlatform());
        var snapshot = fx.Engine.Lock(fx.Folder, QuickLockAction.HideAndLock);
        var attrs = File.GetAttributes(fx.Folder);
        Assert.True(attrs.HasFlag(FileAttributes.Hidden));
        Assert.True(attrs.HasFlag(FileAttributes.System));
        fx.Engine.Unlock(snapshot);
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static PlatformServices CreateWindowsPlatform() => PlatformServices.CreateWindows();

    private sealed class Fixture : IDisposable
    {
        public Fixture(PlatformServices? platform = null)
        {
            Root = Path.Combine(Path.GetTempPath(), "nlock-ql-" + Guid.NewGuid().ToString("N"));
            Folder = Path.Combine(Root, "folder");
            Data = Path.Combine(Root, "data");
            Recovery = Path.Combine(Root, "recovery");
            Directory.CreateDirectory(Folder);
            Directory.CreateDirectory(Data);
            Directory.CreateDirectory(Recovery);
            Platform = platform ?? PlatformServices.CreateDefault();
            Snapshots = new SnapshotStore(Recovery);
            var protector = PortableSecretProtector.CreateDefault(Data);
            Journal = new OperationalJournal(Data, protector);
            Engine = new QuickLockEngine(Platform, Snapshots, Journal);
        }

        public string Root { get; }
        public string Folder { get; }
        public string Data { get; }
        public string Recovery { get; }
        public PlatformServices Platform { get; }
        public SnapshotStore Snapshots { get; }
        public OperationalJournal Journal { get; }
        public QuickLockEngine Engine { get; }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(Folder))
                {
                    try
                    {
                        Platform.Access.RestoreTree(Platform.Access.CaptureTree(Folder));
                    }
                    catch (Exception)
                    {
                        try
                        {
                            if (!OperatingSystem.IsWindows())
                            {
                                File.SetUnixFileMode(Folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                            }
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
