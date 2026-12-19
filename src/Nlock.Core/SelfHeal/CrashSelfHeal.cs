using Nlock.Journal.Operational;
using Nlock.Journal.Schema;
using Nlock.Journal.Snapshots;
using Nlock.Platform;
using Nlock.QuickLock.Locking;
using Nlock.QuickLock.Restore;
using Nlock.Vault;

namespace Nlock.Core.SelfHeal;

public sealed class CrashSelfHeal
{
    private readonly PlatformServices _platform;
    private readonly OperationalJournal _journal;
    private readonly SnapshotStore _snapshots;
    private readonly QuickLockEngine _quickLock;
    private readonly PasswordFreeRestore _restore;
    private readonly VaultEngine _vault;
    private readonly string _dataDirectory;

    public CrashSelfHeal(
        PlatformServices platform,
        OperationalJournal journal,
        SnapshotStore snapshots,
        QuickLockEngine quickLock,
        VaultEngine vault,
        string dataDirectory)
    {
        _platform = platform;
        _journal = journal;
        _snapshots = snapshots;
        _quickLock = quickLock;
        _restore = quickLock.Restore;
        _vault = vault;
        _dataDirectory = dataDirectory;
    }

    /// <summary>
    /// Finishes interrupted lock and unlock steps. Never throws: problems land in the report.
    /// </summary>
    public SelfHealReport Run()
    {
        var report = new SelfHealReport();
        foreach (var snapshot in MergeItems(report))
        {
            try
            {
                Repair(snapshot, report);
            }
            catch (Exception ex)
            {
                snapshot.State = ItemState.FailedNeedsRepair;
                snapshot.LastError = ex.Message;
                TryPersist(snapshot);
                report.Failed.Add(snapshot.Path);
            }
        }

        try
        {
            _vault.SweepWorkingTrees(_dataDirectory);
        }
        catch (Exception)
        {
            // Nothing to sweep in this build; never block startup on it.
        }

        return report;
    }

    private void Repair(RecoverySnapshot snapshot, SelfHealReport report)
    {
        if (snapshot.State is ItemState.Unlocked or ItemState.Orphaned)
        {
            return;
        }

        if (snapshot.State == ItemState.FailedNeedsRepair)
        {
            report.NeedsAttention.Add(snapshot.Path);
            return;
        }

        if (!Directory.Exists(snapshot.Path))
        {
            var found = snapshot.FileId == 0
                ? null
                : _platform.Identity.FindById(Path.GetDirectoryName(snapshot.Path) ?? snapshot.Path, new Platform.Identity.FileIdentity(snapshot.VolumeSerial, snapshot.FileId));
            if (found is null)
            {
                snapshot.State = ItemState.Orphaned;
                Persist(snapshot);
                report.Orphaned.Add(snapshot.Path);
                return;
            }

            snapshot = snapshot.WithPath(found);
        }

        switch (snapshot.State)
        {
            case ItemState.LockIntent:
                if (_platform.Access.LooksLocked(snapshot.Path)
                    || snapshot.Action == QuickLockAction.Hide)
                {
                    if (snapshot.Action is QuickLockAction.Hide or QuickLockAction.HideAndLock)
                    {
                        _platform.Attributes.OrHideAndSystem(snapshot.Path);
                    }
                }
                else
                {
                    _quickLock.Apply(snapshot);
                }

                snapshot.State = ItemState.Locked;
                Persist(snapshot);
                report.Repaired.Add(snapshot.Path);
                break;

            case ItemState.UnlockIntent:
                _restore.RestoreSnapshot(snapshot);
                snapshot.State = ItemState.Unlocked;
                Persist(snapshot);
                report.Repaired.Add(snapshot.Path);
                break;

            case ItemState.Locked:
                var shouldLock = snapshot.Action is QuickLockAction.Lock or QuickLockAction.HideAndLock;
                if (shouldLock && !_platform.Access.LooksLocked(snapshot.Path))
                {
                    _quickLock.Apply(snapshot);
                    Persist(snapshot);
                    report.Repaired.Add(snapshot.Path);
                }

                break;
        }
    }

    private void Persist(RecoverySnapshot snapshot)
    {
        _snapshots.Write(snapshot);
        try
        {
            _journal.Upsert(snapshot);
        }
        catch (Exception)
        {
            // Recovery snapshots remain the password-free source of truth.
        }
    }

    private void TryPersist(RecoverySnapshot snapshot)
    {
        try
        {
            Persist(snapshot);
        }
        catch (Exception)
        {
            // Recovery folder unwritable; the report still names the item.
        }
    }

    private IReadOnlyList<RecoverySnapshot> MergeItems(SelfHealReport report)
    {
        var scan = _snapshots.Scan();
        report.DamagedSnapshots.AddRange(scan.Failures.Select(f => f.File));

        IReadOnlyList<RecoverySnapshot> journalItems = [];
        try
        {
            if (_journal.Exists)
            {
                journalItems = _journal.Load().Items;
            }
        }
        catch (Exception)
        {
            // Journal unreadable: recovery-folder snapshots remain the source of truth.
        }

        return SnapshotMerge.Merge(scan.Items, journalItems);
    }
}
