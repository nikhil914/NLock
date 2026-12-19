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

    /// <summary>
    /// Incremented on every write of this item. The copy with the higher value is newer,
    /// whichever store it came from.
    /// </summary>
    public long Sequence { get; set; }

    /// <summary>Last restore or lock failure, kept for the repair view.</summary>
    public string? LastError { get; set; }

    public string IntegrityHash { get; set; } = string.Empty;

    public RecoverySnapshot WithPath(string path) => Copy(path, Children);

    /// <summary>Same item with a different child list; the integrity hash is carried over unchanged.</summary>
    public RecoverySnapshot WithChildren(List<ChildSnapshot> children) => Copy(Path, children);

    private RecoverySnapshot Copy(string path, List<ChildSnapshot> children) => new()
    {
        Version = Version,
        ItemId = ItemId,
        Path = path,
        Mode = Mode,
        Action = Action,
        State = State,
        OriginalSddl = OriginalSddl,
        OriginalAttributes = OriginalAttributes,
        OwnerSid = OwnerSid,
        VolumeSerial = VolumeSerial,
        FileId = FileId,
        Children = children,
        CreatedUtc = CreatedUtc,
        UpdatedUtc = UpdatedUtc,
        Sequence = Sequence,
        LastError = LastError,
        IntegrityHash = IntegrityHash
    };
}
