using Nlock.Platform;
using Nlock.Platform.Paths;

namespace Nlock.Core.Policy;

public sealed class PathPolicy
{
    private readonly PlatformServices _platform;
    private readonly NlockPaths _paths;

    public PathPolicy(PlatformServices platform, NlockPaths paths)
    {
        _platform = platform;
        _paths = paths;
    }

    public void EnsureCanQuickLock(string folderPath)
    {
        var full = Path.GetFullPath(folderPath);
        if (!Directory.Exists(full))
        {
            throw new InvalidOperationException("Folder does not exist.");
        }

        if (IsRefused(full))
        {
            throw new InvalidOperationException("Quick Lock refuses this path: " + full);
        }

        var attr = File.GetAttributes(full);
        if (attr.HasFlag(FileAttributes.ReparsePoint))
        {
            throw new InvalidOperationException("Quick Lock refuses a junction or reparse point unless the user confirms. Confirmation is a UI step.");
        }

        if (full.StartsWith(@"\\", StringComparison.Ordinal) && OperatingSystem.IsWindows())
        {
            throw new InvalidOperationException("Network shares are out of scope for Quick Lock.");
        }

        var volume = _platform.Volumes.Inspect(full);
        if (!volume.SupportsAcls)
        {
            throw new InvalidOperationException(
                $"Quick Lock requires NTFS or ReFS with ACLs. Volume format is {volume.Format}.");
        }
    }

    public bool IsRefused(string full)
    {
        var normalized = NormalizeForCompare(full);
        var roots = new[]
        {
            Path.GetPathRoot(full),
            KnownFolders.UserProfile,
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            KnownFolders.Documents,
            Path.Combine(KnownFolders.UserProfile, "Downloads"),
            _paths.DataDirectory,
            _paths.RecoveryFolder,
            KnownFolders.DefaultVaultDirectory
        };

        foreach (var root in roots)
        {
            if (string.IsNullOrWhiteSpace(root))
            {
                continue;
            }

            if (string.Equals(normalized, NormalizeForCompare(root), StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        var name = Path.GetFileName(normalized);
        if (name.Equals("$Recycle.Bin", StringComparison.OrdinalIgnoreCase)
            || name.Equals("System Volume Information", StringComparison.OrdinalIgnoreCase)
            || name.Equals("Recycle Bin", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (IsUnder(normalized, _paths.DataDirectory) || IsUnder(normalized, _paths.RecoveryFolder))
        {
            return true;
        }

        return false;
    }

    private static bool IsUnder(string path, string parent)
    {
        var prefix = NormalizeForCompare(parent);
        if (!prefix.EndsWith(Path.DirectorySeparatorChar))
        {
            prefix += Path.DirectorySeparatorChar;
        }

        return path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(path, NormalizeForCompare(parent), StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeForCompare(string path)
    {
        var full = Path.GetFullPath(path);
        var root = Path.GetPathRoot(full);
        if (!string.IsNullOrEmpty(root) && string.Equals(full, root, StringComparison.OrdinalIgnoreCase))
        {
            return root;
        }

        return full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }
}
