using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Nlock.Crypto.Aes;
using Nlock.Crypto.Dpapi;
using Nlock.Journal.Integrity;
using Nlock.Journal.Operational;
using Nlock.Journal.Schema;
using Nlock.Journal.Snapshots;
using Nlock.Platform.Io;

namespace Nlock.Journal.Tests;

public class StorageTests
{
    [Fact]
    public void ConcurrentDurableWrites_NeverFail_AndLeaveNoTempFiles()
    {
        var dir = NewDir();
        var path = Path.Combine(dir, "state.json");
        Parallel.For(0, 64, i => DurableFile.WriteAllText(path, "writer-" + i));

        Assert.StartsWith("writer-", File.ReadAllText(path));
        Assert.Empty(Directory.EnumerateFiles(dir, "*.tmp"));
    }

    [Fact]
    public async Task OperationLock_IsExclusive_AndReportsBusy()
    {
        var dir = NewDir();
        using (OperationLock.Acquire(dir))
        {
            await Assert.ThrowsAsync<NlockBusyException>(
                () => Task.Run(() => OperationLock.Acquire(dir, TimeSpan.FromMilliseconds(200))));
        }

        using var again = OperationLock.Acquire(dir, TimeSpan.FromSeconds(1));
        Assert.NotNull(again);
    }

    [Fact]
    public void LargeSnapshot_StateChangesDoNotRewriteChildren()
    {
        var dir = NewDir();
        var store = new SnapshotStore(dir);
        var snapshot = Sample(childCount: 50_000);
        store.Write(snapshot);
        var childrenFile = store.ChildrenPath(snapshot.ItemId);
        var childrenStamp = File.GetLastWriteTimeUtc(childrenFile);
        var mainSize = new FileInfo(store.SnapshotPath(snapshot.ItemId)).Length;
        Assert.True(mainSize < 4096, $"main file is {mainSize} bytes");

        Thread.Sleep(20);
        var timer = Stopwatch.StartNew();
        for (var i = 0; i < 10; i++)
        {
            snapshot.State = i % 2 == 0 ? ItemState.LockIntent : ItemState.Locked;
            store.Write(snapshot);
        }

        timer.Stop();
        Assert.Equal(childrenStamp, File.GetLastWriteTimeUtc(childrenFile));
        Assert.True(timer.Elapsed < TimeSpan.FromSeconds(10), $"10 state writes took {timer.Elapsed}");

        var read = store.Read(snapshot.ItemId);
        Assert.Equal(50_000, read.Children.Count);
        Assert.Equal(ItemState.Locked, read.State);
    }

    [Fact]
    public void JournalKeepsOneFilePerItem_AndChildrenSurviveTheRoundTrip()
    {
        var data = NewDir();
        var journal = new OperationalJournal(data, new PortableSecretProtector(Path.Combine(data, "keys", "p.key")));
        var a = Sample(childCount: 3);
        var b = Sample(childCount: 0);
        journal.Upsert(a);
        journal.Upsert(b);
        a.State = ItemState.UnlockIntent;
        journal.Upsert(a);

        var items = journal.Load().Items;
        Assert.Equal(2, items.Count);
        var loaded = items.Single(i => i.ItemId == a.ItemId);
        Assert.Equal(ItemState.UnlockIntent, loaded.State);
        Assert.Equal(3, loaded.Children.Count);
        Assert.True(OperationalJournal.ExistsIn(data));
    }

    [Fact]
    public void LegacySingleFileJournal_IsMigrated()
    {
        var data = NewDir();
        var protector = new PortableSecretProtector(Path.Combine(data, "keys", "p.key"));
        var journal = new OperationalJournal(data, protector);
        var key = journal.GetOrCreateRestoreKey();
        var item = Sample(childCount: 2);
        SnapshotIntegrity.Seal(item);
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Converters = { new JsonStringEnumConverter() }
        };
        var legacy = JsonSerializer.SerializeToUtf8Bytes(new JournalDocument { Items = [item] }, options);
        var legacyPath = Path.Combine(data, "journal", "operational.bin");
        File.WriteAllBytes(legacyPath, AesGcmBox.Seal(key, legacy, "nlock-journal-v1"u8));

        var fresh = new OperationalJournal(data, protector);
        var loaded = Assert.Single(fresh.Load().Items);
        Assert.Equal(item.ItemId, loaded.ItemId);
        Assert.Equal(2, loaded.Children.Count);
        Assert.False(File.Exists(legacyPath));
    }

    private static string NewDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "nlock-st-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static RecoverySnapshot Sample(int childCount) => new()
    {
        ItemId = Guid.NewGuid().ToString("N"),
        Path = Path.Combine(Path.GetTempPath(), "nlock-big"),
        Mode = LockMode.Quick,
        Action = QuickLockAction.Lock,
        State = ItemState.Unlocked,
        OriginalSddl = "unix:0755",
        OriginalAttributes = (int)FileAttributes.Directory,
        OwnerSid = "owner",
        VolumeSerial = 1,
        FileId = 2,
        Children = Enumerable.Range(0, childCount).Select(i => new ChildSnapshot
        {
            RelativePath = Path.Combine("d" + (i / 1000), "file" + i + ".txt"),
            IsDirectory = false,
            Sddl = "O:S-1-5-21-1-2-3-1001D:(A;ID;FA;;;S-1-5-21-1-2-3-1001)(A;ID;FA;;;SY)(A;ID;FA;;;BA)",
            OwnerSid = "S-1-5-21-1-2-3-1001",
            Attributes = 32
        }).ToList(),
        CreatedUtc = DateTimeOffset.UtcNow
    };
}
