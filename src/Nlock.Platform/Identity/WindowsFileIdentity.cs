using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;
using Nlock.Platform.Paths;

namespace Nlock.Platform.Identity;

public sealed class WindowsFileIdentity : IFileIdentity
{
    public FileIdentity Read(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("Windows file identity requires Windows.");
        }

        return ReadWindows(LongPath.Normalize(path));
    }

    // Locked folders deny listing; skip them instead of failing the whole search.
    private static readonly EnumerationOptions SearchOptions = new()
    {
        RecurseSubdirectories = true,
        MaxRecursionDepth = 4,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint
    };

    public string? FindById(string searchRoot, FileIdentity identity)
    {
        if (!Directory.Exists(searchRoot))
        {
            return null;
        }

        foreach (var candidate in Directory.EnumerateFileSystemEntries(searchRoot, "*", SearchOptions))
        {
            try
            {
                var found = Read(candidate);
                if (found.VolumeSerial == identity.VolumeSerial && found.FileId == identity.FileId)
                {
                    return candidate;
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        return null;
    }

    [SupportedOSPlatform("windows")]
    private static FileIdentity ReadWindows(string path)
    {
        using var handle = CreateFile(
            path,
            0,
            FileShare.ReadWrite | FileShare.Delete,
            IntPtr.Zero,
            FileMode.Open,
            FileFlagBackupSemantics,
            IntPtr.Zero);

        if (handle.IsInvalid)
        {
            throw new IOException($"Unable to open '{path}' for identity.");
        }

        if (!GetFileInformationByHandle(handle, out var info))
        {
            throw new IOException($"Unable to read file identity for '{path}'.");
        }

        // Same 32-bit serial as GetVolumeInformation, which the snapshot records.
        var serial = info.VolumeSerialNumber;

        // FILE_ID_INFO carries ReFS's 128-bit ids; on NTFS the high half is zero.
        if (GetFileInformationByHandleEx(handle, FileIdInfoClass, out var idInfo, Marshal.SizeOf<FileIdInfo>()))
        {
            return new FileIdentity(serial, idInfo.FileIdLow ^ idInfo.FileIdHigh);
        }

        var fileId = ((ulong)info.FileIndexHigh << 32) | info.FileIndexLow;
        return new FileIdentity(serial, fileId);
    }

    private const int FileIdInfoClass = 18;

    [StructLayout(LayoutKind.Sequential)]
    private struct FileIdInfo
    {
        public ulong VolumeSerialNumber;
        public ulong FileIdLow;
        public ulong FileIdHigh;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [SupportedOSPlatform("windows")]
    private static extern bool GetFileInformationByHandleEx(
        SafeFileHandle hFile,
        int fileInformationClass,
        out FileIdInfo lpFileInformation,
        int dwBufferSize);

    private const uint FileFlagBackupSemantics = 0x02000000;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [SupportedOSPlatform("windows")]
    private static extern SafeFileHandle CreateFile(
        string lpFileName,
        uint dwDesiredAccess,
        FileShare dwShareMode,
        IntPtr lpSecurityAttributes,
        FileMode dwCreationDisposition,
        uint dwFlagsAndAttributes,
        IntPtr hTemplateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    [SupportedOSPlatform("windows")]
    private static extern bool GetFileInformationByHandle(
        SafeFileHandle hFile,
        out ByHandleFileInformation lpFileInformation);

    [StructLayout(LayoutKind.Sequential)]
    private struct ByHandleFileInformation
    {
        public uint FileAttributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME CreationTime;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastAccessTime;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWriteTime;
        public uint VolumeSerialNumber;
        public uint FileSizeHigh;
        public uint FileSizeLow;
        public uint NumberOfLinks;
        public uint FileIndexHigh;
        public uint FileIndexLow;
    }
}
