using System.Security.Cryptography;
using Nlock.Crypto.Aes;
using Nlock.Crypto.Memory;

namespace Nlock.Crypto.Password;

public static class PasswordWrap
{
    private static readonly byte[] AssociatedData = "nlock-password-wrap-v1"u8.ToArray();

    public static WrappedSecret Wrap(string password, ReadOnlySpan<byte> secret, KdfParameters parameters)
    {
        var salt = Argon2idKdf.NewSalt(parameters);
        var kek = Argon2idKdf.Derive(password, salt, parameters);
        try
        {
            var sealedBytes = AesGcmBox.Seal(kek, secret, AssociatedData);
            return new WrappedSecret
            {
                Kdf = parameters,
                SaltBase64 = Convert.ToBase64String(salt),
                CiphertextBase64 = Convert.ToBase64String(sealedBytes)
            };
        }
        finally
        {
            SecretBuffer.Zero(kek);
        }
    }

    /// <summary>
    /// Opens a wrap. Parameters weaker than <paramref name="minimum"/> (production by default)
    /// or beyond the caps are refused before any key derivation runs.
    /// </summary>
    public static byte[] Unwrap(string password, WrappedSecret wrap, KdfParameters? minimum = null)
    {
        wrap.Kdf.RejectIfOutOfRange(minimum ?? KdfParameters.Production);

        var salt = Convert.FromBase64String(wrap.SaltBase64);
        var kek = Argon2idKdf.Derive(password, salt, wrap.Kdf);
        try
        {
            return AesGcmBox.Open(kek, Convert.FromBase64String(wrap.CiphertextBase64), AssociatedData);
        }
        catch (CryptographicException ex)
        {
            throw new UnauthorizedAccessException("Master password is incorrect.", ex);
        }
        finally
        {
            SecretBuffer.Zero(kek);
        }
    }
}
