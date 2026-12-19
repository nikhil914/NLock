using Nlock.Core.Gate;
using Nlock.Crypto.Memory;
using Nlock.Crypto.Password;
using Nlock.Crypto.RecoveryKey;

namespace Nlock.Core.Auth;

public sealed class AuthService
{
    private readonly RecoveryGate _gate;
    private int _failures;

    public AuthService(RecoveryGate gate)
    {
        _gate = gate;
    }

    public void AuthenticatePassword(string password)
    {
        var secret = UnwrapWithPassword(password);
        SecretBuffer.Zero(secret);
    }

    public byte[] UnwrapWithPassword(string password)
    {
        DelayIfNeeded();
        var config = _gate.Load();
        if (config.PasswordWrap is null)
        {
            throw new InvalidOperationException("Master password is not set.");
        }

        try
        {
            var secret = PasswordWrap.Unwrap(password, config.PasswordWrap);
            _failures = 0;
            return secret;
        }
        catch (UnauthorizedAccessException)
        {
            _failures++;
            throw;
        }
    }

    public byte[] AuthenticateRecoveryKey(byte[] recoveryKey)
    {
        DelayIfNeeded();
        var config = _gate.Load();
        if (!RecoveryGate.HashMatches(recoveryKey, config.RecoveryKeyHashHex))
        {
            _failures++;
            throw new UnauthorizedAccessException("Recovery key is incorrect.");
        }

        if (config.PasswordResetWrapByRecovery is null)
        {
            throw new InvalidOperationException("Recovery wrap is missing.");
        }

        try
        {
            var secret = RecoveryWrap.Unwrap(recoveryKey, config.PasswordResetWrapByRecovery);
            _failures = 0;
            return secret;
        }
        catch (UnauthorizedAccessException)
        {
            _failures++;
            throw;
        }
    }

    public byte[] AuthenticateRecoveryCode(string code)
    {
        if (!RecoveryCode.TryParse(code, out var key))
        {
            _failures++;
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

    private void DelayIfNeeded()
    {
        if (_failures <= 0)
        {
            return;
        }

        var delayMs = Math.Min(2000, 100 * (1 << Math.Min(_failures, 4)));
        Thread.Sleep(delayMs);
    }
}
