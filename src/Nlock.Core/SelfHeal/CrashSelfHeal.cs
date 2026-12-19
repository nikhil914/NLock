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

    public SelfHealReport Run()
    {
        var report = new SelfHealReport();
        var items = MergeItems();

        foreach (var snapshot in items)
        {
            try
            {
                Repair(snapshot, report);
            }
            catch (Exception)
            {
                snapshot.State = ItemState.FailedNeedsRepair;
                Persist(snapshot);
                report.Failed.Add(snapshot.Path);
            }
        }

        _vault.SweepWorkingTrees(_dataDirectory);
        return report;
    }

    private void Repair(RecoverySnapshot snapshot, SelfHealReport report)
    {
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

            snapshot = CloneWithPath(snapshot, found);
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

                    snapshot.State = ItemState.Locked;
                    Persist(snapshot);
                    report.Repaired.Add(snapshot.Path);
                }
                else
                {
                    _quickLock.Apply(snapshot);
                    snapshot.State = ItemState.Locked;
                    Persist(snapshot);
                    report.Repaired.Add(snapshot.Path);
                }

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
                    report.Repaired.Add(snapshot.Path);
                }

                Persist(snapshot);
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

    private IReadOnlyList<RecoverySnapshot> MergeItems()
    {
        var map = new Dictionary<string, RecoverySnapshot>(StringComparer.OrdinalIgnoreCase);
        foreach (var snapshot in SafeReadSnapshots())
        {
            map[snapshot.ItemId] = snapshot;
        }

        try
        {
            if (_journal.Exists)
            {
                foreach (var item in _journal.Load().Items)
                {
                    if (!map.TryGetValue(item.ItemId, out var existing)
                        || item.UpdatedUtc >= existing.UpdatedUtc)
                    {
                        map[item.ItemId] = item;
                    }
                }
            }
        }
        catch (Exception)
        {
            // Journal unreadable: recovery-folder snapshots remain the source of truth.
        }

        return map.Values.ToList();
    }

    private IReadOnlyList<RecoverySnapshot> SafeReadSnapshots()
    {
        try
        {
            return _snapshots.ReadAll();
        }
        catch (Exception)
        {
            return [];
        }
    }

    private static RecoverySnapshot CloneWithPath(RecoverySnapshot snapshot, string path) => new()
    {
        Version = snapshot.Version,
        ItemId = snapshot.ItemId,
        Path = path,
        Mode = snapshot.Mode,
        Action = snapshot.Action,
        State = snapshot.State,
        OriginalSddl = snapshot.OriginalSddl,
        OriginalAttributes = snapshot.OriginalAttributes,
        OwnerSid = snapshot.OwnerSid,
        VolumeSerial = snapshot.VolumeSerial,
        FileId = snapshot.FileId,
        Children = snapshot.Children,
        CreatedUtc = snapshot.CreatedUtc,
        UpdatedUtc = snapshot.UpdatedUtc,
        IntegrityHash = snapshot.IntegrityHash
    };
}
