namespace Nlock.Platform.Access;

public sealed record TreeEntry(string Path, bool IsDirectory, int Depth);

public static class TreeWalker
{
    /// <summary>
    /// Lists everything under <paramref name="root"/> (not the root itself) before anything
    /// changes. Links and junctions are left out: changing them would change their target,
    /// which can sit outside the folder. A folder that can't be listed
    /// fails the walk, because a lock that skips it would leave its contents open.
    /// </summary>
    public static IReadOnlyList<TreeEntry> List(string root)
    {
        var result = new List<TreeEntry>();
        var pending = new Stack<(string Path, int Depth)>();
        pending.Push((root, 0));
        while (pending.Count > 0)
        {
            var (current, depth) = pending.Pop();
            IEnumerable<FileSystemInfo> entries;
            try
            {
                entries = new DirectoryInfo(current).EnumerateFileSystemInfos().ToList();
            }
            catch (UnauthorizedAccessException ex)
            {
                throw new UnauthorizedAccessException(
                    $"Can't read '{current}'. Quick Lock needs access to every item inside the folder.", ex);
            }

            foreach (var entry in entries)
            {
                if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    continue;
                }

                var isDirectory = entry.Attributes.HasFlag(FileAttributes.Directory);
                result.Add(new TreeEntry(entry.FullName, isDirectory, depth + 1));
                if (isDirectory)
                {
                    pending.Push((entry.FullName, depth + 1));
                }
            }
        }

        return result;
    }

    /// <summary>Deepest items first, so a folder is changed only after everything inside it.</summary>
    public static IEnumerable<TreeEntry> DeepestFirst(IReadOnlyList<TreeEntry> entries) =>
        entries.OrderByDescending(e => e.Depth);
}

/// <summary>Some items could not be restored; the rest were.</summary>
public sealed class AccessRestoreException : Exception
{
    public AccessRestoreException(IReadOnlyList<(string Path, string Error)> failures)
        : base($"{failures.Count} item(s) could not be restored. First: {failures[0].Path}: {failures[0].Error}")
    {
        Failures = failures;
    }

    public IReadOnlyList<(string Path, string Error)> Failures { get; }
}
