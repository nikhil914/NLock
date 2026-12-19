namespace Nlock.Core.FirstRun;

public sealed class FirstRunResult
{
    public required byte[] RecoveryKey { get; init; }
    public required string RecoveryCode { get; init; }
    public required string RecoveryKeyFilePath { get; init; }
    public required string RecoveryFolder { get; init; }

    /// <summary>Things the user should fix or know about the chosen locations.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];
}
