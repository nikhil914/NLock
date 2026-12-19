using Nlock.Platform.Paths;

namespace Nlock.Platform.Identity;

public sealed class PortableFileIdentity : IFileIdentity
{
    public FileIdentity Read(string path)
    {
        var full = LongPath.Normalize(path);
        var info = new FileInfo(full);
        if (!info.Exists && !Directory.Exists(full))
        {
            throw new FileNotFoundException("Path not found.", full);
        }

        // Inode is not exposed by the BCL; mix path hash with timestamps as a stable-enough id for tests.
        var stamp = Directory.Exists(full)
            ? Directory.GetCreationTimeUtc(full).Ticks
            : info.CreationTimeUtc.Ticks;
        var hash = (ulong)HashCode.Combine(full, stamp);
        return new FileIdentity(1, hash);
    }

    // Locked folders deny listing; skip them instead of failing the whole search.
    private static readonly EnumerationOptions SearchOptions = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint
    };

    public string? FindById(string searchRoot, FileIdentity identity)
    {
        if (!Directory.Exists(searchRoot))
        {
            return null;
        }

        foreach (var candidate in Directory.EnumerateFileSystemEntries(searchRoot, "*", SearchOptions))
        {
            try
            {
                var found = Read(candidate);
                if (found.FileId == identity.FileId)
                {
                    return candidate;
                }
            }
            catch (IOException)
            {
            }
        }

        return null;
    }
}
