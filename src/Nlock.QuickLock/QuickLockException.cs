namespace Nlock.QuickLock;

public sealed class QuickLockException : Exception
{
    public QuickLockException(string message) : base(message)
    {
    }

    public QuickLockException(string message, Exception inner) : base(message, inner)
    {
    }
}
