namespace Nlock.Platform.Io;

/// <summary>
/// Exclusive lock on a file in the recovery folder, held while one process changes lock
/// records. The app and the recovery tool both take it, so their writes never interleave.
/// </summary>
public sealed class OperationLock : IDisposable
{
    public const string FileName = ".nlock-busy.lock";

    private readonly FileStream _stream;

    private OperationLock(FileStream stream)
    {
        _stream = stream;
    }

    /// <summary>
    /// Like <see cref="Acquire"/>, but returns null when the folder can't hold a lock file
    /// (read-only media, no write access), so recovery still runs there.
    /// </summary>
    public static OperationLock? AcquireIfWritable(string folder, TimeSpan? timeout = null)
    {
        try
        {
            return Acquire(folder, timeout);
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static OperationLock Acquire(string folder, TimeSpan? timeout = null)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, FileName);
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(30));
        while (true)
        {
            try
            {
                var stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.None);
                return new OperationLock(stream);
            }
            catch (IOException) when (DateTime.UtcNow < deadline)
            {
                Thread.Sleep(50);
            }
            catch (IOException ex)
            {
                throw new NlockBusyException(
                    "Nlock is busy in another window or the recovery tool. Try again when it finishes.", ex);
            }
        }
    }

    public void Dispose() => _stream.Dispose();
}

public sealed class NlockBusyException : IOException
{
    public NlockBusyException(string message, Exception inner) : base(message, inner)
    {
    }
}
