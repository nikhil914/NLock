using Nlock.QuickLock.Restore;

namespace Nlock.Setup.Uninstall;

public sealed class UninstallRestoreResult
{
    public required UninstallDecision Decision { get; init; }

    public required string RecoveryFolder { get; init; }

    public required string DataFolder { get; init; }

    public IReadOnlyList<string> RestoredPaths { get; init; } = [];

    public IReadOnlyList<RestoreFailure> Failures { get; init; } = [];

    public string? AbortReason { get; init; }

    public bool MayRemoveBinaries => Decision == UninstallDecision.Proceed;

    /// <summary>
    /// Recovery.exe and snapshots stay whenever uninstall is aborted.
    /// </summary>
    public bool LeaveRecoveryArtifacts => Decision == UninstallDecision.Abort;

    public int ExitCode => Decision == UninstallDecision.Proceed ? 0 : 3;
}
