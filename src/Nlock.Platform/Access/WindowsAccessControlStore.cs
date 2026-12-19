using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Nlock.Platform.Paths;

namespace Nlock.Platform.Access;

[SupportedOSPlatform("windows")]
public sealed class WindowsAccessControlStore : IAccessControlStore
{
    public bool IsNativeWindowsAcl => true;

    public AccessSnapshot Capture(string path)
    {
        EnsureWindows();
        var full = LongPath.Normalize(path);
        var isDirectory = Directory.Exists(LongPath.WithoutPrefix(full)) || Directory.Exists(path);
        var attributes = (int)File.GetAttributes(full);

        if (isDirectory)
        {
            var info = new DirectoryInfo(full);
            var security = info.GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner);
            var sddl = security.GetSecurityDescriptorSddlForm(AccessControlSections.Access | AccessControlSections.Owner);
            var owner = security.GetOwner(typeof(SecurityIdentifier))?.Value ?? string.Empty;
            return new AccessSnapshot(LongPath.WithoutPrefix(full), true, sddl, owner, attributes);
        }
        else
        {
            var info = new FileInfo(full);
            var security = info.GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner);
            var sddl = security.GetSecurityDescriptorSddlForm(AccessControlSections.Access | AccessControlSections.Owner);
            var owner = security.GetOwner(typeof(SecurityIdentifier))?.Value ?? string.Empty;
            return new AccessSnapshot(LongPath.WithoutPrefix(full), false, sddl, owner, attributes);
        }
    }

    public IReadOnlyList<AccessSnapshot> CaptureTree(string rootPath)
    {
        EnsureWindows();
        var root = LongPath.WithoutPrefix(LongPath.Normalize(rootPath));
        var list = new List<AccessSnapshot> { Capture(root) };
        foreach (var child in EnumerateNoFollow(root))
        {
            list.Add(Capture(child));
        }

        return list;
    }

    public void ApplyLockDacl(string path, bool isDirectory)
    {
        EnsureWindows();
        var full = LongPath.Normalize(path);
        var sddl = LockDacl.For(isDirectory);
        if (isDirectory)
        {
            var info = new DirectoryInfo(full);
            var security = new DirectorySecurity();
            security.SetSecurityDescriptorSddlForm(sddl, AccessControlSections.Access);
            info.SetAccessControl(security);
        }
        else
        {
            var info = new FileInfo(full);
            var security = new FileSecurity();
            security.SetSecurityDescriptorSddlForm(sddl, AccessControlSections.Access);
            info.SetAccessControl(security);
        }
    }

    public void ApplyLockDaclTree(string rootPath)
    {
        EnsureWindows();
        var root = LongPath.WithoutPrefix(LongPath.Normalize(rootPath));
        // Children first: after the root deny ACE, the unelevated owner cannot list the folder.
        foreach (var child in EnumerateNoFollow(root))
        {
            ApplyLockDacl(child, Directory.Exists(child));
        }

        ApplyLockDacl(root, isDirectory: true);
    }

    public void Restore(AccessSnapshot snapshot)
    {
        EnsureWindows();
        var full = LongPath.Normalize(snapshot.Path);
        if (snapshot.IsDirectory)
        {
            var info = new DirectoryInfo(full);
            var security = new DirectorySecurity();
            security.SetSecurityDescriptorSddlForm(snapshot.Sddl, AccessControlSections.Access | AccessControlSections.Owner);
            info.SetAccessControl(security);
        }
        else
        {
            var info = new FileInfo(full);
            var security = new FileSecurity();
            security.SetSecurityDescriptorSddlForm(snapshot.Sddl, AccessControlSections.Access | AccessControlSections.Owner);
            info.SetAccessControl(security);
        }
    }

    public void RestoreTree(IReadOnlyList<AccessSnapshot> snapshots)
    {
        EnsureWindows();
        // Root first so WRITE_DAC on the owner can reopen traversal, then children.
        foreach (var snapshot in snapshots.OrderBy(s => s.Path.Count(c => c == Path.DirectorySeparatorChar || c == '\\')))
        {
            if (File.Exists(snapshot.Path) || Directory.Exists(snapshot.Path))
            {
                Restore(snapshot);
            }
        }
    }

    public bool LooksLocked(string path)
    {
        EnsureWindows();
        try
        {
            var snap = Capture(path);
            return snap.Sddl.Contains("(D;", StringComparison.Ordinal)
                && snap.Sddl.Contains(";;;WD)", StringComparison.Ordinal)
                && snap.Sddl.Contains(";;;BA)", StringComparison.Ordinal);
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
    }

    private static IEnumerable<string> EnumerateNoFollow(string root)
    {
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var current = pending.Pop();
            IEnumerable<string> entries;
            try
            {
                entries = Directory.EnumerateFileSystemEntries(current);
            }
            catch (UnauthorizedAccessException)
            {
                continue;
            }

            foreach (var entry in entries)
            {
                yield return entry;
                if (Directory.Exists(entry) && !IsReparsePoint(entry))
                {
                    pending.Push(entry);
                }
            }
        }
    }

    private static bool IsReparsePoint(string path)
    {
        try
        {
            return File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);
        }
        catch (IOException)
        {
            return true;
        }
    }

    private static void EnsureWindows()
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("NTFS ACL APIs require Windows.");
        }
    }
}
