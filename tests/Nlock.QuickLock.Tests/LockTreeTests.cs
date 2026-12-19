using System.Runtime.Versioning;
using System.Security.AccessControl;
using Nlock.Crypto.Dpapi;
using Nlock.Journal.Operational;
using Nlock.Journal.Schema;
using Nlock.Journal.Snapshots;
using Nlock.Platform;
using Nlock.Platform.Access;
using Nlock.QuickLock.Locking;
using Nlock.QuickLock.Snapshot;

namespace Nlock.QuickLock.Tests;

public class LockTreeTests
{
    [Fact]
    public void EveryLevelOfADeepTreeIsLocked_AndRestored()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var t = new Layout();
        var deepest = Path.Combine(t.Folder, "a", "b", "c", "d", "e");
        Directory.CreateDirectory(deepest);
        File.WriteAllText(Path.Combine(deepest, "deep.txt"), "deep");
        File.WriteAllText(Path.Combine(t.Folder, "a", "b", "mid.txt"), "mid");

        var snapshot = t.Engine.Lock(t.Folder, QuickLockAction.Lock);
        var modes = PeekModes(t.Folder);
        Assert.Equal(8, modes.Count);
        Assert.All(modes, m => Assert.Equal(UnixFileMode.None, m.Value));

        t.Engine.Unlock(snapshot);
        Assert.Equal("deep", File.ReadAllText(Path.Combine(deepest, "deep.txt")));
        Assert.Equal("mid", File.ReadAllText(Path.Combine(t.Folder, "a", "b", "mid.txt")));
    }

    [Fact]
    public void LockRefusesAFolderWithAnUnreadableSubfolder()
    {
        if (OperatingSystem.IsWindows() || TestHost.IgnoresFilePermissions)
        {
            return;
        }

        using var t = new Layout();
        var closed = Path.Combine(t.Folder, "closed");
        Directory.CreateDirectory(closed);
        File.SetUnixFileMode(closed, UnixFileMode.None);
        try
        {
            Assert.ThrowsAny<UnauthorizedAccessException>(() => t.Engine.Lock(t.Folder, QuickLockAction.Lock));
            Assert.False(t.Platform.Access.LooksLocked(t.Folder));
            Assert.Empty(t.Snapshots.ReadAll());
        }
        finally
        {
            File.SetUnixFileMode(closed, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public void FailedLockIsRolledBack()
    {
        var defaults = PlatformServices.CreateDefault();
        var platform = new PlatformServices(new FailAfterRoot(defaults.Access), defaults.Attributes, defaults.Volumes, defaults.Identity, defaults.Explorer);
        using var t = new Layout(platform);
        File.WriteAllText(Path.Combine(t.Folder, "a.txt"), "a");

        var ex = Assert.Throws<QuickLockException>(() => t.Engine.Lock(t.Folder, QuickLockAction.Lock));
        Assert.Contains("rolled back", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(t.Platform.Access.LooksLocked(t.Folder));
        var record = Assert.Single(t.Snapshots.ReadAll());
        Assert.Equal(ItemState.Unlocked, record.State);
        Assert.False(string.IsNullOrEmpty(record.LastError));
    }

    [WindowsOnlyFact]
    public void WindowsOnly_ExactLockDaclOnRootAndChildren_AndOriginalComesBack()
    {
        if (OperatingSystem.IsWindows())
        {
            RunExactDacl();
        }
    }

    [WindowsOnlyFact]
    public void WindowsOnly_IcaclsBackupFinishesOnALargeTree()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var t = new Layout();
        for (var i = 0; i < 5000; i++)
        {
            File.WriteAllText(Path.Combine(t.Folder, $"f{i:D5}.txt"), "x");
        }

        var started = DateTime.UtcNow;
        var output = IcaclsBackup.Write(t.Folder, Path.Combine(t.Root, "icacls"), Guid.NewGuid().ToString("N"));
        Assert.True(File.Exists(output));
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromMinutes(5));
    }

    [SupportedOSPlatform("windows")]
    private static void RunExactDacl()
    {
        using var t = new Layout(PlatformServices.CreateWindows());
        var child = Path.Combine(t.Folder, "child");
        Directory.CreateDirectory(child);
        var file = Path.Combine(child, "f.txt");
        File.WriteAllText(file, "x");
        var before = new[] { t.Folder, child, file }.Select(SddlOf).ToArray();

        var snapshot = t.Engine.Lock(t.Folder, QuickLockAction.HideAndLock);
        Assert.Equal(LockDacl.DirectorySddl, SddlOf(t.Folder));
        Assert.Equal(LockDacl.DirectorySddl, SddlOf(child));
        Assert.Equal(LockDacl.FileSddl, SddlOf(file));
        var attrs = File.GetAttributes(t.Folder);
        Assert.True(attrs.HasFlag(FileAttributes.Hidden) && attrs.HasFlag(FileAttributes.System));

        t.Engine.Unlock(snapshot);
        var after = new[] { t.Folder, child, file }.Select(SddlOf).ToArray();
        Assert.Equal(before, after);
        Assert.False(File.GetAttributes(t.Folder).HasFlag(FileAttributes.Hidden));
    }

    [SupportedOSPlatform("windows")]
    private static string SddlOf(string path)
    {
        FileSystemSecurity security = Directory.Exists(path)
            ? new DirectoryInfo(path).GetAccessControl(AccessControlSections.Access)
            : new FileInfo(path).GetAccessControl(AccessControlSections.Access);
        return security.GetSecurityDescriptorSddlForm(AccessControlSections.Access);
    }

    /// <summary>
    /// Reads each item's mode top-down, opening each folder just before listing it.
    /// Unlock then puts every mode back from the snapshot.
    /// </summary>
    [UnsupportedOSPlatform("windows")]
    private static Dictionary<string, UnixFileMode> PeekModes(string root)
    {
        var modes = new Dictionary<string, UnixFileMode> { [root] = File.GetUnixFileMode(root) };
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var dir = pending.Pop();
            File.SetUnixFileMode(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            foreach (var entry in Directory.EnumerateFileSystemEntries(dir))
            {
                modes[entry] = File.GetUnixFileMode(entry);
                if (Directory.Exists(entry))
                {
                    pending.Push(entry);
                }
            }
        }

        return modes;
    }

    private sealed class FailAfterRoot(IAccessControlStore inner) : IAccessControlStore
    {
        public bool IsNativeWindowsAcl => inner.IsNativeWindowsAcl;
        public AccessSnapshot Capture(string path) => inner.Capture(path);
        public IReadOnlyList<AccessSnapshot> CaptureTree(string rootPath) => inner.CaptureTree(rootPath);
        public void ApplyLockDacl(string path, bool isDirectory) => inner.ApplyLockDacl(path, isDirectory);

        public void ApplyLockDaclTree(string rootPath)
        {
            inner.ApplyLockDacl(Path.Combine(rootPath, "a.txt"), isDirectory: false);
            throw new IOException("simulated failure half-way");
        }

        public void Restore(AccessSnapshot snapshot) => inner.Restore(snapshot);
        public void RestoreTree(IReadOnlyList<AccessSnapshot> snapshots) => inner.RestoreTree(snapshots);
        public bool LooksLocked(string path) => inner.LooksLocked(path);
    }

    private sealed class Layout : IDisposable
    {
        public Layout(PlatformServices? platform = null)
        {
            Root = Path.Combine(Path.GetTempPath(), "nlock-lt-" + Guid.NewGuid().ToString("N"));
            Folder = Path.Combine(Root, "folder");
            Directory.CreateDirectory(Folder);
            Platform = platform ?? PlatformServices.CreateDefault();
            Snapshots = new SnapshotStore(Path.Combine(Root, "recovery"));
            var data = Path.Combine(Root, "data");
            Engine = new QuickLockEngine(Platform, Snapshots, new OperationalJournal(data, PortableSecretProtector.CreateDefault(data)));
        }

        public string Root { get; }
        public string Folder { get; }
        public PlatformServices Platform { get; }
        public SnapshotStore Snapshots { get; }
        public QuickLockEngine Engine { get; }

        public void Dispose()
        {
            try
            {
                if (!OperatingSystem.IsWindows())
                {
                    Open(Root);
                }

                Directory.Delete(Root, recursive: true);
            }
            catch (Exception)
            {
            }
        }

        [UnsupportedOSPlatform("windows")]
        private static void Open(string dir)
        {
            File.SetUnixFileMode(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            foreach (var child in Directory.EnumerateDirectories(dir))
            {
                Open(child);
            }
        }
    }
}
