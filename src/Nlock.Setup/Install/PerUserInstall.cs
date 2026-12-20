using System.Runtime.Versioning;
using Nlock.Platform.Paths;
using Nlock.Setup.Uninstall;

namespace Nlock.Setup.Install;

/// <summary>
/// Small per-user EXE install and uninstall. Uninstall restores Quick Lock
/// folders first and leaves the install in place if restore fails.
/// </summary>
public static class PerUserInstall
{
    public const string UninstallKeyName = "Nlock";

    public static string DefaultInstallDirectory =>
        Path.Combine(KnownFolders.LocalAppData, "Programs", "Nlock");

    public static int Install(string sourceDirectory, string? installDirectory, TextWriter output, TextWriter error)
    {
        if (string.IsNullOrWhiteSpace(sourceDirectory) || !Directory.Exists(sourceDirectory))
        {
            error.WriteLine("Install source folder is missing.");
            return 1;
        }

        var dest = Path.GetFullPath(installDirectory ?? DefaultInstallDirectory);
        Directory.CreateDirectory(dest);
        CopyDirectory(Path.GetFullPath(sourceDirectory), dest);
        TryRegisterUninstall(dest);
        output.WriteLine("Installed Nlock to " + dest);
        return 0;
    }

    public static int Uninstall(
        string? installDirectory,
        string? recoveryFolder,
        string? dataFolder,
        TextWriter output,
        TextWriter error,
        UninstallRestore? restore = null)
    {
        var dest = Path.GetFullPath(installDirectory ?? DefaultInstallDirectory);
        var result = (restore ?? new UninstallRestore()).Run(recoveryFolder, dataFolder);
        WriteRestoreResult(result, output, error);
        if (!result.MayRemoveBinaries)
        {
            error.WriteLine("Uninstall aborted. Nlock stays installed. Recovery snapshots were left in place.");
            error.WriteLine("Run Nlock.Recovery.exe from the recovery folder, or follow the recovery guide.");
            return result.ExitCode;
        }

        if (Directory.Exists(dest))
        {
            Directory.Delete(dest, recursive: true);
        }

        TryUnregisterUninstall();
        output.WriteLine("Nlock uninstalled. Recovery folder left in place: " + result.RecoveryFolder);
        return 0;
    }

    private static void WriteRestoreResult(UninstallRestoreResult result, TextWriter output, TextWriter error)
    {
        output.WriteLine($"Restored {result.RestoredPaths.Count} folder(s) without the master password.");
        foreach (var path in result.RestoredPaths)
        {
            output.WriteLine("Restored " + path);
        }

        foreach (var failure in result.Failures)
        {
            error.WriteLine($"Failed: {failure.Path}: {failure.Error}");
        }

        if (!string.IsNullOrWhiteSpace(result.AbortReason))
        {
            error.WriteLine(result.AbortReason);
        }
    }

    private static void CopyDirectory(string source, string dest)
    {
        foreach (var directory in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
        {
            Directory.CreateDirectory(Path.Combine(dest, Path.GetRelativePath(source, directory)));
        }

        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(dest, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }

    private static void TryRegisterUninstall(string installDirectory)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        RegisterUninstallWindows(installDirectory);
    }

    private static void TryUnregisterUninstall()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        UnregisterUninstallWindows();
    }

    [SupportedOSPlatform("windows")]
    private static void RegisterUninstallWindows(string installDirectory)
    {
        var setup = Path.Combine(installDirectory, "Nlock.Setup.exe");
        using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(
            @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + UninstallKeyName);
        key.SetValue("DisplayName", "Nlock");
        key.SetValue("Publisher", "Nlock");
        key.SetValue("InstallLocation", installDirectory);
        key.SetValue("UninstallString", "\"" + setup + "\" uninstall");
        key.SetValue("NoModify", 1, Microsoft.Win32.RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, Microsoft.Win32.RegistryValueKind.DWord);
    }

    [SupportedOSPlatform("windows")]
    private static void UnregisterUninstallWindows()
    {
        Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(
            @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + UninstallKeyName,
            throwOnMissingSubKey: false);
    }
}
