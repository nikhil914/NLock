using Nlock.Journal.Snapshots;
using Nlock.Platform;
using Nlock.Platform.Paths;
using Nlock.QuickLock.Restore;

namespace Nlock.Recovery;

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

    public static int Run(string[] args)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            PrintHelp();
            return 0;
        }

        var command = args[0];
        var recoveryFolder = GetOption(args, "--recovery-folder") ?? KnownFolders.DefaultRecoveryDirectory;

        return command switch
        {
            "list" => List(recoveryFolder),
            "restore" => Restore(recoveryFolder, GetOption(args, "--item"), GetOption(args, "--path")),
            "guide" => Guide(recoveryFolder, GetOption(args, "--path") ?? (args.Length > 1 ? args[1] : null)),
            "vault-open" => RefuseVault(),
            "reset-password" => RefuseVault(),
            _ => Unknown(command)
        };
    }

    private static int List(string recoveryFolder)
    {
        var store = new SnapshotStore(recoveryFolder);
        foreach (var snapshot in store.ReadAll())
        {
            Console.WriteLine($"{snapshot.ItemId}\t{snapshot.State}\t{snapshot.Path}");
        }

        return 0;
    }

    private static int Restore(string recoveryFolder, string? itemId, string? path)
    {
        var store = new SnapshotStore(recoveryFolder);
        var restore = new PasswordFreeRestore(PlatformServices.CreateDefault(), store);

        if (!string.IsNullOrWhiteSpace(itemId))
        {
            var snapshot = restore.RestoreItem(itemId);
            Console.WriteLine("Restored " + snapshot.Path + " (no master password required).");
            return 0;
        }

        if (!string.IsNullOrWhiteSpace(path))
        {
            var snapshot = store.FindByPath(path)
                ?? throw new InvalidOperationException("No snapshot for " + path);
            restore.RestoreSnapshot(snapshot);
            store.Write(snapshot);
            Console.WriteLine("Restored " + snapshot.Path + " (no master password required).");
            return 0;
        }

        var restored = restore.RestoreAllLocked();
        Console.WriteLine($"Restored {restored.Count} item(s) without the master password.");
        return 0;
    }

    private static int Guide(string recoveryFolder, string? path)
    {
        path ??= "<folder>";
        var acl = Path.Combine(recoveryFolder, "icacls");
        Console.WriteLine("Quick Lock last-resort steps (password not required):");
        Console.WriteLine($"1. If access is denied, restore the DACL first. Prefer icacls /restore from: {acl}");
        Console.WriteLine($"2. attrib -s -h \"{path}\"");
        Console.WriteLine($"3. If the snapshot is gone: takeown /f \"{path}\" /r then grant the user full control, or icacls \"{path}\" /reset /t");
        Console.WriteLine("Prefer /restore from the saved ACL file over /reset.");
        return 0;
    }

    private static int RefuseVault()
    {
        Console.Error.WriteLine("Deep Lock vault open and password reset via Recovery.exe ship with the Phase 3 vault. Quick Lock restore is available now.");
        return 2;
    }

    private static int Unknown(string command)
    {
        Console.Error.WriteLine("Unknown command: " + command);
        PrintHelp();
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

    private static void PrintHelp()
    {
        Console.WriteLine("Nlock.Recovery — offline Quick Lock restore. No master password.");
        Console.WriteLine("  list    [--recovery-folder <dir>]");
        Console.WriteLine("  restore [--recovery-folder <dir>] [--item <id>] [--path <folder>]");
        Console.WriteLine("  guide   [--recovery-folder <dir>] [--path <folder>]");
    }
}
