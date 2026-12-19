using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Nlock.Platform.Paths;

namespace Nlock.Platform.Explorer;

public sealed class WindowsExplorerNotifier : IExplorerNotifier
{
    private const uint ShcneAttributes = 0x00000800;
    private const uint ShcneUpdateDir = 0x00001000;
    private const uint ShcnfPathW = 0x0005;

    public void NotifyChanged(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        NotifyWindows(path);
    }

    [SupportedOSPlatform("windows")]
    private static void NotifyWindows(string path)
    {
        var full = LongPath.WithoutPrefix(Path.GetFullPath(path));
        SHChangeNotify(ShcneAttributes, ShcnfPathW, full, null);
        var parent = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(parent))
        {
            SHChangeNotify(ShcneUpdateDir, ShcnfPathW, parent, null);
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    [SupportedOSPlatform("windows")]
    private static extern void SHChangeNotify(uint wEventId, uint uFlags, string? dwItem1, string? dwItem2);
}
