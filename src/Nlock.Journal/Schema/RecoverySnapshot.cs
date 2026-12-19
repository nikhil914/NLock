namespace Nlock.Journal.Schema;

public sealed class RecoverySnapshot
{
    public int Version { get; init; } = 1;
    public required string ItemId { get; init; }
    public required string Path { get; init; }
    public required LockMode Mode { get; init; }
    public required QuickLockAction Action { get; init; }
    public required ItemState State { get; set; }
    public required string OriginalSddl { get; init; }
    public required int OriginalAttributes { get; init; }
    public required string OwnerSid { get; init; }
    public required uint VolumeSerial { get; init; }
    public required ulong FileId { get; init; }
    public required List<ChildSnapshot> Children { get; init; }
    public required DateTimeOffset CreatedUtc { get; init; }
    public DateTimeOffset UpdatedUtc { get; set; }
    public string IntegrityHash { get; set; } = string.Empty;
}
