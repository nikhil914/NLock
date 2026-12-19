using System.Text.Json;
using System.Text.Json.Serialization;
using Nlock.Crypto.Aes;
using Nlock.Crypto.Dpapi;
using Nlock.Journal.Integrity;
using Nlock.Journal.Schema;
using Nlock.Platform.Io;

namespace Nlock.Journal.Operational;

/// <summary>
/// Operational journal under the Nlock data directory, encrypted with the
/// DPAPI-wrapped Quick Lock restore key. Writes are serialized.
/// </summary>
public sealed class OperationalJournal
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly object _gate = new();
    private readonly string _journalPath;
    private readonly string _restoreKeyPath;
    private readonly ISecretProtector _protector;
    private byte[]? _restoreKey;

    public OperationalJournal(string dataDirectory, ISecretProtector protector)
    {
        DataDirectory = Path.GetFullPath(dataDirectory);
        _protector = protector;
        Directory.CreateDirectory(Path.Combine(DataDirectory, "journal"));
        Directory.CreateDirectory(Path.Combine(DataDirectory, "keys"));
        _journalPath = Path.Combine(DataDirectory, "journal", "operational.bin");
        _restoreKeyPath = Path.Combine(DataDirectory, "keys", "quicklock-restore.key");
    }

    public string DataDirectory { get; }

    public bool Exists => File.Exists(_journalPath);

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
            if (!File.Exists(_journalPath))
            {
                return new JournalDocument();
            }

            var key = LoadRestoreKeyUnlocked();
            var sealedBytes = DurableFile.ReadAllBytes(_journalPath);
            var json = AesGcmBox.Open(key, sealedBytes, "nlock-journal-v1"u8);
            var document = JsonSerializer.Deserialize<JournalDocument>(json, JsonOptions) ?? new JournalDocument();
            foreach (var item in document.Items)
            {
                SnapshotIntegrity.Verify(item);
            }

            return document;
        }
    }

    public void Save(JournalDocument document)
    {
        lock (_gate)
        {
            foreach (var item in document.Items)
            {
                item.UpdatedUtc = DateTimeOffset.UtcNow;
                SnapshotIntegrity.Seal(item);
            }

            var key = LoadRestoreKeyUnlocked();
            var json = JsonSerializer.SerializeToUtf8Bytes(document, JsonOptions);
            var sealedBytes = AesGcmBox.Seal(key, json, "nlock-journal-v1"u8);
            DurableFile.WriteAllBytes(_journalPath, sealedBytes);
        }
    }

    public void Upsert(RecoverySnapshot snapshot)
    {
        lock (_gate)
        {
            var document = LoadUnlocked();
            var index = document.Items.FindIndex(i => i.ItemId == snapshot.ItemId);
            if (index >= 0)
            {
                document.Items[index] = snapshot;
            }
            else
            {
                document.Items.Add(snapshot);
            }

            SaveUnlocked(document);
        }
    }

    private JournalDocument LoadUnlocked()
    {
        if (!File.Exists(_journalPath))
        {
            return new JournalDocument();
        }

        var key = LoadRestoreKeyUnlocked();
        var sealedBytes = DurableFile.ReadAllBytes(_journalPath);
        var json = AesGcmBox.Open(key, sealedBytes, "nlock-journal-v1"u8);
        var document = JsonSerializer.Deserialize<JournalDocument>(json, JsonOptions) ?? new JournalDocument();
        foreach (var item in document.Items)
        {
            SnapshotIntegrity.Verify(item);
        }

        return document;
    }

    private void SaveUnlocked(JournalDocument document)
    {
        foreach (var item in document.Items)
        {
            item.UpdatedUtc = DateTimeOffset.UtcNow;
            SnapshotIntegrity.Seal(item);
        }

        var key = LoadRestoreKeyUnlocked();
        var json = JsonSerializer.SerializeToUtf8Bytes(document, JsonOptions);
        var sealedBytes = AesGcmBox.Seal(key, json, "nlock-journal-v1"u8);
        DurableFile.WriteAllBytes(_journalPath, sealedBytes);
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
