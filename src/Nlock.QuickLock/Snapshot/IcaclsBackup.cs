using System.Diagnostics;
using Nlock.Platform.Io;
using Nlock.Platform.Paths;

namespace Nlock.QuickLock.Snapshot;

public static class IcaclsBackup
{
    public static string Write(string folderPath, string icaclsDirectory, string itemId)
    {
        Directory.CreateDirectory(icaclsDirectory);
        var output = Path.Combine(icaclsDirectory, itemId + ".acl");
        if (OperatingSystem.IsWindows())
        {
            WriteWindows(folderPath, output);
        }
        else
        {
            DurableFile.WriteAllText(output, "# portable host: icacls is Windows-only\r\n" + Path.GetFullPath(folderPath) + "\r\n");
        }

        return output;
    }

    private static void WriteWindows(string folderPath, string output)
    {
        var start = new ProcessStartInfo
        {
            FileName = "icacls",
            ArgumentList = { LongPath.WithoutPrefix(Path.GetFullPath(folderPath)), "/save", output, "/t" },
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false
        };

        using var process = Process.Start(start) ?? throw new QuickLockException("Failed to start icacls.");
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            var error = process.StandardError.ReadToEnd();
            throw new QuickLockException("icacls /save failed: " + error);
        }
    }
}
