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

    [Fact]
    public void Journal_UpsertLeavesOtherItemsUntouched()
    {
        using var data = new TempDir();
        using var recovery = new TempDir();
        var journal = new OperationalJournal(data.Path, new PortableSecretProtector(Path.Combine(data.Path, "keys", "p.key")));
        var store = new SnapshotStore(recovery.Path);
        var first = Sample();
        var second = Sample();
        store.Write(first);
        journal.Upsert(first);
        var stamp = journal.Load().Items.Single(i => i.ItemId == first.ItemId).UpdatedUtc;

        Thread.Sleep(20);
        store.Write(second);
        journal.Upsert(second);
        store.Write(second);
        journal.Upsert(second);

        var loaded = journal.Load().Items;
        var firstAgain = loaded.Single(i => i.ItemId == first.ItemId);
        Assert.Equal(stamp, firstAgain.UpdatedUtc);
        Assert.Equal(1, firstAgain.Sequence);
        Assert.Equal(2, loaded.Single(i => i.ItemId == second.ItemId).Sequence);
    }

    [Fact]
    public void Merge_PrefersUnlockedSnapshot_ThenHigherSequence()
    {
        var unlocked = Sample();
        unlocked.State = ItemState.Unlocked;
        unlocked.Sequence = 3;
        var staleJournal = unlocked.WithPath(unlocked.Path);
        staleJournal.State = ItemState.Locked;
        staleJournal.Sequence = 9;
        Assert.Equal(ItemState.Unlocked, SnapshotMerge.Merge([unlocked], [staleJournal]).Single().State);

        var locked = Sample();
        locked.Sequence = 2;
        var newer = locked.WithPath(locked.Path);
        newer.State = ItemState.UnlockIntent;
        newer.Sequence = 3;
        Assert.Equal(ItemState.UnlockIntent, SnapshotMerge.Merge([locked], [newer]).Single().State);
    }

    [Fact]
    public void Scan_SkipsDamagedFiles_AndNamesThem()
    {
        using var dir = new TempDir();
        var store = new SnapshotStore(dir.Path);
        var good = Sample();
        store.Write(good);
        var badPath = Path.Combine(dir.Path, "snapshots", new string('b', 32) + ".json");
        File.WriteAllText(badPath, "not json");

        var scan = store.Scan();
        Assert.Single(scan.Items);
        Assert.Single(scan.Failures);
        Assert.Equal(badPath, scan.Failures[0].File);
        Assert.Single(store.ReadAll());
    }

    [Fact]
    public void Validation_RejectsTraversalAndBroadFullControl()
    {
        var escape = Sample();
        escape.Children.Add(new ChildSnapshot { RelativePath = Path.Combine("..", "outside"), IsDirectory = false, Sddl = "unix:0644", OwnerSid = "o", Attributes = 0 });
        Assert.Throws<InvalidDataException>(() => SnapshotValidation.Validate(escape));

        var rooted = Sample();
        rooted.Children.Add(new ChildSnapshot { RelativePath = Path.GetFullPath("/etc"), IsDirectory = true, Sddl = "unix:0755", OwnerSid = "o", Attributes = 0 });
        Assert.Throws<InvalidDataException>(() => SnapshotValidation.Validate(rooted));

        var everyone = new RecoverySnapshot
        {
            ItemId = Guid.NewGuid().ToString("N"),
            Path = Path.Combine(Path.GetTempPath(), "nlock-sample"),
            Mode = LockMode.Quick,
            Action = QuickLockAction.Lock,
            State = ItemState.Locked,
            OriginalSddl = "O:BAD:P(A;OICI;FA;;;WD)",
            OriginalAttributes = 0,
            OwnerSid = "o",
            VolumeSerial = 1,
            FileId = 2,
            Children = [],
            CreatedUtc = DateTimeOffset.UtcNow
        };
        Assert.Throws<InvalidDataException>(() => SnapshotValidation.Validate(everyone));

        var fine = Sample();
        fine.Children.Add(new ChildSnapshot { RelativePath = Path.Combine("a", "b.txt"), IsDirectory = false, Sddl = "O:S-1-5-21-1D:(A;;FA;;;S-1-5-21-1)(A;;0x1200a9;;;BU)", OwnerSid = "o", Attributes = 0 });
        SnapshotValidation.Validate(fine);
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
