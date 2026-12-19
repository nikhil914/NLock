namespace Nlock.Journal.Schema;

public enum ItemState
{
    Unlocked = 0,
    LockIntent = 1,
    Locked = 2,
    UnlockIntent = 3,
    FailedNeedsRepair = 4,
    Orphaned = 5
}
