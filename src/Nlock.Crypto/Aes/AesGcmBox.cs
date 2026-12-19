using System.Security.Cryptography;

namespace Nlock.Crypto.Aes;

/// <summary>
/// Thin AES-256-GCM helper. Layout: 12-byte nonce || ciphertext || 16-byte tag.
/// </summary>
public static class AesGcmBox
{
    public const int NonceSize = 12;
    public const int TagSize = 16;
    public const int KeySize = 32;

    public static byte[] Seal(ReadOnlySpan<byte> key, ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> associatedData = default)
    {
        if (key.Length != KeySize)
        {
            throw new ArgumentException("AES-256-GCM requires a 32-byte key.", nameof(key));
        }

        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[TagSize];
        using var gcm = new AesGcm(key, TagSize);
        gcm.Encrypt(nonce, plaintext, ciphertext, tag, associatedData);

        var output = new byte[NonceSize + ciphertext.Length + TagSize];
        nonce.CopyTo(output, 0);
        ciphertext.CopyTo(output, NonceSize);
        tag.CopyTo(output, NonceSize + ciphertext.Length);
        return output;
    }

    public static byte[] Open(ReadOnlySpan<byte> key, ReadOnlySpan<byte> sealedBytes, ReadOnlySpan<byte> associatedData = default)
    {
        if (key.Length != KeySize)
        {
            throw new ArgumentException("AES-256-GCM requires a 32-byte key.", nameof(key));
        }

        if (sealedBytes.Length < NonceSize + TagSize)
        {
            throw new CryptographicException("Ciphertext is truncated.");
        }

        var nonce = sealedBytes[..NonceSize];
        var tag = sealedBytes[^TagSize..];
        var ciphertext = sealedBytes[NonceSize..^TagSize];
        var plaintext = new byte[ciphertext.Length];
        using var gcm = new AesGcm(key, TagSize);
        gcm.Decrypt(nonce, ciphertext, tag, plaintext, associatedData);
        return plaintext;
    }
}
