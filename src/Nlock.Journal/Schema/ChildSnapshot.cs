namespace Nlock.Journal.Schema;

public sealed class ChildSnapshot
{
    public required string RelativePath { get; init; }
    public required bool IsDirectory { get; init; }
    public required string Sddl { get; init; }
    public required string OwnerSid { get; init; }
    public required int Attributes { get; init; }
}
