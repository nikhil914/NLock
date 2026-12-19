using Nlock.Platform;
using Nlock.Platform.Paths;

namespace Nlock.Core.Policy;

public sealed class PathPolicy
{
    private static readonly string[] RefusedNames =
    [
        "$Recycle.Bin",
        "System Volume Information",
        "Recycle Bin",
        "$RECYCLE.BIN"
    ];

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

        var reason = RefusalReason(full);
        if (reason is not null)
        {
            throw new InvalidOperationException("Quick Lock refuses this path: " + full + ". " + reason);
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
        if (!volume.IsLocalFixed)
        {
            throw new InvalidOperationException(
                $"Quick Lock only works on local fixed drives. This folder is on a {volume.DriveType} drive.");
        }

        if (!volume.SupportsAcls)
        {
            throw new InvalidOperationException(
                $"Quick Lock requires NTFS or ReFS with ACLs. Volume format is {volume.Format}.");
        }
    }

    public bool IsRefused(string full) => RefusalReason(Path.GetFullPath(full)) is not null;

    /// <summary>
    /// Returns why a folder may not be locked, or null when it may.
    /// </summary>
    public string? RefusalReason(string full)
    {
        var target = NormalizeForCompare(full);
        var root = Path.GetPathRoot(target);
        if (!string.IsNullOrEmpty(root) && SamePath(target, root))
        {
            return "Drive roots can't be locked.";
        }

        foreach (var segment in target.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
        {
            if (RefusedNames.Any(n => segment.Equals(n, StringComparison.OrdinalIgnoreCase)))
            {
                return "System recycle and volume folders can't be locked.";
            }
        }

        // Refused when the target is the zone, inside it, or contains it.
        foreach (var zone in NoGoZones())
        {
            if (SamePath(target, zone) || IsUnder(target, zone) || IsUnder(zone, target))
            {
                return "It is, contains, or sits inside a system, app, cloud-sync or Nlock folder.";
            }
        }

        // Refused when the target is the folder itself or contains it; subfolders are fine.
        foreach (var container in ContainerFolders())
        {
            if (SamePath(target, container) || IsUnder(container, target))
            {
                return "Lock a folder inside it instead.";
            }
        }

        if (OperatingSystem.IsWindows())
        {
            var profile = KnownFolders.UserProfile;
            var systemRoot = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
            var inProfile = !string.IsNullOrEmpty(profile) && IsUnder(target, NormalizeForCompare(profile));
            var onSystemDrive = !string.IsNullOrEmpty(systemRoot)
                && string.Equals(root, systemRoot, StringComparison.OrdinalIgnoreCase);
            if (!inProfile && onSystemDrive)
            {
                return "On the Windows drive, only folders inside your user profile can be locked.";
            }
        }

        return null;
    }

    private IEnumerable<string> NoGoZones()
    {
        var zones = new List<string?>
        {
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            _paths.DataDirectory,
            _paths.RecoveryFolder,
            KnownFolders.DefaultVaultDirectory
        };

        var profile = KnownFolders.UserProfile;
        if (OperatingSystem.IsWindows() && !string.IsNullOrWhiteSpace(profile))
        {
            zones.Add(Path.Combine(profile, "AppData"));
        }

        zones.AddRange(KnownFolders.CloudSyncRoots);

        return zones
            .Where(z => !string.IsNullOrWhiteSpace(z))
            .Select(z => NormalizeForCompare(z!))
            .Where(z => Path.GetPathRoot(z) != z);
    }

    private static IEnumerable<string> ContainerFolders()
    {
        var profile = KnownFolders.UserProfile;
        var folders = new List<string?>
        {
            profile,
            string.IsNullOrWhiteSpace(profile) ? null : Path.GetDirectoryName(Path.GetFullPath(profile)),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            KnownFolders.Documents,
            Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
            Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
            string.IsNullOrWhiteSpace(profile) ? null : Path.Combine(profile, "Downloads")
        };

        return folders
            .Where(f => !string.IsNullOrWhiteSpace(f))
            .Select(f => NormalizeForCompare(f!))
            .Where(f => Path.GetPathRoot(f) != f);
    }

    private static bool SamePath(string a, string b) =>
        string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static bool IsUnder(string path, string parent)
    {
        var prefix = parent.EndsWith(Path.DirectorySeparatorChar) ? parent : parent + Path.DirectorySeparatorChar;
        return path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && !SamePath(path, parent);
    }

    private static string NormalizeForCompare(string path)
    {
        var full = LongPath.WithoutPrefix(Path.GetFullPath(path));
        var root = Path.GetPathRoot(full);
        if (!string.IsNullOrEmpty(root) && string.Equals(full, root, StringComparison.OrdinalIgnoreCase))
        {
            return root;
        }

        return full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }
}
