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

        var temp = path + ".tmp";
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush(flushToDisk: true);
        }

        File.Move(temp, path, overwrite: true);
        FlushDirectory(directory);
    }

    public static void WriteAllText(string path, string text) =>
        WriteAllBytes(path, Encoding.UTF8.GetBytes(text));

    public static byte[] ReadAllBytes(string path) => File.ReadAllBytes(path);

    public static string ReadAllText(string path) => File.ReadAllText(path);

    private static void FlushDirectory(string? directory)
    {
        if (string.IsNullOrEmpty(directory) || !OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            using var stream = new FileStream(directory, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            stream.Flush(flushToDisk: true);
        }
        catch (IOException)
        {
            // Directory flush is best-effort; the file itself was already flushed.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
