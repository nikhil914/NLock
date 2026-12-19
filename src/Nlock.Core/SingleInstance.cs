namespace Nlock.Core;

/// <summary>
/// One Nlock app per signed-in user. Hold the returned handle for the app's lifetime.
/// </summary>
public static class SingleInstance
{
    public const string DefaultName = @"Local\Nlock.App";

    /// <summary>Returns null when another instance already holds <paramref name="name"/>.</summary>
    public static IDisposable? TryAcquire(string name = DefaultName)
    {
        var mutex = new Mutex(initiallyOwned: false, name);
        try
        {
            if (mutex.WaitOne(TimeSpan.Zero))
            {
                return new Handle(mutex);
            }
        }
        catch (AbandonedMutexException)
        {
            // The previous holder exited without releasing; ownership passed to us.
            return new Handle(mutex);
        }

        mutex.Dispose();
        return null;
    }

    private sealed class Handle(Mutex mutex) : IDisposable
    {
        public void Dispose()
        {
            try
            {
                mutex.ReleaseMutex();
            }
            catch (ApplicationException)
            {
                // Released from another thread; closing the handle frees it on exit.
            }

            mutex.Dispose();
        }
    }
}
