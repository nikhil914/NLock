using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace Nlock.Platform.Io;

public static class DurableFile
{
    public static void WriteAllBytes(string path, byte[] bytes)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        // Unique per write, so two writers never share a temp file.
        var temp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(flushToDisk: true);
            }

            Replace(temp, path);
        }
        catch
        {
            TryDelete(temp);
            throw;
        }
    }

    public static void WriteAllText(string path, string text) =>
        WriteAllBytes(path, Encoding.UTF8.GetBytes(text));

    public static byte[] ReadAllBytes(string path) => File.ReadAllBytes(path);

    public static string ReadAllText(string path) => File.ReadAllText(path);

    private static void Replace(string temp, string path)
    {
        if (OperatingSystem.IsWindows())
        {
            ReplaceWindows(temp, path);
            return;
        }

        File.Move(temp, path, overwrite: true);
    }

    /// <summary>
    /// MOVEFILE_WRITE_THROUGH returns only after the rename is on disk.
    /// </summary>
    [SupportedOSPlatform("windows")]
    private static void ReplaceWindows(string temp, string path)
    {
        if (!MoveFileEx(temp, path, MoveFileReplaceExisting | MoveFileWriteThrough))
        {
            throw new IOException($"Could not replace '{path}'.", Marshal.GetHRForLastWin32Error());
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private const uint MoveFileReplaceExisting = 0x1;
    private const uint MoveFileWriteThrough = 0x8;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "MoveFileExW")]
    [SupportedOSPlatform("windows")]
    private static extern bool MoveFileEx(string lpExistingFileName, string lpNewFileName, uint dwFlags);
}
