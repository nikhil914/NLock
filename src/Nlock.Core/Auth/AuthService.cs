using Nlock.Core.Gate;
using Nlock.Crypto.Memory;
using Nlock.Crypto.Password;
using Nlock.Crypto.RecoveryKey;

namespace Nlock.Core.Auth;

public sealed class AuthService
{
    private readonly RecoveryGate _gate;
    private readonly KdfParameters _minimumKdf;

    public AuthService(RecoveryGate gate, KdfParameters? minimumKdf = null, AuthThrottle? throttle = null)
    {
        _gate = gate;
        _minimumKdf = minimumKdf ?? KdfParameters.Production;
        Throttle = throttle ?? new AuthThrottle(
            Path.Combine(Path.GetDirectoryName(gate.ConfigPath)!, "auth-state.json"));
    }

    public AuthThrottle Throttle { get; }

    public KdfParameters MinimumKdf => _minimumKdf;

    public void AuthenticatePassword(string password)
    {
        var secret = UnwrapWithPassword(password);
        SecretBuffer.Zero(secret);
    }

    public byte[] UnwrapWithPassword(string password)
    {
        Throttle.EnsureAllowed();
        var config = _gate.Load();
        if (config.PasswordWrap is null)
        {
            throw new InvalidOperationException("Master password is not set.");
        }

        try
        {
            var secret = PasswordWrap.Unwrap(password, config.PasswordWrap, _minimumKdf);
            Throttle.RecordSuccess();
            return secret;
        }
        catch (UnauthorizedAccessException)
        {
            Throttle.RecordFailure();
            throw;
        }
    }

    public byte[] AuthenticateRecoveryKey(byte[] recoveryKey)
    {
        Throttle.EnsureAllowed();
        var config = _gate.Load();
        if (!RecoveryGate.HashMatches(recoveryKey, config.RecoveryKeyHashHex))
        {
            Throttle.RecordFailure();
            throw new UnauthorizedAccessException("Recovery key is incorrect.");
        }

        if (config.PasswordResetWrapByRecovery is null)
        {
            throw new InvalidOperationException("Recovery wrap is missing.");
        }

        try
        {
            var secret = RecoveryWrap.Unwrap(recoveryKey, config.PasswordResetWrapByRecovery);
            Throttle.RecordSuccess();
            return secret;
        }
        catch (UnauthorizedAccessException)
        {
            Throttle.RecordFailure();
            throw;
        }
    }

    public byte[] AuthenticateRecoveryCode(string code)
    {
        Throttle.EnsureAllowed();
        if (!RecoveryCode.TryParse(code, out var key))
        {
            Throttle.RecordFailure();
            throw new FormatException("Recovery code checksum failed.");
        }

        try
        {
            return AuthenticateRecoveryKey(key);
        }
        finally
        {
            SecretBuffer.Zero(key);
        }
    }
}
