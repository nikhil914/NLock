namespace Nlock.Core.SelfHeal;

public sealed class SelfHealReport
{
    public List<string> Repaired { get; } = [];
    public List<string> Orphaned { get; } = [];
    public List<string> Failed { get; } = [];

    /// <summary>Items left in FailedNeedsRepair from an earlier run; the user decides what to do.</summary>
    public List<string> NeedsAttention { get; } = [];

    /// <summary>Recovery snapshot files that could not be read.</summary>
    public List<string> DamagedSnapshots { get; } = [];

    /// <summary>Another Nlock window or the recovery tool was busy; try again later.</summary>
    public bool SkippedBecauseBusy { get; init; }
}
