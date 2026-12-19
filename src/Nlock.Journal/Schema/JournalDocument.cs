using System.Text.Json.Serialization;

namespace Nlock.Journal.Schema;

public sealed class JournalDocument
{
    public int Version { get; init; } = 1;
    public List<RecoverySnapshot> Items { get; init; } = [];

    /// <summary>Entries dropped on load because their integrity check failed.</summary>
    [JsonIgnore]
    public int RejectedCount { get; init; }
}
