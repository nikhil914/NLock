using Nlock.Crypto.Password;

namespace Nlock.Core.Gate;

public sealed class EngineConfig
{
    public int Version { get; set; } = 1;
    public string RecoveryFolder { get; set; } = string.Empty;
    public WrappedSecret? PasswordWrap { get; set; }
    public string? RecoveryKeyHashHex { get; set; }
    public string? PasswordResetWrapByRecovery { get; set; }
    public bool RecoveryFileConfirmed { get; set; }
    public bool RecoveryCodeConfirmed { get; set; }
    public bool GateOpen => RecoveryFileConfirmed && RecoveryCodeConfirmed && PasswordWrap is not null;
}
