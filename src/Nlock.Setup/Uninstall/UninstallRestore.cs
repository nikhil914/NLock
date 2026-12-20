using Nlock.Crypto.Dpapi;
using Nlock.Journal.Operational;
using Nlock.Journal.Schema;
using Nlock.Journal.Snapshots;
using Nlock.Platform;
using Nlock.Platform.Io;
using Nlock.Platform.Paths;
using Nlock.QuickLock.Restore;

namespace Nlock.Setup.Uninstall;

/// <summary>
/// Password-free restore of every Quick Lock folder before uninstall.
/// Uses the existing <see cref="PasswordFreeRestore"/> path. Never asks for the
/// master password. Any failure means uninstall must abort.
/// </summary>
public sealed class UninstallRestore
{
    private readonly PlatformServices _platform;

    public UninstallRestore(PlatformServices? platform = null)
    {
        _platform = platform ?? PlatformServices.CreateDefault();
    }

    public UninstallRestoreResult Run(string? recoveryFolder = null, string? dataFolder = null)
    {
        var data = SetupFolders.ResolveDataFolder(dataFolder);
        if (SetupFolders.ConfigUnreadable(data, out var configError))
        {
            var fallback = string.IsNullOrWhiteSpace(recoveryFolder)
                ? KnownFolders.DefaultRecoveryDirectory
                : recoveryFolder;
            return Abort(Path.GetFullPath(fallback), data, configError);
        }

        string recovery;
        try
        {
            recovery = SetupFolders.ResolveRecoveryFolder(data, recoveryFolder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return Abort(
                recoveryFolder ?? string.Empty,
                data,
                "Could not resolve the recovery folder: " + ex.Message);
        }

        try
        {
            var store = new SnapshotStore(recovery);
            using var busy = OperationLock.AcquireIfWritable(store.RecoveryFolder);
            var restore = new PasswordFreeRestore(_platform, store);
            var report = restore.RestoreAllLocked();
            TryUpdateJournal(data, report.Restored);

            if (report.Failed.Count > 0)
            {
                return new UninstallRestoreResult
                {
                    Decision = UninstallDecision.Abort,
                    RecoveryFolder = recovery,
                    DataFolder = data,
                    RestoredPaths = report.Restored.Select(s => s.Path).ToList(),
                    Failures = report.Failed,
                    AbortReason = "One or more Quick Lock folders could not be restored. Uninstall aborted; Nlock stays installed."
                };
            }

            return new UninstallRestoreResult
            {
                Decision = UninstallDecision.Proceed,
                RecoveryFolder = recovery,
                DataFolder = data,
                RestoredPaths = report.Restored.Select(s => s.Path).ToList()
            };
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return Abort(recovery, data, ex.Message);
        }
    }

    private static UninstallRestoreResult Abort(string recovery, string data, string reason) => new()
    {
        Decision = UninstallDecision.Abort,
        RecoveryFolder = recovery,
        DataFolder = data,
        AbortReason = reason,
        Failures = [new RestoreFailure(null, recovery, reason)]
    };

    /// <summary>
    /// Best effort: recovery snapshots remain the password-free source of truth.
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
}
