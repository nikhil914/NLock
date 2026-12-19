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
        }
        catch (Exception ex)
        {
            RollBack(snapshot, ex);
            throw new QuickLockException("Quick Lock failed and was rolled back: " + ex.Message, ex);
        }

        TryUpsertJournal(snapshot);
        return snapshot;
    }

    public void Unlock(RecoverySnapshot snapshot)
    {
        snapshot.State = ItemState.UnlockIntent;
        _snapshots.Write(snapshot);
        TryUpsertJournal(snapshot);
        try
        {
            _restore.RestoreSnapshot(snapshot);
        }
        catch (Exception ex)
        {
            MarkFailed(snapshot, ex);
            throw new QuickLockException("Unlock failed. The folder needs repair: " + ex.Message, ex);
        }

        snapshot.State = ItemState.Unlocked;
        _snapshots.Write(snapshot);
        TryUpsertJournal(snapshot);
    }

    /// <summary>
    /// Undoes a partial lock from the snapshot. If that fails too, the item needs repair.
    /// </summary>
    private void RollBack(RecoverySnapshot snapshot, Exception error)
    {
        try
        {
            _restore.RestoreSnapshot(snapshot);
            snapshot.LastError = error.Message;
            _snapshots.Write(snapshot);
            TryUpsertJournal(snapshot);
        }
        catch (Exception)
        {
            MarkFailed(snapshot, error);
            throw new QuickLockException(
                "Quick Lock failed and could not be rolled back. The folder needs repair: " + error.Message, error);
        }
    }

    /// <summary>
    /// Records the failure without hiding the original error if the recovery folder is unwritable too.
    /// </summary>
    private void MarkFailed(RecoverySnapshot snapshot, Exception error)
    {
        snapshot.State = ItemState.FailedNeedsRepair;
        snapshot.LastError = error.Message;
        try
        {
            _snapshots.Write(snapshot);
        }
        catch (Exception)
        {
            // The caller rethrows the original error.
        }

        TryUpsertJournal(snapshot);
    }

    private void TryUpsertJournal(RecoverySnapshot snapshot)
    {
        try
        {
            _journal.Upsert(snapshot);
        }
        catch (Exception)
        {
            // Recovery snapshots remain the password-free source of truth.
        }
    }

    public void Apply(RecoverySnapshot snapshot)
    {
        // Hidden|System must be set before the deny DACL. The lock mask includes
        // FILE_WRITE_ATTRIBUTES, so an unelevated owner cannot change attributes afterwards.
        if (snapshot.Action is QuickLockAction.Hide or QuickLockAction.HideAndLock)
        {
            _platform.Attributes.OrHideAndSystem(snapshot.Path);
        }

        if (snapshot.Action is QuickLockAction.Lock or QuickLockAction.HideAndLock)
        {
            _platform.Access.ApplyLockDaclTree(snapshot.Path);
        }

        _platform.Explorer.NotifyChanged(snapshot.Path);
    }
}
