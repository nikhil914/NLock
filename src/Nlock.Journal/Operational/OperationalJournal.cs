using System.Text.Json;
using System.Text.Json.Serialization;
using Nlock.Crypto.Aes;
using Nlock.Crypto.Dpapi;
using Nlock.Journal.Integrity;
using Nlock.Journal.Schema;
using Nlock.Journal.Snapshots;
using Nlock.Platform.Io;

namespace Nlock.Journal.Operational;

/// <summary>
/// Operational journal under the Nlock data directory, encrypted with the
/// DPAPI-wrapped Quick Lock restore key. One sealed file per item, so a change
/// rewrites only that item. Writes within a process are serialized; callers take
/// <see cref="OperationLock"/> for cross-process changes.
/// </summary>
public sealed class OperationalJournal
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly byte[] AssociatedData = "nlock-journal-v1"u8.ToArray();

    private readonly object _gate = new();
    private readonly string _itemsDirectory;
    private readonly string _legacyJournalPath;
    private readonly string _restoreKeyPath;
    private readonly ISecretProtector _protector;
    private byte[]? _restoreKey;

    public OperationalJournal(string dataDirectory, ISecretProtector protector)
    {
        DataDirectory = Path.GetFullPath(dataDirectory);
        _protector = protector;
        _itemsDirectory = Path.Combine(DataDirectory, "journal", "items");
        Directory.CreateDirectory(_itemsDirectory);
        Directory.CreateDirectory(Path.Combine(DataDirectory, "keys"));
        _legacyJournalPath = Path.Combine(DataDirectory, "journal", "operational.bin");
        _restoreKeyPath = Path.Combine(DataDirectory, "keys", "quicklock-restore.key");
    }

    public string DataDirectory { get; }

    public bool Exists => ExistsIn(DataDirectory);

    /// <summary>True when the data folder holds a journal and its key.</summary>
    public static bool ExistsIn(string dataDirectory)
    {
        var journal = Path.Combine(dataDirectory, "journal");
        var key = Path.Combine(dataDirectory, "keys", "quicklock-restore.key");
        if (!File.Exists(key))
        {
            return false;
        }

        var items = Path.Combine(journal, "items");
        return File.Exists(Path.Combine(journal, "operational.bin"))
            || (Directory.Exists(items) && Directory.EnumerateFiles(items, "*.bin").Any());
    }

    public byte[] GetOrCreateRestoreKey()
    {
        lock (_gate)
        {
            return LoadRestoreKeyUnlocked();
        }
    }

    public JournalDocument Load()
    {
        lock (_gate)
        {
            MigrateLegacyUnlocked();
            var key = LoadRestoreKeyUnlocked();
            var valid = new List<RecoverySnapshot>();
            var rejected = 0;
            foreach (var file in Directory.EnumerateFiles(_itemsDirectory, "*.bin")
                .Where(f => !f.EndsWith(ChildrenSuffix, StringComparison.OrdinalIgnoreCase)))
            {
                try
                {
                    var json = AesGcmBox.Open(key, DurableFile.ReadAllBytes(file), AssociatedData);
                    var item = JsonSerializer.Deserialize<RecoverySnapshot>(json, JsonOptions)
                        ?? throw new InvalidDataException("Empty journal entry.");
                    var childrenFile = file[..^".bin".Length] + ChildrenSuffix;
                    if (item.Children.Count == 0 && File.Exists(childrenFile))
                    {
                        var childJson = AesGcmBox.Open(key, DurableFile.ReadAllBytes(childrenFile), AssociatedData);
                        item = item.WithChildren(JsonSerializer.Deserialize<List<ChildSnapshot>>(childJson, JsonOptions) ?? []);
                    }

                    SnapshotIntegrity.Verify(item);
                    valid.Add(item);
                }
                catch (Exception ex) when (ex is InvalidDataException or JsonException or System.Security.Cryptography.CryptographicException or IOException)
                {
                    rejected++;
                }
            }

            return new JournalDocument { Items = valid, RejectedCount = rejected };
        }
    }

    public void Save(JournalDocument document)
    {
        lock (_gate)
        {
            foreach (var item in document.Items)
            {
                SnapshotIntegrity.Seal(item);
                WriteItemUnlocked(item);
            }
        }
    }

    public void Upsert(RecoverySnapshot snapshot)
    {
        lock (_gate)
        {
            MigrateLegacyUnlocked();
            SnapshotIntegrity.Seal(snapshot);
            WriteItemUnlocked(snapshot);
        }
    }

    private void WriteItemUnlocked(RecoverySnapshot item)
    {
        if (!SnapshotStore.IsValidItemId(item.ItemId))
        {
            throw new ArgumentException("Item id must be 32 hexadecimal characters.");
        }

        var key = LoadRestoreKeyUnlocked();
        var childrenFile = Path.Combine(_itemsDirectory, item.ItemId + ChildrenSuffix);
        if (item.Children.Count > 0 && !File.Exists(childrenFile))
        {
            var childJson = JsonSerializer.SerializeToUtf8Bytes(item.Children, JsonOptions);
            DurableFile.WriteAllBytes(childrenFile, AesGcmBox.Seal(key, childJson, AssociatedData));
        }

        var main = item.Children.Count > 0 ? item.WithChildren([]) : item;
        var json = JsonSerializer.SerializeToUtf8Bytes(main, JsonOptions);
        DurableFile.WriteAllBytes(Path.Combine(_itemsDirectory, item.ItemId + ".bin"), AesGcmBox.Seal(key, json, AssociatedData));
    }

    private const string ChildrenSuffix = ".children.bin";

    /// <summary>
    /// Moves entries from the single-file journal of earlier builds into per-item files.
    /// </summary>
    private void MigrateLegacyUnlocked()
    {
        if (!File.Exists(_legacyJournalPath))
        {
            return;
        }

        var key = LoadRestoreKeyUnlocked();
        try
        {
            var json = AesGcmBox.Open(key, DurableFile.ReadAllBytes(_legacyJournalPath), AssociatedData);
            var legacy = JsonSerializer.Deserialize<JournalDocument>(json, JsonOptions) ?? new JournalDocument();
            foreach (var item in legacy.Items)
            {
                var target = Path.Combine(_itemsDirectory, item.ItemId + ".bin");
                if (!File.Exists(target) && SnapshotStore.IsValidItemId(item.ItemId))
                {
                    SnapshotIntegrity.Seal(item);
                    WriteItemUnlocked(item);
                }
            }
        }
        catch (Exception ex) when (ex is JsonException or System.Security.Cryptography.CryptographicException or InvalidDataException)
        {
            // Unreadable legacy journal: recovery snapshots remain the source of truth.
        }

        File.Delete(_legacyJournalPath);
    }

    private byte[] LoadRestoreKeyUnlocked()
    {
        if (_restoreKey is not null)
        {
            return _restoreKey;
        }

        if (File.Exists(_restoreKeyPath))
        {
            var wrapped = DurableFile.ReadAllBytes(_restoreKeyPath);
            _restoreKey = _protector.Unprotect(wrapped);
            return _restoreKey;
        }

        _restoreKey = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
        DurableFile.WriteAllBytes(_restoreKeyPath, _protector.Protect(_restoreKey));
        return _restoreKey;
    }
}
