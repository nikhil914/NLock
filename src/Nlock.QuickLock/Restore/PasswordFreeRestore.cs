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
        SnapshotValidation.Validate(snapshot);
        if (!Directory.Exists(snapshot.Path) && !File.Exists(snapshot.Path))
        {
            throw new QuickLockException("Locked path is missing: " + snapshot.Path);
        }

        // Restore DACL before any content access. Owner WRITE_DAC / chmod makes this possible.
        _platform.Access.RestoreTree(SnapshotCapture.ToAccessSnapshots(snapshot));
        _platform.Attributes.Restore(snapshot.Path, (FileAttributes)snapshot.OriginalAttributes);
        _platform.Explorer.NotifyChanged(snapshot.Path);
        snapshot.State = ItemState.Unlocked;
        snapshot.LastError = null;
    }

    public RecoverySnapshot RestoreItem(string itemId)
    {
        var snapshot = _snapshots.Read(itemId);
        RestoreSnapshot(snapshot);
        _snapshots.Write(snapshot);
        return snapshot;
    }

    /// <summary>
    /// Restores every item that is not unlocked. One failure never stops the others.
    /// </summary>
    public RestoreReport RestoreAllLocked()
    {
        var scan = _snapshots.Scan();
        var restored = new List<RecoverySnapshot>();
        var failed = new List<RestoreFailure>();
        foreach (var bad in scan.Failures)
        {
            failed.Add(new RestoreFailure(null, bad.File, bad.Error));
        }

        foreach (var snapshot in scan.Items)
        {
            if (snapshot.State is not (ItemState.Locked or ItemState.LockIntent or ItemState.UnlockIntent or ItemState.FailedNeedsRepair))
            {
                continue;
            }

            try
            {
                RestoreSnapshot(snapshot);
                _snapshots.Write(snapshot);
                restored.Add(snapshot);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                failed.Add(new RestoreFailure(snapshot.ItemId, snapshot.Path, ex.Message));
            }
        }

        return new RestoreReport(restored, failed);
    }
}

public sealed record RestoreFailure(string? ItemId, string Path, string Error);

public sealed record RestoreReport(IReadOnlyList<RecoverySnapshot> Restored, IReadOnlyList<RestoreFailure> Failed);
