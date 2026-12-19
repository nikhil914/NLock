using Nlock.Journal.Schema;
using Nlock.Platform;
using Nlock.Platform.Access;
using Nlock.Platform.Paths;

namespace Nlock.QuickLock.Snapshot;

public sealed class SnapshotCapture
{
    private readonly PlatformServices _platform;

    public SnapshotCapture(PlatformServices platform)
    {
        _platform = platform;
    }

    public RecoverySnapshot Capture(string folderPath, string itemId, QuickLockAction action)
    {
        var full = LongPath.WithoutPrefix(LongPath.Normalize(folderPath));
        if (!Directory.Exists(full))
        {
            throw new QuickLockException("Folder does not exist: " + full);
        }

        var tree = _platform.Access.CaptureTree(full);
        var root = tree[0];
        var identity = _platform.Identity.Read(full);
        var volume = _platform.Volumes.Inspect(full);
        var children = new List<ChildSnapshot>();
        foreach (var child in tree.Skip(1))
        {
            children.Add(new ChildSnapshot
            {
                RelativePath = Path.GetRelativePath(full, child.Path),
                IsDirectory = child.IsDirectory,
                Sddl = child.Sddl,
                OwnerSid = child.OwnerSid,
                Attributes = child.Attributes
            });
        }

        return new RecoverySnapshot
        {
            ItemId = itemId,
            Path = full,
            Mode = LockMode.Quick,
            Action = action,
            State = ItemState.Unlocked,
            OriginalSddl = root.Sddl,
            OriginalAttributes = root.Attributes,
            OwnerSid = root.OwnerSid,
            VolumeSerial = volume.Serial,
            FileId = identity.FileId,
            Children = children,
            CreatedUtc = DateTimeOffset.UtcNow,
            UpdatedUtc = DateTimeOffset.UtcNow
        };
    }

    public static IReadOnlyList<AccessSnapshot> ToAccessSnapshots(RecoverySnapshot snapshot)
    {
        var list = new List<AccessSnapshot>
        {
            new(snapshot.Path, true, snapshot.OriginalSddl, snapshot.OwnerSid, snapshot.OriginalAttributes)
        };

        foreach (var child in snapshot.Children)
        {
            list.Add(new AccessSnapshot(
                Path.Combine(snapshot.Path, child.RelativePath),
                child.IsDirectory,
                child.Sddl,
                child.OwnerSid,
                child.Attributes));
        }

        return list;
    }
}
