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
        FileSystemSecurity security = isDirectory
            ? new DirectoryInfo(full).GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner)
            : new FileInfo(full).GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner);
        var sddl = security.GetSecurityDescriptorSddlForm(AccessControlSections.Access | AccessControlSections.Owner);
        var owner = security.GetOwner(typeof(SecurityIdentifier))?.Value ?? string.Empty;
        return new AccessSnapshot(LongPath.WithoutPrefix(full), isDirectory, sddl, owner, attributes);
    }

    public IReadOnlyList<AccessSnapshot> CaptureTree(string rootPath)
    {
        EnsureWindows();
        var root = LongPath.WithoutPrefix(LongPath.Normalize(rootPath));
        var list = new List<AccessSnapshot> { Capture(root) };
        foreach (var child in TreeWalker.List(root))
        {
            list.Add(Capture(child.Path));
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
            var security = new DirectorySecurity();
            security.SetSecurityDescriptorSddlForm(sddl, AccessControlSections.Access);
            new DirectoryInfo(full).SetAccessControl(security);
        }
        else
        {
            var security = new FileSecurity();
            security.SetSecurityDescriptorSddlForm(sddl, AccessControlSections.Access);
            new FileInfo(full).SetAccessControl(security);
        }

        if (!HasLockDacl(full, isDirectory))
        {
            throw new IOException("Lock did not stick on " + LongPath.WithoutPrefix(full));
        }
    }

    public void ApplyLockDaclTree(string rootPath)
    {
        EnsureWindows();
        var root = LongPath.WithoutPrefix(LongPath.Normalize(rootPath));

        // Listed before any change: once a folder denies listing, its contents can't be enumerated.
        var entries = TreeWalker.List(root);
        foreach (var entry in TreeWalker.DeepestFirst(entries))
        {
            ApplyLockDacl(entry.Path, entry.IsDirectory);
        }

        ApplyLockDacl(root, isDirectory: true);
    }

    /// <summary>
    /// Puts the saved DACL back. The owner is written only when it changed, and a refused
    /// owner change (an unelevated user can't hand ownership to Administrators or another
    /// account) does not stop the DACL restore.
    /// </summary>
    public void Restore(AccessSnapshot snapshot)
    {
        EnsureWindows();
        var full = LongPath.Normalize(snapshot.Path);
        FileSystemSecurity security = snapshot.IsDirectory ? new DirectorySecurity() : new FileSecurity();
        security.SetSecurityDescriptorSddlForm(snapshot.Sddl, AccessControlSections.Access);
        SetAccess(full, snapshot.IsDirectory, security);

        if (string.IsNullOrEmpty(snapshot.OwnerSid))
        {
            return;
        }

        var current = ReadOwner(full, snapshot.IsDirectory);
        if (string.Equals(current, snapshot.OwnerSid, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        try
        {
            FileSystemSecurity ownerOnly = snapshot.IsDirectory ? new DirectorySecurity() : new FileSecurity();
            ownerOnly.SetOwner(new SecurityIdentifier(snapshot.OwnerSid));
            SetAccess(full, snapshot.IsDirectory, ownerOnly);
        }
        catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException or PrivilegeNotHeldException)
        {
            // Access is back; ownership stays with the current owner.
        }
    }

    public void RestoreTree(IReadOnlyList<AccessSnapshot> snapshots)
    {
        EnsureWindows();
        var failures = new List<(string, string)>();

        // Root first so WRITE_DAC on the owner can reopen traversal, then children.
        foreach (var snapshot in snapshots.OrderBy(s => s.Path.Count(c => c == Path.DirectorySeparatorChar || c == '\\')))
        {
            try
            {
                if (File.Exists(snapshot.Path) || Directory.Exists(snapshot.Path))
                {
                    Restore(snapshot);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
            {
                failures.Add((snapshot.Path, ex.Message));
            }
        }

        if (failures.Count > 0)
        {
            throw new AccessRestoreException(failures);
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

    private static bool HasLockDacl(string full, bool isDirectory)
    {
        FileSystemSecurity security = isDirectory
            ? new DirectoryInfo(full).GetAccessControl(AccessControlSections.Access)
            : new FileInfo(full).GetAccessControl(AccessControlSections.Access);
        return security.AreAccessRulesProtected
            && security.GetSecurityDescriptorSddlForm(AccessControlSections.Access)
                .Contains("(D;", StringComparison.Ordinal);
    }

    private static string ReadOwner(string full, bool isDirectory)
    {
        FileSystemSecurity security = isDirectory
            ? new DirectoryInfo(full).GetAccessControl(AccessControlSections.Owner)
            : new FileInfo(full).GetAccessControl(AccessControlSections.Owner);
        return security.GetOwner(typeof(SecurityIdentifier))?.Value ?? string.Empty;
    }

    private static void SetAccess(string full, bool isDirectory, FileSystemSecurity security)
    {
        if (isDirectory)
        {
            new DirectoryInfo(full).SetAccessControl((DirectorySecurity)security);
        }
        else
        {
            new FileInfo(full).SetAccessControl((FileSecurity)security);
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
