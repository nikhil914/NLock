using Nlock.Crypto.Dpapi;
using Nlock.Journal.Operational;
using Nlock.Journal.Schema;
using Nlock.Journal.Snapshots;
using Nlock.Platform;
using Nlock.Platform.Io;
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

    public static int Run(string[] args, TextReader? input = null)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            PrintHelp();
            return 0;
        }

        var command = args[0];
        var recoveryFolder = GetOption(args, "--recovery-folder") ?? KnownFolders.DefaultRecoveryDirectory;
        var dataFolder = GetOption(args, "--data-folder") ?? KnownFolders.DefaultDataDirectory;

        if (command is "restore" && Environment.IsPrivilegedProcess)
        {
            Console.Error.WriteLine(
                "Warning: running elevated. Restore only applies permissions from snapshots you trust.");
        }

        return command switch
        {
            "list" => List(recoveryFolder),
            "restore" => Restore(
                recoveryFolder,
                dataFolder,
                GetOption(args, "--item"),
                GetOption(args, "--path"),
                HasFlag(args, "--all"),
                HasFlag(args, "--yes"),
                input ?? Console.In),
            "uninstall-restore" => Restore(
                recoveryFolder,
                dataFolder,
                itemId: null,
                path: null,
                all: true,
                assumeYes: HasFlag(args, "--yes"),
                input ?? Console.In),
            "guide" => Guide(recoveryFolder, GetOption(args, "--path") ?? (args.Length > 1 && !args[1].StartsWith("--", StringComparison.Ordinal) ? args[1] : null)),
            "vault-open" => RefuseVault(),
            "reset-password" => RefuseVault(),
            _ => Unknown(command)
        };
    }

    private static int List(string recoveryFolder)
    {
        var scan = new SnapshotStore(recoveryFolder).Scan();
        foreach (var snapshot in scan.Items)
        {
            Console.WriteLine($"{snapshot.ItemId}\t{snapshot.State}\t{snapshot.Path}");
        }

        foreach (var bad in scan.Failures)
        {
            Console.WriteLine($"DAMAGED\t{bad.File}\t{bad.Error}");
        }

        return scan.Failures.Count == 0 ? 0 : 3;
    }

    private static int Restore(
        string recoveryFolder,
        string dataFolder,
        string? itemId,
        string? path,
        bool all,
        bool assumeYes,
        TextReader input)
    {
        var store = new SnapshotStore(recoveryFolder);
        var restore = new PasswordFreeRestore(PlatformServices.CreateDefault(), store);
        using var busy = OperationLock.AcquireIfWritable(store.RecoveryFolder);

        if (!string.IsNullOrWhiteSpace(itemId))
        {
            if (!SnapshotStore.IsValidItemId(itemId))
            {
                Console.Error.WriteLine("Item id must be 32 hexadecimal characters. Run 'list' to see ids.");
                return 1;
            }

            var snapshot = restore.RestoreItem(itemId);
            TryUpdateJournal(dataFolder, [snapshot]);
            Console.WriteLine("Restored " + snapshot.Path + " (no master password required).");
            return 0;
        }

        if (!string.IsNullOrWhiteSpace(path))
        {
            var snapshot = store.FindByPath(path)
                ?? throw new InvalidOperationException("No snapshot for " + path);
            restore.RestoreSnapshot(snapshot);
            store.Write(snapshot);
            TryUpdateJournal(dataFolder, [snapshot]);
            Console.WriteLine("Restored " + snapshot.Path + " (no master password required).");
            return 0;
        }

        if (!all)
        {
            Console.Error.WriteLine("Choose what to restore: --item <id>, --path <folder>, or --all.");
            return 1;
        }

        if (!assumeYes)
        {
            Console.Write("Restore every locked folder now? Type yes to continue: ");
            var answer = input.ReadLine();
            if (!string.Equals(answer?.Trim(), "yes", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine("Nothing restored.");
                return 1;
            }
        }

        var report = restore.RestoreAllLocked();
        TryUpdateJournal(dataFolder, report.Restored);
        Console.WriteLine($"Restored {report.Restored.Count} item(s) without the master password.");
        foreach (var failure in report.Failed)
        {
            Console.Error.WriteLine($"Failed: {failure.Path}: {failure.Error}");
        }

        if (report.Failed.Count > 0)
        {
            Console.Error.WriteLine("Run 'guide --path <folder>' for the manual steps.");
            return 3;
        }

        return 0;
    }

    /// <summary>
    /// Keeps the app's journal in step so it doesn't treat a restored folder as still locked.
    /// Best effort: the recovery snapshot already says Unlocked.
    /// </summary>
    private static void TryUpdateJournal(string dataFolder, IReadOnlyList<RecoverySnapshot> restored)
    {
        if (restored.Count == 0)
        {
            return;
        }

        try
        {
            if (!OperationalJournal.ExistsIn(dataFolder))
            {
                return;
            }

            var journal = new OperationalJournal(dataFolder, PortableSecretProtector.CreateDefault(dataFolder));
            foreach (var snapshot in restored)
            {
                journal.Upsert(snapshot);
            }
        }
        catch (Exception)
        {
            // A different user, a missing key or a damaged journal: the snapshot remains authoritative.
        }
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

    private static bool HasFlag(string[] args, string name) =>
        args.Any(a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));

    private static void PrintHelp()
    {
        Console.WriteLine("Nlock.Recovery — offline Quick Lock restore. No master password.");
        Console.WriteLine("  list    [--recovery-folder <dir>]");
        Console.WriteLine("  restore [--recovery-folder <dir>] [--data-folder <dir>] (--item <id> | --path <folder> | --all [--yes])");
        Console.WriteLine("  uninstall-restore [--recovery-folder <dir>] [--data-folder <dir>] [--yes]");
        Console.WriteLine("  guide   [--recovery-folder <dir>] [--path <folder>]");
    }
}
