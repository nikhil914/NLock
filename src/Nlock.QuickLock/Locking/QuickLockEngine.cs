using Nlock.Journal.Operational;
using Nlock.Journal.Schema;
using Nlock.Journal.Snapshots;
using Nlock.Platform;
using Nlock.QuickLock.Restore;
using Nlock.QuickLock.Snapshot;

namespace Nlock.QuickLock.Locking;

public sealed class QuickLockEngine
{
    private readonly PlatformServices _platform;
    private readonly SnapshotCapture _capture;
    private readonly SnapshotStore _snapshots;
    private readonly OperationalJournal _journal;
    private readonly PasswordFreeRestore _restore;

    public QuickLockEngine(
        PlatformServices platform,
        SnapshotStore snapshots,
        OperationalJournal journal)
    {
        _platform = platform;
        _snapshots = snapshots;
        _journal = journal;
        _capture = new SnapshotCapture(platform);
        _restore = new PasswordFreeRestore(platform, snapshots);
    }

    public PasswordFreeRestore Restore => _restore;

    public RecoverySnapshot Lock(string folderPath, QuickLockAction action)
    {
        if (action is QuickLockAction.Lock or QuickLockAction.HideAndLock
            && _platform.Access.LooksLocked(folderPath))
        {
            throw new QuickLockException(
                "Folder already looks locked. Its current permissions would be saved as the original.");
        }

        var itemId = Guid.NewGuid().ToString("N");
        var snapshot = _capture.Capture(folderPath, itemId, action);

        // Snapshot both copies and flush before any deny ACE.
        snapshot.State = ItemState.Unlocked;
        _snapshots.Write(snapshot);
        _journal.Upsert(snapshot);
        IcaclsBackup.Write(snapshot.Path, _snapshots.IcaclsDirectory, itemId);

        snapshot.State = ItemState.LockIntent;
        _snapshots.Write(snapshot);
        _journal.Upsert(snapshot);

        try
        {
            Apply(snapshot);
            snapshot.State = ItemState.Locked;
            _snapshots.Write(snapshot);
            _journal.Upsert(snapshot);
            return snapshot;
        }
        catch (Exception ex)
        {
            snapshot.State = ItemState.FailedNeedsRepair;
            _snapshots.Write(snapshot);
            _journal.Upsert(snapshot);
            throw new QuickLockException("Quick Lock failed after snapshot. Recovery snapshot is on disk.", ex);
        }
    }

    public void Unlock(RecoverySnapshot snapshot)
    {
        snapshot.State = ItemState.UnlockIntent;
        _snapshots.Write(snapshot);
        _journal.Upsert(snapshot);
        _restore.RestoreSnapshot(snapshot);
        snapshot.State = ItemState.Unlocked;
        _snapshots.Write(snapshot);
        _journal.Upsert(snapshot);
    }

    public void Apply(RecoverySnapshot snapshot)
    {
        if (snapshot.Action is QuickLockAction.Lock or QuickLockAction.HideAndLock)
        {
            _platform.Access.ApplyLockDaclTree(snapshot.Path);
        }

        if (snapshot.Action is QuickLockAction.Hide or QuickLockAction.HideAndLock)
        {
            _platform.Attributes.OrHideAndSystem(snapshot.Path);
        }

        _platform.Explorer.NotifyChanged(snapshot.Path);
    }
}
