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

    public static bool IsValidItemId(string? itemId) =>
        itemId is { Length: 32 } && itemId.All(Uri.IsHexDigit);

    public string SnapshotPath(string itemId)
    {
        if (!IsValidItemId(itemId))
        {
            throw new ArgumentException("Item id must be 32 hexadecimal characters.", nameof(itemId));
        }

        return Path.Combine(_snapshotsDirectory, itemId + ".json");
    }

    /// <summary>
    /// Child ACLs live in their own file, written once when the item is created, so state
    /// changes rewrite only the small main file.
    /// </summary>
    public string ChildrenPath(string itemId) =>
        Path.Combine(_snapshotsDirectory, itemId + ChildrenSuffix);

    private const string ChildrenSuffix = ".children.json";

    public void Write(RecoverySnapshot snapshot)
    {
        snapshot.UpdatedUtc = DateTimeOffset.UtcNow;
        snapshot.Sequence++;
        SnapshotIntegrity.Seal(snapshot);
        var mainPath = SnapshotPath(snapshot.ItemId);
        var childrenPath = ChildrenPath(snapshot.ItemId);
        if (snapshot.Children.Count > 0 && !File.Exists(childrenPath))
        {
            DurableFile.WriteAllText(childrenPath, JsonSerializer.Serialize(snapshot.Children, JsonOptions));
        }

        var main = snapshot.Children.Count > 0 ? snapshot.WithChildren([]) : snapshot;
        DurableFile.WriteAllText(mainPath, JsonSerializer.Serialize(main, JsonOptions));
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
        RecoverySnapshot? snapshot;
        try
        {
            snapshot = JsonSerializer.Deserialize<RecoverySnapshot>(json, JsonOptions);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Snapshot JSON is damaged: " + ex.Message, ex);
        }

        if (snapshot is null)
        {
            throw new InvalidDataException("Snapshot JSON is empty.");
        }

        var childrenPath = Path.Combine(
            Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path) + ChildrenSuffix);
        if (snapshot.Children.Count == 0 && File.Exists(childrenPath))
        {
            List<ChildSnapshot>? children;
            try
            {
                children = JsonSerializer.Deserialize<List<ChildSnapshot>>(DurableFile.ReadAllText(childrenPath), JsonOptions);
            }
            catch (JsonException ex)
            {
                throw new InvalidDataException("Snapshot children file is damaged: " + ex.Message, ex);
            }

            snapshot = snapshot.WithChildren(children ?? []);
        }

        SnapshotIntegrity.Verify(snapshot);
        return snapshot;
    }

    /// <summary>
    /// Every readable snapshot. Damaged files are skipped; use <see cref="Scan"/> to see them.
    /// </summary>
    public IReadOnlyList<RecoverySnapshot> ReadAll() => Scan().Items;

    public SnapshotScan Scan()
    {
        var items = new List<RecoverySnapshot>();
        var failures = new List<SnapshotFailure>();
        if (!Directory.Exists(_snapshotsDirectory))
        {
            return new SnapshotScan(items, failures);
        }

        IEnumerable<string> files;
        try
        {
            files = Directory.EnumerateFiles(_snapshotsDirectory, "*.json")
                .Where(f => !f.EndsWith(ChildrenSuffix, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            failures.Add(new SnapshotFailure(_snapshotsDirectory, ex.Message));
            return new SnapshotScan(items, failures);
        }

        foreach (var file in files)
        {
            try
            {
                items.Add(ReadFile(file));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or NotSupportedException)
            {
                failures.Add(new SnapshotFailure(file, ex.Message));
            }
        }

        return new SnapshotScan(items, failures);
    }

    public RecoverySnapshot? FindByPath(string path)
    {
        var full = Path.GetFullPath(path);
        return ReadAll()
            .Where(s => string.Equals(Path.GetFullPath(s.Path), full, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(s => s.State is not ItemState.Unlocked)
            .ThenByDescending(s => s.UpdatedUtc)
            .FirstOrDefault();
    }
}

public sealed record SnapshotFailure(string File, string Error);

public sealed record SnapshotScan(IReadOnlyList<RecoverySnapshot> Items, IReadOnlyList<SnapshotFailure> Failures);
