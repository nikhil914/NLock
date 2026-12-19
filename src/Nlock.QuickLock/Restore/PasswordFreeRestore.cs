using Nlock.Journal.Integrity;
using Nlock.Journal.Schema;
using Nlock.Journal.Snapshots;
using Nlock.Platform;
using Nlock.QuickLock.Snapshot;

namespace Nlock.QuickLock.Restore;

/// <summary>
/// Password-free Quick Lock restore used by Recovery.exe, uninstall, and crash self-heal.
/// Never asks for the master password.
/// </summary>
public sealed class PasswordFreeRestore
{
    private readonly PlatformServices _platform;
    private readonly SnapshotStore _snapshots;

    public PasswordFreeRestore(PlatformServices platform, SnapshotStore snapshots)
    {
        _platform = platform;
        _snapshots = snapshots;
    }

    public void RestoreSnapshot(RecoverySnapshot snapshot)
    {
        SnapshotIntegrity.Verify(snapshot);
        if (!Directory.Exists(snapshot.Path) && !File.Exists(snapshot.Path))
        {
            throw new QuickLockException("Locked path is missing: " + snapshot.Path);
        }

        // Restore DACL before any content access. Owner WRITE_DAC / chmod makes this possible.
        _platform.Access.RestoreTree(SnapshotCapture.ToAccessSnapshots(snapshot));
        _platform.Attributes.Restore(snapshot.Path, (FileAttributes)snapshot.OriginalAttributes);
        _platform.Explorer.NotifyChanged(snapshot.Path);
        snapshot.State = ItemState.Unlocked;
    }

    public RecoverySnapshot RestoreItem(string itemId)
    {
        var snapshot = _snapshots.Read(itemId);
        RestoreSnapshot(snapshot);
        _snapshots.Write(snapshot);
        return snapshot;
    }

    public IReadOnlyList<RecoverySnapshot> RestoreAllLocked()
    {
        var restored = new List<RecoverySnapshot>();
        foreach (var snapshot in _snapshots.ReadAll())
        {
            if (snapshot.State is ItemState.Locked or ItemState.LockIntent or ItemState.UnlockIntent or ItemState.FailedNeedsRepair)
            {
                RestoreSnapshot(snapshot);
                _snapshots.Write(snapshot);
                restored.Add(snapshot);
            }
        }

        return restored;
    }
}
