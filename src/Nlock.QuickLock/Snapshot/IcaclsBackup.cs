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

    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(5);

    private static void WriteWindows(string folderPath, string output)
    {
        var start = new ProcessStartInfo
        {
            FileName = "icacls",
            ArgumentList = { LongPath.WithoutPrefix(Path.GetFullPath(folderPath)), "/save", output, "/t", "/q" },
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var process = Process.Start(start) ?? throw new QuickLockException("Failed to start icacls.");

        // Drain both pipes while icacls runs; a full pipe would block it forever.
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(Timeout))
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
            }

            throw new QuickLockException($"icacls /save did not finish within {Timeout.TotalMinutes:0} minutes.");
        }

        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            var error = stderr.GetAwaiter().GetResult();
            if (string.IsNullOrWhiteSpace(error))
            {
                error = stdout.GetAwaiter().GetResult();
            }

            throw new QuickLockException("icacls /save failed: " + error.Trim());
        }
    }
}
