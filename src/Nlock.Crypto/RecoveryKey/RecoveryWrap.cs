using System.Security.Cryptography;
using Nlock.Crypto.Aes;

namespace Nlock.Crypto.RecoveryKey;

/// <summary>
/// Wraps secrets with the 32-byte Master Recovery Key. Nlock stores only the wrap.
/// </summary>
public static class RecoveryWrap
{
    private static readonly byte[] AssociatedData = "nlock-recovery-wrap-v1"u8.ToArray();

    public static string Wrap(ReadOnlySpan<byte> recoveryKey, ReadOnlySpan<byte> secret)
    {
        if (recoveryKey.Length != 32)
        {
            throw new ArgumentException("Recovery key must be 32 bytes.", nameof(recoveryKey));
        }

        return Convert.ToBase64String(AesGcmBox.Seal(recoveryKey, secret, AssociatedData));
    }

    public static byte[] Unwrap(ReadOnlySpan<byte> recoveryKey, string wrapBase64)
    {
        if (recoveryKey.Length != 32)
        {
            throw new ArgumentException("Recovery key must be 32 bytes.", nameof(recoveryKey));
        }

        try
        {
            return AesGcmBox.Open(recoveryKey, Convert.FromBase64String(wrapBase64), AssociatedData);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            throw new UnauthorizedAccessException("Recovery key unwrap failed.", ex);
        }
    }
}
