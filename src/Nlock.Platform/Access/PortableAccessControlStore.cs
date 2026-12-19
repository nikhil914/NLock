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
        foreach (var child in EnumerateNoFollow(root))
        {
            list.Add(Capture(child));
        }

        return list;
    }

    public void ApplyLockDacl(string path, bool isDirectory)
    {
        WriteMode(LongPath.Normalize(path), UnixFileMode.None);
    }

    public void ApplyLockDaclTree(string rootPath)
    {
        var root = LongPath.Normalize(rootPath);
        foreach (var child in EnumerateNoFollow(root))
        {
            ApplyLockDacl(child, Directory.Exists(child));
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
        foreach (var snapshot in snapshots.OrderBy(s => s.Path.Count(c => c == Path.DirectorySeparatorChar)))
        {
            if (File.Exists(snapshot.Path) || Directory.Exists(snapshot.Path))
            {
                Restore(snapshot);
            }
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
                var attr = File.GetAttributes(entry);
                if (attr.HasFlag(FileAttributes.ReparsePoint) || attr.HasFlag(FileAttributes.Directory) && IsSymlink(entry))
                {
                    yield return entry;
                    continue;
                }

                yield return entry;
                if (attr.HasFlag(FileAttributes.Directory))
                {
                    pending.Push(entry);
                }
            }
        }
    }

    private static bool IsSymlink(string path)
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
}
