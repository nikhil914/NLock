using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Nlock.Journal.Schema;

namespace Nlock.Journal.Integrity;

public static class SnapshotIntegrity
{
    private static readonly JsonSerializerOptions Canonical = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static string Compute(RecoverySnapshot snapshot)
    {
        var copy = CloneWithoutHash(snapshot);
        var json = JsonSerializer.Serialize(copy, Canonical);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(json));
        return Convert.ToHexString(hash);
    }

    public static void Seal(RecoverySnapshot snapshot) =>
        snapshot.IntegrityHash = Compute(snapshot);

    public static void Verify(RecoverySnapshot snapshot)
    {
        if (string.IsNullOrWhiteSpace(snapshot.IntegrityHash))
        {
            throw new InvalidDataException("Snapshot is missing an integrity hash.");
        }

        var expected = Compute(snapshot);
        var actual = snapshot.IntegrityHash.Trim();
        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(expected),
                Encoding.ASCII.GetBytes(actual.ToUpperInvariant())))
        {
            throw new InvalidDataException("Snapshot integrity hash failed. Use the manual icacls path.");
        }
    }

    private static RecoverySnapshot CloneWithoutHash(RecoverySnapshot snapshot) => new()
    {
        Version = snapshot.Version,
        ItemId = snapshot.ItemId,
        Path = snapshot.Path,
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
        IntegrityHash = string.Empty
    };
}
