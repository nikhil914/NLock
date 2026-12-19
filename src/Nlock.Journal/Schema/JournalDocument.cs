namespace Nlock.Journal.Schema;

public sealed class JournalDocument
{
    public int Version { get; init; } = 1;
    public List<RecoverySnapshot> Items { get; init; } = [];
}
