using System.Runtime.Versioning;
using Nlock.Platform.Paths;

namespace Nlock.Platform.Access;

/// <summary>
/// Unix stand-in for NTFS DACLs: snapshot stores mode bits; lock applies mode 000
/// so listing fails; restore puts the original mode back. Owner can always chmod,
/// which is the portable analog of owner WRITE_DAC.
/// </summary>
[UnsupportedOSPlatform("windows")]
public sealed class PortableAccessControlStore : IAccessControlStore
{
    public bool IsNativeWindowsAcl => false;

    public AccessSnapshot Capture(string path)
    {
        var full = LongPath.Normalize(path);
        var isDirectory = Directory.Exists(full);
        var attributes = (int)File.GetAttributes(full);
        var mode = ReadMode(full);
        return new AccessSnapshot(full, isDirectory, $"unix:{Convert.ToInt32(mode):D4}", OwnerSid: "portable-owner", attributes);
    }

    public IReadOnlyList<AccessSnapshot> CaptureTree(string rootPath)
    {
        var root = LongPath.Normalize(rootPath);
        var list = new List<AccessSnapshot> { Capture(root) };
        foreach (var child in TreeWalker.List(root))
        {
            list.Add(Capture(child.Path));
        }

        return list;
    }

    public void ApplyLockDacl(string path, bool isDirectory)
    {
        var full = LongPath.Normalize(path);
        WriteMode(full, UnixFileMode.None);
        if (ReadMode(full) != UnixFileMode.None)
        {
            throw new IOException("Lock did not stick on " + full);
        }
    }

    public void ApplyLockDaclTree(string rootPath)
    {
        var root = LongPath.Normalize(rootPath);
        var entries = TreeWalker.List(root);
        foreach (var entry in TreeWalker.DeepestFirst(entries))
        {
            ApplyLockDacl(entry.Path, entry.IsDirectory);
        }

        ApplyLockDacl(root, isDirectory: true);
    }

    public void Restore(AccessSnapshot snapshot)
    {
        var mode = ParseMode(snapshot.Sddl);
        WriteMode(snapshot.Path, mode);
    }

    public void RestoreTree(IReadOnlyList<AccessSnapshot> snapshots)
    {
        var failures = new List<(string, string)>();
        foreach (var snapshot in snapshots.OrderBy(s => s.Path.Count(c => c == Path.DirectorySeparatorChar)))
        {
            try
            {
                if (File.Exists(snapshot.Path) || Directory.Exists(snapshot.Path))
                {
                    Restore(snapshot);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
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
        try
        {
            return ReadMode(LongPath.Normalize(path)) == UnixFileMode.None;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
    }

    [UnsupportedOSPlatform("windows")]
    private static UnixFileMode ReadMode(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException();
        }

        return File.GetUnixFileMode(path);
    }

    [UnsupportedOSPlatform("windows")]
    private static void WriteMode(string path, UnixFileMode mode)
    {
        if (OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException();
        }

        File.SetUnixFileMode(path, mode);
    }

    private static UnixFileMode ParseMode(string sddl)
    {
        if (!sddl.StartsWith("unix:", StringComparison.Ordinal))
        {
            throw new InvalidDataException("Portable snapshot is missing Unix mode bits.");
        }

        var value = Convert.ToInt32(sddl["unix:".Length..], 10);
        return (UnixFileMode)value;
    }
}
