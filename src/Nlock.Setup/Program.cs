using Nlock.Setup.Install;
using Nlock.Setup.Uninstall;

namespace Nlock.Setup;

public static class Program
{
    public static int Main(string[] args)
    {
        try
        {
            return Run(args);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    public static int Run(string[] args, TextWriter? output = null, TextWriter? error = null)
    {
        output ??= Console.Out;
        error ??= Console.Error;

        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            PrintHelp(output);
            return 0;
        }

        var command = args[0];
        var recoveryFolder = GetOption(args, "--recovery-folder");
        var dataFolder = GetOption(args, "--data-folder");
        var installDirectory = GetOption(args, "--install-dir");

        return command switch
        {
            "uninstall-restore" => UninstallRestoreCommand(recoveryFolder, dataFolder, output, error),
            "install" => PerUserInstall.Install(
                GetOption(args, "--source") ?? AppContext.BaseDirectory,
                installDirectory,
                output,
                error),
            "uninstall" => PerUserInstall.Uninstall(installDirectory, recoveryFolder, dataFolder, output, error),
            _ => Unknown(command, output, error)
        };
    }

    /// <summary>
    /// MSI/EXE custom uninstall action. Restores every locked folder with no
    /// password prompt. Non-zero exit aborts uninstall.
    /// </summary>
    private static int UninstallRestoreCommand(
        string? recoveryFolder,
        string? dataFolder,
        TextWriter output,
        TextWriter error)
    {
        var result = new UninstallRestore().Run(recoveryFolder, dataFolder);
        output.WriteLine($"Restored {result.RestoredPaths.Count} folder(s) without the master password.");
        foreach (var path in result.RestoredPaths)
        {
            output.WriteLine("Restored " + path);
        }

        foreach (var failure in result.Failures)
        {
            error.WriteLine($"Failed: {failure.Path}: {failure.Error}");
        }

        if (result.Decision == UninstallDecision.Abort)
        {
            error.WriteLine(result.AbortReason ?? "Uninstall aborted because restore failed.");
            error.WriteLine("Leave Nlock installed. Use Nlock.Recovery.exe or the recovery guide.");
            error.WriteLine("Recovery folder: " + result.RecoveryFolder);
            return result.ExitCode;
        }

        return 0;
    }

    private static int Unknown(string command, TextWriter output, TextWriter error)
    {
        error.WriteLine("Unknown command: " + command);
        PrintHelp(output);
        return 1;
    }

    private static string? GetOption(string[] args, string name)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1];
            }
        }

        return null;
    }

    private static void PrintHelp(TextWriter output)
    {
        output.WriteLine("Nlock.Setup — per-user install and uninstall restore.");
        output.WriteLine("  uninstall-restore [--recovery-folder <dir>] [--data-folder <dir>]");
        output.WriteLine("  install [--source <dir>] [--install-dir <dir>]");
        output.WriteLine("  uninstall [--install-dir <dir>] [--recovery-folder <dir>] [--data-folder <dir>]");
        output.WriteLine("uninstall-restore is the MSI custom action. Exit 0 proceeds; exit 3 aborts uninstall.");
    }
}
