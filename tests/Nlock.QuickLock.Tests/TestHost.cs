namespace Nlock.QuickLock.Tests;

internal static class TestHost
{
    /// <summary>
    /// Root on Unix bypasses mode bits, so "access denied" checks cannot hold there.
    /// </summary>
    public static bool IgnoresFilePermissions =>
        !OperatingSystem.IsWindows() && string.Equals(Environment.UserName, "root", StringComparison.Ordinal);
}
