using System.Text.Json;
using System.Text.Json.Serialization;
using Nlock.Journal.Integrity;
using Nlock.Journal.Schema;
using Nlock.Platform.Io;

namespace Nlock.Journal.Snapshots;

/// <summary>
/// Unencrypted, integrity-checked recovery snapshots. Not wrapped by the master password.
/// </summary>
public sealed class SnapshotStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _snapshotsDirectory;
    private readonly string _icaclsDirectory;

    public SnapshotStore(string recoveryFolder)
    {
        RecoveryFolder = Path.GetFullPath(recoveryFolder);
        _snapshotsDirectory = Path.Combine(RecoveryFolder, "snapshots");
        _icaclsDirectory = Path.Combine(RecoveryFolder, "icacls");
        Directory.CreateDirectory(_snapshotsDirectory);
        Directory.CreateDirectory(_icaclsDirectory);
    }

    public string RecoveryFolder { get; }

    public string IcaclsDirectory => _icaclsDirectory;

    public string SnapshotPath(string itemId) => Path.Combine(_snapshotsDirectory, itemId + ".json");

    public void Write(RecoverySnapshot snapshot)
    {
        snapshot.UpdatedUtc = DateTimeOffset.UtcNow;
        SnapshotIntegrity.Seal(snapshot);
        DurableFile.WriteAllText(SnapshotPath(snapshot.ItemId), JsonSerializer.Serialize(snapshot, JsonOptions));
    }

    public RecoverySnapshot Read(string itemId)
    {
        var path = SnapshotPath(itemId);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("Recovery snapshot not found.", path);
        }

        return ReadFile(path);
    }

    public RecoverySnapshot ReadFile(string path)
    {
        var json = DurableFile.ReadAllText(path);
        var snapshot = JsonSerializer.Deserialize<RecoverySnapshot>(json, JsonOptions)
            ?? throw new InvalidDataException("Snapshot JSON is empty.");
        SnapshotIntegrity.Verify(snapshot);
        return snapshot;
    }

    public IReadOnlyList<RecoverySnapshot> ReadAll()
    {
        if (!Directory.Exists(_snapshotsDirectory))
        {
            return [];
        }

        var list = new List<RecoverySnapshot>();
        foreach (var file in Directory.EnumerateFiles(_snapshotsDirectory, "*.json"))
        {
            list.Add(ReadFile(file));
        }

        return list;
    }

    public RecoverySnapshot? FindByPath(string path)
    {
        var full = Path.GetFullPath(path);
        return ReadAll().FirstOrDefault(s =>
            string.Equals(Path.GetFullPath(s.Path), full, StringComparison.OrdinalIgnoreCase));
    }
}
