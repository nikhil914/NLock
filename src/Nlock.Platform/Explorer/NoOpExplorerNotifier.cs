namespace Nlock.Platform.Explorer;

public sealed class NoOpExplorerNotifier : IExplorerNotifier
{
    public void NotifyChanged(string path)
    {
        // Explorer notifications are Windows-only.
    }
}
