using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Nlock.Platform.Paths;

namespace Nlock.Platform.Volume;

public sealed class WindowsVolumeInspector : IVolumeInspector
{
    public VolumeInfo Inspect(string path)
    {
        var full = Path.GetFullPath(LongPath.WithoutPrefix(path));
        var root = Path.GetPathRoot(full) ?? full;
        var format = "unknown";
        var supportsAcls = false;

        try
        {
            var drive = new DriveInfo(root);
            format = drive.DriveFormat;
            supportsAcls = format.Equals("NTFS", StringComparison.OrdinalIgnoreCase)
                || format.Equals("ReFS", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
            // Leave defaults; caller refuses Quick Lock when ACLs are unavailable.
        }

        uint serial = 0;
        if (OperatingSystem.IsWindows())
        {
            serial = ReadSerial(root);
        }

        return new VolumeInfo(root, format, supportsAcls, serial);
    }

    [SupportedOSPlatform("windows")]
    private static uint ReadSerial(string root)
    {
        if (GetVolumeInformation(root, null, 0, out var serial, out _, out _, null, 0))
        {
            return serial;
        }

        return 0;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [SupportedOSPlatform("windows")]
    private static extern bool GetVolumeInformation(
        string lpRootPathName,
        System.Text.StringBuilder? lpVolumeNameBuffer,
        int nVolumeNameSize,
        out uint lpVolumeSerialNumber,
        out uint lpMaximumComponentLength,
        out uint lpFileSystemFlags,
        System.Text.StringBuilder? lpFileSystemNameBuffer,
        int nFileSystemNameSize);
}
