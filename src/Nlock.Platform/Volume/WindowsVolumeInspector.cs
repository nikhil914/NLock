using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Nlock.Platform.Paths;

namespace Nlock.Platform.Volume;

public sealed class WindowsVolumeInspector : IVolumeInspector
{
    public VolumeInfo Inspect(string path)
    {
        var full = Path.GetFullPath(LongPath.WithoutPrefix(path));
        var root = OperatingSystem.IsWindows()
            ? ReadVolumeRoot(full)
            : Path.GetPathRoot(full) ?? full;
        var format = "unknown";
        var supportsAcls = false;
        var driveType = DriveType.Unknown;

        try
        {
            var drive = new DriveInfo(root);
            driveType = drive.DriveType;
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

        return new VolumeInfo(root, format, supportsAcls, serial, driveType);
    }

    /// <summary>
    /// Resolves the volume mount point, so a folder on a volume mounted under
    /// another drive reports its own file system.
    /// </summary>
    [SupportedOSPlatform("windows")]
    private static string ReadVolumeRoot(string full)
    {
        var buffer = new StringBuilder(1024);
        if (GetVolumePathName(full, buffer, buffer.Capacity))
        {
            return buffer.ToString();
        }

        return Path.GetPathRoot(full) ?? full;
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
    private static extern bool GetVolumePathName(string lpszFileName, StringBuilder lpszVolumePathName, int cchBufferLength);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [SupportedOSPlatform("windows")]
    private static extern bool GetVolumeInformation(
        string lpRootPathName,
        StringBuilder? lpVolumeNameBuffer,
        int nVolumeNameSize,
        out uint lpVolumeSerialNumber,
        out uint lpMaximumComponentLength,
        out uint lpFileSystemFlags,
        StringBuilder? lpFileSystemNameBuffer,
        int nFileSystemNameSize);
}
