namespace Nlock.Core.SelfHeal;

public sealed class SelfHealReport
{
    public List<string> Repaired { get; } = [];
    public List<string> Orphaned { get; } = [];
    public List<string> Failed { get; } = [];
}
