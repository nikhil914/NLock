using System.Text.RegularExpressions;
using Nlock.Journal.Schema;

namespace Nlock.Journal.Integrity;

/// <summary>
/// Checks that a snapshot only touches paths under its own root and never grants broad
/// full control. The integrity hash catches damage; this catches a planted snapshot.
/// </summary>
public static partial class SnapshotValidation
{
    public static void Validate(RecoverySnapshot snapshot)
    {
        if (!Path.IsPathRooted(snapshot.Path))
        {
            throw new InvalidDataException("Snapshot path is not absolute.");
        }

        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(snapshot.Path));
        var prefix = root + Path.DirectorySeparatorChar;
        foreach (var child in snapshot.Children)
        {
            var relative = child.RelativePath;
            if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative)
                || relative.Split('/', '\\').Any(part => part == ".."))
            {
                throw new InvalidDataException("Snapshot has an unsafe child path: " + relative);
            }

            var combined = Path.GetFullPath(Path.Combine(root, relative));
            if (!combined.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("Snapshot child path leaves the locked folder: " + relative);
            }
        }

        EnsureNoBroadFullControl(snapshot.OriginalSddl);
        foreach (var child in snapshot.Children)
        {
            EnsureNoBroadFullControl(child.Sddl);
        }
    }

    private static void EnsureNoBroadFullControl(string sddl)
    {
        if (BroadFullControl().IsMatch(sddl))
        {
            throw new InvalidDataException(
                "Snapshot would give Everyone, Authenticated Users or Users full control. Restore from the icacls backup instead.");
        }
    }

    // An allow ACE with full or generic-all rights for Everyone (WD), Authenticated Users (AU) or Users (BU).
    [GeneratedRegex(@"\(A;[^;]*;(FA|GA|0x1f01ff|0x10000000);[^;]*;[^;]*;(WD|AU|BU)\)", RegexOptions.IgnoreCase)]
    private static partial Regex BroadFullControl();
}
