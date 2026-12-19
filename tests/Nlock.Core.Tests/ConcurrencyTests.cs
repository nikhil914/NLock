using Nlock.Journal.Schema;

namespace Nlock.Core.Tests;

public class ConcurrencyTests
{
    [Fact]
    public void TwoEnginesLockingAtOnce_LoseNoRecords()
    {
        using var t = new TestEngine();
        using var second = t.NewEngine();
        var folders = Enumerable.Range(0, 8).Select(i => t.NewFolder("f" + i)).ToList();

        Parallel.ForEach(folders, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (folder, _, index) =>
        {
            var engine = index % 2 == 0 ? t.Engine : second;
            engine.QuickLock(folder, QuickLockAction.Lock);
        });

        using var reader = t.NewEngine();
        var items = reader.ListItems();
        Assert.Equal(8, items.Count(i => i.State == ItemState.Locked));
        Assert.All(folders, f => Assert.True(reader.Platform.Access.LooksLocked(f)));
    }

    [Fact]
    public void OnlyOneAppInstanceAtATime()
    {
        var name = @"Local\Nlock.Test." + Guid.NewGuid().ToString("N");
        using var first = SingleInstance.TryAcquire(name);
        Assert.NotNull(first);

        IDisposable? second = null;
        var other = new Thread(() => second = SingleInstance.TryAcquire(name));
        other.Start();
        other.Join();
        Assert.Null(second);
    }
}
