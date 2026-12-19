namespace Nlock.QuickLock.Tests;

public sealed class WindowsOnlyFactAttribute : FactAttribute
{
    public WindowsOnlyFactAttribute()
    {
        if (!OperatingSystem.IsWindows())
        {
            Skip = "Requires Windows: NTFS ACLs, Hidden|System attributes, and Explorer.";
        }
    }
}
