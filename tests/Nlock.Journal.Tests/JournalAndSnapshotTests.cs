using Nlock.Crypto.Dpapi;
using Nlock.Journal.Integrity;
using Nlock.Journal.Operational;
using Nlock.Journal.Schema;
using Nlock.Journal.Snapshots;

namespace Nlock.Journal.Tests;

public class JournalAndSnapshotTests
{
    [Fact]
    public void Snapshot_IntegrityRejectsTamper()
    {
        using var dir = new TempDir();
        var store = new SnapshotStore(dir.Path);
        var snapshot = Sample();
        store.Write(snapshot);

        var path = store.SnapshotPath(snapshot.ItemId);
        var json = File.ReadAllText(path).Replace(snapshot.Path, snapshot.Path + "-edited", StringComparison.Ordinal);
        File.WriteAllText(path, json);
        Assert.Throws<InvalidDataException>(() => store.Read(snapshot.ItemId));
    }

    [Fact]
    public void OperationalJournal_RoundTrip_AndMissingLocalAppDataStillLeavesSnapshots()
    {
        using var data = new TempDir();
        using var recovery = new TempDir();
        var protector = new PortableSecretProtector(Path.Combine(data.Path, "keys", "portable-protect.key"));
        var journal = new OperationalJournal(data.Path, protector);
        var snapshots = new SnapshotStore(recovery.Path);
        var snapshot = Sample();
        SnapshotIntegrity.Seal(snapshot);
        journal.Upsert(snapshot);
        snapshots.Write(snapshot);

        var loaded = journal.Load();
        Assert.Single(loaded.Items);
        Assert.Equal(snapshot.ItemId, loaded.Items[0].ItemId);

        Directory.Delete(data.Path, recursive: true);
        var fromRecovery = snapshots.Read(snapshot.ItemId);
        Assert.Equal(snapshot.Path, fromRecovery.Path);
    }

    private static RecoverySnapshot Sample() => new()
    {
        ItemId = Guid.NewGuid().ToString("N"),
        Path = Path.Combine(Path.GetTempPath(), "nlock-sample"),
        Mode = LockMode.Quick,
        Action = QuickLockAction.HideAndLock,
        State = ItemState.Locked,
        OriginalSddl = "unix:0755",
        OriginalAttributes = (int)FileAttributes.Directory,
        OwnerSid = "owner",
        VolumeSerial = 1,
        FileId = 2,
        Children = [],
        CreatedUtc = DateTimeOffset.UtcNow,
        UpdatedUtc = DateTimeOffset.UtcNow
    };

    private sealed class TempDir : IDisposable
    {
        public TempDir()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "nlock-j-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(Path))
                {
                    Directory.Delete(Path, recursive: true);
                }
            }
            catch (IOException)
            {
            }
        }
    }
}
