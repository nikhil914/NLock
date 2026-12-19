using Nlock.Journal.Schema;

namespace Nlock.Journal.Snapshots;

public static class SnapshotMerge
{
    /// <summary>
    /// Combines recovery-folder snapshots with journal entries. The recovery folder wins
    /// whenever it says an item is unlocked (the password-free tool may have restored it),
    /// otherwise the copy with the higher sequence wins, and a tie goes to the recovery folder.
    /// </summary>
    public static IReadOnlyList<RecoverySnapshot> Merge(
        IEnumerable<RecoverySnapshot> snapshots,
        IEnumerable<RecoverySnapshot> journalItems)
    {
        var map = new Dictionary<string, RecoverySnapshot>(StringComparer.OrdinalIgnoreCase);
        foreach (var snapshot in snapshots)
        {
            map[snapshot.ItemId] = snapshot;
        }

        foreach (var item in journalItems)
        {
            if (!map.TryGetValue(item.ItemId, out var existing))
            {
                map[item.ItemId] = item;
                continue;
            }

            if (existing.State == ItemState.Unlocked)
            {
                continue;
            }

            if (item.Sequence > existing.Sequence)
            {
                map[item.ItemId] = item;
            }
        }

        return map.Values.OrderBy(s => s.CreatedUtc).ToList();
    }
}
